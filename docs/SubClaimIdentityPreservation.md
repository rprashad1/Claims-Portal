# SubClaim Identity Preservation

> Implementation note: this proposal records the pre-Sprint-1A baseline. The current save contract uses `Models.SubClaim.SubClaimId` (`long`) as its only persisted identity; `Id` (`int`) is UI-local only. Zero denotes a new feature, negative IDs are rejected, and positive IDs require FNOL ownership and request uniqueness. Draft saves and conversion retain existing rows and financial references. See the [validation failure analysis and implementation status](./SubClaimValidationFailureAnalysis.md) for the follow-up fix and regression coverage. The historical recreation paths below are not the current implementation.

## Purpose and scope

This document proposes a design to preserve SubClaim identity across draft saves and FNOL conversion. Its primary objective is to keep existing financial references valid without changing FNOL or Claims business workflows. It is a design document only; no code, database schema, or migration has been changed.

## Executive recommendation

Treat `SubClaimId` as an immutable database identity for every persisted SubClaim, not only after financial activity begins. Replace claim-save delete-and-recreate behavior with transactional reconciliation:

- Load existing SubClaims for the FNOL and update them by their stable IDs.
- Create rows only for genuinely new features.
- Never identify an existing feature by list position, claimant name, coverage, or a recomputed feature number.
- Do not delete omitted SubClaims implicitly during a save. Use an explicit, audited removal/withdrawal operation; retain the row if any financial references exist.
- Preserve `Payment.SubClaimId` and `Reserve.SubClaimId`. Preserve each Reserve row so its `ReserveHistory` remains reachable through `ReserveHistory.ReserveId`.

The original UI/domain `Models.SubClaim.Id` is an `int`, while the persisted `Data.SubClaim.SubClaimId` is a `long`. The save contract now carries `Models.SubClaim.SubClaimId` as a `long` without narrowing conversions; UI-local `Id` values must never serve as persisted identities. For features not yet persisted, a stable client-generated feature key or an equivalent idempotency key remains a recommendation so retries after a lost response cannot create duplicates.

## Current recreation paths

The current recreation behavior is in `DatabaseClaimService`:

| Flow | Current behavior | Identity impact |
|---|---|---|
| Draft save: `SaveFnolDraftWithDetailsAsync` | Saves the FNOL, calls `ClearRelatedEntitiesAsync`, then `SaveRelatedEntitiesAsync` ([DatabaseClaimService.cs:342](../Services/DatabaseClaimService.cs#L342), [DatabaseClaimService.cs:345](../Services/DatabaseClaimService.cs#L345)). | Existing SubClaims are removed and recreated on every draft update. |
| FNOL conversion / completed save: `SaveCompleteFnolAsync` | Saves the FNOL, calls the same clear-and-rebuild sequence ([DatabaseClaimService.cs:433](../Services/DatabaseClaimService.cs#L433), [DatabaseClaimService.cs:436](../Services/DatabaseClaimService.cs#L436)). | Existing draft SubClaims are removed and recreated during conversion; subsequent completed saves repeat this behavior. |
| Shared removal helper: `ClearRelatedEntitiesAsync` | Loads all SubClaims for the FNOL and calls `RemoveRange` ([DatabaseClaimService.cs:474](../Services/DatabaseClaimService.cs#L474), [DatabaseClaimService.cs:498](../Services/DatabaseClaimService.cs#L498)). | The shared destructive step invalidates identity regardless of which save flow called it. |
| Shared creation helper: `SaveRelatedEntitiesAsync` | Builds a new `Data.SubClaim` for every submitted model and calls `SubClaims.Add` ([DatabaseClaimService.cs:1494](../Services/DatabaseClaimService.cs#L1494), [DatabaseClaimService.cs:1525](../Services/DatabaseClaimService.cs#L1525)). | New database identities are assigned after every clear. Feature numbers and SubClaimNumbers are also recalculated from list order/base claim identifier. |

`SaveFnolAsDraftAsync(Data.Fnol)` updates or creates only the FNOL header; it does not call the SubClaim clear-and-rebuild helpers ([DatabaseClaimService.cs:204](../Services/DatabaseClaimService.cs#L204)). It is not a current SubClaim recreation path.

`CreateSubClaimAsync` is a separate add-new-row operation, not a delete/recreate operation ([DatabaseClaimService.cs:2913](../Services/DatabaseClaimService.cs#L2913)). Repository search found no caller for it. `UpdateSubClaimAsync` exists but is not used by the two aggregate-save flows; those flows must be changed directly rather than assuming this method already provides reconciliation.

The request contract carries `ClaimData`; identity is represented indirectly by each `Models.SubClaim.Id` (`int`), rather than an explicitly named `SubClaimId` (`long`) ([DatabaseClaimService.cs:18](../Services/DatabaseClaimService.cs#L18), [Claim.cs:251](../Models/Claim.cs#L251), [ClaimsPortalDbContext.cs](../Data/ClaimsPortalDbContext.cs)). Avoid silently treating a missing/zero ID as proof that an existing feature is new.

## Proposed save behavior

### Identity and matching rules

1. A persisted `SubClaimId` is immutable. No claim save, draft save, conversion, reorder, renumber, or financial operation may replace it.
2. Match existing rows by `SubClaimId` and verify that each ID belongs to the FNOL being saved. Reject duplicate IDs in one request and IDs belonging to another FNOL.
3. For a new, unsaved feature, accept no persisted ID and create exactly one row. Assign and return the database ID.
4. To make new features safe across retries before the ID is returned, include a stable `ClientFeatureKey` (GUID) in the save contract and persist it with a unique `(FnolId, ClientFeatureKey)` constraint, or provide an equivalent idempotent aggregate-save mechanism. On retry, resolve the same feature rather than inserting another row.
5. If neither a valid persisted ID nor a stable client key is supplied for a feature on an existing FNOL, do not guess based on list order, claimant name, or coverage. Reject the ambiguous save with a useful validation error rather than risking a duplicate or reassignment.
6. Preserve `FeatureNumber` and `SubClaimNumber` for existing rows. Allocate unused values to new rows; do not renumber existing features when the request order changes or the FNOL receives its claim number.

### Reconciliation algorithm

Within one database transaction:

1. Load and track the FNOL and all its current SubClaims.
2. Validate incoming identifiers and client keys for uniqueness and FNOL ownership.
3. For each incoming existing feature, update only approved nonfinancial properties on the matching tracked row. Preserve primary key, creation metadata, business identifiers, and financial values.
4. Route reserve changes through the reserve/ledger posting operation. Claim intake saves must not overwrite reserve balances, paid amounts, recoveries, reimbursements, salvage, or subrogation values on an existing feature.
5. For each genuinely new feature, insert one SubClaim with a new stable identity and identifiers. Create its initial reserve setup through one designated reserve-baseline posting operation, made transactional and idempotent; do not reseed existing features on every save.
6. Do not infer deletion from a feature being absent from the incoming collection. Preserve omitted rows and references. If the business supports removal, use a separate explicit operation: it must reject hard deletion when financial activity exists and otherwise follow a documented soft-removal policy.
7. Save the aggregate and return the persisted SubClaim IDs/client keys so the caller can include them on later draft saves and conversion.

The current `ClearRelatedEntitiesAsync` also clears non-SubClaim related rows. The SubClaim preservation change must remove SubClaims from that bulk-delete behavior and reconcile them separately. Other related-entity behavior should be kept within the same save transaction where practical, but should not be redesigned as part of this initiative.

### Draft save and FNOL conversion

- **First draft save:** Create each new SubClaim once and return its persisted identity and client key.
- **Subsequent draft saves:** Update matching rows in place. Reordering or editing descriptive data must not change IDs or create duplicate features.
- **FNOL conversion:** Load the existing draft rows by identity and update them in place. Conversion may set the FNOL's ClaimNumber and status, but must not recreate SubClaims, regenerate their IDs, or regenerate existing SubClaimNumbers.
- **Completed-claim save:** Use the same reconciliation rules as draft save and conversion; do not reintroduce a delete-and-rebuild branch for completed claims.
- **Financial relationships:** Do not rewrite `Payments.SubClaimId` or `Reserves.SubClaimId` as a side effect of save. Do not delete or recreate a Reserve row to associate a feature. `ReserveHistory` currently reaches the feature through its ReserveId, so preserving the Reserve row and its SubClaimId preserves that chain.

## Database and migration strategy

Do not re-key existing SubClaims. The existing `SubClaimId` values are the IDs to preserve; migration should strengthen the relationships around them.

### Pre-migration profiling

1. Take a recoverable backup and record table counts for SubClaims, Payments, Reserves, and ReserveHistory.
2. Profile Payments whose SubClaimId has no matching SubClaim, Reserves whose SubClaimId has no matching SubClaim, and ReserveHistory rows whose ReserveId has no matching Reserve.
3. Identify duplicate or missing SubClaimNumber/FeatureNumber values and compare draft and converted records using FNOL ID, claim number, feature data, and existing financial references.
4. Inventory deployed foreign keys, delete cascades, indexes, stored procedures, and other writers. The repository's SQL scripts are not proof of the deployed schema.
5. Create a reviewed mapping for any already-orphaned financial records. Do not auto-match ambiguous records by claimant name or feature order; preserve source values and record each approved repair.

### Additive schema changes and rollout

1. Add the stable client feature key if needed for unsaved-feature retries. Backfill a unique key for existing rows, then add a unique constraint/index scoped to the FNOL. Keep the key nullable only if a compatibility period requires it.
2. Confirm `Payments.SubClaimId` and `Reserves.SubClaimId` have suitable indexes. After orphan remediation, add foreign keys to `SubClaims.SubClaimId` with restrictive/no-action delete behavior, not cascading deletes. Keep the ReserveHistory-to-Reserve relationship restrictive as well.
3. Consider a `rowversion`/concurrency token on SubClaims or an equivalent conditional update so concurrent saves cannot silently overwrite one another.
4. Deploy the new save behavior to all application instances before enabling constraints or allowing saves through mixed old/new versions. An old instance still calling the bulk-delete helper can undo identity preservation.
5. Enable ID/key-based reconciliation, observe identity/reference checks, then remove the SubClaim deletion from the old helper. Keep a rollback plan that does not restore delete-and-recreate behavior.
6. Reconcile initial reserve rows separately and idempotently. Never fabricate or rewrite historical ReserveHistory to make the migration appear clean; record corrections as approved, attributable transactions.

Any constraint addition should be staged after profiling and remediation. If data quality prevents a foreign key from being enabled safely, retain an explicit exception report and block destructive operations until the affected records are resolved.

## Testing strategy

### Focused persistence tests

- First draft save creates one SubClaim; repeated saves with the returned ID/key update the same row.
- Draft save changing claimant/coverage details or reordering features leaves each persisted ID and feature number unchanged.
- FNOL conversion of an existing draft preserves all SubClaim IDs, SubClaimNumbers, Reserve IDs, and Payment/Reserve references.
- Saving a completed claim again preserves identities and does not create duplicate SubClaims or initial reserve setups.
- A new feature is created once; retrying the same request with the same client key returns/updates that row.
- An omitted feature is not implicitly deleted.
- Duplicate IDs, a SubClaim ID from another FNOL, or an ambiguous missing identity are rejected without partial writes.
- A reserve/financial field supplied in ordinary claim-save input cannot overwrite the persisted financial projection; reserve changes require the financial posting path.
- Failure during reconciliation or reserve setup rolls back the aggregate transaction and does not leave a deleted, duplicated, or partially associated feature.
- Concurrent updates produce a conflict or deterministic merge response rather than replacing identity or silently losing updates.

### Relationship and migration tests

- Before and after draft save/conversion, assert every existing Payment.SubClaimId still resolves to the same SubClaim.
- Assert every existing Reserve.SubClaimId resolves to the same SubClaim and every ReserveHistory row still resolves through its unchanged ReserveId.
- Verify restrictive foreign keys reject deletion of a referenced SubClaim/Reserve and do not cascade-delete financial records.
- Run the migration against a production-like copy containing legacy data, including orphaned references; verify the migration reports and does not silently remap ambiguous records.
- Verify rollback and retry behavior for the schema rollout and application deployment sequence.

### Workflow regression tests

Exercise new FNOL creation, multiple draft saves, review, conversion, completed-claim save, feature ordering, and feature addition/removal. Confirm that nonfinancial FNOL fields, claimant links, statuses, and existing UI behavior remain correct while financial identities remain stable.

## Acceptance criteria

- A persisted SubClaimId never changes during draft save, FNOL conversion, or subsequent claim saves.
- Existing features are updated in place; claim saves do not bulk-delete and recreate SubClaims.
- Every existing Payment and Reserve still references the same SubClaim after save and conversion.
- Every existing ReserveHistory record remains reachable through its unchanged ReserveId.
- New features receive one stable identity, including on request retry.
- Ambiguous/missing identifiers fail safely rather than creating duplicate or misattributed financial records.
- No claim-save path overwrites existing financial values or bypasses reserve/ledger posting.
- No code, schema, or migration changes are part of this document deliverable.
