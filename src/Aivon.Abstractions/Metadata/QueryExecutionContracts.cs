using System.Text.Json;

namespace Aivon.Metadata;

public sealed record QueryFilter(
    string FieldName,
    QueryFilterOperator Operator,
    JsonElement Value,
    JsonElement? UpperValue = null);

public sealed record QuerySort(
    string FieldName,
    QuerySortDirection Direction);

public sealed record QueryRequest(
    int Page = 1,
    int? PageSize = null,
    IReadOnlyList<QueryFilter>? Filters = null,
    IReadOnlyList<QuerySort>? Sorting = null);

public sealed record ValidatedQueryRequest(
    int Page,
    int PageSize,
    IReadOnlyList<QueryFilter> Filters,
    IReadOnlyList<QuerySort> Sorting);

public sealed record QueryValidationError(
    string Code,
    string Message,
    string? FieldName = null);

public sealed record QueryRequestValidationResult(
    ValidatedQueryRequest? Request,
    IReadOnlyList<QueryValidationError> Errors)
{
    public bool IsValid => Request is not null && Errors.Count == 0;
}
