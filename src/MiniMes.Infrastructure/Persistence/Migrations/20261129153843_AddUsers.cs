using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_USER",
                columns: table => new
                {
                    USER_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    USER_NM = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    ROLE = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    PWD_HASH = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    STAMP = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    IS_ACTIVE = table.Column<bool>(type: "INTEGER", nullable: false),
                    FAIL_CNT = table.Column<int>(type: "INTEGER", nullable: false),
                    LOCKED_UNTIL = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_USER", x => x.USER_ID);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_USER");
        }
    }
}
