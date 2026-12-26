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
    IReadOnlyList<MetadataOption>? Options = null)
{
    /// <summary>Overrides the default list visibility without changing form/detail visibility.</summary>
    public bool? IsListVisible { get; init; }

    public int? ListOrder { get; init; }

    public int? ListWidth { get; init; }

    public string? ListFormat { get; init; }
}


public enum EntityRelationshipKind { OneToMany = 1, ManyToMany = 2 }

public sealed record EntityRelationshipDefinition(
    string Name,
    string DisplayName,
    EntityRelationshipKind Kind,
    string TargetEntityId,
    string ListCapabilityId,
    string? ParentKeyField = null,
    string? ChildKeyField = null,
    string? JoinEntityId = null,
    string? JoinParentKeyField = null,
    string? JoinChildKeyField = null,
    string? CreateCapabilityId = null,
    string? UpdateCapabilityId = null,
    string? DeleteCapabilityId = null,
    string? AssociateCapabilityId = null,
    string? DisassociateCapabilityId = null,
    bool IsVisible = true,
    int Order = 0)
{
    /// <summary>Collection property projected from the list capability result (legacy, bounded detail projection only).</summary>
    public string? ResultCollectionProperty { get; init; }

    /// <summary>
    /// Query definition used to load this relationship independently. When configured,
    /// the relationship must be executed through the metadata query pipeline rather than
    /// relying on an unbounded collection embedded in the parent detail result.
    /// </summary>
    public string? QueryDefinitionId { get; init; }

    /// <summary>
    /// Field on the target entity that must be constrained to the current parent ID by
    /// the server-side relationship query endpoint. The client cannot override this constraint.
    /// </summary>
    public string? ParentFilterFieldName { get; init; }

    /// <summary>Search capability used to select target rows in a many-to-many editor.</summary>
    public string? TargetSearchCapabilityId { get; init; }

    /// <summary>Capability argument that receives the parent entity ID for association operations.</summary>
    public string? ParentIdArgumentName { get; init; }

    /// <summary>Capability argument that receives the target entity ID for association operations.</summary>
    public string? TargetIdArgumentName { get; init; }

    /// <summary>Argument name used for a child record identifier in one-to-many update/delete capabilities.</summary>
    public string? ChildIdArgumentName { get; init; }

    /// <summary>Argument name used to attach or detach a target in the join capability.</summary>
    public string AssociationFlagArgumentName { get; init; } = "attach";
}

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

    public string? DefaultSearchCapabilityId { get; init; }

    public string? DefaultDetailCapabilityId { get; init; }

    public string DetailIdArgumentName { get; init; } = "id";

    public string? CreateCapabilityId { get; init; }

    public string? UpdateCapabilityId { get; init; }

    public string UpdateIdArgumentName { get; init; } = "id";

    public string? ConcurrencyFieldName { get; init; }

    public string? OwnerAssignmentCapabilityId { get; init; }

    public string OwnerAssignmentIdArgumentName { get; init; } = "id";

    public string OwnerAssignmentUserArgumentName { get; init; } = "ownerUserId";

    public string OwnerAssignmentFieldName { get; init; } = "OwnerUserId";

    public string? DisableCapabilityId { get; init; }

    public string DisableIdArgumentName { get; init; } = "id";

    public IReadOnlyDictionary<string, string> SearchArgumentMappings { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public string SearchPageArgumentName { get; init; } = "pageNumber";

    public string SearchPageSizeArgumentName { get; init; } = "pageSize";

    public IReadOnlyList<EntityRelationshipDefinition> Relationships { get; init; } = [];
}

