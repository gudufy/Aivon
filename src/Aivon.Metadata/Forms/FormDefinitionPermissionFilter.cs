using Aivon.Forms;

namespace Aivon.Metadata;

public sealed class FormDefinitionPermissionFilter
{
    public FormDefinition Filter(FormDefinition form, EntityDefinition filteredEntity)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(filteredEntity);
        if (!string.Equals(form.EntityType, filteredEntity.Name, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The form and entity metadata do not match.", nameof(filteredEntity));

        var metadata = filteredEntity.Fields.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
        var fields = form.Fields
            .Where(field => metadata.ContainsKey(field.Name))
            .Select(field =>
            {
                var fieldMetadata = metadata[field.Name];
                var readOnly = field.ReadOnly || fieldMetadata.IsReadOnly || filteredEntity.IsReadOnly;
                return field with
                {
                    ReadOnly = readOnly,
                    Disabled = field.Disabled || readOnly
                };
            })
            .ToArray();
        var visibleNames = fields.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sections = form.Sections
            .Select(section => section with
            {
                FieldNames = section.FieldNames.Where(visibleNames.Contains).ToArray()
            })
            .ToArray();

        var relationships = filteredEntity.Relationships
            .Where(relationship => relationship.IsVisible)
            .ToDictionary(relationship => relationship.Name, StringComparer.OrdinalIgnoreCase);
        var visibleRelationships = form.Relationships
            .Where(relationship => relationships.ContainsKey(relationship.Name))
            .Select(relationship => relationships[relationship.Name])
            .OrderBy(relationship => relationship.Order)
            .ToArray();

        return form with
        {
            Fields = fields,
            Sections = sections,
            Relationships = visibleRelationships
        };
    }
}
