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

    private static bool IsSafeArgumentName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.All(character => char.IsLetterOrDigit(character) || character == '_');

    private static IReadOnlyDictionary<string, EntityDefinition> Build(IEnumerable<EntityDefinition> definitions)
    {
        var result = new Dictionary<string, EntityDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Name))
                throw new InvalidOperationException("Entity metadata ID cannot be empty.");
            if (definition.Version < 1)
                throw new InvalidOperationException($"Entity metadata '{definition.Name}' has an invalid version.");
            if (!Enum.IsDefined(definition.CrudStrategy))
                throw new InvalidOperationException($"Entity metadata '{definition.Name}' has an invalid CRUD strategy.");
            var crudStrategy = definition.CrudStrategy == EntityCrudStrategy.None
                ? definition.IsReadOnly ? EntityCrudStrategy.ReadOnly : EntityCrudStrategy.CustomCapabilities
                : definition.CrudStrategy;
            if (definition.IsReadOnly && crudStrategy != EntityCrudStrategy.ReadOnly)
                throw new InvalidOperationException(
                    $"Read-only entity metadata '{definition.Name}' cannot use '{crudStrategy}'.");
            if (!IsSafeArgumentName(definition.DetailIdArgumentName) ||
                !IsSafeArgumentName(definition.UpdateIdArgumentName) ||
                (definition.ConcurrencyFieldName is not null && !IsSafeArgumentName(definition.ConcurrencyFieldName)))
                throw new InvalidOperationException(
                    $"Entity metadata '{definition.Name}' has an invalid detail, update or concurrency field mapping.");
            var normalized = definition with
            {
                CrudStrategy = crudStrategy,
                IsReadOnly = crudStrategy == EntityCrudStrategy.ReadOnly
            };
            var duplicateField = definition.Fields
                .GroupBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicateField is not null)
                throw new InvalidOperationException($"Entity metadata '{definition.Name}' contains duplicate field '{duplicateField.Key}'.");
            var duplicateRelationship = definition.Relationships
                .GroupBy(relationship => relationship.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicateRelationship is not null)
                throw new InvalidOperationException(
                    $"Entity metadata '{definition.Name}' contains duplicate relationship '{duplicateRelationship.Key}'.");

            foreach (var relationship in definition.Relationships)
            {
                if (string.IsNullOrWhiteSpace(relationship.Name) ||
                    string.IsNullOrWhiteSpace(relationship.DisplayName) ||
                    string.IsNullOrWhiteSpace(relationship.TargetEntityId) ||
                    string.IsNullOrWhiteSpace(relationship.ListCapabilityId) ||
                    string.IsNullOrWhiteSpace(relationship.ResultCollectionProperty) ||
                    relationship.ResultCollectionProperty.Any(character =>
                        !char.IsLetterOrDigit(character) && character != '_'))
                    throw new InvalidOperationException(
                        $"Entity metadata '{definition.Name}' contains a relationship with missing identity, target, list capability or result collection projection.");

                if (!Enum.IsDefined(relationship.Kind))
                    throw new InvalidOperationException(
                        $"Entity metadata '{definition.Name}' relationship '{relationship.Name}' has an invalid kind.");

                var validKeys = relationship.Kind switch
                {
                    EntityRelationshipKind.OneToMany =>
                        !string.IsNullOrWhiteSpace(relationship.ParentKeyField) &&
                        !string.IsNullOrWhiteSpace(relationship.ChildKeyField) &&
                        relationship.JoinEntityId is null &&
                        relationship.JoinParentKeyField is null &&
                        relationship.JoinChildKeyField is null &&
                        relationship.AssociateCapabilityId is null &&
                        relationship.DisassociateCapabilityId is null,
                    EntityRelationshipKind.ManyToMany =>
                        !string.IsNullOrWhiteSpace(relationship.JoinEntityId) &&
                        !string.IsNullOrWhiteSpace(relationship.JoinParentKeyField) &&
                        !string.IsNullOrWhiteSpace(relationship.JoinChildKeyField) &&
                        relationship.ParentKeyField is null &&
                        relationship.ChildKeyField is null,
                    _ => false
                };
                if (!validKeys)
                    throw new InvalidOperationException(
                        $"Entity metadata '{definition.Name}' relationship '{relationship.Name}' has an invalid key/join configuration.");

                if ((relationship.ChildIdArgumentName is not null &&
                     !IsSafeArgumentName(relationship.ChildIdArgumentName)) ||
                    (relationship.ChildKeyField is not null && !IsSafeArgumentName(relationship.ChildKeyField)) ||
                    (relationship.ParentFilterFieldName is not null &&
                     !IsSafeArgumentName(relationship.ParentFilterFieldName)) ||
                    (relationship.QueryDefinitionId is not null &&
                     (string.IsNullOrWhiteSpace(relationship.QueryDefinitionId) ||
                      relationship.QueryDefinitionId.Any(character =>
                          !char.IsLetterOrDigit(character) && character is not '.' and not '-' and not '_'))))

                    throw new InvalidOperationException(
                        $"Entity metadata '{definition.Name}' relationship '{relationship.Name}' has an invalid child key, identifier or independent query mapping.");

                if (relationship.AssociateCapabilityId is not null &&
                    (string.IsNullOrWhiteSpace(relationship.ParentIdArgumentName) ||
                     string.IsNullOrWhiteSpace(relationship.TargetIdArgumentName) ||
                     string.IsNullOrWhiteSpace(relationship.AssociationFlagArgumentName) ||
                     relationship.ParentIdArgumentName.Any(character => !char.IsLetterOrDigit(character) && character != '_') ||
                     relationship.TargetIdArgumentName.Any(character => !char.IsLetterOrDigit(character) && character != '_') ||
                     relationship.AssociationFlagArgumentName.Any(character => !char.IsLetterOrDigit(character) && character != '_')))
                    throw new InvalidOperationException(
                        $"Entity metadata '{definition.Name}' relationship '{relationship.Name}' has an invalid association capability argument mapping.");

                if (relationship.Order < 0)
                    throw new InvalidOperationException(
                        $"Entity metadata '{definition.Name}' relationship '{relationship.Name}' has a negative order.");
            }
            if (!result.TryAdd(normalized.Name, normalized))
                throw new InvalidOperationException($"Entity metadata '{definition.Name}' is registered more than once.");
        }

        foreach (var entity in result.Values)
        {
            foreach (var relationship in entity.Relationships)
            {
                if (!result.TryGetValue(relationship.TargetEntityId, out var targetEntity))
                    throw new InvalidOperationException(
                        $"Entity metadata '{entity.Name}' relationship '{relationship.Name}' references unknown target entity '{relationship.TargetEntityId}'.");

                if ((relationship.QueryDefinitionId is null) !=
                    (relationship.ParentFilterFieldName is null))
                    throw new InvalidOperationException(
                        $"Entity metadata '{entity.Name}' relationship '{relationship.Name}' must configure both its independent query ID and parent filter field.");

                if (relationship.ParentFilterFieldName is not null &&
                    (!targetEntity.Fields.Any(field =>
                        string.Equals(field.Name, relationship.ParentFilterFieldName, StringComparison.OrdinalIgnoreCase) &&
                        field.Kind is MetadataFieldKind.Guid or MetadataFieldKind.Reference)))
                    throw new InvalidOperationException(
                        $"Entity metadata '{entity.Name}' relationship '{relationship.Name}' parent filter field must reference a GUID field on the target entity.");

                if (relationship.Kind == EntityRelationshipKind.ManyToMany &&
                    relationship.JoinEntityId is string joinEntityId &&
                    !result.ContainsKey(joinEntityId))
                    throw new InvalidOperationException(
                        $"Entity metadata '{entity.Name}' relationship '{relationship.Name}' references unknown join entity '{joinEntityId}'.");
            }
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
        services.TryAddSingleton<IQueryDefinitionGenerator, DefaultQueryDefinitionGenerator>();
        services.TryAddSingleton<IQueryDefinitionRegistry, QueryDefinitionRegistry>();
        services.TryAddScoped<MetadataFieldPermissionFilter>();
        services.TryAddScoped<QueryDefinitionPermissionFilter>();
        services.TryAddScoped<QueryRequestValidator>();
        services.AddFormEngine();
        return services;
    }
}
