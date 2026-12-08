# CafeOrderingSystem - Phases 1-2 (Domain, Pricing, Persistence, Payments)

Stack: .NET 8+ (target `net8.0` in Directory.Build.props; switch to `net10.0` when you install the .NET 10 SDK), EF Core 8 + SQLite (dev), xUnit.
Phase 1 = pure domain core. Phase 2 = persistence, seed, audit, domain-event dispatch, token/PIN rotation use cases, signed Visa webhook with idempotency.

```
src/Domain        entities, state machines, domain events, role policy, invariants
src/Application   pricing engine, secure token generator, audit-trail mapper, use cases (TableSessionService), ports
src/Infrastructure EF Core DbContext + mappings + indexes, repositories, seed, fake Visa gateway, webhook service
tests/CafeOrdering.Tests                 domain + pricing tests (Phase 1)
tests/CafeOrdering.Infrastructure.Tests  real-SQL tests: schema, seed, full persisted flow, concurrency, webhooks (Phase 2)
docs/             state-machines.md
```

## Create the solution & run the tests
Requires the .NET 10 SDK (`dotnet --version` should print 10.x).

```bash
cd CafeOrderingSystem
dotnet new sln -n CafeOrderingSystem
dotnet sln add src/Domain/CafeOrdering.Domain.csproj src/Application/CafeOrdering.Application.csproj src/Infrastructure/CafeOrdering.Infrastructure.csproj tests/CafeOrdering.Tests/CafeOrdering.Tests.csproj tests/CafeOrdering.Infrastructure.Tests/CafeOrdering.Infrastructure.Tests.csproj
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
