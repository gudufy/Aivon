using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225105926_AddCapabilityIdempotency : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CapabilityIdempotencyRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CapabilityId = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                InputHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ResultType = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CapabilityIdempotencyRecords", x => x.Id);
                table.UniqueConstraint("AK_CapabilityIdempotencyRecords_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityIdempotencyRecords_TenantId_CapabilityId_IdempotencyKey",
            table: "CapabilityIdempotencyRecords",
            columns: new[] { "TenantId", "CapabilityId", "IdempotencyKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CapabilityIdempotencyRecords_TenantId_Status_StartedAt",
            table: "CapabilityIdempotencyRecords",
            columns: new[] { "TenantId", "Status", "StartedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CapabilityIdempotencyRecords");
    }
}
