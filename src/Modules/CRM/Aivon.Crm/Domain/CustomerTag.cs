using Aivon.ControlPlane.Persistence;

namespace Aivon.Crm.Domain;

public sealed class CustomerTag : ITenantIdentifiedEntity
{
    private CustomerTag() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public ICollection<CustomerTagMapping> CustomerMappings { get; private set; } = new List<CustomerTagMapping>();
    Guid ITenantIdentifiedEntity.Id { get => Id; set => Id = value; }
    Guid ITenantOwnedEntity.TenantId { get => TenantId; set => TenantId = value; }

    public CustomerTag(Guid id, Guid tenantId, string code, string name, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("Tag ID cannot be empty.", nameof(id));
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        Id = id; TenantId = tenantId; Code = Required(code, 50, nameof(code)); Name = Required(name, 100, nameof(name)); CreatedAt = createdAt.ToUniversalTime();
    }

    private static string Required(string value, int maxLength, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentOutOfRangeException(name);
        return normalized;
    }
}
