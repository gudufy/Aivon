using Aivon.Metadata;
using Xunit;

namespace Aivon.Tests.Metadata;

public sealed class QueryDefinitionRegistryTests
{
    [Fact]
    public void Registry_validates_query_fields_operators_and_paging()
    {
        var entity = Entity();
        var registry = new QueryDefinitionRegistry([Query()], new SingleEntityRegistry(entity));

        var query = Assert.Single(registry.GetForEntity("CRM.CUSTOMER"));
        Assert.Equal("crm.customer", query.EntityId);
        Assert.Equal("crm.customer.view", query.RequiredPermission);
        Assert.Equal("crm.customer.search", query.SearchCapabilityId);
        Assert.Equal(100, query.MaximumPageSize);
    }

    [Fact]
    public void Registry_rejects_filtering_on_non_filterable_fields()
    {
        var invalid = Query() with
        {
            Filters = [new QueryFilterDefinition("Phone", [QueryFilterOperator.Contains])]
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new QueryDefinitionRegistry([invalid], new SingleEntityRegistry(Entity())));

        Assert.Contains("non-filterable field 'Phone'", exception.Message);
    }

    [Fact]
    public void Registry_rejects_unsupported_filter_operators_for_field_type()
    {
        var invalid = Query() with
        {
            Filters = [new QueryFilterDefinition("Name", [QueryFilterOperator.GreaterThan])]
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new QueryDefinitionRegistry([invalid], new SingleEntityRegistry(Entity())));

        Assert.Contains("unsupported filter operators", exception.Message);
    }

    [Fact]
    public void Registry_rejects_search_argument_mapping_for_unconfigured_filter()
    {
        var invalid = Query() with
        {
            SearchArgumentMappings = new Dictionary<string, string>
            {
                ["Phone"] = "phone"
            }
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new QueryDefinitionRegistry([invalid], new SingleEntityRegistry(Entity())));

        Assert.Contains("invalid search argument mapping", exception.Message);
    }

    [Fact]
    public void Permission_filter_removes_search_mappings_for_hidden_fields()
    {
        var query = Query() with
        {
            SearchArgumentMappings = new Dictionary<string, string>
            {
                ["Name"] = "keyword",
                ["Phone"] = "phone"
            }
        };
        var filteredEntity = Entity() with
        {
            Fields =
            [
                new EntityFieldDefinition("Name", "Name", MetadataFieldKind.String,
                    IsFilterable: true, IsSortable: true)
            ]
        };

        var filtered = new QueryDefinitionPermissionFilter().Filter(query, filteredEntity);

        Assert.NotNull(filtered);
        Assert.Equal("keyword", filtered.SearchArgumentMappings["Name"]);
        Assert.DoesNotContain("Phone", filtered.SearchArgumentMappings.Keys);
    }

    [Fact]
    public void Registry_rejects_unbounded_or_invalid_page_sizes()
    {
        var invalid = Query() with { MaximumPageSize = 10000 };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new QueryDefinitionRegistry([invalid], new SingleEntityRegistry(Entity())));

        Assert.Contains("invalid page-size limits", exception.Message);
    }

    [Fact]
    public void Permission_filter_removes_columns_filters_and_sorting_for_hidden_fields()
    {
        var query = Query();
        var filteredEntity = Entity() with
        {
            Fields =
            [
                new EntityFieldDefinition("Name", "Name", MetadataFieldKind.String,
                    IsFilterable: true, IsSortable: true)
            ]
        };

        var filtered = new QueryDefinitionPermissionFilter().Filter(query, filteredEntity);

        Assert.NotNull(filtered);
        Assert.Equal(new[] { "Name" }, filtered.Columns.Select(x => x.FieldName));
        Assert.Equal(new[] { "Name" }, filtered.Filters.Select(x => x.FieldName));
        Assert.Equal(new[] { "Name" }, filtered.DefaultSorting.Select(x => x.FieldName));
    }

    [Fact]
    public void Permission_filter_hides_list_disabled_columns_and_sorting_but_keeps_allowed_filters()
    {
        var query = Query() with
        {
            Columns =
            [
                new QueryColumnDefinition("Name", 0),
                new QueryColumnDefinition("Phone", 1)
            ],
            Filters =
            [
                new QueryFilterDefinition("Name", [QueryFilterOperator.Contains]),
                new QueryFilterDefinition("Phone", [QueryFilterOperator.Equals])
            ],
            DefaultSorting = [new QuerySortDefinition("Name"), new QuerySortDefinition("Phone")]
        };
        var filteredEntity = Entity() with
        {
            Fields =
            [
                new EntityFieldDefinition("Name", "Name", MetadataFieldKind.String,
                    IsFilterable: true, IsSortable: true),
                new EntityFieldDefinition("Phone", "Phone", MetadataFieldKind.String,
                    IsFilterable: true, IsSortable: true)
                {
                    IsListVisible = false
                }
            ]
        };

        var filtered = new QueryDefinitionPermissionFilter().Filter(query, filteredEntity);

        Assert.NotNull(filtered);
        Assert.Equal(new[] { "Name" }, filtered.Columns.Select(x => x.FieldName));
        Assert.Equal(new[] { "Name", "Phone" }, filtered.Filters.Select(x => x.FieldName));
        Assert.Equal(new[] { "Name" }, filtered.DefaultSorting.Select(x => x.FieldName));
    }

    private static EntityDefinition Entity() =>
        new(
            "crm.customer",
            "Customer",
            1,
            [
                new EntityFieldDefinition("Name", "Name", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true, IsSortable: true),
                new EntityFieldDefinition("Phone", "Phone", MetadataFieldKind.String,
                    IsFilterable: false, DataClassification: MetadataDataClassification.PersonalInformation)
            ],
            RequiredPermission: "crm.customer.view");

    private static QueryDefinition Query() =>
        new(
            "crm.customer.default",
            "crm.customer",
            "default",
            "Customer list",
            [
                new QueryColumnDefinition("Name", 0),
                new QueryColumnDefinition("Phone", 1)
            ],
            [
                new QueryFilterDefinition("Name",
                    [QueryFilterOperator.Contains, QueryFilterOperator.StartsWith])
            ],
            [new QuerySortDefinition("Name")],
            PageSize: 20,
            MaximumPageSize: 100,
            SearchCapabilityId: "crm.customer.search");

    private sealed class SingleEntityRegistry(EntityDefinition entity) : IEntityMetadataRegistry
    {
        public EntityDefinition? Get(string entityId) =>
            string.Equals(entity.Name, entityId, StringComparison.OrdinalIgnoreCase) ? entity : null;

        public IReadOnlyCollection<EntityDefinition> GetAll() => [entity];
    }
}
