using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TdsTecnologia2027.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddVendaPlanilhaUtm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PlanilhaVendaEnviadoEm",
                table: "Pedidos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UtmCampaign",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UtmContent",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UtmMedium",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UtmSource",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UtmTerm",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 150,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PlanilhaVendaEnviadoEm",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "UtmCampaign",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "UtmContent",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "UtmMedium",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "UtmSource",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "UtmTerm",
                table: "Pedidos");
        }
    }
}
