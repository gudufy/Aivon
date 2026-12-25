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

Modules register entities through ITenantModelContributor. Every ITenantOwnedEntity receives a TenantId global query filter. Inserts are stamped with the current TenantId; updates/deletes carrying another TenantId are rejected.

Tenant business entities with Guid Id implement ITenantIdentifiedEntity. TenantDbContext creates an alternate key on (TenantId, Id) and rewrites tenant-to-tenant relationships to composite (TenantId, ForeignId) -> (TenantId, Id) foreign keys.

Every unique index declared on a tenant-owned entity must place TenantId first. The model fails during initialization when a module declares a tenant unique index without this prefix. This prevents a global unique index from accidentally blocking equal business codes across different tenants and keeps Shared/Dedicated schemas consistent.

Entities requiring optimistic concurrency implement ITenantRowVersionedEntity. TenantDbContext configures RowVersion using EF Core IsRowVersion(), mapping to SQL Server rowversion. API/BFF layers use ETagCodec to expose an opaque strong ETag and require a single strong If-Match token on updates; weak tags, wildcards, and ambiguous lists are rejected.

Global filters and composite constraints are defense in depth, not authorization. Capability authorization and data-scope enforcement remain mandatory.

## Automated tests

Tests verify shared-database query isolation, insert stamping, cross-tenant write rejection, composite tenant foreign keys, rowversion concurrency metadata, tenant unique-index validation, and ETag round trips/rejection rules. The solution includes both ControlPlane and test projects so CI compiles and executes this coverage.

## Operations

Database provisioning, migrations, binding changes, and Shared-to-Dedicated movement are explicit deployment operations. Web-host startup never runs migrations. Production deployments should resolve secret references from a secret manager, not source-controlled settings.

Create a TenantDbContext per business operation and dispose it after use. Do not cache DbContext instances or connection strings in singletons.
