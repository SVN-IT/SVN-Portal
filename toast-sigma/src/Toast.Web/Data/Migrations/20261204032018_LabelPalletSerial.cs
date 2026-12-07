using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LabelPalletSerial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.AddColumn<int>(
                name: "LabelPalletId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Toast_LabelCounter",
                schema: "dbo",
                columns: table => new
                {
                    Project = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Prefix = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Last = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Toast_LabelCounter", x => new { x.Project, x.Prefix });
                });

            migrationBuilder.CreateTable(
                name: "Toast_LabelPallet",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Project = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PalletId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Po = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DefaultCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: false),
                    Cartons = table.Column<int>(type: "int", nullable: false),
                    DateCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    WoName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedBy = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Toast_LabelPallet", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_LabelPalletId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                column: "LabelPalletId");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                columns: new[] { "Project", "CartonId" },
                unique: true,
                filter: "[LabelPalletId] IS NOT NULL AND [ReprintOfId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPallet_Po",
                schema: "dbo",
                table: "Toast_LabelPallet",
                column: "Po");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPallet_Project_PalletId",
                schema: "dbo",
                table: "Toast_LabelPallet",
                columns: new[] { "Project", "PalletId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPallet_Project_Po_DefaultCode",
                schema: "dbo",
                table: "Toast_LabelPallet",
                columns: new[] { "Project", "Po", "DefaultCode" },
                unique: true,
                filter: "[ClosedAt] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Toast_LabelPrintLog_Toast_LabelPallet_LabelPalletId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                column: "LabelPalletId",
                principalSchema: "dbo",
                principalTable: "Toast_LabelPallet",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Toast_LabelPrintLog_Toast_LabelPallet_LabelPalletId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropTable(
                name: "Toast_LabelCounter",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Toast_LabelPallet",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_LabelPalletId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropColumn(
                name: "LabelPalletId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                columns: new[] { "Project", "CartonId" });
        }
    }
}
