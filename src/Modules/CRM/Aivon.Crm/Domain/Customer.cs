using Aivon.ControlPlane.Persistence;
using Aivon.Abstractions.Auditing;

namespace Aivon.Crm.Domain;

public sealed class Customer : ITenantRowVersionedEntity
{
    private Customer() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];
    public string Code { get; private set; } = string.Empty;
    [AuditSensitive]
    public string Name { get; private set; } = string.Empty;
    [AuditSensitive]
    public string? ShortName { get; private set; }
    public CustomerType Type { get; private set; }
    [AuditSensitive]
    public string? ContactPhone { get; private set; }
    [AuditSensitive]
    public string? Email { get; private set; }
    [AuditSensitive]
    public string? Address { get; private set; }
    public Guid? OwnerUserId { get; private set; }
    public Guid? OrganizationId { get; private set; }
    public CustomerStatus Status { get; private set; } = CustomerStatus.Active;
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public Guid? UpdatedBy { get; private set; }
    public ICollection<CustomerContact> Contacts { get; private set; } = new List<CustomerContact>();
    public ICollection<CustomerFollowUp> FollowUps { get; private set; } = new List<CustomerFollowUp>();
    public ICollection<CustomerTagMapping> TagMappings { get; private set; } = new List<CustomerTagMapping>();

    Guid ITenantIdentifiedEntity.Id { get => Id; set => Id = value; }
    Guid ITenantOwnedEntity.TenantId { get => TenantId; set => TenantId = value; }
    byte[] ITenantRowVersionedEntity.RowVersion { get => RowVersion; set => RowVersion = value; }

    public Customer(
        Guid id,
        Guid tenantId,
        string code,
        string name,
        CustomerType type,
        Guid createdBy,
        DateTimeOffset createdAt,
        string? shortName = null,
        string? contactPhone = null,
        string? email = null,
        string? address = null,
        Guid? organizationId = null)
    {
        if (id == Guid.Empty) throw new ArgumentException("Customer ID cannot be empty.", nameof(id));
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        Id = id;
        TenantId = tenantId;
        Code = Required(code, 50, nameof(code));
        Name = Required(name, 200, nameof(name));
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        Type = type;
        ShortName = Optional(shortName, 100, nameof(shortName));
        ContactPhone = Optional(contactPhone, 50, nameof(contactPhone));
        Email = Optional(email, 254, nameof(email));
        Address = Optional(address, 500, nameof(address));
        OrganizationId = organizationId;
        CreatedBy = createdBy;
        CreatedAt = createdAt.ToUniversalTime();
        Status = CustomerStatus.Active;
    }

    public void UpdateBasicInfo(string name, string? shortName, string? phone, string? email, string? address, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        Name = Required(name, 200, nameof(name));
        ShortName = Optional(shortName, 100, nameof(shortName));
        ContactPhone = Optional(phone, 50, nameof(phone));
        Email = Optional(email, 254, nameof(email));
        Address = Optional(address, 500, nameof(address));
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt.ToUniversalTime();
    }

    public void AssignOwner(Guid? ownerUserId, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        OwnerUserId = ownerUserId;
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt.ToUniversalTime();
    }

    public void AssignOrganization(Guid? organizationId, Guid updatedBy, DateTimeOffset updatedAt)
    {
        EnsureActive();
        OrganizationId = organizationId;
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt.ToUniversalTime();
    }

    public void Disable(Guid updatedBy, DateTimeOffset updatedAt)
    {
        if (Status == CustomerStatus.Disabled) return;
        Status = CustomerStatus.Disabled;
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt.ToUniversalTime();
    }

    private void EnsureActive()
    {
        if (Status != CustomerStatus.Active) throw new InvalidOperationException("A disabled customer cannot be modified.");
    }

    private static string Required(string value, int maxLength, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentOutOfRangeException(name, $"Value cannot exceed {maxLength} characters.");
        return normalized;
    }

    private static string? Optional(string? value, int maxLength, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentOutOfRangeException(name, $"Value cannot exceed {maxLength} characters.");
        return normalized;
    }
}
