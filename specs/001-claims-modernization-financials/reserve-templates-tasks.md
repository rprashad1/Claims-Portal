# Reserve Templates and Coverage Assignments Tasks

## Status and boundaries

Planning backlog only. The design documentation is the only current
deliverable. Every implementation/deployment task below requires separate
authorization.

No task in this document creates code, migrations, SQL, seeds, or database
changes now. Automatic feature creation, automatic adjuster assignment, payment
validation, authority enforcement, Line/Subline, and AI routing remain
excluded.

## A. Business and architecture approval

- [ ] A1. Approve initial coverage allowlist, normalization, and mappings for
  PIP, APIP, OBEL, BI, PD, COMP, COLL, SUM, UM, and CSL.
- [ ] A2. Approve the initial Indemnity/Expense values and explicit effective
  dates for every initially activated coverage. Zero values must be explicit.
- [ ] A3. Approve the single-active-template and date-bound selection behavior.
- [ ] A4. Approve that template configuration does not alter existing SubClaims
  and that explicit setup failure occurs for missing/invalid template data.
- [ ] A5. Approve at most one active primary user per coverage and the atomic
  primary-owner transition.
- [ ] A6. Approve template/assignment viewer and administrator permissions,
  trusted actor source, retention, and antiforgery requirements.
- [ ] A7. Reconfirm Finance definitions for `Reserves`, `ReserveHistory`,
  `ReserveSetup`, currency, and SubClaim summary projections.

**Gate A:** Claims Management and Finance approve configuration values and
behavior. No code/schema planning is considered approved before this gate.

## B. Discovery and migration design

- [ ] B1. Inventory the actual target SQL Server schema and script/migration
  history for SubClaims, Reserves, ReserveHistory, PaymentCategories, and
  Users.
- [ ] B2. Profile existing coverage spellings, category codes, user status,
  reserve duplicates/orphans, ledger compatibility, and SubClaim/ledger
  variances.
- [ ] B3. Verify actual Indemnity and Expense category identities; prohibit
  hardcoded numeric IDs in the eventual implementation.
- [ ] B4. Approve additive schema, indexes, audit writer, permission boundaries,
  idempotency, and rollback.
- [ ] B5. Define approved import representation and provenance for initial
  templates and assignments. Unknown historical creators/dates remain
  exceptions, not fabricated data.
- [ ] B6. Reconcile/approve how the current and proposed `ReserveHistory` columns
  map to the `ReserveSetup` event contract.

**Gate B:** deployed schema and financial compatibility are evidenced; no
changes rely only on repository DDL or EF model inspection.

## C. Future configuration model implementation

- [ ] C1. Implement `ReserveTemplate` with validation, concurrency, active-state
  uniqueness, and effective/expiration behavior.
- [ ] C2. Implement append-only `ReserveTemplateHistory` and the single atomic
  audited mutation path.
- [ ] C3. Implement `UserCoverageAssignment` with user/coverage membership and
  primary-owner uniqueness.
- [ ] C4. Implement append-only assignment history and atomic primary transition.
- [ ] C5. Enforce trusted actors, required reasons, normalized values, operation
  IDs, and overposting-safe DTOs.
- [ ] C6. Deny ordinary UPDATE/DELETE on history and prevent bypass of the
  audited mutation path.

Depends on Gates A-B. This work does not add Coverage Program or Line/Subline
dependencies.

## D. Future administration services and UI

- [ ] D1. Add the Financial Administration > Reserve Templates menu and route.
- [ ] D2. Build the template list/search/filter and distinct loading, empty,
  stale, validation, and error states.
- [ ] D3. Build Add/Edit with required reason, money/date validation, and
  concurrency conflict handling.
- [ ] D4. Build Deactivate confirmation and the template history viewer.
- [ ] D5. Add the User Administration > Coverage Assignments menu and route.
- [ ] D6. Build assignment list/search/filter and Assign/Remove workflows.
- [ ] D7. Build primary-owner transition confirmation and assignment history.
- [ ] D8. Apply server authorization to all service/API/UI operations and
  approved antiforgery to cookie-authenticated mutations.

## E. Future automatic setup integration

- [ ] E1. Isolate one server-side new-SubClaim setup service; preserve positive
  `SubClaimId` update semantics.
- [ ] E2. Resolve normalized coverage and exactly one active/effective template.
- [ ] E3. Resolve Indemnity and Expense category IDs by approved canonical
  codes.
- [ ] E4. Create both `Reserves` rows, including deliberate zero defaults.
- [ ] E5. Append both category `ReserveSetup` ledger events with one setup/source
  operation ID and template reference.
- [ ] E6. Update the existing SubClaim financial summary projection from the
  same values.
- [ ] E7. Enclose SubClaim insert, reserve rows, ledger events, and projection in
  one transaction and make retries idempotent.
- [ ] E8. Propagate missing template/category/setup failures explicitly. Do not
  silently seed zero or swallow required setup failures.
- [ ] E9. Preserve existing manual reserve adjustment behavior.
- [ ] E10. Verify template/assignment changes never reset, assign, or otherwise
  mutate existing SubClaims.

## F. Testing and reconciliation

### Unit and component tests

- [ ] F1. Coverage normalization/alias rejection and allowlist behavior.
- [ ] F2. Nonnegative `decimal(18,2)` amounts, date interval rules, no-op
  mutations, and one-active validation.
- [ ] F3. User eligibility, primary selection, and required-reason validation.
- [ ] F4. Template selection by coverage/effective date and no-fallback behavior.
- [ ] F5. Setup amounts/signs and matching category summaries, including zero.
- [ ] F6. Accessible UI behaviors, validation summaries, keyboard/focus, and
  distinct loading/error/empty states.

### SQL Server integration tests

- [ ] F7. Active-template and primary-assignment filtered uniqueness under
  concurrency.
- [ ] F8. Restrictive FKs and no-delete/no-update history permissions.
- [ ] F9. Template, assignment, primary transition, and history atomic rollback.
- [ ] F10. SubClaim + two reserves + two ledger events + projection commit and
  rollback as one transaction.
- [ ] F11. Idempotent retry after response loss and conflict for reused operation
  keys with different intent.
- [ ] F12. Reconciliation of reserve projections and SubClaim summaries to
  setup/change ledger events.

### End-to-end scenarios

- [ ] F13. PIP 10,000 / 500, BI 25,000 / 2,500, and PD 5,000 / 500 examples.
- [ ] F14. Explicit zero setup.
- [ ] F15. New template selection versus existing SubClaim preservation.
- [ ] F16. Manual reserve change after automatic setup.
- [ ] F17. Missing/expired template and missing category failures.
- [ ] F18. Multiple membership examples and one-primary transition.
- [ ] F19. Deactivation/removal history and inactive filtering.
- [ ] F20. Viewer/administrator permission and antiforgery enforcement.

**Gate F:** all approved scenarios pass in SQL Server and UI/API test
environments. InMemory tests alone do not satisfy database controls.

## G. Migration, rollout, and operations

- [ ] G1. Rehearse approved additive deployment and rollback in an authorized
  SQL Server environment.
- [ ] G2. Import only owner-approved current configuration; record actual import
  actor/time and source provenance.
- [ ] G3. Run setup in shadow comparison mode and reconcile results before
  enabling financial writes.
- [ ] G4. Enable the administration and runtime writer in an approved pilot
  scope, one coverage at a time.
- [ ] G5. Monitor failed/missing-template selection, history parity, idempotency
  conflicts, reserve/ledger variance, and unauthorized access attempts.
- [ ] G6. Obtain Claims Management and Finance acceptance.
- [ ] G7. Disable the new writer/UI through the approved non-destructive
  rollback; retain schema/configuration/history and preserve all SubClaims.

## H. Deferred follow-on initiatives

- [ ] H1. Use coverage assignments for automatic adjuster selection and workload
  balancing.
- [ ] H2. Consume templates from automatic feature creation after exposure,
  policy, and rule-engine prerequisites are approved.
- [ ] H3. Add coverage limits and payment/authority validation.
- [ ] H4. Add supervisor approval and exception workflow.
- [ ] H5. Add CoverageDefinition/Line/Subline through an approved additive
  mapping.
- [ ] H6. Add AI intake routing with approved governance and explainability.

None of the H tasks is authorized, enabled, or implied by this initiative.
