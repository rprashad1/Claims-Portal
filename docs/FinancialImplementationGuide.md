# Financial Implementation Guide

## Purpose and scope

This guide translates the Phase 1 financial architecture into an implementation approach, with the highest priority being D6: eliminate the payment reserve double-decrement. It is planning documentation only. It does not change application code, database schema, or migration files.

The initiative extends `ReserveHistory` as the primary Financial Transaction Ledger, keeps `Payments` as the payment instrument/workflow record, and keeps `Reserves` and `SubClaims` as rebuildable operational balance/summary projections. Preserve existing FNOL and Claims workflows. Voice AI, authentication, and authorization remain out of scope.

See [FinancialDefinitions.md](FinancialDefinitions.md) for formulas and business terms, [FinancialModernizationAssessment.md](FinancialModernizationAssessment.md) for repository findings, and [the initiative data model](../specs/001-claims-modernization-financials/data-model.md) for proposed fields.

## 1. Current reserve processing flow

1. Feature setup stores indemnity and expense reserve values on `SubClaims`; code may seed category rows in `Reserves`.
2. Reserve adjustment loads/creates an active reserve by claim, optional `SubClaimId`, and category.
3. The adjustment adds the requested amount to both `Reserves.Amount` and `Reserves.Available`.
4. A `ReserveHistory` row records `Setup`, `Increase`, or `Decrease`, the signed amount, balance-after, reason, actor, and recorded timestamp.
5. For a feature, the corresponding `SubClaims.IndemnityReserve` or `ExpenseReserve` is updated as another copy.

The adjustment route currently wraps its balance/history write in a database transaction, but there is no demonstrated unique-active-reserve constraint or established concurrency rule. `ReserveHistory` does not consistently distinguish effective date from recorded time, available capacity from outstanding reserve, or claim/feature-level scope.

## 2. Current payment processing flow

1. Payment creation validates selected fields, identifies the claim/optional feature/category, checks the reserve and coverage-denial condition, and creates a `Payments` row with status `Pending`.
2. The create path decreases `Reserves.Available` by `dto.Amount` and creates a `ReserveHistory` row with change type `Payment`; payment audit and payment details are persisted across saves.
3. The separate issue path loads the payment, rejects already-issued status, selects `CheckAmount ?? Amount`, checks remaining availability, decreases `Reserves.Available` again, writes `PaymentIssued` history, sets `Payments.Status = Issued`, and writes `PaymentAudit`.
4. The create and issue paths do not use one shared operation that atomically coordinates payment status, ledger, reserve projection, details, and audit.
5. Neither path establishes a single canonical amount between payment amount, check amount, reserve decrement, and recognized paid amount.

The current state therefore has payment lifecycle information but no consistent definition of when paid is recognized or which reserve value the mutable `Available` field represents.

## 3. Current reserve-history processing

The active `ReserveHistory` model contains `ReserveId`, free-text `ChangeType`, `Amount`, `BalanceAfter`, optional `ReferenceId`, `Notes`, `CreatedBy`, and `CreatedOn`. It has no enforced event vocabulary, stable `ReferenceType`, explicit claim/feature dimensions, effective accounting date, paid/recovery components, or accounting period. It requires `ReserveId`, which is not sufficient for a consolidated claim-level month-end snapshot.

The current payment path writes two history rows for one issued payment: a creation-time `Payment` row and an issue-time `PaymentIssued` row. These rows reflect different amounts/sign conventions and both follow a decrease in `Available`. Existing rows must be profiled before backfill; do not assume `Amount` and `BalanceAfter` consistently mean outstanding reserve rather than availability.

## 4. Double-decrement root cause

The reserve reduction is attached to two separate lifecycle operations:

- Payment creation treats a pending request as though it has consumed reserve availability.
- Payment issue performs another reserve reduction when the payment becomes issued.

Those operations are not guarded by a single posting invariant. The create route uses `dto.Amount`; the issue route uses `CheckAmount ?? Amount`, so the second decrement can also differ from the first. There is no single atomic ledger posting and no unique payment-to-issue-event constraint to make a retry safe.

The root fix is semantic and transactional—not a compensating arithmetic adjustment in the UI:

1. Create a pending payment with no accounting reserve or paid movement.
2. Approval may encumber available capacity as an operational commitment, but must not post outstanding reserve or paid accounting.
3. Issue performs exactly one accounting posting: a single `ReserveHistory` event records the positive paid amount and negative outstanding-reserve change (recommended treatment), referencing the payment.
4. In the same database transaction, update the payment status and reserve projections, insert the event once, and write correlated audit details.

## 5. Future-state workflow

### Create

- Validate claim/feature/category and the canonical payment amount.
- Persist `Payments` as `Pending`, its details, and a `PaymentAudit` create entry atomically.
- Check the current available capacity as appropriate, but do not reduce outstanding reserve or `Available` merely because the request exists.
- Do not insert a financial `ReserveHistory` posting for the create action. Lifecycle audit is not an accounting transaction.

### Approve

- Allow only `Pending -> Approved`.
- Approval has no paid or outstanding-reserve ledger effect.
- Recommended capacity behavior: create an operational commitment by reducing/recalculating `Available`, but do not change `Reserves.Amount`. The commitment must be releasable on cancellation and consumed/released atomically on issue.
- Record the status change in `PaymentAudit`. A zero-impact `PaymentApproved` row in `ReserveHistory` is unnecessary and risks polluting accounting flow reports.

### Issue

- Allow only `Approved -> Issued`; a direct `Pending -> Issued` transition is invalid in the recommended lifecycle.
- Determine one canonical issue amount. Recommended: `Payments.Amount` is the accounting amount and `CheckAmount` must match it unless an explicitly modeled, Finance-approved difference exists. Never silently use one amount for reserve validation and another for paid recognition.
- In one SQL transaction, atomically claim the status transition, validate and update the reserve balance/capacity, insert exactly one `PaymentIssued` ledger event, update `Payments`, and write `PaymentAudit`.
- The one ledger row contains `PaidAmount = +issueAmount`, `ReserveChangeAmount = -issueAmount`, beginning and ending outstanding reserve, payment reference, effective date, actor, and recorded time.
- Recompute availability as outstanding reserve less other approved, unissued commitments. Releasing this payment's commitment while reducing outstanding reserve must not create a second reserve decrement.

### Void

- Allow only an issued payment to become `Voided`, subject to instrument/provider state and Finance policy.
- In one transaction, insert one compensating `PaymentVoided` event with the exact opposite paid and reserve movements, link to the original issue, update payment status, restore the reserve/availability projections, and write audit.
- If funds were disbursed and are not returned, do not reverse paid/reserve just to set a status. Record a later receipt as a recovery/reimbursement event under approved policy.
- Reissue is a new payment linked to the voided payment; never reopen or overwrite the old payment.

### Cancel/reject

- Cancel is allowed before issue. Cancelling an approved item releases its availability commitment; no paid or outstanding-reserve ledger posting occurs.
- Reject is allowed from Pending and does not have a paid or outstanding-reserve ledger effect.
- Record these transitions in `PaymentAudit`, not as financial ledger flows.

## 6. Database impact (planned only)

No schema change is made by this documentation task. The future implementation is expected to:

- Extend `ReserveHistory` with canonical `TransactionType`, `ClaimNumber`, nullable `SubClaimId`, effective `TransactionDate`, `BeginningOutstandingReserve`, signed `ReserveChangeAmount`, `PaidAmount`, recovery category amounts, `EndingOutstandingReserve`, typed reference, description, accounting period, currency, idempotency key, and snapshot fields.
- Keep current `ChangeType`, `Amount`, `BalanceAfter`, and `Notes` during compatibility; do not rewrite ambiguous history.
- Make `ReserveId` nullable only after deployed-schema/consumer validation so one claim/feature snapshot is not forced into one reserve category.
- Keep `Reserves.Amount` as outstanding reserve and define `Available` as capacity after approved commitments; enforce one active reserve projection per applicable claim/feature/category/currency and concurrency safety after profiling.
- Keep `Payments` as workflow/instrument data, with a unique payment-to-issue event invariant, canonical amount semantics, and a stable link to `SubClaimId`.
- Ensure `PaymentAudit` can correlate status transitions to payment and ledger event.
- Add constraints/indexes only after checking actual deployed SQL Server schema, legacy rows, duplicate reserves, and orphaned IDs.

`ReserveHistory` should support the required reserve, payment, recovery, reimbursement, subrogation, salvage, and month-end types. Recommended additional accounting type: `ReserveOpeningBalance` for a Finance-approved conversion baseline when source facts support one. Use signed, linked compensating amounts to reverse a correction; add a separate reversal type only if accounting/reporting requires it. Do not model PaymentCreated/Approved/Cancelled/Rejected as financial ledger types; use `PaymentAudit`.

This is a Sprint 1 refinement of the broader event vocabulary in the assessment and data-model proposal: the listed payment lifecycle actions remain auditable, but only accounting-impacting actions belong in the financial ledger. If a later audit requirement calls for lifecycle rows in `ReserveHistory`, they must have zero financial components, be excluded from all financial sums, and must not be confused with the single `PaymentIssued` accounting posting.

## 7. Service-layer impact

Introduce or centralize a financial posting operation used by reserve adjustments, payment issue/void, and future recovery receipts. The API endpoint should orchestrate business validation but should not independently mutate reserve balances and write history in separate save calls.

The posting operation should:

- Validate allowed status transition and canonical amount inside the transaction.
- Resolve the reserve row by stable claim/feature/category/currency scope and protect it against concurrent updates.
- Enforce a unique idempotency key and unique `PaymentIssued` event per payment.
- Insert the ledger event and update `Payments`, `Reserves`, and any maintained `SubClaims` projection as one unit.
- Insert correlated `PaymentAudit` rows in the same unit.
- Return the already committed outcome for a safe retry; report a conflict/integrity error if payment status and existing ledger event disagree.
- Keep ledger rows append-only; corrections create linked events.

Authentication/authorization are out of scope, but the service contract still needs a defined actor value. Do not accept an unvalidated client-supplied actor as the long-term audit identity.

## 8. UI impact

- Payment creation remains a Pending request, with no reserve balance change displayed as though paid.
- Approval displays the reserved/committed capacity separately from outstanding reserve and paid. If the UI does not yet support approval, it must not offer an issue action that bypasses the state model.
- Issue/void controls show current status, canonical amount, expected reserve/paid effect, and final result. Disable invalid transitions and show conflict/idempotent retry outcomes clearly.
- Financial Summary and feature summary show ledger-derived outstanding reserve, available capacity, net paid, recovery categories, net incurred, currency, and as-of date.
- Financial activity shows one `PaymentIssued` accounting row per issue; payment lifecycle history can separately show Pending/Approved/Cancelled/Rejected.
- No FNOL or nonfinancial Claims workflow is changed.

## 9. Reporting impact

Build claim-level and feature-level financial totals from non-snapshot ledger entries, grouped by effective date and currency. Show beginning reserve, increases, decreases, paid/reversals, each recovery category, ending reserve, and net incurred. A date-range beginning balance is the balance immediately before the range; ending balance includes movements through the range cutoff. Month-end reports use `MonthEndSnapshot` as an as-of result and independently reconcile it to ledger aggregation.

To prevent double counting, a claim rollup includes claim-level entries once plus its feature entries; it must not add feature totals to a claim total that already includes those features. Payment status aging is a separate operational report and does not contribute to paid totals until issue. Exclude snapshots from transaction-flow sums.

## Cutover and historical data

Do not silently remove or rewrite the existing creation/issue history rows. Profile payments already affected by both operations and compare `Payments`, `Reserves.Amount`, `Reserves.Available`, `SubClaims`, and all matching `ReserveHistory` rows. Finance must approve any opening balance, correction event, or adjustment of existing projections. Historical ambiguity must remain flagged and visible in a reconciliation exception report.
