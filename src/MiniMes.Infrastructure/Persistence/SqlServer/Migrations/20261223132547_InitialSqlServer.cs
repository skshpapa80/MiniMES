using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MiniMes.Infrastructure.Persistence.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class InitialSqlServer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_AUDIT_LOG",
                columns: table => new
                {
                    LOG_ID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LOG_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    USER_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ACTION = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    TARGET = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    DETAIL = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_AUDIT_LOG", x => x.LOG_ID);
                });

            migrationBuilder.CreateTable(
                name: "TB_DEFECT_CODE",
                columns: table => new
                {
                    DEFECT_CD = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    DEFECT_NM = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_BIN2"),
                    USE_YN = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_DEFECT_CODE", x => x.DEFECT_CD);
                });

            migrationBuilder.CreateTable(
                name: "TB_EQUIPMENT",
                columns: table => new
                {
                    EQP_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    EQP_NM = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_BIN2"),
                    KEY_HASH = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    STAMP = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false, collation: "Latin1_General_100_BIN2"),
                    IS_ACTIVE = table.Column<bool>(type: "bit", nullable: false),
                    FAULT = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true, collation: "Latin1_General_100_BIN2"),
                    FAULT_DT = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_EQUIPMENT", x => x.EQP_CD);
                });

            migrationBuilder.CreateTable(
                name: "TB_EQUIPMENT_EVENT",
                columns: table => new
                {
                    EQP_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    MESSAGE_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EVENT_TYPE = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    EVENT_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RECEIVED_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LOT_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true, collation: "Latin1_General_100_BIN2"),
                    DETAIL = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true, collation: "Latin1_General_100_BIN2"),
                    ERROR = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_EQUIPMENT_EVENT", x => new { x.EQP_CD, x.MESSAGE_ID });
                });

            migrationBuilder.CreateTable(
                name: "TB_ITEM_MST",
                columns: table => new
                {
                    ITEM_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ITEM_NM = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    SPEC = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true, collation: "Latin1_General_100_BIN2"),
                    ITEM_TYPE = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    UNIT = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ROUTE_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true, collation: "Latin1_General_100_BIN2"),
                    IS_ACTIVE = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_ITEM_MST", x => x.ITEM_CD);
                });

            migrationBuilder.CreateTable(
                name: "TB_PLANNED_STOP",
                columns: table => new
                {
                    STOP_ID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FROM_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TO_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EQP_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true, collation: "Latin1_General_100_BIN2"),
                    REASON = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_PLANNED_STOP", x => x.STOP_ID);
                });

            migrationBuilder.CreateTable(
                name: "TB_ROUTE_MST",
                columns: table => new
                {
                    ROUTE_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OP_SEQ = table.Column<int>(type: "int", nullable: false),
                    OP_CD = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OP_NM = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    EQP_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true, collation: "Latin1_General_100_BIN2"),
                    IS_INSPECTION = table.Column<bool>(type: "bit", nullable: false),
                    STD_SEC = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_ROUTE_MST", x => new { x.ROUTE_CD, x.OP_SEQ });
                });

            migrationBuilder.CreateTable(
                name: "TB_SPECIAL_DAY",
                columns: table => new
                {
                    WORK_DT = table.Column<DateOnly>(type: "date", nullable: false),
                    DAY_NM = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_BIN2"),
                    START_TM = table.Column<TimeOnly>(type: "time", nullable: true),
                    END_TM = table.Column<TimeOnly>(type: "time", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_SPECIAL_DAY", x => x.WORK_DT);
                });

            migrationBuilder.CreateTable(
                name: "TB_USER",
                columns: table => new
                {
                    USER_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    USER_NM = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ROLE = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PWD_HASH = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    STAMP = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false, collation: "Latin1_General_100_BIN2"),
                    IS_ACTIVE = table.Column<bool>(type: "bit", nullable: false),
                    FAIL_CNT = table.Column<int>(type: "int", nullable: false),
                    LOCKED_UNTIL = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_USER", x => x.USER_ID);
                });

            migrationBuilder.CreateTable(
                name: "TB_WORK_BREAK",
                columns: table => new
                {
                    BREAK_ID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BREAK_NM = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_BIN2"),
                    START_TM = table.Column<TimeOnly>(type: "time", nullable: false),
                    END_TM = table.Column<TimeOnly>(type: "time", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_WORK_BREAK", x => x.BREAK_ID);
                });

            migrationBuilder.CreateTable(
                name: "TB_WORK_PATTERN",
                columns: table => new
                {
                    DAY_OF_WEEK = table.Column<int>(type: "int", nullable: false),
                    WORK_YN = table.Column<bool>(type: "bit", nullable: false),
                    START_TM = table.Column<TimeOnly>(type: "time", nullable: false),
                    END_TM = table.Column<TimeOnly>(type: "time", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_WORK_PATTERN", x => x.DAY_OF_WEEK);
                });

            migrationBuilder.CreateTable(
                name: "TB_BOM",
                columns: table => new
                {
                    PARENT_ITEM_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OP_SEQ = table.Column<int>(type: "int", nullable: false),
                    CHILD_ITEM_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    QTY_PER = table.Column<int>(type: "int", nullable: false)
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
                    MAT_LOT_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ITEM_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    SUPPLIER_LOT = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true, collation: "Latin1_General_100_BIN2"),
                    RECEIVED_QTY = table.Column<int>(type: "int", nullable: false),
                    RECEIVED_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    REMAIN_QTY = table.Column<int>(type: "int", nullable: false)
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
                name: "TB_WORK_ORDER",
                columns: table => new
                {
                    ORDER_NO = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ITEM_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    GOAL_QTY = table.Column<int>(type: "int", nullable: false),
                    STATE_FLAG = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    GOOD_QTY = table.Column<int>(type: "int", nullable: false),
                    DEFECT_QTY = table.Column<int>(type: "int", nullable: false),
                    VERSION = table.Column<int>(type: "int", nullable: false),
                    START_DT = table.Column<DateTime>(type: "datetime2", nullable: true),
                    COMPLETE_DT = table.Column<DateTime>(type: "datetime2", nullable: true)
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
                    LOT_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ORDER_NO = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ITEM_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    QTY = table.Column<int>(type: "int", nullable: false),
                    STATUS = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    CUR_OP_SEQ = table.Column<int>(type: "int", nullable: false)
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
                name: "TB_LOT_DEFECT",
                columns: table => new
                {
                    LOT_DEFECT_ID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LOT_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OP_SEQ = table.Column<int>(type: "int", nullable: false),
                    DEFECT_CD = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    QTY = table.Column<int>(type: "int", nullable: false)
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

            migrationBuilder.CreateTable(
                name: "TB_LOT_HISTORY",
                columns: table => new
                {
                    HIST_ID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LOT_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OP_SEQ = table.Column<int>(type: "int", nullable: false),
                    STEP_CD = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    EQP_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true, collation: "Latin1_General_100_BIN2"),
                    TRACK_IN_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TRACK_OUT_DT = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GOOD_QTY = table.Column<int>(type: "int", nullable: false),
                    DEFECT_QTY = table.Column<int>(type: "int", nullable: false),
                    TRACK_IN_USER = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true, collation: "Latin1_General_100_BIN2"),
                    TRACK_OUT_USER = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true, collation: "Latin1_General_100_BIN2")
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

            migrationBuilder.CreateTable(
                name: "TB_LOT_MATERIAL",
                columns: table => new
                {
                    LOT_MAT_ID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LOT_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OP_SEQ = table.Column<int>(type: "int", nullable: false),
                    MAT_LOT_ID = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ITEM_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    QTY = table.Column<int>(type: "int", nullable: false)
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
                columns: new[] { "OP_SEQ", "ROUTE_CD", "EQP_CD", "IS_INSPECTION", "OP_CD", "OP_NM", "STD_SEC" },
                values: new object[,]
                {
                    { 10, "R-FG100", null, false, "SMT", "SMT 실장", 20.0 },
                    { 20, "R-FG100", null, false, "ASSY", "조립", 30.0 },
                    { 30, "R-FG100", null, true, "INSP", "최종 검사", 15.0 }
                });

            migrationBuilder.InsertData(
                table: "TB_WORK_BREAK",
                columns: new[] { "BREAK_ID", "END_TM", "BREAK_NM", "START_TM" },
                values: new object[] { 1, new TimeOnly(13, 0, 0), "점심", new TimeOnly(12, 0, 0) });

            migrationBuilder.InsertData(
                table: "TB_WORK_PATTERN",
                columns: new[] { "DAY_OF_WEEK", "END_TM", "WORK_YN", "START_TM" },
                values: new object[,]
                {
                    { 0, new TimeOnly(18, 0, 0), false, new TimeOnly(9, 0, 0) },
                    { 1, new TimeOnly(18, 0, 0), true, new TimeOnly(9, 0, 0) },
                    { 2, new TimeOnly(18, 0, 0), true, new TimeOnly(9, 0, 0) },
                    { 3, new TimeOnly(18, 0, 0), true, new TimeOnly(9, 0, 0) },
                    { 4, new TimeOnly(18, 0, 0), true, new TimeOnly(9, 0, 0) },
                    { 5, new TimeOnly(18, 0, 0), true, new TimeOnly(9, 0, 0) },
                    { 6, new TimeOnly(18, 0, 0), false, new TimeOnly(9, 0, 0) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_TB_AUDIT_LOG_LOG_DT",
                table: "TB_AUDIT_LOG",
                column: "LOG_DT");

            migrationBuilder.CreateIndex(
                name: "IX_TB_AUDIT_LOG_USER_ID_LOG_DT",
                table: "TB_AUDIT_LOG",
                columns: new[] { "USER_ID", "LOG_DT" });

            migrationBuilder.CreateIndex(
                name: "IX_TB_BOM_CHILD_ITEM_CD",
                table: "TB_BOM",
                column: "CHILD_ITEM_CD");

            migrationBuilder.CreateIndex(
                name: "IX_TB_EQUIPMENT_EVENT_RECEIVED_DT",
                table: "TB_EQUIPMENT_EVENT",
                column: "RECEIVED_DT");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_ITEM_CD",
                table: "TB_LOT",
                column: "ITEM_CD");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_ORDER_NO",
                table: "TB_LOT",
                column: "ORDER_NO");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_DEFECT_DEFECT_CD",
                table: "TB_LOT_DEFECT",
                column: "DEFECT_CD");

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_DEFECT_LOT_ID_OP_SEQ_DEFECT_CD",
                table: "TB_LOT_DEFECT",
                columns: new[] { "LOT_ID", "OP_SEQ", "DEFECT_CD" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TB_LOT_HISTORY_LOT_ID_OP_SEQ",
                table: "TB_LOT_HISTORY",
                columns: new[] { "LOT_ID", "OP_SEQ" },
                unique: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_TB_WORK_ORDER_ITEM_CD",
                table: "TB_WORK_ORDER",
                column: "ITEM_CD");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_AUDIT_LOG");

            migrationBuilder.DropTable(
                name: "TB_BOM");

            migrationBuilder.DropTable(
                name: "TB_EQUIPMENT");

            migrationBuilder.DropTable(
                name: "TB_EQUIPMENT_EVENT");

            migrationBuilder.DropTable(
                name: "TB_LOT_DEFECT");

            migrationBuilder.DropTable(
                name: "TB_LOT_HISTORY");

            migrationBuilder.DropTable(
                name: "TB_LOT_MATERIAL");

            migrationBuilder.DropTable(
                name: "TB_PLANNED_STOP");

            migrationBuilder.DropTable(
                name: "TB_ROUTE_MST");

            migrationBuilder.DropTable(
                name: "TB_SPECIAL_DAY");

            migrationBuilder.DropTable(
                name: "TB_USER");

            migrationBuilder.DropTable(
                name: "TB_WORK_BREAK");

            migrationBuilder.DropTable(
                name: "TB_WORK_PATTERN");

            migrationBuilder.DropTable(
                name: "TB_DEFECT_CODE");

            migrationBuilder.DropTable(
                name: "TB_LOT");

            migrationBuilder.DropTable(
                name: "TB_MATERIAL_LOT");

            migrationBuilder.DropTable(
                name: "TB_WORK_ORDER");

            migrationBuilder.DropTable(
                name: "TB_ITEM_MST");
        }
    }
}
