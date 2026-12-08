# CafeOrderingSystem - Phase 1 (Domain + State Machines + Pricing + Tests)

Stack: .NET 10 (LTS), C#, xUnit. No database or web server yet - Phase 1 is the pure, fully tested core.

```
src/Domain        entities, state machines, domain events, role policy, invariants
src/Application   pricing engine, secure token generator, audit-trail mapper
tests/            xUnit tests (pricing, session lifecycle/rotation, payment settlement, ...)
docs/             state-machines.md
```

## Create the solution & run the tests
Requires the .NET 10 SDK (`dotnet --version` should print 10.x).

```bash
cd CafeOrderingSystem
dotnet new sln -n CafeOrderingSystem
dotnet sln add src/Domain/CafeOrdering.Domain.csproj src/Application/CafeOrdering.Application.csproj tests/CafeOrdering.Tests/CafeOrdering.Tests.csproj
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
