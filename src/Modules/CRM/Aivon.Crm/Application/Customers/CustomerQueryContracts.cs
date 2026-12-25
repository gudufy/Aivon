using System.ComponentModel.DataAnnotations;
using Aivon.Crm.Domain;

namespace Aivon.Crm.Application.Customers;

public sealed record SearchCustomersInput(
    [property: StringLength(200)] string? Keyword = null,
    CustomerType? Type = null,
    CustomerStatus? Status = null,
    Guid? OwnerUserId = null,
    [property: Range(1, int.MaxValue)] int PageNumber = 1,
    [property: Range(1, 100)] int PageSize = 20);

public sealed record CustomerListItem(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    CustomerType Type,
    CustomerStatus Status,
    Guid? OwnerUserId,
    DateTimeOffset CreatedAt);

public sealed record CustomerSearchResult(
    IReadOnlyList<CustomerListItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);

public sealed record GetCustomerInput(Guid CustomerId) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CustomerId == Guid.Empty)
            yield return new ValidationResult("Customer ID cannot be empty.", [nameof(CustomerId)]);
    }
}

public sealed record CustomerContactDetail(
    Guid Id,
    string Name,
    string? Position,
    string? Phone,
    string? Email,
    bool IsPrimary,
    CustomerContactStatus Status);

public sealed record CustomerDetail(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    CustomerType Type,
    CustomerStatus Status,
    string? ContactPhone,
    string? Email,
    string? Address,
    Guid? OwnerUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<CustomerContactDetail> Contacts);
