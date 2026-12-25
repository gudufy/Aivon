using Aivon.ControlPlane.Persistence;

namespace Aivon.Crm.Domain;

public sealed class CustomerTagMapping : ITenantIdentifiedEntity
{
    private CustomerTagMapping() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid TagId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Customer Customer { get; private set; } = null!;
    public CustomerTag Tag { get; private set; } = null!;
    Guid ITenantIdentifiedEntity.Id { get => Id; set => Id = value; }
    Guid ITenantOwnedEntity.TenantId { get => TenantId; set => TenantId = value; }

    public CustomerTagMapping(Guid id, Guid tenantId, Guid customerId, Guid tagId, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("Tag mapping ID cannot be empty.", nameof(id));
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID cannot be empty.", nameof(customerId));
        if (tagId == Guid.Empty) throw new ArgumentException("Tag ID cannot be empty.", nameof(tagId));
        Id = id; TenantId = tenantId; CustomerId = customerId; TagId = tagId; CreatedAt = createdAt.ToUniversalTime();
    }
}
