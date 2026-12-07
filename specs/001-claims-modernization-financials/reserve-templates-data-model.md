# Reserve Templates and Coverage Assignments Data Model

## Status and principles

Logical and physical design only. No table, migration, SQL, index, permission,
seed, or database state is created by this document.

The model uses the established SQL Server/EF architecture, `bigint` persisted
identities, `decimal(18,2)` money fields, restrictive relationships, trusted
actor attribution, UTC recorded timestamps, optimistic concurrency, and
append-only history.

## 1. ReserveTemplate

| Field | Proposed type | Rules |
|---|---|---|
| ReserveTemplateId | bigint identity PK | Immutable identity |
| Coverage | varchar(20), required | Trimmed canonical uppercase allowlisted coverage |
| DefaultIndemnityReserve | decimal(18,2), required | >= 0 |
| DefaultExpenseReserve | decimal(18,2), required | >= 0 |
| EffectiveDate | date, required | Start is inclusive |
| ExpirationDate | date, nullable | Exclusive; null means open-ended; > EffectiveDate |
| IsActive | bit, required | At most one true row per Coverage |
| CreatedBy | nvarchar(100), required | Trusted stable actor ID |
| CreatedDate | datetimeoffset(7), required | Server UTC recorded time |
| ModifiedBy | nvarchar(100), required | Trusted actor; initially CreatedBy |
| ModifiedDate | datetimeoffset(7), required | Server UTC; initially CreatedDate |
| ChangeReason | nvarchar(1000), required | Latest successful mutation reason |
| RowVersion | rowversion | Concurrency token |

Recommended indexes and constraints:

- PK `ReserveTemplateId`.
- Filtered unique `(Coverage)` where `IsActive = 1`.
- Index `(Coverage, IsActive, EffectiveDate, ExpirationDate)`.
- Checks for normalized nonblank coverage, nonnegative amounts, valid date
  interval, and nonblank actor/reason values.
- No global query filter that permanently hides inactive history.

SQL Server filtered uniqueness cannot alone prove time-overlap correctness if
future date scheduling is later introduced. In this phase, one active row per
coverage plus effective-date selection is sufficient; template mutation must
also serialize by coverage.

## 2. ReserveTemplateHistory

| Field | Proposed type | Rules |
|---|---|---|
| ReserveTemplateHistoryId | bigint identity PK | Append-only event identity |
| ReserveTemplateId | bigint, required FK | Restrictive FK to current row |
| Coverage | varchar(20), required | Snapshot at event time |
| OldIndemnityReserve | decimal(18,2), nullable | Null on creation |
| NewIndemnityReserve | decimal(18,2), required | Resulting value |
| OldExpenseReserve | decimal(18,2), nullable | Null on creation |
| NewExpenseReserve | decimal(18,2), required | Resulting value |
| ChangeReason | nvarchar(1000), required | Event-specific reason |
| ChangedBy | nvarchar(100), required | Trusted actor |
| ChangedDate | datetimeoffset(7), required | Server UTC recorded time |
| EventSequence | bigint, required | Per-template monotonic sequence |
| Action | varchar(20), required | Created, Edited, Deactivated, ApprovedCorrection |
| BeforeSnapshot | nvarchar(max), nullable | Null on create; canonical complete business state |
| AfterSnapshot | nvarchar(max), required | Complete resulting business state |
| OperationId | uniqueidentifier, required | Client/server mutation key |
| CorrelationId | varchar(64), required | Operational trace |
| RowVersionResult | binary(8), required | Resulting template concurrency token |

The required old/new monetary fields provide the direct review requested by the
business. The canonical snapshots are necessary to audit EffectiveDate,
ExpirationDate, IsActive, and other future lifecycle changes without creating
one extra column for every field. This is configuration audit data, not the
financial ledger.

Constraints:

- Restrictive FK; no cascade delete.
- Unique `(ReserveTemplateId, EventSequence)`.
- Unique successful `(ChangedBy, OperationId)`.
- Valid JSON semantics for snapshot payloads.
- Application principal cannot UPDATE/DELETE history.

## 3. UserCoverageAssignment

| Field | Proposed type | Rules |
|---|---|---|
| UserCoverageAssignmentId | bigint identity PK | Immutable identity |
| UserId | bigint, required FK | Restrictive FK to `Users` |
| Coverage | varchar(20), required | Canonical uppercase allowlisted coverage |
| IsPrimaryAdjuster | bit, required | At most one true active row per coverage |
| IsActive | bit, required | Membership status |
| CreatedBy | nvarchar(100), required | Trusted actor |
| CreatedDate | datetimeoffset(7), required | Server UTC |
| ModifiedBy | nvarchar(100), required | Trusted actor; initially creator |
| ModifiedDate | datetimeoffset(7), required | Server UTC |
| AssignmentReason | nvarchar(1000), required | Latest successful mutation reason |
| RowVersion | rowversion | Concurrency token |

Recommended constraints and indexes:

- PK identity.
- Filtered unique `(UserId, Coverage)` where `IsActive = 1`.
- Filtered unique `(Coverage)` where `IsActive = 1 AND IsPrimaryAdjuster = 1`.
- Check `IsActive = 1 OR IsPrimaryAdjuster = 0`; an inactive row cannot remain
  primary. Remove must therefore clear primary in the same transaction.
- Index `(Coverage, IsActive, IsPrimaryAdjuster, UserId)`.
- Index `(UserId, IsActive, Coverage)`.
- Restrictive FK to `Users`.

The primary transition is serialized by coverage. The database filter and the
serialized service work together: the unique index proves only the stored
state, while the transaction prevents a two-step visible loss of primary.

## 4. UserCoverageAssignmentHistory

| Field | Proposed type | Rules |
|---|---|---|
| UserCoverageAssignmentHistoryId | bigint identity PK | Append-only event identity |
| UserCoverageAssignmentId | bigint, required FK | Restrictive current-row FK |
| UserId | bigint, required | Stable assignment target snapshot |
| Coverage | varchar(20), required | Assignment snapshot |
| OldIsPrimaryAdjuster | bit, nullable | Null on create |
| NewIsPrimaryAdjuster | bit, required | Resulting primary state |
| OldIsActive | bit, nullable | Null on create |
| NewIsActive | bit, required | Resulting membership state |
| AssignmentReason | nvarchar(1000), required | Event-specific reason |
| ChangedBy | nvarchar(100), required | Trusted actor |
| ChangedDate | datetimeoffset(7), required | UTC recorded time |
| EventSequence | bigint, required | Per-assignment sequence |
| Action | varchar(20), required | Assigned, Edited, Removed, Reactivated |
| OperationId | uniqueidentifier, required | Retry identity |
| CorrelationId | varchar(64), required | Operational trace |

Primary transitions involving two rows create one event for each row in the same
transaction and share the same `OperationId`. No history row is updated or
deleted.

## 5. Integration with existing financial tables

### Reserves

Existing `Reserves` remains the per-category projection:

```text
Reserves
  ReserveId
  ClaimNumber
  SubClaimId
  CategoryId
  Amount
  Available
  Currency
  CreatedBy
  CreatedOn
  IsActive
```

Automatic setup creates exactly one Indemnity and one Expense reserve for a new
SubClaim. Category IDs are resolved from the approved current Payment Category
catalogue; hardcoded numeric IDs are prohibited.

The future financial design should also enforce one active reserve per
SubClaim/category/currency and an FK to `SubClaims` after deployed data is
profiled. This initiative depends on that direction but does not redefine all
reserve behavior.

### ReserveHistory

`ReserveHistory` is the financial ledger. This initiative consumes the
canonical `ReserveSetup` event already specified by financial modernization.
For each setup category, the event must contain or map:

| Value | Setup meaning |
|---|---|
| TransactionType / ChangeType compatibility | `ReserveSetup` |
| ReserveId | New category reserve |
| SubClaimId | Persisted feature ID |
| ClaimNumber | Validated from the feature |
| BeginningOutstandingReserve | 0 |
| ReserveChangeAmount / Amount compatibility | Template category amount |
| PaidAmount | 0 |
| EndingOutstandingReserve / BalanceAfter compatibility | Template category amount |
| ReferenceType | `ReserveTemplate` |
| ReferenceId | ReserveTemplateId or typed setup reference |
| CreatedBy / CreatedOn | Trusted actor and UTC recorded time |
| Idempotency / operation key | One stable key shared with the SubClaim setup |

Both category events are appended in one setup transaction. Template history is
not substituted for these financial events.

### SubClaims

`SubClaims.IndemnityReserve` and `SubClaims.ExpenseReserve` receive the same
values as the two category setup events. The remaining existing financial
fields are not modified by template setup.

No separate `SubClaimFinancialSummary` table is introduced. If a later
performance design materializes such a projection, it must be derived from
ledger state, include currency/as-of semantics, and provide rebuild/reconcile
behavior.

## 6. Relationships

```text
ReserveTemplate 1 --- many ReserveTemplateHistory

Users 1 --- many UserCoverageAssignment --- 1 Coverage code
UserCoverageAssignment 1 --- many UserCoverageAssignmentHistory

FNOL 1 --- many SubClaims
SubClaims 1 --- many Reserves
Reserves 1 --- many ReserveHistory
ReserveTemplate (typed ledger reference) --> two setup category events
```

Coverage is a canonical scalar in this phase, not a FK to Coverage Programs.
The assignment and template rows are independent administrative dimensions that
can later be mapped to a CoverageDefinition.

## 7. Selection and mutation transactions

### Reserve template mutation

1. Acquire a coverage-scoped serialization guard.
2. Load the row/current active state and validate concurrency.
3. Validate canonical coverage, amounts, dates, reason, and actor.
4. Apply the create/edit/deactivate change.
5. Read the resulting concurrency token and append one history row.
6. Commit both rows or roll back both.

### Coverage assignment mutation

1. Acquire a coverage-scoped guard; for user membership also lock the
   user/coverage assignment key.
2. Validate active user and target assignment concurrency.
3. For a primary change, mutate the previous primary and new primary within the
   same transaction.
4. Append each current-row history event with a shared operation key.
5. Commit or roll back the complete primary/membership transition.

### New SubClaim setup

1. Start the same transaction as new SubClaim persistence.
2. Validate `SubClaimId = 0` and canonical coverage.
3. Resolve exactly one active/effective template and required category IDs.
4. Insert the SubClaim.
5. Insert Indemnity and Expense `Reserves`.
6. Append both `ReserveSetup` events with a shared operation key.
7. Set matching SubClaim reserve summary values.
8. Commit once. Any missing template/category, constraint, or ledger failure
   rolls back the setup.

## 8. Read and query contracts

Template list/read responses include calculated effective status at a single
captured server date/time, while `IsActive` remains visible as the stored
administrative state.

Assignment queries provide:

- All active coverages for a user.
- All active users for a coverage.
- The zero-or-one active primary user for a coverage.
- Historical assignment intervals/events.

No assignment lookup changes a SubClaim and no future automation consumer is
permitted to select an inactive or ended user as a primary.

## 9. Migration strategy

A later implementation must:

1. Inventory target schema, EF/migration history, reserve categories, coverage
   spellings, user IDs/status dates, and existing constraints/permissions.
2. Profile duplicate/invalid coverage values and active assignment candidates.
3. Approve canonical aliases and exact initial reserve amounts.
4. Choose an additive, auditable schema-evolution mechanism.
5. Reconcile existing financial records without altering them.
6. Import approved template/assignment configuration as current, attributed
   administrative data; unknown historical provenance remains an exception.
7. Rehearse transaction rollback, unique filters, no-delete access, category
   lookup, and idempotent SubClaim setup.
8. Shadow-compare setup projections and ledger values before enabling writes.
9. Roll back runtime enablement by disabling the writer; retain data/history and
   do not drop new tables or reset existing financials.

This model intentionally does not include CoverageProgramId, LineId, SublineId,
policy limits, payment limits, approval metadata, or AI routing attributes.
