using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225130516_AddAgentRuntimePersistence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AIAgentRunEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Sequence = table.Column<long>(type: "bigint", nullable: false),
                EventType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIAgentRunEvents", x => x.Id);
                table.UniqueConstraint("AK_AIAgentRunEvents_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "AIAgentRuns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TurnId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AgentSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                WorkflowRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AgentId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                AgentVersion = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ModelKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                InitiatorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CurrentStep = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LastHeartbeatAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CancellationRequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ErrorCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                LeaseOwner = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                LeaseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LastEventSequence = table.Column<long>(type: "bigint", nullable: false),
                Version = table.Column<int>(type: "int", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIAgentRuns", x => x.Id);
                table.UniqueConstraint("AK_AIAgentRuns_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "AIAgentSessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AgentId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                AgentVersion = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ModelKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                AgentSessionId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                SessionStateJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                LastAgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIAgentSessions", x => x.Id);
                table.UniqueConstraint("AK_AIAgentSessions_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "AIAgentToolCalls",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ToolCallId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CapabilityId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                InputJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                IdempotencyKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ErrorCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIAgentToolCalls", x => x.Id);
                table.UniqueConstraint("AK_AIAgentToolCalls_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "AIConversationMessages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TurnId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Sequence = table.Column<long>(type: "bigint", nullable: false),
                Role = table.Column<int>(type: "int", nullable: false),
                ContentType = table.Column<int>(type: "int", nullable: false),
                Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                MetadataJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIConversationMessages", x => x.Id);
                table.UniqueConstraint("AK_AIConversationMessages_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "AIConversations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AgentId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ArchivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LastMessageAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIConversations", x => x.Id);
                table.UniqueConstraint("AK_AIConversations_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRunEvents_TenantId_AgentRunId_Sequence",
            table: "AIAgentRunEvents",
            columns: new[] { "TenantId", "AgentRunId", "Sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRuns_TenantId_ConversationId_CreatedAt",
            table: "AIAgentRuns",
            columns: new[] { "TenantId", "ConversationId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRuns_TenantId_Status_LeaseExpiresAt_CreatedAt",
            table: "AIAgentRuns",
            columns: new[] { "TenantId", "Status", "LeaseExpiresAt", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRuns_TenantId_WorkflowRunId",
            table: "AIAgentRuns",
            columns: new[] { "TenantId", "WorkflowRunId" });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentSessions_TenantId_ConversationId_AgentId_AgentVersion",
            table: "AIAgentSessions",
            columns: new[] { "TenantId", "ConversationId", "AgentId", "AgentVersion" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentSessions_TenantId_LastAgentRunId",
            table: "AIAgentSessions",
            columns: new[] { "TenantId", "LastAgentRunId" });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentToolCalls_TenantId_AgentRunId_ToolCallId",
            table: "AIAgentToolCalls",
            columns: new[] { "TenantId", "AgentRunId", "ToolCallId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentToolCalls_TenantId_CapabilityId_StartedAt",
            table: "AIAgentToolCalls",
            columns: new[] { "TenantId", "CapabilityId", "StartedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_AIConversationMessages_TenantId_ConversationId_Sequence",
            table: "AIConversationMessages",
            columns: new[] { "TenantId", "ConversationId", "Sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIConversationMessages_TenantId_TurnId",
            table: "AIConversationMessages",
            columns: new[] { "TenantId", "TurnId" });

        migrationBuilder.CreateIndex(
            name: "IX_AIConversations_TenantId_AgentId_Status",
            table: "AIConversations",
            columns: new[] { "TenantId", "AgentId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_AIConversations_TenantId_OwnerUserId_UpdatedAt",
            table: "AIConversations",
            columns: new[] { "TenantId", "OwnerUserId", "UpdatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AIAgentRunEvents");

        migrationBuilder.DropTable(
            name: "AIAgentRuns");

        migrationBuilder.DropTable(
            name: "AIAgentSessions");

        migrationBuilder.DropTable(
            name: "AIAgentToolCalls");

        migrationBuilder.DropTable(
            name: "AIConversationMessages");

        migrationBuilder.DropTable(
            name: "AIConversations");
    }
}
