using Aivon.ControlPlane.Persistence;
using Aivon.Abstractions.Auditing;

namespace Aivon.Crm.Domain;

public sealed class CustomerContact : ITenantIdentifiedEntity
{
    private CustomerContact() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CustomerId { get; private set; }
    [AuditSensitive]
    public string Name { get; private set; } = string.Empty;
    [AuditSensitive]
    public string? Position { get; private set; }
    [AuditSensitive]
    public string? Phone { get; private set; }
    [AuditSensitive]
    public string? Email { get; private set; }
    public bool IsPrimary { get; private set; }
    public CustomerContactStatus Status { get; private set; } = CustomerContactStatus.Active;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public Customer Customer { get; private set; } = null!;
    Guid ITenantIdentifiedEntity.Id { get => Id; set => Id = value; }
    Guid ITenantOwnedEntity.TenantId { get => TenantId; set => TenantId = value; }

    public CustomerContact(Guid id, Guid tenantId, Guid customerId, string name, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("Contact ID cannot be empty.", nameof(id));
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID cannot be empty.", nameof(customerId));
        Id = id; TenantId = tenantId; CustomerId = customerId; Name = Required(name, 160, nameof(name)); CreatedAt = createdAt.ToUniversalTime();
    }

    public void Update(
        string? position,
        string? phone,
        string? email,
        bool isPrimary,
        DateTimeOffset updatedAt,
        string? name = null)
    {
        if (name is not null)
            Name = Required(name, 160, nameof(name));
        Position = Optional(position, 100, nameof(position));
        Phone = Optional(phone, 50, nameof(phone));
        Email = Optional(email, 254, nameof(email));
        IsPrimary = isPrimary;
        UpdatedAt = updatedAt.ToUniversalTime();
    }

    public void Deactivate()
    {
        Status = CustomerContactStatus.Inactive;
        IsPrimary = false;
    }

    private static string Required(string value, int maxLength, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentOutOfRangeException(name);
        return normalized;
    }

    private static string? Optional(string? value, int maxLength, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentOutOfRangeException(name);
        return normalized;
    }
}
