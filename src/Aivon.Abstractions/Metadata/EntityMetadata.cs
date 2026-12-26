namespace Aivon.Metadata;

public enum MetadataFieldKind { String, Integer, Decimal, Boolean, Date, DateTime, Guid, Enum, Reference }
public enum MetadataDataClassification { Normal = 0, Sensitive = 1, PersonalInformation = 2 }
public enum EntityCrudStrategy { None = 0, StandardCrud = 1, CustomCapabilities = 2, ReadOnly = 3 }

public sealed record MetadataOption(string Value, string Label);

public sealed record EntityFieldDefinition(
    string Name,
    string DisplayName,
    MetadataFieldKind Kind,
    bool IsRequired = false,
    bool IsSearchable = false,
    bool IsVisible = true,
    int? MaxLength = null,
    bool IsFilterable = false,
    bool IsSortable = false,
    bool IsReadOnly = false,
    string? ReferenceEntityId = null,
    MetadataDataClassification DataClassification = MetadataDataClassification.Normal,
    IReadOnlyList<MetadataOption>? Options = null);

public sealed record EntityDefinition(
    string Name,
    string DisplayName,
    int Version,
    IReadOnlyList<EntityFieldDefinition> Fields,
    string? Description = null,
    bool IsEnabled = true,
    bool IsReadOnly = false,
    string? RequiredPermission = null)
{
    public EntityCrudStrategy CrudStrategy { get; init; }
}

public sealed partial record EntityFieldDefinition
{
    /// <summary>Overrides the default list visibility without changing form/detail visibility.</summary>
    public bool? IsListVisible { get; init; }

    public int? ListOrder { get; init; }

    public int? ListWidth { get; init; }

    public string? ListFormat { get; init; }
}
