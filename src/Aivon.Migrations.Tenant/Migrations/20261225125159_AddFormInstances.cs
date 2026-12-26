using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225125159_AddFormInstances : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FormInstances",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FormDefinitionId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                FormVersion = table.Column<int>(type: "int", nullable: false),
                OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                BusinessObjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                FormDataJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                DataVersion = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FormInstances", x => x.Id);
                table.UniqueConstraint("AK_FormInstances_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_FormInstances_TenantId_ExpiresAt",
            table: "FormInstances",
            columns: new[] { "TenantId", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_FormInstances_TenantId_FormDefinitionId_FormVersion",
            table: "FormInstances",
            columns: new[] { "TenantId", "FormDefinitionId", "FormVersion" });

        migrationBuilder.CreateIndex(
            name: "IX_FormInstances_TenantId_OwnerUserId_Status_UpdatedAt",
            table: "FormInstances",
            columns: new[] { "TenantId", "OwnerUserId", "Status", "UpdatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FormInstances");
    }
}
