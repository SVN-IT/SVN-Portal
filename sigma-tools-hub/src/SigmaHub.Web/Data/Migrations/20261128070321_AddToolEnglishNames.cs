using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SigmaHub.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddToolEnglishNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GroupNameEn",
                schema: "dbo",
                table: "Hub_Tool",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "dbo",
                table: "Hub_Tool",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GroupNameEn",
                schema: "dbo",
                table: "Hub_Tool");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "dbo",
                table: "Hub_Tool");
        }
    }
}
