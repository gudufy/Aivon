using System.Globalization;
using System.Text.Json;

namespace Aivon.Metadata;

public sealed class QueryRequestValidator(IEntityMetadataRegistry entityMetadataRegistry)
{
    private const int MaximumFilterCount = 20;
    private const int MaximumSortCount = 3;
    private const int MaximumInValues = 100;

    public QueryRequestValidationResult Validate(QueryDefinition definition, QueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(request);

        var errors = new List<QueryValidationError>();
        if (!definition.IsEnabled)
            errors.Add(new("QUERY_DISABLED", "The requested query is disabled."));

        var entity = entityMetadataRegistry.Get(definition.EntityId);
        if (entity is null)
            errors.Add(new("ENTITY_NOT_FOUND", "The query entity is not registered."));

        var pageSize = request.PageSize ?? definition.PageSize;
        if (request.Page < 1)
            errors.Add(new("INVALID_PAGE", "Page must be greater than zero."));
        if (pageSize < 1 || pageSize > definition.MaximumPageSize)
            errors.Add(new("PAGE_SIZE_EXCEEDED", $"Page size must be between 1 and {definition.MaximumPageSize}."));

        var filters = request.Filters ?? [];
        if (filters.Count > MaximumFilterCount)
            errors.Add(new("TOO_MANY_FILTERS", $"A query may contain at most {MaximumFilterCount} filters."));

        var filterDefinitions = definition.Filters.ToDictionary(
            x => x.FieldName, StringComparer.OrdinalIgnoreCase);
        var entityFields = entity?.Fields.ToDictionary(
            x => x.Name, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, EntityFieldDefinition>(StringComparer.OrdinalIgnoreCase);
        var seenFilters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var filter in filters.Take(MaximumFilterCount))
        {
            if (!seenFilters.Add(filter.FieldName))
            {
                errors.Add(new("DUPLICATE_FILTER", "A field may only be filtered once per query.", filter.FieldName));
                continue;
            }

            if (!filterDefinitions.TryGetValue(filter.FieldName, out var filterDefinition) ||
                !entityFields.TryGetValue(filter.FieldName, out var field))
            {
                errors.Add(new("FILTER_NOT_ALLOWED", "The requested filter field is not allowed.", filter.FieldName));
                continue;
            }

            if (!filterDefinition.Operators.Contains(filter.Operator))
            {
                errors.Add(new("OPERATOR_NOT_ALLOWED", "The requested filter operator is not allowed.", filter.FieldName));
                continue;
            }

            if (!IsValidFilterValue(field, filter))
                errors.Add(new("INVALID_FILTER_VALUE", "The filter value does not match the field type or configured limits.", filter.FieldName));
        }

        var sorting = request.Sorting ?? [];
        if (sorting.Count > MaximumSortCount)
            errors.Add(new("TOO_MANY_SORTS", $"A query may contain at most {MaximumSortCount} sort fields."));

        var allowedColumns = definition.Columns
            .Where(x => x.IsVisible)
            .Select(x => x.FieldName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<QuerySort> effectiveSorting = sorting.Count == 0
            ? definition.DefaultSorting
                .Select(x => new QuerySort(x.FieldName, x.Direction))
                .ToArray()
            : sorting;
        var seenSorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sort in effectiveSorting.Take(MaximumSortCount))
        {
            if (!seenSorts.Add(sort.FieldName))
            {
                errors.Add(new("DUPLICATE_SORT", "A field may only be sorted once.", sort.FieldName));
                continue;
            }

            if (!allowedColumns.Contains(sort.FieldName) ||
                !entityFields.TryGetValue(sort.FieldName, out var field) ||
                !field.IsSortable ||
                !Enum.IsDefined(sort.Direction))
                errors.Add(new("SORT_NOT_ALLOWED", "The requested sort field or direction is not allowed.", sort.FieldName));
        }

        if (errors.Count > 0)
            return new(null, errors);

        return new(
            new ValidatedQueryRequest(
                request.Page,
                pageSize,
                filters.ToArray(),
                effectiveSorting.ToArray()),
            []);
    }

    private static bool IsValidFilterValue(EntityFieldDefinition field, QueryFilter filter)
    {
        if (filter.Operator == QueryFilterOperator.Between)
        {
            return filter.UpperValue is JsonElement upper &&
                   IsScalarValueValid(field, filter.Value) &&
                   IsScalarValueValid(field, upper);
        }

        if (filter.UpperValue is not null)
            return false;

        if (filter.Operator == QueryFilterOperator.In)
        {
            if (filter.Value.ValueKind != JsonValueKind.Array)
                return false;
            var values = filter.Value.EnumerateArray().ToArray();
            return values.Length is > 0 and <= MaximumInValues &&
                   values.All(value => IsScalarValueValid(field, value));
        }

        return IsScalarValueValid(field, filter.Value);
    }

    private static bool IsScalarValueValid(EntityFieldDefinition field, JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Array)
            return false;

        return field.Kind switch
        {
            MetadataFieldKind.String => value.ValueKind == JsonValueKind.String &&
                (field.MaxLength is null || value.GetString()!.Length <= field.MaxLength.Value),
            MetadataFieldKind.Integer => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            MetadataFieldKind.Decimal => value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out _),
            MetadataFieldKind.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            MetadataFieldKind.Guid or MetadataFieldKind.Reference =>
                value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out _),
            MetadataFieldKind.Date => value.ValueKind == JsonValueKind.String &&
                DateOnly.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            MetadataFieldKind.DateTime => value.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out _),
            MetadataFieldKind.Enum => value.ValueKind == JsonValueKind.String &&
                field.Options?.Any(x => string.Equals(x.Value, value.GetString(), StringComparison.Ordinal)) == true,
            _ => false
        };
    }
}
