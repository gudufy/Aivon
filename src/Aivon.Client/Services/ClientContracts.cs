using System.Text.Json;

namespace Aivon.Client.Services;

public sealed record CurrentUserDto(
    Guid UserId,
    string? UserName,
    string DisplayName,
    string? Email,
    string? TenantId,
    string? OrganizationId);

public sealed record TenantOptionDto(Guid Id, string Key, string Name);
public sealed record LoginResponseDto(Guid UserId, string DisplayName, Guid SessionId, bool TenantSelectionRequired);

public sealed record CapabilityDescriptorDto(
    string Id,
    string Name,
    string Description,
    int Version,
    string? RequiredPermission);

public sealed record EntityDefinitionDto(
    string Name,
    string DisplayName,
    int Version,
    IReadOnlyList<EntityFieldDto> Fields,
    string? Description,
    bool IsEnabled,
    bool IsReadOnly)
{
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
}

public sealed record QueryDefinitionDto(
    string Id,
    string EntityId,
    string Name,
    string DisplayName,
    IReadOnlyList<QueryColumnDto> Columns,
    IReadOnlyList<QueryFilterDto> Filters,
    IReadOnlyList<QuerySortDto> DefaultSorting,
    int PageSize,
    int MaximumPageSize,
    string? RequiredPermission,
    bool IsEnabled,
    string? SearchCapabilityId = null)
{
    public IReadOnlyDictionary<string, string> SearchArgumentMappings { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string PageArgumentName { get; init; } = "pageNumber";
    public string PageSizeArgumentName { get; init; } = "pageSize";
}

public sealed record QueryFilterRequestDto(string FieldName, int Operator, JsonElement Value, JsonElement? UpperValue = null);
public sealed record QuerySortRequestDto(string FieldName, int Direction);
public sealed record QueryRequestDto(
    int Page = 1,
    int? PageSize = null,
    IReadOnlyList<QueryFilterRequestDto>? Filters = null,
    IReadOnlyList<QuerySortRequestDto>? Sorting = null);

public sealed record QueryColumnDto(
    string FieldName,
    int Order,
    int? Width,
    string? Format,
    bool IsVisible);

public sealed record QueryFilterDto(string FieldName, IReadOnlyList<int> Operators);
public sealed record QuerySortDto(string FieldName, int Direction);

public sealed record EntityFieldDto(
    string Name,
    string DisplayName,
    int Kind,
    bool IsRequired,
    bool IsSearchable,
    bool IsVisible,
    int? MaxLength,
    bool IsFilterable,
    bool IsSortable,
    bool IsReadOnly,
    string? ReferenceEntityId,
    int DataClassification,
    IReadOnlyList<FormFieldOptionDto>? Options = null);

public sealed record CustomerSearchResultDto(
    IReadOnlyList<CustomerListItemDto> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);

public sealed record CustomerListItemDto(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    int Type,
    int Status,
    Guid? OwnerUserId,
    Guid? OrganizationId,
    DateTimeOffset CreatedAt);

public sealed record CustomerDetailDto(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    int Type,
    int Status,
    string? ContactPhone,
    string? Email,
    string? Address,
    Guid? OwnerUserId,
    Guid? OrganizationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<CustomerContactDto> Contacts,
    string? RowVersion,
    IReadOnlyList<CustomerFollowUpDto>? FollowUps = null,
    IReadOnlyList<CustomerTagDto>? Tags = null);

public sealed record CustomerContactDto(
    Guid Id,
    string Name,
    string? Position,
    string? Phone,
    string? Email,
    bool IsPrimary,
    int Status);

public sealed record CustomerFollowUpDto(
    Guid Id,
    string FollowUpType,
    string Content,
    DateTimeOffset FollowUpAt,
    DateTimeOffset? NextFollowUpAt,
    Guid CreatedBy,
    DateTimeOffset CreatedAt);

public sealed record CustomerTagDto(Guid Id, string Code, string Name);


public sealed record FormDefinitionDto(
    string Id,
    string Name,
    string Title,
    int Version,
    string EntityType,
    int Purpose,
    FormLayoutDefinitionDto Layout,
    IReadOnlyList<FormSectionDefinitionDto> Sections,
    IReadOnlyList<FormFieldDefinitionDto> Fields,
    IReadOnlyList<FormActionDefinitionDto> Actions,
    string? SubmissionCapability)
{
    public IReadOnlyList<EntityRelationshipDefinitionDto> Relationships { get; init; } = [];
}

public sealed record EntityRelationshipDefinitionDto(
    string Name,
    string DisplayName,
    int Kind,
    string TargetEntityId,
    string ListCapabilityId,
    string? ParentKeyField,
    string? ChildKeyField,
    string? JoinEntityId,
    string? JoinParentKeyField,
    string? JoinChildKeyField,
    string? CreateCapabilityId,
    string? UpdateCapabilityId,
    string? DeleteCapabilityId,
    string? AssociateCapabilityId,
    string? DisassociateCapabilityId,
    bool IsVisible,
    int Order,
    string? ResultCollectionProperty,
    string? TargetSearchCapabilityId)
{
    public string? ParentIdArgumentName { get; init; }
    public string? TargetIdArgumentName { get; init; }
    public string? ChildIdArgumentName { get; init; }
    public string AssociationFlagArgumentName { get; init; } = "attach";
    public string? QueryDefinitionId { get; init; }
    public string? ParentFilterFieldName { get; init; }
}

public sealed record FormLayoutDefinitionDto(int Columns);
public sealed record FormSectionDefinitionDto(string Id, string Title, int Order, IReadOnlyList<string> FieldNames);
public sealed record FormFieldDefinitionDto(
    string Name,
    string Label,
    int Type,
    string Component,
    bool Required,
    bool ReadOnly,
    bool Visible,
    bool Disabled,
    int Order,
    int? MaxLength,
    string? Placeholder,
    string? DataSource,
    IReadOnlyList<FormValidationRuleDto>? ValidationRules,
    IReadOnlyList<FormFieldOptionDto>? Options);

public sealed record FormFieldOptionDto(string Value, string Label);
public sealed record FormValidationRuleDto(string Rule, string? Value, string Message);
public sealed record FormActionDefinitionDto(string Id, string Label, string ActionType, string? CapabilityId, bool RequiresConfirmation);

public sealed record CustomerTypeOption(int Value, string Text);

public sealed record FormFieldValueChanged(string FieldName, object? Value);


public sealed record FormInstanceDetailDto(
    Guid Id,
    string FormDefinitionId,
    int FormVersion,
    Guid OwnerUserId,
    Guid? ConversationId,
    Guid? AgentRunId,
    Guid? ArtifactId,
    Guid? BusinessObjectId,
    int Status,
    string FormDataJson,
    int DataVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt,
    string RowVersion);

public sealed record FormInstanceSummaryDto(
    Guid Id,
    string FormDefinitionId,
    int FormVersion,
    int Status,
    int DataVersion,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt,
    string RowVersion);

public sealed record FormInstanceListResultDto(
    IReadOnlyList<FormInstanceSummaryDto> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);


public enum FormInstanceStatusDto
{
    Draft = 1,
    Editing = 2,
    Validating = 3,
    Invalid = 4,
    ReadyForReview = 5,
    WaitingForApproval = 6,
    Submitted = 7,
    Cancelled = 8,
    Expired = 9
}
