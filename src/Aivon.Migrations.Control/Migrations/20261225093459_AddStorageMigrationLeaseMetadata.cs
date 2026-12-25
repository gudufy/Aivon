using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225093459_AddStorageMigrationLeaseMetadata : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ArtifactHash",
            table: "StorageMigrationRecords",
            type: "nvarchar(128)",
            maxLength: 128,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Attempt",
            table: "StorageMigrationRecords",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "DatabaseId",
            table: "StorageMigrationRecords",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LastHeartbeatAt",
            table: "StorageMigrationRecords",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LeaseExpiresAt",
            table: "StorageMigrationRecords",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ModuleId",
            table: "StorageMigrationRecords",
            type: "nvarchar(128)",
            maxLength: 128,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PluginId",
            table: "StorageMigrationRecords",
            type: "nvarchar(128)",
            maxLength: 128,
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "TenantId",
            table: "StorageMigrationRecords",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "WorkerId",
            table: "StorageMigrationRecords",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_StorageMigrationRecords_StorageGroupId_LeaseExpiresAt",
            table: "StorageMigrationRecords",
            columns: new[] { "StorageGroupId", "LeaseExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_StorageMigrationRecords_TenantId",
            table: "StorageMigrationRecords",
            column: "TenantId");

        migrationBuilder.AddForeignKey(
            name: "FK_StorageMigrationRecords_Tenants_TenantId",
            table: "StorageMigrationRecords",
            column: "TenantId",
            principalTable: "Tenants",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_StorageMigrationRecords_Tenants_TenantId",
            table: "StorageMigrationRecords");

        migrationBuilder.DropIndex(
            name: "IX_StorageMigrationRecords_StorageGroupId_LeaseExpiresAt",
            table: "StorageMigrationRecords");

        migrationBuilder.DropIndex(
            name: "IX_StorageMigrationRecords_TenantId",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "ArtifactHash",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "Attempt",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "DatabaseId",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "LastHeartbeatAt",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "LeaseExpiresAt",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "ModuleId",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "PluginId",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "TenantId",
            table: "StorageMigrationRecords");

        migrationBuilder.DropColumn(
            name: "WorkerId",
            table: "StorageMigrationRecords");
    }
}
