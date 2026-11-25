# Financial Ledger Data Model

## Design principles

- `ReserveHistory` becomes the primary ledger; do not create a parallel general financial transaction table.
- Ledger events are immutable facts. `Reserves` and `SubClaims` are rebuildable current projections.
- Stable database keys identify claim features; display numbers are not substitutes for FKs.
- Event amount components are signed and non-overlapping. Every event has an explicit accounting type and effective date.
- Snapshot rows are point-in-time balances and are not additive transactions.

## Current model summary

`Reserves` is keyed by `ReserveId` and contains `ClaimNumber`, optional `SubClaimId`, `CategoryId`, `Amount`, `Available`, currency, and creation/active fields. `ReserveHistory` requires `ReserveId` and contains `ChangeType`, `Amount`, `BalanceAfter`, optional `ReferenceId`, `Notes`, `CreatedBy`, and `CreatedOn`. `Payments` has `PaymentId`, claim/optional feature, category/reason, amount/check fields, payment method, payee/mailing IDs and snapshots, status, actor/timestamps, and optional `LinkedPaymentId`. `SubClaims` contains feature identifiers and selected financial totals/fields.

The deployed schema must be inspected before implementation. The EF model and conditional/manual SQL scripts are not proof that all environments have the same tables, types, or constraints.

## Proposed `ReserveHistory` ledger extension

| Field | Recommendation | Meaning / constraints |
|---|---|---|
| `ReserveHistoryId` | Keep | Immutable event PK. |
| `ReserveId` | Keep, make nullable only after compatibility analysis | Present for reserve-category events. Null for claim-level or multi-category month-end snapshots. Preserve FK when present. |
| `ClaimNumber` | Add nullable initially; indexed | Reporting/compatibility dimension. Validate against parent feature for feature-scoped events; allow for claim-level events. |
| `SubClaimId` | Add nullable; FK to `SubClaims` | Canonical feature scope. Null means claim-level event/snapshot. |
| `TransactionDate` | Add `date` or UTC-capable datetime per approved cutoff rules | Effective accounting date, distinct from when the row was recorded. |
| `TransactionType` | Add constrained `varchar`/lookup | Canonical event value from the approved list below. Retain `ChangeType` as a compatibility mapping during migration. |
| `BeginningOutstandingReserve` | Add `decimal(18,2)` nullable for non-reserve events | Opening outstanding reserve immediately before the event; signed balance, not a flow. |
| `ReserveChangeAmount` | Add `decimal(18,2)` not null with default zero after backfill | Signed change in outstanding reserve. Positive raises reserve; negative lowers it. |
| `PaidAmount` | Add `decimal(18,2)` not null with default zero after backfill | Signed paid movement. Issue positive; void/reversal negative. |
| `RecoveryAmount` | Add `decimal(18,2)` not null with default zero after backfill | Signed generic recovery credit, excluding reimbursement, subrogation, and salvage. |
| `ReimbursementAmount` | Add `decimal(18,2)` not null with default zero after backfill | Signed reimbursement credit. |
| `SubrogationAmount` | Add `decimal(18,2)` not null with default zero after backfill | Signed subrogation credit. |
| `SalvageAmount` | Add `decimal(18,2)` not null with default zero after backfill | Signed salvage credit. |
| `EndingOutstandingReserve` | Add `decimal(18,2)` nullable for non-reserve events | Opening balance plus reserve change for an event that affects a single reserve scope. Snapshot rows carry the as-of reserve balance. |
| `SnapshotNetIncurred` | Add nullable `decimal(18,2)` | Month-end only: as-of net incurred derived from snapshot reserve, paid, and non-overlapping recovery totals. Null on ordinary transaction events. |
| `ReferenceType` | Add nullable constrained/length-limited string | Typed source such as `Payment`, `RecoveryCase`, `SubrogationCase`, `SalvageCase`, or `MonthEnd`. |
| `ReferenceId` | Keep nullable, document with `ReferenceType` | Polymorphic source key; enforce application-level resolution or use explicit nullable source FKs if source domains become stable. |
| `TransactionDescription` | Add nullable, bounded text | Human-readable reason/context; do not store sensitive payment secrets. |
| `AccountingPeriod` | Add nullable period key, recommended first day of month | The accounting period assigned by approved close policy; distinct from effective date. |
| `MonthEndIndicator` | Add `bit not null default 0` | True only for snapshot rows. Constrain to `MonthEndSnapshot` type. |
| `CurrencyCode` | Add ISO-style code, default only after validating current USD assumption | Currency for every monetary component. Do not aggregate unlike currencies. |
| `IdempotencyKey` | Add unique scoped key or equivalent | Prevent duplicate posting on retry. Scope to source/event and ledger operation. |
| `CreatedBy` | Keep | Actor that recorded the event. Define trusted source; current auth/authorization work is out of scope. |
| `CreatedOn` | Keep; UTC semantics required | Recorded timestamp, not effective accounting date. |
| `Amount`, `BalanceAfter`, `Notes` | Keep through compatibility period | Map legacy values; deprecate only after consumers and historical ambiguity are handled. |

The monetary fields use decimal precision matching the current EF `18,2` convention unless Finance approves a different currency precision. Use SQL checks where practical: `EndingOutstandingReserve = BeginningOutstandingReserve + ReserveChangeAmount` for single-reserve events; zero-valued unrelated component fields by event type; nonnegative ending reserve where the approved business rule requires it. Do not force legacy rows into constraints before classification.

### Event amount rules

One event may contain multiple components only when they are one atomic accounting event (for example, payment issue can post paid and reserve reclassification together). Do not duplicate a recovery amount in both generic recovery and a specialized recovery column. For a `MonthEndSnapshot`, `EndingOutstandingReserve` and the paid/recovery component fields are cumulative as-of balances, not event flows; `SnapshotNetIncurred` stores their derived net. Snapshot rows are always excluded from transaction-flow aggregation.

| Type | Reserve change | Paid | Recovery components | Description |
|---|---:|---:|---:|---|
| `ReserveSetup` | Positive (initially) | 0 | 0 | Initial recognized reserve; beginning generally zero. |
| `ReserveIncrease` | Positive | 0 | 0 | Increase in outstanding reserve. |
| `ReserveDecrease` | Negative | 0 | 0 | Decrease in outstanding reserve. |
| `PaymentCreated` | 0 | 0 | 0 | Pending payment request recorded for traceability. |
| `PaymentApproved` | 0 | 0 | 0 | Approval; any availability hold is a projection/commitment, not paid. |
| `PaymentIssued` | Finance-approved reserve treatment | Positive | 0 | Posted once at issue, referencing `PaymentId`. If reducing outstanding reserve, reserve decrease should align with approved amount. |
| `PaymentVoided` | Compensating reserve effect | Negative paid reversal | 0 | Reversal only when permitted by payment/finance rules; reference original issue and void payment/action. |
| `PaymentCancelled` / `PaymentRejected` | 0 | 0 | 0 | Pre-issue terminal event. |
| `Recovery` | 0 unless separately approved | 0 | Positive generic recovery | Excludes specialized categories. |
| `Reimbursement` | 0 unless separately approved | 0 | Positive reimbursement | Distinct from generic recovery. |
| `Subrogation` | 0 unless separately approved | 0 | Positive subrogation | Recovery attributed to subrogation. |
| `Salvage` | 0 unless separately approved | 0 | Positive salvage | Recovery attributed to salvage. |
| `MonthEndSnapshot` | 0 | 0 | 0 | Stores as-of cumulative totals and reserve; excluded from flow sums. |

Signs and whether issue reduces outstanding reserve must be finalized by Finance. A void is not allowed to erase the original record or automatically imply funds were returned; payment-network status must govern whether reversal is valid.

## Proposed `Reserves` role

Keep `Reserves` as an efficient balance projection by claim, feature, category, and currency. `Amount` should have one approved meaning (recommended: outstanding reserve balance); `Available` should represent capacity after approved commitments, not a second accounting reserve. Specify whether the projection is synchronously updated from each event or rebuilt from ledger. A projection update and its ledger event must be atomic.

After profiling and cleanup:

- Add FK from `SubClaimId` to `SubClaims` when data permits.
- Ensure feature `ClaimNumber` matches its parent and avoid claim-wide ambiguity when a feature is specified.
- Enforce one active row per claim/feature/category/currency (filtered unique index or another concurrency-safe key).
- Define reserve-category identity and currency. Keep `Available` only if its derivation/commitment treatment is explicit; otherwise calculate it.
- Include row version/concurrency protection or equivalent so competing adjustments/issues cannot overspend.

## Proposed `Payments` role and statuses

`Payments` remains the operational payment record: payment instrument details, amount, payee/mailing snapshots, status, and lifecycle timestamps. Add/verify:

- `SubClaimId` FK to `SubClaims`, nullable for valid claim-level payments. When present it determines feature number and owning claim.
- Keep `ClaimNumber` for claim-level payment and compatibility/report filtering, but derive/validate it from the feature when `SubClaimId` is present.
- Do **not** add `SubClaimNumber`; resolve it by `SubClaimId` to avoid duplicated mutable identity. Include a display snapshot only if a documented historical legal/reporting requirement cannot be met through the feature record.
- Keep `PayeeId`, `Payee2Id`, and `MailToId` only after defining the source type. Recommended representation is a typed party reference (`PartyType`/`SourceType` plus source key) or normalized party linkage. Preserve name/address snapshots as the issued payment record. Do not add a `Payees` FK until claimant/vendor/entity values are reconciled.
- Define canonical `Amount` (accounting/payment obligation) and `CheckAmount` (instrument total). Resolve discrepancies before issuance; no endpoint should use different implicit amounts for reserve validation, paid posting, and check issuance.
- Keep `LinkedPaymentId` or an explicit reversal reference for void/reissue chains; validate no cycles and no multiple effective reversals.
- Keep category, reason, service dates, invoice, payment method, check/bank reference, details, and 1099 metadata as required by payment operations. Do not record bank secrets in free-text audit descriptions.

Recommended statuses:

| Status | Meaning | Financial treatment |
|---|---|---|
| `Draft` | Optional unsubmitted entry state; retain only if UI needs it. | No paid impact. |
| `Pending` | Submitted, awaiting decision/issue. | No paid impact. |
| `Approved` | Approved, not issued. | No paid impact; reserve capacity hold is separately defined. |
| `Issued` | Instrument issued/recognized. | One paid ledger posting. |
| `Voided` | Issued payment invalidated under payment rules. | Requires compensating event; never delete original. |
| `Cancelled` | Stopped before issuance. | No paid impact. |
| `Rejected` | Rejected before issuance. | No paid impact. |

Typical transitions: `Draft -> Pending -> Approved -> Issued -> Voided`; `Pending -> Rejected` or `Pending/Approved -> Cancelled`. Whether direct `Pending -> Issued` is allowed must be decided. Terminal states do not transition back; correction/reissue creates a linked new record. Approval is included even though not in the initial proposed status list because it is an explicit business control state. Authentication/authorization and who can approve remain out of scope.

`PaymentAudit` remains the status/detail audit record and should reference the payment and relevant ledger event. The ledger reference should be typed and idempotent.

## `SubClaims` financial summary

Retain feature identity and nonfinancial workflow fields. Avoid adding stored duplicates for every requested total unless performance measurement justifies a rebuildable projection. Provide these values by ledger aggregation or a validated projection:

- `CurrentOutstandingReserve`
- `TotalPaid` (net of reversals; also expose gross issued if useful)
- `TotalRecoveries` (sum of non-overlapping recovery categories)
- `TotalSubrogation`
- `TotalSalvage`
- `TotalReimbursements`
- `LastFinancialActivityDate`
- `NetIncurred`

Existing `IndemnityReserve`, `ExpenseReserve`, `IndemnityPaid`, `ExpensePaid`, `Recoveries`, and `Reimbursement` may be retained temporarily for compatibility, but must be reconciled and designated derived/projection fields. The active EF `SubClaim` model does not currently have a persisted salvage financial total; do not assume a UI-only field is persisted.

Suggested formulas:

```text
TotalPaid = SUM(PaidAmount) across non-snapshot events
TotalRecoveries = SUM(RecoveryAmount + ReimbursementAmount
                      + SubrogationAmount + SalvageAmount)
NetIncurred = CurrentOutstandingReserve + TotalPaid - TotalRecoveries
LastFinancialActivityDate = MAX(TransactionDate) for qualifying financial events
```

Because event components are signed, `TotalPaid` includes negative reversal entries. If a distinct gross issued measure is needed, report it separately from the net. Period snapshots store as-of totals but are excluded from these transaction sums.

## Month-end snapshot model

Create one `MonthEndSnapshot` row per claim and per feature in `ReserveHistory` for each accounting month. Recommended dimensions/values:

- Scope: `ClaimNumber`, nullable `SubClaimId`, `AccountingPeriod`, currency.
- Cutoff: `TransactionDate` as approved month-end date/time boundary; `CreatedOn` records actual generation time.
- Balances: `EndingOutstandingReserve`; cumulative paid, generic recovery, reimbursement, subrogation, salvage in their respective component fields; `SnapshotNetIncurred`.
- Provenance: `ReferenceType = MonthEnd`, stable period/scope reference, run/idempotency key, description, actor/process identity, `MonthEndIndicator = true`.
- A unique key prevents a second snapshot for the same scope/period/currency. Define null-scope uniqueness in SQL Server explicitly (filtered unique indexes or a normalized scope key).

If a snapshot must preserve the month-opening amount or period movement, add explicit snapshot-only fields such as `BeginningOutstandingReserve` and per-period movement totals. Do not sum snapshot rows with transaction rows. The minimum required snapshot values are outstanding reserve, paid, recoveries, subrogation, salvage, net incurred, and accounting month.

## Relationships and indexes

Subject to actual schema/data verification:

- FK `ReserveHistory.SubClaimId -> SubClaims.SubClaimId`.
- FK `ReserveHistory.ReserveId -> Reserves.ReserveId`, nullable for non-reserve events/snapshots.
- FK `Payments.SubClaimId -> SubClaims.SubClaimId`.
- FK `PaymentAudit.PaymentId -> Payments.PaymentId` if legacy null/orphan data allows.
- Index ledger by `(ClaimNumber, TransactionDate, ReserveHistoryId)` and `(SubClaimId, TransactionDate, ReserveHistoryId)`; period/snapshot index by `(AccountingPeriod, SubClaimId, MonthEndIndicator)`.
- Unique idempotency key scoped to event source; unique active reserve key by scope/category/currency.
- Do not force polymorphic `ReferenceId` into a single FK. Add typed source FKs only when stable domains and migration data permit.

## Legacy mapping and migration

Map existing `ChangeType` values such as `Setup`, `Increase`, `Decrease`, `Payment`, and `PaymentIssued` into canonical event types only when their semantics are known. `Amount` signs differ by call path, and `BalanceAfter` may represent `Amount` or `Available`; do not normalize blindly. Preserve original fields and source keys. Do not infer `TransactionDate` from `CreatedOn` unless an approved rule classifies it as a migration assumption. Unresolvable rows must remain identifiable as legacy/unknown and be reported as exceptions, not silently counted as valid accounting events.

Baseline values may be represented as explicit opening/baseline events only where there is sufficient evidence and Finance approval. Reconcile `SubClaims`, `Reserves`, payment records, and history before selecting a cutover date.
