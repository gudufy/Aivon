using Aivon.Capabilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Capabilities;

public sealed class CapabilityExecutorTests
{
    private static readonly CapabilityDescriptor Descriptor =
        new("math.double", "Double a number", "Returns the input multiplied by two.");

    [Fact]
    public async Task Capability_execution_is_denied_by_default()
    {
        var services = new ServiceCollection();
        services.AddAivonCapabilities();
        services.AddCapability<int, int, DoubleHandler>(Descriptor);

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await executor.ExecuteAsync<int, int>("math.double", 21, CreateContext()));
    }

    [Fact]
    public async Task Authorized_capability_executes_typed_handler()
    {
        var services = new ServiceCollection();
        services.AddAivonCapabilities();
        services.AddSingleton<ICapabilityAuthorizer>(new AllowCapabilityAuthorizer());
        services.AddCapability<int, int, DoubleHandler>(Descriptor);

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();

        var result = await executor.ExecuteAsync<int, int>("math.double", 21, CreateContext());

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task Unknown_capability_is_rejected()
    {
        var services = new ServiceCollection();
        services.AddAivonCapabilities();
        services.AddSingleton<ICapabilityAuthorizer>(new AllowCapabilityAuthorizer());

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();

        await Assert.ThrowsAsync<KeyNotFoundException>(async () =>
            await executor.ExecuteAsync<int, int>("missing", 1, CreateContext()));
    }

    [Fact]
    public async Task Mismatched_input_or_output_contract_is_rejected()
    {
        var services = new ServiceCollection();
        services.AddAivonCapabilities();
        services.AddSingleton<ICapabilityAuthorizer>(new AllowCapabilityAuthorizer());
        services.AddCapability<int, int, DoubleHandler>(Descriptor);

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await executor.ExecuteAsync<string, int>("math.double", "21", CreateContext()));
    }

    private static CapabilityExecutionContext CreateContext() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "test", Guid.NewGuid());

    public sealed class DoubleHandler : ICapabilityHandler<int, int>
    {
        public ValueTask<int> HandleAsync(int input, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(input * 2);
    }

    private sealed class AllowCapabilityAuthorizer : ICapabilityAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(true);
    }
}
