using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225103927_AddTenantRoleIntegrityConstraints : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_TenantMemberRoles_TenantId_UserId_RoleId_ScopeType_ScopeId",
            table: "TenantMemberRoles",
            columns: new[] { "TenantId", "UserId", "RoleId", "ScopeType", "ScopeId" },
            unique: true,
            filter: "[Status] = 1");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TenantMemberRoles_Scope",
            table: "TenantMemberRoles",
            sql: "([ScopeType] = N'Tenant' AND [ScopeId] IS NULL) OR ([ScopeType] = N'Organization' AND [ScopeId] IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_TenantMemberRoles_ValidRange",
            table: "TenantMemberRoles",
            sql: "[ValidFrom] IS NULL OR [ValidTo] IS NULL OR [ValidTo] > [ValidFrom]");

        migrationBuilder.AddForeignKey(
            name: "FK_TenantRoles_Tenants_TenantId",
            table: "TenantRoles",
            column: "TenantId",
            principalTable: "Tenants",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_TenantRoles_Tenants_TenantId",
            table: "TenantRoles");

        migrationBuilder.DropIndex(
            name: "IX_TenantMemberRoles_TenantId_UserId_RoleId_ScopeType_ScopeId",
            table: "TenantMemberRoles");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TenantMemberRoles_Scope",
            table: "TenantMemberRoles");

        migrationBuilder.DropCheckConstraint(
            name: "CK_TenantMemberRoles_ValidRange",
            table: "TenantMemberRoles");
    }
}
