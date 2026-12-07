using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LabelBatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_Project_DateCode_CartonSeq",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.AddColumn<int>(
                name: "BatchId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LotCode",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PalletSeq",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReprintOfId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Toast_LabelBatch",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Project = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Po = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DefaultCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CartonTotal = table.Column<int>(type: "int", nullable: false),
                    CartonsPerPallet = table.Column<int>(type: "int", nullable: false),
                    LotCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    WoName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CreatedBy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Toast_LabelBatch", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_BatchId_CartonSeq",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                columns: new[] { "BatchId", "CartonSeq" },
                unique: true,
                filter: "[BatchId] IS NOT NULL AND [ReprintOfId] IS NULL AND [Status] IN ('Printed', 'Pending')");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_LotCode",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                column: "LotCode");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                columns: new[] { "Project", "CartonId" });

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelBatch_Project_Po_DefaultCode",
                schema: "dbo",
                table: "Toast_LabelBatch",
                columns: new[] { "Project", "Po", "DefaultCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelBatch_WoName",
                schema: "dbo",
                table: "Toast_LabelBatch",
                column: "WoName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Toast_LabelBatch",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_BatchId_CartonSeq",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_LotCode",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropColumn(
                name: "BatchId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropColumn(
                name: "LotCode",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropColumn(
                name: "PalletSeq",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.DropColumn(
                name: "ReprintOfId",
                schema: "dbo",
                table: "Toast_LabelPrintLog");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_Project_CartonId",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                columns: new[] { "Project", "CartonId" },
                unique: true,
                filter: "[CartonId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_Project_DateCode_CartonSeq",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                columns: new[] { "Project", "DateCode", "CartonSeq" });
        }
    }
}
