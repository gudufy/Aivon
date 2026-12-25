using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225112223_AddTenantAuditDataChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CapabilityAudits");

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

        migrationBuilder.CreateTable(
            name: "AuditRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CapabilityId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                ContractVersion = table.Column<int>(type: "int", nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CallerType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                CallerId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                CorrelationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InputType = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                InputHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                ResultType = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                ResultStatus = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditRecords", x => x.Id);
                table.UniqueConstraint("AK_AuditRecords_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditDataChanges_TenantId_EntityType_EntityId_OccurredAt",
            table: "AuditDataChanges",
            columns: new[] { "TenantId", "EntityType", "EntityId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditDataChanges_TenantId_OperationId",
            table: "AuditDataChanges",
            columns: new[] { "TenantId", "OperationId" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditRecords_TenantId_ActorId_CompletedAt",
            table: "AuditRecords",
            columns: new[] { "TenantId", "ActorId", "CompletedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditRecords_TenantId_CapabilityId_CompletedAt",
            table: "AuditRecords",
            columns: new[] { "TenantId", "CapabilityId", "CompletedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AuditRecords_TenantId_OperationId",
            table: "AuditRecords",
            columns: new[] { "TenantId", "OperationId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditDataChanges");

        migrationBuilder.DropTable(
            name: "AuditRecords");

        migrationBuilder.CreateTable(
            name: "CapabilityAudits",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CallerId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                CallerType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                CapabilityId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ContractVersion = table.Column<int>(type: "int", nullable: false),
                CorrelationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InputHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                InputType = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ResultStatus = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ResultType = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CapabilityAudits", x => x.Id);
                table.UniqueConstraint("AK_CapabilityAudits_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityAudits_TenantId_ActorId_CompletedAt",
            table: "CapabilityAudits",
            columns: new[] { "TenantId", "ActorId", "CompletedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityAudits_TenantId_CapabilityId_CompletedAt",
            table: "CapabilityAudits",
            columns: new[] { "TenantId", "CapabilityId", "CompletedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityAudits_TenantId_OperationId",
            table: "CapabilityAudits",
            columns: new[] { "TenantId", "OperationId" },
            unique: true);
    }
}
