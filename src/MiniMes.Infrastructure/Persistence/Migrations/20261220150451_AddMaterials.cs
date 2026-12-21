using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_BOM",
                columns: table => new
                {
                    PARENT_ITEM_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    OP_SEQ = table.Column<int>(type: "INTEGER", nullable: false),
                    CHILD_ITEM_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    QTY_PER = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_BOM", x => new { x.PARENT_ITEM_CD, x.OP_SEQ, x.CHILD_ITEM_CD });
                    table.ForeignKey(
                        name: "FK_TB_BOM_TB_ITEM_MST_CHILD_ITEM_CD",
                        column: x => x.CHILD_ITEM_CD,
                        principalTable: "TB_ITEM_MST",
                        principalColumn: "ITEM_CD",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TB_BOM_TB_ITEM_MST_PARENT_ITEM_CD",
                        column: x => x.PARENT_ITEM_CD,
                        principalTable: "TB_ITEM_MST",
                        principalColumn: "ITEM_CD",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TB_MATERIAL_LOT",
                columns: table => new
                {
                    MAT_LOT_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ITEM_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    SUPPLIER_LOT = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    RECEIVED_QTY = table.Column<int>(type: "INTEGER", nullable: false),
                    RECEIVED_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    REMAIN_QTY = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_MATERIAL_LOT", x => x.MAT_LOT_ID);
                    table.ForeignKey(
                        name: "FK_TB_MATERIAL_LOT_TB_ITEM_MST_ITEM_CD",
                        column: x => x.ITEM_CD,
                        principalTable: "TB_ITEM_MST",
                        principalColumn: "ITEM_CD",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TB_LOT_MATERIAL",
                columns: table => new
                {
                    LOT_MAT_ID = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LOT_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    OP_SEQ = table.Column<int>(type: "INTEGER", nullable: false),
                    MAT_LOT_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ITEM_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    QTY = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_LOT_MATERIAL", x => x.LOT_MAT_ID);
                    table.ForeignKey(
                        name: "FK_TB_LOT_MATERIAL_TB_LOT_LOT_ID",
                        column: x => x.LOT_ID,
                        principalTable: "TB_LOT",
                        principalColumn: "LOT_ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TB_LOT_MATERIAL_TB_MATERIAL_LOT_MAT_LOT_ID",
                        column: x => x.MAT_LOT_ID,
                        principalTable: "TB_MATERIAL_LOT",
                        principalColumn: "MAT_LOT_ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TB_BOM_CHILD_ITEM_CD",
                table: "TB_BOM",
                column: "CHILD_ITEM_CD");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_MATERIAL_LOT_ID_OP_SEQ_MAT_LOT_ID",
                table: "TB_LOT_MATERIAL",
                columns: new[] { "LOT_ID", "OP_SEQ", "MAT_LOT_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_MATERIAL_MAT_LOT_ID",
                table: "TB_LOT_MATERIAL",
                column: "MAT_LOT_ID");

            migrationBuilder.CreateIndex(
                name: "IX_TB_MATERIAL_LOT_ITEM_CD",
                table: "TB_MATERIAL_LOT",
                column: "ITEM_CD");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_BOM");

            migrationBuilder.DropTable(
                name: "TB_LOT_MATERIAL");

            migrationBuilder.DropTable(
                name: "TB_MATERIAL_LOT");
        }
    }
}
