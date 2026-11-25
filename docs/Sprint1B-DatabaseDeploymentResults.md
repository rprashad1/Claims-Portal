# Sprint 1B Database Deployment Results

## Result

**PASS - migration 023 deployed and committed to the user-confirmed development database.**

The three nullable ReserveHistory ledger extensions, PaymentIssued uniqueness index, and updated payment-creation procedure are installed. Persisted definitions and original financial rows were verified after reconnecting.

**No application code, entity models, services, migration source, financial rows, balances, payment statuses, or SubClaim identities were changed by this deployment. No unrelated schema changes were applied.**

## Target and authorization

| Item | Verified value |
|---|---|
| Server | `HICD09062024\SQLEXPRESS` |
| Database | `ClaimsPortal` |
| Environment | User explicitly confirmed this exact database is development-only |
| Writer coordination | User confirmed all payment/reserve writers were stopped or idle and would remain so during deployment/verification |
| Server version | `16.0.1220.3` |
| Edition | Express Edition (64-bit) |
| Database state | ONLINE / READ_WRITE |
| Recovery model | SIMPLE |
| Deployment started | 2026-11-20 09:42:30 -05:00 |
| Transaction committed | 2026-11-20 09:42:31 -05:00 |
| Reconnection verification completed | 2026-11-20 09:42:31 -05:00 |
| Independent verification connection | 2026-11-20 09:43:24 -05:00 |

Development and Production configuration were previously observed to name the same target. Execution proceeded only after the user confirmed its development-only identity; configuration files were not edited. No second database or server was deployed.

Reviewed inputs:

- [Sprint1B-DatabaseReadinessReview.md](./Sprint1B-DatabaseReadinessReview.md)
- [Sprint1B-DatabaseDeploymentGuide.md](./Sprint1B-DatabaseDeploymentGuide.md)
- [ReserveHistorySchemaMismatch.md](./ReserveHistorySchemaMismatch.md)
- [023_Payment_Issue_Ledger.sql](../Database/023_Payment_Issue_Ledger.sql)

Deployed migration SHA-256, unchanged after execution:

```text
E008283A34701603247998FE995D66790E57B7A9A9E9E57B636C24C84890C6A7
```

## Predeployment validation

| Check | Result |
|---|---|
| Correct server and database | PASS |
| `dbo.ReserveHistory` exists | PASS |
| `dbo.Reserves` exists | PASS |
| `dbo.Payments` exists | PASS |
| `dbo.PaymentAudit` exists | PASS |
| `dbo.PaymentDetails` and `dbo.SubClaims` exist | PASS |
| Original ReserveHistory shape | Nine columns; three intended extensions absent |
| Existing ReserveHistory indexes | Original clustered PK and `IX_ReserveHistory_ReserveId`; no equivalent filtered index |
| `Payments.CheckAmount` prerequisite | Present, nullable DECIMAL(18,2) |
| Procedure referenced columns | Present; complete postdeployment dependency resolution also passed |
| Duplicate non-null PaymentIssued references | Zero duplicate rows/groups |
| Orphan ReserveHistory-to-Reserves references | Zero |
| PaymentIssued rows without a resolvable payment | Zero |
| Other sessions connected to the target database at preflight | None observed |
| Enabled database/server DDL triggers | None observed |
| Deployment/backup permissions | CONTROL and BACKUP DATABASE available |
| Existing procedure signatures | None; no re-signing required |
| Existing procedure recovery capture | Actual installed definition and metadata captured before replacement |

These are live deployment observations, superseding the earlier 09:19 schema snapshot for this development target. The older investigation/readiness documents remain historical records, not descriptions of the newly deployed state.

## Backup and execution controls

A **full COPY_ONLY backup with CHECKSUM** completed before schema changes. `RESTORE VERIFYONLY ... WITH CHECKSUM` succeeded. Independent `msdb` verification confirmed a completed full backup, copy-only/checksum flags, and `is_damaged = 0`.

Server-local recovery file:

```text
C:\Program Files\Microsoft SQL Server\MSSQL16.SQLEXPRESS\MSSQL\Backup\ClaimsPortal_PreSprint1B_20261120_094230_62a6e12b.bak
```

The backup was retained; it was not copied into the repository. VERIFYONLY is backup-readability verification, **not a completed test restore**.

Execution used one dedicated integrated-security connection and:

- The exact migration file, split at its GO delimiters into seven batches.
- All required filtered-index SET options: ANSI_NULLS, QUOTED_IDENTIFIER, ANSI_PADDING, ANSI_WARNINGS, ARITHABORT, and CONCAT_NULL_YIELDS_NULL ON; NUMERIC_ROUNDABORT OFF.
- XACT_ABORT ON, bounded command/lock timeouts, and fail-fast exception handling.
- One outer Serializable transaction spanning every migration batch and precommit verification.
- Exclusive transaction-duration locks on the six tables in the row-count section to prevent writes during baseline and precommit comparisons.
- Precommit checks of column/index/procedure definitions, row fingerprints, procedure permissions/parameters, original FK metadata, and unrelated schema metadata.

All deployment batches and precommit checks passed; the transaction committed. No migration DML or payment-creation/issue procedure was executed. Reconnection checks confirmed the committed result. The dedicated deployment connection subsequently reported `XACT_STATE() = 0` and `@@TRANCOUNT = 0` in a standalone transaction-state query and was disposed.

## Changes applied

### ReserveHistory ledger extensions

| Column | Before | Verified after |
|---|---|---|
| `BeginningOutstandingReserve` | Absent | DECIMAL(18,2) NULL |
| `ReserveChangeAmount` | Absent | DECIMAL(18,2) NULL |
| `PaidAmount` | Absent | DECIMAL(18,2) NULL |

All three are ordinary, noncomputed columns with no default or backfill. The original nine columns retained their definitions. The table now has **12 columns**.

All 16 preexisting events have NULL in each extension. **Zero existing rows acquired a populated ledger extension.** No historical amounts were reconstructed or replaced.

### PaymentIssued uniqueness protection

| Property | Verified result |
|---|---|
| Name | `UX_ReserveHistory_PaymentIssued_ReferenceId` |
| Table | `dbo.ReserveHistory` |
| Type | NONCLUSTERED |
| Unique | Yes |
| Enabled | Yes |
| Single key | `ReferenceId`, ordinal 1, ascending |
| Stored filter | `([ChangeType]=N'PaymentIssued' AND [ReferenceId] IS NOT NULL)` |
| Duplicate matching references after deployment | Zero |
| Equivalent redundant issue index | None |

The original clustered primary key `PK__ReserveH__B44948DB8849FBE9` and `IX_ReserveHistory_ReserveId` remain enabled and unchanged. ReserveHistory now has three indexes.

The original FK `FK__ReserveHi__Reser__52E34C9D` remains enabled/trusted, references `dbo.Reserves(ReserveId)` through `ReserveId`, and retains NO_ACTION on delete.

### Payment creation procedure

`dbo.sp_CreatePaymentIfReserveAvailable` was altered in place. Its original creation timestamp remains 2026-02-06 11:34:56.790; its modification timestamp is 2026-11-20 09:42:30.893.

Verification compared the **entire installed definition** with the procedure batch in migration 023, normalizing only line endings, outer whitespace, and CREATE/ALTER declaration spelling. It matched before commit and again after reconnecting.

| Contract | Verified result |
|---|---|
| Parameters | Original six parameters retained in the same order/types |
| Signature | ClaimNumber NVARCHAR(50), SubClaimId BIGINT optional, CategoryId INT, ReasonId BIGINT optional, Amount DECIMAL(18,2), CreatedBy NVARCHAR(100) |
| Persisted module settings | ANSI_NULLS and QUOTED_IDENTIFIER ON |
| Reserve selection | Latest eligible ReserveId, descending |
| Validation definitions | THROW checks for missing reserve, nonpositive amount, and insufficient availability |
| Creation definitions | Pending payment, CheckAmount equal to Amount, correlated CreatePayment audit |
| Transaction definitions | Explicit payment/audit transaction, XACT_ABORT, TRY/CATCH and rethrow |
| Reserve/history writes during creation | No reserve UPDATE or ReserveHistory INSERT in the installed definition |
| Dependency binding | Reserves, Payments, and PaymentAudit references/columns fully resolved |
| Explicit object permissions | None before or after; no grants/revokes performed |
| Module signatures | None before or after |

Parameter metadata, explicit permissions, and original FK metadata compared equal before and after deployment. Effective access for every possible external runtime principal was not tested; unchanged grants are not a substitute for caller-specific authorization testing.

## Row counts and financial-data preservation

Counts were collected under the deployment transaction's locks, compared before commit, and verified again on a new connection after commit.

| Table | Before | Before commit | After reconnect | Result |
|---|---:|---:|---:|---|
| ReserveHistory | 16 | 16 | 16 | Unchanged |
| Reserves | 15 | 15 | 15 | Unchanged |
| Payments | 4 | 4 | 4 | Unchanged |
| PaymentAudit | 4 | 4 | 4 | Unchanged |
| PaymentDetails | 0 | 0 | 0 | Unchanged; empty |
| SubClaims | 291 | 291 | 291 | Unchanged |

Counts alone were not treated as sufficient. SQL Server computed SHA-256 fingerprints of complete, primary-key-ordered JSON rowsets, including null values, using the **same predeployment column list** in all three comparisons. This covered every original column, including keys, references, financial values, statuses, and audit fields, without exporting raw business rows. All nonempty table fingerprints matched; PaymentDetails remained empty in every comparison.

Matching before/precommit/postcommit fingerprints:

| Table | SHA-256 |
|---|---|
| ReserveHistory | `5E9296F08E1866D4E56F69651E635D52ECF40473FF0B5E88DA166CCF73767357` |
| Reserves | `6AD8677A3442424D008368202EDDB1066C6FE000F7170E6A7070EC8B6CCC19EE` |
| Payments | `5581AA71430755DD06E5C9DC0D2FD157F7DE4E22A982AE714D85E187D2B5BE5F` |
| PaymentAudit | `7DD7E30116D553D83CC48F8525322B4CBBF4DC6788FDB302165EF5520660E343` |
| SubClaims | `BF94EFCFFB0E84003D2925AEAD752007BC28369079E488DC187A8E8DC640BE79` |

A separate deterministic schema manifest compared original object identities, columns/defaults/computed definitions, indexes, foreign keys, check constraints, and other SQL module definitions. Excluding only the approved three new columns, named index, and target procedure definition, the manifests matched exactly:

```text
Before: E9AD70AFE4CE51BEA211A10152646A6DF8B008B446FFA3C822D532B7665A17D8
After:  E9AD70AFE4CE51BEA211A10152646A6DF8B008B446FFA3C822D532B7665A17D8
```

This supports the bounded result: original data and captured unrelated schema definitions were preserved, rather than merely obtaining a successful migration exit code.

## Scope limits and follow-up

- The four existing payments remain Pending.
- The original history remains 14 Setup events and two legacy Payment events; none was reclassified, deleted, reconciled, or backfilled.
- This was **schema deployment and structural/data-preservation verification**, not authorization to process legacy payments through a new accounting workflow. Legacy financial interpretation/caller compatibility still needs the separate application/Finance review described in the deployment guide.
- No payment was created, approved, issued, retried, or used as a duplicate-insert test, even within a rollback transaction. Those tests would touch financial rows and were outside this authorization.
- The filtered unique index's definition, enabled state, and duplicate-free population were verified; live negative DML enforcement and workflow/concurrency behavior were not exercised.
- No application build, code edit, dependency installation, restart, application deployment, migration 021/022 execution, or production database deployment was performed.
- Keep the verified backup and captured original procedure for recovery. No rollback was needed. Do not remove the new fields/index or restore legacy create-time reservation behavior casually after new financial activity.

**Final status: the requested development schema changes are committed and verified; financial data is unchanged.**
