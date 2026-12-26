namespace Aivon.Forms.Application;

public sealed record CreateFormInstanceInput(
    string FormDefinitionId,
    int FormVersion,
    string? FormDataJson,
    Guid? ConversationId = null,
    Guid? AgentRunId = null,
    Guid? ArtifactId = null,
    Guid? BusinessObjectId = null,
    int ExpiresInHours = 24);

public sealed record SaveFormInstanceInput(
    Guid FormInstanceId,
    string FormDataJson,
    int DataVersion,
    string RowVersion);

public sealed record GetFormInstanceInput(Guid FormInstanceId);

public sealed record CancelFormInstanceInput(
    Guid FormInstanceId,
    int DataVersion,
    string RowVersion);

public sealed record FormInstanceDetail(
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

public sealed record ListFormInstancesInput(
    string? FormDefinitionId = null,
    int PageNumber = 1,
    int PageSize = 20);

public sealed record FormInstanceSummary(
    Guid Id,
    string FormDefinitionId,
    int FormVersion,
    int Status,
    int DataVersion,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt,
    string RowVersion);

public sealed record FormInstanceListResult(
    IReadOnlyList<FormInstanceSummary> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);

public sealed record CompleteFormInstanceInput(
    Guid FormInstanceId,
    Guid BusinessObjectId,
    int DataVersion,
    string RowVersion);
