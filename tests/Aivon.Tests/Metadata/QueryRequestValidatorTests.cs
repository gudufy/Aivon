using System.Text.Json;
using Aivon.Metadata;
using Xunit;

namespace Aivon.Tests.Metadata;

public sealed class QueryRequestValidatorTests
{
    [Fact]
    public void Validator_applies_default_paging_and_sorting()
    {
        var validator = new QueryRequestValidator(new SingleEntityRegistry(Entity()));
        var result = validator.Validate(Query(), new QueryRequest());

        Assert.True(result.IsValid);
        Assert.NotNull(result.Request);
        Assert.Equal(1, result.Request.Page);
        Assert.Equal(20, result.Request.PageSize);
        Assert.Equal("Name", Assert.Single(result.Request.Sorting).FieldName);
    }

    [Fact]
    public void Validator_rejects_unknown_filter_fields_and_operators()
    {
        using var value = JsonDocument.Parse("\"A\"");
        var validator = new QueryRequestValidator(new SingleEntityRegistry(Entity()));
        var result = validator.Validate(Query(), new QueryRequest(
            Filters: [new QueryFilter("Phone", QueryFilterOperator.Contains, value.RootElement.Clone())]));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, x => x.Code == "FILTER_NOT_ALLOWED");
    }

    [Fact]
    public void Validator_rejects_values_that_do_not_match_metadata_field_types()
    {
        using var value = JsonDocument.Parse("123");
        var validator = new QueryRequestValidator(new SingleEntityRegistry(Entity()));
        var result = validator.Validate(Query(), new QueryRequest(
            Filters: [new QueryFilter("Name", QueryFilterOperator.Contains, value.RootElement.Clone())]));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, x => x.Code == "INVALID_FILTER_VALUE");
    }

    [Fact]
    public void Validator_rejects_page_sizes_above_the_query_limit()
    {
        var validator = new QueryRequestValidator(new SingleEntityRegistry(Entity()));
        var result = validator.Validate(Query(), new QueryRequest(PageSize: 101));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, x => x.Code == "PAGE_SIZE_EXCEEDED");
    }

    [Fact]
    public void Validator_rejects_sorting_by_hidden_or_non_sortable_fields()
    {
        var validator = new QueryRequestValidator(new SingleEntityRegistry(Entity()));
        var result = validator.Validate(Query(), new QueryRequest(
            Sorting: [new QuerySort("Phone", QuerySortDirection.Ascending)]));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, x => x.Code == "SORT_NOT_ALLOWED");
    }

    private static EntityDefinition Entity() =>
        new(
            "crm.customer",
            "Customer",
            1,
            [
                new EntityFieldDefinition("Name", "Name", MetadataFieldKind.String,
                    IsSearchable: true, IsFilterable: true, IsSortable: true, MaxLength: 100),
                new EntityFieldDefinition("Phone", "Phone", MetadataFieldKind.String,
                    IsVisible: false, IsFilterable: false, IsSortable: false)
            ],
            RequiredPermission: "crm.customer.view");

    private static QueryDefinition Query() =>
        new(
            "crm.customer.default",
            "crm.customer",
            "default",
            "Customer list",
            [new QueryColumnDefinition("Name", 0)],
            [new QueryFilterDefinition("Name",
                [QueryFilterOperator.Contains, QueryFilterOperator.StartsWith])],
            [new QuerySortDefinition("Name")],
            PageSize: 20,
            MaximumPageSize: 100);

    private sealed class SingleEntityRegistry(EntityDefinition entity) : IEntityMetadataRegistry
    {
        public EntityDefinition? Get(string entityId) =>
            string.Equals(entity.Name, entityId, StringComparison.OrdinalIgnoreCase) ? entity : null;

        public IReadOnlyCollection<EntityDefinition> GetAll() => [entity];
    }
}
