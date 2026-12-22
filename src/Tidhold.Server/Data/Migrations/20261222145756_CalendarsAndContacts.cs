using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tidhold.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class CalendarsAndContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Scope",
                table: "AppPasswords",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "PimCollections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Color = table.Column<string>(type: "TEXT", maxLength: 9, nullable: true),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false),
                    PrunedRevision = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PimCollections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PimCollections_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PimGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CollectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    GroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Right = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PimGrants", x => x.Id);
                    table.CheckConstraint("CK_PimGrants_OneGrantee", "(\"UserId\" IS NULL) <> (\"GroupId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_PimGrants_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PimGrants_Groups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "Groups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PimGrants_PimCollections_CollectionId",
                        column: x => x.CollectionId,
                        principalTable: "PimCollections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PimObjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CollectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    Uid = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                    Component = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                    StartTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    EndTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    Data = table.Column<string>(type: "TEXT", nullable: false),
                    Size = table.Column<long>(type: "INTEGER", nullable: false),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false),
                    ModifiedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PimObjects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PimObjects_PimCollections_CollectionId",
                        column: x => x.CollectionId,
                        principalTable: "PimCollections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PimRemovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CollectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false),
                    RemovedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PimRemovals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PimRemovals_PimCollections_CollectionId",
                        column: x => x.CollectionId,
                        principalTable: "PimCollections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PimCollections_OneDefault",
                table: "PimCollections",
                columns: new[] { "OwnerId", "Kind" },
                unique: true,
                filter: "\"IsDefault\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_PimCollections_OwnerId",
                table: "PimCollections",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_PimGrants_CollectionId_GroupId",
                table: "PimGrants",
                columns: new[] { "CollectionId", "GroupId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PimGrants_CollectionId_UserId",
                table: "PimGrants",
                columns: new[] { "CollectionId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PimGrants_GroupId",
                table: "PimGrants",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_PimGrants_UserId",
                table: "PimGrants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_PimObjects_CollectionId_Name",
                table: "PimObjects",
                columns: new[] { "CollectionId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PimObjects_CollectionId_Revision",
                table: "PimObjects",
                columns: new[] { "CollectionId", "Revision" });

            migrationBuilder.CreateIndex(
                name: "IX_PimObjects_CollectionId_Uid",
                table: "PimObjects",
                columns: new[] { "CollectionId", "Uid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PimRemovals_CollectionId_Name",
                table: "PimRemovals",
                columns: new[] { "CollectionId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_PimRemovals_CollectionId_Revision",
                table: "PimRemovals",
                columns: new[] { "CollectionId", "Revision" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PimGrants");

            migrationBuilder.DropTable(
                name: "PimObjects");

            migrationBuilder.DropTable(
                name: "PimRemovals");

            migrationBuilder.DropTable(
                name: "PimCollections");

            migrationBuilder.DropColumn(
                name: "Scope",
                table: "AppPasswords");
        }
    }
}
