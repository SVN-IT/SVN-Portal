using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class LabelTemplateDesign : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "DesignFile",
                schema: "dbo",
                table: "Toast_LabelTemplate",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DesignFileName",
                schema: "dbo",
                table: "Toast_LabelTemplate",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DesignFile",
                schema: "dbo",
                table: "Toast_LabelTemplate");

            migrationBuilder.DropColumn(
                name: "DesignFileName",
                schema: "dbo",
                table: "Toast_LabelTemplate");
        }
    }
}
