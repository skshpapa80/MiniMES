using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDefectCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_DEFECT_CODE",
                columns: table => new
                {
                    DEFECT_CD = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    DEFECT_NM = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    USE_YN = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_DEFECT_CODE", x => x.DEFECT_CD);
                });

            migrationBuilder.CreateTable(
                name: "TB_LOT_DEFECT",
                columns: table => new
                {
                    LOT_DEFECT_ID = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LOT_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    OP_SEQ = table.Column<int>(type: "INTEGER", nullable: false),
                    DEFECT_CD = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    QTY = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_LOT_DEFECT", x => x.LOT_DEFECT_ID);
                    table.ForeignKey(
                        name: "FK_TB_LOT_DEFECT_TB_DEFECT_CODE_DEFECT_CD",
                        column: x => x.DEFECT_CD,
                        principalTable: "TB_DEFECT_CODE",
                        principalColumn: "DEFECT_CD",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TB_LOT_DEFECT_TB_LOT_LOT_ID",
                        column: x => x.LOT_ID,
                        principalTable: "TB_LOT",
                        principalColumn: "LOT_ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "TB_DEFECT_CODE",
                columns: new[] { "DEFECT_CD", "USE_YN", "DEFECT_NM" },
                values: new object[,]
                {
                    { "ETC", true, "기타" },
                    { "FUNC", true, "기능 불량" },
                    { "MISSING", true, "부품 누락" },
                    { "SCRATCH", true, "외관 긁힘" },
                    { "SOLDER", true, "납땜 불량" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_DEFECT_DEFECT_CD",
                table: "TB_LOT_DEFECT",
                column: "DEFECT_CD");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_DEFECT_LOT_ID_OP_SEQ_DEFECT_CD",
                table: "TB_LOT_DEFECT",
                columns: new[] { "LOT_ID", "OP_SEQ", "DEFECT_CD" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_LOT_DEFECT");

            migrationBuilder.DropTable(
                name: "TB_DEFECT_CODE");
        }
    }
}
