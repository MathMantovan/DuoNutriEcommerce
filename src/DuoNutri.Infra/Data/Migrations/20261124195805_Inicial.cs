using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DuoNutri.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bling_tokens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AccessToken = table.Column<string>(type: "text", nullable: false),
                    RefreshToken = table.Column<string>(type: "text", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bling_tokens", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "canais",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BlingLojaId = table.Column<long>(type: "bigint", nullable: true),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Tipo = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_canais", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "categorias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "text", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_categorias", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "embalagem_custos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    CanalId = table.Column<int>(type: "integer", nullable: true),
                    Valor = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Observacao = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_embalagem_custos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "produtos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BlingId = table.Column<long>(type: "bigint", nullable: true),
                    Sku = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Nome = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PrecoCusto = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    EstoqueMinimo = table.Column<int>(type: "integer", nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    AtualizadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_produtos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sync_estado",
                columns: table => new
                {
                    Recurso = table.Column<string>(type: "text", nullable: false),
                    UltimaExecucaoOk = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CursorData = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UltimoResumo = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_estado", x => x.Recurso);
                });

            migrationBuilder.CreateTable(
                name: "canal_taxas",
                columns: table => new
                {
                    CanalId = table.Column<int>(type: "integer", nullable: false),
                    ComissaoPct = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    TaxaFixa = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    ImpostoPct = table.Column<decimal>(type: "numeric(12,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_canal_taxas", x => x.CanalId);
                    table.ForeignKey(
                        name: "FK_canal_taxas_canais_CanalId",
                        column: x => x.CanalId,
                        principalTable: "canais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "importacoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CanalId = table.Column<int>(type: "integer", nullable: false),
                    Arquivo = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "text", nullable: false),
                    LinhasLidas = table.Column<int>(type: "integer", nullable: false),
                    LinhasOk = table.Column<int>(type: "integer", nullable: false),
                    LinhasErro = table.Column<int>(type: "integer", nullable: false),
                    Detalhes = table.Column<string>(type: "text", nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPor = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_importacoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_importacoes_canais_CanalId",
                        column: x => x.CanalId,
                        principalTable: "canais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pedidos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BlingId = table.Column<long>(type: "bigint", nullable: true),
                    Origem = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Numero = table.Column<string>(type: "text", nullable: true),
                    NumeroLoja = table.Column<string>(type: "text", nullable: true),
                    CanalId = table.Column<int>(type: "integer", nullable: true),
                    Data = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Situacao = table.Column<string>(type: "text", nullable: false),
                    TotalProdutos = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    TotalFrete = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    TotalDesconto = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Total = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Cliente = table.Column<string>(type: "text", nullable: true),
                    FormaPagamento = table.Column<string>(type: "text", nullable: true),
                    AtualizadoEmBling = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SincronizadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pedidos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pedidos_canais_CanalId",
                        column: x => x.CanalId,
                        principalTable: "canais",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "lancamentos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    CategoriaId = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Descricao = table.Column<string>(type: "text", nullable: false),
                    Contraparte = table.Column<string>(type: "text", nullable: true),
                    Valor = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Observacao = table.Column<string>(type: "text", nullable: true),
                    PedidoId = table.Column<int>(type: "integer", nullable: true),
                    MovimentacaoId = table.Column<int>(type: "integer", nullable: true),
                    Origem = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lancamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lancamentos_categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalTable: "categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "estoque_saldos",
                columns: table => new
                {
                    ProdutoId = table.Column<int>(type: "integer", nullable: false),
                    Saldo = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    AtualizadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estoque_saldos", x => x.ProdutoId);
                    table.ForeignKey(
                        name: "FK_estoque_saldos_produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "movimentacoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProdutoId = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Quantidade = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    CustoUnitario = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    Observacao = table.Column<string>(type: "text", nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPor = table.Column<string>(type: "text", nullable: false),
                    BlingSyncStatus = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    BlingErro = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movimentacoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_movimentacoes_produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pedido_financeiro",
                columns: table => new
                {
                    PedidoId = table.Column<int>(type: "integer", nullable: false),
                    Comissao = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    TarifaEnvio = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    CustoEnvio = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    TaxaParcelamento = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Impostos = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Afiliados = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Reembolso = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    DescontoPlataforma = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    ValorLiquidoRecebido = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    Origem = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ImportacaoId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pedido_financeiro", x => x.PedidoId);
                    table.ForeignKey(
                        name: "FK_pedido_financeiro_pedidos_PedidoId",
                        column: x => x.PedidoId,
                        principalTable: "pedidos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pedido_itens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PedidoId = table.Column<int>(type: "integer", nullable: false),
                    ProdutoId = table.Column<int>(type: "integer", nullable: true),
                    Sku = table.Column<string>(type: "text", nullable: false),
                    Descricao = table.Column<string>(type: "text", nullable: false),
                    Quantidade = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Desconto = table.Column<decimal>(type: "numeric(12,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pedido_itens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pedido_itens_pedidos_PedidoId",
                        column: x => x.PedidoId,
                        principalTable: "pedidos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_pedido_itens_produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_canais_BlingLojaId",
                table: "canais",
                column: "BlingLojaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_canais_Nome",
                table: "canais",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_categorias_Nome_Tipo",
                table: "categorias",
                columns: new[] { "Nome", "Tipo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_custos_Data",
                table: "embalagem_custos",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_importacoes_CanalId",
                table: "importacoes",
                column: "CanalId");

            migrationBuilder.CreateIndex(
                name: "IX_importacoes_Hash",
                table: "importacoes",
                column: "Hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lancamentos_CategoriaId",
                table: "lancamentos",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_lancamentos_Data",
                table: "lancamentos",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_lancamentos_MovimentacaoId",
                table: "lancamentos",
                column: "MovimentacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_lancamentos_PedidoId",
                table: "lancamentos",
                column: "PedidoId");

            migrationBuilder.CreateIndex(
                name: "IX_movimentacoes_ProdutoId",
                table: "movimentacoes",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_pedido_itens_PedidoId",
                table: "pedido_itens",
                column: "PedidoId");

            migrationBuilder.CreateIndex(
                name: "IX_pedido_itens_ProdutoId",
                table: "pedido_itens",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_BlingId",
                table: "pedidos",
                column: "BlingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_CanalId_NumeroLoja",
                table: "pedidos",
                columns: new[] { "CanalId", "NumeroLoja" });

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_Data",
                table: "pedidos",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_produtos_BlingId",
                table: "produtos",
                column: "BlingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_produtos_Sku",
                table: "produtos",
                column: "Sku");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bling_tokens");

            migrationBuilder.DropTable(
                name: "canal_taxas");

            migrationBuilder.DropTable(
                name: "embalagem_custos");

            migrationBuilder.DropTable(
                name: "estoque_saldos");

            migrationBuilder.DropTable(
                name: "importacoes");

            migrationBuilder.DropTable(
                name: "lancamentos");

            migrationBuilder.DropTable(
                name: "movimentacoes");

            migrationBuilder.DropTable(
                name: "pedido_financeiro");

            migrationBuilder.DropTable(
                name: "pedido_itens");

            migrationBuilder.DropTable(
                name: "sync_estado");

            migrationBuilder.DropTable(
                name: "categorias");

            migrationBuilder.DropTable(
                name: "pedidos");

            migrationBuilder.DropTable(
                name: "produtos");

            migrationBuilder.DropTable(
                name: "canais");
        }
    }
}
