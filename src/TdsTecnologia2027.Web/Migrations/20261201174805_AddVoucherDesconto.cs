using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TdsTecnologia2027.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddVoucherDesconto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "CursoOnlineId",
                table: "Vouchers",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<int>(
                name: "DescontoPercentual",
                table: "Vouchers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Tipo",
                table: "Vouchers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CupomCodigo",
                table: "Pedidos",
                type: "TEXT",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DescontoValor",
                table: "Pedidos",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VoucherId",
                table: "Pedidos",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pedidos_VoucherId",
                table: "Pedidos",
                column: "VoucherId");

            migrationBuilder.AddForeignKey(
                name: "FK_Pedidos_Vouchers_VoucherId",
                table: "Pedidos",
                column: "VoucherId",
                principalTable: "Vouchers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Pedidos_Vouchers_VoucherId",
                table: "Pedidos");

            migrationBuilder.DropIndex(
                name: "IX_Pedidos_VoucherId",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "DescontoPercentual",
                table: "Vouchers");

            migrationBuilder.DropColumn(
                name: "Tipo",
                table: "Vouchers");

            migrationBuilder.DropColumn(
                name: "CupomCodigo",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "DescontoValor",
                table: "Pedidos");

            migrationBuilder.DropColumn(
                name: "VoucherId",
                table: "Pedidos");

            migrationBuilder.AlterColumn<int>(
                name: "CursoOnlineId",
                table: "Vouchers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);
        }
    }
}
