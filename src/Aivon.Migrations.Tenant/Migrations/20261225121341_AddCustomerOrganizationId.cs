using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225121341_AddCustomerOrganizationId : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "OrganizationId",
            table: "CRM_Customers",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_CRM_Customers_TenantId_OrganizationId",
            table: "CRM_Customers",
            columns: new[] { "TenantId", "OrganizationId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_CRM_Customers_TenantId_OrganizationId",
            table: "CRM_Customers");

        migrationBuilder.DropColumn(
            name: "OrganizationId",
            table: "CRM_Customers");
    }
}
