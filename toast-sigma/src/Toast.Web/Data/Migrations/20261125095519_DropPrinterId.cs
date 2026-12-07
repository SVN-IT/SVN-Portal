using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropPrinterId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Toast_Package_Toast_Printer_PrinterId",
                schema: "dbo",
                table: "Toast_Package");

            migrationBuilder.DropForeignKey(
                name: "FK_Toast_SessionConfirm_Toast_Printer_PrinterId",
                schema: "dbo",
                table: "Toast_SessionConfirm");

            migrationBuilder.DropIndex(
                name: "IX_Toast_SessionConfirm_PrinterId",
                schema: "dbo",
                table: "Toast_SessionConfirm");

            migrationBuilder.DropIndex(
                name: "IX_Toast_Package_PrinterId",
                schema: "dbo",
                table: "Toast_Package");

            migrationBuilder.DropColumn(
                name: "PrinterId",
                schema: "dbo",
                table: "Toast_SessionConfirm");

            migrationBuilder.DropColumn(
                name: "PrinterId",
                schema: "dbo",
                table: "Toast_Package");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PrinterId",
                schema: "dbo",
                table: "Toast_SessionConfirm",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PrinterId",
                schema: "dbo",
                table: "Toast_Package",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Toast_SessionConfirm_PrinterId",
                schema: "dbo",
                table: "Toast_SessionConfirm",
                column: "PrinterId");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_Package_PrinterId",
                schema: "dbo",
                table: "Toast_Package",
                column: "PrinterId");

            migrationBuilder.AddForeignKey(
                name: "FK_Toast_Package_Toast_Printer_PrinterId",
                schema: "dbo",
                table: "Toast_Package",
                column: "PrinterId",
                principalSchema: "dbo",
                principalTable: "Toast_Printer",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Toast_SessionConfirm_Toast_Printer_PrinterId",
                schema: "dbo",
                table: "Toast_SessionConfirm",
                column: "PrinterId",
                principalSchema: "dbo",
                principalTable: "Toast_Printer",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
