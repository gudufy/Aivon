using System;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

public sealed partial class AddOutboxLeases : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_TenantId_ProcessedAt_OccurredAt",
            table: "OutboxMessages");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LastAttemptAt",
            table: "OutboxMessages",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "NextAttemptAt",
            table: "OutboxMessages",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "LeaseOwner",
            table: "OutboxMessages",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LeaseExpiresAt",
            table: "OutboxMessages",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<byte[]>(
            name: "RowVersion",
            table: "OutboxMessages",
            type: "rowversion",
            rowVersion: true,
            nullable: false);

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_TenantId_ProcessedAt_NextAttemptAt_LeaseExpiresAt_OccurredAt",
            table: "OutboxMessages",
            columns: new[] { "TenantId", "ProcessedAt", "NextAttemptAt", "LeaseExpiresAt", "OccurredAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_OutboxMessages_TenantId_ProcessedAt_NextAttemptAt_LeaseExpiresAt_OccurredAt",
            table: "OutboxMessages");

        migrationBuilder.DropColumn(name: "LastAttemptAt", table: "OutboxMessages");
        migrationBuilder.DropColumn(name: "NextAttemptAt", table: "OutboxMessages");
        migrationBuilder.DropColumn(name: "LeaseOwner", table: "OutboxMessages");
        migrationBuilder.DropColumn(name: "LeaseExpiresAt", table: "OutboxMessages");
        migrationBuilder.DropColumn(name: "RowVersion", table: "OutboxMessages");

        migrationBuilder.CreateIndex(
            name: "IX_OutboxMessages_TenantId_ProcessedAt_OccurredAt",
            table: "OutboxMessages",
            columns: new[] { "TenantId", "ProcessedAt", "OccurredAt" });
    }
}
