# Sprint 2B: Auto Feature Creation Rules Implementation Plan

> Implementation update: [administration and evaluation-only delivery](ClaimsRulesAdministrationImplementationSummary.md) implements the approved four-table refinement. The automatic feature creation, approved releases, exposure/policy bindings and FNOL apply design below remains future work; none is enabled by this delivery.

## 1. Status and objective

**Planning only, November 25, 2026.** No application code, schema scripts, migrations, seeds, database access or deployment is delivered. The future production component automatically creates features/SubClaims from verified program, party role, injury, damaged-item and physical-damage cause facts.

Scope is exclusively **Feature Creation Rules**. Reserve templates, reserve initialization, numerical coverage limits, payment validation, APIP exhaustion and OBEL elections are not implemented by this slice.

Deliverables:

- [Specification](../specs/002-claims-rules-administration/auto-feature-rules-spec.md).
- [Data model](../specs/002-claims-rules-administration/auto-feature-rules-data-model.md).
- [Tasks and sequence](../specs/002-claims-rules-administration/auto-feature-rules-tasks.md).

All proposed behaviors and schema refinements require owner approval before implementation.

## 2. Reviewed requirements and current evidence

Reviewed [ClaimsRulesAdministration.md](ClaimsRulesAdministration.md), [Coverage Programs specification](../specs/002-claims-rules-administration/coverage-programs-spec.md), [Coverage Programs model](../specs/002-claims-rules-administration/coverage-programs-data-model.md), [ClaimsPlatformBRD_v2.md](ClaimsPlatformBRD_v2.md), and current FNOL, claimant and feature code.

Sprint 2A is a design, not verified implemented infrastructure. Its program catalogue, trusted actor/access controls and audited writer are release prerequisites. Its five capability declarations do not prove policy coverage.

| Area | Current evidence | Required planning response |
|---|---|---|
| Intake | [FnolNew.razor](../Components/Pages/Fnol/FnolNew.razor#L516) gathers step data and calls completed save; draft and completed paths persist the aggregate. | Keep five steps and the review boundary. Add a central server evaluation/apply operation, not independent rule engines in each modal. |
| Driver injury | [Driver step](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L709) returns injury details only when its injury selection is true. [Persistence](../Services/DatabaseClaimService.cs#L891) currently derives driver HasInjury from nonempty InjuryType. | Round-trip explicit Yes/No/Unknown injury status. Empty optional medical text cannot change an affirmative injury to false. |
| Passenger/other parties | [Domain parties](../Models/Claim.cs#L302) carry WasInjured; [claimants](../Services/DatabaseClaimService.cs#L1410) map IVP/TPP/PED/BYL/OTH roles. [Third-party intake](../Components/Pages/Fnol/FnolStep4_ThirdParties.razor#L493) opens manual feature creation for non-property additions, even without injury. | Normalize typed facts; no BI from a generic "party added" event. Preserve manual additions separately. |
| Vehicle occupants | [Claimant persistence](../Services/DatabaseClaimService.cs#L1307) defaults missing InjuredParty and maps Owner/Driver to TPD. [Add Injured Party](../Components/Modals/AddInjuredPartyModal.razor#L167) starts a Passenger shape without preserving the supplied vehicle association in that method. | Explicit person role and stable vehicle relationship are prerequisites. Ownership is not proof of driving or injury; do not inherit guessed roles into automation. |
| Property/vehicle damage | [VehicleInfo](../Models/Claim.cs#L177) has IsDamaged. [PropertyDamage](../Models/Claim.cs#L391) represents items but has no stable persisted exposure key or explicit damage-status field. | Each damaged item needs its own durable key and confirmed status; owner name/global HasPropertyDamage/estimated amount are not the item identity or positive-damage test. |
| Physical cause | [Cause dropdown](../Components/Pages/Fnol/FnolStep1_LossDetails.razor#L191) contains Snow, Wet road and Red Light. | These are not a reliable Collision/Other-Than-Collision classification. Capture a confirmed physical-damage cause code per insured vehicle; do not infer it from weather/text. |
| Policy facts | [Policy model](../Models/Policy.cs#L3) contains policy dates/vehicles, not verified coverage-presence/program facts. [PolicyMapper](../Services/PolicyMapper.cs#L14) snapshots policy header data. | Add a minimal verified program/coverage-presence contract with provenance, not a coverage-limits module or hardcoded coverage assumptions. |
| Feature identity | [SubClaim model](../Models/Claim.cs#L251), [save validation](../Services/DatabaseClaimService.cs#L502) and [reconciliation](../Services/DatabaseClaimService.cs#L1530) preserve long SubClaimId and existing numbers/financials. | Preserve this contract and add exposure/coverage uniqueness; never use UI Id, name or list position as a database identity. |
| Recreated children | [ClearRelatedEntitiesAsync](../Services/DatabaseClaimService.cs#L478) recreates claimants/vehicles/property rows; [feature claimant linking](../Services/DatabaseClaimService.cs#L1614) uses names. | Durable exposure IDs survive child replacement and must round-trip through editing/reload; generated features cannot use name-based maps. |
| Save side effects | [Feature save](../Services/DatabaseClaimService.cs#L1625) seeds reserves for new features, queries categories and catches failures; workflow initialization follows. Aggregate save has multiple SaveChanges without an evident encompassing transaction. | Define one feature-only atomic boundary; exclude automatic features from reserve seeding, preserve manual behavior, and make required automatic-save failures visible. |

The [identity note](SubClaimIdentityPreservation.md) marks its older delete/recreate SubClaim analysis as historical. Current [identity tests](../Tests/ClaimsPortal.Tests/DatabaseClaimServiceTests.cs#L137) are the relevant contract.

## 3. Feature-only boundary and parent-design refinement

The parent initiative's complete four-family manifest and feature-plus-reserve apply transaction are future end-state requirements. Sprint 2B explicitly narrows them:

- Publish a **feature-family-only release**, clearly typed as such; never label it a complete ClaimRuleSetVersion ready for financial use.
- Retain the parent concept of stable exposure identity, effective-dated immutable configuration, loss-date selection, pinned releases and audit.
- Auto-created SubClaims have no financial posting on creation. Existing required numeric fields remain compatibility zero values, not approved reserve estimates. No Reserves, ReserveHistory, Payment, or coverage-limit rows are created or changed by automatic feature actions.
- Existing manual feature creation/reserve behavior remains unchanged. The generated path must not take user-supplied financial values or enter the existing reserve-seeding branch.
- Later full manifests may compose the approved immutable feature release through a versioned adapter, without creating a second feature-definition source or rewriting old release history.

This refinement must be approved before implementation. No accounting or payment readiness is claimed, and existing payment eligibility behavior is not replaced here.

## 4. Required rule matrix

Use canonical engine codes and approved persistence/display mappings. Basic PIP engine code `PIP_BASIC` maps to existing persisted/display `PIP`; BI/PD remain unchanged. Collision/Comprehensive codes require directly related display/workflow compatibility review, not new financial rules.

| Role/item | Required fact | Outputs per exposure |
|---|---|---|
| Insured driver | Injury = Yes | PIP |
| Insured passenger | Injury = Yes | PIP, BI |
| Pedestrian person | Injury = Yes | PIP, BI |
| Pedestrian-owned property item | Damage = Yes | PD |
| Bicyclist person | Injury = Yes | PIP, BI |
| Bicyclist-owned property item | Damage = Yes | PD |
| Third-party driver | Injury = Yes | BI |
| Third-party passenger | Injury = Yes | BI |
| Third-party vehicle item | Vehicle damage = Yes | PD |
| Other property item | Damage = Yes | PD |
| Insured vehicle item | Vehicle damage = Yes, confirmed collision cause, policy coverage present | Collision |
| Insured vehicle item | Vehicle damage = Yes, confirmed non-collision covered cause, policy coverage present | Comprehensive |

Injury and item damage are independent: one injured cyclist with one damaged bicycle produces three features, not a single person-level PD bucket. Two damaged items owned by one person produce two PD features. Vehicle ownership does not produce an injury feature.

Unknown cause or conflicting physical-damage rules returns ReviewRequired; do not create both Collision and Comprehensive for one damage exposure. APIP, OBEL, UM and SUM feature outputs are outside this matrix/sprint.

## 5. Normalized facts and durable identity

Use **ClaimExposure** from the parent logical model, scoped to FNOL and a durable occurrence key. ExposureKind is Person, PropertyItem or VehicleItem. A stable GUID is generated once when an intake object is added and round-tripped through save/reload/edit. Database SubClaim identity remains long.

Add exposure links to replaceable claimant/vehicle/property rows and relevant domain shapes. An injured person, vehicle owner, vehicle driver, passenger and damaged vehicle cannot share a key merely because their names or VIN match. Explicit same-person linkage is a reviewed operation; ownership/occupancy links reference durable keys.

Normalized roles include InsuredDriver, InsuredPassenger, Pedestrian, Bicyclist, ThirdPartyDriver, ThirdPartyPassenger, ThirdPartyVehicle, PedestrianProperty, BicyclistProperty, OtherProperty, InsuredVehicle. Property roles derive from confirmed owner association, never claimant-name matching.

InjuryStatus and DamageStatus are Yes/No/Unknown with recorded source/confirmation. A positive status does not require injury-description text, hospitalization or a nonzero damage estimate. Global FNOL flags are consistency checks, not positive facts for every party.

Adapters recognize current IVD/IVP/TPD/TPP/PED/BYL and approved legacy aliases, but legacy Owner-as-TPD and ambiguous occupants require review. Replace name-based updates only in paths needed to preserve these feature/exposure associations; do not redesign EntityMaster/VendorMaster or unrelated party data.

PhysicalDamageCauseCode is a confirmed typed loss mechanism, such as Collision, Fire, Theft, Flood, Vandalism, Glass, Animal, OtherNonCollision or Unknown. Rules explicitly choose allowed cause codes. Raw Snow/Wet road/Red Light values remain preserved as intake facts and cannot be automatically recoded as covered damage.

## 6. Rule engine design

### Definitions and configuration lifecycle

Each rule has immutable identity/program ownership, code/name, typed exposure role/kind, required positive injury/damage status, allowed cause-code set where needed, output coverages, full audit/effective fields and revision history.

Use fixed allowlisted predicate fields and conjunction in this first engine. Multiple rules supply alternatives; no arbitrary SQL/C#/scripts, free-form formulas or generic unlimited expression trees. All matching outputs are additive and deduplicated; priority may order explanations but cannot suppress required PIP/BI features.

Create/Edit/Expire produces a staged immutable revision and shared RuleHistory event. Runtime uses independently approved, complete **feature release** snapshots, not current mutable rule headers. The administration UI explicitly labels pending changes; saving a staged expiration does not falsely claim active runtime rules have expired.

A release has one program, immutable manifest/hash, selected exact rule revisions, effective/end boundaries, engine schema version, actor/independent approval and lifecycle evidence. Publication detects missing required matrix entries, unsupported coverages, duplicate contradictory rules, invalid role/output combinations and collision/comprehensive overlap. No inactive optional financial rule family is needed to validate a feature-only release.

Release approval/activation is a small feature-only review flow within Auto Feature Rules, needed for production governance; it does not introduce the other administration modules. Only an independent reviewer can approve activation. Replacing/retiring releases is serialized and nonoverlapping per program/loss window.

### Program and coverage-presence input

Before auto-apply, verify one explicit CoverageProgramId against approved policy evidence and program classification. Do not select NY_STANDARD_AUTO for unknown programmes or use a brand/name to choose NY_TLC/UBER_TNC.

Minimal **FeaturePolicyEvidence** supplies policy reference/version, loss-valid program, per-vehicle/party applicable coverage presence (Present/Absent/Unknown), source/evidence reference, verifier/time and revision hash. It has no dollar amounts, benefit limits or payment decisions. An approved recorded human verification may supply these facts until a real policy adapter exists; free client assertions cannot.

Program flags alone do not grant PIP/BI/PD/Collision/Comprehensive. Unknown required presence is ReviewRequired; confirmed absence yields an explained no-create outcome, not a coverage-denial decision. Physical-damage cause must additionally fit the verified policy coverage context. No liability/fault/serious-injury adjudication is implied.

### Evaluate, bind and apply

1. Normalize durable exposures and confirmed facts; validate ownership, roles, item links and status provenance.
2. For an unbound FNOL, select exactly one approved feature release whose program/loss window contains the verified loss date. Time-zone boundaries are inclusive start/exclusive end. No release is an explicit review result, never "latest" fallback.
3. Evaluate all applicable revision predicates and coverage-presence facts; union outputs per `(FnolId, occurrence, exposure, canonical coverage)`.
4. Explain Ready, AlreadyExists, NoMatch/NotApplicable, ReviewRequired and Blocked results, including exact rule revisions and unknown/conflicting facts.
5. Preview at step 5 is side-effect free. Server save reloads authoritative inputs, policy evidence and token/hash; stale preview is a conflict requiring reevaluation.
6. At the first successful automatic apply, bind the immutable feature release/program/loss/policy evidence to the occurrence. Later draft saves, conversion, feature additions and reopening use that binding.
7. Reconcile candidate bindings with existing manual/generated features only by verified durable identity. Ambiguous legacy matches require review, not duplicate creation or name-based reassignment.
8. In one aggregate transaction, save FNOL/replaceable children/exposure links, create only missing SubClaims/bindings, record evaluation/actions and return persisted IDs. No generated feature is included in reserve setup.

SaveDraft may persist incomplete facts with a visible ReviewRequired result and **no partial automatic feature set**. Existing manual features remain under their existing contract. SaveComplete in an enabled automatic scope requires a Ready evaluation; otherwise retain the draft and expose missing facts. Outside enabled pilot scopes, existing manual completion remains unchanged. Engine/storage failure never silently switches an enabled submission to manual success.

An unknown programme is not proof that a request is outside the pilot. Requests entering the enabled automatic flow with unknown classification remain review-required; only explicitly known disabled scopes or separately authorized manual mode use the unchanged manual branch.

The binding pins the verified policy identity/version and existing evidence, not a permanently closed list of exposures. A newly reported person/item may receive supplemental immutable presence verification against that same policy version and release. It does not change prior evidence or require a new release binding. Correcting programme/policy identity or evidence used by an existing feature requires explicit review; never treat a supplemental attestation as permission to overwrite the earlier facts.

Existing SubClaimId/feature number/SubClaimNumber, financial values and references are preserved. Omitted/no-longer-matching features are retained with an explicit discrepancy. Closing/reopening, deleting an exposure, changing program/loss date or policy evidence does not silently withdraw/recreate/reclassify features. Rebinding existing financial features is deferred to the parent controlled correction process; Sprint 2B blocks ambiguous rebinds for review.

### Assignment and existing side effects

Preserve an existing valid explicit adjuster choice. For newly generated features without one, the proposed baseline is an unassigned feature (existing persisted adjuster fields are nullable), visibly requiring ordinary claims assignment. No fake adjuster list or new assignment engine is introduced; Claims must approve this baseline before enabling.

Existing nonfinancial workflow/letter initialization is reused only for genuinely new features and made retry-safe within the approved save boundary. Preserve existing manual behavior; identify any side effect that writes financials and exclude it from the generated path. Required initialization failures must be visible, not swallowed into feature-created success. Missing optional workflow configuration is an explicit warning under the existing business contract.

## 7. Database and audit design

The [data model](../specs/002-claims-rules-administration/auto-feature-rules-data-model.md) defines:

- AutoFeatureRule identity/header, immutable AutoFeatureRuleRevision and normalized coverage outputs.
- Immutable AutoFeatureRuleRelease manifests and their activation/retirement history.
- Shared RuleHistory extension, not a separate financial/audit ledger.
- ClaimExposure links, minimal FeaturePolicyEvidence, occurrence feature-release binding and feature generation bindings.
- AutoFeatureEvaluation and action evidence for candidate/apply/retry/existing matches.

Every rule/revision/output/release supports CreatedBy, CreatedDate, ModifiedBy, ModifiedDate, EffectiveDate, ExpirationDate, ChangeReason. Immutable child Modified fields initially equal Created fields; later changes create successor revisions/events. No physical deletes, including staged rules, retired releases and generated feature evidence.

Use restrictive FKs, normalized coverage alias identity, unique exposure/coverage generation keys, mutation/apply operation keys and concurrency on rule headers/FNOL. All writes and success evidence are transactional. Administrative writes extend the trusted audited writer and server permissions established by Sprint 2A.

Recorded UTC time is distinct from rule business-effective dates. History includes complete before/after versions, reason, approver, release hash and action. Decision evidence uses opaque exposures and necessary boolean/role/cause facts; do not duplicate medical narratives, addresses or personal identifiers.

## 8. Administration and FNOL UI design

Requested navigation:

```text
Administration
  Claims Rules
    Auto Feature Rules
```

This is a label for the existing Claims Rules Administration workspace, not a duplicate administration domain. Other rule families remain unavailable.

Auto Feature Rules supports Create Rule, Edit Rule, Expire Rule, View History, Search and Filter. List filters: program, role/item kind, required status, output coverage, effective dates and Staged/Released/Expired/PendingRelease. Server pagination defaults 25/max 100 with stable program/code/ID ordering.

Create/Edit fields: Program, RuleCode/Name, ExposureKind/Role, injury or damage requirement, cause codes when applicable, output coverages, effective/end date, reason. Lock program/rule identity after create. Output multi-select supports PIP + BI; physical-damage conflicts are blocked. No reserve, limit or payment fields.

Expire stages an end/new revision with required reason and clearly reports pending release approval. It cannot delete definitions or change already generated features. History shows revisions, exact before/after diffs, staged versus approved release, actor/time and reason.

Provide Validate/Preview with synthetic facts and a program-level feature-release review panel. Independent approval sees the matrix/output diff, future loss window and claim non-impact warning. The UI must not show a staged rule as operationally active.

FNOL review shows person/item, role/status/cause, verified programme, policy-presence status, matched revisions, New/Existing/Pending/Blocked output and unassigned status. Generated features do not invoke the manual coverage/reserve dialog. Keep existing manual feature entry available, reconciled against durable exposure/coverage identity.

Errors/loading/empty states are distinct; stale edits require reload/diff; reasons are entered anew; keyboard/focus and accessible summaries are required. Server policies protect viewer/editor/reviewer/apply access, and approved antiforgery protects cookie-based mutations.

## 9. Migration plan

**Future plan only; no migration is created/run.**

1. Approve feature-only scope refinement, matrix, role/cause confirmation, policy-presence verification, unassigned baseline and enabled-scope completion behavior.
2. Verify Sprint 2A programme/history/permission readiness and inspect actual target schema/writers under separate authorization. Existing designs/manual scripts are not deployed-state proof.
3. Profile claimant codes, name/VIN collisions, missing roles/statuses, child recreation, manually created duplicates and SubClaim/reserve/payment references. Report uncertainty; never merge on names or delete duplicates automatically.
4. Add reviewed feature configuration/release/evidence tables and additive stable exposure/concurrency links. Extend shared history without changing old program event semantics. No limit/template/payment schemas.
5. Backfill only verified identities and policy facts. Missing exposure identity remains an exception; conversion records actual provenance and cannot invent injury, ownership, coverage or historical rule approval.
6. Deploy round-trip identity/fact adapters and compare save/reload results before enabling rules. Existing financial references/amounts must remain identical.
7. Install approved staged rules per explicit programme, validate the full matrix, independently approve a feature-only release and run shadow comparisons.
8. Pilot reviewed auto-apply, then authorize automatic application for explicit programmes/loss scopes only after tests and exact nonfinancial-write evidence.
9. Rollback disables new automatic creation while preserving bound releases, features, exposure keys and history; retain manual processing through an explicitly approved mode, never a silent engine-error fallback. Do not restore delete/recreate saves or hardcoded automated decisions.

## 10. Testing plan and implementation sequence

Sequence: approvals -> Sprint 2A/readiness discovery -> identity/fact round-trip -> rule/revision/history -> release/evidence selection -> pure engine -> atomic feature-only save -> administration/FNOL UI -> SQL/UI/regression testing -> shadow/pilot.

Unit cases cover every matrix row, Unknown versus No, PIP+BI unions, program isolation, cause conflicts, presence verification and release dates. SQL Server tests prove stable references, concurrency/uniqueness, no partial aggregate writes, immutable history and same-operation replay. UI tests cover rule CRUD/expiry/search/filter/history, independent release approval and reviewed FNOL outcomes.

Required negative evidence: auto-only requests create/change **zero** Reserves, ReserveHistory, Payments, reserve-template or coverage-limit rows and preserve existing financial fields exactly. Existing manual reserve entry tests still pass. InMemory-only assertions are insufficient for locks/FKs/transaction behavior.

See [specification acceptance cases](../specs/002-claims-rules-administration/auto-feature-rules-spec.md#acceptance-and-testing) and [sequenced tasks](../specs/002-claims-rules-administration/auto-feature-rules-tasks.md). Production is blocked until stable identity, explicit facts, verified program/presence, trusted actors, complete release approval and feature-only write isolation are proven.
