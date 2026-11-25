# Implementation Tasks

Tasks are grouped in execution order; implementation remains blocked on the decisions identified in the specification and plan.

## A. Accounting and schema discovery

- [ ] A1. Approve definitions for outstanding reserve, available reserve, issued payment amount, check amount, paid reversal, recovery categories, net incurred, currency, and event signs.
- [ ] A2. Approve payment status transitions, approval/availability holds, void/reissue behavior, month-end cutoff, closed-period policy, and restatement process.
- [ ] A3. Inventory deployed SQL Server schemas, migration/script history, financial code consumers, constraints, indexes, and row volumes.
- [ ] A4. Profile duplicate active reserve rows, mismatched claim/feature IDs, orphaned payments/history, status values, amount discrepancies, and summary-to-ledger variances.
- [ ] A5. Publish the reconciled baseline and legacy exception report; obtain Finance sign-off.

## B. Ledger schema and shared posting contract

- [ ] B1. Add backward-compatible ledger extension columns to `ReserveHistory`; preserve existing history and fields.
- [ ] B2. Define `TransactionType` values, component/sign rules, effective versus recorded time, currency, typed references, and idempotency behavior.
- [ ] B3. Add validated FKs, indexes, and uniqueness/concurrency rules only after legacy data cleanup.
- [ ] B4. Define append-only correction policy and ensure standard application writes cannot edit/delete posted events.
- [ ] B5. Implement a shared ledger posting operation that writes the event and updates affected projections in one database transaction.
- [ ] B6. Add legacy event mapping and provenance without fabricating historical values.

## C. Reserve projection and integrity

- [ ] C1. Define `Reserves.Amount` and `Available` semantics; distinguish accounting reserve from pending commitments.
- [ ] C2. Implement reserve setup/increase/decrease posting with beginning/change/ending invariants.
- [ ] C3. Add transaction-safe balance concurrency and idempotent adjustment handling.
- [ ] C4. Rebuild or compare reserve projections from ledger events; report all unexplained differences.
- [ ] C5. Reconcile/retire duplicate SubClaims reserve copies only after consumers are migrated.

## D. Payment lifecycle and ledger integration

- [ ] D1. Normalize and validate `Payments` lifecycle statuses and permitted transitions.
- [ ] D2. Define typed payee/mail-to source identity while preserving payment name/address snapshots.
- [ ] D3. Make payment creation/audit/detail persistence atomic; record `PaymentCreated` without paid impact.
- [ ] D4. Implement approval, cancellation, and rejection audit events according to approved transitions; no paid impact for pre-issue statuses.
- [ ] D5. Implement atomic issue posting with one canonical amount, one ledger event, one status transition, and one reserve projection update.
- [ ] D6. Remove the create-versus-issue double decrement and prove retries cannot duplicate paid/reserve impact.
- [ ] D7. Implement void as a linked compensating event only after payment and Finance rules are approved.
- [ ] D8. Link payment audit rows and ledger events by typed reference; validate end-to-end traceability.

## E. Summary, reporting, and UI

- [ ] E1. Implement authoritative claim/feature financial aggregation with snapshot exclusion.
- [ ] E2. Replace hardcoded paid values; display outstanding reserve, paid, recovery categories, net incurred, currency, and as-of date.
- [ ] E3. Add paged financial activity history with event details and payment drill-through.
- [ ] E4. Distinguish payment statuses from paid totals and show reconciliation status.
- [ ] E5. Verify FNOL and existing Claims workflows are unchanged.

## F. Month-end process

- [ ] F1. Implement an idempotent period close with approved cutoff and scope rules.
- [ ] F2. Insert claim-level and feature-level `MonthEndSnapshot` rows with required balances and a unique period/scope key.
- [ ] F3. Reconcile snapshots to independent non-snapshot ledger aggregation and current projections.
- [ ] F4. Implement late-entry/restatement behavior and preserve prior snapshot evidence.
- [ ] F5. Produce close evidence, variance report, and operational runbook.

## G. Validation and cutover

- [ ] G1. Add unit tests for event typing/signs, net incurred, status transitions, summary math, and snapshot exclusions.
- [ ] G2. Add SQL Server integration tests for transaction rollback, uniqueness, FK behavior, retries, and concurrent financial operations.
- [ ] G3. Add migration tests for representative legacy rows, unknown semantics, orphan detection, provenance, and compatibility rollback.
- [ ] G4. Add end-to-end tests for reserve changes, payment lifecycle, UI rollups/activity, month-end, and reruns.
- [ ] G5. Run shadow calculations, reconcile production-like data, document accepted variances, and obtain Finance sign-off.
- [ ] G6. Cut over financial reporting and UI reads to ledger-derived values; monitor reconciliation and retain a rollback read path.
- [ ] G7. Complete month-end parallel pilot and obtain close-process sign-off before operational cutover.
