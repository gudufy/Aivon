using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Aivon.Capabilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Capabilities;

public sealed class CapabilityExecutorTests
{
    private static readonly CapabilityDescriptor Descriptor =
        new("math.double", "Double a number", "Returns the input multiplied by two.") { Kind = CapabilityKind.Query };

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

    [Fact]
    public async Task Invocation_returns_a_standard_result_envelope()
    {
        var services = CreateAuthorizedServices();
        services.AddCapability<int, int, DoubleHandler>(Descriptor);
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();
        using var document = JsonDocument.Parse("21");

        var result = await executor.ExecuteAsync(
            new CapabilityInvocation("math.double", 1, document.RootElement.Clone()),
            CreateContext());

        Assert.Equal(CapabilityResultStatus.Succeeded, result.Status);
        Assert.Equal(42, result.Data!.Value.GetInt32());
        Assert.NotEqual(Guid.Empty, result.OperationId);
    }

    [Fact]
    public async Task Invocation_rejects_callers_outside_the_declared_exposure()
    {
        var services = CreateAuthorizedServices();
        services.AddCapability<int, int, DoubleHandler>(Descriptor with { Exposure = CapabilityExposure.UI });
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();
        using var document = JsonDocument.Parse("21");
        var context = new CapabilityExecutionContext(
            Guid.CreateVersion7(),
            new ActorContext(Guid.CreateVersion7(), null, "Agent", true),
            new CallerContext(CapabilityCallerType.Agent),
            Guid.CreateVersion7());

        var result = await executor.ExecuteAsync(
            new CapabilityInvocation("math.double", 1, document.RootElement.Clone()),
            context);

        Assert.Equal(CapabilityResultStatus.Rejected, result.Status);
        Assert.Equal("FORBIDDEN", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task Invocation_enforces_input_validation()
    {
        var services = CreateAuthorizedServices();
        services.AddCapability<PositiveInput, int, PositiveHandler>(
            new CapabilityDescriptor("math.positive", "Positive", "Positive number only.") { Kind = CapabilityKind.Query });
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();
        using var document = JsonDocument.Parse("""{"value":0}""");

        var result = await executor.ExecuteAsync(
            new CapabilityInvocation("math.positive", 1, document.RootElement.Clone()),
            CreateContext());

        Assert.Equal(CapabilityResultStatus.Rejected, result.Status);
        Assert.Equal("INVALID_ARGUMENT", Assert.Single(result.Errors).Code);
    }

    [Fact]
    public async Task Invocation_enforces_capability_timeout()
    {
        var services = CreateAuthorizedServices();
        services.AddCapability<int, int, SlowHandler>(
            new CapabilityDescriptor("math.slow", "Slow", "Waits indefinitely.")
            {
                Kind = CapabilityKind.Query,
                Timeout = TimeSpan.FromMilliseconds(20)
            });
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();
        using var document = JsonDocument.Parse("1");

        var result = await executor.ExecuteAsync(
            new CapabilityInvocation("math.slow", 1, document.RootElement.Clone()),
            CreateContext());

        Assert.Equal(CapabilityResultStatus.Failed, result.Status);
        Assert.Equal("TIMEOUT", Assert.Single(result.Errors).Code);
    }

    private static ServiceCollection CreateAuthorizedServices()
    {
        var services = new ServiceCollection();
        services.AddAivonCapabilities();
        services.AddSingleton<ICapabilityAuthorizer>(new AllowCapabilityAuthorizer());
        return services;
    }

    private static CapabilityExecutionContext CreateContext() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "test", Guid.CreateVersion7());

    public sealed class DoubleHandler : ICapabilityHandler<int, int>
    {
        public ValueTask<int> HandleAsync(int input, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(input * 2);
    }

    public sealed class PositiveInput
    {
        [Range(1, 100)]
        public int Value { get; init; }
    }

    public sealed class PositiveHandler : ICapabilityHandler<PositiveInput, int>
    {
        public ValueTask<int> HandleAsync(PositiveInput input, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(input.Value);
    }

    public sealed class SlowHandler : ICapabilityHandler<int, int>
    {
        public async ValueTask<int> HandleAsync(int input, CapabilityExecutionContext context, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return input;
        }
    }

    private sealed class AllowCapabilityAuthorizer : ICapabilityAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(true);
    }
}
