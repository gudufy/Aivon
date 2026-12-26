namespace Aivon.Metadata;

public interface IEntityMetadataRegistry
{
    EntityDefinition? Get(string entityId);
    IReadOnlyCollection<EntityDefinition> GetAll();
}
