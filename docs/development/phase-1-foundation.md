# Foundation implementation status

## Purpose

This file tracks repository implementation against the approved AI Native .NET architecture documents. The architecture documents remain the source of truth; this file records what is actually implemented and what remains.

## Implemented

### Solution and runtime
- .NET 11 solution with Abstractions, Runtime, Capabilities, Metadata, ControlPlane, API, WASM Client, migrations and CRM module projects.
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

### Control Plane and tenancy
- SQL Server ControlDbContext and TenantDbContext.
- Control Database entities for users, tenants, memberships, storage groups and bindings.
- Shared and Dedicated storage modes, with the same TenantDbContext and tenant-owned model.
- Server-side tenant resolution and storage binding validation.
- SecretReference-based connection string resolution (configuration adapter only; production secret manager is still required).
- Tenant query filters, TenantId stamping/validation, composite tenant alternate keys and composite tenant foreign keys.
- SQL Server rowversion mapping for tenant entities.
- Tenant role, permission definition, role-permission and tenant-member-role tables.
- Tenant role creation, permission assignment, membership-checked role assignment and revocation services.

### Explicit migrations
- Separate Control and Tenant migration assemblies with design-time factories.
- Control and CRM Tenant initial migrations committed.
- Explicit migration runner supports Control-only, one StorageGroup and bounded all-tenant migration.
- Shared groups migrate once; Dedicated groups migrate independently.
- Migration history is recorded in Control DB.
- Migration attempts use a filtered unique Running lease, heartbeat and expiry recovery.
- Tenant Outbox dispatcher claims messages with rowversion leases, publishes at least once, retries with exponential backoff, recovers expired leases, and processes tenants with bounded concurrency. A durable publisher adapter is supplied by the host.
- Web host startup does not automatically run migrations.

### CRM vertical slice
- Customer, Contact, FollowUp, Tag and TagMapping domain entities.
- Tenant-safe EF model, unique tenant customer/tag codes, composite tenant relationships and rowversion.
- Customer metadata.
- Customer create, update, disable, owner assignment, search and detail capabilities.
- Contact creation, append-only follow-up, tag creation and tag attach/detach capabilities.
- Owner assignment validates active tenant membership.

### Verification
- SQL Server integration tests cover Control and Tenant migrations, Shared/Dedicated routing, tenant isolation, composite foreign keys, CRM commands, RBAC authorization and migration runner execution.
- CI builds the full solution, runs 53 tests and executes the migration runner against Shared and Dedicated SQL Server databases.

## Remaining work

The following are not to be treated as implemented until code and tests exist:

1. Production authentication configuration, ASP.NET Core Identity/OIDC, API authorization, WASM BFF/cookie flow and antiforgery.
2. Organization model and organization-scoped role assignment validation.
3. Resource-based authorization, Data Scope (Self / Assigned / Organization / OrganizationTree / Tenant) and field-level authorization.
4. Capability pipeline completion: approval coordinator, failed-command audit policy, audit retention and standardized error mapping.
5. API Capability adapter and secure endpoint exposure.
6. Metadata-driven QueryDefinition engine, Standard CRUD generator, Form Engine and Dynamic UI renderer.
7. MAF / MEAI / MCP adapters, Agent session/task runtime and tool discovery.
8. Workflow engine, approval workflows and Saga orchestration.
9. Plugin package validation, dependency resolution, isolation, activation/deactivation and migration lifecycle.
10. Full Control Plane coverage from the approved data model: platform roles, external logins, API clients, service identities, subscriptions, deployment and provisioning records.
11. Production Secret Manager integration, operational recovery procedures and migration approval / artifact validation.
12. Expand/Contract schema evolution and Shared/Dedicated tenant storage migration.
13. Full observability, retention, audit redaction and operational dashboards.

## Next implementation order

1. Finish Capability execution transaction, idempotency, audit and Outbox boundaries.
2. Complete authentication and trusted request context for API and WASM.
3. Add resource authorization and Data Scope, then enforce them in CRM queries and commands.
4. Build the customer list/detail/form vertical slice in the WASM client using the shared Capability and Metadata contracts.
5. Add Dynamic UI and Form Engine.
6. Add Agent, Workflow and MCP adapters only through the existing Capability execution boundary.
7. Add plugin lifecycle and remaining platform operations.

## Acceptance discipline

- Do not claim a feature complete from interfaces or scaffolding alone.
- Database changes require generated EF migrations and SQL Server integration tests.
- Shared and Dedicated modes must both be exercised for tenant persistence changes.
- Security tests must include cross-tenant and unauthorized cases.
- CI success is required before a milestone is marked verified.
