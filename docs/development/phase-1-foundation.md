# Phase 1 — Foundation

## Goal
Create a buildable modular-monolith solution and prove runtime and capability contracts before expanding into tenancy, persistence, metadata-driven CRUD and AI.

## Projects
- Aivon.Abstractions: stable contracts shared by modules.
- Aivon.Runtime: module dependency ordering, startup and readiness.
- Aivon.Capabilities: capability registry and guarded execution.
- Aivon.Metadata: entity metadata contracts.
- Aivon.Api: ASP.NET Core API host.
- Aivon.Client: Blazor WebAssembly client.

## Current implementation
- Explicit module registration with dependency ordering.
- Startup fails if a required module fails to initialize.
- Runtime readiness is exposed separately from liveness.
- Capability registration is explicit and typed.
- Authorization defaults to deny; an application must provide a real authorizer before enabling capability execution.
- The client is a separate WASM application. BFF cookie auth and API-origin configuration are not yet implemented.

## Next vertical slice
1. Add SQL Server provider and separate Control/Tenant DbContexts.
2. Implement trusted tenant resolution and tenant database binding.
3. Add a sample CRM module with Customer metadata and query/create capabilities.
4. Add capability validation, audit and idempotency pipeline.
5. Render metadata-driven customer list and forms in the client.
6. Add an AI adapter only after capability execution is tested.

## Acceptance
- dotnet build Aivon.sln -c Release succeeds.
- Module ordering is deterministic; missing dependencies, duplicate IDs and cycles fail fast.
- Startup readiness remains false until all required modules initialize.
- Unknown capabilities and mismatched contracts fail closed.
- A capability cannot execute unless an explicit authorizer grants it.
- API liveness and readiness endpoints return distinct states.

## Deliberate non-goals for this commit
No production authentication, database migration, tenant routing, CRUD generator, Agent, Workflow, MCP, plugin hot reload or production BFF is implemented yet.
