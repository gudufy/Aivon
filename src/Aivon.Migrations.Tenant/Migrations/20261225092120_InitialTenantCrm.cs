using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Tenant.Migrations;

/// <inheritdoc />
public partial class _20261225092120_InitialTenantCrm : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CRM_Customers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ShortName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                Type = table.Column<int>(type: "int", nullable: false),
                ContactPhone = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CRM_Customers", x => x.Id);
                table.UniqueConstraint("AK_CRM_Customers_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "CRM_CustomerTags",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CRM_CustomerTags", x => x.Id);
                table.UniqueConstraint("AK_CRM_CustomerTags_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "CRM_CustomerContacts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Position = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                Phone = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                IsPrimary = table.Column<bool>(type: "bit", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CRM_CustomerContacts", x => x.Id);
                table.UniqueConstraint("AK_CRM_CustomerContacts_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_CRM_CustomerContacts_CRM_Customers_TenantId_CustomerId",
                    columns: x => new { x.TenantId, x.CustomerId },
                    principalTable: "CRM_Customers",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CRM_CustomerFollowUps",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FollowUpType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Content = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                FollowUpAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                NextFollowUpAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CRM_CustomerFollowUps", x => x.Id);
                table.UniqueConstraint("AK_CRM_CustomerFollowUps_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_CRM_CustomerFollowUps_CRM_Customers_TenantId_CustomerId",
                    columns: x => new { x.TenantId, x.CustomerId },
                    principalTable: "CRM_Customers",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "CRM_CustomerTagMappings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TagId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CRM_CustomerTagMappings", x => x.Id);
                table.UniqueConstraint("AK_CRM_CustomerTagMappings_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_CRM_CustomerTagMappings_CRM_CustomerTags_TenantId_TagId",
                    columns: x => new { x.TenantId, x.TagId },
                    principalTable: "CRM_CustomerTags",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_CRM_CustomerTagMappings_CRM_Customers_TenantId_CustomerId",
                    columns: x => new { x.TenantId, x.CustomerId },
                    principalTable: "CRM_Customers",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CRM_CustomerContacts_TenantId_CustomerId",
            table: "CRM_CustomerContacts",
            columns: new[] { "TenantId", "CustomerId" });

        migrationBuilder.CreateIndex(
            name: "IX_CRM_CustomerFollowUps_TenantId_CustomerId_FollowUpAt",
            table: "CRM_CustomerFollowUps",
            columns: new[] { "TenantId", "CustomerId", "FollowUpAt" });

        migrationBuilder.CreateIndex(
            name: "IX_CRM_Customers_TenantId_Code",
            table: "CRM_Customers",
            columns: new[] { "TenantId", "Code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CRM_Customers_TenantId_OwnerUserId",
            table: "CRM_Customers",
            columns: new[] { "TenantId", "OwnerUserId" });

        migrationBuilder.CreateIndex(
            name: "IX_CRM_Customers_TenantId_Status",
            table: "CRM_Customers",
            columns: new[] { "TenantId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_CRM_CustomerTagMappings_TenantId_CustomerId_TagId",
            table: "CRM_CustomerTagMappings",
            columns: new[] { "TenantId", "CustomerId", "TagId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CRM_CustomerTagMappings_TenantId_TagId",
            table: "CRM_CustomerTagMappings",
            columns: new[] { "TenantId", "TagId" });

        migrationBuilder.CreateIndex(
            name: "IX_CRM_CustomerTags_TenantId_Code",
            table: "CRM_CustomerTags",
            columns: new[] { "TenantId", "Code" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CRM_CustomerContacts");

        migrationBuilder.DropTable(
            name: "CRM_CustomerFollowUps");

        migrationBuilder.DropTable(
            name: "CRM_CustomerTagMappings");

        migrationBuilder.DropTable(
            name: "CRM_CustomerTags");

        migrationBuilder.DropTable(
            name: "CRM_Customers");
    }
}
