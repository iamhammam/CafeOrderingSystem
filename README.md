# CafeOrderingSystem - Phases 1-5 (Domain, Persistence, Payments, API + SignalR, Guest app, Staff & Manager screens)

Stack: .NET 8+ (target `net8.0` in Directory.Build.props; switch to `net10.0` when you install the .NET 10 SDK), EF Core 8 + SQLite (dev), xUnit.
Phase 1 = pure domain core. Phase 2 = persistence, seed, audit, domain-event dispatch, token/PIN rotation use cases, signed Visa webhook with idempotency.

```
src/Domain        entities, state machines, domain events, role policy, invariants
src/Application   pricing engine, secure token generator, audit-trail mapper, use cases (TableSessionService), ports
src/ClientApp      React + TypeScript + Vite: guest QR app (EN/AR, RTL), staff login, printable table QR sheet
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

## Phase 4: guest web app + QR sheet
Needs Node 20+.
```bash
cd src/ClientApp
npm install
npm test                 # unit tests (cart, money, storage, API client, translations, redirects)
npm run dev              # http://localhost:5173  (proxies /api and /hubs to the API on :5080)
```
In a second terminal run the API (`dotnet run --project src/Api`). In Development it logs `Demo table 1: http://localhost:5173/t/<code>` - open that link on your phone/browser.

* **Guest flow** (`/t/<code>`): scan -> private session -> menu -> cart with notes -> send order -> live status (no polling: SignalR) -> request bill -> pay with Cash / CliQ (shows alias, IBAN, exact amount, reference) / Card. Quick "Call staff / Water / Napkins" buttons. Arabic and English with RTL. A second person at an occupied table joins with the 6-digit PIN. After staff resets the table the guest sees "thank you" and the old session is dead.
* **QR sheet**: sign in at `/staff/login` as `manager` (demo password in Development) -> `/manager/qr` -> **Print all** or download each PNG. QR codes encode the table link with the current join PIN; after staff resets the table the PIN rotates so the old QR URL stops working.
* **Production**: `npm run build:api` builds the app into `src/Api/wwwroot`; the API then serves it on the same origin (no CORS). Set `App__PublicBaseUrl=https://your-domain` before printing QR codes.
* Testing on a phone in your LAN: `npm run dev -- --host`, and set `App__PublicBaseUrl=http://<your-pc-ip>:5173` so the QR links open on the phone.

## Phase 5: barista, waiter/cashier and manager screens
Sign in at `http://localhost:5173/staff/login` (Development password `Demo#2026-Cafe`):

| Login | Lands on | Can do |
|---|---|---|
| `bassam` / `rania` (barista) | **Kitchen** | new -> preparing -> ready board with timers (late orders turn red), instant sound + alert on every new order, "out of stock" switches |
| `sami` / `lina` (staff) | **Floor** | orders ready to serve (their own tables highlighted), guest requests (water / napkins / call staff), live table map; open a table to confirm cash / verify or reject CliQ / cancel a card attempt / cancel an order or item (with reason) / **Complete & reset** / close an empty session; alert "Table 6 paid via Visa" |
| `manager` | **Dashboard** | revenue + per payment method + per day, top sellers, preparation / waiting / total time, service delays, per-staff accountability (prepared, served, payments confirmed, tables handled); filters by date, staff, payment method, invoice status and order status |

The manager also has: **Audit log** (filters + paging), **Menu** (add items, change prices, availability), **Tables** (add tables, assign the staff member who is alerted), **Staff** (create logins, roles, activate/deactivate, reset passwords) and the **QR sheet**. Everything updates live over SignalR, in English or Arabic (RTL).

Notes
* Analytics numbers come from the server (`/api/manager/analytics`); days are grouped in the café's time zone (`App__TimeZone`, default Asia/Amman).
* "Staff accountability" counts what each person actually did (who started/finished preparing, who served, who confirmed the payment) plus the tables they are assigned to. Card payments have no cashier, so they are not credited to anyone.
* Changing a user's role or deactivating them takes effect immediately, even for a token that is still valid.
* Staff tokens stay in `sessionStorage` (cleared when the tab closes).
