using Aivon.Abstractions.Authorization;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Infrastructure;
using Aivon.Forms;
using Aivon.Forms.Application;
using Aivon.Metadata;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Forms;

public sealed class FormInstanceSqlServerTests
{
    [Fact]
    public async Task Form_instances_are_tenant_scoped_and_use_rowversion_concurrency()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonFormInstances_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;

        try
        {
            Guid instanceId;
            byte[] originalVersion;
            await using (var db = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]))
            {
                await db.Database.MigrateAsync();
                var now = DateTimeOffset.UtcNow;
                var instance = new FormInstance
                {
                    TenantId = tenantA,
                    FormDefinitionId = "crm.customer.create",
                    FormVersion = 1,
                    OwnerUserId = Guid.CreateVersion7(),
                    Status = FormInstanceStatus.Draft,
                    FormDataJson = "{}",
                    DataVersion = 1,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ExpiresAt = now.AddDays(1)
                };
                db.FormInstances.Add(instance);
                await db.SaveChangesAsync();
                instanceId = instance.Id;
                originalVersion = instance.RowVersion.ToArray();
                Assert.Equal(8, originalVersion.Length);
            }

            await using (var otherTenant = new TenantDbContext(options, tenantB, [new CrmTenantModelContributor()]))
                Assert.Empty(await otherTenant.FormInstances.ToListAsync());

            await using var current = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]);
            await using var stale = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]);
            var currentInstance = await current.FormInstances.SingleAsync(x => x.Id == instanceId);
            var staleInstance = await stale.FormInstances.SingleAsync(x => x.Id == instanceId);

            currentInstance.DataVersion++;
            currentInstance.UpdatedAt = DateTimeOffset.UtcNow;
            await current.SaveChangesAsync();

            stale.Entry(staleInstance).Property(x => x.RowVersion).OriginalValue = originalVersion;
            staleInstance.DataVersion++;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
        }
        finally
        {
            await using var cleanup = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Form_draft_data_is_encrypted_and_filtered_by_field_write_permissions()
    {
        var directory = new DirectoryInfo(Path.Combine(Path.GetTempPath(), $"AivonFormKeys_{Guid.CreateVersion7():N}"));
        directory.Create();
        try
        {
            var tenantId = Guid.CreateVersion7();
            var userId = Guid.CreateVersion7();
            var metadata = new EntityDefinition(
                "crm.customer", "客户", 1,
                [
                    new EntityFieldDefinition("Name", "客户名称", MetadataFieldKind.String),
                    new EntityFieldDefinition(
                        "Email", "电子邮箱", MetadataFieldKind.String,
                        DataClassification: MetadataDataClassification.PersonalInformation),
                    new EntityFieldDefinition(
                        "TaxId", "税号", MetadataFieldKind.String,
                        DataClassification: MetadataDataClassification.PersonalInformation),
                    new EntityFieldDefinition("InternalNote", "内部备注", MetadataFieldKind.String, IsVisible: false)
                ]);
            var resolver = new StubFieldPermissionResolver(new FieldPermissionSet(
                tenantId,
                userId,
                new Dictionary<string, FieldPermission>(StringComparer.Ordinal)
                {
                    ["Email"] = new(CanRead: true, CanWrite: false),
                    ["TaxId"] = new(CanRead: false, CanWrite: true)
                }));
            var registry = new StubEntityMetadataRegistry(metadata);
            var provider = DataProtectionProvider.Create(directory);
            var protector = new FormInstanceDataProtector(provider, registry, resolver);
            var definition = new FormDefinition(
                "crm.customer.create", "crm.customer.create", "新增客户", 1, "crm.customer",
                FormPurpose.Create, new FormLayoutDefinition(2), [],
                [
                    new FormFieldDefinition("Name", "客户名称", FormFieldType.Text, "text", true, false, true, false, 0),
                    new FormFieldDefinition("Email", "电子邮箱", FormFieldType.Email, "text", false, false, true, false, 1),
                    new FormFieldDefinition("TaxId", "税号", FormFieldType.Text, "text", false, false, true, false, 2),
                    new FormFieldDefinition("InternalNote", "内部备注", FormFieldType.Text, "text", false, false, true, false, 3)
                ],
                []);

            var encrypted = await protector.ProtectAsync(
                tenantId, userId, null, definition,
                """{"Name":"Acme","Email":"private@example.com","TaxId":"TAX-123","InternalNote":"hidden","AdminOnly":"unexpected"}""",
                CancellationToken.None);

            Assert.False(encrypted.Contains("Acme", StringComparison.Ordinal));
            Assert.False(encrypted.Contains("private@example.com", StringComparison.Ordinal));
            var storedJson = protector.Unprotect(tenantId, definition.Id, definition.Version, encrypted);
            using (var stored = System.Text.Json.JsonDocument.Parse(storedJson))
            {
                Assert.Equal("Acme", stored.RootElement.GetProperty("Name").GetString());
                Assert.Equal("TAX-123", stored.RootElement.GetProperty("TaxId").GetString());
                Assert.False(stored.RootElement.TryGetProperty("Email", out _));
                Assert.False(stored.RootElement.TryGetProperty("InternalNote", out _));
                Assert.False(stored.RootElement.TryGetProperty("AdminOnly", out _));
            }

            var restored = await protector.UnprotectAsync(
                tenantId, userId, null, definition, encrypted, CancellationToken.None);
            using var json = System.Text.Json.JsonDocument.Parse(restored);
            Assert.Equal("Acme", json.RootElement.GetProperty("Name").GetString());
            Assert.False(json.RootElement.TryGetProperty("Email", out _));
            Assert.False(json.RootElement.TryGetProperty("TaxId", out _));
            Assert.False(json.RootElement.TryGetProperty("InternalNote", out _));
            Assert.Throws<InvalidOperationException>(() =>
                protector.Unprotect(Guid.CreateVersion7(), definition.Id, definition.Version, encrypted));
        }
        finally
        {
            if (directory.Exists)
                directory.Delete(recursive: true);
        }
    }

    private sealed class StubEntityMetadataRegistry(EntityDefinition definition) : IEntityMetadataRegistry
    {
        public EntityDefinition? Get(string entityId) =>
            string.Equals(entityId, definition.Name, StringComparison.OrdinalIgnoreCase) ? definition : null;

        public IReadOnlyCollection<EntityDefinition> GetAll() => [definition];
    }

    private sealed class StubFieldPermissionResolver(FieldPermissionSet permissions) : IFieldPermissionResolver
    {
        public ValueTask<FieldPermissionSet> ResolveAsync(
            Guid tenantId,
            Guid userId,
            Guid? organizationId,
            string entityId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(permissions);
    }
}
