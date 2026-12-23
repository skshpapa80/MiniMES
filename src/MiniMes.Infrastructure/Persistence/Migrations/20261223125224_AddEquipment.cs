using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniMes.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEquipment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TB_EQUIPMENT",
                columns: table => new
                {
                    EQP_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    EQP_NM = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    KEY_HASH = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    STAMP = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    IS_ACTIVE = table.Column<bool>(type: "INTEGER", nullable: false),
                    FAULT = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    FAULT_DT = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_EQUIPMENT", x => x.EQP_CD);
                });

            migrationBuilder.CreateTable(
                name: "TB_EQUIPMENT_EVENT",
                columns: table => new
                {
                    EQP_CD = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    MESSAGE_ID = table.Column<Guid>(type: "TEXT", nullable: false),
                    EVENT_TYPE = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    EVENT_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RECEIVED_DT = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LOT_ID = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    DETAIL = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ERROR = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TB_EQUIPMENT_EVENT", x => new { x.EQP_CD, x.MESSAGE_ID });
                });

            migrationBuilder.CreateIndex(
                name: "IX_TB_EQUIPMENT_EVENT_RECEIVED_DT",
                table: "TB_EQUIPMENT_EVENT",
                column: "RECEIVED_DT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TB_EQUIPMENT");

            migrationBuilder.DropTable(
                name: "TB_EQUIPMENT_EVENT");
        }
    }
}
