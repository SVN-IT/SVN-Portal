# SVN-Portal Solution Constitution

## Scope & Project Inventory

This constitution governs all **11 projects** inside `SVN-Portal.sln` (all targeting `.NET 8.0`):

| Project | Type | References |
| :--- | :--- | :--- |
| `SVNShareLib` | Class Library (`Microsoft.NET.Sdk`) | *(none — shared core library)* |
| `PrinterServices` | Class Library / Service (`Microsoft.NET.Sdk`) | `SVNShareLib` |
| `AutoCheckService` | Worker / Console Service (`Microsoft.NET.Sdk`) | `SVNShareLib` |
| `AutomationService` | ASP.NET Core Web (`Microsoft.NET.Sdk.Web`) | `SVNShareLib` |
| `MachineStatusUpdate` | ASP.NET Core Web (`Microsoft.NET.Sdk.Web`) | *(none — standalone)* |
| `Sigma-Authentication-Portal-API` | ASP.NET Core Web API (`Microsoft.NET.Sdk.Web`) | `SVNShareLib` |
| `SVN-Authentication-Portal` | ASP.NET Core Web (`Microsoft.NET.Sdk.Web`) | `SVNShareLib` |
| `Sigma-Dashboard` | ASP.NET Core Web (`Microsoft.NET.Sdk.Web`) | `SVNShareLib` |
| `Sigma-Tools` | ASP.NET Core Web (`Microsoft.NET.Sdk.Web`) | `SVNShareLib` |
| `SVN-Portal` | ASP.NET Core Web (`Microsoft.NET.Sdk.Web`) | `PrinterServices`, `SVNShareLib` |
| `ViidooDBServiceAPI` | ASP.NET Core Web API (`Microsoft.NET.Sdk.Web`) | `SVNShareLib` |

> Note: `Sigma-Toast` is a separate sub-solution (`Sigma-Toast/Toast.sln`) in the same repository folder and is outside the scope of `SVN-Portal.sln`.

## Core Principles

### I. Shared-Library Discipline (`SVNShareLib`)
- `SVNShareLib` is referenced by 9 of the 11 projects. Any breaking change to DTOs, Request/Response models, JWT/Security utilities, or DAL helpers in `SVNShareLib` MUST list every affected consumer project in `plan.md` and verify compilation across the full solution.
- Do not introduce circular project dependencies or duplicate shared DTOs/helpers inside individual web/service projects when they belong in `SVNShareLib`.

### II. Incremental Brownfield Changes
- Preserve existing behavior, routes, API contracts, and Razor views unless the approved `spec.md` explicitly calls for a change.
- Scope every feature spec to the exact project(s) it touches (use naming like `specs/NNN-<project>-<feature>/` for single-project work or `specs/NNN-solution-<feature>/` for cross-project work).

### III. Security, Configuration & Production Safety (NON-NEGOTIABLE)
- Never commit secrets, passwords, API keys, connection strings, or production credentials into `spec.md`, `plan.md`, `tasks.md`, or source files. Use existing configuration mechanisms (`appsettings*.json` / environment variables / secret stores).
- Database schema changes, destructive SQL statements, or changes affecting live ERP/MES/Authentication endpoints MUST be explicitly documented with rollback steps before implementation.

### IV. Compatibility & Verification
- Target framework is **`net8.0`** across all 11 projects in `SVN-Portal.sln`. Do not bump target frameworks or major NuGet package versions as a side effect of an unrelated feature.
- Before closing `/speckit-implement` or `/speckit-converge`, verify that the modified project(s) — and `SVN-Portal.sln` when `SVNShareLib` or `PrinterServices` is modified — build cleanly (`dotnet build`).

### V. Simplicity & Observability
- Follow existing project conventions (Controllers / Services / DAL / Models / Views) rather than introducing new architectural frameworks unnecessarily.
- Keep logging structured and informative for background services (`AutoCheckService`, `AutomationService`, `MachineStatusUpdate`) and external integration APIs (`ViidooDBServiceAPI`, `Sigma-Authentication-Portal-API`).

## Development Workflow

1. Run `/speckit-specify` to define the requirement and target project(s) in `specs/`.
2. Run `/speckit-plan` to design changes and identify cross-project impact (especially for `SVNShareLib` and `PrinterServices`).
3. Run `/speckit-tasks` to break the plan into scoped, verifiable implementation steps.
4. Run `/speckit-implement` to apply edits cleanly.
5. Run `/speckit-converge` to verify build results and reconcile code against `spec.md`.

## Governance

- This constitution applies to all Spec Kit workflows executed inside `SVN-Portal.sln`.
- Amendments require updating this file with rationale and incrementing the version below.
- Do not modify existing CI/CD or publish profiles (`Properties/PublishProfiles/*`) unless explicitly specified in the task.

**Version**: 1.0.0 | **Ratified**: 2026-12-28 | **Last Amended**: 2026-12-28
