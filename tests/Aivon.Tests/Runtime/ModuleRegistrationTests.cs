using Aivon.Modules;
using Aivon.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Aivon.Tests.Runtime;

public sealed class ModuleRegistrationTests
{
    [Fact]
    public async Task Modules_are_initialized_in_dependency_order()
    {
        InitializationOrder.Items.Clear();

        await using var host = new HostBuilder()
            .ConfigureServices(services => services.AddAivon(builder =>
            {
                builder.AddModule<FirstModule>();
                builder.AddModule<SecondModule>();
            }))
            .Build();

        await host.StartAsync();

        Assert.Equal(new[] { "second", "first" }, InitializationOrder.Items);
        Assert.True(host.Services.GetRequiredService<AivonRuntimeState>().IsReady);

        await host.StopAsync();
    }

    [Fact]
    public void Duplicate_module_ids_are_rejected()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAivon(builder =>
            {
                builder.AddModule<DuplicateModuleA>();
                builder.AddModule<DuplicateModuleB>();
            }));

        Assert.Contains("Duplicate module ID", exception.Message);
    }

    [Fact]
    public void Missing_module_dependencies_are_rejected()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAivon(builder => builder.AddModule<MissingDependencyModule>()));

        Assert.Contains("is not registered", exception.Message);
    }

    [Fact]
    public void Circular_module_dependencies_are_rejected()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAivon(builder =>
            {
                builder.AddModule<CircularModuleA>();
                builder.AddModule<CircularModuleB>();
            }));

        Assert.Contains("dependency cycle", exception.Message);
    }

    [Fact]
    public async Task Failed_module_initialization_marks_runtime_failed()
    {
        await using var host = new HostBuilder()
            .ConfigureServices(services => services.AddAivon(builder => builder.AddModule<FailingModule>()))
            .Build();

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync());

        Assert.Equal(AivonHostState.Failed, host.Services.GetRequiredService<AivonRuntimeState>().State);
    }

    private static class InitializationOrder
    {
        public static List<string> Items { get; } = [];
    }

    public sealed class FirstModule : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("first", ["second"]);
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            InitializationOrder.Items.Add("first");
            return ValueTask.CompletedTask;
        }
    }

    public sealed class SecondModule : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("second");
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            InitializationOrder.Items.Add("second");
            return ValueTask.CompletedTask;
        }
    }

    public sealed class DuplicateModuleA : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("duplicate");
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    public sealed class DuplicateModuleB : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("DUPLICATE");
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    public sealed class MissingDependencyModule : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("needs-other", ["not-registered"]);
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    public sealed class CircularModuleA : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("cycle-a", ["cycle-b"]);
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    public sealed class CircularModuleB : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("cycle-b", ["cycle-a"]);
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    public sealed class FailingModule : IAivonModule
    {
        public AivonModuleDescriptor Descriptor { get; } = new("failing");
        public void ConfigureServices(IServiceCollection services) { }
        public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) =>
            ValueTask.FromException(new InvalidOperationException("Module initialization failed."));
    }
}
