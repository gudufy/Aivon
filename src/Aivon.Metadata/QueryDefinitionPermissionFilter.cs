namespace Aivon.Metadata;

public sealed class QueryDefinitionPermissionFilter
{
    public QueryDefinition? Filter(QueryDefinition query, EntityDefinition permissionFilteredEntity)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(permissionFilteredEntity);

        var allowedFields = permissionFilteredEntity.Fields
            .Where(x => x.IsVisible)
            .Select(x => x.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allowedListFields = permissionFilteredEntity.Fields
            .Where(x => x.IsVisible && x.IsListVisible != false)
            .Select(x => x.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var columns = query.Columns
            .Where(x => x.IsVisible && allowedListFields.Contains(x.FieldName))
            .OrderBy(x => x.Order)
            .ToArray();
        if (columns.Length == 0)
            return null;

        return query with
        {
            Columns = columns,
            Filters = query.Filters.Where(x => allowedFields.Contains(x.FieldName)).ToArray(),
            SearchArgumentMappings = query.SearchArgumentMappings
                .Where(mapping => allowedFields.Contains(mapping.Key))
                .ToDictionary(mapping => mapping.Key, mapping => mapping.Value, StringComparer.OrdinalIgnoreCase),
            DefaultSorting = query.DefaultSorting.Where(x => allowedListFields.Contains(x.FieldName)).ToArray()
        };
    }
}
