using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.Capabilities;

internal sealed class CapabilityExecutor(
    CapabilityRegistry registry,
    IServiceProvider services,
    ICapabilityAuthorizer authorizer,
    ICapabilityTransactionBehavior transactionBehavior,
    ICapabilityApprovalPolicyEvaluator approvalPolicyEvaluator,
    ICapabilityApprovalService approvalService) : ICapabilityExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask<TOutput> ExecuteAsync<TInput, TOutput>(
        string capabilityId,
        TInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        if (!registry.TryGet(capabilityId, out var registration))
            throw new KeyNotFoundException($"Capability '{capabilityId}' is not registered.");
        if (registration.InputType != typeof(TInput) || registration.OutputType != typeof(TOutput))
            throw new InvalidOperationException($"The input/output contract for '{capabilityId}' does not match.");

        var operationId = Guid.CreateVersion7();
        var execution = await ExecuteCoreAsync(registration, input!, context, operationId, cancellationToken);
        return execution.Output is null ? default! : (TOutput)execution.Output;
    }

    public async ValueTask<CapabilityResult> ExecuteAsync(
        CapabilityInvocation invocation,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        var operationId = Guid.CreateVersion7();
        if (!registry.TryGet(invocation.CapabilityId, out var registration))
            return Rejected(operationId, context, "CAPABILITY_NOT_FOUND", $"Capability '{invocation.CapabilityId}' is not registered.");

        if (invocation.ContractVersion != registration.Descriptor.Version)
            return Rejected(operationId, context, "CONTRACT_VERSION_MISMATCH", "The requested capability contract version is not supported.");

        try
        {
            var rawArguments = invocation.Arguments.GetRawText();
            if (Encoding.UTF8.GetByteCount(rawArguments) > registration.Descriptor.MaxInputBytes)
                return Rejected(operationId, context, "INPUT_TOO_LARGE", "Capability input exceeds the configured size limit.");

            var input = JsonSerializer.Deserialize(rawArguments, registration.InputType, JsonOptions);
            if (input is null)
                return Rejected(operationId, context, "INVALID_ARGUMENT", "Capability input cannot be null.");

            var executionContext = context with { IdempotencyKey = invocation.IdempotencyKey };
            var execution = await ExecuteCoreAsync(registration, input, executionContext, operationId, cancellationToken);
            return Succeeded(execution, registration, context);
        }
        catch (CapabilityApprovalRequiredException exception)
        {
            return new CapabilityResult(
                CapabilityResultStatus.PendingApproval,
                exception.OperationId,
                exception.ApprovalId,
                null,
                [],
                context.CorrelationId);
        }
        catch (Exception exception) when (TryMapFailure(exception, operationId, context, cancellationToken, out _))
        {
            TryMapFailure(exception, operationId, context, cancellationToken, out var result);
            return result!;
        }
    }

    public async ValueTask<CapabilityResult> ExecuteApprovedAsync(
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        var operationId = Guid.CreateVersion7();
        if (approvalId == Guid.Empty)
            return Rejected(operationId, context, "APPROVAL_NOT_FOUND", "A valid approval ID is required.");

        try
        {
            var snapshot = await approvalService.GetApprovedSnapshotAsync(
                approvalId, context, cancellationToken);

            if (!registry.TryGet(snapshot.CapabilityId, out var registration))
                return Rejected(snapshot.OperationId, context, "CAPABILITY_NOT_FOUND",
                    $"Capability '{snapshot.CapabilityId}' is not registered.");

            if (snapshot.ContractVersion != registration.Descriptor.Version)
                return Rejected(snapshot.OperationId, context, "CONTRACT_VERSION_MISMATCH",
                    "The approved capability contract version is no longer supported.");

            var input = JsonSerializer.Deserialize(
                snapshot.ParametersSnapshot, registration.InputType, JsonOptions);
            if (input is null)
                return Rejected(snapshot.OperationId, context, "APPROVAL_INVALID_SNAPSHOT",
                    "The approved parameter snapshot is invalid.");

            var actualHash = Convert.ToHexString(SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(input, registration.InputType, JsonOptions)));
            if (!CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(actualHash), Convert.FromHexString(snapshot.ParametersHash)))
                return Rejected(snapshot.OperationId, context, "APPROVAL_PARAMETER_MISMATCH",
                    "The approved parameter snapshot failed integrity validation.");

            var executionContext = context with
            {
                ApprovalId = snapshot.ApprovalId,
                IdempotencyKey = snapshot.IdempotencyKey
            };
            var execution = await ExecuteCoreAsync(
                registration, input, executionContext, snapshot.OperationId, cancellationToken, isApprovedExecution: true);
            await approvalService.MarkExecutedAsync(
                snapshot.ApprovalId, executionContext, cancellationToken);
            return Succeeded(execution, registration, context);
        }
        catch (Exception exception) when (TryMapFailure(exception, operationId, context, cancellationToken, out _))
        {
            TryMapFailure(exception, operationId, context, cancellationToken, out var result);
            return result!;
        }
    }

    private static CapabilityResult Succeeded(
        CapabilityExecutionOutput execution,
        CapabilityRegistration registration,
        CapabilityExecutionContext context)
    {
        var data = execution.Output is null
            ? (JsonElement?)null
            : JsonSerializer.SerializeToElement(execution.Output, registration.OutputType, JsonOptions);
        return new CapabilityResult(
            CapabilityResultStatus.Succeeded,
            execution.OperationId,
            null,
            data,
            [],
            context.CorrelationId);
    }

    private static bool TryMapFailure(
        Exception exception,
        Guid operationId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken,
        out CapabilityResult? result)
    {
        result = exception switch
        {
            CapabilityIdempotencyConflictException e =>
                Rejected(operationId, context, "IDEMPOTENCY_CONFLICT", e.Message),
            CapabilityConcurrencyException e =>
                new CapabilityResult(CapabilityResultStatus.Conflict, operationId, null, null,
                    [new CapabilityError("CONCURRENCY_CONFLICT", e.Message)], context.CorrelationId),
            UnauthorizedAccessException e =>
                Rejected(operationId, context, "FORBIDDEN", e.Message),
            ValidationException e =>
                Rejected(operationId, context, "INVALID_ARGUMENT", e.Message),
            JsonException e =>
                Rejected(operationId, context, "INVALID_ARGUMENT", e.Message),
            OperationCanceledException when !cancellationToken.IsCancellationRequested =>
                new CapabilityResult(CapabilityResultStatus.Failed, operationId, null, null,
                    [new CapabilityError("TIMEOUT", "Capability execution exceeded its configured timeout.")],
                    context.CorrelationId),
            OperationCanceledException => null,
            InvalidOperationException e =>
                new CapabilityResult(CapabilityResultStatus.Failed, operationId, null, null,
                    [new CapabilityError("CAPABILITY_CONFIGURATION_ERROR", e.Message)], context.CorrelationId),
            _ =>
                new CapabilityResult(CapabilityResultStatus.Failed, operationId, null, null,
                    [new CapabilityError("CAPABILITY_EXECUTION_FAILED", "Capability execution failed.")],
                    context.CorrelationId)
        };

        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
            return false;
        return true;
    }

    private async ValueTask<CapabilityExecutionOutput> ExecuteCoreAsync(
        CapabilityRegistration registration,
        object input,
        CapabilityExecutionContext context,
        Guid operationId,
        CancellationToken cancellationToken,
        bool isApprovedExecution = false)
    {
        var descriptor = registration.Descriptor;
        if (!descriptor.IsEnabled)
            throw new InvalidOperationException($"Capability '{descriptor.Id}' is disabled.");
        if (descriptor.RequiresTenant && context.TenantId == Guid.Empty)
            throw new UnauthorizedAccessException("A trusted tenant context is required.");
        if (descriptor.RequiresAuthenticatedActor && !context.Actor.IsAuthenticated)
            throw new UnauthorizedAccessException("An authenticated actor is required.");
        if ((descriptor.Exposure & ToExposure(context.CallerContext.Type)) == 0)
            throw new UnauthorizedAccessException($"Capability '{descriptor.Id}' is not exposed to caller '{context.CallerContext.Type}'.");
        if (descriptor.RequiresIdempotencyKey && descriptor.Kind != CapabilityKind.Command)
            throw new InvalidOperationException("Idempotency keys are supported only for command capabilities.");

        if (!await authorizer.AuthorizeAsync(descriptor, context, cancellationToken))
            throw new UnauthorizedAccessException($"The caller is not authorized to execute '{descriptor.Id}'.");

        var inputBytes = JsonSerializer.SerializeToUtf8Bytes(input, registration.InputType, JsonOptions);
        if (inputBytes.Length > descriptor.MaxInputBytes)
            throw new ValidationException("Capability input exceeds the configured size limit.");

        var validationResults = new List<ValidationResult>();
        if (!Validator.TryValidateObject(
                input,
                new ValidationContext(input),
                validationResults,
                validateAllProperties: true))
            throw new ValidationException(string.Join("; ", validationResults.Select(x => x.ErrorMessage)));

        if (context.ApprovalId is not null && !isApprovedExecution)
            throw new UnauthorizedAccessException("Approval context can only be supplied by ExecuteApprovedAsync.");
        if (isApprovedExecution && context.ApprovalId is null)
            throw new InvalidOperationException("Approved execution requires a validated approval context.");

        if (!isApprovedExecution &&
            await approvalPolicyEvaluator.RequiresApprovalAsync(descriptor, input, context, cancellationToken))
        {
            if (descriptor.Kind != CapabilityKind.Command)
                throw new InvalidOperationException("Approval can only gate command capabilities.");
            if (descriptor.ApprovalExpiresAfter <= TimeSpan.Zero ||
                string.IsNullOrWhiteSpace(descriptor.ApprovalPermission))
                throw new InvalidOperationException("The capability approval policy is invalid.");
            if (string.IsNullOrWhiteSpace(context.IdempotencyKey))
                throw new ValidationException("An idempotency key is required when requesting approval.");

            var approval = await approvalService.CreateRequestAsync(
                descriptor, input, context, operationId, cancellationToken);
            throw new CapabilityApprovalRequiredException(approval.ApprovalId, operationId);
        }

        if ((descriptor.RequiresIdempotencyKey || context.ApprovalId is not null) &&
            descriptor.Kind != CapabilityKind.Command)
            throw new InvalidOperationException("Approved and idempotent capabilities must be commands.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(descriptor.Timeout);

        if (descriptor.Kind == CapabilityKind.Command)
        {
            await using var transaction = await transactionBehavior.BeginAsync(
                descriptor, input, context, operationId, timeout.Token);
            if (transaction.IsReplay)
                return new CapabilityExecutionOutput(
                    transaction.GetReplayResult(registration.OutputType),
                    transaction.ReplayOperationId ?? operationId);
            var output = await registration.Invoke(services, input, context, timeout.Token);
            await transaction.CommitAsync(output, timeout.Token);
            return new CapabilityExecutionOutput(output, operationId);
        }

        var queryOutput = await registration.Invoke(services, input, context, timeout.Token);
        return new CapabilityExecutionOutput(queryOutput, operationId);
    }

    private sealed record CapabilityExecutionOutput(object? Output, Guid OperationId);

    private static CapabilityExposure ToExposure(CapabilityCallerType caller) => caller switch
    {
        CapabilityCallerType.UI => CapabilityExposure.UI,
        CapabilityCallerType.Agent => CapabilityExposure.Agent,
        CapabilityCallerType.MCP => CapabilityExposure.MCP,
        CapabilityCallerType.API => CapabilityExposure.API,
        CapabilityCallerType.Workflow => CapabilityExposure.Workflow,
        CapabilityCallerType.System => CapabilityExposure.System,
        _ => CapabilityExposure.None
    };

    private static CapabilityResult Rejected(
        Guid operationId,
        CapabilityExecutionContext context,
        string code,
        string message) =>
        new(
            CapabilityResultStatus.Rejected,
            operationId,
            null,
            null,
            [new CapabilityError(code, message)],
            context.CorrelationId);
}
