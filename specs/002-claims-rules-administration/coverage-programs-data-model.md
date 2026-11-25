# Sprint 2A: Coverage Programs Data Model

> Current schema: [implementation summary](../../docs/ClaimsRulesAdministrationImplementationSummary.md). The approved slice replaces the shared RuleHistory proposal below with CoverageProgramHistory and AutoFeatureRuleHistory, retains a separate EF context/migration history and uses GUID concurrency tokens.

## Status and relation to the parent model

Logical/physical planning only; no schema script or migration is created. See [module design](../../docs/CoverageProgramsAdministration.md), [specification](coverage-programs-spec.md), and [parent model](data-model.md).

Use **CoverageProgram** and shared **RuleHistory**, not duplicate catalogue/audit tables. Sprint 2A refines the program aggregate with capability declarations. ClaimRuleSetVersion and all four typed rule families attach later; no placeholder rule rows, claim relationships or financial tables are introduced.

The proposed schema uses the established SQL Server/EF architecture. Deployed table/procedure names and supported evolution tooling must be inventoried before implementation.

## 1. CoverageProgram

| Field | Proposed SQL type | Rules |
|---|---|---|
| CoverageProgramId | bigint identity PK | Immutable persisted identity |
| ProgramCode | varchar(50), required | Trimmed ASCII uppercase, 2-50 characters, `[A-Z][A-Z0-9_]*`; global unique reservation including expired rows |
| Name | nvarchar(150), required | Trimmed nonblank display label; not an identity |
| Description | nvarchar(1000), nullable | Bounded descriptive text, no executable rules |
| Jurisdiction | char(2), required | Approved jurisdiction code; NY for NY PIP capabilities |
| LineOfBusiness | varchar(20), required | Auto for this module; no unrelated product expansion |
| VehicleUseClass | varchar(30), required | Registered value: PrivatePassenger, TLCGeneral, TNC, BlackCar, Livery, NEMT, CommercialOther |
| IsTlcRegulated | bit, required | Explicit choice; not inferred from ProgramCode or brand |
| TLCVehicleClass | varchar(30), nullable | Required approved class when IsTlcRegulated; no code-derived default |
| SeatingCapacityMin | smallint, nullable | Passenger capacity, excluding driver; required when TLC-regulated |
| SeatingCapacityMax | smallint, nullable | Required when TLC-regulated; nonnegative and >= min |
| EffectiveTimeZone | varchar(64), required | Canonical approved identifier, NY initially America/New_York; validated application-platform mapping |
| EffectiveDate | datetimeoffset(7), required | UTC-normalized business start boundary, immutable after create |
| ExpirationDate | datetimeoffset(7), nullable | Exclusive end, > start; null explicitly open-ended |
| SupportsSplitLimits | bit, required | Explicit declared capability |
| SupportsCombinedSingleLimits | bit, required | Independent from split; at least one of these two must be true |
| SupportsNyPip | bit, required | NY-only declared capability |
| SupportsTlcApip | bit, required | Requires SupportsNyPip, NY and explicit TLC-regulated class |
| SupportsObel | bit, required | Requires SupportsNyPip |
| CreatedBy | nvarchar(100), required | Trusted stable server actor ID |
| CreatedDate | datetimeoffset(7), required | UTC server creation timestamp |
| ModifiedBy | nvarchar(100), required | Trusted last mutation actor; initially CreatedBy |
| ModifiedDate | datetimeoffset(7), required | UTC server mutation timestamp; initially CreatedDate |
| ChangeReason | nvarchar(1000), required | Nonblank reason for the latest successful mutation |
| RowVersion | rowversion | Opaque concurrency token, not a business date |

Choose approved registered TLC class values during discovery; do not manufacture a legally valid class from TLCGeneral/BlackCar. If a business programme spans incompatible legal classes/capacities, resolve its scope before approved creation or define separate explicit program codes; runtime classification remains later work.

### Derived or deferred properties

- LifecycleStatus is computed using captured AsOfUtc, not stored IsActive.
- RuntimeReadiness is **NotConfigured** in this sprint, not an editable or stored activation flag.
- PolicyFormScope, RequiredPolicyFactSchema and RuntimeReleaseMode from the parent model are deferred until rule/policy integration. Nothing in this slice pretends to satisfy runtime selection.
- Rule-family readiness/counts are fixed explanatory UI states until actual versioned rules exist.
- No limit amounts, reserve defaults, policies/elections or paid/financial fields are persisted here.

### Validation and indexes

- PK CoverageProgramId.
- Unique ProgramCode with an explicitly selected case-insensitive collation, such as Latin1_General_100_CI_AS, plus ASCII/code-shape checks evaluated under a binary collation such as Latin1_General_100_BIN2. Binary comparison to its normalized uppercase form enforces canonical storage; a case-insensitive equality check alone cannot reject lowercase. Verify these exact collations during target-schema discovery rather than inheriting database defaults.
- Checks for ExpirationDate > EffectiveDate, nonblank bounded labels/reasons/actors, registered jurisdiction/line/use values, ordered seating range, and capability dependencies.
- When IsTlcRegulated is false, TLCVehicleClass and seating fields are null in this slice; future non-TLC seating-specific selection is deferred.
- CreatedDate/ModifiedDate represent UTC recorded times; business endpoints are normalized to offset zero. Persist the immutable zone for conversion/display.
- Index `(Jurisdiction, VehicleUseClass, ProgramCode, CoverageProgramId)` for browsing; date interval index for captured-as-of filters. Validate query plans before adding more indexes.
- Status filtering uses dates directly. Default Active + Scheduled means no end reached; Expired/All must not be globally suppressed by an EF query filter.
- Immutable identity/classification/start fields are protected by the audited writer; no delete cascades or code reuse.

Creation validates today-or-future local start and future initial end against trusted server time. Those clock-relative checks belong in the transaction service/writer, not a permanently time-dependent SQL CHECK. Start/end validity and flags receive both server and database constraints where deterministic.

## 2. RuleHistory: shared append-only program history

Only catalogue actions are used now; later approved schema extension supports exact version/rule references. Do not create an independent ProgramHistory ledger.

| Field | Proposed SQL type | Rules |
|---|---|---|
| RuleHistoryId | bigint identity PK | Global event ID; gaps are permitted |
| CoverageProgramId | bigint required FK | Restrictive FK to CoverageProgram |
| ProgramEventSequence | bigint, required for program events | Per-program sequence 1..N assigned under write guard; not timestamp ordering |
| RecordType | varchar(30), required | CoverageProgram for Sprint 2A |
| RecordId | bigint, required | Equals CoverageProgramId for Program events |
| Action | varchar(40), required | ProgramCreated / ProgramEdited / ProgramExpirationScheduled / ProgramExpiredNow |
| RuleSetVersionId | bigint, nullable | Null now; parent version reference added/validated only when that table is introduced |
| BeforeSnapshot | nvarchar(max), nullable | Null only on create; bounded valid canonical JSON |
| AfterSnapshot | nvarchar(max), required | Complete resulting program business/audit snapshot |
| SnapshotSchemaVersion | smallint, required | Explicit format version for durable historical reads |
| PerformedBy | nvarchar(100), required | Trusted actor ID, same as resulting ModifiedBy |
| PerformedDate | datetimeoffset(7), required | Trusted UTC recorded timestamp, same as resulting ModifiedDate |
| EffectiveDate | datetimeoffset(7), required | Resulting program start |
| ExpirationDate | datetimeoffset(7), nullable | Resulting program end |
| ChangeReason | nvarchar(1000), required | This event's nonblank reason |
| OperationId | uniqueidentifier, required | Stable client mutation key; no trusted attribution implied |
| RequestHash | binary(32), required | Hash of canonical command identity/content |
| CorrelationId | varchar(64), required | Trace linkage, not an authentication credential |
| ResultRowVersion | binary(8), required | Exact resulting program token for replay |

Snapshots include program code, classification, capabilities, interval/time zone, Created/Modified fields and reason; opaque rowversion is represented consistently. Changed-field diffs are derived from before/after; do not need another mutable diff store. Maximum accepted snapshot size is bounded by the field contract; reject oversized command/history serialization rather than truncate required evidence.

RuleSetVersionId remains null without a FK to a nonexistent future table; do not create the future table just to satisfy the column. Later expansion must add real restrictive ownership-checked relationships. RecordType/Action checks are versioned during approved future expansion, not arbitrary free text.

Indexes/guards:

- Unique `(CoverageProgramId, ProgramEventSequence)` for catalogue events.
- Unique `(PerformedBy, OperationId)` for successful mutation idempotency.
- `(CoverageProgramId, ProgramEventSequence DESC)` for history paging.
- Check valid JSON/null-create semantics, program identity equality, action set, reason/actor and date relationship.
- Deny UPDATE/DELETE on history to the application principal; no cascading FK.

History supports the required current-row audit fields without repurposing the existing generic AuditLog or financial ReserveHistory.

## 3. Mutation writer and transaction protocol

**Planning choice:** use one narrowly scoped SQL Server audited program-mutation writer, invoked by a typed application service. The future approved schema may implement it as a stored procedure; no procedure is authored here. It owns program DML and the single history append, not a separate trigger-generated duplicate history.

For these two tables, application SQL permissions are EXECUTE approved mutation writer and read approved programme/history queries, with no direct table INSERT/UPDATE/DELETE. Verify the application principal has no ownership/privileged-role bypass of these restrictions; otherwise release is blocked pending approved permission remediation. Existing claim/financial permissions are not redesigned in this sprint. Deployment identity has separately governed DDL rights. Database administrators are an operational governance boundary; the application cannot claim a sysadmin is technically unable to change data.

The writer contract:

1. Server policy validates the authenticated principal and permitted command. Trusted actor context is established only by approved server code; body fields cannot select the actor.
2. Acquire a transaction-scoped serialization guard for `(ActorId, OperationId)` before replay lookup. Check canonical RequestHash and original target/type/If-Match. Identical success replay returns original snapshot/ID/result token; mismatch returns conflict.
3. For existing programs, take the program mutation guard, read the committed row and compare expected rowversion, then capture trusted server UTC decision time. For create, capture that time immediately before validation/insertion in the same transaction. Validate allowed fields, interval/classification/capabilities and nonblank reason against this captured time, not a timestamp from before a lock wait.
4. Perform one create/update/expire operation; allocate the next program event sequence under the same guard. Created fields never change. Expire Now uses the captured trusted time; a scheduled end never invents later Modified values.
5. Read the resulting rowversion and append one complete RuleHistory event with matching audit values, operation hash and snapshots.
6. Commit both or roll back both. Return precise domain outcomes; SQL unique-code errors map to 409, not silent success.

Use SQL Server transaction isolation/locking or transaction-scoped application locks to implement these guards, with a documented global order: operation-key guard, then target-program guard. Bound waits/deadlock retries and retain the same operation ID; no replay race may pass two writes. Rowversion remains the API concurrency authority, including direct admin UI calls.

The service never has an unrestricted DbContext SaveChanges path that bypasses history. An insert-history failure cannot leave a changed program; a programme-update failure cannot leave a successful history event.

## 4. Read, request and time contracts

Responses include current program fields, captured AsOfUtc, computed lifecycle status, fixed NotConfigured readiness, and ETag encoded from rowversion. List uses one captured timestamp for both filter/count/items; history orders by event sequence rather than ambiguous equal timestamps.

Command envelopes carry OperationId and ChangeReason; update/expire require If-Match. RequestHash includes command type, target ID where present, original concurrency token, normalized business payload and reason. It excludes correlation transport noise but includes every value that changes intent.

Replay returns the original response/ETag even if later edits occurred; UI reloads latest data afterward. Reusing the key with a new concurrency token is a different command and returns conflict.

Create/expiration date inputs are local dates plus the program zone; stored boundaries are normalized UTC. A future expiration date is at local midnight; ExpireNow requires no client timestamp. Invalid/unsupported zone conversion is a field error, not UTC fallback. Scheduling on today's date is rejected rather than backdating the day's earlier hours.

## 5. Relationships and forward compatibility

```text
CoverageProgram 1 --- many RuleHistory (program events, restrictive)

Later, not Sprint 2A:
CoverageProgram 1 --- many ClaimRuleSetVersion
ClaimRuleSetVersion 1 --- many ClaimRule
ClaimRule --- typed FeatureCreation / ReserveTemplate / CoverageLimit / PaymentValidation
```

Future publication captures selectors/capabilities in immutable manifests and checks current programme validity. Expiry does not mutate versions or pinned claims. Capability edits cannot be treated as retroactive coverage withdrawal; a later reader must never evaluate a historical version by joining live flags.

The parent published-manifest approval and financial safety gates remain outside this catalogue schema. No `ProgramId` is added to FNOL/SubClaims/Payments in Sprint 2A.

## 6. Migration, import and rollback plan

1. Inventory actual table/column/index/permission/procedure definitions and any existing program records. Check collisions with CoverageProgram/RuleHistory names before choosing additive changes.
2. Record schema baseline and approved change history, recoverable backup, normalization/date/capability exceptions and deployment identities.
3. Design reviewed additive tables/constraints/writer/read permissions. If tables exist, extend/align only with approved mapping; never overwrite or duplicate histories.
4. Optional approved initial manifest defines each example's actual classification, dates/capabilities and reason. Omitted declarations remain unresolved; do not auto-fill medical/TLC benefits from names.
5. Existing-data conversion preserves IDs and source facts. Unknown original creator/effective date is a flagged exception; an import event records actual importing actor/time and source provenance without fictional historical creation.
6. Validate uniqueness/date/capability/audit rules before enforcing constraints on preexisting rows. Block uncertain imports until an owner-approved representation is defined.
7. Rehearse writer rollback, no-delete rights, concurrent mutation/replay, API compatibility and runtime non-impact in an authorized SQL Server copy.
8. Enable module only with tested identity/permissions and accepted evidence. Rollback disables the new writer/API/UI and retains all data/history; no destructive down-migration.

This document supplies a strategy, not runnable SQL, seed data, migrations or permission changes.
