using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LabelPrintLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Toast_LabelPrintLog",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Project = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    WoName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DefaultCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    TemplateId = table.Column<int>(type: "int", nullable: false),
                    TemplateVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DateCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    CartonSeq = table.Column<int>(type: "int", nullable: true),
                    CartonId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PalletId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Qty = table.Column<int>(type: "int", nullable: true),
                    Po = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Copies = table.Column<int>(type: "int", nullable: false),
                    EmployeeCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    EmployeeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PrintTarget = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PrintError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Values = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PrintedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Toast_LabelPrintLog", x => x.Id);
                });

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

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_Project_DefaultCode",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                columns: new[] { "Project", "DefaultCode" });

            migrationBuilder.CreateIndex(
                name: "IX_Toast_LabelPrintLog_WoName",
                schema: "dbo",
                table: "Toast_LabelPrintLog",
                column: "WoName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Toast_LabelPrintLog",
                schema: "dbo");
        }
    }
}
