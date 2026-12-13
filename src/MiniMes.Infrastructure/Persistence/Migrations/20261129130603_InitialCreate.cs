using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_ITEM_MST",
                columns: table => new
                {
                    ITEM_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ITEM_NM = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SPEC = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ITEM_TYPE = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    UNIT = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    ROUTE_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    IS_ACTIVE = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_ITEM_MST", x => x.ITEM_CD);
                });

            migrationBuilder.CreateTable(
                name: "TB_ROUTE_MST",
                columns: table => new
                {
                    ROUTE_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    OP_SEQ = table.Column<int>(type: "INTEGER", nullable: false),
                    OP_CD = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    OP_NM = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    EQP_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    IS_INSPECTION = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_ROUTE_MST", x => new { x.ROUTE_CD, x.OP_SEQ });
                });

            migrationBuilder.CreateTable(
                name: "TB_WORK_ORDER",
                columns: table => new
                {
                    ORDER_NO = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ITEM_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    GOAL_QTY = table.Column<int>(type: "INTEGER", nullable: false),
                    STATE_FLAG = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    GOOD_QTY = table.Column<int>(type: "INTEGER", nullable: false),
                    DEFECT_QTY = table.Column<int>(type: "INTEGER", nullable: false),
                    START_DT = table.Column<DateTime>(type: "TEXT", nullable: true),
                    COMPLETE_DT = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_WORK_ORDER", x => x.ORDER_NO);
                    table.ForeignKey(
                        name: "FK_TB_WORK_ORDER_TB_ITEM_MST_ITEM_CD",
                        column: x => x.ITEM_CD,
                        principalTable: "TB_ITEM_MST",
                        principalColumn: "ITEM_CD",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TB_LOT",
                columns: table => new
                {
                    LOT_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ORDER_NO = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ITEM_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    QTY = table.Column<int>(type: "INTEGER", nullable: false),
                    STATUS = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CUR_OP_SEQ = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_LOT", x => x.LOT_ID);
                    table.ForeignKey(
                        name: "FK_TB_LOT_TB_ITEM_MST_ITEM_CD",
                        column: x => x.ITEM_CD,
                        principalTable: "TB_ITEM_MST",
                        principalColumn: "ITEM_CD",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TB_LOT_TB_WORK_ORDER_ORDER_NO",
                        column: x => x.ORDER_NO,
                        principalTable: "TB_WORK_ORDER",
                        principalColumn: "ORDER_NO",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TB_LOT_HISTORY",
                columns: table => new
                {
                    HIST_ID = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LOT_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    OP_SEQ = table.Column<int>(type: "INTEGER", nullable: false),
                    STEP_CD = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    EQP_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    TRACK_IN_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TRACK_OUT_DT = table.Column<DateTime>(type: "TEXT", nullable: true),
                    GOOD_QTY = table.Column<int>(type: "INTEGER", nullable: false),
                    DEFECT_QTY = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_LOT_HISTORY", x => x.HIST_ID);
                    table.ForeignKey(
                        name: "FK_TB_LOT_HISTORY_TB_LOT_LOT_ID",
                        column: x => x.LOT_ID,
                        principalTable: "TB_LOT",
                        principalColumn: "LOT_ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "TB_ITEM_MST",
                columns: new[] { "ITEM_CD", "IS_ACTIVE", "ITEM_NM", "ITEM_TYPE", "ROUTE_CD", "SPEC", "UNIT" },
                values: new object[,]
                {
                    { "FG-100", true, "센서 모듈", "Finished", "R-FG100", null, "EA" },
                    { "RM-PCB", true, "PCB 기판", "Raw", null, null, "EA" },
                    { "SF-BRD", true, "실장 보드", "SemiFinished", null, null, "EA" }
                });

            migrationBuilder.InsertData(
                table: "TB_ROUTE_MST",
                columns: new[] { "OP_SEQ", "ROUTE_CD", "EQP_CD", "IS_INSPECTION", "OP_CD", "OP_NM" },
                values: new object[,]
                {
                    { 10, "R-FG100", null, false, "SMT", "SMT 실장" },
                    { 20, "R-FG100", null, false, "ASSY", "조립" },
                    { 30, "R-FG100", null, true, "INSP", "최종 검사" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_ITEM_CD",
                table: "TB_LOT",
                column: "ITEM_CD");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_ORDER_NO",
                table: "TB_LOT",
                column: "ORDER_NO");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_HISTORY_LOT_ID_OP_SEQ",
                table: "TB_LOT_HISTORY",
                columns: new[] { "LOT_ID", "OP_SEQ" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TB_WORK_ORDER_ITEM_CD",
                table: "TB_WORK_ORDER",
                column: "ITEM_CD");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_LOT_HISTORY");

            migrationBuilder.DropTable(
                name: "TB_ROUTE_MST");

            migrationBuilder.DropTable(
                name: "TB_LOT");

            migrationBuilder.DropTable(
                name: "TB_WORK_ORDER");

            migrationBuilder.DropTable(
                name: "TB_ITEM_MST");
        }
    }
}
