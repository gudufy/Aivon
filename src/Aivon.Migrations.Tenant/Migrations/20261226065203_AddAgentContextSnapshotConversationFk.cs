using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261226065203_AddAgentContextSnapshotConversationFk : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddForeignKey(
            name: "FK_AIAgentContextSnapshots_AIConversations_TenantId_ConversationId",
            table: "AIAgentContextSnapshots",
            columns: new[] { "TenantId", "ConversationId" },
            principalTable: "AIConversations",
            principalColumns: new[] { "TenantId", "Id" },
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AIAgentContextSnapshots_AIConversations_TenantId_ConversationId",
            table: "AIAgentContextSnapshots");
    }
}
