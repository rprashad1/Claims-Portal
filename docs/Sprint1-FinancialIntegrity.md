# Sprint 1 - Financial Integrity

## Sprint objective

Eliminate the double reserve decrement and establish safe, auditable payment issue semantics. Sprint 1 is complete when creating or approving a payment has no accounting impact, and issuing an approved payment creates exactly one atomic ledger posting that increases paid and decreases outstanding reserve once.

This is an implementation plan only. No code, migrations, or database changes are part of this document deliverable.

## Scope

1. Fix reserve double-decrement behavior.
2. Define reserve accounting rules.
3. Define payment status lifecycle.
4. Define the ledger posting operation.
5. Define transaction boundaries.
6. Define rollback behavior.
7. Define idempotency strategy.

Full recovery/salvage/subrogation workflows, month-end production close, authentication/authorization, payment-network integration, and broad UI modernization are follow-on work. Sprint 1 should preserve FNOL and existing nonfinancial Claims workflows.

## Recommended accounting rules

- `Reserves.Amount` is the outstanding reserve balance.
- `Reserves.Available` is payment capacity after approved, unissued commitments (and any other explicitly approved encumbrances); it is not another reserve balance.
- `Pending` requests do not reserve capacity by default. `Approved` requests hold capacity, but that hold changes only an operational availability projection—not the financial ledger, outstanding reserve, paid, or incurred.
- On issue, release the payment's approved commitment, decrease outstanding reserve once by the canonical issue amount, and increase net paid once by the same amount.
- Recommended canonical issue amount is `Payments.Amount`. Before issue, require `CheckAmount` to equal it unless Finance approves and the model explicitly accounts for a difference. Do not choose different amounts implicitly in create and issue paths.
- `NetIncurred = OutstandingReserve + NetPaid - TotalRecoveryCredits`; recovery categories are non-overlapping.
- Finance must approve the reserve-to-paid reclassification and special check/payment amount handling before implementation. If that approval changes the semantics, update acceptance math before coding.

## Payment status lifecycle

Final recommended statuses: `Pending`, `Approved`, `Issued`, `Voided`, `Cancelled`, `Rejected`. `Draft` is not part of the final lifecycle; if existing deployed rows use it, inventory and explicitly map/retain them as legacy rather than silently changing them.

| Current status | Allowed next status | Accounting impact |
|---|---|---|
| `Pending` | `Approved`, `Cancelled`, `Rejected` | None. Creation/status audit only. |
| `Approved` | `Issued`, `Cancelled` | None to paid/outstanding reserve at approval. Approval may encumber available capacity. Cancel releases the commitment. |
| `Issued` | `Voided` only when payment/instrument state permits | Issue creates exactly one ledger event: `PaidAmount = +amount`, `ReserveChangeAmount = -amount`. |
| `Voided` | None | Void creates one compensating event reversing the original paid and reserve movements. New issue requires a new linked payment. |
| `Cancelled` | None | No paid or outstanding reserve impact; release an approval commitment if one exists. |
| `Rejected` | None | No paid or outstanding reserve impact. A new request is a new payment record. |

### Invalid transitions

- `Pending -> Issued` (approval bypass).
- `Pending -> Voided` (not issued).
- `Approved -> Rejected` (use cancellation or reject before approval).
- `Approved -> Voided` (not issued).
- `Issued -> Cancelled` or `Issued -> Rejected` (post-issue reversal must be a permitted void).
- Any transition out of `Voided`, `Cancelled`, or `Rejected`.
- Repeated issue or void that would create a second effect.

The status transition and matching `PaymentAudit` entry must commit with any ledger/projection effects. A transition audit is not itself a financial ledger posting.

## Technical approach

### 1. Remove create-time posting

Payment create validates identity, category, amount, and capacity, then persists `Payments` in `Pending`, its details, and a `PaymentAudit` entry. It does not decrement outstanding reserve or available capacity and does not create a `ReserveHistory` accounting event. Create and details should commit together.

### 2. Reserve commitment at approval

Approval is `Pending -> Approved`. It creates an operational capacity commitment if the recommended availability model is approved. That commitment is not `ReserveChangeAmount` and is not Paid. Cancellation releases the commitment. Multiple approvals must not over-commit available reserve.

### 3. Single issue posting

Use one financial posting operation for `Approved -> Issued`. Within one SQL transaction:

1. Lock/conditionally update the payment only if it remains `Approved`.
2. Resolve and lock the reserve projection by canonical claim/feature/category/currency.
3. Verify the approved commitment, canonical payment amount, and reserve invariants.
4. Decrease `Reserves.Amount` once; release the payment commitment and recompute `Available`.
5. Insert exactly one `ReserveHistory` row of type `PaymentIssued`, with `PaidAmount = +amount`, `ReserveChangeAmount = -amount`, beginning/ending reserve, `ReferenceType = Payment`, `ReferenceId = PaymentId`, effective date, actor, and idempotency key.
6. Update payment status to `Issued` and write the correlated `PaymentAudit`.
7. Commit.

No second reserve-history row is inserted for the same issue. The one ledger row contains both the reserve and paid components.

### 4. Concurrency and idempotency

- Give the issue command a stable idempotency key or derive a deterministic operation key from payment identity and transition.
- Enforce uniqueness for a payment's `PaymentIssued` event. A retry after commit returns the original successful result without another balance change or event.
- Use a conditional status update/row version and atomic reserve update or appropriate SQL locking. Check affected row count; do not rely on an earlier unlocked UI/API read.
- Re-read payment status and ledger reference after a uniqueness conflict. Return success only if the matching issue event and status are consistent; otherwise raise/report an integrity conflict.
- Deadlock/transient retries repeat the entire transaction with the same idempotency key.

### 5. Void and external payment boundary

Void is a compensating posting, never a delete/update of the original issue event. In one transaction, a permitted `Issued -> Voided` action writes `PaymentVoided` with the exact inverse paid/reserve effects, restores projections, updates status, and writes audit. A unique void key prevents multiple reversals.

Do not mark an instrument void if external payment state says funds have settled and not been returned. Record a later recovered amount as a recovery/reimbursement. If an external payment provider is integrated later, do not make an irreversible external call before the accounting transaction commits. Use a durable outbox/idempotent delivery process; a provider failure after DB commit is retried or compensated under an explicit policy, not handled by deleting the committed ledger row.

## Transaction boundaries and rollback

### Payment create

One transaction includes `Payments`, `PaymentDetails`, and `PaymentAudit`. No reserve or financial ledger changes occur. A failure rolls back the payment and its details/audit together.

### Approval/cancellation/rejection

One transaction includes conditional payment status change, `PaymentAudit`, and any availability commitment/release projection. No outstanding reserve, paid, or accounting ledger movement occurs.

### Issue/void/reserve adjustment

One transaction includes status transition (where applicable), reserve projection changes, ledger insertion, payment audit, and idempotency outcome. Either all persist or none persist. A rollback must leave the payment in its prior status, preserve prior reserve balances, and insert no partial ledger/audit event. SQL transaction retries must be safe with the same idempotency key.

After an unknown client timeout, the client must query/retry using the same operation key; it must not create a new payment or posting speculatively.

## Acceptance criteria

1. Creating a pending payment changes neither `Reserves.Amount` nor `Reserves.Available`, creates no financial `ReserveHistory` event, and contributes zero to paid.
2. Approving a payment changes neither outstanding reserve nor paid; if approved commitments are enabled, only availability reflects the hold and it is recorded/released consistently.
3. Issuing an approved payment changes `Payments.Status` once, reduces `Reserves.Amount` once, increases net paid once, and writes exactly one `PaymentIssued` event with the payment reference.
4. The issue event's beginning plus signed reserve change equals ending reserve; the issued paid amount equals the approved canonical accounting amount.
5. Payment issue, reserve projection, ledger, and payment audit are atomic; injected failure at any write leaves all unchanged.
6. Concurrent issue requests and duplicate retries produce one successful issue effect and one issue event.
7. Insufficient reserve, stale payment status, amount mismatch, or failed concurrency checks produce no partial writes and a clear conflict/error.
8. A permitted void adds one compensating event, restores outstanding reserve once, reverses net paid once, and preserves the original issue event.
9. A void after settlement without returned funds is rejected; returned funds are represented as a separate recovery/reimbursement event.
10. Existing duplicate-decrement records are detected and reported; no historical rows are deleted or silently rewritten.
11. FNOL draft/save/conversion and nonfinancial Claims workflow regression tests remain unchanged.

## Test scenarios

| Scenario | Expected result |
|---|---|
| Create pending $250 payment | Payment and audit exist; reserve projections and ledger transaction totals unchanged. |
| Approve $250 payment | Status is Approved; no paid/outstanding-reserve event; approved commitment reduces available capacity once if enabled. |
| Issue approved $250 payment | One issue event has paid `+250`, reserve change `-250`; reserve projection reduced by 250; commitment released; paid increases by 250. |
| Retry issue after successful commit | Same successful result; still one issue event and one reserve reduction. |
| Two simultaneous issue commands | At most one transition/posting; loser receives a conflict or idempotent success tied to the same event. |
| Fail after reserve update but before event insert | Entire transaction rolls back; reserve, payment status, ledger, and audit unchanged. |
| Fail after event insert but before status/audit save | Entire transaction rolls back; no orphan event. |
| Insufficient reserve or mismatch between `Amount`/`CheckAmount` | No writes; actionable validation failure. |
| Cancel approved payment | Commitment released once; no paid or outstanding reserve accounting event. |
| Reject pending payment | Status/audit update only; no reserve/paid impact. |
| Void eligible issued payment | One compensating event reverses paid/reserve values; original event remains. |
| Void payment whose funds settled and were not returned | Void is rejected; no compensating posting; subsequent receipt uses a recovery event. |
| Issue two different approved payments against one reserve concurrently | No overspend; both transactions serialize or one is rejected/retried based on available balance. |
| Legacy payment already decremented on create and issue | Reconciliation identifies it; approved correction plan is required; no silent deletion or automatic assumption. |

## Risks and mitigations

| Risk | Mitigation |
|---|---|
| Deployed schema/history differs from repository scripts and EF mappings. | Catalog and profile each target database before implementation; test against production-like SQL Server. |
| `Reserves.Amount`, `Available`, `Payments.Amount`, and `CheckAmount` have inconsistent historical meaning. | Finance approves canonical definitions; baseline all values; reject ambiguous amounts at issue; report legacy exceptions. |
| Approved commitment updates availability but another endpoint bypasses the rule. | Centralize all reserve/payment mutation through one posting/commitment service; add concurrency and reconciliation tests. |
| Existing `Payment` and `PaymentIssued` rows already represent duplicate decreases. | Inventory affected payments; reconcile balances; use approved linked correction entries/projection rebuild, never delete posted history. |
| Concurrent requests or timeout retries double-post. | Unique event/idempotency key, conditional status update, locking/row version, transaction-wide retries. |
| Void is treated as financial reversal despite funds settling. | Gate void on payment instrument/provider status; use recovery/reimbursement for later returned funds. |
| PaymentDetails/Audit writes remain outside the transaction. | Include them within the same unit of work for create and lifecycle transition; test injected failures. |
| Actor attribution is untrusted/incomplete. | Define actor contract for services; retain current auth/authz exclusion, but avoid treating caller input as verified identity. |
| Adding a production posting workflow expands scope into approval authority controls. | Sprint 1 implements lifecycle integrity only; authority limits and authentication/authorization remain explicitly out of scope. |

## Dependencies and non-goals

Finance approval is required for reserve-to-paid treatment, availability holds, `Payments.Amount` versus `CheckAmount`, and void eligibility. Database schema changes and migrations are future implementation work and must follow the initiative's deployment inventory and migration plan. This sprint does not implement full recovery workflows, month-end close, payment batch/provider integration, authentication/authorization, or changes to FNOL/Claims workflows.
