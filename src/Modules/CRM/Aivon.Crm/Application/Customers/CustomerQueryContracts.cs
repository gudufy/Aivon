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
    Guid? OrganizationId,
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
    Guid? OrganizationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<CustomerContactDetail> Contacts,
    string? RowVersion = null,
    IReadOnlyList<CustomerFollowUpDetail>? FollowUps = null,
    IReadOnlyList<CustomerTagDetail>? Tags = null);

/// <summary>Tenant and actor identifiers are deliberately omitted; the executor supplies trusted context.</summary>
public sealed record CustomerFollowUpDetail(
    Guid Id,
    string FollowUpType,
    string Content,
    DateTimeOffset FollowUpAt,
    DateTimeOffset? NextFollowUpAt,
    Guid CreatedBy,
    DateTimeOffset CreatedAt);

public sealed record CreateCustomerInput(
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(200)]
    string Name,
    [property: System.ComponentModel.DataAnnotations.StringLength(100)]
    string? ShortName,
    CustomerType Type,
    [property: System.ComponentModel.DataAnnotations.Phone]
    [property: System.ComponentModel.DataAnnotations.StringLength(50)]
    string? ContactPhone,
    [property: System.ComponentModel.DataAnnotations.EmailAddress]
    [property: System.ComponentModel.DataAnnotations.StringLength(254)]
    string? Email,
    [property: System.ComponentModel.DataAnnotations.StringLength(500)]
    string? Address);

public sealed record UpdateCustomerInput(
    Guid CustomerId,
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(200)]
    string Name,
    [property: System.ComponentModel.DataAnnotations.StringLength(100)]
    string? ShortName,
    [property: System.ComponentModel.DataAnnotations.Phone]
    [property: System.ComponentModel.DataAnnotations.StringLength(50)]
    string? ContactPhone,
    [property: System.ComponentModel.DataAnnotations.EmailAddress]
    [property: System.ComponentModel.DataAnnotations.StringLength(254)]
    string? Email,
    [property: System.ComponentModel.DataAnnotations.StringLength(500)]
    string? Address,
    string? RowVersion = null);

public sealed record DisableCustomerInput(Guid CustomerId);

public sealed record AssignCustomerOwnerInput(Guid CustomerId, Guid? OwnerUserId);

public sealed record CreateCustomerContactInput(
    Guid CustomerId,
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(160)]
    string Name,
    [property: System.ComponentModel.DataAnnotations.StringLength(100)]
    string? Position,
    [property: System.ComponentModel.DataAnnotations.Phone]
    [property: System.ComponentModel.DataAnnotations.StringLength(50)]
    string? Phone,
    [property: System.ComponentModel.DataAnnotations.EmailAddress]
    [property: System.ComponentModel.DataAnnotations.StringLength(254)]
    string? Email,
    bool IsPrimary = false);

public sealed record AddCustomerFollowUpInput(
    Guid CustomerId,
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(40)]
    string FollowUpType,
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(4000)]
    string Content,
    DateTimeOffset FollowUpAt,
    DateTimeOffset? NextFollowUpAt = null);

public sealed record UpdateCustomerContactInput(
    Guid CustomerId,
    Guid ContactId,
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(160)]
    string Name,
    [property: System.ComponentModel.DataAnnotations.StringLength(100)]
    string? Position,
    [property: System.ComponentModel.DataAnnotations.Phone]
    [property: System.ComponentModel.DataAnnotations.StringLength(50)]
    string? Phone,
    [property: System.ComponentModel.DataAnnotations.EmailAddress]
    [property: System.ComponentModel.DataAnnotations.StringLength(254)]
    string? Email,
    bool IsPrimary = false);

public sealed record DisableCustomerContactInput(Guid CustomerId, Guid ContactId);

public sealed record CreateCustomerTagInput(
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(50)]
    string Code,
    [property: System.ComponentModel.DataAnnotations.Required]
    [property: System.ComponentModel.DataAnnotations.StringLength(100)]
    string Name);

public sealed record CustomerTagDetail(Guid Id, string Code, string Name);

public sealed record SearchCustomerTagsInput(
    [property: System.ComponentModel.DataAnnotations.StringLength(100)]
    string? Keyword = null,
    [property: System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    int PageNumber = 1,
    [property: System.ComponentModel.DataAnnotations.Range(1, 100)]
    int PageSize = 20,
    Guid? CustomerId = null);

public sealed record SearchCustomerContactsInput(
    Guid CustomerId,
    [property: System.ComponentModel.DataAnnotations.StringLength(160)] string? Keyword = null,
    bool? IsPrimary = null,
    CustomerContactStatus? Status = null,
    [property: System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)] int PageNumber = 1,
    [property: System.ComponentModel.DataAnnotations.Range(1, 100)] int PageSize = 20);

public sealed record CustomerContactSearchResult(
    IReadOnlyList<CustomerContactDetail> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);

public sealed record SearchCustomerFollowUpsInput(
    Guid CustomerId,
    [property: System.ComponentModel.DataAnnotations.StringLength(40)] string? FollowUpType = null,
    [property: System.ComponentModel.DataAnnotations.StringLength(4000)] string? Keyword = null,
    [property: System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)] int PageNumber = 1,
    [property: System.ComponentModel.DataAnnotations.Range(1, 100)] int PageSize = 20);

public sealed record CustomerFollowUpSearchResult(
    IReadOnlyList<CustomerFollowUpDetail> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);

public sealed record CustomerTagSearchResult(
    IReadOnlyList<CustomerTagDetail> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);

public sealed record ChangeCustomerTagInput(Guid CustomerId, Guid TagId, bool Attach);
