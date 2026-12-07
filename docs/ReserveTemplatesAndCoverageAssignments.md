# Reserve Templates and Coverage Assignments

## Status and scope

This document defines the proposed architecture for initiative
**001-claims-modernization-financials: Reserve Templates and Coverage Assignment
Administration**. It is documentation only. It does not authorize or include
application code, migrations, SQL scripts, seed data, database changes, or a
production deployment.

The feature establishes:

1. Coverage-level default indemnity and expense reserves.
2. Audited user-to-coverage assignments.
3. Atomic reserve setup for newly created SubClaims.

It does not implement automatic feature creation, payment validation, authority
limits, coverage limits, approval workflows, or automatic adjuster assignment.

Related designs:

- [FinancialDefinitions.md](FinancialDefinitions.md)
- [FinancialModernizationAssessment.md](FinancialModernizationAssessment.md)
- [DatabaseArchitectureAndDataModel.md](DatabaseArchitectureAndDataModel.md)
- [ClaimsRulesAdministration.md](ClaimsRulesAdministration.md)
- [CoverageProgramsAdministration.md](CoverageProgramsAdministration.md)
- [AutoFeatureRulesImplementationPlan.md](AutoFeatureRulesImplementationPlan.md)

The detailed deliverables for this initiative are:

- [Reserve Templates Specification](../specs/001-claims-modernization-financials/reserve-templates-spec.md)
- [Reserve Templates Data Model](../specs/001-claims-modernization-financials/reserve-templates-data-model.md)
- [Reserve Templates Tasks](../specs/001-claims-modernization-financials/reserve-templates-tasks.md)

## Current state

### Existing SubClaim architecture

`SubClaimId` is the persisted feature identity. The UI-only `Id` on the intake
model is not a database identity or fallback. Existing saves distinguish a new
feature (`SubClaimId = 0`) from an existing feature, verify that positive IDs
belong to the FNOL, and preserve existing feature numbers and financial values.

`SubClaims` currently contains:

- Coverage and coverage-limit display values.
- Claimant and adjuster information.
- Feature lifecycle fields.
- Indemnity and expense reserve/paid projections.
- Recovery and reimbursement projections.

The persisted feature record remains the operational feature and its financial
fields remain rebuildable projections, not a second historical ledger.

### Existing reserve architecture

`Reserves` stores the current category balance and availability projection.
`ReserveHistory` is the financial event history and is the intended primary
ledger extension from the financial-modernization initiative.

Feature persistence currently seeds positive indemnity and expense reserves for
new features and writes setup history. The reviewed flow is not a complete
template-driven contract: amounts come from the feature, positive zero values
are skipped, reserve seeding errors can be swallowed, and multiple saves mean
the feature and its financial setup are not demonstrated to be one atomic
operation.

Manual reserve adjustment is an existing capability and must continue to work.
It must not be replaced by template behavior after initial setup.

### Existing user administration

The application has `Users`, roles, assignment groups, supervisor references,
status fields, and reserve/payment authority-limit fields. The existing user
administration screen provides create, edit, search, status, role, group, and
authority-limit maintenance.

User role, group, status, and limits are stored data; reviewed application
startup does not establish that they are an enforced authentication or
authorization boundary. Trusted identity and server authorization are
production prerequisites for the new administrative screens, not items this
initiative claims to supply.

### Current coverage configuration

Coverage Programs and Auto Feature Rules are separate Claims Rules
Administration concepts. A coverage program is not required to select a reserve
template in this phase. Reserve defaults and coverage assignments are owned
directly by normalized coverage values such as `PIP`, `APIP`, `OBEL`, `BI`,
`PD`, `COMP`, `COLL`, `SUM`, `UM`, and `CSL`.

## Future state

This feature introduces three administration concepts:

- `ReserveTemplate`: the current and historical default reserve configuration
  for one coverage.
- `ReserveTemplateHistory`: immutable template mutation evidence.
- `UserCoverageAssignment`: a many-to-many user/coverage relationship with one
  optional primary owner.

`UserCoverageAssignmentHistory` is also required to make assignment removal and
primary-owner changes reviewable without deleting current assignment rows.

Configuration is evaluated at the business operation:

1. A new SubClaim is persisted with canonical coverage.
2. Exactly one active, effective template is selected for that coverage.
3. Indemnity and expense category `Reserves` are established.
4. One `ReserveSetup` business operation records ledger evidence for both
   categories.
5. The existing SubClaim reserve summary projection is set to the same values.
6. All steps commit together or no financial setup is committed.

Editing or deactivating a template never changes an existing SubClaim.

Coverage assignments are not consumed to assign adjusters in this phase. They
are governed configuration for future automation.

## Configuration boundaries and extensibility

### Coverage is the first-level key

Coverage is the required identity and display value for this phase. Store a
trimmed, uppercase canonical coverage code and enforce a registered allowlist.
The allowed aliases and canonicalization required by existing intake must be
documented before release; for example, Collision and Comprehensive should be
separately resolved to the approved `COLL` and `COMP` codes.

Do not add `CoverageProgramId` as a dependency. Future programs can reference or
inherit templates through separate versioned mappings after the ownership model
is approved.

### Future line and subline

Line and Subline are intentionally not implemented as fields, screens, required
joins, or workflow inputs. To preserve extension points:

- Keep coverage as a stable code rather than an unparsed display label.
- Keep template selection behind one domain service.
- Keep template identity separate from the coverage string.
- Keep assignment matching behind one coverage-resolution service.
- Do not encode Line/Subline into the coverage code.

A later additive design may introduce a `CoverageDefinition` identity and
nullable line/subline dimensions, with an explicit backfill from current codes.
No current rows may be silently interpreted as a commercial line or subline.

## Reserve template design

Each `ReserveTemplate` stores:

| Field | Purpose |
|---|---|
| ReserveTemplateId | Immutable persisted identity |
| Coverage | Canonical coverage code |
| DefaultIndemnityReserve | Nonnegative starting indemnity reserve |
| DefaultExpenseReserve | Nonnegative starting expense reserve |
| EffectiveDate | First date on which the template may be selected |
| ExpirationDate | Optional exclusive end date; no selection on or after this date |
| IsActive | Administrative active flag |
| CreatedBy / CreatedDate | Trusted creation attribution |
| ModifiedBy / ModifiedDate | Trusted latest successful mutation |
| ChangeReason | Reason for the latest successful mutation |

Zero is a deliberate default and must be represented by a real reserve/category
setup event. It is not equivalent to a missing template.

### Template lifecycle

- Create: insert a new active row only when there is no active row for that
  coverage and write one creation history event.
- Edit: edit an inactive historical row only when future business rules explicitly
  permit correction, or create a successor for a changed current rule. The
  preferred production behavior is an immutable active successor plus
  deactivation of the predecessor in one audited transaction.
- Deactivate: set `IsActive = false`; never delete.
- Expire: an expiration boundary prevents selection but does not remove history.
- Reactivate: prohibited in the initial model because it can reopen an
  overlapping historical configuration. A new row must be created instead.

One `IsActive = true` row is permitted per coverage. In addition, a selected
template must be effective on the SubClaim setup date and not expired. A
filtered unique index protects the single-active flag, while the audited service
must also evaluate the date interval and serialize concurrent template changes.

## Reserve template audit and history

`ReserveTemplateHistory` contains:

- ReserveTemplateHistoryId
- ReserveTemplateId
- Coverage
- OldIndemnityReserve
- NewIndemnityReserve
- OldExpenseReserve
- NewExpenseReserve
- ChangeReason
- ChangedBy
- ChangedDate

Every create, edit, deactivate, or approved correction appends one history
event in the same transaction as the current-row mutation. On create, old
amounts are null. On deactivation, old and new amounts are equal and the reason
records why the template stopped being usable. Effective/expiration/status
differences must also be available through an immutable before/after snapshot
or an equivalent field-level history payload so amount-only history is not
mistaken for a complete audit.

History is append-only. Ordinary application permissions must not update or
delete it. Actor and timestamps are server-derived and never accepted from a
browser request.

## User coverage assignment design

`UserCoverageAssignment` contains:

- UserCoverageAssignmentId
- UserId
- Coverage
- IsPrimaryAdjuster
- IsActive
- CreatedBy / CreatedDate
- ModifiedBy / ModifiedDate
- AssignmentReason

Rules:

- One active assignment row per user and coverage.
- A user may have many active coverage assignments.
- A coverage may have many active assigned users.
- At most one active user is primary for a coverage.
- Removing an assignment sets `IsActive = false`; it never deletes the row.
- Reassigning a previously removed pair reactivates the same row only after an
  approved concurrency-safe check and appends history. A separate new row may be
  used if the audit model treats every membership interval as immutable.
- Disabled or ended users cannot become primary owners. Existing assignments
  remain historically visible and require an explicit administrative
  deactivation process.

`IsPrimaryAdjuster` is a deterministic lookup for future workload balancing,
adjuster assignment, and AI routing. It does not assign existing SubClaims and
does not change the `SubClaims.AssignedAdjusterId` field in this phase.

`UserCoverageAssignmentHistory` records before/after primary/active state,
coverage and user identity, reason, trusted actor, and event time. It is
append-only and is required for the View Assignment History screen.

## Administration UI

### Navigation

```text
Administration
  Financial Administration
    Reserve Templates
  User Administration
    Coverage Assignments
```

These are logical groups under the existing Blazor administration area. Their
routes are proposed as `/admin/financial/reserve-templates` and
`/admin/users/coverage-assignments`.

### Reserve Templates screen

Listing columns:

- Coverage
- Default Indemnity Reserve
- Default Expense Reserve
- Effective Date
- Expiration Date
- Active Status
- Created By / Created Date
- Modified By / Modified Date

Actions:

- Add
- Edit
- Deactivate
- View History
- Search
- Filter

Filters should include coverage, active/inactive/all, and effective status.
Default listing must not hide historical templates; an explicit Active default
may be used only when a prominent Inactive/All control exposes retained rows.
Deactivation requires a confirmation that shows the coverage, current values,
and impact message: "New SubClaims will no longer use this template; existing
financials are not changed."

The add/edit form requires a new change reason, validates nonnegative currency
values, requires valid date boundaries, normalizes coverage, and displays a
server concurrency conflict rather than overwriting another administrator's
change. The form must distinguish loading, no results, validation errors, and
service failure.

### Coverage Assignments screen

Listing columns:

- User
- Coverage
- Primary Adjuster
- Active Status
- Created Date
- Modified Date

Actions:

- Assign Coverage
- Remove Coverage
- View Assignment History
- Search
- Filter

Assign Coverage requires an active user, canonical coverage, primary selection,
and a new AssignmentReason. The primary control must explain that setting a
new primary requires the previous primary to be cleared in the same
transaction. Remove Coverage is deactivation and shows a no-delete impact
message. Search and filters include user, coverage, active status, and primary
status.

## Automatic reserve setup and ledger integration

### Trigger and selection

Only the creation of a genuinely new SubClaim (`SubClaimId = 0` before insert)
participates. The server resolves its canonical coverage and selects:

- `IsActive = true`
- `EffectiveDate <= setup date`
- `ExpirationDate` is null or `> setup date`
- exactly one matching coverage template

No latest-row fallback, expired template fallback, program fallback, or default
zero is allowed. Missing, ambiguous, expired, or conflicting configuration is
an explicit error. A rollout gate may temporarily disable automatic setup, but
when disabled it must be visible in operational status rather than represented
as successful setup.

### Atomic setup contract

For a new SubClaim, the same database transaction must:

1. Persist the SubClaim and obtain `SubClaimId`.
2. Resolve the approved template version and category IDs.
3. Create or validate the indemnity reserve projection.
4. Create or validate the expense reserve projection.
5. Append `ReserveSetup` ledger events with beginning zero, positive or zero
   change, and ending balance equal to the template amount.
6. Populate/update the SubClaim financial summary projection with the same
   indemnity and expense values.
7. Record source metadata identifying `ReserveTemplateId`, coverage, amounts,
   actor, effective/recorded time, reason, and idempotent operation key.

Because current `ReserveHistory` is category/reserve-specific, the one
`ReserveSetup` business operation normally produces two category ledger events:
one Indemnity and one Expense. Both events share a business operation/source
key. A single composite event should not be invented if the current ledger and
reserve category model cannot represent it safely.

The SubClaim financial summary is the existing `SubClaims` financial projection;
this phase does not introduce an independent summary table. It must remain
rebuildable from reserve ledger events.

### Idempotency and retries

Reserve setup is keyed by the new `SubClaimId`, source template, and category or
by an approved business operation ID. Retrying the same successful operation
returns the prior result and does not create a second reserve, history event,
or changed projection. A retry with different coverage/amount inputs after the
original setup is a conflict and requires review.

### Manual reserve behavior

Manual reserve adjustment remains a separate ledger operation after setup.
Template creation/edit/deactivation does not call reserve adjustment and does
not recalculate an existing feature. Existing SubClaims are never reset during
upgrade, import, application restart, or admin template change.

## Audit, concurrency, and access

- Template and assignment actor fields come from trusted server identity.
- Every mutation includes a required business reason.
- `Created*` values are immutable.
- Current-row update and history append commit or roll back together.
- Optimistic concurrency protects admin edits.
- Client operation IDs/replay controls are recommended for safe lost-response
  retries.
- No admin screen, service, or ordinary database principal exposes physical
  deletion.
- Viewer and administrator permissions are server-enforced. Menu visibility is
  not authorization.
- Failed and denied operations use operational/security logging; they are not
  successful configuration-history records.

## Testing strategy

Testing is detailed in the initiative specification and must include:

- One active template per coverage under concurrent creates/activations.
- Date, expiration, inactive, missing, duplicate, and coverage-alias cases.
- Nonnegative money validation and `decimal(18,2)` precision.
- Create/edit/deactivate history and rollback on history failure.
- No-delete and history immutability at SQL Server permission level.
- Multiple users per coverage and multiple coverages per user.
- Exactly one active primary per coverage under concurrent assignment.
- Remove/reactivate assignment behavior and actor/reason audit.
- New SubClaim setup for PIP, BI, PD and zero-valued defaults.
- Two category reserve rows and matching ledger/setup events.
- Existing SubClaim values remain unchanged after template edit/deactivate.
- Manual reserve adjustment continues to work after template setup.
- Retry/idempotency and rollback across SubClaim, Reserve, ledger, and projection.
- Missing category/template/configuration returns visible failure, never success
  with unexplained zero.
- Administration authorization, accessible keyboard behavior, search/filter,
  pagination, stale concurrency, load/error/empty states.

SQL Server integration tests are required for uniqueness, FK behavior,
transactions, permissions, and concurrency. In-memory-only tests cannot prove
these controls.

## Migration and rollout strategy

No migration is created in this design phase. A later separately authorized
implementation must:

1. Inventory deployed table names, columns, constraints, indexes, categories,
   and coverage values.
2. Reconcile current SubClaim reserve fields, reserve rows, and history.
3. Approve canonical coverage aliases and initial template values, including
   explicit zero values.
4. Select the audited schema-evolution mechanism and rehearse a recoverable
   additive change.
5. Add template/assignment/history structures and permissions without changing
   existing financial history.
6. Load approved seed/import records as attributed current configuration. Do
   not manufacture historical creators, dates, or reserve versions.
7. Run reserve setup in shadow/read-only comparison before enabling automatic
   writes.
8. Enable one approved coverage or environment at a time.
9. Monitor setup parity, missing configuration, idempotency, and
   projection/ledger reconciliation.
10. Roll back by disabling the new runtime writer and administration mutations;
    retain schema, configuration, and history. Do not delete or reset existing
    SubClaims.

## Future readiness and explicit exclusions

The design leaves a stable extension point for:

- Automatic adjuster assignment from a primary coverage owner.
- Workload-aware user selection among active coverage assignments.
- Automatic feature creation consuming a selected coverage template.
- Coverage limits and policy verification.
- Payment validation and availability/authority checks.
- Supervisor approval and escalation.
- Coverage definition expansion to Line/Subline.
- AI intake routing.

None of those consumers is implemented or implicitly enabled by this feature.
Payment validation and automatic feature creation require their own approved
specifications, release gates, and tests.
