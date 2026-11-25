# Sprint 2A: Coverage Programs Administration

> Implementation update: see [Sprint 2A + 2B implementation summary](ClaimsRulesAdministrationImplementationSummary.md). The baseline below is historical planning. The approved delivered slice uses CoverageProgramHistory and AutoFeatureRuleHistory, Windows/IIS access and current-version rule evaluation; it does not deliver the earlier shared-history/publisher end state.

## 1. Status and objective

**Implementation planning only, November 25, 2026.** This document designs the first production-ready vertical slice of initiative **002-Claims-Rules-Administration**. No code, migration, SQL script, seed execution, database inspection, or deployment is included.

Deliver a governed **program catalogue** where authorized administrators can create, edit, expire, and inspect program history. Establish stable program identities and declared capabilities for later Feature Creation Rules, Reserve Templates, Coverage Limits, and Payment Validation modules.

Sprint 2A does **not** publish executable rules, select a program for an FNOL, create features/reserves, validate payments, or alter existing claims. "Active" means administratively within the program's effective interval, not ready for runtime claims use.

Deliverables:

- [Module specification](../specs/002-claims-rules-administration/coverage-programs-spec.md).
- [Module data model](../specs/002-claims-rules-administration/coverage-programs-data-model.md).
- [Module task plan](../specs/002-claims-rules-administration/coverage-programs-tasks.md).

All lifecycle and schema choices below are proposed baselines for owner approval before implementation.

## 2. Reviewed baseline and scope refinement

Reviewed [ClaimsRulesAdministration.md](ClaimsRulesAdministration.md), [initiative specification](../specs/002-claims-rules-administration/spec.md), [initiative data model](../specs/002-claims-rules-administration/data-model.md), [initiative tasks](../specs/002-claims-rules-administration/tasks.md), and [ClaimsPlatformBRD_v2.md](ClaimsPlatformBRD_v2.md).

The parent initiative defines stable programs, complete published rule-set versions, loss-date selection, policy snapshots, four rule families, and immutable history. Sprint 2A implements none of those runtime dependencies; it refines the programme-level administration slice so that catalogue delivery need not wait for the full engine or financial ledger modernization.

| Evidence | Planning implication |
|---|---|
| [Users administration](../Components/Pages/Admin/Users.razor#L1) uses Blazor, filters, Bootstrap tables/modals, and HTTP service calls. | Reuse visual conventions and interactive-server administration patterns. Add bounded server pagination, explicit errors, accessible forms, and concurrency controls for this module. |
| [Existing user routes](../Program.cs#L1143) use ASP.NET Core endpoints and EF data. | Plan a narrowly scoped program service/API with server validation; never rely on form-only validation. |
| [Payment administration](../Components/Pages/Admin/PaymentsAdmin.razor#L18) offers Delete and has silent load failure catches. | Do not copy those behaviors. Programs have no physical-delete path; failed loads must not appear as successful empty results. |
| BRD user/security sections report no application authentication or server authorization. The current startup search found no corresponding registrations/middleware. | Trusted identity and server permissions are hard production gates, not something a new menu or an administrator string supplies. |
| Current EF/startup search found no CoverageProgram or RuleHistory implementation. BRD documents manual SQL evolution/schema drift. | Proposed names must be checked against the deployed catalogue later. This review does not prove any database table is absent. |

Parent model refinement: use its single `CoverageProgram` aggregate and shared `RuleHistory` name, not competing ProgramMaster/ProgramAudit stores. Sprint 2A adds typed capability declarations and program mutation provenance. Future rule publication snapshots program selectors/capabilities; editing the catalogue cannot rewrite those snapshots.

Financial-001 deployment reconciliation, stable claim exposures, and full publisher approval remain prerequisites to future runtime activation, **not** to isolated catalogue CRUD. Sprint 2A still requires its own audited schema, verified access controls, and authorized deployment.

## 3. Program identity and examples

`CoverageProgramId` is an immutable SQL `bigint` identity. `ProgramCode` is a stable, globally unique, normalized business key; expired codes remain reserved forever.

| Proposed code | Display name | Classification questions before approved creation |
|---|---|---|
| `NY_STANDARD_AUTO` | New York Standard Auto | Private passenger versus a specified commercial form; approved NY jurisdiction/use |
| `NY_TLC` | New York TLC | Specific TLC class and seating range; code alone cannot represent every TLC vehicle |
| `UBER_TNC` | Uber / Transportation Network Company | Jurisdiction, vehicle use, applicable policy/form and operating context; do not infer TLC regulation from the brand |
| `BLACKCAR` | Black Car | Jurisdiction and explicit TLC-regulated status/class where applicable |
| `LIVERY` | Livery | Jurisdiction, licensing/class, and seating range |
| `NEMT` | Non-Emergency Medical Transportation | Jurisdiction, use/class and applicable licensing; NEMT is not automatically TLC or a particular limit |

These are catalogue examples, not installed seeds, legal classifications, parent/child relationships, or policy coverage grants. No implicit inheritance exists between NY_TLC, BLACKCAR, LIVERY, or UBER_TNC. Future policy selection uses approved explicit facts and resolves ambiguity.

Earlier example codes `NY_PRIVATE_PASSENGER` and `NY_TLC_200K_PROGRAM` are not silently renamed or merged with these codes. Future discovery determines whether any such records actually exist; approve explicit aliases/crosswalks separately if needed.

## 4. Supported capabilities versus configured rules

Every program is structurally eligible to own **all four** future rule families through `CoverageProgramId -> ClaimRuleSetVersion -> ClaimRule`. Do not add switches that disable whole rule families or count placeholder rows as configured rules.

Sprint 2A records five explicit, administrator-selected capabilities:

| Capability | Meaning, not entitlement |
|---|---|
| SupportsSplitLimits | Later versions may declare per-person/per-occurrence liability limits |
| SupportsCombinedSingleLimits | Later versions may declare shared occurrence CSL pools |
| SupportsNyPip | Later versions may include NY Basic PIP |
| SupportsTlcApip | Later versions may include TLC additional PIP layers |
| SupportsObel | Later versions may include optional OBEL and its election constraints |

Both split and CSL may be supported by one program. A future policy/rule version determines which structure applies; a single "LimitType" dropdown would incorrectly exclude mixed portfolios.

Declarations contain **no dollar limits, reserve amounts, benefit elections, exhaustion rules, or payment calculations**. They are publication compatibility constraints for future modules. NY PIP, TLC APIP, and OBEL capabilities do not establish an insured's coverage. The parent [NY/TLC source review](ClaimsRulesAdministration.md#6-ny-and-tlc-rules-support) remains the legal reference; a program name/flag must not imply a universal $200,000 TLC minimum.

The UI shows four read-only integration cards: Feature Creation Rules, Reserve Templates, Coverage Limits, Payment Validation, each **"Not configured - future sprint"**. There are no rule editors, dummy rule sets, or active financial consumers in Sprint 2A.

## 5. Lifecycle and behavioral baseline

### Dates and status

Required `EffectiveDate` and optional exclusive `ExpirationDate` define `[EffectiveDate, ExpirationDate)`. Store normalized UTC boundaries with the program's immutable effective time zone. Date-entry boundaries represent midnight in that zone; audit/actor timestamps use UTC.

Status is computed at a captured server `AsOfUtc`:

- **Scheduled:** AsOfUtc < EffectiveDate.
- **Active:** EffectiveDate <= AsOfUtc and no expiration has been reached.
- **Expired:** ExpirationDate <= AsOfUtc.

There is no independently editable IsActive flag or nightly status job. At scheduled expiry, the status changes by time comparison, not a fictitious "system modified" audit event.

### Create

Validate the code, name, classification, dates, capabilities, and reason. Create the program and its first complete history event in one transaction. Created and Modified actor/date values initially match. Create may be effective today or a future local date; backdated administrative imports require separate future authorization.

An initial expiration must be a future boundary greater than the effective boundary. A new row cannot be created already expired. ProgramCode normalization is trim + ASCII uppercase, with a 2-50 character `[A-Z][A-Z0-9_]*` shape.

### Edit

Editable fields: Name, Description, and the five declared capabilities. Require the current concurrency token and a new ChangeReason. Code, jurisdiction, line/use classification, explicit TLC classification/capacity, effective time zone, and EffectiveDate are immutable once created. Correct a mistaken classification through a newly approved program code and expiry, not an in-place identity reinterpretation.

Scheduled and Active programs may be edited. Expired programs are read-only. An unchanged request is a visible validation error and does not advance ModifiedDate or append misleading successful history.

Future published versions retain their original program snapshots. A later capability change constrains subsequent publication, not the meaning of a previously bound claim. Future rule editing/approval is outside this sprint.

### Expire

Provide **Expire Now** for an Active program and **Schedule Expiration** for a future local date later than the effective boundary. Expire Now records the trusted server timestamp; never backdate to today's midnight. A Scheduled program may receive a valid future expiration but cannot expire before it becomes effective.

Expiry may shorten a previously scheduled end; it cannot extend/remove the end or reactivate an Expired program in Sprint 2A. This intentionally conservative baseline needs owner sign-off; cancellation/reactivation/expiry-extension are separate future requirements, not hidden Edit behavior.

Expiration is one transactional program update plus history event; no deletes, cascade updates, or edits to child rules. At future runtime integration, it stops new unbound rule publication/selection for losses on or after the end. Pre-expiry historical losses may still use valid historical published versions; existing pinned claims/payments retain their versions and coverage. Catalogue expiry is not a policy cancellation or coverage denial.

## 6. Database design

Two logical tables are sufficient for this slice:

1. **CoverageProgram:** stable identity, classification, effective interval, five capabilities, full required audit fields, rowversion.
2. **RuleHistory:** append-only shared configuration history; Sprint 2A supports ProgramCreated, ProgramEdited, ProgramExpirationScheduled, and ProgramExpiredNow.

The [data model](../specs/002-claims-rules-administration/coverage-programs-data-model.md) specifies exact fields, FK/index design, checks, and idempotency. Do not create future rule tables, claim program FKs, policy selectors, money columns, or a second financial ledger just to populate integration cards.

Use a unique normalized code across all rows, restrictive history/program references, validated booleans/date/classification relationships, and SQL Server rowversion optimistic concurrency. Program writes and history commit or roll back together. Application database permissions deny DELETE on both tables and UPDATE on history; program updates go through the audited writer, with deployment-approved database-side audit enforcement to prevent an unaudited direct update.

RuntimeReleaseMode from the parent design is deferred: there is no executable manifest or runtime consumer here. The module displays fixed runtime readiness **NotConfigured**, not an editable AutoApply switch.

## 7. UI design

Proposed route: `/admin/claims-rules/coverage-programs`.

```text
Administration
  Claims Rules Administration
    Coverage Programs
```

Other initiative areas are not enabled links in this sprint. Program details contain:

- **Overview:** code/name, immutable classification, time zone, effective/end boundaries, status as of server time, created/modified attribution.
- **Capabilities:** explicit split, CSL, NY PIP, TLC APIP, OBEL declarations; four future-module cards.
- **History:** paged events and field-level before/after diff.

### Listing and create/edit form

Search by code/name; filter by jurisdiction/use, Scheduled/Active/Expired/All, and declared capability. Default Active + Scheduled; an explicit Expired/All option always exposes retained rows. Server pagination defaults to 25 and caps at 100, with deterministic code/ID ordering.

Columns: Code, Name, Jurisdiction, Use, Capabilities, Status, Effective, Expiration, Modified By/Date, Actions. Actions: View, Edit when eligible, Expire when eligible, History. No Delete, Copy-as-new-code shortcut, Publish, or Enable Rules actions.

Create uses required classification/dates/capability choices with explicit labels. Each capability uses a Yes/No choice initially unset, avoiding an unchecked box silently becoming an approved false declaration. Edit preloads the recorded choices and locks identity fields and expiration. Reason is required and empty on each new mutation, never silently copied from the last change. Show pending/load/error/empty states distinctly.

### Expiration confirmation

Show code/name, current interval, chosen end with time zone and UTC equivalent, reason, and the message: **"Stops future programme availability; does not cancel a policy or change existing claim coverage."** UI confirmation cannot bypass server eligibility/date checks.

Disable duplicate submits while in flight, but rely on server idempotency/concurrency for correctness. A stale form receives a conflict and reload/diff option; preserve entered text without auto-overwriting another administrator's update. Labels, focus management, keyboard navigation, and validation summaries are required.

## 8. Service/API and error contract

Plan a dedicated program service using the existing DbContext/DI architecture. UI and APIs call the same audited mutation path. Browser authentication must reach the server route through the approved identity architecture; an injected HttpClient is not proof of propagated identity.

Future endpoints:

| Operation | Contract |
|---|---|
| GET collection/detail | Bounded paging/filtering, server AsOfUtc, computed status, capabilities, and current ETag |
| POST collection | Validated create; 201 + Location + resulting ETag |
| PUT program | Allowed metadata/capability fields only, If-Match, reason and operation key; 200 + new ETag |
| POST program/expire | Mode/date, If-Match, reason and operation key; 200 + interval/status + ETag |
| GET program/history | Bounded descending event sequence, complete before/after detail when authorized |

No DELETE endpoint. Mutation DTOs omit trusted actor/timestamps/status/IDs; immutable fields cannot be modified through overposting.

Use 401 unauthenticated, 403 unauthorized, 404 missing ID, 400 malformed requests, 422 invalid fields/dates/unchanged/expired edits, 428 missing If-Match, 412 stale If-Match, 409 duplicate code or conflicting operation-key reuse, and 503 temporarily unavailable persistence. Return consistent ProblemDetails with code, field errors and correlation ID; never SQL internals.

Require stable client operation IDs on writes. Same actor/key/request replay returns the original result without another mutation/history event; changed payload with that key returns conflict. Replay detection precedes concurrency evaluation only after matching the original request identity/hash. Reads require viewer permission; writes require program administrator permission; cookie-based mutations also require the approved antiforgery protection.

## 9. Audit design

Program current row has CreatedBy, CreatedDate, ModifiedBy, ModifiedDate, ChangeReason plus effective/end boundaries. Actor IDs come from validated server identity; audit time comes from server UTC, not editable fields.

History captures event sequence/action, program ID/code, operation key/hash, trusted actor/time, reason, complete before/after snapshots, changed fields, effective dates, correlation, and resulting concurrency token. It is append-only and uses the same shared RuleHistory planned for future rules; RuleSetVersionId is null for catalogue events.

No mutation succeeds without its history record. Database audit enforcement must reject unsupported direct writes without trusted actor/reason context; use an approved narrowly scoped audited stored-procedure writer or equivalent transaction-enforced design, not a second trigger-generated duplicate history stream. The application principal has no unrestricted table DML route around that writer.

Audit/storage errors roll back and surface failure. Failed/denied attempts go to approved operational/security logging with correlation, not successful configuration history. History filters and reads never hide expired rows; display actor identifiers even if a user later becomes inactive. Retention/backup/legal-hold policies must preserve program and history; exceptional DBA operations require controlled governance and are not application delete functions.

## 10. Migration and rollout strategy

**Strategy only; no migration is created or run.**

1. Obtain owner approval for lifecycle/capabilities/permissions and separate implementation/deployment authorization.
2. Inventory target schema, existing writers and any CoverageProgram/RuleHistory names. Do not infer live absence from repository search. Choose a documented schema-evolution mechanism; current manual scripts/empty EF migration are not a reliable deployment history.
3. Profile any existing program data for code normalization collisions, date errors, missing attribution, and capabilities. Preserve IDs/history; report unknowns instead of fabricating original creators/dates or equating old example codes with new ones.
4. Apply reviewed additive program/history schema, uniqueness/checks and audited-writer permissions only after discovery. No changes to FNOL, SubClaims, reserves, payments, policy records, or future rule tables.
5. Approved initial code definitions are optional separate seed/import input, not auto-granted capabilities. Existing data import records actual import actor/time plus source provenance; it cannot masquerade as historical creation.
6. Rehearse atomic writes, audit enforcement, concurrency, no-delete permissions, and rollback in an authorized SQL Server test environment.
7. Deploy behind a module UI/API enablement gate; enable only after identity/permission tests and catalogue owner acceptance. No runtime-rule release flag is enabled.
8. Roll back by disabling module mutations/UI and retaining schema/data/history; do not drop tables, delete seeds, or restore unaudited writers. Existing claim behavior is unchanged.

## 11. Testing strategy and production gates

Unit tests cover field/date/capability validation and captured-as-of status. SQL Server tests cover code uniqueness, transaction rollback, audited-write restrictions, history immutability, optimistic concurrency and retries; InMemory tests cannot prove those controls. API/UI tests cover all four actions, authorization/antiforgery, errors, pagination and accessibility.

Required cases include all six example codes, both split and CSL together, NY PIP/APIP/OBEL declarations without dollar defaults, code reservation after expiry, direct delete/unaudited update rejection, same-operation replay, distinct concurrent creates, stale edit versus expire, scheduled expiry boundary, and unchanged existing claims.

The [module specification](../specs/002-claims-rules-administration/coverage-programs-spec.md#acceptance-and-testing) supplies measurable cases. Production acceptance requires trusted identity, server policies, writer/audit permission evidence, approved schema deployment/rollback, all cases passing, and no enabled rule runtime. There is no demonstration-data or client-supplied-actor fallback.

## 12. Owner decisions before implementation

Approve immutable classification/effective-start fields, no reactivation/expiry-extension baseline, administrative time-zone/date conventions, code definitions/capability declarations, trusted identity/permission mapping, database audited-writer integration, optional import/seed manifest, and retention policy.

Later sprints own rule-set editing/publication, policy classification/elections, actual limits/reserves, Basic/APIP exhaustion, claim bindings, financial holds and payment validation. Catalogue support does not claim these modules are implemented.
