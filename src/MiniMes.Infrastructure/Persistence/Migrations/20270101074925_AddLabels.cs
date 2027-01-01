using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.Migrations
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
                type: "TEXT",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            // 이미 등록한 원자재의 입고일은 등록한 날로 채운다
            migrationBuilder.Sql("UPDATE TB_MATERIAL_LOT SET RECEIVED_DATE = date(RECEIVED_DT)");

            migrationBuilder.CreateTable(
                name: "TB_LABEL_ISSUE",
                columns: table => new
                {
                    LABEL_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ISSUE_NO = table.Column<int>(type: "INTEGER", nullable: false),
                    REASON = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ISSUED_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ISSUED_BY = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false)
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
