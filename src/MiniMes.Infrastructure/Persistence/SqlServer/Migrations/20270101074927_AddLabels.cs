using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class AddLabels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "RECEIVED_DATE",
                table: "TB_MATERIAL_LOT",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            // 이미 등록한 원자재의 입고일은 등록한 날로 채운다
            migrationBuilder.Sql("UPDATE TB_MATERIAL_LOT SET RECEIVED_DATE = CAST(RECEIVED_DT AS date)");

            migrationBuilder.CreateTable(
                name: "TB_LABEL_ISSUE",
                columns: table => new
                {
                    LABEL_CD = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ISSUE_NO = table.Column<int>(type: "int", nullable: false),
                    REASON = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true, collation: "Latin1_General_100_BIN2"),
                    ISSUED_DT = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ISSUED_BY = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_LABEL_ISSUE", x => new { x.LABEL_CD, x.ISSUE_NO });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_LABEL_ISSUE");

            migrationBuilder.DropColumn(
                name: "RECEIVED_DATE",
                table: "TB_MATERIAL_LOT");
        }
    }
}
