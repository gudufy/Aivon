# Aivon

**AI-Native .NET Application Framework**

Aivon is a modular-monolith framework for building business applications where professional UI, AI agents, workflows and external integrations share one governed business capability layer.

> Build business software for the next era.

## Architecture direction

- .NET 11 and ASP.NET Core.
- Blazor WebAssembly client separated from the ASP.NET Core API host.
- Modular monolith for the first product generation.
- Explicit module dependency graph and startup lifecycle.
- Typed Business Capabilities as the supported business execution boundary.
- Metadata-driven entity, form and UI engines.
- SQL Server Control Database plus tenant business databases.
- Shared and Dedicated tenant storage modes use the same tenant model.
- AI is first-class but optional; traditional application UI remains essential.

## Repository layout

| Path | Responsibility |
|---|---|
| src/Aivon.Abstractions | Cross-module contracts |
| src/Aivon.Runtime | Module registration, initialization and readiness |
| src/Aivon.Capabilities | Capability registry and guarded execution |
| src/Aivon.Metadata | Entity metadata contracts and registry |
| src/Aivon.ControlPlane | Tenant resolution, storage routing, RBAC and persistence contracts |
| src/Aivon.Migrations.Control | Control Database EF Core migrations |
| src/Aivon.Migrations.Tenant | Tenant Database EF Core migrations |
| src/Aivon.Migrations.Runner | Explicit Control / tenant migration worker |
| src/Aivon.Api | ASP.NET Core API host |
| src/Aivon.Client | Blazor WebAssembly client |
| src/Modules/CRM/Aivon.Crm | CRM domain, persistence model, metadata and capabilities |
| tests/Aivon.Tests | Unit and SQL Server integration tests |
| docs/development | Implementation status and acceptance criteria |

## Getting started

Prerequisite: .NET 11 SDK.

```bash
dotnet restore Aivon.sln
dotnet build Aivon.sln --configuration Release
dotnet test Aivon.sln --configuration Release
dotnet run --project src/Aivon.Api
```

Run the client separately:

```bash
dotnet run --project src/Aivon.Client
```

The API currently exposes `/health/live`, `/health/ready` and `/api`.

## Security baseline

- Capability authorization is deny-by-default.
- When Control Plane is configured, capability authorization checks active tenant membership, tenant role assignments, role permissions, permission status and assignment validity.
- Tenant and actor identifiers must come from trusted server-side identity context, never from client capability payloads.
- Tenant-owned entities retain `TenantId`; tenant relationships use composite tenant foreign keys.
- Shared and Dedicated storage bindings are resolved server-side through secret references.
- Production secret-manager integration and full authentication/BFF configuration remain deployment work. The Outbox worker also requires a host-provided durable IOutboxEventPublisher adapter before it is enabled.

## Current implementation status

The repository has working SQL Server Control/Tenant persistence, Shared/Dedicated routing, explicit migrations, a bounded migration runner with leases/heartbeats, tenant RBAC, a CRM vertical slice, and a tenant-local Capability transaction boundary with idempotency, capability and row-level audit records, sensitive-field redaction, Outbox persistence and a leased/retrying Outbox dispatcher.

The current CI suite includes SQL Server integration coverage and runs the migration runner across Shared and Dedicated storage groups. See [Phase 1 implementation status](docs/development/phase-1-foundation.md) for implemented boundaries and remaining work.

This is not yet a complete production application framework: authentication/BFF, resource and data-scope authorization, approval coordination, audit retention/failure-audit policy, Dynamic UI/Form engines, Agent/Workflow/MCP adapters and plugin lifecycle remain to be implemented.
