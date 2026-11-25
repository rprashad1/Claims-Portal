# Sprint 1B Database Readiness Review

## Decision

**HOLD for unconditional deployment approval.** Migration [023_Payment_Issue_Ledger.sql](../Database/023_Payment_Issue_Ledger.sql) is structurally appropriate for the **last recorded ClaimsPortal schema** and contains no direct financial-row deletion or destructive table alteration. It is suitable for a controlled deployment **after the release gates below are satisfied**, not for blind standalone execution.

The principal risks are partial multi-batch deployment, an intentional change to the installed procedure's accounting behavior, incomplete SET-option initialization, and name-only existence guards. There is no confirmed destructive data operation or confirmed duplicate-index condition in the recorded database.

**No SQL, application code, deployment command, or test was executed for this review.** Only this report was created; application code, models, services, SQL scripts, and database state were not changed.

## Evidence and limits

Reviewed:

- The complete [migration 023](../Database/023_Payment_Issue_Ledger.sql).
- The prior [ReserveHistorySchemaMismatch.md](./ReserveHistorySchemaMismatch.md), including actual SQL Server metadata and installed procedure observations.
- [Sprint1B-DatabaseDeploymentGuide.md](./Sprint1B-DatabaseDeploymentGuide.md).
- The [ReserveHistory decimal/index mapping](../Data/ClaimsPortalDbContext.cs#L256) and [initial Payments schema](../Database/011_Create_PaymentModule.sql#L174).

The database evidence is dated **2026-11-20 09:19:00 -05:00**, for `HICD09062024\SQLEXPRESS`, database `ClaimsPortal`. It recorded:

- All three proposed ledger columns absent.
- No unique filtered issue-event index, including an equivalent index under another name.
- Zero duplicate groups for non-null PaymentIssued ReferenceIds.
- An enabled/trusted ReserveHistory-to-Reserves foreign key and the original primary/ReserveId indexes.
- An installed legacy payment-creation procedure that decremented Available and inserted PaymentReserved history.
- No conventional migration-history table establishing an execution record.

**This is not a new inspection of live SQL Server.** Current duplicates, schema drift, active sessions, server version, permissions, free space, external callers, backups, and legacy payment balances were not reverified. A source-only review cannot certify those conditions without the separately authorized preflight described in the deployment guide.

## 1. Destructive changes

| Migration operation | Destructive to existing rows/schema? | Assessment |
|---|---|---|
| Add `BeginningOutstandingReserve DECIMAL(18,2) NULL` | No | Additive, nullable, no backfill/default |
| Add `ReserveChangeAmount DECIMAL(18,2) NULL` | No | Additive, nullable, no backfill/default |
| Add `PaidAmount DECIMAL(18,2) NULL` | No | Additive, nullable, no backfill/default |
| Check duplicate issue references | No | Read-only check; throws instead of deleting/reconciling duplicates |
| Create filtered unique ReferenceId index | No row deletion | Adds a restriction on future matching writes; can fail on existing duplicates |
| Create/alter the payment-creation procedure | Replaces executable behavior | Intentional, non-additive procedure change; capture the actual live definition first |

There is **no** DROP TABLE, DROP COLUMN, TRUNCATE, data cleanup DELETE, existing-row UPDATE, identity reseed, SubClaim re-keying, or FK reassignment in the migration.

The Payment/PaymentAudit INSERTs and transaction statements appear **inside the procedure definition** ([023_Payment_Issue_Ledger.sql:74](../Database/023_Payment_Issue_Ledger.sql#L74)). Deploying CREATE OR ALTER does not execute that procedure body or create payments/audit rows.

The procedure replacement is therefore a **behavioral compatibility change**, not historical financial-data deletion. It is still significant enough to require a coordinated cutover.

## 2. Data loss and financial-integrity risks

### Direct row loss: no operation identified

The new fields are nullable, match the code's decimal(18,2) mappings, and leave old records' existing values intact. Existing extension values, if any already exist following another deployment, are not overwritten by these guards.

However, null extensions on legacy rows are **not reconstructed financial history**. Reports must not assume migration 023 backfills paid totals, classifies old ChangeTypes, or proves historic reserve balances. Do not repair unknown history by filling arbitrary zeros or resetting reserves.

### Procedure replacement: confirmed behavior change

The recorded installed procedure reserves Available and inserts PaymentReserved during creation. The replacement instead:

- Creates Pending with `CheckAmount = Amount`.
- Inserts a correlated CreatePayment audit.
- Does **not** change reserve balances or insert ReserveHistory during creation.
- Leaves issue-time financial posting to the compatible application service.

This removes the alternate create-time deduction path, but breaks assumptions of any legacy caller that still expects creation to reserve money. No application caller was found in the prior investigation; external jobs/manual callers remain unverified.

Legacy Pending/Approved payments may already have reserved availability, and old issued payments may have accounting effects recorded under different conventions. Migration 023 **does not reconcile them**. Reissuing/reprocessing these payments under new semantics without Finance classification can create inconsistent balances even though the migration itself deletes nothing.

**Gate:** approve a legacy exception/cutover policy and ensure all payment writers use a compatible workflow before reopening access.

### Partial deployment: confirmed script property

The three ALTERs, duplicate check, index creation, and procedure replacement are separate GO batches ([023_Payment_Issue_Ledger.sql:4](../Database/023_Payment_Issue_Ledger.sql#L4)).

There is no encompassing migration transaction. `SET XACT_ABORT ON` does not undo previously committed batches, and the transaction inside the newly defined procedure is not a deployment transaction.

Examples:

- A duplicate check fails after all three columns have already been added.
- Index creation fails after the columns exist, leaving the old procedure installed.
- A non-fail-fast runner continues to replace the procedure even though the index was not created.

These are inconsistent deployment states, not automatic row deletion. Keep writers frozen; use the reviewed one-connection transaction/fail-fast approach in the [deployment guide](./Sprint1B-DatabaseDeploymentGuide.md), or explicitly plan for partial-state recovery.

### Recovery-related loss risk

There is no built-in down migration. Dropping populated extension columns, deleting events, resetting balances/statuses, or restoring an old database after legitimate new activity would create data loss; none is a safe default rollback.

Capture a recoverable backup and the **actual installed procedure**, settings, permissions, and any signatures. An ALTER can remove module signatures; arrange re-signing if the deployed module relies on them. Do not assume the repository's current initial procedure matches the installed legacy definition.

Prefer retaining additive schema and rolling forward. Any return to create-time reservation behavior must be paired with compatible application/caller behavior and Finance approval.

## 3. Duplicate index risk

### Recorded database: no existing duplicate-index condition

The earlier inspection found only the history primary key and `IX_ReserveHistory_ReserveId`. Neither is equivalent to a unique index on ReferenceId filtered to non-null PaymentIssued references. Adding the intended index would not duplicate those two indexes.

### Rerun and drift risks

The migration checks **only** the exact index name `UX_ReserveHistory_PaymentIssued_ReferenceId` ([023_Payment_Issue_Ledger.sql:29](../Database/023_Payment_Issue_Ledger.sql#L29)).

| Situation | Actual migration behavior | Required response |
|---|---|---|
| Correct same-name index already exists | Skips creation | Verify its full definition/enabled state before treating rerun as complete |
| Equivalent index exists under a different name | Attempts another index | Duplicate logical indexes/storage/write overhead are possible; resolve in a reviewed DBA plan |
| Same-name index is nonunique, disabled, or wrongly keyed/filtered | Skips creation | False readiness: required correctness protection may still be absent |
| Duplicate PaymentIssued references exist | Throws 51000 | Stop; no automatic deletion/cleanup is justified |
| Writes race with duplicate check/index creation | Later creation can fail or block | Freeze/drain writers and use a single deployment runner |

The EF model does not explicitly set the database index name ([ClaimsPortalDbContext.cs:273](../Data/ClaimsPortalDbContext.cs#L273)). A future EF-created differently named index is a plausible source of duplicate logical indexes; it was **not present in the recorded snapshot**.

Required semantics: **unique, enabled, single key ReferenceId**, predicate equivalent to `ChangeType = N'PaymentIssued' AND ReferenceId IS NOT NULL`. A `(ReserveId, ReferenceId)` unique key is not equivalent. The filter deliberately excludes null references and non-issue rows; it does not certify traceability of legacy null-reference events.

## 4. Deployment blockers and release gates

Distinguish confirmed script limitations from unverified environment conditions. No new live query was authorized, so unknown conditions are **not asserted to be actual database defects**.

| Gate | Evidence / risk | Required clearance |
|---|---|---|
| Correct server/database | Script has no USE or target assertion | Explicitly target and verify the approved instance/database; do not rely on login defaults |
| Fresh schema/duplicate preflight | Available observations are dated | Recheck actual objects and duplicate groups immediately before deployment; recorded zero duplicates is not a future guarantee |
| Baseline dependencies | 023 assumes ReserveHistory, Reserves, Payments, and PaymentAudit exist | Validate referenced columns, identity/default behavior, dependencies, and constraints |
| `Payments.CheckAmount` | Replacement INSERT explicitly references it ([023_Payment_Issue_Ledger.sql:77](../Database/023_Payment_Issue_Ledger.sql#L77)) | Verify actual decimal(18,2) column; it is in initial script 011, not added by 021; its live definition was not certified by the focused history review |
| Existing same-name columns/index | Guards check existence, not full compatibility | Stop on type/precision/nullability/computed/default drift or incorrect index semantics; do not count a skipped batch as validation |
| Filtered-index SET options | Script explicitly sets only ANSI_NULLS, QUOTED_IDENTIFIER, and XACT_ABORT | Ensure ANSI_PADDING, ANSI_WARNINGS, ARITHABORT, CONCAT_NULL_YIELDS_NULL are ON and NUMERIC_ROUNDABORT is OFF as well; verify runtime writers' settings |
| SQL Server/tool support | CREATE OR ALTER requires SQL Server 2016 SP1+; GO is a client batch delimiter | Confirm server capability and a GO-aware runner; do not send the whole file as one raw ADO.NET command |
| DDL/metadata permissions | Prior account could view definitions; deployment ALTER/CREATE rights are not established | Use an approved deployment principal with required table/procedure/database permissions; metadata invisibility can mislead COL_LENGTH/existence guards |
| Fail-fast and transaction handling | Multi-batch deployment is not atomic by itself | Use the reviewed deployment packaging and do not continue after failed batches |
| Blocking/log/disk capacity | ALTER/index operations need locks/resources; no online option is specified | Rehearse duration; plan maintenance, transaction-log/disk capacity, and timeout/rollback handling |
| Caller and legacy-data compatibility | Installed procedure behavior changes; external callers/legacy reserved payments are unclassified | Freeze all relevant writers, classify legacy activity, and obtain Finance/application sign-off |
| Procedure permissions/signatures | Definition changes can affect module-signing dependencies | Preserve/verify effective permissions and restore required signatures after deployment |
| Recovery evidence | No restore readiness or live procedure backup was verified here | Capture verified recovery evidence and approve a non-destructive rollback/roll-forward decision path |
| Postmigration verification | Successful script completion is not definition equivalence | Compare all 12 history columns, index key/filter/state, procedure content/parameters, original references/balances, and zero open transactions before releasing writers |

The three absent ledger columns and missing intended index in the recorded database are **the migration's intended work**, not by themselves reasons to reject it. The unresolved gates above are why this review cannot provide unconditional deployment approval.

## 5. Conditional readiness criteria

Proceed only when the change owner records that:

1. The target still matches the expected baseline, or any drift has a reviewed resolution.
2. Duplicate groups are absent; all relevant dependencies, permissions, SET options, and version/runner capabilities are verified.
3. There is no unaddressed equivalent/wrong/disabled index or incompatible same-name column.
4. All financial writers are frozen/drained; incompatible legacy callers cannot remain active during cutover.
5. Legacy reserved/posted payments have an approved treatment; no automatic historical repair is inferred from this migration.
6. Backup/procedure capture, rehearsal, fail-fast deployment, and partial-failure recovery are approved.
7. Structural verification and controlled SQL Server create/approve/issue/retry validation pass before reopening writes. InMemory tests do not establish SQL Server deployment readiness.

Use the existing [deployment guide's verification queries and rollback plan](./Sprint1B-DatabaseDeploymentGuide.md) for the authorized execution window. This review adds no SQL script or execution step to the repository.

## Final assessment

- **Destructive table/data changes:** none identified in migration 023.
- **Direct data loss risk:** no row-removal or historical-value rewrite identified; unsafe recovery and mixed accounting workflows remain material operational risks.
- **Duplicate index risk:** none observed in the dated database snapshot; possible under schema drift because the guard checks only one name.
- **Deployment readiness:** **conditional / HOLD pending preflight and release-gate evidence**. Structurally compatible with the recorded schema, but not certified against a newly inspected live database and not safe to treat as an unattended, self-validating migration.
