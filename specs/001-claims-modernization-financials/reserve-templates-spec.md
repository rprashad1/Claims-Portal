# Reserve Templates and Coverage Assignments Specification

## Status

Proposed requirements and acceptance criteria. Documentation only: no
implementation, migrations, SQL, seeds, or database work is included.

## Purpose and scope

Create governed, coverage-level reserve defaults and user coverage ownership
while integrating automatic initial reserve setup into creation of a new
SubClaim.

### Included

- Create, edit, deactivate, search, filter, and review history for reserve
  templates.
- Assign and remove user coverage memberships, designate a primary owner, and
  review assignment history.
- Select the active/effective template when a new SubClaim is created.
- Create Indemnity and Expense reserve projections, financial ledger setup
  events, and the existing SubClaim summary projection atomically.
- Preserve manual reserve changes and existing SubClaims.

### Excluded

- Automatic feature creation.
- Automatic adjuster assignment.
- Coverage Program-based selection.
- Coverage limits, deductibles, payment validation, or reserve/payment
  authority enforcement.
- Supervisor approval.
- Line/Subline entities or administration.
- AI intake routing.

## Architecture requirements

- **RT-001:** Coverage is the canonical configuration level. Configuration does
  not require a Coverage Program, Line, or Subline.
- **RT-002:** Coverage is trimmed and stored in a canonical uppercase form.
  Unapproved aliases fail with a validation/review result rather than being
  guessed.
- **RT-003:** `SubClaimId` is the stable persisted feature identity. UI-local
  identifiers and list positions are never setup identities.
- **RT-004:** `Reserves` remains the current balance/availability projection and
  `ReserveHistory` remains the financial ledger/event source; no parallel
  financial ledger is introduced.
- **RT-005:** SubClaim financial fields remain compatibility/current-summary
  projections and must be reproducible from reserve events.

## Reserve template requirements

- **RT-010:** Administrators can create a template with Coverage,
  DefaultIndemnityReserve, DefaultExpenseReserve, EffectiveDate, optional
  ExpirationDate, IsActive, and a new ChangeReason.
- **RT-011:** Reserve amounts are `decimal(18,2)` and nonnegative. Explicit zero
  is valid and is recorded as a real setup value.
- **RT-012:** ExpirationDate, when present, is later than EffectiveDate and is an
  exclusive boundary.
- **RT-013:** At most one active template exists for a coverage. A filtered
  unique constraint plus a serialized mutation service prevents duplicate
  active rows.
- **RT-014:** A currently active template is selectable only when its dates
  contain the setup date.
- **RT-015:** Administrators can edit values and lifecycle metadata through an
  audited command with concurrency protection and a new reason. No-op edits
  fail visibly and do not create misleading history.
- **RT-016:** Administrators deactivate templates; ordinary UI/API/service paths
  do not physically delete them.
- **RT-017:** An edit or deactivation never rewrites existing SubClaim reserve
  fields, `Reserves`, or ledger events.
- **RT-018:** Template history is append-only and remains readable when the
  template is inactive.
- **RT-019:** Template values are defaults only. They do not establish policy
  coverage or payment authority and must not be clipped silently to a limit.

## Template history requirements

- **RTH-001:** Each successful create/edit/deactivate appends exactly one
  `ReserveTemplateHistory` row in the same database transaction.
- **RTH-002:** History contains template and coverage identity, old/new
  indemnity values, old/new expense values, reason, actor, and changed date.
- **RTH-003:** Creation uses null old amounts. Lifecycle-only changes preserve
  equal old/new amounts and retain a before/after lifecycle representation.
- **RTH-004:** History rows cannot be updated or deleted by ordinary application
  permissions.
- **RTH-005:** A history-write or audited mutation failure rolls the current
  template update back and returns an explicit error.

## User coverage assignment requirements

- **UCA-001:** Administrators can assign an active user to one or more canonical
  coverages.
- **UCA-002:** A coverage can have multiple active users.
- **UCA-003:** There is at most one active assignment row for a user/coverage
  pair.
- **UCA-004:** There is at most one active primary assignment for a coverage.
- **UCA-005:** Changing the primary owner atomically clears the previous primary
  and sets the new primary; it does not delete either membership.
- **UCA-006:** Remove Coverage sets `IsActive = false`; no physical deletion is
  exposed.
- **UCA-007:** Every create, primary/active change, removal, or approved
  reactivation requires AssignmentReason and appends assignment history in the
  same transaction.
- **UCA-008:** Disabled/ended users cannot be newly assigned or made primary.
  Existing records remain available for audit.
- **UCA-009:** This phase does not update any SubClaim's assigned adjuster.
- **UCA-010:** Future consumers can query active assignments and the unique
  active primary without relying on UI state or user-list ordering.

## New SubClaim automatic reserve setup

- **ARS-001:** Automatic setup runs only for a newly inserted SubClaim. Updates
  to positive IDs are ineligible.
- **ARS-002:** The server determines canonical coverage from the persisted/new
  SubClaim and does not trust a client-supplied reserve amount to replace the
  selected template.
- **ARS-003:** Exactly one active, effective, nonexpired template must resolve.
  Missing or ambiguous configuration is an explicit failure; zero is not used
  as a fallback.
- **ARS-004:** One transaction creates the SubClaim, Indemnity and Expense
  `Reserves`, category `ReserveHistory` setup events, and SubClaim financial
  summary values, or rolls all of them back.
- **ARS-005:** Both reserve categories are materialized even when a configured
  default is zero. A missing category is a configuration failure, not a reason
  to skip the category.
- **ARS-006:** Each setup history event uses canonical `ReserveSetup` semantics:
  beginning zero, reserve change equal to the category default, paid zero, and
  ending equal to the default.
- **ARS-007:** The two category events share a source/setup operation ID and
  identify the `ReserveTemplateId` used.
- **ARS-008:** Setup is idempotent for the SubClaim/category operation. A retry
  cannot duplicate reserves or ledger events.
- **ARS-009:** Template edits after setup do not affect the SubClaim.
- **ARS-010:** Existing SubClaims are never backfilled, reset, or reconciled by
  routine template administration.
- **ARS-011:** Manual reserve increases/decreases continue after setup and use
  the normal audited reserve-adjustment workflow.
- **ARS-012:** Payment setup, payment validation, payment posting, automatic
  feature creation, and assignment routing are outside this operation.

## UI requirements

### Reserve Templates

- **UI-001:** Expose Add, Edit, Deactivate, View History, Search, and Filter.
- **UI-002:** Show required audit/date/status columns defined in the initiative.
- **UI-003:** Require a new ChangeReason for every mutation.
- **UI-004:** Normalize and display coverage codes without hiding the submitted
  validation error.
- **UI-005:** Disable duplicate submit controls while a request is pending, but
  rely on server idempotency/concurrency rather than UI disabling.
- **UI-006:** Distinguish loading, error, no results, and stale concurrency.

### Coverage Assignments

- **UI-010:** Expose Assign Coverage, Remove Coverage, View Assignment History,
  Search, and Filter.
- **UI-011:** Show required user, coverage, primary, active, and date columns.
- **UI-012:** Require AssignmentReason for all changes.
- **UI-013:** Primary selection explains and confirms the previous/current
  primary transition.
- **UI-014:** Remove means deactivate and includes an explicit no-physical-delete
  explanation.

## API and service behavior

- **API-001:** Browser/admin DTOs cannot select CreatedBy, ModifiedBy, audit
  dates, or IDs for events that the server creates.
- **API-002:** Reads require an approved viewer permission; mutations require an
  approved administrator permission. Hiding the menu is not enforcement.
- **API-003:** Unsupported, malformed, invalid, stale, duplicate, unauthorized,
  and unavailable outcomes return distinct explicit results.
- **API-004:** Mutations use a concurrency token and stable operation ID for
  idempotent retry.
- **API-005:** Setup is a server-side transaction invoked by SubClaim creation,
  not an operation that the browser can invoke independently with arbitrary
  amounts.

## Acceptance criteria

1. Two concurrent PIP template creates permit only one active PIP row and one
   successful history event for the winning operation.
2. BI defaults of 25,000 and 2,500 create matching Indemnity and Expense reserve
   rows and ledger events for a new BI SubClaim.
3. An explicit zero template creates both category rows/setup events with zero
   amount and never disappears as "no setup."
4. Editing PIP amounts leaves every previously set up PIP SubClaim unchanged.
5. Deactivation prevents new selection but retains template and history reads.
6. Creating a new SubClaim without an effective template rolls back the feature
   financial setup and surfaces a configuration error.
7. A retry after a lost response does not duplicate the SubClaim setup, reserve
   projections, or ledger events.
8. A manual reserve increase remains additive after template-driven setup.
9. Raj can hold PIP, APIP, and OBEL; Jack can hold BI, SUM, and UM; John can
   hold PD, COMP, and COLL.
10. Two users may be assigned to one coverage, but two active primary owners
    are rejected.
11. Removing Raj from PIP retains the row/history and excludes Raj from active
    assignment queries.
12. History insertion failure rolls back the template or assignment mutation.
13. Direct ordinary application access cannot delete or update history.
14. No existing SubClaim is reset or assigned to a coverage owner by rollout.

## Production gates

Production implementation remains separately authorized and requires:

- Trusted actor and server authorization integration.
- Approved initial coverage values and canonical aliases.
- Reconciled reserve/category and ledger schema.
- SQL Server evidence for transaction, uniqueness, permissions, and concurrency.
- Approved migration/import and rollback plan.
- Finance and Claims Management acceptance of template amounts and setup
  semantics.
