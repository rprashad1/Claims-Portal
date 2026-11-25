# 002-Claims-Rules-Administration

## 1. Status, purpose, and deliverables

**Status:** proposed design, reviewed against the local working tree on November 25, 2026. Documentation only: no application implementation, database access, SQL scripts, or migrations are part of this deliverable. Existing uncommitted work is not changed or represented as deployed functionality.

Replace hardcoded claims decisions with governed configuration for auto feature creation, default reserve setup, coverage limits, and payment validation. Support New York private passenger auto, New York TLC, commercial auto, and future policy programs without embedding program-specific amounts or claimant mappings in UI components.

- [Specification](../specs/002-claims-rules-administration/spec.md): requirements and acceptance criteria.
- [Data model](../specs/002-claims-rules-administration/data-model.md): proposed tables, relationships, constraints, and transactions.
- [Tasks](../specs/002-claims-rules-administration/tasks.md): gated future work; no authorization to implement.

## 2. Evidence and current state

Reviewed [ClaimsPlatformBRD_v2.md](ClaimsPlatformBRD_v2.md), [FinancialDefinitions.md](FinancialDefinitions.md), [FinancialModernizationAssessment.md](FinancialModernizationAssessment.md), [financial initiative specification](../specs/001-claims-modernization-financials/spec.md), and [financial data model](../specs/001-claims-modernization-financials/data-model.md). Financial definitions remain proposed and require Finance approval.

| Area | Current working-tree evidence | Design consequence |
|---|---|---|
| FNOL | [FnolNew.razor](../Components/Pages/Fnol/FnolNew.razor) coordinates five intake steps, draft saves, review, and completion. [Driver/injury step](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L816) opens feature creation for a driver or injured passenger. [Third-party step](../Components/Pages/Fnol/FnolStep4_ThirdParties.razor#L399) derives claimant type/name and opens the same modal. | Preserve the wizard and explicit review boundary; centralize candidate creation rather than multiplying UI conditionals. |
| Feature selection | [FeatureCreationModal.razor](../Components/Modals/FeatureCreationModal.razor#L27) offers BI 100/300, PD 50,000, PIP 10,000, APIP 150,000, and UM 25,000. Its [switch](../Components/Modals/FeatureCreationModal.razor#L343) supplies limit strings; reserves start at zero and are manually entered. [SubClaimModal.razor](../Components/Modals/SubClaimModal.razor) repeats coverage selection. | These are UI choices, not a verified NY compliance baseline. Replace selection/amount sources with program and policy snapshots; keep manual additions subject to the same validation. |
| SubClaim | [Domain identity](../Models/Claim.cs#L251) distinguishes UI-local `Id` from persisted `SubClaimId` (`long`). [Save validation](../Services/DatabaseClaimService.cs#L502) checks identity/ownership; [reconciliation](../Services/DatabaseClaimService.cs#L1530) updates existing features and inserts new ones. Existing numbers and financial values are retained; omission does not delete a persisted feature. | Do not regress to delete/recreate, list-position identity, or name-based deduplication. Add stable exposure keys for rules-driven creation. |
| Intake children | [ClearRelatedEntitiesAsync](../Services/DatabaseClaimService.cs#L478) still recreates vehicles, claimants, and property rows. [Feature claimant association](../Services/DatabaseClaimService.cs#L1611) uses a claimant-name map. | Existing child IDs and claimant names cannot safely identify a person or property across saves. A durable exposure identity is a prerequisite, not an assumed current capability. |
| Reserves | [Feature persistence](../Services/DatabaseClaimService.cs#L1623) seeds positive indemnity/expense reserves only for new features, through active payment categories; seeding has a best-effort catch. [Reserve adjustment](../Program.cs#L250) uses a transaction, amount/reason checks, and history. [ReserveSetupModal.razor](../Components/Modals/ReserveSetupModal.razor) exposes signed manual adjustments. | Template setup must be explicit, atomic, attributable, and idempotent; never silently skip a required setup. Template changes must not reset existing reserves. |
| Payment lifecycle | [PaymentWorkflowService.cs](../Services/PaymentWorkflowService.cs#L30) creates Pending payments without monetary posting, approves without posting/holding capacity, and issues Approved payments in a serializable transaction. Issue uses one amount, decrements outstanding reserve once, records paid/history/audit, and updates feature projections. [Routes](../Program.cs#L322) also validate selected method/payee/coverage-denial facts. | The older assessment's double-decrement description is historical, not the present service behavior. Retain the improved lifecycle; add coverage and shared-pool checks at authoritative server transitions. |
| Accounting and deployment | [ReserveHistory model](../Data/ClaimsPortalDbContext.cs#L882) now has nullable opening reserve, change, and paid fields. [Schema mismatch investigation](ReserveHistorySchemaMismatch.md) reports missing mapped columns/index and a legacy procedure in its previously inspected target. [FinancialsPanel.razor](../Components/Shared/FinancialsPanel.razor#L111) still has zero paid placeholders. | Current code is not proof of deployment compatibility or reconciled accounting. Do not validate limits from UI paid fields or assume missing history is zero. |
| Administration | [NavMenu.razor](../Components/Layout/NavMenu.razor) has existing admin areas but no claims-rules area. The BRD identifies absent application authentication/authorization and inactive authority fields. | Define editor/publisher/viewer controls and trusted actors as release prerequisites. A menu label or stored role is not enforcement. |

The [SubClaim identity note](SubClaimIdentityPreservation.md) explicitly marks its older recreation analysis as historical. Current code and [identity regression tests](../Tests/ClaimsPortal.Tests/DatabaseClaimServiceTests.cs#L137) supersede those historical sections. The financial modernization initiative remains the accounting contract; this initiative must not create a second financial ledger.

## 3. Future state and boundaries

A **Coverage Program** identifies a business product, jurisdiction, vehicle/use class, and policy form family. Examples: `NY_PRIVATE_PASSENGER`, `NY_TLC_200K_PROGRAM`, and a named commercial-auto program. TLC subclass/seating capacity is mandatory for TLC classification. Programs are selected from verified policy facts, not inferred from a claimant's address.

Each program has a complete, effective-dated **Rule Set Version** containing feature rules, reserve templates, limit definitions, and payment validations. No runtime inheritance chain is needed: copying a version is an administrative drafting convenience, and the published manifest is self-contained.

Distinguish three concepts:

1. **Regulatory minimum:** a compliance floor for an applicable program, time, and vehicle class; not automatically the policy's payable limit.
2. **Policy coverage:** verified declarations/endorsements effective for this loss. An optional coverage must actually exist; a statutory floor cannot invent a policy benefit.
3. **Claim coverage snapshot:** frozen policy limits, pool membership, selected rule version, and supporting evidence used by this occurrence's features and payments.

Intake facts produce feature candidates, not a legal determination of fault, serious injury, insured status, or coverage entitlement. Coverage approval remains a separate controlled decision. Unverified coverage produces a visible review-required candidate and blocks automatic reserve posting and payments for it; it does not become an automatic denial.

The initial rollout is shadow evaluation followed by user-reviewed candidates, then approved auto-apply at the existing review/save boundary. Existing draft save must remain available even if policy classification is incomplete. Enabling auto-apply is an explicit, audited program-level release decision.

### Required feature rules

Each row below is configurable data. Injury and damage facts are separate exposures even when the owner and injured person are the same.

| Role/event predicate | Feature coverage candidates | Creation unit |
|---|---|---|
| Insured driver injured | `PIP_BASIC` | Each injured person |
| Insured passenger injured | `PIP_BASIC`, `BI` | Each injured person, one feature per coverage |
| Pedestrian injured | `PIP_BASIC`, `BI` | Each injured person, one feature per coverage |
| Pedestrian property damage | `PD` | Each damaged property item |
| Bicyclist injured | `PIP_BASIC`, `BI` | Each injured person, one feature per coverage |
| Bicyclist property damage | `PD` | Each damaged property item |
| Third-party driver injured | `BI` | Each injured person |
| Third-party passenger injured | `BI` | Each injured person |
| Third-party vehicle damage | `PD` | Each damaged vehicle item |
| Other property damage | `PD` | Each damaged property item |
| Insured vehicle damage, collision cause | `COLLISION` if present on policy | Each damaged insured vehicle item |
| Insured vehicle damage, non-collision covered cause | `COMPREHENSIVE` if present on policy | Each damaged insured vehicle item |

Unknown or conflicting cause is review-required, not automatic Collision plus Comprehensive. Third-party vehicle damage is not routed to insured physical-damage coverage. Fatality is a BI limit variant, not a second payable BI feature.

TLC rules may additionally open a `PIP_APIP` feature per eligible person when the verified policy contains that layer; it remains payment-blocked until that person's Basic layer is exhausted. `OBEL`, `UM`, and `SUM` require explicit eligibility/program rules and verified endorsements; they are supported but not added to every injury by default. `PIP` and `APIP` are legacy display aliases for canonical Basic and additional-layer codes only after reviewed mapping.

## 4. Rule engine design

### Input, selection, and output

Typed facts include FNOL/occurrence identity, loss date/time and jurisdiction, policy program/form/version, TLC subclass/capacity, insured vehicle identity/use, stable person/property exposure keys, claimant role, injury/fatality/damage flags, cause, coverage verification/decision, and payment/reserve facts appropriate to the operation. Missing, false, and unknown are distinct.

Select exactly one published version for the explicit program/form scope and loss date. Effective intervals are `[EffectiveDate, ExpirationDate)`; date-only legal boundaries use the program's documented time zone, NY initially `America/New_York`. Recorded/audit time is UTC. Losses with uncertain dates or unmatched/ambiguous programs require review, not "latest version" or private-auto fallback.

Bind the selected version and policy evidence to the occurrence. Later feature additions use this binding. Ordinary admin changes, retirement, and reopening never silently change existing claim snapshots. A corrected policy or legal determination requires an audited whole-occurrence rebind/impact assessment, including every person, shared pool, issued amount, and commitment. Never lower limits under existing consumption without an exception process.

Rules use a bounded declarative grammar: typed fact comparisons, membership, and AND/OR groups; no administrator-supplied C#, SQL, scripts, network calls, or arbitrary formulas. Initial supported operators are `Equals`, `In`, `Exists`, `IsUnknown`, and numeric/date range comparison. Unknown required facts return review-required. Engine capabilities are versioned independently from business rule manifests.

Result contract:

| Result field | Meaning |
|---|---|
| Evaluation ID, operation key, input hash, engine version | Replay/retry provenance |
| Program/version IDs, manifest hash, policy snapshot ID | Exact configuration and policy evidence |
| Outcome | `Allowed`, `Blocked`, or `ReviewRequired`; never success on engine failure |
| Matches/conditions | Rule IDs and versions, evaluated facts, unknowns, precedence explanation |
| Proposed actions | Exposure/coverage feature, template amounts, selected limits/pools, or payment checks |
| Check details | Code, scope, consumed amount, held amount, proposed amount, limit, remaining capacity, reason |

### Ordering and conflicts

- Feature rules are additive: union matching outputs, then deduplicate by occurrence + stable exposure + canonical coverage. Priority changes display/explanation order, not entitlement.
- Reserve and limit selection rules are exclusive per exposure/coverage/layer. Explicit priority selects one; equal-priority conflicting matches block publication and runtime application. Higher priority must be visible in the simulation.
- Payment rules are conjunctive: run every applicable check; any Blocked wins, otherwise any ReviewRequired wins, otherwise Allowed.
- Publication validates required coverage completeness, overlapping exclusive rules, unresolved aliases, unreachable conditions, incompatible limit shapes, dependency cycles, absent templates, and unsupported fact/operators. Runtime repeats integrity checks for defensive failure reporting.
- No silent no-match: feature no-match yields an explained no-action result; a required template/limit/payment check missing yields ReviewRequired and prevents auto-apply/financial transitions.

### Apply and transaction boundaries

Preview is side-effect free. Server apply reloads authoritative facts and rejects stale input, manifest, or concurrency tokens. One transaction creates genuinely new features, coverage bindings, both category reserves, setup history, and decision provenance. Explicit zero templates create tracked zero category balances/setup evidence; they are not skipped as missing templates.

Uniqueness of occurrence/exposure/coverage and setup event keys makes saves, retries, reorder, and conversion idempotent. Reuse manually created matching features only after verified exposure/coverage binding; ambiguous legacy matches require review. Existing `SubClaimId`, feature numbers, reserve rows, and payment references never change. Financial values on existing features cannot be overwritten by intake or a template edit.

Preserve existing adjuster review and workflow behavior. Where workflow/letter side effects occur after commit, use the existing mechanism or a separately approved reliable dispatch contract; failures must be visible and retry-safe, not undo a successfully recorded monetary event.

## 5. Reserve template design

Every supported program coverage/layer has one selected template with:

- Default **Indemnity Reserve** and **Expense Reserve**, nonnegative `decimal(18,2)` amounts, explicit currency.
- CreatedBy, CreatedDate, ModifiedBy, ModifiedDate, EffectiveDate, ExpirationDate, ChangeReason, and immutable version/history.
- Optional injury severity/cause selectors using the same typed facts; no unspecified percentage calculations.

Zero is a valid deliberate amount; missing is not zero. Business owners must approve template amounts; this design does not invent dollar defaults. Policy availability and a verified coverage snapshot are prerequisites to automatic setup.

A reserve estimates future cost and is not a coverage grant or payment authority. Indemnity defaults above an applicable policy cap are a publication/apply error unless an approved program explicitly permits a reserve-estimate exception with reason. Expense is checked according to inside/outside-limit terms. A default must never be silently clipped to a limit.

Actual setup and adjustments remain in the existing `Reserves`/`ReserveHistory` financial domain. `RuleHistory` records configuration changes, not financial accounting. Templates record the source of a setup, and setup history records the actor, version, applied amounts, effective transaction date, and reason. Later template publication affects only new, eligible feature setups.

## 6. NY and TLC rules support

### New York private passenger baseline

| Coverage/variant | Requested configurable baseline | Treatment |
|---|---|---|
| BI injury | $25,000 per person / $50,000 per occurrence | Split liability limits; actual verified policy can be higher |
| BI death / wrongful-death variant | $50,000 per person / $100,000 per occurrence | Death liability limits, not a separate additive coverage |
| PD | $10,000 per occurrence | Shared by damaged property/vehicle items |
| UM | $25,000 per person / $50,000 per occurrence | Mandatory BI UM baseline, not PD |
| SUM | Support $25,000 / $50,000 and policy-specific higher limits | Separate coverage/election and endorsement terms; not synonymous with UM |
| PIP Basic | $50,000 per eligible person per accident | Benefit sublimits and eligibility still apply |
| OBEL | Additional $25,000 per eligible person | Optional elected coverage; Basic exhaustion and elected benefit categories required |
| Collision / Comprehensive | Policy amount/valuation and deductible | No invented statutory flat limit |

Split-limit shorthand must display labeled amounts, not be parsed ambiguously from `CoverageLimits` text. BI injury and death variants share a configured liability structure; a mixed injury/death occurrence requires approved nested-cap/pool semantics. Until those policy-specific semantics are approved, route mixed cases to review and block automated issue rather than add $50,000 and $100,000 pools.

UM/SUM stacking, offsets, territorial scope, elections, and prerequisites are endorsement-dependent. The engine supports explicit offset and prerequisite checks, but no universal automatic SUM 25/50 election or rule that every recovery replenishes limits. PIP eligibility/benefit restrictions, BI serious-injury/liability questions, and OBEL notices/elections require verified facts or review; the feature matrix alone is not a full legal adjudication system.

### TLC: requested program versus current regulatory floor

**Important source discrepancy:** the user-requested Basic $50,000 + APIP $150,000 = $200,000 is retained as a configurable policy program. It is not labeled as the universal current TLC minimum.

The adopted NYC TLC personal injury insurance rule, effective **March 1, 2026**, reduces required PIP from $200,000 to $100,000 per person for the addressed TLC vehicle classes. The current TLC vehicle chart also distinguishes vehicle type and seating capacity. For example, its livery/black-car 1-7 passenger row lists $100,000 BI per person, $300,000 per occurrence, $10,000 PD, and $100,000 PIP; 8-15 passenger vehicles use a $1.5 million occurrence CSL with $100,000 PIP. Do not apply the 1-7 passenger program universally to all TLC vehicles.

Design separate effective-dated program versions:

- `NY_TLC_200K_PROGRAM`: the requested policy configuration, with verified Basic $50,000 and APIP $150,000 per eligible person; total $200,000 is a derived layer display, not a third spendable pool.
- TLC regulatory reference versions reflecting the applicable pre/post-March-1-2026 requirements, subclass, and capacity. Actual policy coverage is still independently verified and may exceed the current floor.
- Additional TLC/commercial split or CSL programs defined from their actual forms and declarations. No default commercial limit is fabricated.

A current $100,000 PIP floor does not by itself establish a $50,000 APIP endorsement, nor retroactively reduce a $200,000 policy. Compliance must approve policy-term transition treatment and layer decomposition before activation.

### External references and verification limits

Reviewed November 25, 2026:

1. [NY DMV insurance requirements](https://dmv.ny.gov/insurance/insurance-requirements): BI/death/PD minima for most vehicles; page read directly.
2. [NY DFS coverage FAQ](https://www.dfs.ny.gov/faqs/consumer-auto/what-auto-coverages-do-i-need) and [minimum insurance FAQ](https://www.dfs.ny.gov/faqs/consumer-auto/how-much-auto-insurance-must-i-carry): Basic PIP and UM minima; retrieved through indexed official-source search because direct DFS access was blocked.
3. [NY DFS OBEL declarations guidance](https://www.dfs.ny.gov/industry_guidance/circular_letters/cl1992_11): optional $25,000 coverage; indexed official guidance, historical document.
4. [11 NYCRR 65-1.2 reference text](https://regulations.justia.com/states/new-york/title-11/chapter-iii/subchapter-b/part-65/subpart-65-1/section-65-1-2/): OBEL exhaustion/election restrictions; secondary regulatory reproduction, requiring current official-text confirmation.
5. [Adopted TLC rule and effective date](https://rules.cityofnewyork.us/rule/personal-injury-insurance-coverage/): adoption/effective-date page read directly, with links to adopted text.
6. [TLC promulgation text](https://www.nyc.gov/assets/tlc/downloads/pdf/amendment_of_rules_relating_to_insurance_coverage_9_10_25.pdf) and [vehicle insurance chart](https://www.nyc.gov/assets/tlc/downloads/pdf/veh_insurance_req.pdf): indexed official PDF evidence for amounts/classes; direct NYC PDF access was blocked. Older cached charts show $200,000, so version/date provenance matters.
7. [NY Insurance Law 3420](https://www.nysenate.gov/legislation/laws/ISC/3420): authoritative SUM/UM legal reference; direct access blocked. Confirm current SUM automatic-selection/waiver requirements and program applicability with Compliance rather than treating older FAQs as exhaustive current law.

These references establish design constraints, not legal certification. Compliance must verify controlling statutes, current adopted rules, forms, effective periods, mixed death/injury handling, elections, and policy transitions before any production rule publication.

## 7. Coverage limits and payment validation

### Limit structures

- **Split:** per-person BI/UM/SUM caps plus a shared occurrence cap; PD occurrence cap across all damaged items.
- **CSL:** a single identified occurrence pool shared by the declared member coverages (typically BI and PD). Each payment is charged once to that pool. A CSL may have policy-specific subcaps; PIP is not silently part of a liability CSL.
- **Person layers:** Basic, APIP, and OBEL limits are keyed to occurrence + stable person + layer. Exhausting one person's Basic does not unlock another person's APIP.
- **Expense terms:** explicitly record whether defense/adjustment expenses erode a limit, and which pool/sublimit they charge. Outside-limit expense still requires a reserve and valid payment approval.

For each applicable person cap, occurrence cap, layer cap, or CSL pool:

```text
CapacityUsed = LimitChargedIssued - EligibleLimitRestorations
PostOperationUse = CapacityUsed + OtherApprovedUnissuedCharges + ProposedCharge
Allow only if PostOperationUse <= ApplicableVerifiedLimit
```

`ProposedCharge` uses the canonical approved payment amount or its reconciled charge allocation. At approval, it becomes this payment's held charge. At issue, exclude this payment's existing hold from `OtherApprovedUnissuedCharges`; replace that hold with paid charge atomically. Pending requests are not paid or reserved capacity under the recommended design. Finance must approve adding approval-time holds, which the current service does not yet implement.

BI person aggregation spans all features for the same injured person within the coverage/occurrence; feature-only checks are insufficient. Occurrence totals span all bound features. Denormalized claim totals, `SubClaims` paid projections, recoveries, and snapshots cannot independently determine limit consumption.

### Configurable checks

| Check | Required behavior |
|---|---|
| BI person | `BI feature proposed/paid <= person limit`, plus aggregated same-person usage across any related BI features |
| BI occurrence | Total BI limit charges plus commitments/proposed charge cannot exceed occurrence cap |
| PD occurrence | All PD damaged items share occurrence capacity |
| UM/SUM | Person/occurrence caps and verified election/offset prerequisites |
| Basic PIP | Person-layer cap and applicable benefit sublimits |
| APIP sequence | Block APIP until the same person's eligible Basic issued consumption has reached $50,000 (or the verified Basic limit); approval/pending alone is not exhaustion |
| OBEL sequence | Basic exhaustion, verified OBEL, and elected eligible benefit category |
| CSL | Validate every member payment against the one shared pool, with any additional explicit subcaps |
| Coverage/authority/reserve | Verified approved coverage, trusted actor authority, valid lifecycle, and sufficient available reserve are separate mandatory checks |

Run advisory checks at entry/preview, authoritative checks with capacity holds at approval, and revalidation at issue using stored canonical amount, current balances, bound policy/rules, coverage decision, and authority. Issue cannot rely on a stale prior preview. A coverage denial or missing approval blocks issue even when reserve exists.

Use one transaction and ordered locking across all affected person/layer/occurrence/CSL pools and reserve categories. Approval/issue/cancel/valid-void paths share the same capacity protocol; cancellation releases holds without paid impact. Issue and allowed restoration reference the existing financial event. Concurrent payments on different features must not overspend a shared cap.

A payment crossing the Basic/APIP boundary is rejected with remaining Basic capacity and an explicit split instruction. Do not silently move it to APIP or pay both layers twice. Issue the Basic remainder first; revalidate the separate APIP request afterward. Duplicate issue must not add another charge. Ordinary recovery/reimbursement does not replenish coverage; only policy-approved, linked restoration events do. Voiding Basic after APIP usage triggers a dependency exception and financial review, not silent layer reassignment.

## 8. Database design overview

The [data model](../specs/002-claims-rules-administration/data-model.md) specifies new configuration and provenance records, not another claims or accounting domain:

- Coverage programs and complete rule-set versions.
- Common audited rules with typed condition groups and four typed rule payloads.
- Stable claim exposures, bound policy/coverage snapshots, limit pool snapshots, and feature bindings.
- Append-only rule history and evaluation evidence.
- Coverage capacity commitments/charges linked to Payments and existing financial events; a constrained limit-control projection, not a second financial ledger.

Use SQL Server `bigint` for persisted SubClaim references, `decimal(18,2)` for USD amounts, `datetimeoffset(7)` UTC for recorded times, date/time-zone-aware effective periods, restrictive FKs, scoped unique keys, and optimistic concurrency for drafts/projections. Do not cascade-delete rules, versions, claims, reserves, history, or consumption evidence. Inspect deployed schema and reconcile legacy identities/history before any future DDL.

An immutable occurrence-binding header owns each complete snapshot revision; a concurrency-protected current pointer selects it. Rebinding includes previously consumed capacity and commitments, never fresh empty pools that make paid coverage available again.

## 9. Administration UI design

Proposed navigation (not implemented):

```text
Administration
  Claims Rules Administration
    Coverage Programs
    Feature Creation Rules
    Reserve Templates
    Coverage Limits
    Payment Validation Rules
    Rule History
```

All screens share program, version, jurisdiction, policy form, effective interval, status, search, and history filters.

| Screen | Key fields and interactions |
|---|---|
| Coverage Programs | Program code/name, line/use class, jurisdiction/time zone, TLC class/capacity, policy forms, policy-evidence requirements, release mode; version list and completeness checklist |
| Feature Creation Rules | Role/event/known-fact conditions, injury/property creation unit, canonical coverage outputs, priority, cause alternatives; preview a multi-person/property FNOL |
| Reserve Templates | Coverage/layer, indemnity/expense amounts and currency, selectors, limit conflict messages; show both categories and setup provenance |
| Coverage Limits | Regulatory reference versus policy amount source, split/CSL/person-layer editor, injury/death variants, pools and member coverages, expense erosion, endorsements, sublimits, layer dependencies |
| Payment Validation Rules | Check type, execution stages, target cap/pool, dependencies/offset prerequisites, blocking message; simulate paid/held/proposed amounts |
| Rule History | Actor/timestamp, effective dates, change reason, before/after diff, approval/publication/retirement, source references; drill into affected versions and decision traces |

Version actions: Create Draft, Copy Version, Validate, Simulate, Submit for Approval, Publish/Schedule, Retire Prospectively. No Delete action, including drafts. Published payloads are read-only; edits create a new version. Require ChangeReason on every change and dates on every governed configuration record. Display template values separately from actual feature reserve balances.

Before publication show missing facts/templates, ambiguous selectors, policy/regulatory discrepancies, affected programs/loss dates, simulated output diff, and required approvals. Editor cannot approve their own version. View-only users cannot mutate via routes/API even if the menu is hidden. Stale editors receive a conflict with a reload/diff option.

Claim review displays candidate person/item, coverage/layer, verified limits, reserve defaults, matched rules, decision status, and duplicate/existing feature indication. Payment UI displays distinct reserve availability and remaining coverage capacity, all failed checks, and Basic/APIP readiness. Keyboard navigation, labeled fields, accessible validation summaries, and paged history are required.

## 10. Audit design

Every program, version, rule, condition, output, template, limit/pool definition, and validation definition carries **CreatedBy, CreatedDate, ModifiedBy, ModifiedDate, EffectiveDate, ExpirationDate, ChangeReason**. Child dates are constrained within the owning version and evaluated explicitly. Initial Modified fields equal Created fields. Null expiration means no scheduled end, not unknown.

Every draft edit and lifecycle operation appends a `RuleHistory` event with stable record/version identity, actor, recorded UTC time, business-effective interval, reason, before/after content, manifest hash, and approval reference. Published payloads cannot be overwritten. Retirement is an append-only effective-dated lifecycle event; it stops future unbound selection without invalidating pinned claims. Rule and history physical deletion is prohibited, including application, administrative, and cascade paths.

Evaluation evidence stores exact matched rule versions, input facts needed to reproduce the decision, policy references, result/checks, selected templates/limits, engine version, and apply/financial references. Protect claim-sensitive evidence with claim access controls, minimize personal data, and use opaque exposure IDs instead of copying names or medical narratives. Restricted retention/legal-hold policy and audited access must be approved before release.

Failed/blocked financial attempts and engine failures are recorded explicitly with correlation IDs and useful user-facing reasons; a failed transaction cannot leave successful apply evidence. Persist failure evidence separately after rollback when storage is available; if audit persistence is unavailable, fail closed and report the incident rather than imply success.

## 11. Testing strategy and release gates

Use deterministic unit fixtures for every matrix row and exact money boundary. SQL Server integration tests must prove uniqueness, isolation, rollback, same-person/occurrence/CSL concurrency, and immutable history; InMemory tests do not prove these controls. UI tests cover drafting/publishing, simulation, stale edits, accessible validation, and FNOL candidate/payment explanations.

Essential scenarios:

- Multiple injured persons receive separate coverage features; a damaged bicycle and its injured rider produce distinct exposures.
- Draft retry/conversion/reorder preserves `SubClaimId` and all reserve/payment references; no duplicate feature or setup.
- Equal-priority exclusive overlap, missing program/template/policy facts, unknown cause, and cyclic layer prerequisites cannot auto-apply.
- Exact 25/50, 50/100, PD 10,000, PIP 50,000, OBEL 25,000, requested APIP 150,000, and CSL boundary tests, including one cent above.
- APIP cannot use another person's Basic exhaustion or approved-but-unissued Basic payments; Basic/APIP split and reversal exceptions are traceable.
- Same-person aggregation and simultaneous multi-feature approvals/issues cannot breach shared caps.
- Rule changes, retirement, legal effective-date boundary, loss-date corrections, and rebind do not silently alter existing financial commitments.
- Rule-history immutability and unauthorized edit/publish/delete attempts are enforced on server paths.
- Ledger/projection reconciliation excludes month-end snapshots; pending and approval never count as paid.
- TLC pre/post-March-1-2026 legal reference scenarios do not retroactively reduce verified $200,000 policy coverage.

Release requires Claims/Finance/Compliance sign-off, trusted actor and server permission enforcement, approved reserve amounts/hold semantics, stable exposure mapping, verified deployed schema, reconciled financial history, shadow comparison, and a program-scoped pilot. See the [specification](../specs/002-claims-rules-administration/spec.md) for measurable acceptance cases.

## 12. Open decisions and scope exclusions

Before implementation approve: program/form authority; TLC subclasses/transitions; mixed injury/death pool treatment; current SUM elections/offsets; APIP/OBEL benefit eligibility; expense erosion; template amounts; approval holds; valid limit restoration; trusted actor/approval integration; rebind rules; and audit retention.

No replacement FNOL wizard, payment network, full policy administration system, arbitrary scripting platform, separate financial ledger, migrations, or application implementation is delivered here. Identity/access infrastructure and initiative 001's accounting work are dependencies, not assumed completed capabilities. This design defines their integration contracts without implementing them.
