# Sprint 2B: Auto Feature Rules Specification

> Current implementation: see [administration/evaluation summary](../../docs/ClaimsRulesAdministrationImplementationSummary.md). The specification below remains the broader automatic-feature baseline; do not treat its runtime acceptance cases as completed by the evaluation-only slice.

## Status and scope

Planning only. No code, SQL/migration, seed execution or deployment. See [implementation plan](../../docs/AutoFeatureRulesImplementationPlan.md), [data model](auto-feature-rules-data-model.md), and [tasks](auto-feature-rules-tasks.md).

Future module: Auto Feature Rules Create/Edit/Expire/History/Search/Filter, approved feature-family releases and deterministic FNOL feature generation. Reserve templates/setup, coverage limits and payment validation are excluded.

The parent [rules design](../../docs/ClaimsRulesAdministration.md), [program specification](coverage-programs-spec.md), [program model](coverage-programs-data-model.md) and [BRD](../../docs/ClaimsPlatformBRD_v2.md) are reviewed baselines. Program designs, policy integration, identity and authorization are not assumed already implemented.

## Required matrix

| Exposure role | Positive fact | Canonical outputs |
|---|---|---|
| InsuredDriver | Injury Yes | PIP_BASIC (display/persist PIP) |
| InsuredPassenger | Injury Yes | PIP_BASIC, BI |
| Pedestrian | Injury Yes | PIP_BASIC, BI |
| PedestrianProperty | Damage Yes | PD |
| Bicyclist | Injury Yes | PIP_BASIC, BI |
| BicyclistProperty | Damage Yes | PD |
| ThirdPartyDriver | Injury Yes | BI |
| ThirdPartyPassenger | Injury Yes | BI |
| ThirdPartyVehicle | Vehicle damage Yes | PD |
| OtherProperty | Damage Yes | PD |
| InsuredVehicle | Damage Yes + confirmed Collision + applicable policy presence | COLLISION |
| InsuredVehicle | Damage Yes + confirmed covered non-collision cause + applicable policy presence | COMPREHENSIVE |

All outputs require verified applicable coverage-presence context. No policy entitlement is inferred from program flags. Unknown facts require review; confirmed absence has an explained no-create result. APIP/OBEL/UM/SUM outputs are deferred.

## Functional requirements

### Rules and governance

- **AF-001:** Persist stable rule identity/code/program ownership and typed role/kind, injury/damage positive predicate, allowed cause codes and output coverages; no executable expressions or monetary fields.
- **AF-002:** Support every matrix row and output union across matching rules. Deduplicate by occurrence/exposure/canonical coverage, not name, VIN, feature number, UI Id or matching rule count.
- **AF-003:** Create/Edit/Expire generates immutable staged revisions with CreatedBy, CreatedDate, ModifiedBy, ModifiedDate, EffectiveDate, ExpirationDate, ChangeReason and shared history. Preserve original creation fields and all predecessors.
- **AF-004:** No physical deletion of rule headers/revisions/outputs/releases/history or implicit deletion of generated features. Expiry is prospective and staged until approved release; UI/API clearly distinguishes pending changes from runtime effect.
- **AF-005:** Approved feature releases are self-contained immutable, independently reviewed, complete for supported matrix cases and scoped by programme/loss interval. They are not full four-family ClaimRuleSetVersion manifests.
- **AF-006:** Validate role/kind/output legality, required status, program capability compatibility, matrix completeness, date intervals, duplicate contradictory predicates and physical-damage exclusivity. Priority cannot suppress additive PIP/BI outputs.
- **AF-007:** Release replacement/retirement is serialized, nonoverlapping and append-only. Staged edits and expiry do not mutate previous release hashes or claim bindings.

### Facts, identity and policy presence

- **AF-010:** Add durable ClaimExposure identities to person/item intake/save/reload/edit paths, preserving them despite replacement of claimant/vehicle/property database child rows.
- **AF-011:** Exposures are occurrence/FNOL-scoped; ownership/occupancy links are explicit. Same-name people and multiple items owned by one person remain distinct unless a verified same-person/item association exists.
- **AF-012:** InjuryStatus and DamageStatus are Yes/No/Unknown with provenance. Positive injury does not require medical text, and positive property damage does not require a nonzero estimate. Missing legacy booleans cannot automatically become confirmed No.
- **AF-013:** Normalize approved claimant aliases and confirm actual driver/passenger roles; vehicle Owner, absent InjuredParty, global HasInjuries and name/VIN equality cannot manufacture role or injury.
- **AF-014:** Capture confirmed per-insured-vehicle physical-damage cause codes. Snow/Wet road/Red Light raw values and weather/narrative do not alone select Collision/Comprehensive.
- **AF-015:** Require verified program and applicable coverage presence with policy/evidence/version/verifier provenance. Minimal evidence has no numeric limits or payment decisions; current Policy/Program flags alone are insufficient.
- **AF-016:** Preserve `SubClaimId` as long persisted identity: zero means new, negative rejects, positive requires FNOL ownership/request uniqueness. Generated features preserve existing display numbers/financial references.

### Evaluation, binding and saves

- **AF-020:** Use one deterministic server engine; modal callbacks may request preview but cannot independently insert features or decide policy coverage.
- **AF-021:** Select exactly one approved feature release by explicit verified programme/loss date, inclusive start/exclusive end in the approved time zone. Unknown date/program or ambiguous/missing release returns review, not latest/private-auto fallback.
- **AF-022:** Pin release/program/loss/policy evidence at first successful automatic apply. Later saves/conversion/additions/reopening use that binding; changed binding facts require explicit review rather than automatic reclassification.
- **AF-022A:** Allow supplemental immutable coverage-presence evidence for newly added exposures only against the same bound verified policy identity/version/program/loss. It cannot overwrite earlier evidence or change existing feature bindings.
- **AF-023:** Pure preview returns exposure/coverage candidate, exact matched rule revisions, presence/cause decisions, AlreadyExists/NoMatch/ReviewRequired/Blocked explanations, input/release hashes and stale-token information.
- **AF-024:** Server apply reloads authoritative confirmed facts, validates identity/hash/concurrency and reconciles only verified feature bindings. Missing legacy identity returns review, not name-based merge/duplicate creation.
- **AF-025:** Save FNOL, replaceable children, exposure links, generated features/bindings and success evaluation in one transaction with operation replay/uniqueness/concurrency protection. A failed automatic apply leaves no partial FNOL conversion or generated features.
- **AF-026:** Draft save may record incomplete facts/evaluation with no partial automatic feature set; existing manual paths remain separate. Completed save in an enabled automatic scope requires Ready evaluation. Disabled scopes retain current manual workflow; engine errors never silently succeed via fallback.
- **AF-027:** Existing/omitted/no-longer-matching/closed features remain intact and yield explicit discrepancies; never auto-delete, renumber, reopen, reseed or duplicate. Claimed exposure removal with referenced features requires review.
- **AF-028:** Preserve valid explicit assignment; proposed newly generated unassigned features require Claims approval and visible ordinary assignment follow-up, not a new assignment engine/fake adjuster.

### Scope isolation and production controls

- **AF-030:** Auto-generated feature requests cannot supply reserve/paid/recovery amounts, coverage limit text/values or payment rules. Required SubClaim numeric zeros are compatibility initialization only.
- **AF-031:** Exclude newly generated features from reserve seeding/materialization and financial workflow side effects. Auto-only actions create/change zero reserve/history/payment/template/limit records and preserve existing financial fields.
- **AF-032:** Existing manual feature/reserve flows retain intended behavior and financial references; directly dependent coverage labels/mappings support Collision/Comprehensive without creating limit defaults.
- **AF-033:** Reuse nonfinancial workflow/letter effects only for genuinely new features; retry does not duplicate instances/jobs and failures/warnings are explicit under the approved contract.
- **AF-034:** All administration, independent release review and claim apply paths enforce server authorization/trusted actors and approved antiforgery. Rule edits require concurrency token and stable operation key; no client actor strings.
- **AF-035:** Bounded search/filter/history/preview, distinct loading/error/empty states, accessible summaries and immutable version diffs are required. No successful empty result on engine/persistence failure.
- **AF-036:** Decision evidence records minimal role/status/cause/opaque exposure facts, policy verification references, release/engine/input hashes, created/reused feature IDs and actor/time/reason; no duplicated medical narratives or personal identifiers.

## Acceptance and testing

Future tests; not claimed executed in this planning deliverable.

| ID | Scenario and exact expected outcome |
|---|---|
| AFB-01 | InsuredDriver injured Yes: one PIP feature; No: none; Unknown: review. No injury description is required for the Yes result. |
| AFB-02 | One injured InsuredPassenger: PIP + BI; two distinct injured passengers with the same name: four features and distinct exposure keys. |
| AFB-03 | Injured pedestrian: PIP + BI; pedestrian with two confirmed damaged items: two distinct PD features, independent of injury status. |
| AFB-04 | Injured cyclist with one damaged bicycle: PIP + BI + PD (three features, separate person/item keys). |
| AFB-05 | Injured third-party driver: BI; injured third-party passenger: BI; ownership alone produces no injury feature. |
| AFB-06 | Two damaged third-party vehicles and two other damaged property items: four PD features, no injury BI absent injury. Zero item estimate does not suppress a confirmed damage fact. |
| AFB-07 | Damaged insured vehicle + confirmed collision + verified Collision present: one Collision; confirmed covered non-collision cause + Comprehensive present: one Comprehensive. |
| AFB-08 | Unknown/contradictory cause, Snow/Wet road without confirmed mechanism, or conflicting physical-damage outputs: review and neither auto-applied physical feature; never both for the same damage exposure. |
| AFB-09 | Required coverage Unknown: review. Absent: explained no-create. Program SupportsNyPip alone or arbitrary client presence assertions cannot create a PIP feature. |
| AFB-10 | Two additive matching rules propose PIP for one exposure: one feature with both rule matches in evidence; an additional BI match still creates BI. |
| AFB-11 | IVD/IVP/PED/BYL/TPD/TPP aliases normalize when verified; ambiguous Owner-as-TPD or missing occupancy link is review, not guessed driver/person association. |
| AFB-12 | Save draft, reload, rename/reorder parties/items and convert: stable exposure/SubClaim/reserve/payment IDs and existing feature numbers; no second automatic feature or reassignment by name. |
| AFB-13 | Injury Yes with optional text empty survives draft reload as Yes; legacy unknown booleans and conflicting global/item flags remain visible, not default false/true. |
| AFB-14 | Manual feature already has verified same exposure/coverage: reused ID, no duplicate/reseed. Unbound same-name legacy feature: review, no automatic association. |
| AFB-15 | Duplicate persisted IDs, cross-FNOL exposure/SubClaim IDs, negative IDs or ambiguous missing keys reject without partial writes. UI-local Id can be nonzero on a genuinely new feature. |
| AFB-16 | Same operation replay after lost response: original result and IDs, no new features/evaluation/effects; same key with different request rejects. Concurrent applies for the same exposure/coverage create at most one feature. |
| AFB-17 | Changed fact/release/policy hash or stale FNOL token after preview: conflict, no apply; fresh reevaluation is required. |
| AFB-18 | Feature/evidence insertion failure during completion rolls back header conversion, child/exposure writes and generated rows; no successful feature-created audit remains. |
| AFB-19 | Incomplete draft records ReviewRequired and no partial automatic feature set; enabled completed submission is blocked until Ready. Disabled programme retains manual completion; engine failure in enabled scope never becomes manual success. |
| AFB-20 | Auto-only creation of every matrix feature produces zero new/changed Reserves, ReserveHistory, Payments, template or limit records; existing financial fields/IDs are exactly unchanged. |
| AFB-21 | Existing manual feature creation with its explicit reserve entry still behaves as before; automatic features are not included in its seeding category queries/writes. |
| AFB-22 | Expire/edit staged rule: one attributable revision/history, clear PendingRelease status; previous manifest unchanged. Independently approved replacement affects only eligible unbound loss windows. |
| AFB-23 | Loss immediately before/at release/program end resolves correct historical/no-applicable release result. Bound draft/conversion/additional feature retains its originally approved manifest. |
| AFB-24 | Rule programme isolation: identical party facts in programmes A/B use only their approved releases; unknown programme never falls back to NY_STANDARD_AUTO. |
| AFB-25 | Omitted/closed/no-longer-matching feature or exposure removal retains ID/financial relationships and shows review discrepancy; no auto-delete/reopen/renumber. |
| AFB-26 | Viewer cannot edit/apply/release, editor cannot self-approve, missing trusted identity fails; direct SQL application deletion/history overwrite and unaudited rule mutations reject. |
| AFB-27 | Search/filter/pagination and all six admin functions work with expired/staged/released visibility, exact diffs and accessible errors. Failed queries do not appear as empty success. |
| AFB-28 | New unassigned automatic feature is visibly unassigned under approved baseline; no fake actor/adjuster. Repeated save does not duplicate required nonfinancial workflow/letter side effects. |
| AFB-29 | Add a newly reported injured passenger to a bound draft with supplemental verified presence under the same policy version: create PIP + BI using the pinned release, leaving prior evidence/features unchanged. Changed policy identity or correction of existing-feature evidence requires review, not silent rebind. |

Unit tests exercise matrix/facts/aliases/unions/effective selection. SQL Server integration tests prove aggregate atomicity, restrictive relationships, uniqueness/locks/replays and audit permissions. API/UI tests prove review/apply/governance/error behavior. Shadow fixtures compare exact expected feature identities/counts and financial non-effects, not merely successful HTTP status.

## Release dependencies

Sprint 2A readiness, approved matrix and scope refinement, durable fact/identity round-trip, confirmed program/policy presence/cause, trusted actors, independent feature-release review, safe aggregate save boundaries and proven feature-only financial isolation are mandatory.

Full financial-001 ledger readiness is not required to post no financial effects, but no financial capability may be enabled without its parent gates. If existing infrastructure forces monetary side effects, automatic creation stays disabled until the narrowly scoped separation is verified.
