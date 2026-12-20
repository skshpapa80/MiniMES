using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TRACK_IN_USER",
                table: "TB_LOT_HISTORY",
                type: "TEXT",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TRACK_OUT_USER",
                table: "TB_LOT_HISTORY",
                type: "TEXT",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TB_AUDIT_LOG",
                columns: table => new
                {
                    LOG_ID = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LOG_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    USER_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ACTION = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    TARGET = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    DETAIL = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_AUDIT_LOG", x => x.LOG_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TB_AUDIT_LOG_LOG_DT",
                table: "TB_AUDIT_LOG",
                column: "LOG_DT");

            migrationBuilder.CreateIndex(
                name: "IX_TB_AUDIT_LOG_USER_ID_LOG_DT",
                table: "TB_AUDIT_LOG",
                columns: new[] { "USER_ID", "LOG_DT" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_AUDIT_LOG");

            migrationBuilder.DropColumn(
                name: "TRACK_IN_USER",
                table: "TB_LOT_HISTORY");

            migrationBuilder.DropColumn(
                name: "TRACK_OUT_USER",
                table: "TB_LOT_HISTORY");
        }
    }
}
