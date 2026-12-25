namespace Aivon.Metadata;
public enum MetadataFieldKind { String, Integer, Decimal, Boolean, Date, DateTime, Guid, Enum, Reference }
public sealed record EntityFieldDefinition(string Name, string DisplayName, MetadataFieldKind Kind, bool IsRequired = false, bool IsSearchable = false, bool IsVisible = true, int? MaxLength = null);
public sealed record EntityDefinition(string Name, string DisplayName, int Version, IReadOnlyList<EntityFieldDefinition> Fields);
