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

        migrationBuilder.AddColumn<long>(
            name: "LeaseGeneration",
            table: "AIAgentRuns",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "OrganizationId",
            table: "AIAgentRuns");

        migrationBuilder.DropColumn(
            name: "LeaseGeneration",
            table: "AIAgentRuns");
    }
}
