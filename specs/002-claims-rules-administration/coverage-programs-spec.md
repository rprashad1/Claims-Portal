# Sprint 2A: Coverage Programs Specification

> Implementation update: [Sprint 2A + 2B summary](../../docs/ClaimsRulesAdministrationImplementationSummary.md) records the approved delivered contract. The planning baseline below predates implementation; current administration uses separate history tables, Windows/IIS access and GUID concurrency without a publishing workflow.

## Status and scope

Design and implementation planning only. No code, SQL/migrations, seeds, database access, or release is delivered. See [module design](../../docs/CoverageProgramsAdministration.md), [data model](coverage-programs-data-model.md), and [tasks](coverage-programs-tasks.md).

Sprint 2A delivers the future program catalogue: Create Program, Edit Program, Expire Program, View Program History. This is a production-controlled administrative module, not a partial executable rule engine.

Reviewed parent [design](../../docs/ClaimsRulesAdministration.md), [specification](spec.md), [model](data-model.md), [backlog](tasks.md), and [BRD](../../docs/ClaimsPlatformBRD_v2.md). Parent rule/financial runtime prerequisites remain unchanged. Catalogue delivery has narrower gates because it has no claims or payment consumer.

### Included

- Stable program identity/classification, date lifecycle and declared capabilities.
- Audited atomic mutations, append-only shared history, no physical deletion.
- Server permissions, trusted actor integration, concurrency/idempotency/error contracts.
- Bounded administration UI/API design, migration/release strategy and acceptance tests.

### Excluded

- Feature-rule/template/limit/payment editors or rule-set creation/publication.
- Numerical limits, reserves, APIP exhaustion, OBEL elections or policy coverage decisions.
- Program selection on FNOL, claim schema changes, financial postings or policy issuance.
- Authentication-provider implementation, unrelated admin cleanup and reactive expiry jobs.

Production requires the approved identity/access integration; absent infrastructure blocks release, not permission-check removal.

## Data and example programs

Codes must support `NY_STANDARD_AUTO`, `NY_TLC`, `UBER_TNC`, `BLACKCAR`, `LIVERY`, and `NEMT` as independently defined programs. These are proposed examples, not executable seeds or inferred legal scopes.

Program fields and constraints are specified in the [data model](coverage-programs-data-model.md). Capability declarations are SupportsSplitLimits, SupportsCombinedSingleLimits, SupportsNyPip, SupportsTlcApip, SupportsObel. Both limit structures may be true together. All four future rule families remain structurally available through the parent program/version relationship.

## Functional requirements

### Create and identity

- **CP-001:** Authorized program administrators can create a program with code/name, jurisdiction/use classification, explicit TLC information where regulated, time zone, effective interval, all five capability declarations and ChangeReason.
- **CP-002:** Persist immutable CoverageProgramId (`bigint`) and normalized ASCII uppercase ProgramCode. Trim before validation; enforce 2-50 character `[A-Z][A-Z0-9_]*` and uniqueness across all rows, including expired.
- **CP-003:** CreatedBy/CreatedDate/ModifiedBy/ModifiedDate are trusted server values; initial Modified equals Created. Create and complete first history event commit together.
- **CP-004:** No duplicate, arbitrary name-based merge, inherited programme relationship or automatic conversion of earlier example codes.

### Edit and expire

- **CP-010:** Edit Name, Description and capabilities on Scheduled/Active programs with a new nonblank reason and If-Match. Code, jurisdiction/line/use, explicit TLC classification/capacity, time zone and EffectiveDate are immutable.
- **CP-011:** Expiration changes use the explicit expire command, not Edit or an IsActive toggle. Expired rows remain readable but cannot be edited/reactivated in this sprint. No-op edits return a visible validation error.
- **CP-012:** Status is derived at one server AsOfUtc from `[EffectiveDate, ExpirationDate)`: Scheduled before start, Active inside interval, Expired at/end. No scheduled job fabricates modifications.
- **CP-013:** Date entry uses the program's time zone and normalized UTC boundaries. Create starts today or later; supplied initial expiration is future and greater than start. Backdated import is a separate authorized process.
- **CP-014:** Expire Now applies only to Active programs and uses the current server UTC timestamp. Scheduling requires a future local date with an end greater than start; an existing end may only be shortened. No expiry extension/removal or reactivation.
- **CP-015:** Expiring a programme updates only catalogue/history, never deletes or changes child rules, policies, FNOL/features, reserves or payments. Future runtime honors expiry for new post-end loss selection/publication, retains historical selection and pinned claim versions.

### Capabilities and forward compatibility

- **CP-020:** Record both split/CSL capabilities independently, with at least one supported liability structure. All booleans must be explicitly supplied; no omitted-input defaults masquerading as approval.
- **CP-021:** NY PIP requires NY jurisdiction; TLC APIP requires NY PIP and explicit NY TLC-regulated classification; OBEL requires NY PIP. These are catalogue compatibility checks, not legal/coverage eligibility decisions.
- **CP-022:** TLC-regulated programs require class and valid nonnegative ordered passenger-seating range. A business code/brand alone cannot infer regulation/class/capacity.
- **CP-023:** Capabilities contain no monetary values. Future rule publication snapshots current program data and validates compatible capabilities; later catalogue edits cannot mutate previously published/bound content.
- **CP-024:** Show four future integration areas as NotConfigured without generating rule-set placeholders or implementing their editors. RuntimeReleaseMode, policy-form selectors and claim binding remain deferred.

### Audit and integrity

- **CP-030:** Every successful create/edit/expire appends shared RuleHistory with complete before/after content, action, program identity, trusted actor/time, ChangeReason, effective interval and concurrency/idempotency provenance.
- **CP-031:** No physical delete through UI/API/service/SQL application permissions/cascades. History is immutable; program codes never become reusable after expiry.
- **CP-032:** The application principal cannot bypass the audited mutation writer with unrestricted table INSERT/UPDATE/DELETE. History and program updates form one database transaction; storage/audit failure causes full rollback and explicit error.
- **CP-033:** Mutation operation IDs are stable client GUIDs. Same actor/key/identical request replay returns original result without another history event; same key/different request is 409. Stale If-Match is 412; absent If-Match is 428.
- **CP-034:** Capture status time for validation after obtaining the mutation's concurrency/serialization guard. Concurrent edit/expire and uniqueness races cannot silently lose an update or result in unaudited changes.
- **CP-035:** History remains available for inactive/expired rows and historical actors. Successful history is not confused with denied/failed-attempt operational/security logs.

### UI, API and authorization

- **CP-040:** Expose one Coverage Programs administration area with Create/Edit/Expire/History; no Delete, Publish, AutoApply or other rule-module navigation activation.
- **CP-041:** Collection searches code/name with explicit jurisdiction/use/status/capability filters, default Active + Scheduled, server page size 25, max 100, deterministic sort and AsOfUtc. Empty, failed and loading states differ.
- **CP-042:** Viewer permission covers list/detail/history; administrator permission covers mutations. Derive actor from validated server identity. All UI and API operations use server policies; cookie mutations use approved antiforgery.
- **CP-043:** Restrict DTOs to permitted fields, reject immutable/unknown fields, bound input sizes, validate again on server, and use consistent ProblemDetails/correlation IDs. No success-shaped empty fallback or leaked SQL errors.
- **CP-044:** Return current ETags; create returns 201/Location; update/expire returns 200/result ETag; malformed 400, invalid 422, not-found 404, uniqueness/key conflict 409, concurrency 412/428, access 401/403, transient persistence unavailable 503.
- **CP-045:** Create/Edit forms require a newly entered reason, show accessible summaries/labels, lock immutable fields and handle stale changes through reload/diff without automatic overwrite.
- **CP-046:** Expiration confirmation shows interval, exact end/time zone, reason and policy/claim non-impact warning. UI hiding or disabling is not a server authorization substitute.

## Acceptance and testing

Proposed tests for later implementation; none are claimed executed here.

| ID | Scenario / measurable expected result |
|---|---|
| CPA-01 | Create each of the six example codes using explicitly approved classifications/capabilities: six distinct program IDs and one ProgramCreated event each; no seeded dollar amounts or new rule sets. |
| CPA-02 | Create ` ny_standard_auto ` then `NY_STANDARD_AUTO`: first normalizes, second 409; exactly one program/history exists. Two concurrent creates have the same result under SQL uniqueness. |
| CPA-03 | Expire that program then reuse its code: 409; expired identity/history remains readable. |
| CPA-04 | Create at T0: CreatedBy = ModifiedBy = trusted actor and CreatedDate = ModifiedDate = server T0; spoofed actor/audit fields cannot be persisted through DTO overposting. |
| CPA-05 | Edit Name/capabilities with valid ETag: new rowversion, one ProgramEdited event with exact diff; Created fields unchanged and immutable identity/classification unchanged. |
| CPA-06 | Attempt immutable field edit, blank reason, invalid code/date/class/capacity, or missing capabilities: 400/422 as defined, no business/history mutation. Explicit all-false liability structures is 422. |
| CPA-07 | Split = true and CSL = true together succeeds. APIP without NY PIP or explicit NY TLC classification rejects; OBEL without NY PIP rejects. Flags do not grant policy coverage. |
| CPA-08 | Fixed clock just before start, at start, just before end and at end yields Scheduled, Active, Active, Expired respectively. Listing has one AsOfUtc per response. |
| CPA-09 | Schedule end D in NY time zone: normalized UTC equals local midnight for D, including a daylight-saving offset fixture. At D status changes without a second history event or altered Modified fields. |
| CPA-10 | Expire Now at 15:00 UTC on an Active program stores precisely the trusted decision timestamp, not midnight; one ProgramExpiredNow event and no child/claim/financial updates. |
| CPA-11 | Schedule future end then shorten: two attributable events. Extend/remove end, expire-before-start, expire-now Scheduled, reactivation and expired edits reject without mutation. |
| CPA-12 | Missing If-Match returns 428; stale edit/expire returns 412. Two distinct operations using the same original ETag permit only one successful update/history append. |
| CPA-13 | Retry identical actor/operation/request after a lost response: original result/ETag returned, one mutation/history. Same key with altered body/target/If-Match is 409; fresh ETag requires a fresh operation ID. |
| CPA-14 | History insertion/audited-writer failure rolls back create/update/expire completely and surfaces a persistence error with correlation; no successful empty result. |
| CPA-15 | Under the application SQL principal, direct DELETE of program/history, UPDATE of history, and direct unaudited program writes reject. All supported writes produce exactly one history event, not duplicate trigger/app events. |
| CPA-16 | Anonymous request is 401; viewer write is 403; administrator mutation without required antiforgery fails under the approved platform contract. Direct API access cannot bypass hidden UI controls. |
| CPA-17 | Default list omits Expired but All/Expired and direct authorized history/detail expose retained rows. Invalid paging rejects; page size 101 rejects; equal-name rows sort stably by code/ID. |
| CPA-18 | Failed list/history API renders visible error, not "No programs"; successful zero-item response renders empty state. Keyboard/focus/validation behavior works for all four actions. |
| CPA-19 | A future-version compatibility fixture snapshots program capabilities, then edits/expires the catalogue: original snapshot remains byte-for-byte unchanged; no rule approval or policy/claim state is altered. No production rule tables are needed for the fixture. |
| CPA-20 | Approved additive deployment/import/rollback rehearsal preserves preexisting IDs/history and leaves FNOL/SubClaim/reserve/payment data and workflows unchanged; rollback retains new program/history rows and disables module mutation. |

Unit tests cover validation/status/capabilities/request identity. SQL Server integration tests prove transactions/permissions/uniqueness/rowversion/idempotency. API/UI tests prove authorized flows, exact errors/ETags, accessibility and no financial side effects. Future integration fixtures test forward-compatible snapshot behavior without extending Sprint 2A into the rules engine.

## Definition of production readiness

- Owner-approved lifecycle/classification/capability decisions and optional initial manifest.
- Trusted actor/server authorization and audited database writer are operational and tested.
- Deployed schema discovery, additive migration rehearsal, backup/rollback and no-delete evidence are approved.
- CPA-01 through CPA-20 pass; no unlogged writes, duplicate events or concurrency losses.
- Bounded UI/API failure behavior and operational audit retention/monitoring are accepted.
- Rules runtime is not exposed, configured or activated by this module.

No implementation or migrations are part of these documents. Reactivation/expiry-extension, backdated imports and identity correction remain explicit future scope decisions.
