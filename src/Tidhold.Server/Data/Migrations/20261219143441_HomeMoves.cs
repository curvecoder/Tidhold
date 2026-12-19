using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tidhold.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class HomeMoves : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HomeMoves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceLocationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceFolder = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    TargetLocationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    State = table.Column<int>(type: "INTEGER", nullable: false),
                    BytesTotal = table.Column<long>(type: "INTEGER", nullable: false),
                    BytesCopied = table.Column<long>(type: "INTEGER", nullable: false),
                    Error = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: true),
                    OldCopyKept = table.Column<bool>(type: "INTEGER", nullable: false),
                    RequestedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    FinishedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HomeMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HomeMoves_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_HomeMoves_StorageLocations_SourceLocationId",
                        column: x => x.SourceLocationId,
                        principalTable: "StorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_HomeMoves_StorageLocations_TargetLocationId",
                        column: x => x.TargetLocationId,
                        principalTable: "StorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HomeMoves_RequestedAt",
                table: "HomeMoves",
                column: "RequestedAt");

            migrationBuilder.CreateIndex(
                name: "IX_HomeMoves_SourceLocationId",
                table: "HomeMoves",
                column: "SourceLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_HomeMoves_TargetLocationId",
                table: "HomeMoves",
                column: "TargetLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_HomeMoves_UserId",
                table: "HomeMoves",
                column: "UserId",
                unique: true,
                filter: "\"State\" <= 2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HomeMoves");
        }
    }
}
