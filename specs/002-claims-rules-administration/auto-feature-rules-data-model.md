# Sprint 2B: Auto Feature Rules Data Model

> Current schema: the approved [four-table administration/evaluation implementation](../../docs/ClaimsRulesAdministrationImplementationSummary.md) uses current rules with immutable separate history. The release/exposure/evidence/binding model below is deferred, not a description of deployed tables.

## Status and architecture

Design only; no DDL, migrations or data changes. See [plan](../../docs/AutoFeatureRulesImplementationPlan.md), [specification](auto-feature-rules-spec.md) and [program model](coverage-programs-data-model.md).

This is the authoritative feature-family slice of the parent logical ClaimRule/FeatureCreationRule concepts, not a second competing engine. Explicit module names distinguish feature-only releases from future complete ClaimRuleSetVersion manifests. Future composition references immutable feature releases through a versioned contract; it must not duplicate mutable feature definitions.

No reserve-template, coverage-limit, payment-validation or financial ledger tables are introduced.

## 1. Common rule metadata

Every rule header, revision, output and release supports:

| Field | Type/meaning |
|---|---|
| CreatedBy / ModifiedBy | nvarchar(100), trusted actor IDs |
| CreatedDate / ModifiedDate | datetimeoffset(7), recorded UTC; initially equal |
| EffectiveDate | Required UTC-normalized business start |
| ExpirationDate | Nullable exclusive end > start |
| ChangeReason | nvarchar(1000), required nonblank |

Immutable revisions/outputs/releases cannot be updated/deleted; edits/expiry append successor revisions or lifecycle history. Effective windows use program time zone. Header current metadata is a projection of the current staged revision; it is not runtime selection authority. Original header Created fields remain unchanged.

## 2. AutoFeatureRule

Fields: AutoFeatureRuleId bigint PK, CoverageProgramId restrictive FK, RuleCode varchar(50), Name nvarchar(150), CurrentRevisionId restrictive same-rule FK, common metadata and RowVersion.

Code is normalized uppercase and unique within programme across retired/expired rules. Program ownership and identity are immutable. Header Name is the current staged revision's display projection. A new rule header initially references its first immutable revision; insert both under one transaction with a nullable creation-only head pointer if required to resolve FK ordering, then validate nonnull head before commit.

Do not expose an independently editable IsActive or runtime coverage/financial amounts. Header edits through the audited writer change only a staged current revision plus metadata/history; published releases keep older exact versions.

## 3. AutoFeatureRuleRevision and AutoFeatureRuleOutput

Revision fields:

- AutoFeatureRuleRevisionId bigint PK; AutoFeatureRuleId restrictive FK; RevisionNumber unique per rule; optional SupersedesRevisionId, same-rule lineage.
- Name: the immutable revision's display label; publication does not join the mutable header to reconstruct old content.
- ExposureKind: Person / PropertyItem / VehicleItem.
- ExposureRole: the eleven distinct normalized roles in the matrix (InsuredVehicle has two cause-dependent rule rows).
- RequiredStatus: InjuryYes / DamageYes. Role/kind and status pairing is constrained.
- CauseCodes: bounded canonical JSON set of registered physical-damage cause codes, only for InsuredVehicle; no executable content.
- DisplayOrder: explanation order only, not an exclusion/first-match priority.
- SchemaVersion, ContentHash and common metadata.

Output fields: AutoFeatureRuleOutputId bigint PK, AutoFeatureRuleRevisionId restrictive FK, CanonicalCoverageCode and common metadata. Unique revision/coverage. Allowed output codes in this sprint are PIP_BASIC, BI, PD, COLLISION, COMPREHENSIVE. Enforce legal role/output combinations in the writer/release validator; PIP+BI is a valid pair.

No generic expression tree, arbitrary code, money or client-configurable coverage-verification bypass is needed. Verified policy presence is a mandatory engine guard, not an administrator checkbox.

Canonical PIP_BASIC maps to persisted PIP in the approved compatibility registry. Deduplication uses canonical identity, so manual PIP cannot coexist as a second PIP_BASIC feature for the same verified exposure.

## 4. AutoFeatureRuleRelease

Immutable feature-only release fields: ReleaseId bigint PK, CoverageProgramId FK, VersionNumber unique per programme, FamilyCode fixed FeatureCreation, EngineSchemaVersion, ManifestSchemaVersion, ManifestJson, ManifestHash binary(32), common metadata, ApprovedBy/ApprovedDate, ApprovalEvidenceReference, PublishedDate and insert-time RowVersion for the shared history result-token contract. Later lifecycle events do not update this payload; the writer checks current lifecycle event sequence under the programme-window guard.

ManifestJson is a bounded canonical self-contained snapshot of programme selectors/capabilities and exact rule revisions/outputs with their IDs/hashes/effective intervals. The approved writer validates same-program membership and source references before commit; JSON references are not falsely described as SQL FKs. Source rules/versions cannot be physically deleted.

Source matching depends on exposure role/kind/status and confirmed cause codes. Numeric policy limits/reserve/payment fields are prohibited in manifest schema. Completeness is the approved matrix for the programme's scope; explicit unsupported cases require approved no-create/review explanations, not unnoticed missing rules.

Release publish/replace/retire events use shared RuleHistory. Serialized programme-window validation prevents overlapping approved selection intervals. Retirement is an append-only effective-end event; immutable manifest/hash is never rewritten. Initial eligible loss-window scope must be approved; never retroactively process existing claims just because initial rules are installed.

Stage rules via Create/Edit/Expire; separately approve a release with its chosen exact revisions. Pending staged expiration cannot be represented as a live runtime end until the replacement/retirement has been approved. Existing bindings resolve by pinned release ID even after retirement.

Future four-family manifests may embed/reference this exact approved feature manifest with explicit adapter/schema version; no claims reader should guess it is financially complete.

## 5. Shared RuleHistory extension

Reuse the programme module's immutable RuleHistory and `(PerformedBy, OperationId)` replay contract. Preserve every existing ProgramCreated/Edit/Expiration event and its schema.

Add supported RecordTypes AutoFeatureRule and AutoFeatureRuleRelease, actions RuleCreated/RuleRevised/RuleExpirationStaged/FeatureReleaseApproved/FeatureReleasePublished/FeatureReleaseRetired, nullable RuleRevisionId/FeatureReleaseId typed FKs, and per-record AggregateEventSequence.

For new rule/release events, ProgramEventSequence is null; its older program-only uniqueness remains filtered to program events. RecordId resolves to the typed header/release. CoverageProgramId remains required and ownership-checked. RuleSetVersionId remains null because no complete parent manifest is built here.

Before/after snapshots, reasons, full audit/effective metadata, request hash, resulting header/release token and approval evidence support exact replay/diffs. Append only, no second trigger-generated duplicate stream; extend the audited writer/permissions instead of unrestricted EF rule DML.

## 6. ClaimExposure and additive intake links

Use the parent ClaimExposure logical aggregate:

- ClaimExposureId GUID PK, FnolId restrictive FK, LossOccurrenceKey GUID.
- ExposureKind/Role, optional OwnerPersonExposureId and OccupiedVehicleExposureId restrictive same-FNOL links.
- InjuryStatus/DamageStatus: Yes / No / Unknown; PhysicalDamageCauseCode; confirmation source/actor/date and fact-schema version.
- Created/Modified actor/time, change reason and rowversion for current confirmed facts.

One occurrence per FNOL initially; multiple occurrence grouping requires approved explicit input, not inferred ClaimNumber. Person/item IDs are generated once and returned through all relevant domain shapes. A property owner/driver reference is distinct from the damaged item ID.

Add nullable ClaimExposureId FKs to replaceable Claimants/Vehicles/FnolPropertyDamages for compatibility; new automated-eligible rows require verified links. References point **from replaceable rows to durable exposures**, not from durable bindings to child PKs that are recreated. Deleting/rebuilding those child rows does not delete exposure/binding records.

Relevant domain save/reload/edit contracts round-trip person, owner/driver, item and occupancy GUIDs. Same-name edit/removal logic is replaced only where directly necessary for exposure/feature association. Names and VINs remain display/evidence, not exposure-key fallback.

Injury/damage confirmation must be persisted alongside current normalized facts; it cannot be reconstructed only from text/global flags on reload. Legacy uncertain facts retain Unknown and are review exceptions.

## 7. FeaturePolicyEvidence and FnolFeatureRuleBinding

**FeaturePolicyEvidence:** immutable PolicyEvidenceId bigint PK, FnolId/occurrence, CoverageProgramId, PolicyReference/VersionReference and verified policy-identity hash, applicable vehicle/person exposure references, coverage-presence JSON typed Present/Absent/Unknown, loss-validity confirmation, source/evidence reference, verifier/date, ContentHash, recorded actor/time/reason and optional superseded evidence ID.

Presence scope identifies the applicable exposure/vehicle/context, not just a policy-wide bool. No monetary coverage amount or benefit/election/payment decision is stored. Server-verified evidence or approved human verification can supply inputs; request DTO cannot assert trusted verification.

**FnolFeatureRuleBinding:** immutable BindingId bigint PK, FnolId/occurrence, ReleaseId FK, CoverageProgramId, LossEffectiveDate, PolicyEvidenceId FK, hashes and recorded actor/date/reason. Unique initial binding per occurrence. First successful apply creates it; preview/incomplete draft does not falsely pin a release.

PolicyEvidenceId anchors the initial verified policy version. New exposures may append supplemental FeaturePolicyEvidence with a binding FK and the same verified policy-identity/program/loss facts; each evaluation action references its exact applicable evidence ID. Supplemental verification cannot supersede evidence for an existing generated feature or change the binding. This permits later person/item additions without a financial-feature rebind.

Existing binding facts are immutable. Ordinary save with changed programme/loss/evidence requires review, not a new binding/reset. Controlled rebind involving existing financial features is deferred; no mutable live programme flags change a pinned release's meaning.

Add a concurrency token to FNOL or an equivalent verified aggregate guard that all relevant save/apply writers honor. A feature-service-only lock is insufficient if other writers can concurrently replace claimant/vehicle data.

## 8. AutoFeatureBinding and evaluations

**AutoFeatureBinding:** bigint PK, FnolId/occurrence, ClaimExposureId FK, CanonicalCoverageCode, SubClaimId bigint restrictive FK, first BindingId/RuleRevisionId/evaluation provenance, Origin (Automatic / VerifiedManual), stable ClientFeatureKey and recorded actor/time/reason.

Unique `(FnolId, LossOccurrenceKey, ClaimExposureId, CanonicalCoverageCode)` prevents duplicate automatic/manual matched features; one SubClaim cannot bind to another exposure/coverage. Existing ambiguous duplicates require exception review before enforcing keys, not auto-delete/remap.

**AutoFeatureEvaluation:** bigint PK, FNOL/occurrence, operation type/stage, actor/OperationId/RequestHash, input/fact/manifest/engine hashes, optional release/binding/evidence FKs, Outcome, minimal fact snapshot, recorded/effective time, reason/correlation and result aggregate token. Successful save/apply replay keys are unique; preview IDs are separate.

**AutoFeatureEvaluationAction:** evaluation FK, exposure/coverage, nullable applicable PolicyEvidenceId FK, matched revision IDs/hashes, action New/AlreadyExists/NoMatch/ReviewRequired/Blocked, typed reason and applicable SubClaimId. Coverage/evidence may be absent for unresolved review facts; an applied New/AlreadyExists action requires canonical coverage and verified applicable evidence.

Store success actions transactionally with the actual generated features. Incomplete draft records explicit no-auto-apply/review evidence, not partially applied success. Failure evidence is recorded after rollback when possible and never left as Applied. Protect evidence under claim access/retention; use opaque IDs rather than medical/personal narrative copies.

Pure preview returns a correlation/result ID and hashes without inserting durable evaluation rows. Save/apply records its own durable evaluation with the revalidated preview provenance.

## 9. Atomic apply and side-effect constraints

1. Authorize trusted actor/operation; acquire operation replay guard, then FNOL aggregate/occurrence guard and compare expected token.
2. Normalize/validate incoming durable identity and confirmed facts; compare preview hash; obtain exact release/evidence or existing binding.
3. Evaluate all exposure outputs. Incomplete draft persists allowed facts with review result and no automatic actions; enabled completion requires Ready.
4. Save header/replaceable children with exposure round-trip; reconcile existing features by long IDs and verified bindings; create only missing SubClaims.
5. Generated path initializes required financial columns to zero solely for compatibility, carries no CoverageLimits value from rules and **does not query/create/materialize reserve categories/history for these features**. Preserve every existing financial field/reference.
6. Record evaluation/actions for each non-replayed save, including no-create/review outcomes; create the initial release binding at first successful automatic apply. Run approved nonfinancial initialization only for genuinely new features, sharing the save transaction/idempotency boundary where supported. Required failures roll back.
7. Commit/return stable IDs/token; an identical operation replay returns the original result without rerunning effects.

There is no financial ledger posting or template lookup. Existing manual financial paths remain separate, explicitly identified and unchanged. Source-origin flags on arbitrary client SubClaims cannot choose/escape the generated path; server evaluation is the authority.

Keys/indexes: program/rule code; rule/revision; revision/output; program/release version; FNOL/exposure; occurrence/coverage feature binding; actor/save-operation key; per-record history sequence. Restrictive FKs, explicit null handling and SQL Server uniqueness/isolation tests are required. Deterministic feature-number allocation locks the existing aggregate; never renumber old features.

## 10. Future migration and compatibility

Inventory deployed schema/writers and Sprint 2A readiness; profile aliases, reused names/VINs, recreated children, orphan financial references and duplicate manual features. Add only reviewed feature/release/evidence/exposure/concurrency structures and shared-history extensions.

Backfill identities/facts only from approved evidence; ambiguous legacy records remain manual/review. Preserve SubClaim/Reserve/Payment IDs and all existing monetary values. Verify ordinary reload/save reproduces confirmed facts before enabling rules. No placeholder dates/actors, artificial injury facts or claimed historic release approval.

Stage shadow fixtures and approved initial feature manifest without automatically applying to historical FNOLs. Rollback disables new generation and retains releases, features, exposures/history and nonfinancial evidence. No destructive down-migration, financial cleanup or identity regeneration.
