using Aivon.Abstractions.Authorization;

namespace Aivon.Metadata;

public sealed class MetadataFieldPermissionFilter(IFieldPermissionResolver resolver)
{
    public async ValueTask<EntityDefinition> FilterAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        EntityDefinition definition,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var permissions = await resolver.ResolveAsync(
            tenantId, userId, organizationId, definition.Name, cancellationToken);
        var visibleFields = definition.Fields
            .Where(field => field.IsVisible &&
                            (permissions.CanRead(
                                 field.Name,
                                 field.DataClassification != MetadataDataClassification.Normal) ||
                             permissions.CanWrite(
                                 field.Name,
                                 field.DataClassification != MetadataDataClassification.Normal)))
            .Select(field => field with
            {
                IsReadOnly = field.IsReadOnly ||
                             !permissions.CanWrite(
                                 field.Name,
                                 field.DataClassification != MetadataDataClassification.Normal)
            })
            .ToArray();
        return definition with { Fields = visibleFields };
    }

    public async ValueTask EnsureCanWriteAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        EntityDefinition definition,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(values);
        if (definition.IsReadOnly)
            throw new InvalidOperationException($"Entity '{definition.Name}' is read-only.");

        var permissions = await resolver.ResolveAsync(
            tenantId, userId, organizationId, definition.Name, cancellationToken);
        var fields = definition.Fields.ToDictionary(x => x.Name, StringComparer.Ordinal);
        foreach (var (fieldName, value) in values)
        {
            if (value is null)
                continue;
            if (!fields.TryGetValue(fieldName, out var field))
                throw new InvalidOperationException($"Field '{fieldName}' is not defined on '{definition.Name}'.");
            if (field.IsReadOnly)
                throw new InvalidOperationException($"Field '{fieldName}' is read-only.");

            var sensitive = field.DataClassification != MetadataDataClassification.Normal;
            if (!permissions.CanWrite(fieldName, sensitive))
                throw new UnauthorizedAccessException($"The caller cannot write field '{fieldName}'.");
        }
    }
}
