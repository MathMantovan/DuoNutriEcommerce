using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DuoNutri.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class EmbalagemEstoque : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "embalagem_custos");

            migrationBuilder.CreateTable(
                name: "embalagem_compras",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LancamentoId = table.Column<int>(type: "integer", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPor = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_embalagem_compras", x => x.Id);
                    table.ForeignKey(
                        name: "FK_embalagem_compras_lancamentos_LancamentoId",
                        column: x => x.LancamentoId,
                        principalTable: "lancamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "embalagem_itens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_embalagem_itens", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "embalagem_usos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPor = table.Column<string>(type: "text", nullable: false),
                    Observacao = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_embalagem_usos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "embalagem_compra_itens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompraId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(12,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_embalagem_compra_itens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_embalagem_compra_itens_embalagem_compras_CompraId",
                        column: x => x.CompraId,
                        principalTable: "embalagem_compras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_embalagem_compra_itens_embalagem_itens_ItemId",
                        column: x => x.ItemId,
                        principalTable: "embalagem_itens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "embalagem_uso_itens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsoId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(12,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_embalagem_uso_itens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_embalagem_uso_itens_embalagem_itens_ItemId",
                        column: x => x.ItemId,
                        principalTable: "embalagem_itens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_embalagem_uso_itens_embalagem_usos_UsoId",
                        column: x => x.UsoId,
                        principalTable: "embalagem_usos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_compra_itens_CompraId",
                table: "embalagem_compra_itens",
                column: "CompraId");

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_compra_itens_ItemId",
                table: "embalagem_compra_itens",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_compras_LancamentoId",
                table: "embalagem_compras",
                column: "LancamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_itens_Nome",
                table: "embalagem_itens",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_uso_itens_ItemId",
                table: "embalagem_uso_itens",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_uso_itens_UsoId",
                table: "embalagem_uso_itens",
                column: "UsoId");

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_usos_Data",
                table: "embalagem_usos",
                column: "Data");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "embalagem_compra_itens");

            migrationBuilder.DropTable(
                name: "embalagem_uso_itens");

            migrationBuilder.DropTable(
                name: "embalagem_compras");

            migrationBuilder.DropTable(
                name: "embalagem_itens");

            migrationBuilder.DropTable(
                name: "embalagem_usos");

            migrationBuilder.CreateTable(
                name: "embalagem_custos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CanalId = table.Column<int>(type: "integer", nullable: true),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Observacao = table.Column<string>(type: "text", nullable: true),
                    Valor = table.Column<decimal>(type: "numeric(12,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_embalagem_custos", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_embalagem_custos_Data",
                table: "embalagem_custos",
                column: "Data");
        }
    }
}
