using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class PackageInputLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InputLogPrevIds",
                schema: "dbo",
                table: "Toast_Package",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InputLogConfirmId",
                schema: "dbo",
                table: "Toast_Package",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InputLogPrevIds",
                schema: "dbo",
                table: "Toast_Package");

            migrationBuilder.DropColumn(
                name: "InputLogConfirmId",
                schema: "dbo",
                table: "Toast_Package");
        }
    }
}
