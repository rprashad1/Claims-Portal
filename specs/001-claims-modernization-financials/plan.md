# Implementation Plan

## Guiding constraints

- Deliver as Phase 1 of Claims Platform Modernization.
- Preserve FNOL, claim, and feature workflow behavior; make no unrelated migrations.
- Extend `ReserveHistory`; do not introduce a duplicate financial transaction table.
- Use additive schema changes and evidence-driven data migration. Repository SQL does not prove deployment state.
- Do not cut over financial displays until historical data is reconciled and Finance signs off.

## Phase 0 - Decisions and baseline

1. Finance approves outstanding reserve, availability, issue/reversal, amount/check amount, recovery, and net incurred definitions.
2. Define accounting month cutoff/time zone, late entries, period lock/reopen/restatement, actor, currency, retention, and correction rules.
3. Inventory all deployed database schemas, constraints, data, payment statuses, relevant code consumers, and manual script history.
4. Profile duplicate active reserve rows, missing/orphaned feature/payment/reserve references, inconsistent balances, history gaps, summary mismatches, and payment create/issue amounts.
5. Produce signed-off baseline and exception report; do not infer missing history.

**Exit:** approved accounting decisions, a known deployment baseline, and accepted remediation plan for legacy exceptions.

## Phase 1 - Schema extension and compatibility

1. Add nullable ledger columns and compatible indexes to `ReserveHistory`; preserve old columns and historical rows.
2. Add/verify stable FK relationships and a scoped idempotency key after cleanup and data profiling.
3. Determine whether `ReserveId` can be nullable for cross-category snapshots and unallocated claim-level events; use an explicit constraint and documented event-scope rule.
4. Normalize payment status values and typed party references only after data profiling; preserve existing payee/mailing snapshots.
5. Implement schema in the repository's approved migration mechanism. Establish a controlled migration history as part of this initiative only to the extent required for these changes.

**Exit:** schema upgrade is repeatable, reversible, compatible with existing reads, and verified against a production-like SQL Server schema.

## Phase 2 - Ledger and transaction behavior

1. Implement one ledger posting service for all financial event types, transaction scoping, amount/sign validation, reference, actor, and idempotency.
2. Map legacy `ChangeType`, `Amount`, and `BalanceAfter` semantics without rewriting prior facts; classify ambiguous history as legacy/unknown.
3. Implement reserve projection updates and concurrency protection with the ledger insert in one SQL transaction.
4. Implement payment lifecycle validation and atomic create/approve/issue/cancel/reject and, after approval of void rules, compensating void handling.
5. Remove double-decrement behavior: create must not post issued payment impact; issue uses the approved canonical accounting amount exactly once.
6. Maintain `PaymentAudit` for lifecycle before/after detail and link it to corresponding ledger references.
7. Add reconciliation queries and exception output for ledger versus `Reserves`/`SubClaims`.

**Exit:** targeted SQL Server integration tests pass; no unexplained variance in test fixtures; retries and concurrency are safe.

## Phase 3 - Backfill and dual-run

1. Create opening/baseline entries only from facts that can be supported by existing data.
2. Preserve source identifiers and backfill provenance; do not fabricate effective dates or pretend payment creation was issuance.
3. Run ledger aggregation in shadow mode alongside current values; compare claim, feature, category, paid, and recoveries.
4. Reconcile known duplicate reserve decrements and other historical exceptions using approved correction events, not silent edits.
5. Obtain Finance sign-off on conversion and comparison output.

**Exit:** agreed reconciliation tolerance is met; all residual differences are documented and accepted; recovery/runbook steps are tested.

## Phase 4 - Reporting and UI cutover

1. Expose claim/feature financial summary and activity queries from ledger/projections.
2. Replace hardcoded paid placeholders and align SubClaim Summary and Financial Summary labels.
3. Add as-of date, currency, transaction history, references, and reconciliation status.
4. Keep pending/approved payment amounts distinct from recognized paid.
5. Do not modify FNOL or nonfinancial claim workflows.

**Exit:** UI totals match ledger reports; financial regression tests pass; no change to intake/claim workflow behavior.

## Phase 5 - Month-end pilot and operation

1. Implement rerunnable month-end snapshot generation with unique period/scope key and explicit cutoff.
2. Independently recalculate snapshots from non-snapshot ledger events.
3. Run one or more periods in parallel with existing finance reporting, investigate variances, and obtain Finance approval.
4. Define close/reopen, late event, correction, and restatement runbooks and monitoring.
5. After pilot sign-off, designate snapshots and ledger-derived reports as the standard period-end view.

**Exit:** month-end is rerunnable, reconciled, auditable, and operationally owned.

## Migration safety and rollback

- Prefer additive nullable columns, backfill, validation, then enforcement and read cutover.
- Retain legacy columns/rows until all consumers and downstream reports are verified.
- Gate projection cutover behind a controlled configuration or release step; retain the ability to return to the prior read path without deleting ledger events.
- Never roll back by deleting financial events. Use compensating events for corrections.
- Back up and verify restore before first production migration. Keep before/after reconciliation output and deployment logs.
- Separate schema migration from projection cutover so a code rollback can continue to read the compatible schema.

## Testing strategy

- Unit/domain tests: type/sign rules, state transitions, net incurred, period cutoff, projection calculations, and snapshot exclusion.
- SQL Server integration tests: actual FK/unique constraints, atomic rollback, idempotency, row-level concurrency, deadlock/retry policy, and decimal precision.
- Migration tests: repeatable upgrade, deployed-schema variance handling, representative legacy data, backfill provenance, orphan detection, and rollback compatibility.
- End-to-end tests: reserve setup/adjustment, payment pending/approval/issue/void, claim/feature summaries, activity drill-through, and month-end run/re-run.
- Regression tests: existing FNOL save/draft/convert and claims workflow paths remain unchanged.
- Reconciliation tests: separate independently written aggregation from snapshot creation; compare claim, feature, category, period, and projection totals.

## Reporting strategy

Phase 1 reports should be SQL-backed or service-backed views over non-snapshot ledger events and approved projections:

- Claim/feature financial position as of a date.
- Reserve opening, additions, decreases, and closing balance by category.
- Gross issued paid, reversals, and net paid.
- Generic recovery, reimbursement, subrogation, and salvage credits.
- Net incurred and period movement.
- Pending/approved/issued/voided/cancelled/rejected payment status aging.
- Snapshot-to-ledger, `Reserves`-to-ledger, and `SubClaims`-to-ledger variances.
- Legacy conversion exceptions and unlinked payment/ledger events.

Every result must include scope, currency, period/as-of cutoff, and calculation definition. Exclude snapshots from transaction flow sums.

## Audit strategy

Ledger events are append-only; corrections link to the original and retain both records. Capture the effective date separately from recorded UTC time, actor, transaction type, reference, reason, and signed component values. Preserve payment lifecycle audit and correlate it to ledger events. Define event retention, backup/restore, access restrictions, reconciliation monitoring, period-close evidence, and exception sign-off with business owners. Authentication and authorization implementation are not part of this plan, but actor attribution must be resolved as a dependency.

## Risks and dependencies

- Deployed schema may differ from conditional/manual scripts.
- Historical amounts/timestamps may not identify effective accounting dates.
- Current `Amount`, `CheckAmount`, and `Available` semantics are ambiguous.
- Claim/feature/payee IDs are not consistently constrained or typed.
- Existing UI financial fields are not uniformly database/ledger sourced.
- Closed-period and late-event policy is a Finance/legal operational decision.
- Security/identity is out of scope; trusted actor attribution remains a dependency, not a reason to postpone event design.
