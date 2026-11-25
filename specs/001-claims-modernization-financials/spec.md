# 001 - Claims Modernization: Financial Integrity and Ledger

## Status

Proposed architecture and requirements; implementation not started. See [assessment](../../docs/FinancialModernizationAssessment.md) for repository evidence and [data model](data-model.md) for the proposed schema.

## Purpose

Phase 1 of Claims Platform Modernization establishes auditable financial events, reproducible reserve balances and month-end reporting, traceable payments, and a natural event contract for future recoveries, subrogation, and salvage. It must not change existing FNOL intake or claim/feature workflows.

## Scope

### In scope

- Extend `ReserveHistory` into the primary Financial Transaction Ledger; do not create a duplicate general-purpose transaction table.
- Define reserve, payment, recovery, reimbursement, subrogation, salvage, and month-end event semantics.
- Keep `Reserves` as a current-balance/availability projection and `SubClaims` as a feature-level financial summary projection.
- Make payment status transitions and accounting postings consistent, atomic, and idempotent.
- Define period-end snapshots, reconciliation, reporting, audit, migration, and testing requirements.
- Specify UI presentation for feature and claim financial summaries and activity history.

### Out of scope

- Changes to FNOL capture/conversion and existing Claims workflows.
- Voice AI.
- Authentication or authorization implementation.
- Full subrogation/salvage case-management modules.
- Payment batch/file generation, payment-network integration, or unrelated schema modernization.

## Current state

The application maps `SubClaims`, `Reserves`, `ReserveHistory`, `Payments`, `PaymentDetails`, and `PaymentAudit`. `SubClaims` includes expense/indemnity reserve and paid fields, recoveries, reimbursement, and subrogation references. `ReserveHistory` records reserve changes with limited context. `Payments` records pending and issued payment details and party snapshots.

The current create-payment route reduces `Reserves.Available` and writes a payment reserve-history row; issue also reduces `Available` and writes another history row. The amount may differ (`Amount` on create versus `CheckAmount ?? Amount` on issue). These writes are not one encompassing transaction. The financial summary panel has zero paid placeholders. Recovery/salvage/subrogation transaction lifecycles and month-end snapshots are not established. SQL scripts are not proof of a deployed schema.

## Functional requirements

### Ledger

- **FR-01:** Every recognized financial change MUST append one ledger event in `ReserveHistory` with stable claim/feature scope, effective date, event type, signed monetary components, reference, actor, and recorded timestamp.
- **FR-02:** Financial ledger events MUST NOT be physically overwritten or deleted through ordinary application flows. Corrections MUST be represented as linked compensating events.
- **FR-03:** Reserve setup/increase/decrease events MUST record beginning and ending outstanding reserve and signed reserve change.
- **FR-04:** An event MUST be idempotent. Retrying an already completed operation MUST NOT post its financial effect twice.
- **FR-05:** Ledger entries for a feature MUST reference `SubClaimId`; claim number and feature number displayed in reports MUST resolve consistently to that feature.
- **FR-06:** Currency and decimal precision MUST be explicit and consistent; Phase 1 supports the currently used USD unless business scope approves multiple currencies.

### Payments

- **FR-07:** `Payments` MUST remain the payment instrument/workflow record and link to its accounting events using typed reference identity.
- **FR-08:** Payment creation, approval, cancellation, and rejection MUST be auditable but MUST NOT be reported as paid.
- **FR-09:** Issuance MUST post paid impact once, atomically with payment status and reserve projection changes, using the finance-approved canonical amount.
- **FR-10:** A void after issuance MUST preserve the original event and append a compensating event; pre-issue cancellation/rejection MUST NOT create paid impact.
- **FR-11:** Payment state transitions MUST be constrained and invalid transitions rejected. Recommended states and transitions are defined in `data-model.md`.
- **FR-12:** Payment detail, audit, ledger, payment state, and reserve projection changes for a financial transition MUST commit or roll back together.

### Summaries and reporting

- **FR-13:** `SubClaims` financial totals MUST be calculated from ledger history or maintained only as rebuildable projections; they MUST NOT become a second historical source of truth.
- **FR-14:** Financial summaries MUST show outstanding reserve, net paid, recovery categories, net incurred, and last financial activity date with an as-of date and currency.
- **FR-15:** Financial totals MUST be reproducible as of an effective date by summing non-snapshot ledger events and opening/baseline entries.
- **FR-16:** Month-end MUST create idempotent claim-level and feature-level `MonthEndSnapshot` ledger events containing required balances and accounting period.
- **FR-17:** Month-end snapshots MUST reconcile to transactional history; snapshots MUST be excluded from transaction aggregation.
- **FR-18:** Reports MUST expose reconciliation variances and distinguish paid/issued amounts from pending, approved, cancelled, and rejected payments.

### Future recovery integration

- **FR-19:** Recovery, reimbursement, subrogation, and salvage MUST be recorded as distinct ledger types with non-overlapping amounts and typed source references.
- **FR-20:** Future recovery modules MUST use the same claim/feature identifiers and ledger event contract; they MUST NOT introduce parallel financial transaction ledgers.

### UI

- **FR-21:** Feature and claim Financial Summary views MUST use authoritative ledger-derived or validated projection values, replacing zero placeholders.
- **FR-22:** Users MUST be able to inspect a paged financial activity history with effective date, type, amounts, reserve before/after, reference, description, actor, and recorded timestamp.
- **FR-23:** Pending/approved payment workflow information MUST be displayed separately from recognized paid totals.
- **FR-24:** Financial display changes MUST NOT alter FNOL or existing claim workflow behavior.

## Business definitions

- **Outstanding reserve** is the finance-approved amount of future loss/expense still reserved at the end of the effective date.
- **Net paid** is issued payments net of posted reversals.
- **Recovery** is a generic recovery credit excluding separately categorized reimbursement, subrogation, and salvage.
- **Net incurred** is `OutstandingReserve + NetPaid - Recovery - Reimbursement - Subrogation - Salvage`. Finance must approve whether existing fields represent these non-overlapping measures.
- Pending payment availability holds, if any, are not paid and must not silently alter accounting outstanding reserve.

## Acceptance criteria

1. A reserve setup, increase, and decrease each produce one event whose opening balance plus signed change equals its ending balance.
2. Duplicate request/retry and concurrent requests cannot cause a duplicate payment/reserve event or negative reserve projection.
3. Payment creation and approval do not increase paid totals. Issue adds paid once; a permitted void offsets its original accounting effect without erasing history.
4. Every payment's issue/void event can be found from `PaymentId`, and every event resolves to its claim and optional feature.
5. Feature and claim totals reconcile exactly to ledger event aggregation at currency precision; snapshots do not double count.
6. Rerunning month-end for the same period creates no duplicate snapshots. Each stored snapshot matches an independent transaction-history calculation at cutoff.
7. A late event follows the approved closed-period/restatement policy and leaves a traceable history.
8. Financial UI shows all required figures and activity without changing existing FNOL or claim workflow behavior.
9. Migration reports unmatched/orphaned legacy records and does not fabricate dates or transaction types.
10. SQL Server integration tests verify transaction rollback, uniqueness, references, and concurrency semantics.

## Constraints and open decisions

No implementation until Finance approves reserve and paid semantics, `Amount` versus `CheckAmount`, payment approval/availability holds, recovery signs, month-end cutoff/restatement behavior, and handling of legacy records. Existing database deployments must be catalogued before DDL. Actor identity and audit attribution must be defined, while authentication/authorization remain outside this initiative.
