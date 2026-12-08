# State machines (source of truth: `src/Domain/Common/Lifecycles.cs`)

Every status change in the domain goes through one of these machines; tests in `StateMachineTests.cs`
assert the exact transition tables.

```mermaid
stateDiagram-v2
    [*] --> Available
    Available --> Occupied: QR scan (new session + token)
    Occupied --> Billing: request bill
    Billing --> Occupied: re-open ordering (no payment in progress)
    Billing --> Closed: payment settled
    Occupied --> Closed: staff abandons empty session
    Closed --> Available: staff "Complete & Reset" (token revoked, secret rotated)
```

```mermaid
stateDiagram-v2
    [*] --> Active
    Active --> PaymentRequested: request bill
    PaymentRequested --> Active: re-open ordering
    PaymentRequested --> Paid: invoice Paid
    Paid --> Expired: staff reset
    Active --> Expired: staff abandons (no billable orders)
```

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Preparing: barista
    Preparing --> Ready: barista
    Ready --> Served: staff (who served is recorded)
    Pending --> Cancelled
    Preparing --> Cancelled
    Ready --> Cancelled
```

```mermaid
stateDiagram-v2
    [*] --> Unpaid
    Unpaid --> PendingVerification: CliQ chosen
    Unpaid --> Paid: Cash confirmed by staff / Visa verified by gateway callback
    Unpaid --> Failed: Visa declined
    PendingVerification --> Paid: staff verifies transfer
    PendingVerification --> Failed: staff rejects transfer
    Failed --> Unpaid: customer retries / switches method
```

## Invariants enforced by `Table` (aggregate root)
| Table | Session | Invoice |
|---|---|---|
| Available | none live | - |
| Occupied | Active | none / unpaid, no method |
| Billing | PaymentRequested | Unpaid / PendingVerification / Failed |
| Closed | Paid | Paid |

* Only `CompleteAndReset` (Staff/Manager) can end a Paid session. There is no customer-facing method that closes or settles anything.
* Cash/CliQ settlement requires `Permission.ConfirmPayments` (Staff/Manager). Visa settles only from a gateway result whose amount + currency equal the server-computed invoice.
* After reset: old session = `Expired` (its token is rejected forever), table secret (join PIN) is rotated, next scan creates a brand-new session with a brand-new token.
