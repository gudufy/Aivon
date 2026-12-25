using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225112223_AddTenantAuditDataChanges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Preserve existing capability audit history when adopting the shared AuditRecords table.
        migrationBuilder.RenameTable(name: "CapabilityAudits", newName: "AuditRecords");
        migrationBuilder.Sql("""
            ALTER TABLE [dbo].[AuditRecords] DROP CONSTRAINT [PK_CapabilityAudits];
            ALTER TABLE [dbo].[AuditRecords]
                ADD CONSTRAINT [PK_AuditRecords] PRIMARY KEY CLUSTERED ([Id]);
            ALTER TABLE [dbo].[AuditRecords] DROP CONSTRAINT [AK_CapabilityAudits_TenantId_Id];
            ALTER TABLE [dbo].[AuditRecords]
                ADD CONSTRAINT [AK_AuditRecords_TenantId_Id] UNIQUE NONCLUSTERED ([TenantId], [Id]);
            """);
        migrationBuilder.RenameIndex(
            name: "IX_CapabilityAudits_TenantId_ActorId_CompletedAt",
            table: "AuditRecords",
            newName: "IX_AuditRecords_TenantId_ActorId_CompletedAt");
        migrationBuilder.RenameIndex(
            name: "IX_CapabilityAudits_TenantId_CapabilityId_CompletedAt",
            table: "AuditRecords",
            newName: "IX_AuditRecords_TenantId_CapabilityId_CompletedAt");
        migrationBuilder.RenameIndex(
            name: "IX_CapabilityAudits_TenantId_OperationId",
            table: "AuditRecords",
            newName: "IX_AuditRecords_TenantId_OperationId");

        migrationBuilder.CreateTable(
            name: "AuditDataChanges",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EntityType = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Operation = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ChangedFieldsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CapabilityId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CorrelationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CallerType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditDataChanges", x => x.Id);
                table.UniqueConstraint("AK_AuditDataChanges_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditDataChanges_TenantId_EntityType_EntityId_OccurredAt",
            table: "AuditDataChanges",
            columns: new[] { "TenantId", "EntityType", "EntityId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditDataChanges_TenantId_OperationId",
            table: "AuditDataChanges",
            columns: new[] { "TenantId", "OperationId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AuditDataChanges");

        migrationBuilder.RenameIndex(
            name: "IX_AuditRecords_TenantId_ActorId_CompletedAt",
            table: "AuditRecords",
            newName: "IX_CapabilityAudits_TenantId_ActorId_CompletedAt");
        migrationBuilder.RenameIndex(
            name: "IX_AuditRecords_TenantId_CapabilityId_CompletedAt",
            table: "AuditRecords",
            newName: "IX_CapabilityAudits_TenantId_CapabilityId_CompletedAt");
        migrationBuilder.RenameIndex(
            name: "IX_AuditRecords_TenantId_OperationId",
            table: "AuditRecords",
            newName: "IX_CapabilityAudits_TenantId_OperationId");
        migrationBuilder.Sql("""
            ALTER TABLE [dbo].[AuditRecords] DROP CONSTRAINT [PK_AuditRecords];
            ALTER TABLE [dbo].[AuditRecords]
                ADD CONSTRAINT [PK_CapabilityAudits] PRIMARY KEY CLUSTERED ([Id]);
            ALTER TABLE [dbo].[AuditRecords] DROP CONSTRAINT [AK_AuditRecords_TenantId_Id];
            ALTER TABLE [dbo].[AuditRecords]
                ADD CONSTRAINT [AK_CapabilityAudits_TenantId_Id] UNIQUE NONCLUSTERED ([TenantId], [Id]);
            """);
        migrationBuilder.RenameTable(name: "AuditRecords", newName: "CapabilityAudits");
    }
}
