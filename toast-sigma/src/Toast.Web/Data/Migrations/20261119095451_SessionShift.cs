using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Toast.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class SessionShift : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CloseAt",
                schema: "dbo",
                table: "Toast_Session",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Shift",
                schema: "dbo",
                table: "Toast_Session",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CloseAt",
                schema: "dbo",
                table: "Toast_Session");

            migrationBuilder.DropColumn(
                name: "Shift",
                schema: "dbo",
                table: "Toast_Session");
        }
    }
}
