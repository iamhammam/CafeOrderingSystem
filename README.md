# Cafe Ordering System

Backend core and persistence layer for a cafe table-ordering and settlement workflow built with .NET (`net8.0`), EF Core 8, SQLite, and xUnit.

## Current Scope (Phases 1 & 2)

- **Domain (`src/Domain`)**: Core entities (`Table`, `TableSession`, `MenuItem`, `Order`, `OrderItem`, `Invoice`, `ServiceRequest`, `User`, `AuditLog`), state machines, domain events, and role-based permissions (`RolePolicy`).
- **Application (`src/Application`)**: Server-side pricing calculation (`PricingEngine`), 256-bit token generation, audit log mapping, and session/ordering use cases (`TableSessionService`).
- **Infrastructure (`src/Infrastructure`)**: EF Core 8 mappings and indexes, repositories, development seed data, atomic audit persistence, post-commit domain event dispatch, and a webhook processor for card payments.
- **Tests (`tests/CafeOrdering.Tests`, `tests/CafeOrdering.Infrastructure.Tests`)**: Unit tests for domain logic and pricing, plus integration tests against SQLite covering schema constraints, concurrency, full session lifecycles, and webhook handling.
- **Documentation (`docs/state-machines.md`)**: State transition reference for tables, sessions, orders, payments, and service requests.

## Key Architectural Decisions

- **`Table` as Aggregate Root**: Keeps table, active session, and invoice state aligned so invalid transitions are rejected at the domain boundary.
- **Server-Side Pricing & Money Precision**: Item prices are snapshotted at order time, and totals are calculated on the server using `PricingEngine` with JOD (3 decimal places) rounding rules. In persistence, amounts are stored as integer fils and timestamps as UTC ticks for deterministic sorting and aggregation.
- **Concurrency & Session Safety**: Enforces at most one active session per table at the database level alongside concurrency tokens on status columns to prevent double-settlement or race conditions. QR session tokens and PINs rotate when a table session is completed and reset.
- **Transactional Audit & Idempotent Webhooks**: Audit entries are persisted within the same database transaction as state changes, while domain events are dispatched only after commit. Incoming payment webhooks validate HMAC-SHA256 signatures, enforce a 5-minute timestamp window, deduplicate via `ProcessedGatewayEvents`, verify amount and currency against the invoice, and log late payments for closed sessions under `Payment.Orphaned`.

## Getting Started

Requires the .NET 8 SDK (`net8.0`).

```bash
dotnet restore
dotnet build
dotnet test
