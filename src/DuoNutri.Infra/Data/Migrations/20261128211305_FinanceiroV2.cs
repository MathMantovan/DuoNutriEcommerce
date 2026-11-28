using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoNutri.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class FinanceiroV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CustoUnitario",
                table: "pedido_itens",
                type: "numeric(12,2)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TaxaFixaPorItem",
                table: "canal_taxas",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustoUnitario",
                table: "pedido_itens");

            migrationBuilder.DropColumn(
                name: "TaxaFixaPorItem",
                table: "canal_taxas");
        }
    }
}
