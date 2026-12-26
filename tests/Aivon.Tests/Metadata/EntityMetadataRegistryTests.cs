using Aivon.Crm;
using Aivon.Abstractions.Authorization;
using Aivon.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Metadata;

public sealed class EntityMetadataRegistryTests
{

    [Fact]
    public void Registry_requires_independent_query_id_and_parent_filter_field_together()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "Contacts", EntityRelationshipKind.OneToMany,
                    "crm.contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts",
                    QueryDefinitionId = "crm.contact.by-customer"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new EntityMetadataRegistry([
                definition,
                new EntityDefinition("crm.contact", "Contact", 1,
                    [new EntityFieldDefinition("CustomerId", "Customer", MetadataFieldKind.Guid)])
            ]));

        Assert.Contains("must configure both", exception.Message);
    }

    [Fact]
    public void Registry_requires_relationship_parent_filter_to_be_a_guid_reference_field()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "Contacts", EntityRelationshipKind.OneToMany,
                    "crm.contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts",
                    QueryDefinitionId = "crm.contact.by-customer",
                    ParentFilterFieldName = "CustomerName"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new EntityMetadataRegistry([
                definition,
                new EntityDefinition("crm.contact", "Contact", 1,
                    [new EntityFieldDefinition("CustomerName", "Customer", MetadataFieldKind.String)])
            ]));

        Assert.Contains("parent filter field must reference a GUID field", exception.Message);
    }

    [Fact]
    public void Crm_module_registers_customer_metadata()
    {
        var services = new ServiceCollection();
        new CrmModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<IEntityMetadataRegistry>();
        var customer = registry.Get("crm.customer");

        Assert.NotNull(customer);
        Assert.Equal("客户", customer.DisplayName);
        Assert.Equal(1, customer.Version);
        Assert.Contains(registry.GetAll(), x => x.Name == "crm.customer");
        Assert.NotNull(registry.Get("crm.customer-contact"));
        Assert.NotNull(registry.Get("crm.customer-follow-up"));
        Assert.NotNull(registry.Get("crm.customer-tag"));
        Assert.NotNull(registry.Get("crm.customer-tag-mapping"));

        var tags = Assert.Single(customer.Relationships, relationship => relationship.Name == "Tags");
        Assert.Equal("crm.customer-tag.search", tags.TargetSearchCapabilityId);
        Assert.Equal("crm.customer-tag.change", tags.AssociateCapabilityId);
        Assert.Equal("customerId", tags.ParentIdArgumentName);
        Assert.Equal("tagId", tags.TargetIdArgumentName);
        Assert.Equal("attach", tags.AssociationFlagArgumentName);
    }


    [Fact]
    public void Registry_accepts_explicit_independent_relationship_query_mapping()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "Contacts", EntityRelationshipKind.OneToMany,
                    "crm.contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts",
                    QueryDefinitionId = "crm.contact.by-customer",
                    ParentFilterFieldName = "CustomerId"
                }
            ]
        };

        var registry = new EntityMetadataRegistry([
            definition,
            new EntityDefinition("crm.contact", "Contact", 1,
                [new EntityFieldDefinition("CustomerId", "客户", MetadataFieldKind.Guid)])
        ]);

        var relationship = Assert.Single(registry.Get("crm.customer")!.Relationships);
        Assert.Equal("crm.contact.by-customer", relationship.QueryDefinitionId);
        Assert.Equal("CustomerId", relationship.ParentFilterFieldName);
    }

    [Theory]
    [InlineData("CustomerId;drop", null)]
    [InlineData(null, "crm.contact;drop")]
    public void Registry_rejects_unsafe_independent_relationship_query_mapping(
        string? parentFilterFieldName, string? queryDefinitionId)
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "Contacts", EntityRelationshipKind.OneToMany,
                    "crm.contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts",
                    ParentFilterFieldName = parentFilterFieldName,
                    QueryDefinitionId = queryDefinitionId
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new EntityMetadataRegistry([
                definition,
                new EntityDefinition("crm.contact", "Contact", 1, [])
            ]));

        Assert.Contains("invalid child key, identifier or independent query mapping", exception.Message);
    }

    [Fact]
    public void Registry_infers_read_only_strategy_and_preserves_standard_crud_strategy()
    {
        var readOnly = new EntityDefinition("system.audit", "Audit", 1, [], IsReadOnly: true);
        var standard = new EntityDefinition("settings.category", "Category", 1, [])
        {
            CrudStrategy = EntityCrudStrategy.StandardCrud
        };
        var registry = new EntityMetadataRegistry([readOnly, standard]);

        Assert.Equal(EntityCrudStrategy.ReadOnly, registry.Get("system.audit")!.CrudStrategy);
        Assert.Equal(EntityCrudStrategy.StandardCrud, registry.Get("settings.category")!.CrudStrategy);
    }

    [Fact]
    public void Read_only_entity_cannot_enable_standard_crud()
    {
        var definition = new EntityDefinition("system.audit", "Audit", 1, [], IsReadOnly: true)
        {
            CrudStrategy = EntityCrudStrategy.StandardCrud
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new EntityMetadataRegistry([definition]));

        Assert.Contains("cannot use", exception.Message);
    }

    [Fact]
    public void Registry_rejects_unsafe_detail_and_update_argument_names()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            DetailIdArgumentName = "customerId;drop",
            UpdateIdArgumentName = "customerId"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new EntityMetadataRegistry([definition]));

        Assert.Contains("invalid detail, update or concurrency field mapping", exception.Message);
    }

    [Fact]
    public void Registry_rejects_unsafe_child_relationship_identifier_mapping()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "Contacts", EntityRelationshipKind.OneToMany,
                    "crm.contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts",
                    ChildIdArgumentName = "contactId;drop"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new EntityMetadataRegistry([
                definition,
                new EntityDefinition("crm.contact", "Contact", 1, [])
            ]));

        Assert.Contains("invalid child key, identifier or independent query mapping", exception.Message);
    }

    [Fact]
    public void Registry_rejects_many_to_many_relationship_without_both_join_keys()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Tags", "Tags", EntityRelationshipKind.ManyToMany,
                    "crm.tag", "crm.tag.by-customer",
                    JoinEntityId: "crm.customer-tag",
                    JoinParentKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Tags"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new EntityMetadataRegistry([definition]));

        Assert.Contains("invalid key/join configuration", exception.Message);
    }

    [Fact]
    public void Registry_rejects_many_to_many_association_without_explicit_capability_argument_mapping()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Tags", "Tags", EntityRelationshipKind.ManyToMany,
                    "crm.tag", "crm.customer.get",
                    JoinEntityId: "crm.customer-tag",
                    JoinParentKeyField: "CustomerId",
                    JoinChildKeyField: "TagId",
                    AssociateCapabilityId: "crm.customer-tag.change")
                {
                    ResultCollectionProperty = "Tags"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new EntityMetadataRegistry(
            [
                definition,
                new EntityDefinition("crm.tag", "Tag", 1, []),
                new EntityDefinition("crm.customer-tag", "Customer Tag", 1, [])
            ]));

        Assert.Contains("invalid association capability argument mapping", exception.Message);
    }

    [Fact]
    public void Registry_rejects_relationships_with_unregistered_target_entities()
    {
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "Contacts", EntityRelationshipKind.OneToMany,
                    "crm.missing-contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts"
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new EntityMetadataRegistry([definition]));

        Assert.Contains("unknown target entity 'crm.missing-contact'", exception.Message);
    }

    [Fact]
    public void Registry_rejects_duplicate_relationship_names()
    {
        var relationship = new EntityRelationshipDefinition(
            "Contacts", "Contacts", EntityRelationshipKind.OneToMany,
            "crm.contact", "crm.contact.by-customer",
            ParentKeyField: "Id", ChildKeyField: "CustomerId")
        {
            ResultCollectionProperty = "Contacts"
        };
        var definition = new EntityDefinition("crm.customer", "Customer", 1, [])
        {
            Relationships = [relationship, relationship]
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new EntityMetadataRegistry([definition]));

        Assert.Contains("duplicate relationship 'Contacts'", exception.Message);
    }

    [Fact]
    public void Duplicate_entity_metadata_ids_fail_fast()
    {
        var definition = new EntityDefinition("test.entity", "Test", 1, []);
        var services = new ServiceCollection();
        services.AddEntityMetadata(definition);
        services.AddEntityMetadata(definition);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<IEntityMetadataRegistry>());
    }
    [Fact]
    public async Task Permission_filtered_metadata_hides_unreadable_fields_and_marks_non_writable_fields_read_only()
    {
        var definition = new EntityDefinition(
            "crm.customer",
            "客户",
            1,
            [
                new EntityFieldDefinition("Name", "客户名称", MetadataFieldKind.String),
                new EntityFieldDefinition(
                    "ContactPhone", "联系电话", MetadataFieldKind.String,
                    DataClassification: MetadataDataClassification.PersonalInformation),
                new EntityFieldDefinition(
                    "Email", "电子邮箱", MetadataFieldKind.String,
                    DataClassification: MetadataDataClassification.PersonalInformation)
            ]);
        var resolver = new StubFieldPermissionResolver(new FieldPermissionSet(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new Dictionary<string, FieldPermission>(StringComparer.Ordinal)
            {
                ["ContactPhone"] = new(true, false),
                ["Email"] = new(false, false)
            }));
        var filter = new MetadataFieldPermissionFilter(resolver);

        var filtered = await filter.FilterAsync(
            resolver.Permissions.TenantId,
            resolver.Permissions.UserId,
            null,
            definition);

        var name = Assert.Single(filtered.Fields, x => x.Name == "Name");
        var phone = Assert.Single(filtered.Fields, x => x.Name == "ContactPhone");
        Assert.False(name.IsReadOnly);
        Assert.True(phone.IsReadOnly);
        Assert.DoesNotContain(filtered.Fields, x => x.Name == "Email");
    }

    private sealed class StubFieldPermissionResolver(FieldPermissionSet permissions)
        : IFieldPermissionResolver
    {
        public FieldPermissionSet Permissions { get; } = permissions;

        public ValueTask<FieldPermissionSet> ResolveAsync(
            Guid tenantId,
            Guid userId,
            Guid? organizationId,
            string entityId,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(Permissions);
    }

}
