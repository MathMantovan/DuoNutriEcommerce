using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Services;

public record ProdutoInput(string Nome, string? Slug, string Descricao, string Marca, string Categoria,
    string? SeoTitulo, string? SeoDescricao, bool Publicado);
public record SkuInput(string Codigo, string Rotulo, decimal Preco, decimal? PrecoDe, int EstoqueSeguranca, int Ordem,
    string? Ean, int? PesoGramas, int? AlturaCm, int? LarguraCm, int? ComprimentoCm);
public record SkuAtualizacao(string Rotulo, decimal Preco, decimal? PrecoDe, int EstoqueSeguranca, int Ordem, bool Ativo);
public record ImagemInput(string Url, string Alt, int Ordem);

/// <summary>Põe na vitrine um produto que já existe no inventário. Só dados de apresentação: código, custo,
/// EAN e dimensões já vieram do Bling e não se redigita nada disso.</summary>
public record VincularSkuInput(int ProdutoId, string Rotulo, decimal Preco, decimal? PrecoDe, int EstoqueSeguranca, int Ordem);

/// <summary>Linha do inventário vista pela vitrine. <paramref name="VitrineNome"/> diz onde já está publicado.</summary>
public record ProdutoInventario(int ProdutoId, string Sku, string Nome, decimal Saldo, decimal? PrecoCusto,
    bool JaNaVitrine, string? VitrineNome);

public record VarianteLoja(int SkuId, string Codigo, string Rotulo, decimal Preco, decimal? PrecoDe, int Disponivel);
public record ImagemLoja(string Url, string Alt);
public record ProdutoLojaResumo(string Slug, string Nome, string Marca, string Categoria, decimal PrecoMinimo, decimal? PrecoDeMinimo,
    string? Imagem, bool Disponivel);
public record ProdutoLoja(string Slug, string Nome, string Descricao, string Marca, string Categoria, string? SeoTitulo,
    string? SeoDescricao, IReadOnlyList<ImagemLoja> Imagens, IReadOnlyList<VarianteLoja> Variantes);

public record SkuAdmin(int Id, int ProdutoId, string Codigo, string Rotulo, decimal Preco, decimal? PrecoDe, int EstoqueSeguranca,
    int Ordem, bool Ativo, decimal Saldo, StatusBling StatusBling, string? BlingErro, long? BlingId);
public record ProdutoAdmin(int Id, string Slug, string Nome, string Descricao, string Marca, string Categoria, string? SeoTitulo,
    string? SeoDescricao, bool Publicado, IReadOnlyList<SkuAdmin> Skus, IReadOnlyList<ImagemInputComId> Imagens);
public record ImagemInputComId(int Id, string Url, string Alt, int Ordem);

public class CatalogoService(AppDbContext db, TimeProvider clock)
{
    // ---------- Admin ----------
    public async Task<List<ProdutoAdmin>> ListarAdminAsync(CancellationToken ct = default)
    {
        var lista = await Base().OrderBy(p => p.Nome).ToListAsync(ct);
        return await Admin(lista, ct);
    }

    public async Task<ProdutoAdmin?> ObterAdminAsync(int id, CancellationToken ct = default)
    {
        var p = await Base().FirstOrDefaultAsync(x => x.Id == id, ct);
        return p is null ? null : (await Admin([p], ct))[0];
    }

    public async Task<ProdutoAdmin> CriarAsync(ProdutoInput i, CancellationToken ct = default)
    {
        Validar(i);
        var slug = Slug.De(string.IsNullOrWhiteSpace(i.Slug) ? i.Nome : i.Slug);
        if (await db.CatalogProducts.AnyAsync(p => p.Slug == slug, ct)) throw new ArgumentException("Ja existe um produto com este slug.");
        var agora = clock.GetUtcNow();
        var p = new CatalogProduct { Slug = slug, CriadoEm = agora };
        Aplicar(p, i, agora);
        db.CatalogProducts.Add(p);
        await db.SaveChangesAsync(ct);
        return (await ObterAdminAsync(p.Id, ct))!;
    }

    public async Task<ProdutoAdmin?> AtualizarAsync(int id, ProdutoInput i, CancellationToken ct = default)
    {
        Validar(i);
        var p = await db.CatalogProducts.FindAsync([id], ct);
        if (p is null) return null;
        if (!string.IsNullOrWhiteSpace(i.Slug))
        {
            var s = Slug.De(i.Slug);
            if (s != p.Slug)
            {
                if (await db.CatalogProducts.AnyAsync(x => x.Slug == s && x.Id != id, ct)) throw new ArgumentException("Ja existe um produto com este slug.");
                p.Slug = s;
            }
        }
        Aplicar(p, i, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return await ObterAdminAsync(id, ct);
    }

    /// <summary>Cria o SKU: um Produto (espelho do Bling, pendente de envio) + a variante de vitrine.</summary>
    public async Task<(SkuVitrine sku, Produto produto)> CriarSkuAsync(int catalogId, SkuInput i, CancellationToken ct = default)
    {
        if (!await db.CatalogProducts.AnyAsync(p => p.Id == catalogId, ct)) throw new ArgumentException("Produto nao encontrado.");
        var codigo = (i.Codigo ?? "").Trim().ToUpperInvariant();
        if (codigo.Length == 0) throw new ArgumentException("Codigo do SKU e obrigatorio.");
        ValidarPrecos(i.Preco, i.PrecoDe, i.EstoqueSeguranca);
        // Este caminho e so para produto que ainda nao existe no Bling. O que ja existe entra pela vitrine
        // com VincularSkuAsync, sem recadastro e sem escrita no Bling.
        if (await db.Produtos.AnyAsync(p => p.Sku == codigo, ct))
            throw new ArgumentException($"O SKU {codigo} ja existe no inventario. Use \"Do inventario\" para publica-lo na vitrine.");

        var cat = await db.CatalogProducts.FindAsync([catalogId], ct);
        var agora = clock.GetUtcNow();
        var produto = new Produto
        {
            // Sem custo: ele chega do Bling no sync seguinte, junto com o BlingId.
            Sku = codigo, Nome = $"{cat!.Nome} {i.Rotulo}".Trim(), Ativo = true, AtualizadoEm = agora,
            Ean = i.Ean, PesoGramas = i.PesoGramas, AlturaCm = i.AlturaCm, LarguraCm = i.LarguraCm, ComprimentoCm = i.ComprimentoCm,
            StatusBling = StatusBling.Pendente,
        };
        var sku = new SkuVitrine
        {
            CatalogProductId = catalogId, Produto = produto, Rotulo = i.Rotulo, Preco = i.Preco, PrecoDe = i.PrecoDe,
            EstoqueSeguranca = i.EstoqueSeguranca, Ordem = i.Ordem,
        };
        db.SkusVitrine.Add(sku);
        cat.AtualizadoEm = agora;
        await db.SaveChangesAsync(ct);
        return (sku, produto);
    }

    /// <summary>
    /// O inventário visto pela vitrine: o que o Bling já conhece, com a marca de quem já está publicado.
    /// Produto já na vitrine continua na lista (some só geraria o "cadê o item"), mas vem marcado.
    /// </summary>
    public async Task<List<ProdutoInventario>> InventarioPublicavelAsync(string? termo, CancellationToken ct = default)
    {
        var q = db.Produtos.AsNoTracking().Where(p => p.Ativo);
        if (!string.IsNullOrWhiteSpace(termo))
        {
            var t = termo.Trim().ToLower();
            q = q.Where(p => p.Sku.ToLower().Contains(t) || p.Nome.ToLower().Contains(t));
        }

        return await q.OrderBy(p => p.Nome).Take(30)
            .Select(p => new ProdutoInventario(
                p.Id,
                p.Sku,
                p.Nome,
                db.EstoqueSaldos.Where(s => s.ProdutoId == p.Id).Select(s => s.Saldo).FirstOrDefault(),
                p.PrecoCusto,
                db.SkusVitrine.Any(s => s.ProdutoId == p.Id),
                db.SkusVitrine.Where(s => s.ProdutoId == p.Id)
                    .Select(s => db.CatalogProducts.Where(c => c.Id == s.CatalogProductId).Select(c => c.Nome).FirstOrDefault())
                    .FirstOrDefault()))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Liga um produto do inventário a um produto da vitrine. Não cria <see cref="Produto"/> nem escreve no
    /// Bling: o SKU já existe lá, e é de lá que o saldo continua vindo.
    /// </summary>
    public async Task<SkuVitrine> VincularSkuAsync(int catalogId, VincularSkuInput i, CancellationToken ct = default)
    {
        if (!await db.CatalogProducts.AnyAsync(p => p.Id == catalogId, ct)) throw new ArgumentException("Produto nao encontrado.");
        ValidarPrecos(i.Preco, i.PrecoDe, i.EstoqueSeguranca);

        var produto = await db.Produtos.FirstOrDefaultAsync(p => p.Id == i.ProdutoId, ct)
            ?? throw new ArgumentException("Produto nao encontrado no inventario.");
        if (!produto.Ativo) throw new ArgumentException("Produto inativo no inventario.");

        // sku_vitrine tem indice unico em produto_id: um item do inventario aparece em uma variante so.
        if (await db.SkusVitrine.AnyAsync(s => s.ProdutoId == produto.Id, ct))
            throw new ArgumentException($"O produto {produto.Sku} ja esta na vitrine.");

        var sku = new SkuVitrine
        {
            CatalogProductId = catalogId,
            ProdutoId = produto.Id,
            Rotulo = string.IsNullOrWhiteSpace(i.Rotulo) ? produto.Nome : i.Rotulo.Trim(),
            Preco = i.Preco,
            PrecoDe = i.PrecoDe,
            EstoqueSeguranca = i.EstoqueSeguranca,
            Ordem = i.Ordem,
        };
        db.SkusVitrine.Add(sku);

        var cat = await db.CatalogProducts.FindAsync([catalogId], ct);
        cat!.AtualizadoEm = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return sku;
    }

    private static void ValidarPrecos(decimal preco, decimal? precoDe, int estoqueSeguranca)
    {
        if (preco <= 0) throw new ArgumentException("Preco deve ser maior que zero.");
        if (precoDe is { } de && de <= preco) throw new ArgumentException("Preco 'de' deve ser maior que o preco atual.");
        if (estoqueSeguranca < 0) throw new ArgumentException("Estoque de seguranca nao pode ser negativo.");
    }

    public async Task<bool> AtualizarSkuAsync(int skuId, SkuAtualizacao a, CancellationToken ct = default)
    {
        ValidarPrecos(a.Preco, a.PrecoDe, a.EstoqueSeguranca);
        var s = await db.SkusVitrine.FindAsync([skuId], ct);
        if (s is null) return false;
        s.Rotulo = a.Rotulo; s.Preco = a.Preco; s.PrecoDe = a.PrecoDe; s.EstoqueSeguranca = a.EstoqueSeguranca;
        s.Ordem = a.Ordem; s.Ativo = a.Ativo;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ImagemInputComId?> AdicionarImagemAsync(int catalogId, ImagemInput i, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(i.Url)) throw new ArgumentException("URL da imagem e obrigatoria.");
        if (!await db.CatalogProducts.AnyAsync(p => p.Id == catalogId, ct)) return null;
        var img = new ProductImage { CatalogProductId = catalogId, Url = i.Url.Trim(), Alt = i.Alt ?? "", Ordem = i.Ordem };
        db.ProductImages.Add(img);
        await db.SaveChangesAsync(ct);
        return new ImagemInputComId(img.Id, img.Url, img.Alt, img.Ordem);
    }

    public async Task<bool> RemoverImagemAsync(int imagemId, CancellationToken ct = default)
    {
        var img = await db.ProductImages.FindAsync([imagemId], ct);
        if (img is null) return false;
        db.ProductImages.Remove(img);
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ---------- Loja ----------
    public async Task<List<ProdutoLojaResumo>> ListarLojaAsync(string? categoria, CancellationToken ct = default)
    {
        var q = Base().Where(p => p.Publicado);
        if (!string.IsNullOrWhiteSpace(categoria)) q = q.Where(p => p.Categoria == categoria);
        var produtos = await q.OrderBy(p => p.Nome).ToListAsync(ct);
        var disp = await DisponiveisAsync(produtos.SelectMany(p => p.Skus).Select(s => s.ProdutoId), ct);
        return produtos.Select(p =>
        {
            var skus = p.Skus.Where(s => s.Ativo).OrderBy(s => s.Preco).ToList();
            if (skus.Count == 0) return null;
            var barato = skus[0];
            return new ProdutoLojaResumo(p.Slug, p.Nome, p.Marca, p.Categoria, barato.Preco, barato.PrecoDe,
                p.Imagens.OrderBy(i => i.Ordem).FirstOrDefault()?.Url,
                skus.Any(s => disp.GetValueOrDefault(s.ProdutoId) > 0 ? true : false));
        }).Where(x => x is not null).Select(x => x!).ToList();
    }

    public async Task<ProdutoLoja?> ObterLojaAsync(string slug, CancellationToken ct = default)
    {
        var p = await Base().FirstOrDefaultAsync(x => x.Slug == slug && x.Publicado, ct);
        if (p is null) return null;
        var disp = await DisponiveisAsync(p.Skus.Select(s => s.ProdutoId), ct);
        return new ProdutoLoja(p.Slug, p.Nome, p.Descricao, p.Marca, p.Categoria, p.SeoTitulo, p.SeoDescricao,
            p.Imagens.OrderBy(i => i.Ordem).Select(i => new ImagemLoja(i.Url, i.Alt)).ToList(),
            p.Skus.Where(s => s.Ativo).OrderBy(s => s.Ordem).ThenBy(s => s.Preco)
                .Select(s => new VarianteLoja(s.Id, s.Produto!.Sku, s.Rotulo, s.Preco, s.PrecoDe, disp.GetValueOrDefault(s.ProdutoId))).ToList());
    }

    /// <summary>Disponivel por produto = saldo do Bling (cache) - seguranca - reservas abertas.</summary>
    public async Task<Dictionary<int, int>> DisponiveisAsync(IEnumerable<int> produtoIds, CancellationToken ct = default)
    {
        var ids = produtoIds.Distinct().ToList();
        var saldos = await db.EstoqueSaldos.Where(s => ids.Contains(s.ProdutoId)).ToDictionaryAsync(s => s.ProdutoId, s => s.Saldo, ct);
        var seg = await db.SkusVitrine.Where(s => ids.Contains(s.ProdutoId)).ToDictionaryAsync(s => s.ProdutoId, s => s.EstoqueSeguranca, ct);
        var agora = clock.GetUtcNow();
        var reservas = await db.ReservasEstoque
            .Where(r => ids.Contains(r.ProdutoId) && ((r.Status == StatusReserva.Ativa && r.ExpiraEm > agora) || r.Status == StatusReserva.Confirmada))
            .GroupBy(r => r.ProdutoId).Select(g => new { g.Key, Q = g.Sum(r => r.Quantidade) })
            .ToDictionaryAsync(x => x.Key, x => x.Q, ct);
        return ids.ToDictionary(id => id, id => EstoqueVitrine.Disponivel(saldos.GetValueOrDefault(id), seg.GetValueOrDefault(id), reservas.GetValueOrDefault(id)));
    }

    // ---------- util ----------
    private IQueryable<CatalogProduct> Base() => db.CatalogProducts.Include(p => p.Skus).ThenInclude(s => s.Produto).Include(p => p.Imagens).AsSplitQuery();

    private async Task<List<ProdutoAdmin>> Admin(List<CatalogProduct> lista, CancellationToken ct)
    {
        var ids = lista.SelectMany(p => p.Skus).Select(s => s.ProdutoId).ToList();
        var saldos = await db.EstoqueSaldos.Where(s => ids.Contains(s.ProdutoId)).ToDictionaryAsync(s => s.ProdutoId, s => s.Saldo, ct);
        return lista.Select(p => new ProdutoAdmin(p.Id, p.Slug, p.Nome, p.Descricao, p.Marca, p.Categoria, p.SeoTitulo, p.SeoDescricao, p.Publicado,
            p.Skus.OrderBy(s => s.Ordem).Select(s => new SkuAdmin(s.Id, s.ProdutoId, s.Produto!.Sku, s.Rotulo, s.Preco, s.PrecoDe,
                s.EstoqueSeguranca, s.Ordem, s.Ativo, saldos.GetValueOrDefault(s.ProdutoId), s.Produto.StatusBling, s.Produto.BlingErro, s.Produto.BlingId)).ToList(),
            p.Imagens.OrderBy(i => i.Ordem).Select(i => new ImagemInputComId(i.Id, i.Url, i.Alt, i.Ordem)).ToList())).ToList();
    }

    private static void Validar(ProdutoInput i)
    {
        if (string.IsNullOrWhiteSpace(i.Nome)) throw new ArgumentException("Nome e obrigatorio.");
        if (string.IsNullOrWhiteSpace(i.Categoria)) throw new ArgumentException("Categoria e obrigatoria.");
    }

    private static void Aplicar(CatalogProduct p, ProdutoInput i, DateTimeOffset agora)
    {
        p.Nome = i.Nome.Trim(); p.Descricao = i.Descricao ?? ""; p.Marca = i.Marca ?? ""; p.Categoria = i.Categoria.Trim().ToLowerInvariant();
        p.SeoTitulo = i.SeoTitulo; p.SeoDescricao = i.SeoDescricao; p.Publicado = i.Publicado; p.AtualizadoEm = agora;
    }
}
