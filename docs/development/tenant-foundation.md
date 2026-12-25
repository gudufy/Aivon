# Tenant persistence foundation

Shared and Dedicated are both first-phase modes and use the same tenant entity model and TenantDbContext. The storage binding selects the database; the business model does not vary by mode.

## Trust and routing

- ITenantDbContextFactory accepts an explicit tenant ID obtained from a verified TenantContext or trusted persisted Job/Run.
- ControlDbContext owns global users, tenants, memberships, storage groups, and bindings. TenantDbContext owns tenant business records only.
- A tenant binding selects a storage group. The group carries Shared/Dedicated mode, SQL Server provider, and a server-side SecretReference.
- SecretReference is resolved server-side and is never returned to a client or accepted from a request.
- Unsupported providers, inactive bindings, invalid modes, missing secrets, and mismatched tenant IDs fail closed.
- Dedicated storage groups are rejected unless exactly one active tenant is bound to the group.

## Tenant model and isolation

Modules register tenant entities through ITenantModelContributor. Every entity implementing ITenantOwnedEntity receives a TenantId global query filter. TenantDbContext stamps TenantId on inserts and rejects updates/deletes carrying another tenant ID. The same context model and filter behavior applies to Shared and Dedicated databases.

Global filters are defense in depth, not authorization. Capability authorization and data-scope enforcement remain mandatory. Business entities must define tenant-aware unique constraints and composite foreign keys, typically (TenantId, Id). SQL Server concurrency-controlled entities use rowversion and expose opaque ETags at API boundaries.

Automated isolation tests use two tenant contexts against one shared database model and verify read filtering, insert stamping, and rejection of foreign-tenant writes.

## Operations

Database provisioning, migrations, binding changes, and Shared-to-Dedicated movement are explicit deployment operations. Web-host startup never runs migrations. Production deployments should resolve secret references from a secret manager, not source-controlled settings.

Create a TenantDbContext per business operation and dispose it after use. Do not cache DbContext instances or connection strings in singletons.
