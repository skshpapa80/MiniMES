using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStandardTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "STD_SEC",
                table: "TB_ROUTE_MST",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.UpdateData(
                table: "TB_ROUTE_MST",
                keyColumns: new[] { "OP_SEQ", "ROUTE_CD" },
                keyValues: new object[] { 10, "R-FG100" },
                column: "STD_SEC",
                value: 20.0);

            migrationBuilder.UpdateData(
                table: "TB_ROUTE_MST",
                keyColumns: new[] { "OP_SEQ", "ROUTE_CD" },
                keyValues: new object[] { 20, "R-FG100" },
                column: "STD_SEC",
                value: 30.0);

            migrationBuilder.UpdateData(
                table: "TB_ROUTE_MST",
                keyColumns: new[] { "OP_SEQ", "ROUTE_CD" },
                keyValues: new object[] { 30, "R-FG100" },
                column: "STD_SEC",
                value: 15.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "STD_SEC",
                table: "TB_ROUTE_MST");
        }
    }
}
