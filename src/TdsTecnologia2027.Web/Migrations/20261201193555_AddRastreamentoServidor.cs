using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TdsTecnologia2027.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddRastreamentoServidor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClienteIp",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClienteUserAgent",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EnvioServerTentativas",
                table: "Pedidos",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Fbc",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Fbp",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "Ga4MpEnviadoEm",
                table: "Pedidos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GaClientId",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MetaCapiEnviadoEm",
                table: "Pedidos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrigemUrl",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetornoToken",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Ga4ApiSecret",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Ga4MeasurementId",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MetaAccessToken",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MetaPixelId",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MetaTestEventCode",
                table: "ConfiguracoesLoja",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RastreamentoServidorAtivo",
                table: "ConfiguracoesLoja",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClienteIp",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "ClienteUserAgent",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "EnvioServerTentativas",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "Fbc",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "Fbp",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "Ga4MpEnviadoEm",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "GaClientId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "MetaCapiEnviadoEm",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "OrigemUrl",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "RetornoToken",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "Ga4ApiSecret",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "Ga4MeasurementId",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "MetaAccessToken",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "MetaPixelId",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "MetaTestEventCode",
                table: "ConfiguracoesLoja");

            migrationBuilder.DropColumn(
                name: "RastreamentoServidorAtivo",
                table: "ConfiguracoesLoja");
        }
    }
}
