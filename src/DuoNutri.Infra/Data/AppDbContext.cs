using Microsoft.EntityFrameworkCore;
using DuoNutri.Core;

namespace DuoNutri.Infra.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<BlingToken> BlingTokens => Set<BlingToken>();
    public DbSet<Canal> Canais => Set<Canal>();
    public DbSet<CanalLojaBling> CanaisLojasBling => Set<CanalLojaBling>();
    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<EstoqueSaldo> EstoqueSaldos => Set<EstoqueSaldo>();
    public DbSet<Pedido> Pedidos => Set<Pedido>();
    public DbSet<PedidoItem> PedidoItens => Set<PedidoItem>();
    public DbSet<Movimentacao> Movimentacoes => Set<Movimentacao>();
    public DbSet<SyncEstado> SyncEstados => Set<SyncEstado>();
    public DbSet<PedidoFinanceiro> PedidoFinanceiros => Set<PedidoFinanceiro>();
    public DbSet<CanalTaxas> CanalTaxas => Set<CanalTaxas>();
    public DbSet<EmbalagemItem> EmbalagemItens => Set<EmbalagemItem>();
    public DbSet<EmbalagemCompra> EmbalagemCompras => Set<EmbalagemCompra>();
    public DbSet<EmbalagemCompraItem> EmbalagemCompraItens => Set<EmbalagemCompraItem>();
    public DbSet<EmbalagemUso> EmbalagemUsos => Set<EmbalagemUso>();
    public DbSet<EmbalagemUsoItem> EmbalagemUsoItens => Set<EmbalagemUsoItem>();
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Lancamento> Lancamentos => Set<Lancamento>();
    public DbSet<Importacao> Importacoes => Set<Importacao>();
    public DbSet<CatalogProduct> CatalogProducts => Set<CatalogProduct>();
    public DbSet<SkuVitrine> SkusVitrine => Set<SkuVitrine>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ReservaEstoque> ReservasEstoque => Set<ReservaEstoque>();
    public DbSet<PedidoLoja> PedidosLoja => Set<PedidoLoja>();
    public DbSet<PedidoLojaItem> PedidoLojaItens => Set<PedidoLojaItem>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HaveColumnType("numeric(12,2)");
        b.Properties<decimal?>().HaveColumnType("numeric(12,2)");
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<BlingToken>().ToTable("bling_tokens");
        m.Entity<BlingToken>().Property(t => t.AccessToken).HasConversion(TokenProtector.Converter);
        m.Entity<BlingToken>().Property(t => t.RefreshToken).HasConversion(TokenProtector.Converter);

        m.Entity<Canal>(e =>
        {
            e.ToTable("canais");
            e.HasIndex(x => x.Nome).IsUnique();
            e.Property(x => x.Nome).HasMaxLength(100);
            e.HasMany(x => x.LojasBling).WithOne().HasForeignKey(l => l.CanalId).OnDelete(DeleteBehavior.Cascade);
        });

        m.Entity<CanalLojaBling>(e =>
        {
            e.ToTable("canal_lojas_bling");
            e.HasKey(x => x.BlingLojaId);
            e.Property(x => x.BlingLojaId).ValueGeneratedNever();
            e.Property(x => x.Descricao).HasMaxLength(200);
            e.HasIndex(x => x.CanalId);
        });

        m.Entity<Produto>(e =>
        {
            e.ToTable("produtos");
            e.HasIndex(x => x.BlingId).IsUnique();
            e.HasIndex(x => x.Sku);
            e.Property(x => x.Sku).HasMaxLength(100);
            e.Property(x => x.Nome).HasMaxLength(300);
        });

        m.Entity<CatalogProduct>(e =>
        {
            e.ToTable("catalog_products");
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(200);
            e.Property(x => x.Nome).HasMaxLength(300);
            e.Property(x => x.Marca).HasMaxLength(100);
            e.Property(x => x.Categoria).HasMaxLength(50);
            e.HasMany(x => x.Skus).WithOne().HasForeignKey(x => x.CatalogProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Imagens).WithOne().HasForeignKey(x => x.CatalogProductId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<SkuVitrine>(e =>
        {
            e.ToTable("sku_vitrine");
            e.HasIndex(x => x.ProdutoId).IsUnique();
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Rotulo).HasMaxLength(100);
        });
        m.Entity<ReservaEstoque>(e =>
        {
            e.ToTable("reservas_estoque");
            e.HasIndex(x => new { x.ProdutoId, x.Status });
            e.HasIndex(x => x.PedidoLojaId);
        });
        m.Entity<PedidoLoja>(e =>
        {
            e.ToTable("pedidos_loja");
            e.HasIndex(x => x.Numero).IsUnique();
            e.HasIndex(x => x.PagamentoId);
            e.HasIndex(x => x.Status);
            e.Property(x => x.Numero).HasMaxLength(30);
            e.Property(x => x.Token).HasMaxLength(64);
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.PedidoLojaId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<PedidoLojaItem>(e => e.ToTable("pedido_loja_itens"));
        m.Entity<ProductImage>(e => { e.ToTable("product_images"); e.Property(x => x.Url).HasMaxLength(500); });

        m.Entity<EstoqueSaldo>(e =>
        {
            e.ToTable("estoque_saldos");
            e.HasKey(x => x.ProdutoId);
            e.Property(x => x.Saldo).HasColumnType("numeric(14,3)");
            e.HasOne<Produto>().WithOne().HasForeignKey<EstoqueSaldo>(x => x.ProdutoId);
        });

        m.Entity<Pedido>(e =>
        {
            e.ToTable("pedidos");
            e.HasIndex(x => x.BlingId).IsUnique();
            e.HasIndex(x => x.Data);
            e.HasIndex(x => new { x.CanalId, x.NumeroLoja });
            e.Property(x => x.Origem).HasConversion<string>().HasMaxLength(10);
            e.HasOne(x => x.Canal).WithMany().HasForeignKey(x => x.CanalId);
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(i => i.PedidoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Financeiro).WithOne().HasForeignKey<PedidoFinanceiro>(f => f.PedidoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        m.Entity<PedidoItem>(e =>
        {
            e.ToTable("pedido_itens");
            e.Property(x => x.Quantidade).HasColumnType("numeric(14,3)");
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId);
        });

        m.Entity<Movimentacao>(e =>
        {
            e.ToTable("movimentacoes");
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.BlingSyncStatus).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Quantidade).HasColumnType("numeric(14,3)");
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId);
        });

        m.Entity<SyncEstado>(e =>
        {
            e.ToTable("sync_estado");
            e.HasKey(x => x.Recurso);
        });

        m.Entity<PedidoFinanceiro>(e =>
        {
            e.ToTable("pedido_financeiro");
            e.HasKey(x => x.PedidoId);
            e.Property(x => x.Origem).HasConversion<string>().HasMaxLength(10);
        });

        m.Entity<CanalTaxas>(e =>
        {
            e.ToTable("canal_taxas");
            e.HasKey(x => x.CanalId);
            e.HasOne<Canal>().WithOne().HasForeignKey<CanalTaxas>(x => x.CanalId);
        });

        m.Entity<EmbalagemItem>(e =>
        {
            e.ToTable("embalagem_itens");
            e.HasIndex(x => x.Nome).IsUnique();
            e.Property(x => x.Nome).HasMaxLength(60);
        });
        m.Entity<EmbalagemCompra>(e =>
        {
            e.ToTable("embalagem_compras");
            // Um lancamento do caixa e repartido uma vez so: evita contar a mesma compra duas vezes no estoque.
            e.HasIndex(x => x.LancamentoId).IsUnique();
            e.HasOne(x => x.Lancamento).WithMany().HasForeignKey(x => x.LancamentoId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.CompraId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<EmbalagemCompraItem>(e =>
        {
            e.ToTable("embalagem_compra_itens");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        });
        m.Entity<EmbalagemUso>(e =>
        {
            e.ToTable("embalagem_usos");
            e.HasIndex(x => x.Data);
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.UsoId).OnDelete(DeleteBehavior.Cascade);
        });
        m.Entity<EmbalagemUsoItem>(e =>
        {
            e.ToTable("embalagem_uso_itens");
            e.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        });

        m.Entity<Categoria>(e =>
        {
            e.ToTable("categorias");
            e.HasIndex(x => new { x.Nome, x.Tipo }).IsUnique();
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(10);
        });

        m.Entity<Lancamento>(e =>
        {
            e.ToTable("lancamentos");
            e.HasIndex(x => x.Data);
            e.HasIndex(x => x.PedidoId);
            e.HasIndex(x => x.MovimentacaoId);
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Origem).HasConversion<string>().HasMaxLength(12);
            e.HasOne(x => x.Categoria).WithMany().HasForeignKey(x => x.CategoriaId);
        });

        m.Entity<Importacao>(e =>
        {
            e.ToTable("importacoes");
            e.HasIndex(x => x.Hash).IsUnique();
            e.HasOne(x => x.Canal).WithMany().HasForeignKey(x => x.CanalId);
        });
    }
}
