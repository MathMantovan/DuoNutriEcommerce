using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DuoNutri.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class Checkout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_reservas_estoque_PedidoId",
                table: "reservas_estoque");

            migrationBuilder.DropColumn(
                name: "PedidoId",
                table: "reservas_estoque");

            migrationBuilder.AddColumn<int>(
                name: "PedidoLojaId",
                table: "reservas_estoque",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "pedidos_loja",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    MotivoStatus = table.Column<string>(type: "text", nullable: true),
                    Nome = table.Column<string>(type: "text", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: false),
                    Documento = table.Column<string>(type: "text", nullable: false),
                    Telefone = table.Column<string>(type: "text", nullable: true),
                    Cep = table.Column<string>(type: "text", nullable: false),
                    Logradouro = table.Column<string>(type: "text", nullable: false),
                    NumeroEndereco = table.Column<string>(type: "text", nullable: false),
                    Complemento = table.Column<string>(type: "text", nullable: true),
                    Bairro = table.Column<string>(type: "text", nullable: false),
                    Cidade = table.Column<string>(type: "text", nullable: false),
                    Uf = table.Column<string>(type: "text", nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Frete = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Total = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    Metodo = table.Column<int>(type: "integer", nullable: false),
                    Parcelas = table.Column<int>(type: "integer", nullable: false),
                    PagamentoId = table.Column<string>(type: "text", nullable: true),
                    PixCopiaECola = table.Column<string>(type: "text", nullable: true),
                    PixQrCodeBase64 = table.Column<string>(type: "text", nullable: true),
                    PixExpiraEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiraEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PagoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PedidoId = table.Column<int>(type: "integer", nullable: true),
                    BlingStatus = table.Column<int>(type: "integer", nullable: false),
                    BlingErro = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pedidos_loja", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "pedido_loja_itens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PedidoLojaId = table.Column<int>(type: "integer", nullable: false),
                    ProdutoId = table.Column<int>(type: "integer", nullable: false),
                    Codigo = table.Column<string>(type: "text", nullable: false),
                    Descricao = table.Column<string>(type: "text", nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(12,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pedido_loja_itens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pedido_loja_itens_pedidos_loja_PedidoLojaId",
                        column: x => x.PedidoLojaId,
                        principalTable: "pedidos_loja",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_reservas_estoque_PedidoLojaId",
                table: "reservas_estoque",
                column: "PedidoLojaId");

            migrationBuilder.CreateIndex(
                name: "IX_pedido_loja_itens_PedidoLojaId",
                table: "pedido_loja_itens",
                column: "PedidoLojaId");

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_loja_Numero",
                table: "pedidos_loja",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_loja_PagamentoId",
                table: "pedidos_loja",
                column: "PagamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_loja_Status",
                table: "pedidos_loja",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pedido_loja_itens");

            migrationBuilder.DropTable(
                name: "pedidos_loja");

            migrationBuilder.DropIndex(
                name: "IX_reservas_estoque_PedidoLojaId",
                table: "reservas_estoque");

            migrationBuilder.DropColumn(
                name: "PedidoLojaId",
                table: "reservas_estoque");

            migrationBuilder.AddColumn<int>(
                name: "PedidoId",
                table: "reservas_estoque",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_reservas_estoque_PedidoId",
                table: "reservas_estoque",
                column: "PedidoId");
        }
    }
}
