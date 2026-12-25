# Tenant foundation

This increment establishes contracts and request-scoped context only. It does not claim to implement control-database lookup, EF Core connection routing, or Dedicated database support.

## Trust boundary

- A tenant is resolved on the server from the authenticated principal and trusted control-plane data.
- A client-supplied tenant ID is never authoritative.
- `ITenantContext` is read-only for application services.
- Only the trusted resolution pipeline should receive `ITenantContextAccessor` and call `Set`.
- The context validates that tenant identity and storage binding refer to the same tenant, rejects inactive tenants, and cannot be overwritten within one request scope.

## Storage model

- `TenantDatabaseMode.Shared` and `TenantDatabaseMode.Dedicated` are explicit modes.
- `TenantStorageBinding.DatabaseKey` is a logical key, not a connection string or secret.
- Secret retrieval belongs in a server-side secret/configuration provider.
- `ITenantDatabaseRouter` is a contract. No concrete router is registered yet; unsupported modes must fail closed.

## Next implementation

1. Control-plane persistence for tenant, membership, and storage binding.
2. A trusted `ITenantResolver` implementation based on authenticated identity and membership.
3. Shared database routing with EF Core and tenant query/write enforcement.
4. Dedicated routing only after a real provider, isolation tests, and operational configuration exist.
