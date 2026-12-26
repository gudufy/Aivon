using Aivon.ControlPlane.Persistence;
using Aivon.Abstractions.Auditing;

namespace Aivon.Crm.Domain;

/// <summary>Append-only customer interaction history.</summary>
public sealed class CustomerFollowUp : ITenantIdentifiedEntity
{
    private CustomerFollowUp() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string FollowUpType { get; private set; } = string.Empty;
    [AuditSensitive]
    public string Content { get; private set; } = string.Empty;
    public DateTimeOffset FollowUpAt { get; private set; }
    public DateTimeOffset? NextFollowUpAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Customer Customer { get; private set; } = null!;
    Guid ITenantIdentifiedEntity.Id { get => Id; set => Id = value; }
    Guid ITenantOwnedEntity.TenantId { get => TenantId; set => TenantId = value; }

    public CustomerFollowUp(Guid id, Guid tenantId, Guid customerId, string followUpType, string content, DateTimeOffset followUpAt, DateTimeOffset? nextFollowUpAt, Guid createdBy, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("Follow-up ID cannot be empty.", nameof(id));
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID cannot be empty.", nameof(customerId));
        Id = id; TenantId = tenantId; CustomerId = customerId; FollowUpType = Required(followUpType, 40, nameof(followUpType));
        Content = Required(content, 4000, nameof(content)); FollowUpAt = followUpAt.ToUniversalTime();
        NextFollowUpAt = nextFollowUpAt?.ToUniversalTime(); CreatedBy = createdBy; CreatedAt = createdAt.ToUniversalTime();
    }

    private static string Required(string value, int maxLength, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentOutOfRangeException(name);
        return normalized;
    }
}
