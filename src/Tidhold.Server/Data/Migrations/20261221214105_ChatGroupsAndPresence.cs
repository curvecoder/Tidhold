using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tidhold.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChatGroupsAndPresence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // SQLite adds a foreign key to an existing table only by rebuilding it, which EF Core runs outside the migration's
            // transaction. A nullable column can carry its foreign key in ADD COLUMN instead, which stays in the transaction.
            migrationBuilder.Sql(
                "ALTER TABLE \"Conversations\" ADD \"CreatorId\" TEXT NULL "
                + "CONSTRAINT \"FK_Conversations_AspNetUsers_CreatorId\" REFERENCES \"AspNetUsers\" (\"Id\") ON DELETE SET NULL;");

            migrationBuilder.AddColumn<long>(
                name: "LeftAt",
                table: "ConversationMembers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "State",
                table: "ConversationMembers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "ChatMessages",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                "ALTER TABLE \"ChatMessages\" ADD \"SubjectId\" TEXT NULL "
                + "CONSTRAINT \"FK_ChatMessages_AspNetUsers_SubjectId\" REFERENCES \"AspNetUsers\" (\"Id\") ON DELETE SET NULL;");

            migrationBuilder.AddColumn<bool>(
                name: "HidesPresence",
                table: "AspNetUsers",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_CreatorId",
                table: "Conversations",
                column: "CreatorId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_SubjectId",
                table: "ChatMessages",
                column: "SubjectId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ChatMessages_AspNetUsers_SubjectId",
                table: "ChatMessages");

            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_AspNetUsers_CreatorId",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_CreatorId",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_ChatMessages_SubjectId",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "CreatorId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "LeftAt",
                table: "ConversationMembers");

            migrationBuilder.DropColumn(
                name: "State",
                table: "ConversationMembers");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "SubjectId",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "HidesPresence",
                table: "AspNetUsers");
        }
    }
}
