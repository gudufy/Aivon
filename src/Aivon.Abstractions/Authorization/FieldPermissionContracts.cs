namespace Aivon.Abstractions.Authorization;

public sealed record FieldPermission(bool CanRead, bool CanWrite);

public sealed record FieldPermissionSet(
    Guid TenantId,
    Guid UserId,
    IReadOnlyDictionary<string, FieldPermission> Fields)
{
    public bool CanRead(string fieldName, bool sensitive) =>
        !sensitive || (Fields.TryGetValue(fieldName, out var permission) && permission.CanRead);

    public bool CanWrite(string fieldName, bool sensitive) =>
        !sensitive || (Fields.TryGetValue(fieldName, out var permission) && permission.CanWrite);
}

public interface IFieldPermissionResolver
{
    ValueTask<FieldPermissionSet> ResolveAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        string entityId,
        CancellationToken cancellationToken = default);
}
