using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

public sealed partial class _20261226150000_AddAgentRunRetrySchedule : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "RetryCount",
            table: "AIAgentRuns",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "NextAttemptAt",
            table: "AIAgentRuns",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.DropIndex(
            name: "IX_AIAgentRuns_TenantId_Status_CreatedAt",
            table: "AIAgentRuns");

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRuns_TenantId_Status_NextAttemptAt_CreatedAt",
            table: "AIAgentRuns",
            columns: new[] { "TenantId", "Status", "NextAttemptAt", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AIAgentRuns_TenantId_Status_NextAttemptAt_CreatedAt",
            table: "AIAgentRuns");

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRuns_TenantId_Status_CreatedAt",
            table: "AIAgentRuns",
            columns: new[] { "TenantId", "Status", "CreatedAt" });

        migrationBuilder.DropColumn(name: "RetryCount", table: "AIAgentRuns");
        migrationBuilder.DropColumn(name: "NextAttemptAt", table: "AIAgentRuns");
    }
}
