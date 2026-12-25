# Tenant persistence foundation

This increment implements the hybrid tenancy foundation. Shared and Dedicated are both first-phase modes and use the same entity model, TenantDbContext, and SQL Server provider.

## Trust and routing

- Tenant IDs passed to ITenantDbContextFactory must come from a verified TenantContext or trusted persisted Job/Run.
- ControlDbContext owns global users, tenants, memberships, storage groups, and bindings.
- TenantDbContext owns tenant business records only.
- TenantStorageBinding selects a storage group. The group carries Shared/Dedicated mode, SQL Server provider, and a server-side SecretReference.
- SecretReference is resolved through ITenantConnectionStringResolver. It is never returned to a client or accepted from a request.
- Unsupported providers, inactive bindings, invalid modes, missing secrets, and mismatched tenant IDs fail closed.
- A Dedicated storage group is rejected if more than one active tenant is bound to it.

## Tenant data boundary

Tenant-owned entities implement ITenantOwnedEntity. TenantDbContext applies a global TenantId query filter and stamps TenantId on inserts. It rejects updates/deletes for entities carrying another tenant ID. Global filters are defense in depth; Capability authorization and data-scope enforcement remain mandatory.

Business entities must still define tenant-aware unique constraints and composite foreign keys, typically (TenantId, Id). SQL Server concurrency-controlled entities use rowversion and expose opaque ETags at API boundaries.

## Operations

Database provisioning, migration execution, binding changes, and Shared-to-Dedicated data movement are explicit deployment/operations workflows. Web-host startup never runs migrations.

The current configuration resolver reads TenantStorage:Connections:{SecretReference} from server configuration. Production deployments should inject these values from a secret manager. Do not commit real connection strings.

Create a TenantDbContext per business operation and dispose it after use. The factory accepts an explicit tenant ID so background workers do not depend on an HTTP request scope.
