using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225120322_AddSecuritySessions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LoginAttempts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                IpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                UserAgent = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                Succeeded = table.Column<bool>(type: "bit", nullable: false),
                FailureCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LoginAttempts", x => x.Id);
                table.ForeignKey(
                    name: "FK_LoginAttempts_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "SecurityAuditRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                EventType = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                ResourceType = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                ResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                IpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                UserAgent = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                DetailsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SecurityAuditRecords", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SessionRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                SecurityStamp = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                IpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                UserAgent = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                LastSeenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SessionRecords", x => x.Id);
                table.ForeignKey(
                    name: "FK_SessionRecords_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LoginAttempts_IpAddress_OccurredAt",
            table: "LoginAttempts",
            columns: new[] { "IpAddress", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_LoginAttempts_UserId",
            table: "LoginAttempts",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_LoginAttempts_UserName_OccurredAt",
            table: "LoginAttempts",
            columns: new[] { "UserName", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditRecords_TenantId_OccurredAt",
            table: "SecurityAuditRecords",
            columns: new[] { "TenantId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_SecurityAuditRecords_UserId_OccurredAt",
            table: "SecurityAuditRecords",
            columns: new[] { "UserId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_SessionRecords_TenantId_UserId",
            table: "SessionRecords",
            columns: new[] { "TenantId", "UserId" });

        migrationBuilder.CreateIndex(
            name: "IX_SessionRecords_UserId_RevokedAt_ExpiresAt",
            table: "SessionRecords",
            columns: new[] { "UserId", "RevokedAt", "ExpiresAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LoginAttempts");

        migrationBuilder.DropTable(
            name: "SecurityAuditRecords");

        migrationBuilder.DropTable(
            name: "SessionRecords");
    }
}
