# 002-Claims-Rules-Administration: Specification

## Status and objective

**Proposed design only, November 25, 2026.** No code, database scripts, migrations, or deployment changes are authorized by this document. Implementation tasks remain future, gated work.

Provide effective-dated, auditable claims configuration for auto feature creation, reserve defaults, coverage limit validation, and payment validation across NY private passenger auto, NY TLC, commercial auto, and future policy programs.

The [design assessment](../../docs/ClaimsRulesAdministration.md) is the evidence and regulatory reference source. The [data model](data-model.md) defines persistence/transaction contracts; [tasks](tasks.md) defines future dependencies.

## Current-state baseline

The current FNOL wizard opens manual feature dialogs from driver, passenger, third-party, and property paths. Coverage labels and limit strings are hardcoded; initial reserve amounts are entered manually. Current SubClaim saves preserve persisted `SubClaimId` and existing financial values, while claimant/vehicle/property child rows are still recreated. Stable exposure identity is not yet established.

The current payment service creates Pending, approves, and issues transactionally with one reserve-to-paid posting at issue. Approval currently does not hold capacity. Older BRD/financial assessment payment duplication statements describe a prior baseline. Full coverage caps, person aggregation, APIP sequencing, CSL pools, rules administration, trusted actor controls, and reconciled deployed ledger compatibility are not established by this review.

## Scope

### In scope for the future initiative

- Complete versioned coverage programs, four rule types, typed conditions, simulation, approval/publication/retirement, and history.
- Stable person/property exposure contracts and rules-driven feature bindings without replacing existing SubClaim identity.
- Verified policy coverage snapshots, split/CSL/person-layer caps, explicit expense terms and benefit prerequisites.
- Atomic/idempotent template setup using the existing financial domain.
- Payment checks at entry, approval, and issue, with shared-capacity concurrency and traceability.
- Six administration areas, operational explanations, testing, controlled pilot, and rollback design.

### Not delivered / excluded

- Application code, DDL, migrations, rule seed execution, or database inspection.
- Replacement of the FNOL/claim workflow or current payment instruments.
- A duplicate financial ledger or full policy issuance/rating platform.
- Universal legal adjudication, automatic fault/serious-injury decisions, policy coverage invention, or arbitrary scripts.
- Payment network integration and unrelated cleanup.

Identity/access infrastructure and financial initiative 001 are external prerequisites; their required integration controls are specified here.

## Users and control boundaries

| Persona | Permitted design behavior |
|---|---|
| Claims Rules Viewer / Auditor | View published/draft configuration as authorized, history, and permitted decision evidence |
| Claims Rules Editor | Draft/copy/edit, validate, simulate, submit; cannot self-approve or mutate published content |
| Claims Rules Publisher | Independently approve and publish/schedule/retire within program authority |
| Claims Adjuster | Review candidates, apply permitted actions, inspect coverage/reserve explanations; cannot edit rules |
| Finance / Compliance owner | Approve accounting/capacity semantics and legal/policy rule references before activation |

All permissions must be enforced by the server. Trustworthy actor attribution is mandatory; client-supplied names, `system` labels, or stored role fields alone do not satisfy it.

## Functional requirements

### Program selection and versioning

- **CRA-001:** Maintain explicit program/jurisdiction/use/form scope, TLC subclass/capacity, time zone, and required policy facts. Never default an unknown TLC/commercial program to private auto.
- **CRA-002:** Publish complete immutable version manifests containing all four rule types, canonical coverages, and required dependencies. Unsupported engine schema versions cannot publish.
- **CRA-003:** Select exactly one published version by verified program/form and loss effective date, with `[EffectiveDate, ExpirationDate)` semantics. Reject ambiguous matches; missing facts return ReviewRequired.
- **CRA-004:** Pin the version, manifest hash, and verified policy evidence to the occurrence. Subsequent saves, feature additions, reopening, publication, and retirement cannot silently reselect.
- **CRA-005:** Policy/claim correction requires an audited whole-occurrence rebind with impact analysis of all features, pools, paid charges, and holds. Preserve original snapshots and decision evidence, carry forward existing capacity consumption, and switch the complete active binding revision atomically.
- **CRA-006:** Effective-dated regulatory floors and actual payable policy limits must be distinct. Lower regulatory minimums cannot reduce an existing policy snapshot.

### Feature creation

- **CRA-010:** Support the entire feature matrix in the [design](../../docs/ClaimsRulesAdministration.md#required-feature-rules): insured driver -> Basic PIP; insured passenger/pedestrian/bicyclist injury -> Basic PIP and BI; third-party driver/passenger injury -> BI; pedestrian/bicyclist/third-party vehicle/other property damage -> PD; insured vehicle damage -> Collision or Comprehensive by cause and verified policy.
- **CRA-011:** Create one feature per canonical coverage per stable injured-person or damaged-item exposure within an occurrence. Injury and property exposures are distinct. A verified APIP layer may create its own person feature, blocked until Basic exhaustion.
- **CRA-012:** Union feature outputs and deduplicate by occurrence/exposure/coverage, not names, list order, UI `Id`, or mutable persisted claimant/property row IDs.
- **CRA-013:** Use persisted `SubClaimId` (`bigint`/`long`) as the only feature database identity. Preserve existing feature numbers, reserves, payments, and history references on draft/save/conversion/reorder. Reject cross-FNOL or duplicate persisted IDs.
- **CRA-014:** Preview and explain candidates at the existing FNOL review boundary. Unverified coverage or unknown/conflicting vehicle cause is ReviewRequired, not automatic entitlement, denial, or two physical-damage features.
- **CRA-015:** Applying approved candidates revalidates server facts and creates features, coverage bindings, reserves, setup events, and success provenance atomically and idempotently. Missing prerequisite configuration cannot produce partial success.
- **CRA-016:** Reconcile manual/legacy features only by verified binding. An omitted or no-longer-matching persisted feature is retained and surfaced for explicit review, never auto-deleted or financially reset.

### Reserve templates

- **CRA-020:** Every supported coverage/layer has both indemnity and expense defaults, currency, selector, and common audit/effective fields.
- **CRA-021:** Zero is a deliberate valid default; missing amounts/templates are errors. Negative amounts and unresolved category mappings cannot publish or auto-apply.
- **CRA-022:** Setup uses existing Reserves and ReserveHistory, keyed once per feature/category/currency; actual financial history records applied rule/template/version and reason.
- **CRA-023:** Template publication does not adjust existing reserves. Subsequent adjustments follow the financial posting contract and authority checks.
- **CRA-024:** Validate default estimates against applicable limit/expense terms. Reject conflicts or route approved explicit exceptions for review; do not silently cap/clamp amounts.

### Coverage limits

- **CRA-030:** Support numeric split BI injury 25/50, death 50/100, PD 10,000, UM 25/50, separately configured SUM including 25/50, Basic PIP 50,000, and optional OBEL 25,000. Actual policy limits may be higher; optional coverages require policy evidence.
- **CRA-031:** Support the requested TLC program: Basic 50,000 plus APIP 150,000 per eligible person, derived total 200,000. Also support effective-dated current TLC regulatory references, including the March 1, 2026 PIP change to 100,000. Do not label 200,000 as a universal current statutory minimum.
- **CRA-032:** Support split per-person/per-occurrence limits, per-person benefit layers, PD occurrence limits, and identified CSL shared pools/member coverages with explicit expense erosion and optional subcaps.
- **CRA-033:** Death is a BI limit variant, not additional feature entitlement. Mixed injury/death automated payments require approved pool/nested-cap terms; otherwise ReviewRequired with issue blocked.
- **CRA-034:** Basic, APIP, and OBEL caps are person-specific; total layered displays are not additional payable pools. TLC class/capacity and actual forms control applicable coverage.
- **CRA-035:** Policy/election/benefit/deductible/offset/territorial facts and loss-date evidence must be represented or marked unknown. A numeric cap alone is insufficient eligibility validation.

### Payment validation

- **CRA-040:** Evaluate every applicable person, occurrence, benefit/layer, and CSL check. BI feature checks must also aggregate the same person's related features; PD and CSL checks span all participating features.
- **CRA-041:** Entry/preview is advisory; approval and issue use authoritative server facts. Revalidate coverage approval/denial, authority, amount, reserve availability, and bound limits at issue.
- **CRA-042:** Use one canonical payment amount; reconcile charge allocations to that amount. Issued charges, valid linked restorations, and other approved unissued commitments participate in capacity checks. Pending/approved are not Net Paid.
- **CRA-043:** Recommended approval holds consume available reserve and coverage capacity, not outstanding reserve or paid. At issue exclude the current payment's own hold and atomically replace it with paid charge; cancellation releases holds without paid impact. Finance approval is required before introducing this hold behavior.
- **CRA-044:** APIP payments are blocked until the same eligible person's Basic issued qualifying consumption reaches its verified Basic limit. Another person's payments, pending/approved Basic, outside-limit expenses, or reserve balance cannot establish exhaustion.
- **CRA-045:** Boundary-crossing Basic/APIP requests require an explicit split: issue Basic remainder, then revalidate a separate APIP request. Do not auto-switch layer or double pay. OBEL requires Basic exhaustion plus verified election/eligible benefit category.
- **CRA-046:** Validate CSL against a single shared pool; one payment charge must not be multiplied by the number of member coverages or features.
- **CRA-047:** Serialize capacity operations across every affected person/occurrence/CSL pool and reserve. Concurrent approvals/issues, retry, or stale UI cannot exceed a cap or double post.
- **CRA-048:** Limit consumption is not automatically financial Net Paid. Recovery/reimbursement does not restore limits unless terms explicitly permit a linked restoration. Permitted voids preserve financial and capacity evidence; Basic reversal after APIP use requires a visible dependency exception.
- **CRA-049:** Claim-level payments that lack required person/property/coverage allocation cannot bypass caps; block until reconciled binding/allocation is supplied. Preserve legitimate outside-limit claim expense behavior under explicit rules.

### Engine, UI, and audit

- **CRA-050:** Use typed, bounded conditions and registered check types; prohibit executable admin expressions. Unknown required facts produce ReviewRequired.
- **CRA-051:** Feature matches are additive; reserve/limit matches use explicit priority with ties treated as conflicts; payment checks are conjunctive. Publication and runtime detect missing/conflicting rules and cycles.
- **CRA-052:** Store engine/input/manifest hashes, exact matched IDs/versions, proposed/applied actions, amounts/scopes, outcomes, errors, and policy/financial references for reproducible decisions.
- **CRA-053:** Design Claims Rules Administration with Coverage Programs, Feature Creation Rules, Reserve Templates, Coverage Limits, Payment Validation Rules, and Rule History. Provide validate/simulate/diff/approval/publish/retire actions and accessible error summaries.
- **CRA-054:** All governed configuration records include CreatedBy, CreatedDate, ModifiedBy, ModifiedDate, EffectiveDate, ExpirationDate, ChangeReason. Require reasons for draft changes and lifecycle actions. Published payloads and all history are immutable; no physical deletion, including drafts.
- **CRA-055:** Record draft changes, approvals, publications, retirements, and failed/blocked evaluations explicitly. Never return Allowed or successful apply on engine/audit/storage failure.
- **CRA-056:** Cache by immutable version ID/hash, not global latest rule. Preview staleness checks and bounded condition depth/count prevent stale/unsupported evaluation.
- **CRA-057:** Protect configuration operations and sensitive evaluation evidence with server authorization and retention/legal-hold policy; editor/publisher separation is mandatory.
- **CRA-058:** Keep RuleHistory as configuration history and ReserveHistory as the initiative-001 financial ledger. Limit charge records are linked controls/projections, not a separate accounting source.

## Acceptance and test strategy

All examples are USD at cent precision, using approved synthetic policy/eligibility fixtures. These are required future tests, not claimed executed tests.

| ID | Scenario and required result |
|---|---|
| AT-01 | One insured driver, two insured passengers, one pedestrian, one bicyclist, one third-party driver, and one third-party passenger injured: produce 11 required matrix features (1 + 4 + 2 + 2 + 1 + 1) before optional layer rules. |
| AT-02 | Two distinct bicycle-property items plus one third-party vehicle and one fence damage: four PD features; owner/person names or IDs shared with injury exposures do not deduplicate the items. |
| AT-03 | Insured collision cause produces only Collision; covered non-collision cause produces only Comprehensive; unknown cause produces ReviewRequired and neither auto-applied feature. Absent policy coverage cannot be invented. |
| AT-04 | Repeat draft apply, reorder, convert, and retry after lost response: same persisted feature/reserve IDs and numbers, one setup per category, unchanged existing financial references/values. Cross-FNOL/duplicate feature IDs reject atomically. |
| AT-05 | Indemnity 1,000/expense 250 template creates two balances and two setup events; explicit zero/zero creates tracked zero setup; absent template blocks apply; later 2,000/500 publication does not reset existing balances. |
| AT-06 | BI person used 24,999.99 with proposed 0.01 passes at 25,000; 0.02 blocks. Same-person usage on two related features is combined. |
| AT-07 | BI occurrence used 49,999.99: 0.01 passes, 0.02 blocks even when each person has capacity. Approved holds are included, pending requests are not. |
| AT-08 | Pure-death approved fixture uses 50,000/person and 100,000/occurrence: exact caps pass, one cent over blocks; no separate injury-plus-death entitlement. Mixed cases without approved terms require review. |
| AT-09 | PD used 9,999.99 across vehicles/property: 0.01 passes, 0.02 blocks. Multiple damaged items do not each receive 10,000 occurrence capacity. |
| AT-10 | Verified UM and separate SUM 25/50 fixtures validate exact person/occurrence caps. Missing SUM election/offset evidence requires review rather than defaulting to UM/SUM interchangeability. |
| AT-11 | Person A Basic used 49,999.99: APIP 0.01 is blocked. At Basic issued 50,000, APIP is eligible up to 150,000, including holds; 150,000.01 blocks. Person B remains blocked until B's own Basic exhausts. |
| AT-12 | Basic remaining 10 with request 20: reject with explicit split requirement. Basic 10 issue followed by APIP 10 revalidation is valid; approved-but-unissued Basic does not unlock APIP. |
| AT-13 | Basic exhausted and OBEL verified with permitted election: 25,000 cap passes, 25,000.01 blocks; missing election or wrong benefit category blocks/requires review. |
| AT-14 | CSL 500,000 with BI issued 300,000 and PD issued 199,999.99: further eligible charge 0.01 passes, 0.02 blocks, irrespective of feature coverage. Expense charges only if configured inside-limit. |
| AT-15 | Two concurrent requests each need final available 10 capacity: at most one can hold/issue 10; no negative pool/reserve or duplicate ledger event, including different features and retried requests. |
| AT-16 | Approve then issue 100: hold is replaced, not counted twice; paid rises once, outstanding reserve reduces once per approved accounting semantics; cancellation releases hold, no paid entry. |
| AT-17 | Recovery does not restore pool automatically. Valid linked restoration follows approved terms. Reverse Basic after APIP usage: preserve evidence and raise dependency exception before further automated layer payments. |
| AT-18 | Split policy and CSL policy remain distinct. Missing claim-level allocations, uncertain person identity, or unclassified payment category cannot bypass required caps. |
| AT-19 | Loss immediately before/at March 1, 2026 selects respective approved TLC reference version; an existing verified 200,000 policy remains 200,000 even after the minimum changes to 100,000. |
| AT-20 | Publish V2, retire V1, add a feature/reopen a V1-bound claim: retains V1 policy/rule snapshot. Explicit rebind compares paid/holds, preserves V1 history, and cannot silently shrink consumed capacity. |
| AT-21 | Equal-priority exclusive overlap, cycle, missing category/template, unsupported operator, malformed limit shape, or unknown program blocks publication/apply with rule-specific reasons. |
| AT-22 | An unauthorized editor cannot publish, self-approve, overwrite published content, or physically delete draft/history using UI or server routes. Every permitted edit has all audit fields and a before/after history event. |
| AT-23 | Stale preview/input/rowversion receives a conflict; failed apply rolls back every feature/reserve/charge/success-evidence write and records failure, never success-shaped fallback. |
| AT-24 | Independently reconcile capacity charges to bound payments/financial events and ledger summaries excluding snapshots. Unknown legacy history is reported, not treated as zero. |

### Validation layers

- Unit tests: every matrix predicate, unknown facts, selection/priority, dates, exact boundaries, aggregation, layer ordering, and error/result shape.
- SQL Server integration tests: restrictive relationships, uniqueness, draft concurrency, shared-pool locks, rollback, retries, lifecycle holds, append-only evidence, and restoration linkage.
- UI/end-to-end tests: all six admin areas, accessible validation, independent approval, simulations/diffs, FNOL review/apply, payment explanations, and unchanged nonfinancial workflow.
- Compliance fixtures: controlling legal/form references and historical/current TLC boundaries; sign-off required before use as production seed data.
- Shadow/pilot: compare configured candidates with approved expected FNOL outcomes and independent financial/capacity arithmetic; every unexplained mismatch blocks auto-apply/issue activation.

## Nonfunctional and operational requirements

- Deterministic evaluation from a bound manifest and known inputs; money uses decimal and explicit currency, never binary floating point.
- Publish bounded rule/condition size and an evaluation timeout; numeric latency/load targets require representative FNOL/payment volume measurement and owner approval before implementation.
- Version cache failure may reload the exact bound manifest; it cannot substitute another version. Storage/engine failure is visible and blocks protected operations.
- Reconciliation and capacity-lock contention/deadlock retries are observable; retries are bounded and idempotent.
- Retention is approved with Finance/Compliance; no physical deletion under ordinary rule administration, including retired versions and drafts.

## Release dependencies and decisions

1. Claims/Finance/Compliance approve template defaults, program classification, policy/form sources, current SUM/OBEL/APIP terms, TLC transitions, mixed-death semantics, and expense erosion.
2. Initiative 001 provides reconciled financial posting/paid/restoration contracts, canonical payment amounts, and deployment compatibility; current partial code alone is insufficient.
3. Trusted actor/server authorization and independent publisher controls are available before enabling administration or auto-issue checks.
4. Stable exposure identity and legacy feature/payment mappings are reconciled; uncertain mappings remain review exceptions.
5. Approval-time holds, cancellation/reversal behavior, rebind governance, retention, and rollout gates are approved.

No live rule publication, migration, implementation, or runtime test execution is part of this design deliverable.
