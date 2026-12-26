# Control plane persistence

ControlDbContext owns global tenant identity and membership metadata. It does not contain tenant business records.

## Tables

- Tenants: globally unique tenant key, display name, active state.
- Users: stable identity-provider subject and display name. Passwords and credentials are not stored here.
- TenantMemberships: user-to-tenant membership and active state.
- TenantStorageGroups: storage mode, SQL Server provider, and server-side secret reference.
- TenantStorageBindings: one active binding per tenant, including storage group and binding version.

## Resolution

ClaimsTenantResolver requires an authenticated principal with a stable sub or NameIdentifier and a server-issued tenant_id claim. It verifies the user, tenant, membership, active storage binding, and storage group against Control DB. A tenant claim alone grants no access.

## Operations

Migrations remain explicit deployment operations; no migration runs during web-host startup. TenantDbContextFactory resolves the binding for the explicit tenant ID, resolves the SecretReference server-side, and creates a SQL Server TenantDbContext. Shared groups may serve multiple tenants; a Dedicated group is rejected unless exactly one active tenant is bound.
