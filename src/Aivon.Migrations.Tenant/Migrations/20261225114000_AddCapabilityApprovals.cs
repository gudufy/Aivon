using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

[DbContext(typeof(TenantDbContext))]
[Migration("20261225114000_AddCapabilityApprovals")]
public partial class AddCapabilityApprovals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CapabilityApprovalRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CapabilityId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                ContractVersion = table.Column<int>(type: "int", nullable: false),
                InitiatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApproverId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ParametersSnapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ParametersHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                    .Annotation("Relational:Collation", "Latin1_General_100_BIN2"),
                ApprovalPermission = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                AllowSelfApproval = table.Column<bool>(type: "bit", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ApprovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ExecutedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CapabilityApprovalRequests", x => x.Id);
                table.UniqueConstraint("AK_CapabilityApprovalRequests_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "CapabilityApprovalActions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApprovalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ActionType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CapabilityApprovalActions", x => x.Id);
                table.UniqueConstraint("AK_CapabilityApprovalActions_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_CapabilityApprovalActions_CapabilityApprovalRequests_TenantId_ApprovalId",
                    columns: x => new { x.TenantId, x.ApprovalId },
                    principalTable: "CapabilityApprovalRequests",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityApprovalRequests_TenantId_OperationId",
            table: "CapabilityApprovalRequests",
            columns: new[] { "TenantId", "OperationId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityApprovalRequests_TenantId_CapabilityId_IdempotencyKey",
            table: "CapabilityApprovalRequests",
            columns: new[] { "TenantId", "CapabilityId", "IdempotencyKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityApprovalRequests_TenantId_Status_ExpiresAt",
            table: "CapabilityApprovalRequests",
            columns: new[] { "TenantId", "Status", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityApprovalActions_TenantId_ApprovalId_OccurredAt",
            table: "CapabilityApprovalActions",
            columns: new[] { "TenantId", "ApprovalId", "OccurredAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "CapabilityApprovalActions");
        migrationBuilder.DropTable(name: "CapabilityApprovalRequests");
    }
}
