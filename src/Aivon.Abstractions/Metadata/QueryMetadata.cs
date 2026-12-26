namespace Aivon.Metadata;

public enum QueryFilterOperator
{
    Equals = 1,
    Contains = 2,
    StartsWith = 3,
    GreaterThan = 4,
    GreaterThanOrEqual = 5,
    LessThan = 6,
    LessThanOrEqual = 7,
    Between = 8,
    In = 9
}

public enum QuerySortDirection
{
    Ascending = 1,
    Descending = 2
}

public sealed record QueryColumnDefinition(
    string FieldName,
    int Order = 0,
    int? Width = null,
    string? Format = null,
    bool IsVisible = true);

public sealed record QueryFilterDefinition(
    string FieldName,
    IReadOnlyList<QueryFilterOperator> Operators);

public sealed record QuerySortDefinition(
    string FieldName,
    QuerySortDirection Direction = QuerySortDirection.Ascending);

public sealed record QueryDefinition(
    string Id,
    string EntityId,
    string Name,
    string DisplayName,
    IReadOnlyList<QueryColumnDefinition> Columns,
    IReadOnlyList<QueryFilterDefinition> Filters,
    IReadOnlyList<QuerySortDefinition> DefaultSorting,
    int PageSize = 20,
    int MaximumPageSize = 100,
    string? RequiredPermission = null,
    bool IsEnabled = true,
    string? SearchCapabilityId = null)
{
    /// <summary>Maps allowed entity filter fields to explicit input argument names on the search capability.</summary>
    public IReadOnlyDictionary<string, string> SearchArgumentMappings { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public string PageArgumentName { get; init; } = "pageNumber";
    public string PageSizeArgumentName { get; init; } = "pageSize";
}

public interface IQueryDefinitionGenerator
{
    QueryDefinition Generate(
        EntityDefinition entity,
        int pageSize = 20,
        int maximumPageSize = 100);
}

public interface IQueryDefinitionRegistry
{
    QueryDefinition? Get(string queryId);
    IReadOnlyCollection<QueryDefinition> GetAll();
    IReadOnlyCollection<QueryDefinition> GetForEntity(string entityId);
}
