# Aivon

**AI-Native .NET Application Framework**

Aivon is a modular-monolith framework for building business applications where professional UI, AI agents, workflows and external integrations share one governed business capability layer.

> Build business software for the next era.

## Architecture direction

- .NET 11 and ASP.NET Core.
- Blazor WebAssembly client separated from the ASP.NET Core API host.
- Modular monolith for the first product generation.
- Explicit module registration, dependency ordering and startup readiness.
- Typed Business Capabilities as the supported business execution boundary.
- Metadata-driven entities and forms, with a precompiled client component registry.
- SQL Server Control Database plus tenant business databases.
- Shared and Dedicated tenant storage modes use the same tenant model.
- AI is first-class but optional; traditional application UI remains essential.

## Repository layout

| Path | Responsibility |
|---|---|
| src/Aivon.Abstractions | Cross-module contracts |
| src/Aivon.Runtime | Module registration, initialization and readiness |
| src/Aivon.Capabilities | Capability registry and guarded execution |
| src/Aivon.Metadata | Entity metadata, form definitions and permission filtering |
| src/Aivon.ControlPlane | Identity, tenancy, storage routing, RBAC and authorization |
| src/Aivon.Migrations.Control | Control Database EF Core migrations |
| src/Aivon.Migrations.Tenant | Tenant Database EF Core migrations |
| src/Aivon.Migrations.Runner | Explicit Control / tenant migration worker |
| src/Aivon.Api | ASP.NET Core API host and same-origin BFF |
| src/Aivon.Client | Blazor WebAssembly client |
| src/Modules/CRM/Aivon.Crm | CRM domain, persistence model, metadata and capabilities |
| src/Modules/Forms/Aivon.Forms | Tenant form drafts and form capabilities |
| src/Modules/Agents/Aivon.Agents | Microsoft Agent Framework adapter and Agent application services |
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

The API exposes `/health/live`, `/health/ready`, authentication endpoints and the same-origin `/api/bff` surface. The Blazor WebAssembly client is served by the API host.

## Security baseline

- Capability authorization is deny-by-default.
- Control Database-backed authorization checks active tenant membership, tenant roles, permission definitions and assignment validity.
- Resource authorization, tenant data scopes and field-level permissions are enforced in the CRM/metadata paths.
- Browser authentication uses ASP.NET Core Identity cookies, session records and antiforgery validation; OIDC Authorization Code + PKCE is configurable.
- Tenant and actor identifiers come from trusted server-side identity context, never from client capability payloads.
- Tenant-owned entities retain `TenantId`; tenant relationships use composite tenant foreign keys.
- Shared and Dedicated storage bindings are resolved server-side through secret references.
- Production secret-manager integration, shared durable Data Protection storage and deployment-specific identity-provider configuration remain deployment responsibilities.

## Current implementation status

The repository has working SQL Server Control/Tenant persistence, Shared/Dedicated routing, explicit migrations, a bounded migration runner with leases/heartbeats, Identity and same-origin BFF foundations, tenant RBAC, organization/resource/data-scope/field authorization, a CRM vertical slice, form definitions and encrypted form drafts, plus a tenant-local Capability transaction boundary with idempotency, capability and row-level audit records, approvals, Outbox persistence and a leased/retrying Outbox dispatcher.

The Agent module is now included in the solution and host module graph. It has a Microsoft Agent Framework adapter, versioned Agent registry, allowlisted low-risk query tools, tenant/owner-scoped conversations, persisted turns and runs, enforced run-state transitions, encrypted session/event payloads, streaming BFF endpoints, run history and cooperative cancellation. This is an Agent runtime foundation, not yet the full durable task engine.

The current CI pipeline restores and builds the complete solution, runs unit and SQL Server integration tests, and executes the migration runner against Shared and Dedicated SQL Server storage groups. See [Phase 1 implementation status](docs/development/phase-1-foundation.md) for the verified boundaries and remaining work.

The framework is not yet feature-complete. Durable Agent queue/worker recovery, context reduction and wait-for-input/approval flows; full QueryDefinition query execution and metadata-driven CRUD; the enterprise Workflow Engine; public REST/OAuth client management; MCP Server/Client; plugin package lifecycle and unload verification; and production operations/observability still require implementation and PoC acceptance.
