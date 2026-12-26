using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

public partial class _20261226121000_AddAgentRunLeaseFencing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "OrganizationId",
            table: "AIAgentRuns",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.DropIndex(
            name: "IX_AIAgentRuns_TenantId_Status_LeaseExpiresAt_CreatedAt",
            table: "AIAgentRuns");

        migrationBuilder.DropColumn(
            name: "LeaseOwner",
            table: "AIAgentRuns");

        migrationBuilder.DropColumn(
            name: "LeaseExpiresAt",
            table: "AIAgentRuns");

        migrationBuilder.DropColumn(
            name: "LastHeartbeatAt",
            table: "AIAgentRuns");

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRuns_TenantId_Status_CreatedAt",
            table: "AIAgentRuns",
            columns: new[] { "TenantId", "Status", "CreatedAt" });

        migrationBuilder.CreateTable(
            name: "AIAgentRunLocks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LeaseOwner = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                LeaseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LastHeartbeatAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Generation = table.Column<long>(type: "bigint", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIAgentRunLocks", x => x.Id);
                table.UniqueConstraint("AK_AIAgentRunLocks_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_AIAgentRunLocks_AIAgentRuns_TenantId_AgentRunId",
                    columns: x => new { x.TenantId, x.AgentRunId },
                    principalTable: "AIAgentRuns",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRunLocks_TenantId_AgentRunId",
            table: "AIAgentRunLocks",
            columns: new[] { "TenantId", "AgentRunId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRunLocks_TenantId_LeaseOwner_LeaseExpiresAt",
            table: "AIAgentRunLocks",
            columns: new[] { "TenantId", "LeaseOwner", "LeaseExpiresAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AIAgentRunLocks");

        migrationBuilder.DropIndex(
            name: "IX_AIAgentRuns_TenantId_Status_CreatedAt",
            table: "AIAgentRuns");

        migrationBuilder.AddColumn<string>(
            name: "LeaseOwner",
            table: "AIAgentRuns",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LeaseExpiresAt",
            table: "AIAgentRuns",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LastHeartbeatAt",
            table: "AIAgentRuns",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRuns_TenantId_Status_LeaseExpiresAt_CreatedAt",
            table: "AIAgentRuns",
            columns: new[] { "TenantId", "Status", "LeaseExpiresAt", "CreatedAt" });

        migrationBuilder.DropColumn(
            name: "OrganizationId",
            table: "AIAgentRuns");
    }
}
