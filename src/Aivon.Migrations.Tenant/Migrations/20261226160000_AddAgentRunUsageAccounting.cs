using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

public sealed partial class _20261226160000_AddAgentRunUsageAccounting : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AIAgentRunUsages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AgentRunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Sequence = table.Column<long>(type: "bigint", nullable: false),
                ModelKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                ProviderModelId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                InputTokenCount = table.Column<long>(type: "bigint", nullable: true),
                OutputTokenCount = table.Column<long>(type: "bigint", nullable: true),
                TotalTokenCount = table.Column<long>(type: "bigint", nullable: true),
                CachedInputTokenCount = table.Column<long>(type: "bigint", nullable: true),
                ReasoningTokenCount = table.Column<long>(type: "bigint", nullable: true),
                AdditionalCountsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIAgentRunUsages", x => x.Id);
                table.UniqueConstraint("AK_AIAgentRunUsages_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRunUsages_TenantId_AgentRunId_Sequence",
            table: "AIAgentRunUsages",
            columns: new[] { "TenantId", "AgentRunId", "Sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentRunUsages_TenantId_ModelKey_CreatedAt",
            table: "AIAgentRunUsages",
            columns: new[] { "TenantId", "ModelKey", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AIAgentRunUsages");
    }
}
