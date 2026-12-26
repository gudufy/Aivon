using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225115950_AddTenantOrganizations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Organizations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ParentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Code = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Sort = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Organizations", x => x.Id);
                table.UniqueConstraint("AK_Organizations_TenantId_Id", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_Organizations_ParentNotSelf", "[ParentId] IS NULL OR [ParentId] <> [Id]");
                table.ForeignKey(
                    name: "FK_Organizations_Organizations_TenantId_ParentId",
                    columns: x => new { x.TenantId, x.ParentId },
                    principalTable: "Organizations",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Organizations_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationMembers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Position = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                IsPrimary = table.Column<bool>(type: "bit", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                LeftAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationMembers", x => x.Id);
                table.UniqueConstraint("AK_OrganizationMembers_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_OrganizationMembers_Organizations_TenantId_OrganizationId",
                    columns: x => new { x.TenantId, x.OrganizationId },
                    principalTable: "Organizations",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_OrganizationMembers_TenantMemberships_TenantId_UserId",
                    columns: x => new { x.TenantId, x.UserId },
                    principalTable: "TenantMemberships",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationRelations",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AncestorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DescendantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Depth = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationRelations", x => new { x.TenantId, x.AncestorId, x.DescendantId });
                table.CheckConstraint("CK_OrganizationRelations_Depth", "[Depth] >= 0");
                table.ForeignKey(
                    name: "FK_OrganizationRelations_Organizations_TenantId_AncestorId",
                    columns: x => new { x.TenantId, x.AncestorId },
                    principalTable: "Organizations",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_OrganizationRelations_Organizations_TenantId_DescendantId",
                    columns: x => new { x.TenantId, x.DescendantId },
                    principalTable: "Organizations",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationMembers_TenantId_OrganizationId_UserId",
            table: "OrganizationMembers",
            columns: new[] { "TenantId", "OrganizationId", "UserId" },
            unique: true,
            filter: "[Status] = 1");

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationMembers_TenantId_UserId",
            table: "OrganizationMembers",
            columns: new[] { "TenantId", "UserId" },
            unique: true,
            filter: "[IsPrimary] = 1 AND [Status] = 1");

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationMembers_TenantId_UserId_Status",
            table: "OrganizationMembers",
            columns: new[] { "TenantId", "UserId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationRelations_TenantId_DescendantId_Depth",
            table: "OrganizationRelations",
            columns: new[] { "TenantId", "DescendantId", "Depth" });

        migrationBuilder.CreateIndex(
            name: "IX_Organizations_TenantId_Code",
            table: "Organizations",
            columns: new[] { "TenantId", "Code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Organizations_TenantId_ParentId_Status",
            table: "Organizations",
            columns: new[] { "TenantId", "ParentId", "Status" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "OrganizationMembers");

        migrationBuilder.DropTable(
            name: "OrganizationRelations");

        migrationBuilder.DropTable(
            name: "Organizations");
    }
}
