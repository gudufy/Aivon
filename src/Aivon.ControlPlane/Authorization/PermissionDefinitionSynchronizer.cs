using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Authorization;

internal sealed class PermissionDefinitionSynchronizer(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    IEnumerable<PermissionDefinition> definitions) : IPermissionDefinitionSynchronizer
{
    public async Task SyncAsync(CancellationToken cancellationToken = default)
    {
        var registered = definitions
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var duplicate = registered.FirstOrDefault(x => x.Count() > 1);
        if (duplicate is not null)
            throw new InvalidOperationException($"Permission '{duplicate.Key}' is registered more than once.");

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var codes = registered.Select(x => x.Key).ToArray();
        var existing = await db.PermissionDefinitions
            .Where(x => codes.Contains(x.Code))
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);

        foreach (var group in registered)
        {
            var definition = group.Single();
            if (existing.TryGetValue(definition.Code, out var record))
            {
                record.Name = definition.Name;
                record.ModuleId = definition.ModuleId;
                record.IsEnabled = true;
                record.UpdatedAt = DateTimeOffset.UtcNow;
            }
            else
            {
                db.PermissionDefinitions.Add(new PermissionDefinitionRecord
                {
                    Id = Guid.CreateVersion7(),
                    Code = definition.Code,
                    Name = definition.Name,
                    ModuleId = definition.ModuleId
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
