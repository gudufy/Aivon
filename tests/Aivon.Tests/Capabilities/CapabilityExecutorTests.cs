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
    public async Task Approval_policy_returns_pending_without_invoking_command()
    {
        var approvalId = Guid.CreateVersion7();
        var approvalService = new FakeApprovalService
        {
            CreateResult = new CapabilityApprovalRequestResult(approvalId, DateTimeOffset.UtcNow.AddMinutes(10))
        };
        var services = CreateAuthorizedServices();
        services.AddSingleton<ICapabilityApprovalService>(approvalService);
        services.AddCapability<int, int, DoubleHandler>(
            new CapabilityDescriptor("math.approved", "Approved", "Requires approval.")
            {
                Kind = CapabilityKind.Command,
                RequiresApproval = true
            });
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();
        using var document = JsonDocument.Parse("21");

        var result = await executor.ExecuteAsync(
            new CapabilityInvocation("math.approved", 1, document.RootElement.Clone(), "approval-key-1"),
            CreateAuthenticatedContext());

        Assert.Equal(CapabilityResultStatus.PendingApproval, result.Status);
        Assert.Equal(approvalId, result.ApprovalId);
        Assert.NotEqual(Guid.Empty, result.OperationId);
        Assert.Equal("approval-key-1", approvalService.LastContext?.IdempotencyKey);
    }

    [Fact]
    public async Task Caller_supplied_approval_id_cannot_bypass_approval_pipeline()
    {
        var services = CreateAuthorizedServices();
        services.AddCapability<int, int, DoubleHandler>(
            new CapabilityDescriptor("math.approved-bypass", "Approved", "Requires approval.")
            {
                Kind = CapabilityKind.Command,
                RequiresApproval = true
            });
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();
        var context = CreateAuthenticatedContext() with { ApprovalId = Guid.CreateVersion7() };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await executor.ExecuteAsync<int, int>("math.approved-bypass", 21, context));
    }

    [Fact]
    public async Task Approved_execution_uses_the_persisted_snapshot_and_original_operation_id()
    {
        var actorId = Guid.CreateVersion7();
        var approvalId = Guid.CreateVersion7();
        var operationId = Guid.CreateVersion7();
        var inputJson = JsonSerializer.Serialize(21, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(inputJson)));
        var approvalService = new FakeApprovalService
        {
            Snapshot = new CapabilityApprovalSnapshot(
                approvalId, "math.approved-execution", 1, inputJson, hash,
                operationId, Guid.CreateVersion7(), "approval-key-2")
        };
        var services = CreateAuthorizedServices();
        services.AddSingleton<ICapabilityApprovalService>(approvalService);
        services.AddSingleton<ICapabilityTransactionBehavior>(new FakeTransactionBehavior());
        services.AddCapability<int, int, ApprovalAwareHandler>(
            new CapabilityDescriptor("math.approved-execution", "Approved", "Requires approval.")
            {
                Kind = CapabilityKind.Command,
                RequiresApproval = true
            });
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();

        var result = await executor.ExecuteApprovedAsync(
            approvalId, new CapabilityExecutionContext(
                Guid.CreateVersion7(),
                new ActorContext(actorId, null, "Approver", true),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7()));

        Assert.Equal(CapabilityResultStatus.Succeeded, result.Status);
        Assert.Equal(operationId, result.OperationId);
        Assert.Equal(42, result.Data!.Value.GetInt32());
        Assert.Equal(approvalId, ApprovalAwareHandler.LastApprovalId);
        Assert.Equal(approvalId, approvalService.MarkedExecutedApprovalId);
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

    private static CapabilityExecutionContext CreateAuthenticatedContext() =>
        new(Guid.CreateVersion7(),
            new ActorContext(Guid.CreateVersion7(), null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());

    public sealed class ApprovalAwareHandler : ICapabilityHandler<int, int>
    {
        public static Guid? LastApprovalId { get; private set; }

        public ValueTask<int> HandleAsync(int input, CapabilityExecutionContext context, CancellationToken cancellationToken)
        {
            LastApprovalId = context.ApprovalId;
            return ValueTask.FromResult(input * 2);
        }
    }

    private sealed class FakeApprovalService : ICapabilityApprovalService
    {
        public CapabilityApprovalRequestResult CreateResult { get; init; } = new(Guid.Empty, DateTimeOffset.MinValue);
        public CapabilityApprovalSnapshot Snapshot { get; init; } = null!;
        public CapabilityExecutionContext? LastContext { get; private set; }
        public Guid? MarkedExecutedApprovalId { get; private set; }

        public ValueTask<CapabilityApprovalRequestResult> CreateRequestAsync(
            CapabilityDescriptor capability, object input, CapabilityExecutionContext context,
            Guid operationId, CancellationToken cancellationToken)
        {
            LastContext = context;
            return ValueTask.FromResult(CreateResult);
        }

        public ValueTask<CapabilityApprovalSnapshot> GetApprovedSnapshotAsync(
            Guid approvalId, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Snapshot);

        public ValueTask ApproveAsync(Guid approvalId, string? comment, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask MarkExecutedAsync(Guid approvalId, CapabilityExecutionContext context, CancellationToken cancellationToken)
        {
            MarkedExecutedApprovalId = approvalId;
            return ValueTask.CompletedTask;
        }

        public ValueTask RejectAsync(Guid approvalId, string? comment, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask CancelAsync(Guid approvalId, string? comment, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }

    private sealed class FakeTransactionBehavior : ICapabilityTransactionBehavior
    {
        public ValueTask<ICapabilityTransactionScope> BeginAsync(
            CapabilityDescriptor capability, object input, CapabilityExecutionContext context,
            Guid operationId, CancellationToken cancellationToken) =>
            ValueTask.FromResult<ICapabilityTransactionScope>(new FakeTransactionScope());
    }

    private sealed class FakeTransactionScope : ICapabilityTransactionScope
    {
        public bool IsReplay => false;
        public Guid? ReplayOperationId => null;
        public object? GetReplayResult(Type resultType) => null;
        public Task CommitAsync(object? result, CancellationToken cancellationToken) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class AllowCapabilityAuthorizer : ICapabilityAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(true);
    }
}
