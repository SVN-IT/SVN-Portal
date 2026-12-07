using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class SessionEdit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EditedLotId",
                schema: "dbo",
                table: "Toast_SessionConfirm",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EditedPo",
                schema: "dbo",
                table: "Toast_SessionConfirm",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EditedLotId",
                schema: "dbo",
                table: "Toast_SessionConfirm");

            migrationBuilder.DropColumn(
                name: "EditedPo",
                schema: "dbo",
                table: "Toast_SessionConfirm");
        }
    }
}
