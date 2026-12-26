using Aivon.Metadata;
using Xunit;

namespace Aivon.Tests.Metadata;

public sealed class DefaultQueryDefinitionGeneratorTests
{
    [Fact]
    public void Generator_builds_list_columns_filters_sorting_and_permission_from_entity_metadata()
    {
        var entity = new EntityDefinition(
            "crm.customer",
            "客户",
            1,
            [
                new EntityFieldDefinition("Id", "Id", MetadataFieldKind.Guid, IsSortable: true),
                new EntityFieldDefinition("TenantId", "Tenant", MetadataFieldKind.Guid),
                new EntityFieldDefinition("Code", "客户编号", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true, IsSortable: true)
                {
                    ListOrder = 0,
                    ListWidth = 150
                },
                new EntityFieldDefinition("Name", "客户名称", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true, IsSortable: true)
                {
                    ListOrder = 1,
                    ListFormat = "text"
                },
                new EntityFieldDefinition("Email", "邮箱", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true,
                    DataClassification: MetadataDataClassification.PersonalInformation),
                new EntityFieldDefinition("Status", "状态", MetadataFieldKind.Enum,
                    IsFilterable: true, IsSortable: true,
                    Options: [new MetadataOption("active", "正常"), new MetadataOption("disabled", "停用")]),
                new EntityFieldDefinition("OwnerUserId", "负责人", MetadataFieldKind.Reference,
                    IsFilterable: true, ReferenceEntityId: "identity.user"),
                new EntityFieldDefinition("Hidden", "隐藏字段", MetadataFieldKind.String,
                    IsVisible: false, IsFilterable: true),
                new EntityFieldDefinition("Contacts.Name", "联系人", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true)
            ],
            RequiredPermission: "crm.customer.view");

        var query = new DefaultQueryDefinitionGenerator().Generate(entity);

        Assert.Equal("crm.customer.default", query.Id);
        Assert.Equal("客户列表", query.DisplayName);
        Assert.Equal("crm.customer.view", query.RequiredPermission);
        Assert.Equal(20, query.PageSize);
        Assert.Equal(100, query.MaximumPageSize);
        Assert.Equal(new[] { "Code", "Name", "Status" },
            query.Columns.Select(x => x.FieldName));
        Assert.Equal(150, query.Columns[0].Width);
        Assert.Equal("text", query.Columns[1].Format);
        Assert.Equal(new[] { "Code" }, query.DefaultSorting.Select(x => x.FieldName));
        Assert.Equal(new[] { "Code", "Name", "Status", "OwnerUserId" },
            query.Filters.Select(x => x.FieldName));
        Assert.Equal(
            new[]
            {
                QueryFilterOperator.Equals,
                QueryFilterOperator.Contains,
                QueryFilterOperator.StartsWith
            },
            query.Filters.Single(x => x.FieldName == "Name").Operators);
        Assert.Equal(
            new[] { QueryFilterOperator.Equals, QueryFilterOperator.In },
            query.Filters.Single(x => x.FieldName == "Status").Operators);
        Assert.Equal(
            new[] { QueryFilterOperator.Equals, QueryFilterOperator.In },
            query.Filters.Single(x => x.FieldName == "OwnerUserId").Operators);
    }

    [Fact]
    public void Generator_allows_sensitive_column_only_when_explicitly_enabled_for_list()
    {
        var entity = new EntityDefinition(
            "crm.contact",
            "联系人",
            1,
            [
                new EntityFieldDefinition("Name", "姓名", MetadataFieldKind.String),
                new EntityFieldDefinition("Phone", "电话", MetadataFieldKind.String,
                    DataClassification: MetadataDataClassification.PersonalInformation)
                {
                    IsListVisible = true
                }
            ]);

        var query = new DefaultQueryDefinitionGenerator().Generate(entity);

        Assert.Equal(new[] { "Name", "Phone" }, query.Columns.Select(x => x.FieldName));
    }

    [Fact]
    public void Registry_generates_default_query_when_module_does_not_register_one()
    {
        var entity = new EntityDefinition(
            "inventory.product",
            "商品",
            1,
            [
                new EntityFieldDefinition("Sku", "SKU", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true, IsSortable: true)
            ]);
        var entityRegistry = new EntityMetadataRegistry([entity]);

        var registry = new QueryDefinitionRegistry([], entityRegistry);

        var generated = Assert.Single(registry.GetForEntity("inventory.product"));
        Assert.Equal("inventory.product.default", generated.Id);
        Assert.Equal(new[] { "Sku" }, generated.Columns.Select(x => x.FieldName));
    }

    [Fact]
    public void Registry_does_not_add_generated_default_when_custom_query_exists()
    {
        var entity = new EntityDefinition(
            "inventory.product",
            "商品",
            1,
            [
                new EntityFieldDefinition("Sku", "SKU", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true, IsSortable: true)
            ]);
        var entityRegistry = new EntityMetadataRegistry([entity]);
        var custom = new QueryDefinition(
            "inventory.product.active",
            "inventory.product",
            "active",
            "在售商品",
            [new QueryColumnDefinition("Sku")],
            [new QueryFilterDefinition("Sku", [QueryFilterOperator.Contains])],
            [new QuerySortDefinition("Sku")]);

        var registry = new QueryDefinitionRegistry([custom], entityRegistry);

        var registered = Assert.Single(registry.GetForEntity("inventory.product"));
        Assert.Equal("inventory.product.active", registered.Id);
    }

    [Fact]
    public void Generator_carries_entity_search_capability_argument_mappings()
    {
        var entity = new EntityDefinition(
            "crm.customer", "客户", 1,
            [new EntityFieldDefinition("Name", "客户名称", MetadataFieldKind.String,
                IsSearchable: true, IsFilterable: true)])
        {
            DefaultSearchCapabilityId = "crm.customer.search",
            SearchArgumentMappings = new Dictionary<string, string>
            {
                ["Name"] = "keyword"
            },
            SearchPageArgumentName = "page",
            SearchPageSizeArgumentName = "limit"
        };

        var query = new DefaultQueryDefinitionGenerator().Generate(entity);

        Assert.Equal("crm.customer.search", query.SearchCapabilityId);
        Assert.Equal("keyword", query.SearchArgumentMappings["Name"]);
        Assert.Equal("page", query.PageArgumentName);
        Assert.Equal("limit", query.PageSizeArgumentName);
    }

    [Fact]
    public void Generator_rejects_invalid_page_size_limits()
    {
        var entity = new EntityDefinition(
            "inventory.product",
            "商品",
            1,
            [new EntityFieldDefinition("Sku", "SKU", MetadataFieldKind.String)]);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DefaultQueryDefinitionGenerator().Generate(entity, pageSize: 101, maximumPageSize: 100));
    }
}
