# Claims Rules Administration: Data Model

## Status and invariants

Proposed logical SQL Server design only. No DDL, EF entities, migrations, backfill, database access, or rule insertion is delivered. Physical names/types/indexes require future deployed-schema review.

See the [specification](spec.md), [design and NY references](../../docs/ClaimsRulesAdministration.md), and [initiative 001 ledger model](../001-claims-modernization-financials/data-model.md).

1. Existing `FNOL.FnolId` owns the claim; do not create a competing Claims table.
2. Existing `SubClaims.SubClaimId` (`bigint`) is immutable and sole persisted feature identity. Display numbers/UI-local IDs are not FKs.
3. `ReserveHistory` remains financial event history; rules and capacity tables cannot become an alternative paid/reserve ledger.
4. Published configuration payloads, snapshots, rule history, evaluation evidence, and posted charges are immutable. Corrections append linked successors/events.
5. All references use restrictive/no-action deletion. No physical deletion of any rules, versions, drafts, or history.
6. Missing limits/defaults/identity are not zero, unlimited, or inferred by name. Phase 1 money is USD `decimal(18,2)`; no cross-currency pooling.

## Common fields and lifecycle

Every governed configuration record below (including typed payloads, condition nodes, and output/pool/benefit child records) includes these common fields:

| Field | Proposed type / constraint |
|---|---|
| Record ID | `bigint` PK; typed entity-specific name |
| CreatedBy | Bounded trusted actor identifier, required |
| CreatedDate | `datetimeoffset(7)`, UTC, required |
| ModifiedBy | Bounded trusted actor identifier, required; initially CreatedBy |
| ModifiedDate | `datetimeoffset(7)`, UTC, required; initially CreatedDate |
| EffectiveDate | Required business-effective boundary |
| ExpirationDate | Nullable exclusive boundary; greater than EffectiveDate when present |
| ChangeReason | Required bounded text for each creation/edit/lifecycle operation |
| RowVersion | SQL Server `rowversion` for mutable draft/envelope rows |

Legal date-only boundaries are normalized using the program time zone with original local date/time-zone retained. Child validity lies within the owning version's interval and is checked at evaluation. Null expiry means open-ended, not unknown. Actor/time is not supplied as authoritative arbitrary client text.

Draft states: Draft -> InReview -> Approved -> Published. Editing an InReview/Approved version requires returning it to Draft and invalidating prior approval. Only independently approved, valid complete versions publish. Published payloads are read-only. A retire event supplies a prospective effective end for unbound selection without rewriting the manifest or pinned snapshots.

Version interval overlaps for the same exact program/form scope must be rejected in a serialized publication/retirement operation; a normal unique index alone cannot prove date-range nonoverlap. Adjacent successor publication may atomically append the predecessor's retirement event. Eligibility selection considers publication/retirement history and explicit version/child dates. Published records remain selectable by pinned ID even after retirement.

## Configuration tables

### CoverageProgram

| Field | Meaning |
|---|---|
| CoverageProgramId | PK |
| ProgramCode | Unique stable business code, e.g. `NY_PRIVATE_PASSENGER`, `NY_TLC_200K_PROGRAM` |
| Name, Description | Admin labels |
| Jurisdiction, LineOfBusiness, VehicleUseClass | Required explicit classification |
| PolicyFormScope | Stable form family/classification reference; no runtime name guessing |
| TLCVehicleClass, SeatingCapacityMin/Max | Required for TLC scope; null for unrelated programs |
| EffectiveTimeZone | NY initially `America/New_York`; approved mapping to application time-zone support |
| RequiredPolicyFactSchema | Versioned allowlisted facts necessary for binding |
| RuntimeReleaseMode | Shadow / ReviewedCandidates / AutoApply; operational gate changes are audited and cannot alter pinned manifests or bypass active payment safeguards |

Common audit/effective fields apply. Program metadata updates do not modify previously published manifests; publish snapshots relevant program selectors inside each version. Future programs are explicit complete configurations, not implicit inheritance.

### ClaimRuleSetVersion

| Field | Meaning |
|---|---|
| RuleSetVersionId, CoverageProgramId | PK and FK |
| VersionNumber | Unique within program |
| Status | Draft/InReview/Approved/Published; retirement is derived from history |
| ProgramSelectorSnapshot | Immutable publication snapshot of jurisdiction/use/form/TLC/time-zone facts |
| EngineSchemaVersion | Required supported condition/check schema |
| ManifestHash | Hash of canonical published payload including rule metadata/effective dates and references |
| ApprovedBy, ApprovedDate | Trusted independent approval; editor cannot self-approve |
| ApprovalEvidenceReference | Claims/Finance/Compliance review record |

Common audit/effective fields apply. Mutable draft rowversion prevents lost updates. Publishing freezes common fields and payload/hash; later lifecycle operations are `RuleHistory` events, not payload edits. Copies create new IDs and preserve source-version lineage, never share mutable children.

### ClaimRule

| Field | Meaning |
|---|---|
| ClaimRuleId, RuleSetVersionId | PK and FK |
| RuleCode | Stable logical code; unique within version |
| RuleType | FeatureCreation / ReserveTemplate / CoverageLimit / PaymentValidation |
| Name, Priority | Label and explicit exclusive-selector priority |
| IsEnabled | Included in immutable manifest; changes require new version after publication |
| ConditionRootId | FK to the rule's root condition node |

Common audit/effective fields apply to every rule. Each rule has exactly one typed payload matching RuleType. Cross-version references are prohibited. Stable logical RuleCode tracks successive versions; ClaimRuleId identifies exact content.

### RuleCondition

Typed tree records: `RuleConditionId`, `ClaimRuleId`, optional `ParentConditionId`, `Sequence`, `NodeType` (AND/OR/Predicate), `FactCode`, `Operator`, `ValueType`, and one correctly typed scalar/range/list value. Group nodes have children and no predicate values; leaves have no children. Fact catalog and operator compatibility are engine-owned/versioned, not free SQL/field names.

Common audit/effective fields apply. Enforce one root per rule, same-rule parent ownership, no cycles, bounded depth/count, valid typed values, and stable ordering. Unknown facts propagate ReviewRequired when required; `IsUnknown` must explicitly select such cases. No external calls or executable expressions.

### FeatureCreationRule and FeatureRuleOutput

`FeatureCreationRule` has one-to-one PK/FK `ClaimRuleId` and `CreationUnit` (InjuredPerson / DamagedPropertyItem / DamagedVehicleItem). Role/injury/damage/cause conditions live in RuleCondition.

`FeatureRuleOutput` contains `FeatureRuleOutputId`, `ClaimRuleId`, `CanonicalCoverageCode`, `CoverageLayerCode`, and `RequiresVerifiedCoverage`. Output uniqueness is rule + coverage/layer; common audit/effective fields apply to payload and outputs. `RequiresVerifiedCoverage` is true for automatic application, not an administrator option to bypass policy checks.

Canonical initial codes: `BI`, `PD`, `PIP_BASIC`, `PIP_APIP`, `OBEL`, `UM`, `SUM`, `COLLISION`, `COMPREHENSIVE`. A layer code describes layer identity, not a second naming-based identity. New coverages use a validated catalog entry in the self-contained manifest. Legacy aliases are migration mappings, not limit amount sources.

### ReserveTemplate

One-to-one `ClaimRuleId` PK/FK; `CanonicalCoverageCode`, `CoverageLayerCode`, `IndemnityAmount`, `ExpenseAmount`, `CurrencyCode`, and optional explicit `ReserveEstimateExceptionPolicy` reference. Both amounts are required nonnegative decimals, including deliberate zero. Common audit/effective fields apply.

Resolve the existing INDEMNITY/EXPENSE categories by validated canonical mappings, not arbitrary numeric category IDs embedded in a rule. Exactly one selected template per eligible coverage/exposure/layer/currency. Higher-priority selectors can differentiate severity/cause. Equal-priority conflicting defaults block publication/application.

### CoverageLimitRule

One-to-one `ClaimRuleId` PK/FK with common audit/effective fields.

| Field | Meaning |
|---|---|
| CanonicalCoverageCode, CoverageLayerCode | Coverage/layer being defined |
| LimitShape | Split / Occurrence / PersonLayer / CSLMember / PolicyValuation |
| AmountSource | VerifiedPolicy; regulatory floors/default examples are distinct reference fields |
| RegulatoryPerPersonMinimum, RegulatoryOccurrenceMinimum | Nullable explicit compliance floors with source/effective evidence |
| RegulatoryLayerMinimum | Nullable person-layer floor, distinct from actual payable layer amount |
| ExamplePerPersonAmount, ExampleOccurrenceAmount, ExampleLayerAmount | Optional approved design/seed examples; cannot substitute unverified policy |
| BIInjuryOrDeathVariant | Injury / Death / NotApplicable |
| PoolDefinitionCode | Required for shared occurrence/CSL membership |
| PerPersonSubcapRequired | Whether policy must provide a person subcap |
| ExpenseLimitTreatment | Inside / Outside / SeparateExpenseCap; cannot be unspecified at publish |
| DeductibleTreatment, OffsetPrerequisiteCodes | Registered policy-term processing requirements |
| LegalSourceReference, PolicyFormReference | Required provenance for regulated definitions |

Numeric verified amounts are captured in ClaimCoverageSnapshot, not read from display strings. Wrongful-death cap definitions must describe approved nonadditive mixed-case relationships or explicitly require manual review. Collision/Comprehensive PolicyValuation requires verified settlement/valuation basis and deductible; null numeric limit is valid only for that explicit shape, not "unlimited."

### CoveragePoolDefinition, CoveragePoolMember, CoverageBenefitConstraint

- **CoveragePoolDefinition:** version FK, unique PoolDefinitionCode, scope (Occurrence / PersonLayer), pool type (CoverageOccurrence / CSL / BenefitLayer), amount source, limit-restoration policy code, and currency.
- **CoveragePoolMember:** pool-definition FK, canonical coverage/layer/variant, charge classification, optional per-person/subcap relationship. BI/PD CSL members refer to one pool.
- **CoverageBenefitConstraint:** limit-rule FK, benefit code, sublimit/basis, prerequisite layer/benefit code, exhaustion method, and verified election requirement. Prerequisite links are same-version and acyclic. OBEL benefit election and Basic -> APIP relationships are explicit.

Common audit/effective fields apply to every definition/member/constraint. A $200,000 TLC total is derived from Basic + APIP; never create a third total-limit pool granting another $200,000. PIP has no automatic liability CSL membership.

### PaymentValidationRule

One-to-one `ClaimRuleId` PK/FK; common audit/effective fields.

Fields: `CheckType`, `ExecutionStages`, `TargetCoverageOrPoolCode`, `Scope`, `RequiredFactCodes`, `PrerequisiteConstraintCode`, `FailureCode`, and bounded `FailureMessageTemplate`.

Registered initial checks: CoverageApproved, ActorAuthority, CanonicalAmount, ReserveAvailable, PersonCap, OccurrenceCap, LayerCap, SharedPoolCap, LayerExhaustion, BenefitEligibility, ElectionVerified, and OffsetVerified. Scope/stages are typed sets, not arbitrary expressions. Mandatory integrity/authority checks cannot be disabled by configuration. Applicable checks combine conjunctively.

## Claim binding and runtime provenance

### ClaimRuleBinding and ClaimRuleBindingHead

**ClaimRuleBinding:** immutable `ClaimRuleBindingId`, `FnolId`, `LossOccurrenceKey`, `BindingRevision`, `RuleSetVersionId`, manifest hash, verified program/form/classification facts, loss effective date, policy evidence/version references, optional `SupersedesBindingId`, and actor/recorded time/change reason. Unique occurrence/revision; superseded binding must belong to the same occurrence. All coverage snapshots and pool instances reference this header, so a revision cannot contain mixed rule versions or policy evidence.

**ClaimRuleBindingHead:** rebuildable current-selection row keyed by FNOL/occurrence with `CurrentBindingId` and rowversion. Update only in the audited occurrence-binding transaction after all snapshots, feature membership revisions, and existing consumption checks succeed. History retains every prior header; the head is a pointer, not mutable policy history. A rebind must include all existing financial consumption rather than initialize replacement pools to zero.

### ClaimExposure

Fields: `ClaimExposureId` (`uniqueidentifier` durable key), `FnolId` FK, `LossOccurrenceKey` (GUID), `ExposureKind` (Person / Property / Vehicle), `ExposureRole`, optional current claimant/property/vehicle linkage, and created/modified actor/time plus change reason/concurrency token.

Create and round-trip durable exposure keys through intake before automatic rule application. Recreated child rows can be remapped to the same key only through explicit verified linkage; never use name/VIN alone to merge separate people/items. Vehicle identity may support verification but is not an injured-person key.

One FNOL defaults to one loss-occurrence key; support explicit separately approved occurrence grouping when facts require it. Grouping is not inferred from ClaimNumber text. A changed grouping requires rebind review. All person-cap and CSL scope keys include this occurrence key.

### ClaimCoverageSnapshot

| Field | Meaning |
|---|---|
| ClaimCoverageSnapshotId | PK |
| ClaimRuleBindingId | FK to the immutable occurrence binding; derives FNOL, occurrence, rule version, and revision |
| BindingRevision, SupersedesSnapshotId | Immutable correction lineage; no destructive replacement |
| CanonicalCoverageCode, CoverageLayerCode, Variant | Exact insured coverage structure |
| PolicyReference, PolicyVersionReference, EvidenceReference | Verified declarations/endorsement source, no policy FK assumed |
| LossEffectiveDate, PolicyEffectiveDate, PolicyExpirationDate | Binding evidence for the loss |
| VerifiedPerPersonLimit, VerifiedOccurrenceLimit, VerifiedLayerLimit | Nullable by validated shape; required where applicable |
| CurrencyCode, LimitShape, ValuationBasis, Deductible, ExpenseTerms | Actual policy-specific terms |
| CoverageLimitRuleId, ManifestHash | Exact selected limit provenance |
| VerificationStatus, VerifiedBy, VerifiedDate | Verified / ReviewRequired; actor/evidence |
| CreatedBy, CreatedDate, ChangeReason | Immutable recorded provenance |

These are per-coverage occurrence snapshots; person-specific pool instances below apply the person limits. ClaimRuleBindingHead selects one active **binding revision**; no mixture of old/new snapshots within a shared pool. Repeated policy/revision fields are consistency-checked provenance, never independent selection authority.

Actual coverage approval/denial may change operationally through the existing controlled decision domain. Check its current state at issue while retaining the policy snapshot and decision references; frozen policy verification does not freeze a later coverage denial.

### CoveragePoolSnapshot and FeatureCoverageBinding

**CoveragePoolSnapshot:** `CoveragePoolSnapshotId`, `ClaimRuleBindingId` FK, source PoolDefinition, optional person ClaimExposureId, pool code/type, verified limit/currency, terms/hash, creation provenance, and restrictive source snapshot/member references.

Create one pool instance per occurrence for PD/BI aggregate/CSL; one per person per benefit layer; create explicit person cap scopes for BI/UM/SUM under their occurrence pool. Unique normalized scope key includes binding revision, pool definition, and person key when applicable. BI injury/death relationship must be represented in member/nested-cap terms, not guessed from separate amounts.

**FeatureCoverageBinding:** `SubClaimId` FK, `ClaimExposureId`, `ClaimCoverageSnapshotId`, applicable pool membership references, originating feature rule/output/evaluation IDs, `ClientFeatureKey`, and creation provenance. Unique active occurrence + exposure + canonical coverage/layer prevents duplicate generated features. Historical rebindings are append-only revisions; active-binding selection is controlled and audited.

SubClaim coverage/limit strings may remain compatibility display projections. They cannot be inputs to authoritative limit checks. Do not duplicate SubClaimNumber onto payment or ledger rows.

## Capacity controls, not another financial ledger

### CoverageCapacityEvent

Append-only control events with `CoverageCapacityEventId`, PaymentId FK, selected binding/coverage/pool scope, optional exposure/subcap, event type (Hold / ReleaseHold / IssueCharge / RestoreCharge), signed `ChargeAmount`, canonical allocation key, currency, original event reference, evaluation ID, idempotency key, actor/time/reason, and optional existing ReserveHistory issue/reversal FK.

An allocation records which part of a canonical payment erodes which limit. A charge can constrain both a person cap and its parent occurrence cap: those are two checks on the same amount, not two financial payments. For CSL, membership must never duplicate a charge in the same pool. Charge allocations sum to the canonical amount where all payment components are limit-eligible; explicitly classify outside-limit amounts so reconciliation still accounts for the full payment.

- Hold: reserves approved capacity, does not post paid.
- ReleaseHold: compensates the original hold at cancellation or replacement by issue.
- IssueCharge: corresponds to one existing financial PaymentIssued event and approved eligible amount.
- RestoreCharge: permitted only under verified terms and a linked restoration/void; recovery does not imply restoration.

The financial ledger supplies issued facts and amounts; capacity events supply limit-specific classification/holds. Never derive Net Paid, reserves, incurred, or recoveries from these events. Reconcile every IssueCharge/RestoreCharge to existing financial evidence and policy terms.

### CoverageCapacityBalance

Rebuildable per-pool/per-person/subcap projection: normalized scope PK/FK, IssuedLimitConsumption, ApprovedUnissuedCharge, currency, projection checkpoint, and rowversion. All affected scopes are locked in deterministic order. Event plus projection writes share the payment transaction.

The current payment service does not provide approval-time holds. Introduce them only after Finance approval and initiative-001 availability integration. No independent `AvailableReserve` copy is stored here.

## Audit and evaluations

### RuleHistory

Append-only `RuleHistoryId`, typed RecordType/RecordId, ProgramId/VersionId, Action (Create/Edit/Submit/Approve/Publish/Retire/ReturnToDraft), before/after canonical payload, manifest hash, trusted actor, recorded UTC time, EffectiveDate/ExpirationDate, ChangeReason, approval/correlation reference, and prior-history reference.

Typed references must resolve to the correct governed record; use concrete FKs where practical rather than one misleading polymorphic FK. Retirement stores its effective end here; the published payload/hash remains intact. Archive policy must preserve discoverable version/evidence; no delete API or physical-delete cascade.

### RuleEvaluation and RuleEvaluationCheck

**RuleEvaluation:** immutable evaluation PK, operation/key/stage, FNOL/occurrence, optional SubClaimId/PaymentId, bound version/hash, engine version, input snapshot/hash, evaluated/recorded dates, actor, outcome, proposed actions, success apply references or failure correlation, and reason.

**RuleEvaluationCheck:** evaluation FK, exact rule/output/template/limit/check references, scope IDs, known/unknown facts, selected priority, consumed/held/proposed/limit values, outcome/code/message, and referenced financial event if applied.

Preview evaluations and financial transition evaluations are distinct operation stages. Success evidence commits with the applied business transaction. Blocked/failure evidence is append-only without business changes; if a transaction rolls back, record failure separately and never leave an Applied result. Minimize sensitive facts and enforce claim access/retention rules.

## Transactions and uniqueness

| Operation | Atomic work / guard |
|---|---|
| Draft edit | Expected rowversion; edit plus RuleHistory; invalidates stale approval |
| Publish/successor | Lock program/form scope; validate complete manifest/intervals/independent approval; freeze version; publish/history and any prospective predecessor-retirement event |
| Bind/rebind | Lock occurrence; verify policy/rules and all exposures/pools; record immutable revision/history; validate existing consumption; reject inconsistent lower limits |
| Feature apply | Lock occurrence/exposure coverage keys; resolve persisted feature identity; insert only new feature/binding; both reserves/setup events; evaluation; one transaction |
| Approve | Lock payment and ordered capacity/reserve scopes; revalidate; create holds/audit/evaluation and status; no paid or outstanding reserve posting |
| Issue | Lock payment and same scopes; exclude own hold; revalidate; release hold, issue charge, existing financial posting, reserve/projection, status/audit/evaluation; commit once |
| Cancel/valid restoration | Same scope protocol; linked compensating control/financial evidence and audit; no delete or unlinked balance rewrite |

Unique keys: program code; program/version number; version/rule code; rule/output; occurrence/exposure/coverage active feature binding; feature/category/currency initial setup; pool normalized scope; operation/stage/idempotency key; payment/allocation/pool/event purpose. Repeated hold/release lifecycle must reference the exact predecessor and use distinct approved operation keys.

Validate all feature/snapshot/exposure/payment scope ownership, currency, amount allocation, and manifest membership. Index rule/history by program/version/effective date, snapshots by FNOL/occurrence/revision, bindings by SubClaimId and exposure, capacity by pool/person/PaymentId, and evaluations by claim/payment/time. Null-person scope must use explicit normalized keys or filtered uniqueness; never rely on nullable-key assumptions.

## Legacy compatibility and future schema work

- Inventory actual tables, procedures, triggers, other writers, and application versions. The [reported ReserveHistory mismatch](../../docs/ReserveHistorySchemaMismatch.md) is a release blocker until verified resolved; this document does not inspect or resolve it.
- Preserve existing SubClaim/Reserve/Payment IDs. Map `PIP`/`APIP` and limit strings only from approved policy evidence; hardcoded UI strings are not insurance proof.
- Backfill exposure/binding mappings only when verified. Ambiguous names, recreated children, unallocated claim-level payments, and absent issued-history facts remain reported exceptions.
- Reconcile capacity baselines to authoritative financial/payment/policy evidence before enabling checks. Explicit approved conversion baselines carry provenance; never fabricate historical rule versions or effective dates.
- Stage future additive schemas/constraints after profiling and sign-off. Future rollout tasks may authorize DDL separately; no migration is created here.
