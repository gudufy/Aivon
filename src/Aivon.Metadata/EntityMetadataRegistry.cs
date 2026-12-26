using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Metadata;

public sealed class EntityMetadataRegistry(IEnumerable<EntityDefinition> definitions) : IEntityMetadataRegistry
{
    private readonly IReadOnlyDictionary<string, EntityDefinition> _definitions = Build(definitions);

    public EntityDefinition? Get(string entityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);
        return _definitions.GetValueOrDefault(entityId);
    }

    public IReadOnlyCollection<EntityDefinition> GetAll() => _definitions.Values.ToArray();

    private static IReadOnlyDictionary<string, EntityDefinition> Build(IEnumerable<EntityDefinition> definitions)
    {
        var result = new Dictionary<string, EntityDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Name))
                throw new InvalidOperationException("Entity metadata ID cannot be empty.");
            if (definition.Version < 1)
                throw new InvalidOperationException($"Entity metadata '{definition.Name}' has an invalid version.");
            var duplicateField = definition.Fields
                .GroupBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicateField is not null)
                throw new InvalidOperationException($"Entity metadata '{definition.Name}' contains duplicate field '{duplicateField.Key}'.");
            if (!result.TryAdd(definition.Name, definition))
                throw new InvalidOperationException($"Entity metadata '{definition.Name}' is registered more than once.");
        }
        return result;
    }
}

public static class EntityMetadataServiceCollectionExtensions
{
    public static IServiceCollection AddEntityMetadata(this IServiceCollection services, EntityDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(definition);
        services.AddSingleton(definition);
        services.TryAddSingleton<IEntityMetadataRegistry, EntityMetadataRegistry>();
        services.TryAddScoped<MetadataFieldPermissionFilter>();
        services.TryAddScoped<QueryDefinitionPermissionFilter>();
        services.TryAddScoped<QueryRequestValidator>();
        return services;
    }
}
