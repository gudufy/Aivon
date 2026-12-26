using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Metadata;

public sealed class QueryDefinitionRegistry : IQueryDefinitionRegistry
{
    private readonly IReadOnlyDictionary<string, QueryDefinition> _definitions;

    public QueryDefinitionRegistry(
        IEnumerable<QueryDefinition> definitions,
        IEntityMetadataRegistry entityMetadataRegistry,
        IQueryDefinitionGenerator? queryDefinitionGenerator = null)
    {
        ArgumentNullException.ThrowIfNull(entityMetadataRegistry);
        _definitions = Build(
            definitions,
            entityMetadataRegistry,
            queryDefinitionGenerator ?? new DefaultQueryDefinitionGenerator());
    }

    public QueryDefinition? Get(string queryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queryId);
        return _definitions.GetValueOrDefault(queryId);
    }

    public IReadOnlyCollection<QueryDefinition> GetAll() => _definitions.Values.ToArray();

    public IReadOnlyCollection<QueryDefinition> GetForEntity(string entityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);
        return _definitions.Values
            .Where(x => string.Equals(x.EntityId, entityId, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static IReadOnlyDictionary<string, QueryDefinition> Build(
        IEnumerable<QueryDefinition> definitions,
        IEntityMetadataRegistry entityMetadataRegistry,
        IQueryDefinitionGenerator queryDefinitionGenerator)
    {
        var result = new Dictionary<string, QueryDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Id))
                throw new InvalidOperationException("Query definition ID cannot be empty.");
            if (string.IsNullOrWhiteSpace(definition.Name))
                throw new InvalidOperationException($"Query definition '{definition.Id}' must have a name.");
            if (definition.PageSize < 1 || definition.MaximumPageSize < 1 ||
                definition.MaximumPageSize > 500 || definition.PageSize > definition.MaximumPageSize)
                throw new InvalidOperationException(
                    $"Query definition '{definition.Id}' has invalid page-size limits.");

            var entity = entityMetadataRegistry.Get(definition.EntityId)
                ?? throw new InvalidOperationException(
                    $"Query definition '{definition.Id}' references unknown entity '{definition.EntityId}'.");
            var fields = entity.Fields.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);

            ValidateUnique(definition.Id, "column", definition.Columns.Select(x => x.FieldName));
            ValidateUnique(definition.Id, "filter", definition.Filters.Select(x => x.FieldName));
            ValidateUnique(definition.Id, "sort", definition.DefaultSorting.Select(x => x.FieldName));

            foreach (var column in definition.Columns)
            {
                if (!fields.ContainsKey(column.FieldName))
                    throw new InvalidOperationException(
                        $"Query definition '{definition.Id}' references unknown column '{column.FieldName}'.");
                if (column.Width is <= 0 or > 2000)
                    throw new InvalidOperationException(
                        $"Query definition '{definition.Id}' has invalid width for '{column.FieldName}'.");
            }

            foreach (var filter in definition.Filters)
            {
                if (!fields.TryGetValue(filter.FieldName, out var field) || !field.IsFilterable)
                    throw new InvalidOperationException(
                        $"Query definition '{definition.Id}' uses non-filterable field '{filter.FieldName}'.");
                if (filter.Operators.Count == 0 ||
                    filter.Operators.Distinct().Count() != filter.Operators.Count ||
                    filter.Operators.Any(x => !IsOperatorSupported(field.Kind, x)))
                    throw new InvalidOperationException(
                        $"Query definition '{definition.Id}' has unsupported filter operators for '{filter.FieldName}'.");
            }

            foreach (var sort in definition.DefaultSorting)
            {
                if (!fields.TryGetValue(sort.FieldName, out var field) || !field.IsSortable)
                    throw new InvalidOperationException(
                        $"Query definition '{definition.Id}' uses non-sortable field '{sort.FieldName}'.");
            }

            var allowedFilterFields = definition.Filters
                .Select(filter => filter.FieldName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var mapping in definition.SearchArgumentMappings)
            {
                if (!allowedFilterFields.Contains(mapping.Key) ||
                    string.IsNullOrWhiteSpace(mapping.Value) ||
                    !IsSafeArgumentName(mapping.Value))
                    throw new InvalidOperationException(
                        $"Query definition '{definition.Id}' has an invalid search argument mapping for '{mapping.Key}'.");
            }
            if (string.IsNullOrWhiteSpace(definition.PageArgumentName) ||
                string.IsNullOrWhiteSpace(definition.PageSizeArgumentName) ||
                !IsSafeArgumentName(definition.PageArgumentName) ||
                !IsSafeArgumentName(definition.PageSizeArgumentName) ||
                string.Equals(definition.PageArgumentName, definition.PageSizeArgumentName, StringComparison.OrdinalIgnoreCase) ||
                definition.SearchArgumentMappings.Values.Any(argument =>
                    string.Equals(argument, definition.PageArgumentName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(argument, definition.PageSizeArgumentName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(
                    $"Query definition '{definition.Id}' has invalid paging/search argument names.");

            var normalized = definition with
            {
                EntityId = entity.Name,
                RequiredPermission = definition.RequiredPermission ?? entity.RequiredPermission
            };
            if (!result.TryAdd(normalized.Id, normalized))
                throw new InvalidOperationException(
                    $"Query definition '{normalized.Id}' is registered more than once.");
        }

        // Generate a conventional list query for every entity without an explicit
        // query definition. Module-specific definitions always take precedence.
        foreach (var entity in entityMetadataRegistry.GetAll().Where(x => x.IsEnabled))
        {
            if (result.Values.Any(query =>
                    string.Equals(query.EntityId, entity.Name, StringComparison.OrdinalIgnoreCase)))
                continue;

            var generated = queryDefinitionGenerator.Generate(entity);
            if (generated.IsEnabled && !result.TryAdd(generated.Id, generated))
                throw new InvalidOperationException(
                    $"Generated query definition '{generated.Id}' conflicts with a registered query.");
        }

        return result;
    }

    private static void ValidateUnique(string queryId, string kind, IEnumerable<string> fieldNames)
    {
        var duplicate = fieldNames
            .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(x => x.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException(
                $"Query definition '{queryId}' contains duplicate {kind} field '{duplicate.Key}'.");
    }

    private static bool IsSafeArgumentName(string name) =>
        name.All(character => char.IsLetterOrDigit(character) || character == '_');

    private static bool IsOperatorSupported(MetadataFieldKind kind, QueryFilterOperator op) =>
        kind switch
        {
            MetadataFieldKind.String => op is QueryFilterOperator.Equals or
                QueryFilterOperator.Contains or QueryFilterOperator.StartsWith or QueryFilterOperator.In,
            MetadataFieldKind.Integer or MetadataFieldKind.Decimal or
                MetadataFieldKind.Date or MetadataFieldKind.DateTime =>
                op is QueryFilterOperator.Equals or QueryFilterOperator.GreaterThan or
                    QueryFilterOperator.GreaterThanOrEqual or QueryFilterOperator.LessThan or
                    QueryFilterOperator.LessThanOrEqual or QueryFilterOperator.Between or QueryFilterOperator.In,
            MetadataFieldKind.Boolean or MetadataFieldKind.Guid or
                MetadataFieldKind.Enum or MetadataFieldKind.Reference =>
                op is QueryFilterOperator.Equals or QueryFilterOperator.In,
            _ => false
        };
}

public static class QueryDefinitionServiceCollectionExtensions
{
    public static IServiceCollection AddQueryDefinition(
        this IServiceCollection services,
        QueryDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(definition);
        services.AddSingleton(definition);
        services.TryAddSingleton<IQueryDefinitionRegistry, QueryDefinitionRegistry>();
        return services;
    }
}
