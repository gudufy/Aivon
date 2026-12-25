using Aivon.Crm;
using Aivon.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Metadata;

public sealed class EntityMetadataRegistryTests
{
    [Fact]
    public void Crm_module_registers_customer_metadata()
    {
        var services = new ServiceCollection();
        new CrmModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<IEntityMetadataRegistry>();
        var customer = registry.Get("crm.customer");

        Assert.NotNull(customer);
        Assert.Equal("客户", customer.DisplayName);
        Assert.Equal(1, customer.Version);
        Assert.Contains(registry.GetAll(), x => x.Name == "crm.customer");
    }

    [Fact]
    public void Duplicate_entity_metadata_ids_fail_fast()
    {
        var definition = new EntityDefinition("test.entity", "Test", 1, []);
        var services = new ServiceCollection();
        services.AddEntityMetadata(definition);
        services.AddEntityMetadata(definition);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<IEntityMetadataRegistry>());
    }
}
