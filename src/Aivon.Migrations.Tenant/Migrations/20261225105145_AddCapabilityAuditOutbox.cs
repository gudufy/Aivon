using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225105145_AddCapabilityAuditOutbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CapabilityAudits",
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
                table.PrimaryKey("PK_CapabilityAudits", x => x.Id);
                table.UniqueConstraint("AK_CapabilityAudits_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "OutboxMessages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ProcessedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Attempts = table.Column<int>(type: "int", nullable: false),
                LastError = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                table.UniqueConstraint("AK_OutboxMessages_TenantId_Id", x => new { x.TenantId, x.Id });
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

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_TenantId_ProcessedAt_OccurredAt",
            table: "OutboxMessages",
            columns: new[] { "TenantId", "ProcessedAt", "OccurredAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CapabilityAudits");

        migrationBuilder.DropTable(
            name: "OutboxMessages");
    }
}
