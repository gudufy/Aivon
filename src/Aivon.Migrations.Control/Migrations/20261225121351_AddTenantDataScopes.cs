using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225121351_AddTenantDataScopes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DataScopeDefinitions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ResourceType = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                PermissionCode = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                ScopeType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DataScopeDefinitions", x => x.Id);
                table.UniqueConstraint("AK_DataScopeDefinitions_TenantId_Id", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_DataScopeDefinitions_Scope", "([ScopeType] IN (N'Self', N'Assigned', N'Tenant') AND [ScopeId] IS NULL) OR ([ScopeType] IN (N'Organization', N'OrganizationTree') AND [ScopeId] IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_DataScopeDefinitions_TenantRoles_TenantId_RoleId",
                    columns: x => new { x.TenantId, x.RoleId },
                    principalTable: "TenantRoles",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DataScopeDefinitions_TenantId_RoleId_ResourceType_PermissionCode_ScopeType_ScopeId",
            table: "DataScopeDefinitions",
            columns: new[] { "TenantId", "RoleId", "ResourceType", "PermissionCode", "ScopeType", "ScopeId" },
            unique: true,
            filter: "[ScopeId] IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DataScopeDefinitions");
    }
}
