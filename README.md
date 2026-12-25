# Aivon

**AI-Native .NET Application Framework**

Aivon is a framework for building business applications where professional UI, AI agents, workflows and external integrations share one governed business capability layer.

> Build business software for the next era.

## Architecture direction
- .NET 11 and ASP.NET Core.
- Blazor WebAssembly client, separated from the API host.
- Modular monolith for the first product generation.
- Explicit module dependency graph and startup lifecycle.
- Typed Business Capabilities as the supported business write boundary.
- Metadata-driven UI and forms.
- AI is first-class but optional; traditional application UI remains essential.

## Repository layout
| Path | Responsibility |
|---|---|
| src/Aivon.Abstractions | Cross-module contracts |
| src/Aivon.Runtime | Module registration, initialization and readiness |
| src/Aivon.Capabilities | Capability registry and execution |
| src/Aivon.Metadata | Entity metadata contracts |
| src/Aivon.Api | ASP.NET Core API host |
| src/Aivon.Client | Blazor WebAssembly client |
| docs/development | Implementation plan and acceptance criteria |

## Getting started
Prerequisite: .NET 11 SDK.

```bash
dotnet restore Aivon.sln
dotnet build Aivon.sln
dotnet run --project src/Aivon.Api
```

Run the client separately:

```bash
dotnet run --project src/Aivon.Client
```

The API exposes /health/live, /health/ready and /api.

## Security baseline
Capability authorization is deny-by-default. Do not replace the default authorizer with an allow-all implementation in a production host. Tenant and actor identifiers must come from trusted server-side identity context, never from untrusted client payloads.

## Status
The repository is in the foundation/bootstrap phase. See docs/development/phase-1-foundation.md. Features not listed as implemented are design targets, not completed functionality.
