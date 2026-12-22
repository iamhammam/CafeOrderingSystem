# API overview (Phase 3)

Base URL (dev): `http://localhost:5080`. JSON, camelCase, enums as strings. Errors are RFC 7807 problem responses with a stable `code` and a `correlationId`.

## Guest (no account) - header `X-Session-Token: <token from scan>`
| Method | Path | Notes |
|---|---|---|
| GET | `/api/public/menu` | public |
| POST | `/api/public/tables/{code}/scan` | starts a NEW session; 409 `table_not_available` if occupied (rate-limited) |
| POST | `/api/public/tables/{code}/join` `{pin}` | companion joins the running session (rate-limited per client+table) |
| GET | `/api/public/session` | table, orders + live status, service requests, invoice, CliQ details |
| POST | `/api/public/orders` `{lines:[{menuItemId,quantity,notes}]}` | prices are read from the DB, extra fields ignored |
| POST | `/api/public/service-requests` `{type,note}` | CallStaff / Water / Napkins / Other |
| POST | `/api/public/bill` / `/bill/reopen` | server-side invoice; re-open to add more items |
| POST | `/api/public/payment/method` `{method}` | Cash or CliQ (only announces the method) |
| POST | `/api/public/payment/visa` | returns `{reference, checkoutUrl}` |

## Staff - `POST /api/auth/login {username,password}` -> `Authorization: Bearer <jwt>`
| Role | Path |
|---|---|
| Barista, Staff, Manager | `GET /api/kitchen/orders` |
| Barista, Manager | `POST /api/kitchen/orders/{id}/start`, `/ready` |
| Staff, Manager | `GET /api/floor/tables`, `GET /api/floor/service-requests` |
| Staff, Manager | `POST /api/floor/orders/{id}/serve`, `/cancel {reason}`, `/orders/{id}/items/{itemId}/cancel {reason}` |
| Staff, Manager | `POST /api/floor/service-requests/{id}/acknowledge`, `/resolve` |
| Staff, Manager | `POST /api/floor/tables/{id}/confirm-cash`, `/confirm-cliq {reference}`, `/reject-cliq {reason}`, `/cancel-visa-attempt`, `/complete-reset`, `/abandon` |

## Manager
| Role | Path |
|---|---|
| Manager | `GET /api/manager/tables/qr` - every table with its `qrUrl` (`{App__PublicBaseUrl}/t/{tableCode}?pin={CurrentSessionSecret}`; PIN rotates on reset) |

### Manager administration, analytics and audit (all `ManagerOnly`)
| Path | Notes |
|---|---|
| `GET /api/manager/analytics?from&to&staffId&method&paymentStatus&orderStatus` | dates are café-local `yyyy-MM-dd` (default today, max 93 days). Revenue (paid invoices by `PaidAt`), by method/status, per-day, top items, prep / wait / total times, delayed services, staff accountability. `method` + `paymentStatus` filter the money section, `orderStatus` the order/item/timing sections, `staffId` + dates everything |
| `GET /api/manager/audit?from&to&actorId&action&entityType&page&pageSize` | newest first, page size max 100; `GET /api/manager/audit/actions` lists the known actions |
| `GET/POST /api/manager/menu`, `POST /menu/{id}/price`, `POST /menu/{id}/availability` | prices are validated (3 decimals, > 0) and audited |
| `GET/POST /api/manager/tables`, `POST /tables/{id}/assign-staff {staffId\|null}` | a new table gets a fresh unguessable QR slug |
| `GET/POST /api/manager/users`, `POST /users/{id}/role`, `/active`, `/password` | immediate effect on existing tokens; a manager cannot change their own role/activation |

Also: `GET /api/kitchen/menu` and `POST /api/kitchen/menu/{id}/availability` (barista/staff/manager: mark an item out of stock) and `GET /api/floor/tables/{id}` (orders, requests and invoice of a table).

## Payments
* `POST /api/webhooks/visa` - raw body + header `X-Signature: sha256=<hmac>`; 200 Applied/Duplicate/Orphaned, 400 invalid signature/stale, 404 unknown reference, 422 rejected (e.g. amount mismatch).
* `POST /api/dev/visa/simulate {reference, succeeded?, amount?}` - **dev/test only**, plays the gateway.

## Real-time (SignalR) - `/hubs/cafe`
Staff: `?access_token=<jwt>`. Guest: `?sessionToken=<token>`. Anything else is disconnected. The hub is push-only.

| Event | Who receives it |
|---|---|
| `orderPlaced`, `orderUpdated` | kitchen group (barista/staff/manager) |
| `orderReady` | the table's assigned staff member + managers (floor when nobody is assigned) |
| `orderServed` | managers + kitchen (includes `servedByUserId`) |
| `serviceRequested` | assigned staff + floor |
| `billRequested`, `cashPaymentRequested`, `cliqAwaitingVerification`, `paymentFailed` | floor |
| `tablePaid` (`method`, `message` e.g. "Table 6 paid via Visa") | floor + managers |
| `tableStatusChanged`, `tableReset`, `sessionStarted` | floor (+ managers) |
| `orderUpdated`, `invoiceUpdated`, `serviceRequestUpdated`, `sessionEnded` | the guest of that session only |

## Configuration (environment variables, `__` = nesting)
| Variable | Purpose |
|---|---|
| `App__TimeZone` | café time zone (default `Asia/Amman`) used for "today" and daily revenue |
| `App__ServiceDelayThresholdMinutes` | a ready order waiting longer than this counts as a service delay (default 5) |
| `App__PublicBaseUrl` | public address printed inside the table QR codes (**https** in production) |
| `Jwt__Key` | JWT signing key, >= 32 chars (**required**) |
| `Payments__WebhookSecret` | gateway webhook HMAC secret, >= 32 chars (**required**) |
| `ConnectionStrings__Default` | database |
| `Bootstrap__ManagerUsername`, `Bootstrap__ManagerPassword` | first Manager on an empty database (>= 10 chars) |
| `Cors__Origins__0` ... | allowed front-end origins |
| `ForwardedHeaders__KnownProxies__0` ... | reverse-proxy IPs (so rate limits see the real client IP) |
| `CliQ__Alias`, `CliQ__Iban`, `CliQ__AccountName` | transfer details shown to guests |
| `Pricing__TaxRate`, `Pricing__ServiceFeeRate`, ... | invoice maths |
| `RateLimiting__*PerMinute` | limits |
