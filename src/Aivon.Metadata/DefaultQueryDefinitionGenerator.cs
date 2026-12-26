namespace Aivon.Metadata;

/// <summary>
/// Builds the conventional list query from entity metadata. Explicitly registered
/// QueryDefinitions take precedence and can replace this generated default.
/// </summary>
public sealed class DefaultQueryDefinitionGenerator : IQueryDefinitionGenerator
{
    private static readonly QueryFilterOperator[] OrderedComparisonOperators =
    [
        QueryFilterOperator.Equals,
        QueryFilterOperator.GreaterThan,
        QueryFilterOperator.GreaterThanOrEqual,
        QueryFilterOperator.LessThan,
        QueryFilterOperator.LessThanOrEqual,
        QueryFilterOperator.Between,
        QueryFilterOperator.In
    ];

    public QueryDefinition Generate(
        EntityDefinition entity,
        int pageSize = 20,
        int maximumPageSize = 100)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.IsNullOrWhiteSpace(entity.Name))
            throw new ArgumentException("Entity metadata must have an ID.", nameof(entity));
        if (pageSize < 1 || maximumPageSize < 1 ||
            maximumPageSize > 500 || pageSize > maximumPageSize)
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Query page-size limits are invalid.");

        var listFields = entity.Fields
            .Select((field, index) => (Field: field, Index: index))
            .Where(x => IsListField(x.Field))
            .OrderBy(x => x.Field.ListOrder ?? x.Index)
            .ThenBy(x => x.Index)
            .ToArray();

        var columns = listFields
            .Select((item, index) => new QueryColumnDefinition(
                item.Field.Name,
                item.Field.ListOrder ?? index,
                item.Field.ListWidth,
                item.Field.ListFormat))
            .ToArray();

        var filters = entity.Fields
            .Where(IsFilterField)
            .Select(field => new QueryFilterDefinition(
                field.Name,
                GetOperators(field)))
            .Where(filter => filter.Operators.Count > 0)
            .ToArray();

        var defaultSort = listFields
            .Where(x => x.Field.IsSortable)
            .Select(x => new QuerySortDefinition(x.Field.Name))
            .Take(1)
            .ToArray();

        return new QueryDefinition(
            Id: $"{entity.Name}.default",
            EntityId: entity.Name,
            Name: "default",
            DisplayName: $"{entity.DisplayName}列表",
            Columns: columns,
            Filters: filters,
            DefaultSorting: defaultSort,
            PageSize: pageSize,
            MaximumPageSize: maximumPageSize,
            RequiredPermission: entity.RequiredPermission,
            IsEnabled: columns.Length > 0,
            SearchCapabilityId: entity.DefaultSearchCapabilityId)
        {
            SearchArgumentMappings = entity.SearchArgumentMappings,
            PageArgumentName = entity.SearchPageArgumentName,
            PageSizeArgumentName = entity.SearchPageSizeArgumentName
        };
    }

    private static bool IsListField(EntityFieldDefinition field)
    {
        if (!field.IsVisible || IsFrameworkField(field.Name) ||
            field.Name.Contains('.'))
            return false;

        if (field.IsListVisible == false)
            return false;
        if (field.DataClassification != MetadataDataClassification.Normal &&
            field.IsListVisible != true)
            return false;

        // Reference IDs are not useful display values by default. A module may
        // opt in explicitly after registering a safe reference display strategy.
        return field.Kind != MetadataFieldKind.Reference || field.IsListVisible == true;
    }

    private static bool IsFilterField(EntityFieldDefinition field)
    {
        if (!field.IsVisible || !field.IsFilterable ||
            IsFrameworkField(field.Name) ||
            field.Name.Contains('.'))
            return false;

        return field.DataClassification == MetadataDataClassification.Normal ||
               field.IsListVisible == true;
    }

    private static IReadOnlyList<QueryFilterOperator> GetOperators(EntityFieldDefinition field)
    {
        if (field.Kind == MetadataFieldKind.String)
        {
            return field.IsSearchable
                ?
                [
                    QueryFilterOperator.Equals,
                    QueryFilterOperator.Contains,
                    QueryFilterOperator.StartsWith
                ]
                : [QueryFilterOperator.Equals];
        }

        return field.Kind switch
        {
            MetadataFieldKind.Integer or MetadataFieldKind.Decimal or
                MetadataFieldKind.Date or MetadataFieldKind.DateTime =>
                OrderedComparisonOperators,
            MetadataFieldKind.Boolean or MetadataFieldKind.Guid or
                MetadataFieldKind.Enum or MetadataFieldKind.Reference =>
                [QueryFilterOperator.Equals, QueryFilterOperator.In],
            _ => []
        };
    }

    private static bool IsFrameworkField(string name) =>
        name.Equals("Id", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("TenantId", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("RowVersion", StringComparison.OrdinalIgnoreCase);
}
