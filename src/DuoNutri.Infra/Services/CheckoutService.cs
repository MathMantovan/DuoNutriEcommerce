using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Email;
using DuoNutri.Infra.Pagamentos;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Infra.Services;

public record CheckoutItem(int SkuId, int Qtd);
public record CheckoutCliente(string Nome, string Email, string Documento, string? Telefone);
public record CheckoutEndereco(string Cep, string Logradouro, string Numero, string? Complemento, string Bairro, string Cidade, string Uf);
public record CheckoutPagamento(string Metodo, string? Token, int Parcelas, string? MetodoId, string? EmissorId);
public record CheckoutRequest(List<CheckoutItem> Itens, CheckoutCliente Cliente, CheckoutEndereco Endereco, CheckoutPagamento Pagamento);
public record PixInfo(string CopiaECola, string? QrCodeBase64, DateTimeOffset? ExpiraEm);
public record CheckoutResultado(string Numero, string Token, StatusPedidoLoja Status, decimal Subtotal, decimal Frete, decimal Total, PixInfo? Pix, string? Mensagem);
public record StatusPedidoPublico(string Numero, StatusPedidoLoja Status, string? Motivo, decimal Total, PixInfo? Pix, bool Processando);
public record FreteCotacao(decimal Subtotal, decimal Frete, decimal Total);

public enum ResultadoConfirmacao { Ignorado, Pendente, Pago, Cancelado, Reembolsado }

public class CheckoutService(AppDbContext db, CatalogoService catalogo, IPaymentGateway gateway, IEmailSender email,
    IOptions<MercadoPagoOptions> mp, IConfiguration cfg, TimeProvider clock, ILogger<CheckoutService> log)
{
    private int ReservaMinutos => cfg.GetValue("Checkout:ReservaMinutos", 30);
    private decimal FreteFixo => cfg.GetValue("Frete:Valor", 19.90m);
    private decimal? FreteGratisAcima => cfg.GetValue<decimal?>("Frete:GratisAcima");

    public FreteCotacao Cotar(decimal subtotal)
    {
        var frete = FreteGratisAcima is { } g && subtotal >= g ? 0m : FreteFixo;
        return new FreteCotacao(subtotal, frete, subtotal + frete);
    }

    public async Task<CheckoutResultado> CriarAsync(CheckoutRequest r, CancellationToken ct = default)
    {
        Validar(r);
        var pedidos = r.Itens.GroupBy(i => i.SkuId).Select(g => new CheckoutItem(g.Key, g.Sum(x => x.Qtd))).ToList();
        if (pedidos.Any(i => i.Qtd is < 1 or > 20)) throw new ArgumentException("Quantidade invalida (1 a 20 por item).");

        var skuIds = pedidos.Select(i => i.SkuId).ToList();
        var vitrines = await db.SkusVitrine.Include(s => s.Produto).Where(s => skuIds.Contains(s.Id)).ToListAsync(ct);
        var catalogos = await db.CatalogProducts.Where(c => c.Skus.Any(s => skuIds.Contains(s.Id))).ToDictionaryAsync(c => c.Id, ct);
        if (vitrines.Count != skuIds.Count) throw new ArgumentException("Um dos produtos nao esta mais disponivel.");
        foreach (var v in vitrines)
            if (!v.Ativo || !catalogos[v.CatalogProductId].Publicado) throw new ArgumentException($"O produto {v.Produto!.Nome} nao esta mais disponivel.");

        var agora = clock.GetUtcNow();
        PedidoLoja pl;
        await using (var tx = db.Database.IsNpgsql() ? await db.Database.BeginTransactionAsync(ct) : null)
        {
            // Serializa checkouts concorrentes dos mesmos produtos para nao reservar o mesmo saldo duas vezes.
            if (tx is not null)
            {
                var ids = vitrines.Select(v => v.ProdutoId).OrderBy(x => x).ToArray();
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM produtos WHERE \"Id\" = ANY({ids}) FOR UPDATE", ct);
            }
            var disp = await catalogo.DisponiveisAsync(vitrines.Select(v => v.ProdutoId), ct);
            foreach (var it in pedidos)
            {
                var v = vitrines.First(x => x.Id == it.SkuId);
                if (disp[v.ProdutoId] < it.Qtd)
                    throw new EstoqueInsuficienteException($"Estoque insuficiente para {v.Produto!.Nome}: restam {disp[v.ProdutoId]}.");
            }

            var subtotal = Math.Round(pedidos.Sum(it => vitrines.First(x => x.Id == it.SkuId).Preco * it.Qtd), 2);
            var cot = Cotar(subtotal);
            var metodo = r.Pagamento.Metodo.Equals("pix", StringComparison.OrdinalIgnoreCase) ? MetodoPagamento.Pix : MetodoPagamento.Cartao;
            pl = new PedidoLoja
            {
                Numero = NovoNumero(agora), Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
                Nome = r.Cliente.Nome.Trim(), Email = r.Cliente.Email.Trim().ToLowerInvariant(), Documento = Documento.Digitos(r.Cliente.Documento), Telefone = r.Cliente.Telefone,
                Cep = Documento.Digitos(r.Endereco.Cep), Logradouro = r.Endereco.Logradouro.Trim(), NumeroEndereco = r.Endereco.Numero.Trim(), Complemento = r.Endereco.Complemento,
                Bairro = r.Endereco.Bairro.Trim(), Cidade = r.Endereco.Cidade.Trim(), Uf = r.Endereco.Uf.Trim().ToUpperInvariant(),
                Subtotal = cot.Subtotal, Frete = cot.Frete, Total = cot.Total, Metodo = metodo, Parcelas = metodo == MetodoPagamento.Cartao ? Math.Clamp(r.Pagamento.Parcelas, 1, 12) : 1,
                CriadoEm = agora, ExpiraEm = agora.AddMinutes(ReservaMinutos),
            };
            foreach (var it in pedidos)
            {
                var v = vitrines.First(x => x.Id == it.SkuId);
                pl.Itens.Add(new PedidoLojaItem { ProdutoId = v.ProdutoId, Codigo = v.Produto!.Sku, Descricao = $"{catalogos[v.CatalogProductId].Nome} {v.Rotulo}".Trim(), Quantidade = it.Qtd, ValorUnitario = v.Preco });
            }
            db.PedidosLoja.Add(pl);
            await db.SaveChangesAsync(ct);
            foreach (var i in pl.Itens)
                db.ReservasEstoque.Add(new ReservaEstoque { PedidoLojaId = pl.Id, ProdutoId = i.ProdutoId, Quantidade = i.Quantidade, CriadoEm = agora, ExpiraEm = pl.ExpiraEm });
            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }

        // Pagamento fora da transacao: se falhar, libera as reservas e cancela.
        PagamentoResultado res;
        try
        {
            res = await gateway.CriarPagamentoAsync(new PagamentoRequest(pl.Numero, pl.Total, $"Pedido {pl.Numero} - DUO NUTRI", pl.Email, pl.Nome, pl.Documento,
                pl.Metodo == MetodoPagamento.Pix, r.Pagamento.Token, pl.Parcelas, r.Pagamento.MetodoId, r.Pagamento.EmissorId, pl.ExpiraEm,
                string.IsNullOrWhiteSpace(mp.Value.NotificationUrl) ? null : mp.Value.NotificationUrl), ct);
        }
        catch (Exception e)
        {
            log.LogError(e, "Falha ao criar pagamento do pedido {Numero}", pl.Numero);
            await CancelarAsync(pl, StatusPedidoLoja.Cancelado, "Falha ao iniciar o pagamento.", ct);
            throw new PagamentoException("Nao foi possivel iniciar o pagamento. Tente novamente.");
        }

        pl.PagamentoId = res.Id;
        pl.PixCopiaECola = res.PixCopiaECola; pl.PixQrCodeBase64 = res.PixQrCodeBase64; pl.PixExpiraEm = res.PixExpiraEm;
        if (res.Status == StatusPagamento.Rejeitado)
        {
            await CancelarAsync(pl, StatusPedidoLoja.Cancelado, "Pagamento recusado.", ct);
            return Resultado(pl, "Pagamento recusado. Confira os dados do cartao ou use outro meio.");
        }
        await db.SaveChangesAsync(ct);
        if (pl.Metodo == MetodoPagamento.Pix)
            await email.EnviarAsync(pl.Email, $"Pedido {pl.Numero} recebido", $"Ola, {pl.Nome}!\nRecebemos o pedido {pl.Numero} no valor de {pl.Total.ToString("C", new CultureInfo("pt-BR"))}.\nPague o Pix em ate {ReservaMinutos} minutos para garantir seus itens.", ct);
        return Resultado(pl, null);
    }

    public async Task<StatusPedidoPublico?> ObterPublicoAsync(string numero, string token, CancellationToken ct = default)
    {
        var pl = await db.PedidosLoja.AsNoTracking().FirstOrDefaultAsync(p => p.Numero == numero, ct);
        if (pl is null || !TokenIgual(pl.Token, token)) return null;
        var pix = pl.Status == StatusPedidoLoja.AguardandoPagamento && pl.PixCopiaECola is not null ? new PixInfo(pl.PixCopiaECola, pl.PixQrCodeBase64, pl.PixExpiraEm) : null;
        return new StatusPedidoPublico(pl.Numero, pl.Status, pl.MotivoStatus, pl.Total, pix, pl.Status == StatusPedidoLoja.Pago && pl.BlingStatus != StatusBling.Ok);
    }

    /// <summary>Consulta o gateway e aplica o estado. Idempotente: pode ser chamado N vezes pelo mesmo pagamento.</summary>
    public async Task<(ResultadoConfirmacao resultado, int? pedidoLojaId)> ConfirmarPagamentoAsync(string pagamentoId, CancellationToken ct = default)
    {
        var info = await gateway.ObterPagamentoAsync(pagamentoId, ct);
        var pl = info.Referencia is null ? null : await db.PedidosLoja.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Numero == info.Referencia, ct);
        if (pl is null) { log.LogWarning("Pagamento {Id} sem pedido (referencia {Ref})", pagamentoId, info.Referencia); return (ResultadoConfirmacao.Ignorado, null); }
        if (pl.PagamentoId is not null && pl.PagamentoId != pagamentoId) return (ResultadoConfirmacao.Ignorado, pl.Id);
        if (info.Valor != pl.Total) { log.LogError("Valor divergente no pedido {Numero}: gateway {G} x pedido {P}", pl.Numero, info.Valor, pl.Total); return (ResultadoConfirmacao.Ignorado, pl.Id); }
        pl.PagamentoId ??= pagamentoId;

        switch (info.Status)
        {
            case StatusPagamento.Aprovado:
                if (pl.Status == StatusPedidoLoja.Pago) return (ResultadoConfirmacao.Pago, pl.Id);       // ja processado
                if (pl.Status is StatusPedidoLoja.Cancelado or StatusPedidoLoja.Expirado or StatusPedidoLoja.Reembolsado)
                {
                    // Pagou depois de cancelar/expirar: devolve o dinheiro (estoque ja foi liberado).
                    await gateway.ReembolsarAsync(pagamentoId, ct);
                    pl.Status = StatusPedidoLoja.Reembolsado; pl.MotivoStatus = "Pagamento recebido apos o prazo; valor devolvido.";
                    await db.SaveChangesAsync(ct);
                    return (ResultadoConfirmacao.Reembolsado, pl.Id);
                }
                await MarcarPagoAsync(pl, info, ct);
                return (ResultadoConfirmacao.Pago, pl.Id);
            case StatusPagamento.Rejeitado or StatusPagamento.Cancelado:
                if (pl.Status == StatusPedidoLoja.AguardandoPagamento)
                    await CancelarAsync(pl, StatusPedidoLoja.Cancelado, info.Status == StatusPagamento.Rejeitado ? "Pagamento recusado." : "Pagamento cancelado.", ct);
                return (ResultadoConfirmacao.Cancelado, pl.Id);
            case StatusPagamento.Reembolsado:
                pl.Status = StatusPedidoLoja.Reembolsado; await db.SaveChangesAsync(ct);
                return (ResultadoConfirmacao.Reembolsado, pl.Id);
            default:
                await db.SaveChangesAsync(ct);
                return (ResultadoConfirmacao.Pendente, pl.Id);
        }
    }

    private async Task MarcarPagoAsync(PedidoLoja pl, PagamentoInfo info, CancellationToken ct)
    {
        var agora = clock.GetUtcNow();
        pl.Status = StatusPedidoLoja.Pago; pl.PagoEm = agora; pl.MotivoStatus = null;
        var canal = await db.Canais.FirstOrDefaultAsync(c => c.Nome == Canais.Loja, ct)
                    ?? db.Canais.Add(new Canal { Nome = Canais.Loja, Tipo = "loja" }).Entity;
        var pedido = new Pedido
        {
            Origem = OrigemPedido.Loja, Numero = pl.Numero, NumeroLoja = pl.Numero, Canal = canal, Data = agora, Situacao = "Pago",
            TotalProdutos = pl.Subtotal, TotalFrete = pl.Frete, TotalDesconto = 0m, Total = pl.Total, Cliente = pl.Nome,
            FormaPagamento = pl.Metodo == MetodoPagamento.Pix ? "Pix" : $"Cartao {pl.Parcelas}x", SincronizadoEm = agora,
            Financeiro = new PedidoFinanceiro { Comissao = info.Taxa ?? 0m, ValorLiquidoRecebido = info.Liquido, Origem = OrigemFinanceiro.Gateway },
        };
        var custosLoja = await db.Produtos.Where(p => pl.Itens.Select(i => i.ProdutoId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.PrecoCusto, ct);
        foreach (var i in pl.Itens)
            pedido.Itens.Add(new PedidoItem { ProdutoId = i.ProdutoId, Sku = i.Codigo, Descricao = i.Descricao, Quantidade = i.Quantidade, ValorUnitario = i.ValorUnitario, CustoUnitario = custosLoja.GetValueOrDefault(i.ProdutoId) });
        db.Pedidos.Add(pedido);
        // A reserva passa a "Confirmada": continua descontando da vitrine ate o Bling baixar o estoque de verdade.
        foreach (var r in await db.ReservasEstoque.Where(r => r.PedidoLojaId == pl.Id && r.Status == StatusReserva.Ativa).ToListAsync(ct))
            r.Status = StatusReserva.Confirmada;
        await db.SaveChangesAsync(ct);
        pl.PedidoId = pedido.Id;
        await db.SaveChangesAsync(ct);
        await email.EnviarAsync(pl.Email, $"Pagamento confirmado - pedido {pl.Numero}", $"Ola, {pl.Nome}!\nPagamento do pedido {pl.Numero} confirmado. Em breve voce recebera a nota fiscal e o codigo de rastreio.", ct);
    }

    public async Task CancelarAsync(PedidoLoja pl, StatusPedidoLoja status, string motivo, CancellationToken ct = default)
    {
        pl.Status = status; pl.MotivoStatus = motivo;
        await LiberarReservasAsync(pl.Id, StatusReserva.Liberada, ct);
    }

    public async Task LiberarReservasAsync(int pedidoLojaId, StatusReserva novo, CancellationToken ct = default)
    {
        foreach (var r in await db.ReservasEstoque.Where(r => r.PedidoLojaId == pedidoLojaId && (r.Status == StatusReserva.Ativa || r.Status == StatusReserva.Confirmada)).ToListAsync(ct))
            r.Status = novo;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Expira pedidos nao pagos no prazo e libera o estoque reservado.</summary>
    public async Task<int> ExpirarAsync(CancellationToken ct = default)
    {
        var agora = clock.GetUtcNow();
        var vencidos = await db.PedidosLoja.Where(p => p.Status == StatusPedidoLoja.AguardandoPagamento && p.ExpiraEm <= agora).ToListAsync(ct);
        foreach (var p in vencidos) await CancelarAsync(p, StatusPedidoLoja.Expirado, "Prazo de pagamento encerrado.", ct);
        return vencidos.Count;
    }

    private CheckoutResultado Resultado(PedidoLoja pl, string? msg) =>
        new(pl.Numero, pl.Token, pl.Status, pl.Subtotal, pl.Frete, pl.Total,
            pl.PixCopiaECola is null ? null : new PixInfo(pl.PixCopiaECola, pl.PixQrCodeBase64, pl.PixExpiraEm), msg ?? pl.MotivoStatus);

    private static string NovoNumero(DateTimeOffset agora) =>
        $"DN{agora:yyMMdd}-{RandomNumberGenerator.GetInt32(100000, 999999)}";

    private static bool TokenIgual(string a, string b) =>
        a.Length == b.Length && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(a), System.Text.Encoding.UTF8.GetBytes(b));

    private static readonly Regex EmailRx = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    public static void Validar(CheckoutRequest r)
    {
        if (r.Itens is null || r.Itens.Count == 0) throw new ArgumentException("A sacola esta vazia.");
        if (r.Itens.Count > 30) throw new ArgumentException("Itens demais no pedido.");
        if (string.IsNullOrWhiteSpace(r.Cliente.Nome) || r.Cliente.Nome.Trim().Length < 3) throw new ArgumentException("Informe o nome completo.");
        if (!EmailRx.IsMatch(r.Cliente.Email ?? "")) throw new ArgumentException("E-mail invalido.");
        if (!Documento.CpfValido(r.Cliente.Documento)) throw new ArgumentException("CPF invalido.");
        var e = r.Endereco;
        if (Documento.Digitos(e.Cep).Length != 8) throw new ArgumentException("CEP invalido.");
        if (string.IsNullOrWhiteSpace(e.Logradouro) || string.IsNullOrWhiteSpace(e.Numero) || string.IsNullOrWhiteSpace(e.Bairro) || string.IsNullOrWhiteSpace(e.Cidade))
            throw new ArgumentException("Preencha o endereco completo.");
        if ((e.Uf ?? "").Trim().Length != 2) throw new ArgumentException("UF invalida.");
        var m = (r.Pagamento.Metodo ?? "").ToLowerInvariant();
        if (m is not ("pix" or "cartao")) throw new ArgumentException("Meio de pagamento invalido.");
        if (m == "cartao" && string.IsNullOrWhiteSpace(r.Pagamento.Token)) throw new ArgumentException("Dados do cartao ausentes.");
    }
}

public class EstoqueInsuficienteException(string message) : Exception(message);
