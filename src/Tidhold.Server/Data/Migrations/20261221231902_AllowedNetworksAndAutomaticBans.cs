using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tidhold.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AllowedNetworksAndAutomaticBans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsAutomatic",
                table: "BlockedNetworks",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "LockoutWindow",
                table: "BlockedNetworks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Lockouts",
                table: "BlockedNetworks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AllowedNetworks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    List = table.Column<int>(type: "INTEGER", nullable: false),
                    Network = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AllowedNetworks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BlockedNetworks_ExpiresAt",
                table: "BlockedNetworks",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_AllowedNetworks_List_Network",
                table: "AllowedNetworks",
                columns: new[] { "List", "Network" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AllowedNetworks");

            migrationBuilder.DropIndex(
                name: "IX_BlockedNetworks_ExpiresAt",
                table: "BlockedNetworks");

            migrationBuilder.DropColumn(
                name: "IsAutomatic",
                table: "BlockedNetworks");

            migrationBuilder.DropColumn(
                name: "LockoutWindow",
                table: "BlockedNetworks");

            migrationBuilder.DropColumn(
                name: "Lockouts",
                table: "BlockedNetworks");
        }
    }
}
