using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tidhold.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DropLimitBytes",
                table: "PublicLinks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DroppedBytes",
                table: "PublicLinks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "DroppedFiles",
                table: "PublicLinks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsDrop",
                table: "PublicLinks",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DropLimitBytes",
                table: "PublicLinks");

            migrationBuilder.DropColumn(
                name: "DroppedBytes",
                table: "PublicLinks");

            migrationBuilder.DropColumn(
                name: "DroppedFiles",
                table: "PublicLinks");

            migrationBuilder.DropColumn(
                name: "IsDrop",
                table: "PublicLinks");
        }
    }
}
