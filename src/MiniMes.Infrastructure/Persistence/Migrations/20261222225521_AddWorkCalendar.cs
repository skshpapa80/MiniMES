using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkCalendar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_PLANNED_STOP",
                columns: table => new
                {
                    STOP_ID = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FROM_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TO_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EQP_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    REASON = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_PLANNED_STOP", x => x.STOP_ID);
                });

            migrationBuilder.CreateTable(
                name: "TB_SPECIAL_DAY",
                columns: table => new
                {
                    WORK_DT = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    DAY_NM = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    START_TM = table.Column<TimeOnly>(type: "TEXT", nullable: true),
                    END_TM = table.Column<TimeOnly>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_SPECIAL_DAY", x => x.WORK_DT);
                });

            migrationBuilder.CreateTable(
                name: "TB_WORK_BREAK",
                columns: table => new
                {
                    BREAK_ID = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BREAK_NM = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    START_TM = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    END_TM = table.Column<TimeOnly>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_WORK_BREAK", x => x.BREAK_ID);
                });

            migrationBuilder.CreateTable(
                name: "TB_WORK_PATTERN",
                columns: table => new
                {
                    DAY_OF_WEEK = table.Column<int>(type: "INTEGER", nullable: false),
                    WORK_YN = table.Column<bool>(type: "INTEGER", nullable: false),
                    START_TM = table.Column<TimeOnly>(type: "TEXT", nullable: false),
                    END_TM = table.Column<TimeOnly>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_WORK_PATTERN", x => x.DAY_OF_WEEK);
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_PLANNED_STOP");

            migrationBuilder.DropTable(
                name: "TB_SPECIAL_DAY");

            migrationBuilder.DropTable(
                name: "TB_WORK_BREAK");

            migrationBuilder.DropTable(
                name: "TB_WORK_PATTERN");
        }
    }
}
