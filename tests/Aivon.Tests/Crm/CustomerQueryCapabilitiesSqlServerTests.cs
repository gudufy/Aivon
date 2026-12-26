using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Capabilities;
using Aivon.Crm;
using Aivon.Crm.Application.Customers;
using Aivon.Crm.Domain;
using Aivon.Crm.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Crm;

public sealed class CustomerQueryCapabilitiesSqlServerTests
{
    [Fact]
    public async Task Customer_search_and_get_capabilities_are_tenant_scoped()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = "AivonCrmCapabilityIntegration"
        }.ConnectionString;
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var customerAId = Guid.CreateVersion7();
        var customerBId = Guid.CreateVersion7();

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;

        await using (var dbA = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]))
        {
            await dbA.Database.MigrateAsync();
            dbA.Add(new Customer(customerAId, tenantA, "CA-001", "Acme North", CustomerType.Company,
                Guid.CreateVersion7(), DateTimeOffset.UtcNow));
            await dbA.SaveChangesAsync();
        }

        await using (var dbB = new TenantDbContext(options, tenantB, [new CrmTenantModelContributor()]))
        {
            dbB.Add(new Customer(customerBId, tenantB, "CB-001", "Acme South", CustomerType.Company,
                Guid.CreateVersion7(), DateTimeOffset.UtcNow));
            await dbB.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddAivonCapabilities();
        services.AddSingleton<ICapabilityAuthorizer>(new AllowAllCapabilityAuthorizer());
        services.AddSingleton<IDataScopeResolver>(new AllowTenantDataScopeResolver());
        services.AddSingleton<IFieldPermissionResolver>(new AllowAllFieldPermissionResolver());
        services.AddSingleton<IResourceAuthorizationService>(new AllowAllResourceAuthorizationService());
        services.AddScoped<ITenantDbContextFactory>(_ => new TestTenantDbContextFactory(options));
        services.AddScoped<ICapabilityTransactionBehavior, TenantCapabilityTransactionBehavior>();
        services.AddSingleton<IIdentityReferenceResolver>(new AllowActiveTenantMembers());
        new CrmModule().ConfigureServices(services);
        services.AddCapability<FailingCommandInput, bool, FailingCommandHandler>(
            new CapabilityDescriptor("test.command.fail-after-save", "Fail", "Rolls back the transaction.")
            {
                Kind = CapabilityKind.Command,
                RequiredPermission = null
            });
        services.AddCapability<FailingBeforeSaveCommandInput, bool, FailingBeforeSaveCommandHandler>(
            new CapabilityDescriptor("test.command.fail-before-save", "Fail before save", "Discards pending tracked changes.")
            {
                Kind = CapabilityKind.Command,
                RequiredPermission = null
            });
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();

        var actorA = Guid.CreateVersion7();
        var contextA = new CapabilityExecutionContext(tenantA, actorA, "UI", Guid.CreateVersion7());
        var createInput = new CreateCustomerInput(
            "Created by capability", "Capability", CustomerType.Company, "123456", "created@example.test", "Tokyo");
        await Assert.ThrowsAsync<ValidationException>(() =>
            executor.ExecuteAsync<CreateCustomerInput, CustomerDetail>(
                "crm.customer.create", createInput, contextA).AsTask());
        var createContext = contextA with { IdempotencyKey = "crm-customer-create-001" };
        var created = await executor.ExecuteAsync<CreateCustomerInput, CustomerDetail>(
            "crm.customer.create", createInput, createContext);
        var replayedCreate = await executor.ExecuteAsync<CreateCustomerInput, CustomerDetail>(
            "crm.customer.create", createInput, createContext);
        Assert.Equal(created.Id, replayedCreate.Id);
        await Assert.ThrowsAsync<CapabilityIdempotencyConflictException>(() =>
            executor.ExecuteAsync<CreateCustomerInput, CustomerDetail>(
                "crm.customer.create", createInput with { Name = "Different input" }, createContext).AsTask());
        Assert.StartsWith("CUS-", created.Code);
        Assert.Equal(actorA, (await ReadCustomerAsync(options, tenantA, created.Id)).CreatedBy);

        var ownerId = Guid.CreateVersion7();
        var assigned = await executor.ExecuteAsync<AssignCustomerOwnerInput, bool>(
            "crm.customer.assign-owner",
            new AssignCustomerOwnerInput(created.Id, ownerId),
            contextA);
        Assert.True(assigned);
        Assert.Equal(ownerId, (await ReadCustomerAsync(options, tenantA, created.Id)).OwnerUserId);

        var contactContext = contextA with { IdempotencyKey = "crm-contact-create-001" };
        var contactInput = new CreateCustomerContactInput(
            created.Id, "Primary Contact", "Manager", "123456", "contact@example.test", true);
        var contact = await executor.ExecuteAsync<CreateCustomerContactInput, CustomerContactDetail>(
            "crm.customer-contact.create", contactInput, contactContext);
        var replayedContact = await executor.ExecuteAsync<CreateCustomerContactInput, CustomerContactDetail>(
            "crm.customer-contact.create", contactInput, contactContext);
        Assert.Equal(contact.Id, replayedContact.Id);
        Assert.True(contact.IsPrimary);
        Assert.Equal("Primary Contact", contact.Name);
        var contactSearch = await executor.ExecuteAsync<SearchCustomerContactsInput, CustomerContactSearchResult>(
            "crm.customer-contact.search",
            new SearchCustomerContactsInput(created.Id, "Primary", true),
            contextA);
        Assert.Equal(1, contactSearch.TotalCount);
        Assert.Equal(contact.Id, Assert.Single(contactSearch.Items).Id);

        var updatedContact = await executor.ExecuteAsync<UpdateCustomerContactInput, CustomerContactDetail?>(
            "crm.customer-contact.update",
            new UpdateCustomerContactInput(created.Id, contact.Id, "Primary Contact Updated", "Director", "654321", "updated-contact@example.test", true),
            contextA);
        Assert.NotNull(updatedContact);
        Assert.Equal("Primary Contact Updated", updatedContact.Name);
        Assert.Equal("Director", updatedContact.Position);
        Assert.Equal("654321", updatedContact.Phone);

        var tagContext = contextA with { IdempotencyKey = "crm-tag-create-001" };
        var tagInput = new CreateCustomerTagInput("VIP", "重要客户");
        var tag = await executor.ExecuteAsync<CreateCustomerTagInput, CustomerTagDetail>(
            "crm.customer-tag.create", tagInput, tagContext);
        var replayedTag = await executor.ExecuteAsync<CreateCustomerTagInput, CustomerTagDetail>(
            "crm.customer-tag.create", tagInput, tagContext);
        Assert.Equal(tag.Id, replayedTag.Id);
        var tagSearch = await executor.ExecuteAsync<SearchCustomerTagsInput, CustomerTagSearchResult>(
            "crm.customer-tag.search", new SearchCustomerTagsInput("VIP"), contextA);
        Assert.Equal(1, tagSearch.TotalCount);
        Assert.Equal(tag.Id, Assert.Single(tagSearch.Items).Id);
        var attachedTag = await executor.ExecuteAsync<ChangeCustomerTagInput, bool>(
            "crm.customer-tag.change",
            new ChangeCustomerTagInput(created.Id, tag.Id, true),
            contextA);
        Assert.True(attachedTag);
        var associatedTagSearch = await executor.ExecuteAsync<SearchCustomerTagsInput, CustomerTagSearchResult>(
            "crm.customer-tag.search",
            new SearchCustomerTagsInput("VIP", CustomerId: created.Id),
            contextA);
        Assert.Equal(tag.Id, Assert.Single(associatedTagSearch.Items).Id);
        var mappingCount = await ReadCustomerTagMappingCountAsync(options, tenantA, created.Id);
        Assert.Equal(1, mappingCount);

        var followUpContext = contextA with { IdempotencyKey = "crm-follow-up-add-001" };
        var followUpInput = new AddCustomerFollowUpInput(
            created.Id, "Call", "Discussed requirements", DateTimeOffset.UtcNow);
        var followUpId = await executor.ExecuteAsync<AddCustomerFollowUpInput, Guid>(
            "crm.customer.follow-up.add", followUpInput, followUpContext);
        var replayedFollowUpId = await executor.ExecuteAsync<AddCustomerFollowUpInput, Guid>(
            "crm.customer.follow-up.add", followUpInput, followUpContext);
        Assert.Equal(followUpId, replayedFollowUpId);
        Assert.NotEqual(Guid.Empty, followUpId);
        var followUpSearch = await executor.ExecuteAsync<SearchCustomerFollowUpsInput, CustomerFollowUpSearchResult>(
            "crm.customer-follow-up.search",
            new SearchCustomerFollowUpsInput(created.Id, "Call", "requirements"),
            contextA);
        Assert.Equal(followUpId, Assert.Single(followUpSearch.Items).Id);

        var removedTag = await executor.ExecuteAsync<ChangeCustomerTagInput, bool>(
            "crm.customer-tag.change",
            new ChangeCustomerTagInput(created.Id, tag.Id, false),
            contextA);
        Assert.True(removedTag);
        Assert.Equal(0, await ReadCustomerTagMappingCountAsync(options, tenantA, created.Id));

        Assert.False(string.IsNullOrWhiteSpace(created.RowVersion));
        var current = await executor.ExecuteAsync<GetCustomerInput, CustomerDetail?>(
            "crm.customer.get", new GetCustomerInput(created.Id), contextA);
        Assert.NotNull(current);
        Assert.False(string.IsNullOrWhiteSpace(current.RowVersion));

        var updated = await executor.ExecuteAsync<UpdateCustomerInput, CustomerDetail?>(
            "crm.customer.update",
            new UpdateCustomerInput(created.Id, "Updated by capability", null, null, null, null, current.RowVersion),
            contextA);
        Assert.NotNull(updated);
        Assert.False(string.IsNullOrWhiteSpace(updated.RowVersion));
        Assert.Equal("Updated by capability", updated.Name);
        Assert.Empty(updated.Contacts); // Relationship collections are queried independently.

        var contactDisabled = await executor.ExecuteAsync<DisableCustomerContactInput, bool>(
            "crm.customer-contact.disable",
            new DisableCustomerContactInput(created.Id, contact.Id),
            contextA);
        Assert.True(contactDisabled);
        var inactiveContact = await ReadCustomerContactAsync(options, tenantA, contact.Id);
        Assert.Equal(CustomerContactStatus.Inactive, inactiveContact.Status);
        Assert.False(inactiveContact.IsPrimary);

        await Assert.ThrowsAsync<CapabilityConcurrencyException>(async () =>
            await executor.ExecuteAsync<UpdateCustomerInput, CustomerDetail?>(
                "crm.customer.update",
                new UpdateCustomerInput(created.Id, "Stale update", null, null, null, null, current.RowVersion),
                contextA));

        var disabled = await executor.ExecuteAsync<DisableCustomerInput, bool>(
            "crm.customer.disable", new DisableCustomerInput(created.Id), contextA);
        Assert.True(disabled);

        var searchA = await executor.ExecuteAsync<SearchCustomersInput, CustomerSearchResult>(
            "crm.customer.search", new SearchCustomersInput("Acme"), contextA);
        Assert.Equal(1, searchA.TotalCount);
        Assert.Equal(customerAId, Assert.Single(searchA.Items).Id);

        var contextB = new CapabilityExecutionContext(tenantB, Guid.CreateVersion7(), "UI", Guid.CreateVersion7());
        var tagSearchB = await executor.ExecuteAsync<SearchCustomerTagsInput, CustomerTagSearchResult>(
            "crm.customer-tag.search", new SearchCustomerTagsInput("VIP"), contextB);
        Assert.Equal(0, tagSearchB.TotalCount);
        var searchB = await executor.ExecuteAsync<SearchCustomersInput, CustomerSearchResult>(
            "crm.customer.search", new SearchCustomersInput("Acme"), contextB);
        Assert.Equal(1, searchB.TotalCount);
        Assert.Equal(customerBId, Assert.Single(searchB.Items).Id);

        var hiddenCustomer = await executor.ExecuteAsync<GetCustomerInput, CustomerDetail?>(
            "crm.customer.get", new GetCustomerInput(customerAId), contextB);
        Assert.Null(hiddenCustomer);

        var visibleCustomer = await executor.ExecuteAsync<GetCustomerInput, CustomerDetail?>(
            "crm.customer.get", new GetCustomerInput(customerAId), contextA);
        Assert.NotNull(visibleCustomer);
        Assert.Equal(customerAId, visibleCustomer.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await executor.ExecuteAsync<FailingCommandInput, bool>(
                "test.command.fail-after-save", new FailingCommandInput(), contextA));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            executor.ExecuteAsync<FailingBeforeSaveCommandInput, bool>(
                "test.command.fail-before-save", new FailingBeforeSaveCommandInput(), contextA).AsTask());

        // A subsequent command in the same DI scope must not flush pending changes
        // left behind by the failed command's DbContext change tracker.
        await executor.ExecuteAsync<AssignCustomerOwnerInput, bool>(
            "crm.customer.assign-owner",
            new AssignCustomerOwnerInput(customerAId, Guid.CreateVersion7()),
            contextA);
        Assert.Equal(0, await ReadCustomerByNameCountAsync(options, tenantA, "Must Not Persist"));

        var (auditCount, outboxCount, idempotencyCount) = await ReadAuditOutboxCountsAsync(options, tenantA);
        Assert.Equal(12, auditCount);
        Assert.Equal(12, outboxCount);
        Assert.Equal(4, idempotencyCount);
        var dataChanges = await ReadCustomerDataChangesAsync(options, tenantA);
        Assert.Equal(12, dataChanges.Count);
        var customerUpdate = dataChanges.Single(x =>
            x.EntityType == typeof(Customer).FullName &&
            x.Operation == "Updated" &&
            x.ChangedFieldsJson.Contains("\"Field\":\"Name\"", StringComparison.Ordinal));
        Assert.Contains("\"Name\"", customerUpdate.ChangedFieldsJson);
        var customerCreated = dataChanges.Single(x =>
            x.EntityType == typeof(Customer).FullName && x.Operation == "Created");
        Assert.Contains("\"Email\"", customerCreated.ChangedFieldsJson);
        Assert.DoesNotContain("created@example.test", customerCreated.ChangedFieldsJson);
        Assert.True(await OutboxEventIdsMatchPayloadAsync(options, tenantA));

        var createdByFailedCommand = await ReadCustomerByNameCountAsync(options, tenantA, "Must Roll Back");
        Assert.Equal(0, createdByFailedCommand);
    }

    private static async Task<List<AuditDataChangeRecord>> ReadCustomerDataChangesAsync(
        DbContextOptions<TenantDbContext> options, Guid tenantId)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        return await db.AuditDataChanges.AsNoTracking().ToListAsync();
    }

    private static async Task<(int AuditCount, int OutboxCount, int IdempotencyCount)> ReadAuditOutboxCountsAsync(
        DbContextOptions<TenantDbContext> options, Guid tenantId)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        var audits = await db.AuditRecords.CountAsync();
        var outbox = await db.OutboxMessages.CountAsync();
        var idempotency = await db.CapabilityIdempotencyRecords.CountAsync();
        return (audits, outbox, idempotency);
    }

    private static async Task<bool> OutboxEventIdsMatchPayloadAsync(
        DbContextOptions<TenantDbContext> options, Guid tenantId)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        var records = await db.OutboxMessages.AsNoTracking().ToListAsync();
        return records.All(record =>
        {
            using var payload = JsonDocument.Parse(record.PayloadJson);
            return payload.RootElement.GetProperty("eventId").GetGuid() == record.Id;
        });
    }

    private static async Task<int> ReadCustomerByNameCountAsync(
        DbContextOptions<TenantDbContext> options, Guid tenantId, string name)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        return await db.Set<Customer>().CountAsync(x => x.Name == name);
    }

    private static async Task<int> ReadCustomerTagMappingCountAsync(DbContextOptions<TenantDbContext> options, Guid tenantId, Guid customerId)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        return await db.Set<CustomerTagMapping>().CountAsync(x => x.CustomerId == customerId);
    }

    private static async Task<CustomerContact> ReadCustomerContactAsync(
        DbContextOptions<TenantDbContext> options, Guid tenantId, Guid contactId)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        return await db.Set<CustomerContact>().SingleAsync(x => x.Id == contactId);
    }

    private static async Task<Customer> ReadCustomerAsync(DbContextOptions<TenantDbContext> options, Guid tenantId, Guid customerId)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        return await db.Set<Customer>().IgnoreQueryFilters().SingleAsync(x => x.Id == customerId);
    }

    public sealed record FailingCommandInput;
    public sealed record FailingBeforeSaveCommandInput;

    public sealed class FailingBeforeSaveCommandHandler(ITenantDbContextFactory factory)
        : ICapabilityHandler<FailingBeforeSaveCommandInput, bool>
    {
        public async ValueTask<bool> HandleAsync(
            FailingBeforeSaveCommandInput input,
            CapabilityExecutionContext context,
            CancellationToken cancellationToken)
        {
            var db = await factory.CreateAsync(context.TenantId, cancellationToken);
            db.Add(new Customer(
                Guid.CreateVersion7(), context.TenantId, $"FAIL-{Guid.CreateVersion7():N}"[..13],
                "Must Not Persist", CustomerType.Company, context.Actor.UserId!.Value, DateTimeOffset.UtcNow));
            throw new InvalidOperationException("Expected test failure before SaveChanges.");
        }
    }

    public sealed class FailingCommandHandler(ITenantDbContextFactory factory)
        : ICapabilityHandler<FailingCommandInput, bool>
    {
        public async ValueTask<bool> HandleAsync(
            FailingCommandInput input,
            CapabilityExecutionContext context,
            CancellationToken cancellationToken)
        {
            var db = await factory.CreateAsync(context.TenantId, cancellationToken);
            db.Add(new Customer(
                Guid.CreateVersion7(), context.TenantId, $"FAIL-{Guid.CreateVersion7():N}"[..13],
                "Must Roll Back", CustomerType.Company, context.Actor.UserId!.Value, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(cancellationToken);
            throw new InvalidOperationException("Expected test failure after an early SaveChanges.");
        }
    }

    private sealed class TestTenantDbContextFactory(DbContextOptions<TenantDbContext> options)
        : ITenantDbContextFactory, IAsyncDisposable
    {
        private readonly Dictionary<Guid, TenantDbContext> _contexts = [];

        public Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_contexts.TryGetValue(tenantId, out var db))
            {
                db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
                _contexts.Add(tenantId, db);
            }
            return Task.FromResult(db);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var db in _contexts.Values)
                await db.DisposeAsync();
            _contexts.Clear();
        }
    }

    private sealed class AllowActiveTenantMembers : IIdentityReferenceResolver
    {
        public Task<bool> IsActiveTenantMemberAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(tenantId != Guid.Empty && userId != Guid.Empty);
    }

    private sealed class AllowAllFieldPermissionResolver : IFieldPermissionResolver
    {
        public ValueTask<FieldPermissionSet> ResolveAsync(
            Guid tenantId, Guid userId, Guid? organizationId, string entityId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new FieldPermissionSet(
                tenantId, userId,
                new Dictionary<string, FieldPermission>(StringComparer.Ordinal)
                {
                    ["ContactPhone"] = new(true, true),
                    ["Email"] = new(true, true),
                    ["Address"] = new(true, true),
                    ["Contacts.Name"] = new(true, true),
                    ["Contacts.Phone"] = new(true, true),
                    ["Contacts.Email"] = new(true, true),
                    ["FollowUps.Content"] = new(true, true)
                }));
    }

    private sealed class AllowTenantDataScopeResolver : IDataScopeResolver
    {
        public ValueTask<UserDataScope> ResolveAsync(
            Guid tenantId, Guid userId, Guid? organizationId, string resourceType,
            string permissionCode, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new UserDataScope(
                tenantId, userId, [new DataScopeGrant(DataScopeType.Tenant)]));
    }

    private sealed class AllowAllResourceAuthorizationService : IResourceAuthorizationService
    {
        public ValueTask<bool> AuthorizeAsync<TResource>(
            CapabilityExecutionContext context, TResource resource, string resourceType,
            string permissionCode, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(
                context.Actor.IsAuthenticated &&
                resource is ITenantOwnedEntity tenantResource &&
                tenantResource.TenantId == context.TenantId);
    }

    private sealed class AllowAllCapabilityAuthorizer : ICapabilityAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(true);
    }
}
