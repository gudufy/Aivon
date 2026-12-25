using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225103600_AddTenantRoleAuthorization : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Role",
            table: "TenantMemberships");

        migrationBuilder.CreateTable(
            name: "PermissionDefinitions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Code = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ModuleId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PermissionDefinitions", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TenantRoles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Code = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                IsSystem = table.Column<bool>(type: "bit", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantRoles", x => x.Id);
                table.UniqueConstraint("AK_TenantRoles_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "RolePermissions",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PermissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RolePermissions", x => new { x.TenantId, x.RoleId, x.PermissionId });
                table.ForeignKey(
                    name: "FK_RolePermissions_PermissionDefinitions_PermissionId",
                    column: x => x.PermissionId,
                    principalTable: "PermissionDefinitions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_RolePermissions_TenantRoles_TenantId_RoleId",
                    columns: x => new { x.TenantId, x.RoleId },
                    principalTable: "TenantRoles",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TenantMemberRoles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ScopeType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ValidFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ValidTo = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantMemberRoles", x => x.Id);
                table.ForeignKey(
                    name: "FK_TenantMemberRoles_TenantMemberships_TenantId_UserId",
                    columns: x => new { x.TenantId, x.UserId },
                    principalTable: "TenantMemberships",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_TenantMemberRoles_TenantRoles_TenantId_RoleId",
                    columns: x => new { x.TenantId, x.RoleId },
                    principalTable: "TenantRoles",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PermissionDefinitions_Code",
            table: "PermissionDefinitions",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PermissionDefinitions_ModuleId_IsEnabled",
            table: "PermissionDefinitions",
            columns: new[] { "ModuleId", "IsEnabled" });

        migrationBuilder.CreateIndex(
            name: "IX_RolePermissions_PermissionId",
            table: "RolePermissions",
            column: "PermissionId");

        migrationBuilder.CreateIndex(
            name: "IX_TenantMemberRoles_TenantId_RoleId_Status",
            table: "TenantMemberRoles",
            columns: new[] { "TenantId", "RoleId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_TenantMemberRoles_TenantId_ScopeType_ScopeId",
            table: "TenantMemberRoles",
            columns: new[] { "TenantId", "ScopeType", "ScopeId" });

        migrationBuilder.CreateIndex(
            name: "IX_TenantMemberRoles_TenantId_UserId_Status",
            table: "TenantMemberRoles",
            columns: new[] { "TenantId", "UserId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_TenantRoles_TenantId_Code",
            table: "TenantRoles",
            columns: new[] { "TenantId", "Code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TenantRoles_TenantId_IsActive",
            table: "TenantRoles",
            columns: new[] { "TenantId", "IsActive" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RolePermissions");

        migrationBuilder.DropTable(
            name: "TenantMemberRoles");

        migrationBuilder.DropTable(
            name: "PermissionDefinitions");

        migrationBuilder.DropTable(
            name: "TenantRoles");

        migrationBuilder.AddColumn<string>(
            name: "Role",
            table: "TenantMemberships",
            type: "nvarchar(80)",
            maxLength: 80,
            nullable: false,
            defaultValue: "");
    }
}
