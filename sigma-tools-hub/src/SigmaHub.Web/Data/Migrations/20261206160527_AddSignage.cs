using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SigmaHub.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSignage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Hub_Media",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    StoredFile = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Width = table.Column<int>(type: "int", nullable: true),
                    Height = table.Column<int>(type: "int", nullable: true),
                    DurationSec = table.Column<double>(type: "float", nullable: true),
                    Tags = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    HasThumb = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hub_Media", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Hub_Playlist",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ImageSeconds = table.Column<int>(type: "int", nullable: false),
                    Transition = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Background = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hub_Playlist", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Hub_PlaylistItem",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PlaylistId = table.Column<int>(type: "int", nullable: false),
                    MediaId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    DurationSec = table.Column<int>(type: "int", nullable: true),
                    Fit = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Muted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hub_PlaylistItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Hub_PlaylistItem_Hub_Media_MediaId",
                        column: x => x.MediaId,
                        principalSchema: "dbo",
                        principalTable: "Hub_Media",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Hub_PlaylistItem_Hub_Playlist_PlaylistId",
                        column: x => x.PlaylistId,
                        principalSchema: "dbo",
                        principalTable: "Hub_Playlist",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Hub_Screen",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Location = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PlaylistId = table.Column<int>(type: "int", nullable: true),
                    LastSeenAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NowPlaying = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UserAgent = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ReloadAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hub_Screen", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Hub_Screen_Hub_Playlist_PlaylistId",
                        column: x => x.PlaylistId,
                        principalSchema: "dbo",
                        principalTable: "Hub_Playlist",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Hub_Media_StoredFile",
                schema: "dbo",
                table: "Hub_Media",
                column: "StoredFile",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Hub_PlaylistItem_MediaId",
                schema: "dbo",
                table: "Hub_PlaylistItem",
                column: "MediaId");

            migrationBuilder.CreateIndex(
                name: "IX_Hub_PlaylistItem_PlaylistId_SortOrder",
                schema: "dbo",
                table: "Hub_PlaylistItem",
                columns: new[] { "PlaylistId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_Hub_Screen_PlaylistId",
                schema: "dbo",
                table: "Hub_Screen",
                column: "PlaylistId");

            migrationBuilder.CreateIndex(
                name: "IX_Hub_Screen_TokenHash",
                schema: "dbo",
                table: "Hub_Screen",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Hub_PlaylistItem",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Hub_Screen",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Hub_Media",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Hub_Playlist",
                schema: "dbo");
        }
    }
}
