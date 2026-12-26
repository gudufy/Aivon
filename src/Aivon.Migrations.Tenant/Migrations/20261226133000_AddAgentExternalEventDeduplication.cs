using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

[DbContext(typeof(TenantDbContext))]
[Migration("20261226133000_AddAgentExternalEventDeduplication")]
public sealed partial class _20261226133000_AddAgentExternalEventDeduplication : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "EventSource",
            table: "AIAgentRunEvents",
            type: "nvarchar(120)",
            maxLength: 120,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "DeduplicationKey",
            table: "AIAgentRunEvents",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true,
            collation: "Latin1_General_100_BIN2");

        migrationBuilder.AddColumn<string>(
            name: "PayloadHash",
            table: "AIAgentRunEvents",
            type: "nvarchar(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRunEvents_TenantId_AgentRunId_EventSource_DeduplicationKey",
            table: "AIAgentRunEvents",
            columns: new[] { "TenantId", "AgentRunId", "EventSource", "DeduplicationKey" },
            unique: true,
            filter: "[EventSource] IS NOT NULL AND [DeduplicationKey] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AIAgentRunEvents_TenantId_AgentRunId_EventSource_DeduplicationKey",
            table: "AIAgentRunEvents");

        migrationBuilder.DropColumn(name: "EventSource", table: "AIAgentRunEvents");
        migrationBuilder.DropColumn(name: "DeduplicationKey", table: "AIAgentRunEvents");
        migrationBuilder.DropColumn(name: "PayloadHash", table: "AIAgentRunEvents");
    }
}
