using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoNutri.Infra.Data.Migrations
{
    /// <summary>Um canal passa a ter varias lojas do Bling (ex.: "TikTok" inativo + "TikTok Shop"). Preserva os vinculos existentes.</summary>
    public partial class CanalLojasBling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "canal_lojas_bling",
                columns: table => new
                {
                    BlingLojaId = table.Column<long>(type: "bigint", nullable: false),
                    CanalId = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_canal_lojas_bling", x => x.BlingLojaId);
                    table.ForeignKey(
                        name: "FK_canal_lojas_bling_canais_CanalId",
                        column: x => x.CanalId,
                        principalTable: "canais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_canal_lojas_bling_CanalId",
                table: "canal_lojas_bling",
                column: "CanalId");

            // Copia os vinculos atuais antes de remover a coluna.
            migrationBuilder.Sql("""
                INSERT INTO canal_lojas_bling ("BlingLojaId", "CanalId", "Descricao", "Ativa")
                SELECT "BlingLojaId", "Id", "Nome", TRUE FROM canais WHERE "BlingLojaId" IS NOT NULL;
                """);

            migrationBuilder.DropIndex(
                name: "IX_canais_BlingLojaId",
                table: "canais");

            migrationBuilder.DropColumn(
                name: "BlingLojaId",
                table: "canais");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "BlingLojaId",
                table: "canais",
                type: "bigint",
                nullable: true);

            // Volta para uma loja por canal (a ativa, de preferencia).
            migrationBuilder.Sql("""
                UPDATE canais c SET "BlingLojaId" = (
                    SELECT l."BlingLojaId" FROM canal_lojas_bling l WHERE l."CanalId" = c."Id"
                    ORDER BY l."Ativa" DESC, l."BlingLojaId" LIMIT 1);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_canais_BlingLojaId",
                table: "canais",
                column: "BlingLojaId",
                unique: true);

            migrationBuilder.DropTable(
                name: "canal_lojas_bling");
        }
    }
}
