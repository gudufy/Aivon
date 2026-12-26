# Foundation implementation status

## Purpose

This file tracks repository implementation against the approved 21 revised AI Native .NET architecture documents. Those architecture documents remain the source of truth; this file records what is actually implemented and what remains.

## Implemented

### Solution and runtime
- .NET 11 solution with Abstractions, Runtime, Capabilities, Metadata, ControlPlane, API, WASM Client, migrations and CRM, Forms and Agents module projects.
- Explicit module registration and dependency ordering.
- Startup fails when a required module fails to initialize.
- Runtime readiness is exposed separately from liveness.

### Capability foundation
- Typed capability registration and handler contracts.
- Unified registry and typed / JSON invocation entry points.
- Contract-version, exposure, enabled-state, tenant, actor, input-size, DataAnnotations and timeout checks.
- Command transaction behavior: business rows, AuditRecords, AuditDataChanges and tenant Outbox records commit in the same tenant database transaction.
- Row-level create/update/delete diffs are captured from EF change tracking; properties marked AuditSensitive retain the field name/change marker but never persist old/new values.
- Tenant-scoped idempotency keys with input-hash conflict detection and original-result replay.
- Deny-by-default authorization.
- Control Database-backed tenant RBAC authorizer with active membership, role, permission, validity-window and tenant-scope checks.
- Permission definition registration and explicit synchronization service.
- Capability approval request/action persistence and approval execution service.
- Tenant Outbox dispatcher claims messages with rowversion leases, publishes at least once, retries with backoff and recovers expired leases.

### Control Plane, identity and tenancy
- SQL Server ControlDbContext and TenantDbContext.
- ASP.NET Core Identity user/role stores, external identity mappings and session records.
- Cookie authentication, security-stamp/session validation, login/logout, OIDC Authorization Code + PKCE configuration and antiforgery validation.
- Same-origin BFF endpoints for session state, tenant/organization switching, metadata, forms and Capability execution.
- Control Database entities for tenants, memberships, storage groups and bindings.
- Shared and Dedicated storage modes, with the same TenantDbContext and tenant-owned model.
- Server-side tenant resolution and storage binding validation.
- SecretReference-based connection string resolution (configuration adapter only; production secret manager is still required).
- Tenant query filters, TenantId stamping/validation, composite tenant alternate keys and composite tenant foreign keys.
- Scoped TenantDbContextFactory serializes concurrent context creation and disposal, returns one context per scope and rejects cross-tenant reuse.
- Capability transaction initialization rolls back and disposes the transaction on cancellation or any exception; cleanup failures cannot mask the original initialization exception. Transaction-scope disposal clears audit/tracking state while guaranteeing transaction disposal.
- SQL Server rowversion mapping for tenant entities.
- Tenant role, permission definition, role-permission and tenant-member-role tables.
- Tenant role creation, permission assignment, membership-checked role assignment and revocation services.
- Tenant organization hierarchy and membership management.
- Resource authorization, data scopes and field-level permission management; CRM customer query paths apply owner/organization/tenant scope policies.

### Metadata, forms and CRM vertical slice
- Entity metadata registry and permission-filtered metadata endpoints.
- Entity metadata declares an explicit CRUD strategy (None/StandardCrud/CustomCapabilities/ReadOnly); registry normalizes legacy defaults and rejects read-only/standard-write conflicts. Automatic Standard CRUD generation is not implemented yet.
- QueryDefinition contracts and registry validate entity fields, allowed filter operators, sorting fields and bounded server page sizes; BFF exposes query definitions only after entity and field permission filtering.
- Default list-query generation derives visible columns, filter operators, default sorting, display labels and bounded paging from Entity Metadata. Field metadata supports list-specific visibility/order/width/format overrides; sensitive/personal fields and framework/nested fields are excluded by default. Explicit module QueryDefinitions override generated defaults. Entities without a hand-authored query definition now receive a generated default query automatically. The Blazor DataGrid renderer, safe query execution and unified CRUD route are not implemented yet.
- QueryRequestValidator validates requested filter values against metadata field types, allowed operators, visible sortable columns, page limits and bounded filter/sort counts; it does not execute arbitrary SQL or LINQ.
- Metadata-based create/edit/view form definition generation. FormDefinitionRegistry now lazily generates standard create/edit/view definitions from registered Entity Metadata when no explicit form is registered; explicit module forms take precedence. Generated definitions contain fields/layout only and do not invent write capabilities.
- Blazor WASM dynamic form renderer using the client’s precompiled component set.
- Tenant form draft persistence with encrypted form data and rowversion concurrency.
- Customer, Contact, FollowUp, Tag and TagMapping domain entities.
- Tenant-safe EF model, unique tenant customer/tag codes, composite tenant relationships and rowversion.
- Customer create, update, disable, owner assignment, search and detail capabilities.
- Contact creation, append-only follow-up, tag creation and tag attach/detach capabilities.
- Owner assignment validates active tenant membership.

### Agent runtime foundation (partial)
- Microsoft Agent Framework 1.29.0 adapter behind the provider-neutral IAgentRuntime contract.
- Versioned Agent definition registry and keyed IChatClient resolver.
- Agent tools are filtered to explicitly bound, enabled, low-risk Query capabilities with Agent exposure; all calls pass through Capability Executor.
- Per-run model-call, tool-call, combined-step, duration and output-token budgets are enforced; tool concurrency is bounded.
- Conversation create/list/detail/archive and owner-scoped message history.
- Conversation turns, AgentRun, AgentSession, AgentRunEvent and ToolCall persistence in Tenant DB; an explicit AgentRunStateMachine enforces allowed lifecycle transitions.
- Agent session state, run-event payloads and tool input/result payloads are protected with tenant/resource-specific Data Protection purposes.
- BFF endpoints stream Agent runtime events and expose owner-scoped run/event history and cooperative cancellation.
- Run cancellation is persisted and signalled to an active in-process run; abandoned streaming runs are marked for cancellation.
- AgentRun persists the initiating OrganizationId and a monotonic LeaseGeneration concurrency token. `AgentRunLeaseManager` provides database-backed queued-run claiming, lease renewal and fencing-token validation, and conservative expired-lease recovery to `RequiresIntervention` rather than blindly replaying uncertain tool side effects. Capability tool invocation checks the supplied lease owner/generation before starting a tool call.
- Durable Agent execution is dispatched through a tenant-aware `BackgroundService`: queue admission persists the run, user message, initial event and Outbox wake-up atomically; workers discover active tenant storage bindings, claim runs with lease/fencing, renew leases in an independent scope, revalidate current tenant/organization membership and execute the pinned Agent version. Bounded tenant concurrency prevents one long run from blocking all tenants. HTTP disconnect ends only the event reader; it does not cancel worker execution. Graceful host shutdown leaves uncertain in-flight work for lease-expiry recovery.
- Durable run events are appended with monotonic sequence numbers. The BFF stream tails persisted events and the owner-scoped event-history endpoint supports bounded reads after a caller-provided sequence, providing the basis for reconnect/replay. Queue/start/resume/input/approval/external-event/wait/cancel/intervention/completion transitions have distinct persisted event types. Text deltas are batched before persistence.
- Tool side-effect safety is conservative: unresolved Running ToolCalls and transient model failures after a tool has advanced beyond Proposed require intervention rather than automatic replay. Waiting states require a fresh encrypted session snapshot. Input, approval and external-event resumes continue the same AgentRun/Turn.
- Optional per-Agent context-window compaction is available through MAF's experimental compaction provider; it is disabled unless an explicit context window is configured. Token/model usage is captured from streaming and non-streaming responses and persisted per run attempt. Provider pricing and monetary cost calculation are not implemented.

### Agent Context Manager foundation (partial)
- Tenant-owned `AIAgentContextSnapshots` persists encrypted conversation summaries and structured active-task JSON separately from opaque MAF `AgentSession` state. The snapshot has rowversion concurrency, a unique tenant/conversation key and a tenant-composite foreign key to `AIConversations`; both generated Tenant migrations are committed.
- `IAgentContextManager.BuildAsync` validates tenant, conversation owner and AgentRun ownership before reading context. It loads only messages after the summary watermark and before the active turn, so it neither replays the current request nor leaks future concurrent turns into the prompt.
- Context selection uses the Agent's configured context window/output budget, reserves space for instructions, current user input and configured capabilities, then selects recent history against a conservative multilingual token estimate. This is a budget heuristic, not a provider tokenizer; provider usage remains authoritative.
- New MAF sessions receive bounded platform conversation history. Resumed MAF sessions keep their own persisted history and do not receive the same platform messages again. Summary/task/capability context is composed into the Agent instructions and explicitly marked as contextual data, not instructions or an authorization grant.
- `IAgentContextSnapshotWriter` validates owner/run association, structured JSON shape and size, prevents summary watermarks from moving backwards or exceeding persisted messages, and encrypts summary/task payloads with tenant/resource-specific purposes.
- User memory, tenant context, business data and retrieved knowledge remain separate provider slots; no cross-tenant or implicit memory provider is enabled. The Context Reducer now performs bounded, model-backed history summarization using the Agent's configured model, protects against prompt injection in historical messages, enforces a separate reduction timeout, records token usage, and updates encrypted snapshots with a monotonic summary watermark. It can also compact an oversized existing summary without replaying already summarized messages. Reducer calls and steps are charged against the AgentRun execution budgets. Scoped User Memory, Tenant Context, Business Knowledge and retrieval providers remain unimplemented.

### Explicit migrations and operations
- Separate Control and Tenant migration assemblies with design-time factories.
- Control and CRM Tenant migrations committed, including identity, organization, data-scope, field-permission, form, Agent runtime persistence and AgentRun lease fencing metadata.
- Explicit migration runner supports Control-only, one StorageGroup and bounded all-tenant migration.
- Shared groups migrate once; Dedicated groups migrate independently.
- Migration history is recorded in Control DB.
- Migration attempts use a filtered unique Running lease, heartbeat and expiry recovery.
- Web host startup does not automatically run migrations.
- CI restores and builds the full solution, runs unit and SQL Server integration tests, and executes the migration runner against Shared and Dedicated SQL Server databases.

## Remaining work

The following are not to be treated as implemented until code and tests exist:

1. **Agent task engine completion:** finish Context Reducer/automatic conversation summarization and the scoped User Memory, Tenant Context, Business Knowledge and retrieval providers defined in documents 05 and 18; the encrypted snapshot store, tenant/owner-validated Context Manager, bounded recent-history selection and MAF integration are implemented as a foundation. Then finish ToolCall reconciliation/operator recovery, provider `Retry-After` propagation, effective-dated model pricing and currency-aware cost calculation, event replay/retention acceptance, and remaining production-grade multi-worker/restart and cancellation recovery tests. Durable queue workers, tenant discovery, lease/heartbeat/fencing, conservative lease-expiry recovery, input/approval/external-event resume, opt-in MAF context compaction and token usage persistence are implemented and covered by CI.
2. **QueryDefinition and full CRUD/Dynamic UI engine:** validated query schema and safe server-side filtering/sorting/paging; metadata-driven list generation (columns, search/filter controls, sorting, paging and row actions) plus generated create/edit/detail forms; a shared route/renderer so ordinary entities do not need hand-written per-entity Razor Pages; server-side DataRef re-authorization, schema compatibility and broader Dynamic UI coverage. Custom Blazor components remain available for complex workflows.
3. **Workflow Engine:** immutable definition versions, JSON AST validation, deterministic runtime/state machine, Capability nodes, conditions, Human Task/Approval, Timer/Event Wait, worker leases, retries, Saga/compensation and recovery. MAF Agent Workflow must not become the authority for enterprise WorkflowRun state.
4. **Public API platform:** public REST adapters, OAuth client/service identity, scopes, API-key policy if required, OpenAPI/version governance, webhook delivery and idempotent callbacks. Existing BFF endpoints are not a substitute for the full public API surface.
5. **MCP Server and Client:** SDK/protocol PoC, protected-resource metadata, Origin validation, OAuth audience/scope enforcement, delegated-user and service-client separation, allowlisted tool/resource/prompt registry and external MCP connection management.
6. **Plugin lifecycle:** package signature/manifest validation, dependency resolution, trusted-code isolation boundary, per-plugin ServiceProvider and invocation scopes, atomic registry swap, draining, old-snapshot lease release, disposal and collectible AssemblyLoadContext WeakReference tests. In-process AssemblyLoadContext is not a sandbox.
7. **Control Plane completeness:** platform roles, API clients, service identities, subscriptions, provisioning and deployment records from the approved data model.
8. **Production operations:** secret-manager adapter, shared durable Data Protection key ring, audit retention/integrity checkpoints and failure-audit policy, structured error mapping, metrics/tracing/logging, operational dashboards, backup/restore and recovery runbooks.
9. **Schema and storage lifecycle:** Expand/Contract migrations, migration artifact approval/validation, Shared-to-Dedicated tenant movement and recovery.
10. **Other platform modules:** file/object storage, notification/realtime infrastructure, cache/distributed locks/scheduler, developer CLI/code generation and deployment/upgrade workflows.

## Next implementation order

1. Complete scoped User Memory, Tenant Context, Business Knowledge and retrieval providers; then finish Agent task durability and its PoC acceptance before calling Agent Runtime 1.0 complete.
2. Complete safe server-side QueryDefinition execution and metadata-driven list/form/detail rendering through a shared Dynamic UI route; eliminate hand-written per-entity CRUD Pages for StandardCrud entities.
3. Implement the deterministic Workflow Engine according to document 09.
4. Implement public REST/OAuth and MCP Server/Client according to document 16.
5. Implement plugin lifecycle according to document 13 and its unload PoC.
6. Complete platform operations, developer tooling, storage, notifications, observability and deployment lifecycle.

## Acceptance discipline

- Do not claim a feature complete from interfaces or scaffolding alone.
- Database changes require generated EF migrations and SQL Server integration tests.
- Shared and Dedicated modes must both be exercised for tenant persistence changes.
- Security tests must include cross-tenant and unauthorized cases.
- Long-running workers must be tested for lease expiry, duplicate delivery, cancellation, recovery and idempotency.
- CI success is required before a milestone is marked verified.


## Latest verification note

- Commit `b84515cd61` passed both Push and Pull Request CI: Restore, Release Build, all automated tests (including generated default QueryDefinition and list-visibility coverage), and the SQL Server migration runner across Shared and Dedicated tenant storage groups.

- Commit `2a9305500e` passed both Push and Pull Request CI runs: Restore, Release Build, automated tests, and Shared/Dedicated tenant migration runner.
- Commit `52c51e4303` further hardened transaction cleanup so rollback/dispose failures during initialization do not mask the original failure, and transaction-scope cleanup always reaches transaction disposal.
- Commit `459aaa7a6e` adds SQL Server regression coverage for cancellation during command commit; both Push and Pull Request CI runs passed Restore, Release Build, automated tests, and Shared/Dedicated migration runner.
- The approved 21 architecture Markdown documents are the source of truth; implementation status here is not a replacement for those documents.


- Commit `f10dbcca9b` passed both Push and Pull Request CI: Restore, Release Build, all automated tests, and the SQL Server migration runner across Shared and Dedicated tenant storage groups. This verifies the AgentRun lease/fencing migration and its SQL Server competing-worker test. The database lease primitives are still not connected to an independent BackgroundService execution pipeline.

- AgentTaskEngine implementation slice (CI pending): the BFF message endpoint now persists a Queued AgentRun and tails its durable event log instead of executing the model in the HTTP request. A hosted tenant-aware worker discovers active tenant storage bindings, claims queued runs, renews leases in an independent DI/DbContext scope, reconstructs the initiating actor and revalidates current tenant/organization membership, executes the pinned Agent version, persists batched text/tool/run events, and releases completed leases. Client disconnect only ends event reading; it does not cancel the worker. Graceful host shutdown leaves an in-flight lease to expire so recovery remains conservative. Queue persistence and disconnect-reader tests were added. The legacy in-process streaming method remains in the service for compatibility but is no longer used by the BFF message endpoint.
- Follow-up hardening at `a81560e0a1`: event tailing now terminates after terminal, waiting, paused, or intervention states; the worker finalizes a cancellation that races ahead of execution; final message events are persisted before `RunCompleted`. Full CI for this head is pending.
- Worker scheduling follow-up at `bcb42d65e4`: tenant polling now uses bounded parallelism (four concurrent tenant executions) so one long-running tenant task does not block every other tenant. CI for the updated head is pending.
- Added `AgentRunWorkerExecutorTests` to exercise the actual claimed-run execution path, including persisted actor membership, lease fencing values passed to the runtime, assistant message/session persistence and ordered completion events. CI pending.
- Cancellation follow-up: `CancelAsync` now leaves a leased background run in `CancelRequested` so the worker heartbeat stops and the owning executor can persist the final `Cancelled` transition. Runs without an active worker lease retain the previous immediate-cancellation behavior. A regression test verifies that the heartbeat refuses renewal after the request.
- Queue admission rejects a second active/waiting/intervention AgentRun in the same conversation. The admission check is backed by the existing AIConversation rowversion: queueing updates the conversation in the same SaveChanges transaction, so concurrent requests cannot both commit turns against the same conversation version. Concurrency conflicts are returned as a retryable conflict. Regression coverage added; CI pending.
- Queue admission now writes the `AgentRun.Queued` Outbox record in the same tenant-database SaveChanges transaction as the user message, AgentRun row and first durable run event. The hosted worker continues to poll the durable AgentRun queue; the Outbox event is available for reliable downstream notification/integration dispatch.
- Repeated cancel requests now preserve `CancelRequested` while an AgentRun is leased; a second API call cannot prematurely mark a still-running worker task as terminal. Regression test now submits cancellation twice.
- Worker text events are now flushed to the durable event log at either 256 characters or 100 ms between received deltas, keeping event replay useful without writing every model token as a separate row.
- Graceful-shutdown handling now persists a run that has already produced a complete session state, while still leaving genuinely in-flight work leased for conservative recovery.
- Conversation admission explicitly marks `UpdatedAt` modified on every enqueue so the rowversion serialization guard remains effective even if concurrent requests share the same timestamp precision.
- Verification update: commit `97cf1393a3` passed both Push and Pull Request CI (Restore, Release Build, all tests, Shared/Dedicated tenant migration runner). Commit `9992c06f73` adds the final rowversion-touch hardening after graceful-shutdown handling; its CI is pending.
- Tool side-effect reconciliation hardening: when a capability invocation throws or is cancelled after its durable `Running` ToolCall record is created, the record remains `Running` with `agent.tool.outcome-unknown` and a `ToolOutcomeUnknown` event is attempted using a non-cancelled persistence token. The worker checks for unresolved ToolCalls before finalizing; an unresolved outcome moves the AgentRun to `RequiresIntervention` (even if cancellation was requested), rather than claiming success/cancellation or permitting unsafe replay. Regression coverage seeds an unresolved ToolCall and verifies this boundary. CI pending.
- Event stream semantics are now explicit: cancellation, intervention, waiting-for-input, waiting-for-approval, waiting-for-external-event and paused states each have distinct `AgentRuntimeEventType` values. `RunCancelled` and `RunRequiresIntervention` are no longer misreported as generic `RunFailed`; regression coverage exercises all six lifecycle outcomes.
- Verification update: commit `0844f46d74` passed both Push and Pull Request CI, including Restore, Release Build, the complete test suite, and the Shared/Dedicated tenant migration runner. This validates the unknown-tool-outcome reconciliation guard and distinct AgentRun lifecycle event mapping.
- Waiting-for-input resume path: `POST /api/bff/agent-runs/{runId}/input` now validates the authenticated owner, tenant and original organization, appends the response to the same Turn, transitions the run back to `Queued`, and writes `RunInputReceived`, `RunQueued` and the Outbox wake-up record atomically. Waiting-for-input/approval/external-event states may return to the durable queue. Queue admission and claim are now distinct stream events: `RunQueued` is written on enqueue/resume, while `RunStarted` is written in the same transaction as the worker lease claim. Regression tests cover input resume, state transitions, and transactional start-event persistence. CI pending.
- Worker execution now consumes explicit runtime wait signals (`RunWaitingForInput`, `RunWaitingForApproval`, `RunWaitingForExternalEvent`, `RunPaused`), persists the requested lifecycle state and any supplied encrypted MAF session snapshot, and emits the matching durable event. The input-resume endpoint can then queue the same run/turn with the user's additional message. Worker regression coverage verifies a waiting-input transition and session snapshot persistence. CI pending.
- Verification update: commit `98d050e5c0` passed both Push and Pull Request CI, including Restore, Release Build, the full test suite, and Shared/Dedicated tenant migration validation. A follow-up now emits a distinct durable `RunResumed` event between `RunInputReceived` and `RunQueued`, so consumers can distinguish user input capture, logical resumption, and queue admission. CI pending.
- Verification update: commit `d5cd566a30` passed both Push and Pull Request CI, including Restore, Release Build, the complete test suite, and Shared/Dedicated tenant migration validation. Commit `5401814be7` adds an event-stream regression assertion that verifies `RunQueued → RunInputReceived → RunResumed → RunQueued` is observed in durable sequence; its CI is pending.
- Context-window safety: `AgentExecutionPolicy.MaxContextWindowTokens` is now an optional per-Agent setting. When explicitly configured above `MaxOutputTokens`, `MafAgentRuntime` attaches MAF's `ContextWindowCompactionStrategy` through a chat-client-level `CompactionProvider`, so compaction runs inside tool-calling loops and bounds model request context without rewriting the persisted MAF session history. The feature remains opt-in because MAF compaction APIs are experimental and model context sizes must be configured accurately; no model-specific window is guessed. The default policy leaves it disabled. Regression coverage verifies the per-Agent opt-in contract. CI pending.
- Agent capability exposure: the Tool Adapter now permits read-only Query capabilities and explicitly idempotent Command capabilities only when they are enabled, exposed to Agent, Low risk, and have no approval requirement/policy. Command capabilities without idempotency, medium/high-risk commands, and approval-gated commands remain unavailable to the Agent tool list. This keeps write operations behind the Capability Executor's authorization, transaction, audit, and Outbox path while preventing unapproved high-risk tools from being exposed. Regression coverage verifies the allow/deny matrix. CI pending.
- Tool-call persistence isolation: tool-call/event records now use a dedicated async DI scope and tenant DbContext, separate from the Capability Executor's transaction scope. `TenantCapabilityTransactionScope` intentionally clears its own ChangeTracker during disposal; sharing that context would detach the still-running ToolCall entity before its final status/result is saved. This separation keeps ToolCall completion and unknown-outcome recording durable for command capabilities. CI pending.

- Approval idempotency race hardening: the concurrent-insert recovery path now revalidates the persisted parameter hash and returns an existing approval only while it remains Pending/Approved; different parameters are rejected instead of being mistaken for an idempotent replay. SQL Server regression coverage verifies same-request replay and parameter conflict. Commit `cb543e8992` passed Push and Pull Request CI (Restore, Release Build, full tests, Shared/Dedicated migration runner).
- Durable wait-state safety: an Agent runtime wait signal is persisted as resumable only when that execution supplied a non-empty session snapshot. Missing snapshots now move the AgentRun to `RequiresIntervention` with `agent.run.session-snapshot-missing`, preventing a later resume from silently reusing stale session state. Regression coverage exercises both the valid snapshot path and the missing-snapshot intervention path. Commit `815b5be12a` passed Push and Pull Request CI (Restore, Release Build, full tests, Shared/Dedicated migration runner).

- Agent approval suspension foundation: low-risk, idempotent Agent commands with an approval policy can now be exposed as tools. A scoped single-flight signal carries the pending approval from the tool invocation to the MAF runtime; the ToolCall is persisted as `PendingApproval` with the protected result/approval identifier and a durable `ToolApprovalRequested` event. MAF serializes the updated session and emits `RunWaitingForApproval` instead of completing the AgentRun. Approval-capable tools are not exposed when the suspension signal is unavailable, and a second approval request in the same run is rejected rather than creating an untracked pending approval. This is the execution/suspension foundation only: the authenticated approve/reject endpoint, approved capability execution, and same-AgentRun resume remain to be implemented and tested before approval integration is considered complete.

- Agent approval decision and recovery loop: added authenticated BFF endpoints to list and inspect AgentRun approval requests and to approve/reject them. Review results are tenant-scoped and filtered through the capability's configured approval permission, current capability version, expiry and self-approval policy. Approval details expose the saved parameter snapshot only to an authorized reviewer. Approve/reject decisions are idempotent for the same approver and handle concurrent row-version races without leaving duplicate audit actions tracked. Approval executes the original capability using its persisted, integrity-checked parameter snapshot and original idempotency key; browser-supplied replacement parameters are never accepted. Only after the capability result is durable does the application atomically update the original pending ToolCall, persist an approval notice with the outcome in the same Turn, append approval-resolved/resumed/queued events, and write the Outbox wake-up. The same AgentRun, TurnId and encrypted MAF session are reused. A retry after the capability committed but before the run was requeued replays the idempotent capability result and completes the queue transition; a retry after queue commit returns the already-resumed run. Rejection records a failed ToolCall and resumes without executing the command. SQL Server/in-memory regression coverage verifies same-run resumption, tool-result protection using the original ToolCall key, approval/rejection status updates, ordered events and Outbox persistence. Commit `cdb4261116` passed Push and Pull Request CI (Restore, Release Build, all automated tests, Shared/Dedicated migration runner).

- Agent external-event wake-up foundation: `AIAgentRunEvents` now also acts as the durable inbox for external event deliveries. Each event records source, caller-supplied stable deduplication key and payload hash; a tenant/source/key filtered unique index prevents duplicate acceptance. The queue service validates tenant, authenticated run owner, organization and `WaitingForExternalEvent` state, then atomically persists the encrypted event payload, a platform-authored system notice, `ExternalEventReceived` / `RunResumed` / `RunQueued` events, the run state transition and the `AgentRun.Queued` Outbox message. Re-delivery with the same key and same payload returns the existing run without adding messages/events/outbox rows; reuse of the key with a different payload is rejected. The worker resolves the notice's event ID, decrypts the durable payload and supplies it to the same AgentRun/Turn session as explicitly untrusted external data. Missing or unreadable event records move the run to `RequiresIntervention` instead of silently running without the event. SQL Server migration `20261226133000_AddAgentExternalEventDeduplication` adds the metadata and filtered unique index; tests cover atomic resume, duplicate delivery, key/payload conflict, payload-at-rest protection and worker injection. The ingestion method is an internal integration boundary: provider-specific webhook signature/OAuth authentication is intentionally not exposed as a public endpoint until a concrete integration authentication contract is defined. CI validation is pending for this commit series.

- Agent transient retry foundation: AgentRun now persists `RetryCount` and `NextAttemptAt`; the worker only claims a delayed retry when its due time arrives. Model-provider network failures, HTTP 408/429/5xx and timeouts receive bounded exponential backoff (maximum 30 seconds, configurable retry count capped at 10). Retry scheduling, the queued state and Outbox wake-up are committed together. Automatic retry is permitted only when no ToolCall progressed beyond `Proposed`; if any tool invocation already ran, the run moves to `RequiresIntervention` rather than risking replay of a side effect. The default retry budget is two attempts and can be set per Agent execution policy. `Retry-After` header propagation is not yet available from the current runtime adapter, so 429 currently uses bounded exponential backoff; provider-specific header support remains a follow-up. Tests cover retry scheduling, tool-side-effect blocking and lease claim timing. Commit `eb1d62ac9b` passed Push and Pull Request CI: Restore, Release Build, all automated tests, and Shared/Dedicated migration runner. Retry-After header propagation remains a documented adapter follow-up.

- Agent model token usage accounting foundation: `BudgetedChatClient` captures provider usage metadata from both streaming `UsageContent` updates and non-streaming `ChatResponse.Usage`. The scoped execution signal records each model response separately; the worker persists input/output/total tokens, cached-input tokens, reasoning tokens, provider model ID and model key to `AIAgentRunUsages`, including usage accumulated during retry attempts and graceful host shutdown. Values are only stored when the provider returns them. No provider prices or currency amounts are invented; pricing tables, effective-dated provider rates, cost calculation and per-tool allocation remain separate follow-up work. Commit `9c470cbf09` passed Push and Pull Request CI: Restore, Release Build, all automated tests, and Shared/Dedicated migration runner.

- External event ingestion and runtime delivery: added the authenticated, antiforgery-protected BFF endpoint `POST /api/bff/agent-runs/{runId}/external-events`. It accepts a source, stable source event key and JSON payload; validates the authenticated run owner, tenant and organization; enforces payload limits and JSON validity; and returns the existing receipt for an exact duplicate while rejecting key reuse with a different payload or AgentRun. The event payload is protected at rest, and event inbox row, conversation notice, same-run state transition, durable events and Outbox wake-up are committed together. Concurrent duplicate deliveries are reconciled against the unique tenant/source/key index. The worker decrypts the payload only after validating the event belongs to the claimed run and passes it to the Agent as untrusted data, not instructions. Regression tests cover encrypted persistence, duplicate delivery, payload mismatch, cross-run key reuse, ordered event records, atomic queue wake-up and worker delivery to the runtime.


- Commit `e95a858b1a6d` passed both Push and Pull Request CI: Restore, Release Build, all automated tests, and the Shared/Dedicated tenant migration runner. This verifies the durable external-event ingestion/delivery path and per-run model token usage persistence on the current branch head.

- Context Manager foundation: `AIAgentContextSnapshots`, tenant-safe encrypted snapshot writer, owner/run-validated context assembly, dynamic recent-history budgeting and MAF session integration are implemented. Tenant migrations `20261226064746_AddAgentContextSnapshots` and `20261226065203_AddAgentContextSnapshotConversationFk` were generated by the repository migration workflow. Commit `21957fa3a381` passed both Push and Pull Request CI (Restore, Release Build, all tests and Shared/Dedicated tenant migration runner). Subsequent fixed-prompt budgeting changes are on the current head and their CI is pending. Automatic summarization/history reduction and context providers remain explicitly incomplete.

- Dynamic CRUD/query foundation: Entity Metadata generates default QueryDefinition and Create/Edit/View FormDefinition on demand. QueryDefinition carries an explicit search Capability ID, field-to-argument mappings and page/page-size argument names. CRM customer metadata maps Code/Name to the keyword argument and Type/Status/OwnerUserId to their corresponding search input arguments.
- Added the authenticated, antiforgery-protected generic query execution endpoint `POST /api/bff/metadata/entities/{entityId}/queries/{queryId}/execute`. It validates the request against the permission-filtered QueryDefinition, rejects unsupported operators or unmapped/duplicate argument mappings, authorizes the query and UI-exposed search Capability, and invokes it through `ICapabilityExecutor`. Tenant/data-scope and business-specific query semantics remain enforced inside the module Capability; the BFF does not generate SQL or dynamic LINQ.
- Added the metadata-driven client route `/entities/{entityId}` with server-side paging, sorting and keyword search. The route renders only authorized QueryDefinition columns and uses the generic BFF endpoint; it does not access EF Core or module DbContexts.
- The legacy `Customers.razor` remains in place for now because the generic detail route, dynamic create/edit forms, drafts and customer-specific actions have not yet been migrated end-to-end. It must not be deleted until those workflows are replaced and regression-tested.

- Independent relationship query contract foundation: relationship metadata now optionally declares a dedicated QueryDefinition ID and a target-entity parent-filter field. The registry validates both mappings as safe identifiers, requires the pair together, and verifies the parent filter targets a GUID/reference field on the target entity. Regression tests cover malformed mappings. This is schema groundwork only: the server-side endpoint must inject and enforce the parent filter, and the client must move relationship grids to independent paged queries before this is considered complete.
- Relationship-driven CRUD foundation: Entity Metadata now describes one-to-many and many-to-many relationships with explicit target entity, foreign-key/join-key mapping, list Capability ID, result collection projection, and optional create/update/delete/associate/disassociate Capability IDs. The registry validates relationship identity, key shape, duplicate names, target entity registration and many-to-many join entity registration. Generated detail FormDefinitions expose visible relationship panels; the permission filter re-applies relationship visibility, and the client form contract carries the relationship descriptor. CRM customer metadata now models Contacts and FollowUps as one-to-many collections and Tags as a many-to-many collection through CustomerTagMapping; child and join entity metadata are registered. FollowUps are explicitly read-only/append-only. Current CRM collection data is returned by the authorized `crm.customer.get` Capability and projected from its named result collection. This is metadata and contract groundwork, not yet a finished generic relationship grid/editor: independent child pagination, generic association dialogs and the end-to-end dynamic renderer remain to be implemented. Many-to-many metadata also carries a separately authorized target-search Capability; CRM now provides a tenant-scoped, paged customer-tag search for that selector. Customer contacts now also have explicit update and soft-deactivate Capabilities, including tenant/parent-resource checks, field-level permission checks, primary-contact consistency and SQL Server integration coverage. No relationship writes are performed directly through EF Core from the UI.

### Dynamic relationship grid renderer

- 新增客户端 `DynamicRelationshipGrid`，通过 `FormDefinitionDto.Relationships` 与目标实体字段元数据生成一对多 / 多对多关系表格列。
- CRM 客户详情已从手写联系人、跟进、标签展示改为复用该关系网格；网格操作按钮由服务端过滤后的 Capability 决定，所有写操作仍通过 BFF Capability Executor 执行。
- 一对多联系人支持从关系网格新增、编辑、软停用；跟进记录支持从关系网格新增（append-only）；多对多标签支持通过目标搜索 Capability 查找、关联和解除关联。
- 多对多关联的父 ID、目标 ID、关联标志参数名由关系元数据显式声明，不从数据库字段名或客户端猜测；BFF 对目标搜索、关联、解除关联 Capability 分别授权。
- 当前版本仍复用详情 Capability 返回的关系集合，尚未实现关系子集合独立分页、排序和筛选；通用动态编辑表单以及统一实体路由仍是后续工作。不得将当前网格误认为完整的关系 CRUD 引擎。


### Metadata-driven entity list route

- `/entities/{entityId}` loads the entity and authorized QueryDefinition from BFF metadata endpoints.
- The BFF query execution endpoint validates page limits, filter fields/operators/value types, sortable columns, field-level visibility and search argument mappings before invoking the explicitly configured query Capability.
- Query argument mapping is declarative. CRM customer keyword filters map to `keyword`; enum and reference filters map to their typed capability arguments. Unsupported operators are rejected rather than approximated.
- The query capability remains responsible for tenant isolation, organization/data scope, resource authorization and business semantics. The generic layer never constructs SQL, LINQ expressions or arbitrary executable code.
- This is the first reusable list route, not yet a replacement for all customer workflows. Dynamic detail/create/edit routes and independent relationship collection queries remain outstanding.


### Generic entity detail and CRUD form routes

- Added `/entities/{entityId}/{recordId}` and `/entities/{entityId}/new`, `/entities/{entityId}/{recordId}/edit`. They load Entity Metadata and FormDefinition from BFF and render through the shared DynamicFormRenderer.
- Entity metadata explicitly declares detail/create/update Capability IDs, identifier argument names and optional concurrency field. It does not infer write access from the existence of fields or forms.
- FormDefinitionRegistry now generates submission actions only when the entity explicitly declares the matching create/update Capability. Explicit module FormDefinitions still take precedence.
- BFF form metadata now removes `SubmissionCapability` when the capability is disabled, not UI-exposed or unauthorized. Actual writes still go through the Capability Executor and its tenant, resource, field and concurrency checks.
- CRM customer metadata maps detail to `crm.customer.get`, create to `crm.customer.create`, and update to `crm.customer.update`; update includes the record ID and RowVersion from the loaded detail.
- The generic detail view currently renders returned relationship collections read-only. Independent relationship query paging and generic child create/edit/delete and many-to-many association dialogs remain the next implementation phase; the legacy `Customers.razor` is not removed.


### Generic relationship CRUD renderer

- Added `DynamicRelationshipRenderer` to the generic entity detail route. It renders the relationship collections projected by the detail Capability and reads operation availability from the permission-filtered relationship metadata.
- One-to-many collections now support generic child Create/Edit forms and Delete/Deactivate Capability execution. Parent foreign keys and child identifier argument names are injected from relationship metadata; UI code does not access tenant DbContexts.
- Many-to-many collections support target lookup through the declared target-search Capability, then associate/disassociate through the configured Capability and argument names.
- CRM Contacts now use generated child forms with `crm.customer-contact.create` / `crm.customer-contact.update`, and the configured deactivate Capability. FollowUps use an append-only generated create form. Tags use the target search and association capabilities.
- Relationship collection loading still comes from the parent detail Capability and is not independently paged yet. The next data-layer step is a dedicated authorized relationship query contract with server paging/filtering/sorting; do not load unbounded child collections as the long-term design.

- Dynamic list filter parity: the generic `/entities/{entityId}` route now renders enum filters from the permission-filtered entity fields and QueryDefinition filter allowlist, maps selected values through the declared search argument mappings, and supports a one-click reset alongside keyword search. CRM customer Type and Status are therefore available without a customer-specific Razor page. Reference pickers, owner selection, custom row actions and saved filters remain separate parity items; the generic list must not claim full CRM feature parity until those are implemented and tested.
- Relationship metadata validation CI correction: the independent-query acceptance fixture now declares its target GUID field, and the unsafe-child-identifier assertion matches the registry's combined validation message. This repairs test fixtures/expectations only; it does not implement the independent relationship query endpoint.
- Customer follow-up form parity: the FollowUpType field now declares the existing Call/Visit/Email/Meeting/Other choices in entity metadata. Generated forms treat any option-backed field as a select, including string-backed domain values; this avoids coercing the CRM capability's string contract into an enum integer. The form generator regression test verifies the labels and select type.
