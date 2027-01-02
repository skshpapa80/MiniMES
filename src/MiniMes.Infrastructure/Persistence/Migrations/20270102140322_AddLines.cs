using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LINE_CD",
                table: "TB_LOT_HISTORY",
                type: "TEXT",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LINE_CD",
                table: "TB_EQUIPMENT",
                type: "TEXT",
                maxLength: 3,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TB_LINE",
                columns: table => new
                {
                    LINE_CD = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                    LINE_NM = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    IS_ACTIVE = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_LINE", x => x.LINE_CD);
                });

            migrationBuilder.InsertData(
                table: "TB_LINE",
                columns: new[] { "LINE_CD", "IS_ACTIVE", "LINE_NM" },
                values: new object[] { "A", true, "A 라인" });

            // 지금까지 라인은 Lot 번호에만 있었다. 쓰던 라인을 등록하고, 지난 이력에도 채운다
            migrationBuilder.Sql("""
                INSERT INTO TB_LINE (LINE_CD, LINE_NM, IS_ACTIVE)
                SELECT DISTINCT substr(LOT_ID, 9, instr(substr(LOT_ID, 9), '-') - 1), substr(LOT_ID, 9, instr(substr(LOT_ID, 9), '-') - 1) || ' 라인', 1 FROM TB_LOT
                WHERE LOT_ID LIKE 'L______-%-%' AND substr(LOT_ID, 9, instr(substr(LOT_ID, 9), '-') - 1) <> 'A'
                """);
            migrationBuilder.Sql("""
                UPDATE TB_LOT_HISTORY SET LINE_CD = substr(LOT_ID, 9, instr(substr(LOT_ID, 9), '-') - 1)
                WHERE LOT_ID LIKE 'L______-%-%'
                """);

            migrationBuilder.CreateIndex(
                name: "IX_TB_EQUIPMENT_LINE_CD",
                table: "TB_EQUIPMENT",
                column: "LINE_CD");

            migrationBuilder.AddForeignKey(
                name: "FK_TB_EQUIPMENT_TB_LINE_LINE_CD",
                table: "TB_EQUIPMENT",
                column: "LINE_CD",
                principalTable: "TB_LINE",
                principalColumn: "LINE_CD",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TB_EQUIPMENT_TB_LINE_LINE_CD",
                table: "TB_EQUIPMENT");

            migrationBuilder.DropTable(
                name: "TB_LINE");

            migrationBuilder.DropIndex(
                name: "IX_TB_EQUIPMENT_LINE_CD",
                table: "TB_EQUIPMENT");

            migrationBuilder.DropColumn(
                name: "LINE_CD",
                table: "TB_LOT_HISTORY");

            migrationBuilder.DropColumn(
                name: "LINE_CD",
                table: "TB_EQUIPMENT");
        }
    }
}
