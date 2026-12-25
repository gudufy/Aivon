using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aivon.Migrations.Control.Migrations;

/// <inheritdoc />
public partial class _20261225115210_AddIdentityAndExternalMappings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Users_Subject",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_TenantMemberships_UserId_IsActive",
            table: "TenantMemberships");

        migrationBuilder.AlterColumn<bool>(
            name: "IsActive",
            table: "Users",
            type: "bit",
            nullable: false,
            defaultValue: true,
            oldClrType: typeof(bool),
            oldType: "bit");

        migrationBuilder.AddColumn<int>(
            name: "AccessFailedCount",
            table: "Users",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "ConcurrencyStamp",
            table: "Users",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "CreatedAt",
            table: "Users",
            type: "datetimeoffset",
            nullable: false,
            defaultValueSql: "SYSUTCDATETIME()");

        migrationBuilder.AddColumn<string>(
            name: "Email",
            table: "Users",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "EmailConfirmed",
            table: "Users",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "LockoutEnabled",
            table: "Users",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LockoutEnd",
            table: "Users",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NormalizedEmail",
            table: "Users",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NormalizedUserName",
            table: "Users",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PasswordHash",
            table: "Users",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PhoneNumber",
            table: "Users",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "PhoneNumberConfirmed",
            table: "Users",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "SecurityStamp",
            table: "Users",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "TwoFactorEnabled",
            table: "Users",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "UpdatedAt",
            table: "Users",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "UserName",
            table: "Users",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "JoinedAt",
            table: "TenantMemberships",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LeftAt",
            table: "TenantMemberships",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "Status",
            table: "TenantMemberships",
            type: "int",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.CreateTable(
            name: "ExternalIdentityProviders",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Scheme = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Authority = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                ClientId = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExternalIdentityProviders", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Roles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Roles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "UserClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_UserClaims_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserLogins",
            columns: table => new
            {
                LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserLogins", x => new { x.LoginProvider, x.ProviderKey });
                table.ForeignKey(
                    name: "FK_UserLogins_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserTokens",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                table.ForeignKey(
                    name: "FK_UserTokens_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ExternalUserMappings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProviderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Subject = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExternalUserMappings", x => x.Id);
                table.ForeignKey(
                    name: "FK_ExternalUserMappings_ExternalIdentityProviders_ProviderId",
                    column: x => x.ProviderId,
                    principalTable: "ExternalIdentityProviders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ExternalUserMappings_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RoleClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoleClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_RoleClaims_Roles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "Roles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserRoles",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserRoles", x => new { x.UserId, x.RoleId });
                table.ForeignKey(
                    name: "FK_UserRoles_Roles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "Roles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_UserRoles_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // Move legacy external subjects into an issuer-scoped mapping before
        // removing the denormalized Subject column from Users.
        migrationBuilder.Sql("""
            DECLARE @LegacyProviderId uniqueidentifier = 'a10e4d2a-4f73-4d2a-8a19-8d0e9d62b7f1';
            INSERT INTO [dbo].[ExternalIdentityProviders]
                ([Id], [Scheme], [DisplayName], [Authority], [ClientId], [IsEnabled], [CreatedAt])
            VALUES
                (@LegacyProviderId, N'legacy-subject', N'Legacy external identity', N'legacy', NULL, 1, SYSUTCDATETIME());

            INSERT INTO [dbo].[ExternalUserMappings]
                ([Id], [ProviderId], [UserId], [Subject], [CreatedAt])
            SELECT NEWID(), @LegacyProviderId, [Id], [Subject], SYSUTCDATETIME()
            FROM [dbo].[Users]
            WHERE [Subject] IS NOT NULL AND LEN([Subject]) > 0;
            """);

        migrationBuilder.DropColumn(
            name: "Subject",
            table: "Users");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            table: "Users",
            column: "NormalizedEmail");

        migrationBuilder.CreateIndex(
            name: "IX_Users_IsActive",
            table: "Users",
            column: "IsActive");

        migrationBuilder.CreateIndex(
            name: "UserNameIndex",
            table: "Users",
            column: "NormalizedUserName",
            unique: true,
            filter: "[NormalizedUserName] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_TenantMemberships_UserId_IsActive_Status",
            table: "TenantMemberships",
            columns: new[] { "UserId", "IsActive", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_ExternalIdentityProviders_Scheme",
            table: "ExternalIdentityProviders",
            column: "Scheme",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ExternalUserMappings_ProviderId_Subject",
            table: "ExternalUserMappings",
            columns: new[] { "ProviderId", "Subject" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ExternalUserMappings_UserId_ProviderId",
            table: "ExternalUserMappings",
            columns: new[] { "UserId", "ProviderId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RoleClaims_RoleId",
            table: "RoleClaims",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "RoleNameIndex",
            table: "Roles",
            column: "NormalizedName",
            unique: true,
            filter: "[NormalizedName] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_UserClaims_UserId",
            table: "UserClaims",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_UserLogins_UserId",
            table: "UserLogins",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_UserRoles_RoleId",
            table: "UserRoles",
            column: "RoleId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1
                FROM [dbo].[ExternalUserMappings] AS [m]
                INNER JOIN [dbo].[ExternalIdentityProviders] AS [p] ON [p].[Id] = [m].[ProviderId]
                WHERE [p].[Scheme] <> N'legacy-subject')
                THROW 51000, 'Cannot downgrade Identity while non-legacy external identity mappings exist.', 1;
            """);

        // Restore the legacy subject column from the compatibility provider before
        // removing the normalized external identity mapping tables.
        migrationBuilder.AddColumn<string>(
            name: "Subject",
            table: "Users",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.Sql("""
            UPDATE [u]
            SET [Subject] = [m].[Subject]
            FROM [dbo].[Users] AS [u]
            INNER JOIN [dbo].[ExternalUserMappings] AS [m] ON [m].[UserId] = [u].[Id]
            INNER JOIN [dbo].[ExternalIdentityProviders] AS [p] ON [p].[Id] = [m].[ProviderId]
            WHERE [p].[Scheme] = N'legacy-subject';

            UPDATE [dbo].[Users]
            SET [Subject] = CONCAT(N'legacy-', CONVERT(nvarchar(36), [Id]))
            WHERE [Subject] IS NULL;
            """);

        migrationBuilder.AlterColumn<string>(
            name: "Subject",
            table: "Users",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(200)",
            oldMaxLength: 200,
            oldNullable: true);

        migrationBuilder.DropTable(
            name: "ExternalUserMappings");

        migrationBuilder.DropTable(
            name: "RoleClaims");

        migrationBuilder.DropTable(
            name: "UserClaims");

        migrationBuilder.DropTable(
            name: "UserLogins");

        migrationBuilder.DropTable(
            name: "UserRoles");

        migrationBuilder.DropTable(
            name: "UserTokens");

        migrationBuilder.DropTable(
            name: "ExternalIdentityProviders");

        migrationBuilder.DropTable(
            name: "Roles");

        migrationBuilder.DropIndex(
            name: "EmailIndex",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_Users_IsActive",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "UserNameIndex",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_TenantMemberships_UserId_IsActive_Status",
            table: "TenantMemberships");

        migrationBuilder.DropColumn(
            name: "AccessFailedCount",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "ConcurrencyStamp",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "CreatedAt",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "Email",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "EmailConfirmed",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "LockoutEnabled",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "LockoutEnd",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "NormalizedEmail",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "NormalizedUserName",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "PasswordHash",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "PhoneNumber",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "PhoneNumberConfirmed",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "SecurityStamp",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "TwoFactorEnabled",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "UpdatedAt",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "UserName",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "JoinedAt",
            table: "TenantMemberships");

        migrationBuilder.DropColumn(
            name: "LeftAt",
            table: "TenantMemberships");

        migrationBuilder.DropColumn(
            name: "Status",
            table: "TenantMemberships");

        migrationBuilder.AlterColumn<bool>(
            name: "IsActive",
            table: "Users",
            type: "bit",
            nullable: false,
            oldClrType: typeof(bool),
            oldType: "bit",
            oldDefaultValue: true);


        migrationBuilder.CreateIndex(
            name: "IX_Users_Subject",
            table: "Users",
            column: "Subject",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TenantMemberships_UserId_IsActive",
            table: "TenantMemberships",
            columns: new[] { "UserId", "IsActive" });
    }
}
