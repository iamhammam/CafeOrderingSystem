# CafeOrderingSystem - Phases 1-3 (Domain, Persistence, Payments, API + SignalR)

Stack: .NET 8+ (target `net8.0` in Directory.Build.props; switch to `net10.0` when you install the .NET 10 SDK), EF Core 8 + SQLite (dev), xUnit.
Phase 1 = pure domain core. Phase 2 = persistence, seed, audit, domain-event dispatch, token/PIN rotation use cases, signed Visa webhook with idempotency.

```
src/Domain        entities, state machines, domain events, role policy, invariants
src/Application   pricing engine, secure token generator, audit-trail mapper, use cases (TableSessionService), ports
src/Api            ASP.NET Core minimal API: JWT + roles, rate limiting, SignalR hub, security headers, problem details
src/Infrastructure EF Core DbContext + mappings + indexes, repositories, seed, fake Visa gateway, webhook service
tests/CafeOrdering.Tests                 domain + pricing tests (Phase 1)
tests/CafeOrdering.Api.Tests             full HTTP + SignalR tests (auth, roles, guest flow, webhooks, rate limits) (Phase 3)
tests/CafeOrdering.Infrastructure.Tests  real-SQL tests: schema, seed, full persisted flow, concurrency, webhooks (Phase 2)
docs/             state-machines.md
```

## Create the solution & run the tests
Requires the .NET 10 SDK (`dotnet --version` should print 10.x).

```bash
cd CafeOrderingSystem
dotnet new sln -n CafeOrderingSystem
dotnet sln add src/Domain/CafeOrdering.Domain.csproj src/Application/CafeOrdering.Application.csproj src/Infrastructure/CafeOrdering.Infrastructure.csproj src/Api/CafeOrdering.Api.csproj tests/CafeOrdering.Tests/CafeOrdering.Tests.csproj tests/CafeOrdering.Api.Tests/CafeOrdering.Api.Tests.csproj tests/CafeOrdering.Infrastructure.Tests/CafeOrdering.Infrastructure.Tests.csproj
dotnet restore
dotnet build
dotnet test
```

## Key design decisions
* **Table is the aggregate root** - table, session and invoice states cannot drift apart.
* **Prices never come from the client** - order items snapshot the menu price; the invoice is computed by `PricingEngine` from those snapshots.
* **Money** - `decimal`, JOD 3 decimals, each component rounded once (half away from zero); rates are configurable in `PricingOptions` (defaults 16% tax + 10% service - confirm with your accountant).
* **Domain events** - every state change raises an event (used in Phase 2/3 for SignalR and the audit log).
* **Permissions live in the domain** (`RolePolicy`), so no API layer can forget a check.

## Phase 2 design notes
* **Money** is stored as integer fils (1/1000 JOD), **dates** as UTC ticks: exact SUM/ORDER BY on any provider.
* **One live session per table** is enforced by the database (filtered unique index) in addition to the domain.
* **Status columns are concurrency tokens** - two cashiers (or a cashier and a webhook) can never apply the same transition twice.
* **Audit rows are written in the same transaction** as the change; domain events are dispatched only after commit (`IDomainEventDispatcher` - SignalR in Phase 3).
* **Webhooks**: HMAC-SHA256 signature, 5-minute timestamp tolerance, `ProcessedGatewayEvents` primary-key idempotency, amount/currency verified against the server-side invoice, late payments for closed sessions are audited as `Payment.Orphaned`.
* Schema is created with `EnsureCreated` for now. EF migrations are generated in Phase 3 (they need the API project as startup project).
* The demo seed is for development only. Credentials/login are added in Phase 3.

## Phase 3: run the API
```bash
dotnet run --project src/Api          # http://localhost:5080 (Development: demo data + demo logins are created)
```
Demo logins (Development only, password `Demo#2026-Cafe`): `manager`, `sami`, `lina` (staff), `bassam`, `rania` (baristas).
See `docs/api.md` for every endpoint, the real-time events and the configuration variables.

Security in Phase 3: JWT (HS256, role claims, re-checked against the database on every request so deactivation is immediate), PBKDF2 password hashing with lockout, per-IP rate limits (login, scan, PIN join, public, webhook), strict CORS, security headers, correlation ids + JSON structured logs, problem-details errors that never leak internals, webhook HMAC + replay window + idempotency. The app refuses to start in Production with dev secrets, the simulator or demo seeding enabled.

## EF migrations (production database)
```bash
dotnet tool install --global dotnet-ef --version 8.0.11
del src\Api\cafe.db            # (dev database created by EnsureCreated; delete it once before the first migration)
dotnet ef migrations add InitialCreate --project src/Infrastructure --startup-project src/Api --output-dir Persistence/Migrations
```
Startup then applies migrations automatically (`Database:AutoMigrate`). For SQL Server/PostgreSQL switch the provider in `Program.cs` and regenerate the migration.
