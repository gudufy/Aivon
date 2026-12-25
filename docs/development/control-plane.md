# Control plane persistence

The Control DB owns global tenant identity and membership metadata. It does not contain tenant business records.

## Tables

- `Tenants`: globally unique tenant key, display name, active state.
- `Users`: stable identity-provider subject and display name. Passwords and credentials are not stored here.
- `TenantMemberships`: user-to-tenant membership and active state.
- `TenantStorageBindings`: one logical storage binding per tenant; stores mode, provider, and a secret/configuration key, never a connection string.

## Resolution

`ClaimsTenantResolver` requires an authenticated principal with a stable `sub` or `NameIdentifier` and a server-issued `tenant_id` claim. It then verifies the user, tenant, membership, and storage binding against the Control DB. A tenant claim alone grants no access. Missing, malformed, inactive, or unbound tenants resolve to `null`.

The authentication system must issue `tenant_id` only after validating the user's tenant selection. Do not copy a tenant ID from a request body or query string into this claim.

## Operations

The application host registers the service using `AddAivonControlPlane(connectionString)`. Schema creation and migrations remain explicit deployment operations; no migration is run from web-host startup.

Dedicated database routing is not implemented by this increment. The binding is metadata only until a concrete router and secret provider are added.
