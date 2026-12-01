using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Services;

namespace DuoNutri.Infra.Data;

public class DbSeeder(AppDbContext db, FinanceiroService financeiro, TimeProvider clock)
{
    private static readonly string[] Marketplaces = ["Amazon", "Mercado Livre", "TikTok", "Shopee"];

    /// <summary>Dados base que o sistema precisa sempre: categorias e canais.</summary>
    public async Task GarantirBaseAsync(CancellationToken ct = default)
    {
        await financeiro.GarantirCategoriasAsync(ct);
        var nomes = await db.Canais.Select(c => c.Nome).ToListAsync(ct);
        foreach (var n in Marketplaces.Append(Canais.VendaDireta).Append(Canais.Loja).Where(n => !nomes.Contains(n)))
            db.Canais.Add(new Canal { Nome = n, Tipo = n == Canais.VendaDireta ? "direta" : n == Canais.Loja ? "loja" : "marketplace" });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Vitrine inicial (8 SKUs do prototipo). SEED_VITRINE=true. Idempotente por slug.</summary>
    public async Task SeedVitrineAsync(CancellationToken ct = default)
    {
        var agora = clock.GetUtcNow();
        var itens = new (string slug, string nome, string cat, string marca, string sku, string rotulo, decimal preco)[]
        {
            ("whey-protein-isolado", "Whey Protein Isolado", "proteina", "DUO NUTRI", "DN-001", "900 g", 199.90m),
            ("creatina-monohidratada", "Creatina Monohidratada", "creatina", "DUO NUTRI", "DN-002", "300 g", 89.90m),
            ("pre-treino", "Pré-treino", "pre", "DUO NUTRI", "DN-003", "300 g", 99.90m),
            ("multivitaminico", "Multivitamínico", "vitamina", "DUO NUTRI", "DN-004", "60 cápsulas", 49.90m),
            ("whey-protein-concentrado", "Whey Protein Concentrado", "proteina", "DUO NUTRI", "DN-005", "900 g", 129.90m),
            ("omega-3", "Ômega 3", "vitamina", "DUO NUTRI", "DN-006", "120 cápsulas", 74.90m),
            ("cafeina-210-mg", "Cafeína 210 mg", "pre", "DUO NUTRI", "DN-007", "60 cápsulas", 39.90m),
            ("kit-whey-creatina", "Kit Whey + Creatina", "creatina", "DUO NUTRI", "DN-008", "kit", 269.90m),
        };
        foreach (var i in itens)
        {
            if (await db.CatalogProducts.AnyAsync(p => p.Slug == i.slug, ct)) continue;
            var prod = new Produto { Sku = i.sku, Nome = i.nome, Ativo = true, AtualizadoEm = agora, StatusBling = StatusBling.Pendente };
            db.CatalogProducts.Add(new CatalogProduct
            {
                Slug = i.slug, Nome = i.nome, Categoria = i.cat, Marca = i.marca, Descricao = "", Publicado = true,
                CriadoEm = agora, AtualizadoEm = agora,
                Skus = [new SkuVitrine { Produto = prod, Rotulo = i.rotulo, Preco = i.preco }],
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Dados ficticios para desenvolver o front sem o Bling (SEED_FAKE_DATA=true). Deterministico.</summary>
    public async Task SeedFicticioAsync(CancellationToken ct = default)
    {
        await GarantirBaseAsync(ct);
        if (await db.Pedidos.AnyAsync(ct)) return;
        var rnd = new Random(42);
        var agora = clock.GetUtcNow();

        var canais = await db.Canais.ToListAsync(ct);
        var mkt = canais.Where(c => Marketplaces.Contains(c.Nome)).ToList();
        var pesos = new Dictionary<string, int> { ["Mercado Livre"] = 40, ["Amazon"] = 25, ["Shopee"] = 20, ["TikTok"] = 15 };
        var taxas = new Dictionary<string, (decimal com, decimal imp)> { ["Mercado Livre"] = (16, 4), ["Amazon"] = (15, 4), ["Shopee"] = (20, 4), ["TikTok"] = (8, 4) };
        long loja = 1000;
        foreach (var c in mkt)
        {
            c.LojasBling.Add(new CanalLojaBling { BlingLojaId = ++loja, Descricao = c.Nome });
            db.CanalTaxas.Add(new CanalTaxas { CanalId = c.Id, ComissaoPct = taxas[c.Nome].com, ImpostoPct = taxas[c.Nome].imp });
        }

        var catalogo = new (string sku, string nome, decimal preco, decimal custo, int minimo, int saldo)[]
        {
            ("WHEY-900-CH", "Whey Protein Concentrado 900g Chocolate", 129.90m, 62m, 20, 85),
            ("WHEY-900-BA", "Whey Protein Concentrado 900g Baunilha", 129.90m, 62m, 20, 12),
            ("CREA-300", "Creatina Monohidratada 300g", 89.90m, 31m, 30, 140),
            ("CREA-150", "Creatina Monohidratada 150g", 54.90m, 19m, 30, 22),
            ("PRE-300-LA", "Pre-Treino 300g Laranja", 99.90m, 38m, 15, 40),
            ("BCAA-120", "BCAA 120 capsulas", 59.90m, 21m, 20, 66),
            ("COLA-300", "Colageno Hidrolisado 300g", 69.90m, 24m, 15, 9),
            ("OMEGA-120", "Omega 3 120 capsulas", 74.90m, 26m, 10, 51),
            ("MULTI-60", "Multivitaminico 60 capsulas", 49.90m, 15m, 10, 74),
            ("HIPER-3K", "Hipercalorico 3kg", 159.90m, 78m, 8, 30),
            ("GLUT-300", "Glutamina 300g", 79.90m, 28m, 12, 5),
            ("COQ-60", "Coenzima Q10 60 capsulas", 89.90m, 33m, 10, 0),
        };
        var produtos = new List<Produto>();
        var idBling = 5000L;
        foreach (var c in catalogo)
        {
            var p = new Produto
            {
                BlingId = ++idBling, Sku = c.sku, Nome = c.nome, PrecoCusto = c.sku == "COQ-60" ? null : c.custo,
                EstoqueMinimo = c.minimo, Ativo = true, AtualizadoEm = agora,
            };
            db.Produtos.Add(p); produtos.Add(p);
        }
        await db.SaveChangesAsync(ct);
        for (var i = 0; i < produtos.Count; i++)
            db.EstoqueSaldos.Add(new EstoqueSaldo { ProdutoId = produtos[i].Id, Saldo = catalogo[i].saldo, AtualizadoEm = agora });

        var roleta = mkt.SelectMany(c => Enumerable.Repeat(c, pesos[c.Nome])).ToList();
        var sit = new[] { "Atendido", "Atendido", "Atendido", "Atendido", "Em andamento", "Em aberto", "Cancelado" };
        var hoje = Fuso.Hoje(agora);
        long bid = 90000;
        for (var d = 89; d >= 0; d--)
        {
            var dia = hoje.AddDays(-d);
            var n = 4 + rnd.Next(0, 9) + (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0 : 3);
            for (var k = 0; k < n; k++)
            {
                var canal = roleta[rnd.Next(roleta.Count)];
                var situacao = sit[rnd.Next(sit.Length)];
                var ped = new Pedido
                {
                    BlingId = ++bid, Origem = OrigemPedido.Bling, Numero = bid.ToString(), NumeroLoja = $"{canal.Id}{bid}",
                    CanalId = canal.Id, Data = Fuso.InicioDoDia(dia).AddMinutes(rnd.Next(8 * 60, 22 * 60)),
                    Situacao = situacao, Cliente = $"Cliente {rnd.Next(1, 400)}", SincronizadoEm = agora, AtualizadoEmBling = agora,
                };
                var nItens = rnd.Next(1, 4);
                for (var j = 0; j < nItens; j++)
                {
                    var pr = produtos[Math.Min(produtos.Count - 1, (int)(Math.Pow(rnd.NextDouble(), 1.6) * produtos.Count))];
                    var preco = pr.Sku switch { var s => catalogo.First(x => x.sku == s).preco };
                    ped.Itens.Add(new PedidoItem
                    {
                        ProdutoId = pr.Id, Sku = pr.Sku, Descricao = pr.Nome, Quantidade = rnd.Next(1, 3), ValorUnitario = preco,
                    });
                }
                ped.TotalProdutos = ped.Itens.Sum(i => i.Quantidade * i.ValorUnitario);
                ped.TotalFrete = rnd.Next(0, 3) == 0 ? 0 : 18.9m;
                ped.Total = ped.TotalProdutos + ped.TotalFrete;
                var (cp, ip) = taxas[canal.Nome];
                var real = d > 10 && rnd.Next(0, 4) != 0;   // pedidos antigos, em geral, ja tem relatorio importado
                ped.Financeiro = new PedidoFinanceiro
                {
                    Comissao = Math.Round(ped.TotalProdutos * cp / 100m, 2),
                    Impostos = Math.Round(ped.TotalProdutos * ip / 100m, 2),
                    CustoEnvio = real ? 14.5m : 0m,
                    Origem = real ? OrigemFinanceiro.Relatorio : OrigemFinanceiro.Estimado,
                };
                db.Pedidos.Add(ped);
            }
        }

        // Venda direta (WhatsApp)
        var direta = canais.First(c => c.Nome == Canais.VendaDireta);
        for (var d = 40; d >= 0; d -= 3)
        {
            var pr = produtos[rnd.Next(produtos.Count)];
            var preco = catalogo.First(x => x.sku == pr.Sku).preco - 5m;
            var p = new Pedido
            {
                Origem = OrigemPedido.Local, Numero = $"VD-{d}", CanalId = direta.Id, Situacao = "Concluido",
                Data = Fuso.InicioDoDia(hoje.AddDays(-d)).AddHours(15), TotalProdutos = preco * 2, Total = preco * 2,
                Cliente = $"WhatsApp {rnd.Next(1, 50)}", SincronizadoEm = agora,
            };
            p.Itens.Add(new PedidoItem { ProdutoId = pr.Id, Sku = pr.Sku, Descricao = pr.Nome, Quantidade = 2, ValorUnitario = preco });
            db.Pedidos.Add(p);
        }
        await db.SaveChangesAsync(ct);

        // Lancamentos manuais e embalagem
        var cats = await db.Categorias.ToListAsync(ct);
        Categoria C(string n) => cats.First(c => c.Nome == n);
        for (var m = 0; m < 3; m++)
        {
            var dia = hoje.AddDays(-m * 30 - 3);
            void L(string cat, string desc, decimal v, string? who = null) =>
                db.Lancamentos.Add(new Lancamento { Data = dia, CategoriaId = C(cat).Id, Tipo = C(cat).Tipo, Descricao = desc, Valor = v, Contraparte = who });
            L("Compra de Mercadorias / Estoque", "Reposicao whey e creatina", 4200m + m * 300, "Fornecedor Alfa");
            L("Marketing e Tráfego", "Anuncios", 650m, "Meta Ads");
            L("Impostos / MEI", "DAS MEI", 75.9m, "Receita Federal");
            L("Despesas Fixas / Administrativas", "Contador e sistemas", 320m);
            L("Pró-labore / Retiradas", "Retirada mensal", 2500m);
        }
        for (var d = 0; d < 30; d++)
            db.EmbalagemCustos.Add(new EmbalagemCusto { Data = hoje.AddDays(-d), Valor = 18m + rnd.Next(0, 12), Observacao = "Caixas e fitas" });
        await db.SaveChangesAsync(ct);

        await financeiro.SincronizarLancamentosDePedidosAsync(null, ct);
    }
}
