# Claims Financial Modernization Assessment

## Purpose and scope

This assessment defines Phase 1 of Claims Platform Modernization: strengthen financial integrity, auditability, reporting, and reserve accounting while preserving existing FNOL and Claims workflows. Voice AI, authentication, and authorization are out of scope. This is an architecture assessment and proposal, not implementation or confirmation of a deployed database state.

Evidence reviewed: `docs/ClaimsPlatformBRD_v2.md`, `docs/GapAnalysis.md`, `docs/DatabaseArchitectureAndDataModel.md`, `docs/BusinessCapabilities.md`; the active EF model, payment and reserve endpoints, SQL payment schema scripts, reserve/payment dialogs, feature summary grid, and financial summary panel. Worktree changes present during review were treated as user-owned; no code was changed.

## Executive assessment

The application has the beginnings of a financial domain: `Reserves` holds current category balances, `ReserveHistory` records reserve changes, `Payments` records payment requests, and `PaymentAudit` records selected payment actions. These structures can be extended; a second general-purpose financial transaction table is not recommended.

The current model is not yet a reproducible financial ledger. `ReserveHistory` stores only a reserve FK, free-text change type, amount, balance after, optional polymorphic reference, notes, actor, and timestamp. It has no consistent effective transaction date, claim/feature dimensions, paid/recovery amounts, accounting period, or month-end snapshot semantics. Its required `ReserveId` also prevents a natural claim-level snapshot row.

Most importantly, the current payment create endpoint reduces `Reserves.Available` and writes a `Payment` history row, then the issue endpoint reduces `Available` again and writes a `PaymentIssued` row. Creation deducts `dto.Amount`; issue deducts `CheckAmount ?? Amount`. The payment writes, reserve changes, and audits are not one end-to-end atomic operation. `Reserves.Amount`, `Reserves.Available`, the feature reserve fields, payment totals, and the financial panel therefore do not have a demonstrated reconciliation invariant.

The proposed direction is to make `ReserveHistory` the append-only financial event ledger, retain `Reserves` as a current-balance projection, retain `Payments` as the payment instrument/workflow record, and treat `SubClaims` as a non-authoritative summary/projection. Payment status history and accounting impacts must be distinct: pending/approval events are auditable but do not count as paid; issue and its reversals create the monetary postings.

## Current state

### Reserve workflow

- Feature setup stores indemnity and expense reserve values on `SubClaims`; feature creation may also seed reserve rows.
- Reserve adjustment selects or creates an active `Reserves` row by claim, optional `SubClaimId`, and category. It adds the adjustment to both `Amount` and `Available`, then writes `ReserveHistory` with `Setup`, `Increase`, or `Decrease`.
- The adjustment endpoint uses a database transaction, but existing rows are not protected by an established unique active-reserve constraint or a documented concurrency rule.
- The feature's indemnity/expense reserve field is updated as another copy of the value. No global process reconciles this copy with reserve history.
- Reserve setup and payment flows can materialize rows from `SubClaims` when no `Reserves` row exists.

### Payment workflow

- `Payments` carries claim and optional feature identifiers, category/reason, service/invoice fields, payment/check amounts, method, payee/mailing identifiers and snapshots, status, timestamps, and an optional linked payment.
- The active create route validates selected fields, creates a `Pending` payment, checks reserve availability, reduces `Available`, and inserts a reserve-history row. Payment details and audit writes occur in further saves.
- The issue route changes status to `Issued`, reduces available reserve again, and writes reserve history and `PaymentAudit`. It accepts a request DTO for actor information rather than deriving a trusted actor. This assessment does not add authentication or authorization.
- No complete void/reversal route is evidenced. Batch/file structures in the original SQL script are not active EF/application features and are dropped by a cleanup script.
- `PayeeId`, `Payee2Id`, and `MailToId` are scalar values whose actual source may be claimant, vendor, or entity records; that does not consistently match the original DDL's `Payees` FK. Names and addresses are also snapshots and should remain available for the issued instrument record.

### Current tables

| Table | Current role | Assessment |
|---|---|---|
| `SubClaims` | Feature record with `IndemnityReserve`, `ExpenseReserve`, `IndemnityPaid`, `ExpensePaid`, `Recoveries`, `Reimbursement`, and subrogation/arbitration references. | Keep feature identity and operational fields. Treat financial amounts as projections, not independent authoritative history. No persisted salvage amount is present in the active EF `SubClaim` model. |
| `Reserves` | Current per-category claim/feature amount and available balance. | Keep as a balance projection and/or operational availability cache. Add stable relationships and uniqueness/concurrency controls after profiling. |
| `ReserveHistory` | Reserve changes with `ReserveId`, `ChangeType`, `Amount`, `BalanceAfter`, reference, notes, actor, and creation time. | Extend into the financial event ledger. Preserve and map legacy rows; do not assume legacy rows have complete accounting semantics. |
| `Payments` | Payment request/instrument with lifecycle status, amount/check data, party snapshots and optional feature. | Keep as the operational payment record. Link it to the ledger by typed reference and enforce a single canonical feature relationship. |

### UI and reporting

The feature summary grid displays feature reserves, paid fields, recovery reserve fields, and recoveries, but those values are not all ledger-derived and some are placeholders or unsupported flows. `FinancialsPanel` shows zero for per-feature paid and hardcodes total paid to zero. There is no financial reporting service or demonstrated month-end process.

### Data-evolution confidence

The repository describes SQL Server and EF Core, but database evolution relies on manually applied, partly conditional SQL scripts and the sole EF migration is empty. The SQL files provide implementation evidence, not proof of a particular deployed schema. Before any migration, inventory the actual target catalog, constraints, column types, indexes, data volumes, and script application history.

## Future state

1. **One append-only source of financial event history.** Extend `ReserveHistory` with a canonical `TransactionType`, claim/feature dimensions, effective transaction date, signed monetary components, references, accounting period, currency, and actor/recorded time. Keep existing columns during compatibility migration.
2. **Projections are rebuildable.** `Reserves` holds current reserve balances and availability; `SubClaims` supplies convenient feature-level financial totals. Both are recomputable from opening/baseline events plus ledger events under approved accounting rules.
3. **Payment lifecycle is explicit and idempotent.** Create/approve/cancel/reject are not paid transactions. Issue posts payment once; void creates a compensating event rather than changing/deleting prior history. The `Payments` row remains the source of instrument details and status.
4. **Reconcile by identity, not display numbers.** `SubClaimId` is the canonical feature key. `ClaimNumber` remains a searchable/reporting dimension and must match its parent. Do not copy `SubClaimNumber` into each payment when it can be obtained from the feature.
5. **Historical reporting is reproducible.** Every accounting event has an effective date and recorded timestamp. Period snapshots have a defined cutoff and can be verified against ledger rollups.
6. **Recovery capabilities extend event types.** Recovery, reimbursement, subrogation, and salvage are distinct, typed credits in the same ledger, linked to their originating case/payment or external reference. Do not add independent transaction ledgers for each recovery type in Phase 1.

## Final schema recommendations

See [data-model.md](../specs/001-claims-modernization-financials/data-model.md) for field definitions and invariants. At a minimum:

- Extend `ReserveHistory`; do not create a duplicate `FinancialTransactions` table.
- Add `ClaimNumber` (retained for reporting/compatibility), nullable `SubClaimId`, `TransactionDate`, `TransactionType`, signed `BeginningOutstandingReserve`, `ReserveChangeAmount`, `PaidAmount`, `RecoveryAmount`, `ReimbursementAmount`, `SubrogationAmount`, `SalvageAmount`, `EndingOutstandingReserve`, `ReferenceType`, `TransactionDescription`, `AccountingPeriod`, `MonthEndIndicator`, and `CurrencyCode`.
- Keep `CreatedBy` and recorded creation time; standardize timestamp naming/UTC semantics. Retain `ReserveId` for reserve-linked events, but permit it to be null for claim/feature-scoped snapshots and other events that do not belong to one reserve category.
- Keep `Amount`, `BalanceAfter`, `ChangeType`, and `Notes` until verified consumers and historical rows are migrated. Backfill/map carefully; do not invent unavailable historical values.
- Add an idempotency/business-event key, appropriate FKs, and indexes after data profiling. Protect ledger rows from ordinary update/delete paths.
- Do not add `SubClaimNumber` to `Payments` or ledger: resolve it through `SubClaimId`. Keep claim number as an indexed dimension where required for claim-level transactions and compatibility.
- Keep `Payments` payee and mail-to snapshot values. Replace ambiguous ID semantics with a typed party reference (or explicit source-type plus source-ID) before adding FKs; do not point all existing values at `Payees` without profiling.

## Transaction types

Use constrained, documented values. Recommended canonical values:

| Type | Financial meaning |
|---|---|
| `ReserveSetup` | Initial recognized outstanding reserve. |
| `ReserveIncrease` | Positive change to outstanding reserve. |
| `ReserveDecrease` | Negative change to outstanding reserve. |
| `PaymentCreated` | Auditable payment request; no paid or reserve accounting impact. |
| `PaymentApproved` | Auditable approval; no paid impact. If approved payments reserve capacity, represent that commitment separately from outstanding reserve. |
| `PaymentIssued` | Paid amount is recognized once; apply the finance-approved reserve reduction/reclassification once. |
| `PaymentVoided` | Reversal/compensating event for an issued payment where accounting rules and payment network state permit; never delete the original. |
| `PaymentCancelled` | Terminal pre-issue cancellation; no paid impact. |
| `PaymentRejected` | Terminal pre-issue rejection; no paid impact. |
| `Recovery` | Recovery credit not otherwise classified below. |
| `Reimbursement` | Reimbursement credit, separately identified from other recovery categories. |
| `Subrogation` | Subrogation recovery credit. |
| `Salvage` | Salvage recovery credit. |
| `MonthEndSnapshot` | Non-additive point-in-time snapshot, unique per scope and accounting period. |

All event rows should carry a stable reference and idempotency key where generated by a retriable operation. Nonfinancial lifecycle status details may remain in `PaymentAudit`; the ledger's payment lifecycle rows support end-to-end financial traceability but must not be summed as paid.

## Financial summary and formula

Do not store another independent set of historical aggregates on `SubClaims`. Derive totals from the ledger (or maintain them only as transactionally updated, rebuildable projections if required for performance). Expose:

- Outstanding reserve: current ending balance across active reserve categories.
- Total paid: net issued payment amounts, with void/reversal events included as signed offsets.
- Recovery, reimbursement, subrogation, and salvage: separate non-overlapping credit categories. Define generic recovery to exclude the other three.
- Net incurred: `OutstandingReserve + NetPaid - Recovery - Reimbursement - Subrogation - Salvage`.
- Last financial activity date: maximum effective date of a qualifying financial activity, excluding snapshot-only rows.

Amounts are signed ledger components. For ordinary reserve setup/increase, reserve change is positive; decrease is negative. At issuance, paid is positive and reserve change follows the approved accounting treatment. For a full void reversal, reverse the original paid and reserve effects. A snapshot copies the derived balances as of its cutoff and is excluded from transaction sums.

## Month-end process

Run an idempotent close for an explicit accounting month and cutoff/time-zone policy. For each in-scope claim and feature, calculate all ledger events effective through period end; insert one `MonthEndSnapshot` into `ReserveHistory` with outstanding reserve, cumulative paid and recovery category balances, net incurred, `AccountingPeriod`, `TransactionDate`, and a stable unique snapshot key. Claim-level snapshots have no `SubClaimId`; feature-level rows have a `SubClaimId`. Snapshot writes must share a transaction with close metadata/idempotency state, or be safely rerunnable by unique key.

Reconciliation compares each snapshot to an independent aggregation of non-snapshot events through cutoff. It also compares current `Reserves` and `SubClaims` projections with ledger-derived balances, reports variances, and prevents a close from being marked complete while unexplained differences remain. Late/backdated entries require an explicitly approved restatement/reopen policy; never overwrite a prior snapshot silently.

## Subrogation and salvage readiness

Phase 1 establishes the financial integration contract, not full case-management modules. Future modules should create typed `Subrogation` or `Salvage` events in `ReserveHistory`, with `ClaimNumber`, optional `SubClaimId`, amount, effective date, originating case/reference, description, actor, currency, and accounting period. `SubClaims` can expose the derived totals and retain existing case references. `Payments` is not the recovery record; use it only if a recovery is operationally paid through the same payment instrument process, linked by a typed reference and with no duplicate credit. Amounts, statuses, and offsets must follow a finance-approved treatment.

## UI modernization

- On the SubClaim Summary page, show reserve (indemnity/loss and expense), net paid, recovery categories, net incurred, and a link to financial activity. Label current reserve and paid values consistently with accounting definitions.
- On the Financial Summary page, replace all zero placeholders with ledger-derived data. Provide claim and feature rollups, payment status separately from paid-to-date, currency, and as-of date.
- Add a paged, filterable activity history with effective date, transaction type, amount components, beginning/ending reserve, reference, description, actor, and recorded timestamp. Distinguish compensating events and month-end snapshots; allow drill-through to referenced payment.
- Keep existing FNOL intake and claim workflow interactions unchanged. UI work is read-only/financial display except for existing reserve/payment entry points, which should call the approved transactional service in a later implementation phase.

## Migration strategy

1. Inventory the deployed SQL schema and all consumers; baseline row counts, duplicates, orphaned IDs, payment status values, and reserve arithmetic.
2. Approve accounting definitions, amount semantics, payment transitions, and period-close policy with Finance before posting new ledger events.
3. Add nullable ledger extension columns, indexes/constraints after profiling, and compatibility mappings. Do not change FNOL/claim workflow schemas or flows.
4. Backfill only facts derivable from existing rows. Mark provenance/legacy classification. Retain unknown effective dates as unknown or use a clearly marked conversion event; never claim creation timestamps are historical accounting dates without evidence.
5. Reconcile current reserve rows, `SubClaims` values, `Payments`, and existing `ReserveHistory`. Produce a signed-off exception report before enabling ledger-derived financial totals.
6. Deploy dual-read/compare or shadow aggregation, resolve variances, then make ledger projections authoritative for financial UI/reporting.
7. Convert payment creation/issue to one database transaction per business event, with idempotency, concurrency protection, and exactly-once ledger posting. Add compensating void behavior only after network/finance rules are approved.
8. Run first month-end in parallel, reconcile, obtain Finance sign-off, then cut over. Keep rollback and backfill/replay procedures.

## Testing, reporting, and audit strategy

Testing covers reserve lifecycle arithmetic, exact one-time payment posting, each valid/invalid status transition, issue/void compensation, retries/concurrent requests, multi-category claims, feature/claim rollups, legacy data exceptions, and month-end reruns/restatements. Use SQL Server integration tests for transaction, uniqueness, FK, and locking behavior; include deterministic ledger fixtures and reconciliation assertions.

Reports must be defined from ledger-only transaction rollups, with snapshots excluded from additive totals. Provide claim and feature balances as-of date, paid/recovery category totals, net incurred, period movement, payment status aging, ledger-to-projection variances, and unresolved migration exceptions. Expose accounting period and as-of timestamp; state currency and the definition of net incurred.

Audit records are append-only and include effective time, recorded UTC time, actor, event type, reason/description, source reference, and before/after reserve values where applicable. Payment status transitions remain traceable in `PaymentAudit` and link to ledger events. Restrict ordinary update/delete paths, log correction events as compensating rows, retain original events and snapshots, and set retention/backup/legal-hold policy with the business owner. Identity/authentication/authorization implementation remains out of scope; actor attribution still requires an agreed application contract.

## Decisions required before implementation

- Finance definition of outstanding reserve, available reserve, reserve consumption/release on payment issue, and payment amount versus check amount.
- Whether/when approved payments hold reserve capacity, and treatment of outstanding void/reissue items.
- Effective-date, time-zone, cutoff, late-entry, closed-period, and restatement policies.
- Recovery/reimbursement/subrogation/salvage recognition and overlap/sign conventions.
- Claim-level versus feature-level transaction eligibility; orphan/legacy correction handling.
- Payee identifier source types and the authoritative party relationship model.
- Actor identity source, audit retention, and operational ownership (without expanding this phase into authentication/authorization).

## Out of scope

Voice AI, authentication and authorization implementation, replacement of existing FNOL and Claims workflows, full Subrogation/Salvage case-management screens, payment network/batch processing, and unrelated database cleanup.
