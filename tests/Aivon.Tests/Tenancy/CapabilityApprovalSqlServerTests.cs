using Aivon.Capabilities;
using Aivon.ControlPlane.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Aivon.Crm.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class CapabilityApprovalSqlServerTests
{
    [Fact]
    public async Task Approval_is_tenant_scoped_and_consumed_atomically_with_the_command()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var tenantId = Guid.CreateVersion7();
        var initiatorId = Guid.CreateVersion7();
        var approverId = Guid.CreateVersion7();
        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonApproval_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var saveChangesInterceptor = new FailNextSaveChangesInterceptor();
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .AddInterceptors(saveChangesInterceptor)
            .Options;

        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        try
        {
            await db.Database.MigrateAsync();

            var descriptor = new CapabilityDescriptor(
                "crm.customer.high-risk-create",
                "Create high-risk customer",
                "Creates a customer after approval.",
                RequiredPermission: "crm.customer.create",
                RiskLevel: CapabilityRiskLevel.High)
            {
                Kind = CapabilityKind.Command,
                RequiresApproval = true,
                ApprovalPermission = "capability.approval.approve",
                AllowSelfApproval = false,
                RequiresIdempotencyKey = true
            };
            var registration = new CapabilityRegistration(
                descriptor,
                typeof(ApprovalInput),
                typeof(ApprovalTestResult),
                typeof(object),
                static (_, _, _, _) => ValueTask.FromResult<object?>(new ApprovalTestResult("created")));
            var registry = new CapabilityRegistry([registration]);
            var factory = new SingleTenantDbContextFactory(db, tenantId);
            var service = new TenantCapabilityApprovalService(
                factory, new AllowApprovalAuthorizer(), registry, TimeProvider.System);
            var transactionBehavior = new TenantCapabilityTransactionBehavior(factory, TimeProvider.System);

            var input = new ApprovalInput(500);
            var operationId = Guid.CreateVersion7();
            var initiatorContext = CreateContext(tenantId, initiatorId) with
            {
                IdempotencyKey = "customer-create-approval-1"
            };
            var created = await service.CreateRequestAsync(
                descriptor, input, initiatorContext, operationId, CancellationToken.None);

            var replayedRequest = await service.CreateRequestAsync(
                descriptor, input, initiatorContext, operationId, CancellationToken.None);
            Assert.Equal(created.ApprovalId, replayedRequest.ApprovalId);
            await Assert.ThrowsAsync<CapabilityIdempotencyConflictException>(async () =>
                await service.CreateRequestAsync(
                    descriptor, input with { Amount = input.Amount + 1 },
                    initiatorContext, operationId, CancellationToken.None));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
                await service.ApproveAsync(created.ApprovalId, null, initiatorContext, CancellationToken.None));

            var otherApprover = CreateContext(tenantId, Guid.CreateVersion7());
            await service.ApproveAsync(
                created.ApprovalId, "Reviewed", CreateContext(tenantId, approverId), CancellationToken.None);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
                await service.GetApprovedSnapshotAsync(created.ApprovalId, otherApprover, CancellationToken.None));

            var approvedContext = CreateContext(tenantId, approverId) with
            {
                ApprovalId = created.ApprovalId,
                IdempotencyKey = initiatorContext.IdempotencyKey
            };
            var snapshot = await service.GetApprovedSnapshotAsync(
                created.ApprovalId, CreateContext(tenantId, approverId), CancellationToken.None);
            Assert.Equal(operationId, snapshot.OperationId);
            Assert.Equal(input.Amount, System.Text.Json.JsonSerializer.Deserialize<ApprovalInput>(
                snapshot.ParametersSnapshot,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!.Amount);

            await using (var transaction = await transactionBehavior.BeginAsync(
                descriptor, input, approvedContext, snapshot.OperationId, CancellationToken.None))
            {
                Assert.False(transaction.IsReplay);
                db.Add(new Customer(
                    Guid.CreateVersion7(), tenantId, "AP-001", "Approved customer",
                    CustomerType.Company, approverId, DateTimeOffset.UtcNow));
                await transaction.CommitAsync(new ApprovalTestResult("created"), CancellationToken.None);
            }

            var persistedApproval = await db.CapabilityApprovalRequests.AsNoTracking()
                .SingleAsync(x => x.Id == created.ApprovalId);
            Assert.Equal(CapabilityApprovalStatus.Executed, persistedApproval.Status);
            Assert.NotNull(persistedApproval.ExecutedAt);
            Assert.Equal(approverId, persistedApproval.ApproverId);
            Assert.Equal(1, await db.Set<Customer>().CountAsync(x => x.Code == "AP-001"));
            Assert.Equal(1, await db.AuditRecords.CountAsync(x => x.OperationId == operationId));
            Assert.Equal(1, await db.OutboxMessages.CountAsync(x => x.TenantId == tenantId));
            Assert.Contains(await db.CapabilityApprovalActions.Where(x => x.ApprovalId == created.ApprovalId)
                .Select(x => x.ActionType).ToListAsync(), x => x == "Executed");

            // Replaying the same approved command returns the original result and does not
            // create another business row, audit record or outbox message.
            var replaySnapshot = await service.GetApprovedSnapshotAsync(
                created.ApprovalId, CreateContext(tenantId, approverId), CancellationToken.None);
            await using (var replay = await transactionBehavior.BeginAsync(
                descriptor, input, approvedContext, replaySnapshot.OperationId, CancellationToken.None))
            {
                Assert.True(replay.IsReplay);
                Assert.Equal(operationId, replay.ReplayOperationId);
                Assert.Equal(new ApprovalTestResult("created"),
                    replay.GetReplayResult(typeof(ApprovalTestResult)));
            }

            // A command that fails before commit must leave both the approval and business
            // database unchanged; the request remains approved and can be retried.
            var rollbackOperationId = Guid.CreateVersion7();
            var rollbackContext = initiatorContext with { IdempotencyKey = "customer-create-approval-2" };
            var rollbackRequest = await service.CreateRequestAsync(
                descriptor, input, rollbackContext, rollbackOperationId, CancellationToken.None);
            await service.ApproveAsync(
                rollbackRequest.ApprovalId, null, CreateContext(tenantId, approverId), CancellationToken.None);
            var rollbackExecutionContext = CreateContext(tenantId, approverId) with
            {
                ApprovalId = rollbackRequest.ApprovalId,
                IdempotencyKey = rollbackContext.IdempotencyKey
            };
            await using (var failed = await transactionBehavior.BeginAsync(
                descriptor, input, rollbackExecutionContext, rollbackOperationId, CancellationToken.None))
            {
                db.Add(new Customer(
                    Guid.CreateVersion7(), tenantId, "AP-002", "Must roll back",
                    CustomerType.Company, approverId, DateTimeOffset.UtcNow));
                // Disposing without CommitAsync simulates a handler failure.
            }

            var afterRollback = await db.CapabilityApprovalRequests.AsNoTracking()
                .SingleAsync(x => x.Id == rollbackRequest.ApprovalId);
            Assert.Equal(CapabilityApprovalStatus.Approved, afterRollback.Status);
            Assert.Equal(0, await db.Set<Customer>().CountAsync(x => x.Code == "AP-002"));
            Assert.Equal(1, await db.AuditRecords.CountAsync(x => x.OperationId == operationId));
            Assert.Equal(1, await db.OutboxMessages.CountAsync(x => x.TenantId == tenantId));

            // A failure after BeginTransactionAsync but during idempotency reservation must
            // roll back and dispose the transaction before the exception escapes.
            var failureDescriptor = descriptor with { RequiresApproval = false };
            var failureContext = CreateContext(tenantId, initiatorId) with
            {
                IdempotencyKey = "transaction-init-cancel-1"
            };
            saveChangesInterceptor.FailNextSave();
            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
                await transactionBehavior.BeginAsync(
                    failureDescriptor, input, failureContext, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Null(db.Database.CurrentTransaction);
            Assert.DoesNotContain(
                db.ChangeTracker.Entries<CapabilityIdempotencyRecord>(),
                entry => entry.State != EntityState.Detached);

            // A failure while committing the command must roll back the business row and
            // release the transaction when the async scope is disposed.
            var commitFailureContext = CreateContext(tenantId, initiatorId) with
            {
                IdempotencyKey = "transaction-commit-cancel-1"
            };
            await using (var failedCommit = await transactionBehavior.BeginAsync(
                failureDescriptor, input, commitFailureContext, Guid.CreateVersion7(), CancellationToken.None))
            {
                db.Add(new Customer(
                    Guid.CreateVersion7(), tenantId, "TX-COMMIT-FAIL", "Must roll back on commit failure",
                    CustomerType.Company, initiatorId, DateTimeOffset.UtcNow));
                saveChangesInterceptor.FailNextSave();
                await Assert.ThrowsAsync<OperationCanceledException>(async () =>
                    await failedCommit.CommitAsync(new ApprovalTestResult("must-not-commit"), CancellationToken.None));
            }

            Assert.Null(db.Database.CurrentTransaction);
            Assert.Equal(0, await db.Set<Customer>().CountAsync(x => x.Code == "TX-COMMIT-FAIL"));
            Assert.Null(await db.CapabilityIdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(
                x => x.IdempotencyKey == "transaction-commit-cancel-1"));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static CapabilityExecutionContext CreateContext(Guid tenantId, Guid actorId) =>
        new(tenantId,
            new ActorContext(actorId, null, "Approval test actor", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());

    public sealed record ApprovalInput(int Amount);
    public sealed record ApprovalTestResult(string Status);

    private sealed class SingleTenantDbContextFactory(TenantDbContext db, Guid tenantId)
        : ITenantDbContextFactory
    {
        public Task<TenantDbContext> CreateAsync(Guid requestedTenantId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (requestedTenantId != tenantId)
                throw new InvalidOperationException("Test factory cannot route a different tenant.");
            return Task.FromResult(db);
        }
    }

    private sealed class FailNextSaveChangesInterceptor : SaveChangesInterceptor
    {
        private int _failNextSave;

        public void FailNextSave() => Interlocked.Exchange(ref _failNextSave, 1);

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _failNextSave, 0) == 1)
                throw new OperationCanceledException("Simulated cancellation during idempotency reservation.");
            return ValueTask.FromResult(result);
        }
    }

    private sealed class AllowApprovalAuthorizer : ICapabilityAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(
            CapabilityDescriptor capability,
            CapabilityExecutionContext context,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(context.TenantId != Guid.Empty && context.Actor.IsAuthenticated);
    }
}
