using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225122049_AddTenantFieldPermissions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FieldPermissionDefinitions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EntityId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                FieldName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                CanRead = table.Column<bool>(type: "bit", nullable: false),
                CanWrite = table.Column<bool>(type: "bit", nullable: false),
                IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FieldPermissionDefinitions", x => x.Id);
                table.UniqueConstraint("AK_FieldPermissionDefinitions_TenantId_Id", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_FieldPermissionDefinitions_Access", "[CanRead] = 1 OR [CanWrite] = 1");
                table.ForeignKey(
                    name: "FK_FieldPermissionDefinitions_TenantRoles_TenantId_RoleId",
                    columns: x => new { x.TenantId, x.RoleId },
                    principalTable: "TenantRoles",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FieldPermissionDefinitions_TenantId_RoleId_EntityId_FieldName",
            table: "FieldPermissionDefinitions",
            columns: new[] { "TenantId", "RoleId", "EntityId", "FieldName" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FieldPermissionDefinitions");
    }
}
