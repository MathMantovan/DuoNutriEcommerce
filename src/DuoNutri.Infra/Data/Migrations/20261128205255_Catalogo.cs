using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DuoNutri.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class Catalogo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AlturaCm",
                table: "produtos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BlingErro",
                table: "produtos",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ComprimentoCm",
                table: "produtos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Ean",
                table: "produtos",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LarguraCm",
                table: "produtos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PesoGramas",
                table: "produtos",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StatusBling",
                table: "produtos",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "catalog_products",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Slug = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Nome = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Descricao = table.Column<string>(type: "text", nullable: false),
                    Marca = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Categoria = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SeoTitulo = table.Column<string>(type: "text", nullable: true),
                    SeoDescricao = table.Column<string>(type: "text", nullable: true),
                    Publicado = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalog_products", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "reservas_estoque",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PedidoId = table.Column<int>(type: "integer", nullable: true),
                    ProdutoId = table.Column<int>(type: "integer", nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiraEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reservas_estoque", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "product_images",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CatalogProductId = table.Column<int>(type: "integer", nullable: false),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Alt = table.Column<string>(type: "text", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_product_images", x => x.Id);
                    table.ForeignKey(
                        name: "FK_product_images_catalog_products_CatalogProductId",
                        column: x => x.CatalogProductId,
                        principalTable: "catalog_products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sku_vitrine",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CatalogProductId = table.Column<int>(type: "integer", nullable: false),
                    ProdutoId = table.Column<int>(type: "integer", nullable: false),
                    Rotulo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Preco = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    PrecoDe = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    EstoqueSeguranca = table.Column<int>(type: "integer", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sku_vitrine", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sku_vitrine_catalog_products_CatalogProductId",
                        column: x => x.CatalogProductId,
                        principalTable: "catalog_products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_sku_vitrine_produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_catalog_products_Slug",
                table: "catalog_products",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_product_images_CatalogProductId",
                table: "product_images",
                column: "CatalogProductId");

            migrationBuilder.CreateIndex(
                name: "IX_reservas_estoque_PedidoId",
                table: "reservas_estoque",
                column: "PedidoId");

            migrationBuilder.CreateIndex(
                name: "IX_reservas_estoque_ProdutoId_Status",
                table: "reservas_estoque",
                columns: new[] { "ProdutoId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_sku_vitrine_CatalogProductId",
                table: "sku_vitrine",
                column: "CatalogProductId");

            migrationBuilder.CreateIndex(
                name: "IX_sku_vitrine_ProdutoId",
                table: "sku_vitrine",
                column: "ProdutoId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "product_images");

            migrationBuilder.DropTable(
                name: "reservas_estoque");

            migrationBuilder.DropTable(
                name: "sku_vitrine");

            migrationBuilder.DropTable(
                name: "catalog_products");

            migrationBuilder.DropColumn(
                name: "AlturaCm",
                table: "produtos");

            migrationBuilder.DropColumn(
                name: "BlingErro",
                table: "produtos");

            migrationBuilder.DropColumn(
                name: "ComprimentoCm",
                table: "produtos");

            migrationBuilder.DropColumn(
                name: "Ean",
                table: "produtos");

            migrationBuilder.DropColumn(
                name: "LarguraCm",
                table: "produtos");

            migrationBuilder.DropColumn(
                name: "PesoGramas",
                table: "produtos");

            migrationBuilder.DropColumn(
                name: "StatusBling",
                table: "produtos");
        }
    }
}
