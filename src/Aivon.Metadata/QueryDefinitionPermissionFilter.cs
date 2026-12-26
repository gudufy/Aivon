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

        var columns = query.Columns
            .Where(x => x.IsVisible && allowedFields.Contains(x.FieldName))
            .OrderBy(x => x.Order)
            .ToArray();
        if (columns.Length == 0)
            return null;

        return query with
        {
            Columns = columns,
            Filters = query.Filters.Where(x => allowedFields.Contains(x.FieldName)).ToArray(),
            DefaultSorting = query.DefaultSorting.Where(x => allowedFields.Contains(x.FieldName)).ToArray()
        };
    }
}
