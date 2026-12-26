using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261226064746_AddAgentContextSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AIAgentContextSnapshots",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConversationSummaryProtected = table.Column<string>(type: "nvarchar(max)", nullable: true),
                CurrentTaskContextProtected = table.Column<string>(type: "nvarchar(max)", nullable: true),
                LastSummarizedSequence = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AIAgentContextSnapshots", x => x.Id);
                table.UniqueConstraint("AK_AIAgentContextSnapshots_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentContextSnapshots_TenantId_ConversationId",
            table: "AIAgentContextSnapshots",
            columns: new[] { "TenantId", "ConversationId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AIAgentContextSnapshots_TenantId_UpdatedAt",
            table: "AIAgentContextSnapshots",
            columns: new[] { "TenantId", "UpdatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AIAgentContextSnapshots");
    }
}
