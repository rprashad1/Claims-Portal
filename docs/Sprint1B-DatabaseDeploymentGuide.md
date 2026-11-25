# Sprint 1B Database Deployment Guide

## Purpose and execution boundary

Prepare deployment of the **currently implemented payment create/approve/issue ledger changes** represented by [023_Payment_Issue_Ledger.sql](../Database/023_Payment_Issue_Ledger.sql) and [PaymentWorkflowService.cs](../Services/PaymentWorkflowService.cs).

**Documentation only: no SQL, deployment commands, application code, or tests were executed while preparing this guide. No application, entity, service, or database changes were made.** All command/SQL examples below are instructions for a separately authorized deployment.

The earlier [ReserveHistory schema investigation](./ReserveHistorySchemaMismatch.md) supplies the database observations. They are a dated baseline, not a fresh inspection or assurance that the database is still unchanged.

### Scope boundary

The broader [Sprint 1 plan](./Sprint1-FinancialIntegrity.md) and [proposed financial data model](../specs/001-claims-modernization-financials/data-model.md) describe additional future capabilities. This guide does **not** deploy typed references, effective/accounting dates, recovery components, month-end snapshots, approval-capacity commitments, void postings, rowversion columns, or generic idempotency keys.

The implemented service:

- Creates Pending payments and their details/audit without reserve movement.
- Approves Pending payments without reserve movement or an availability hold.
- Issues only Approved payments, decreasing outstanding reserve once, setting `Available` to the resulting outstanding amount, and adding one `PaymentIssued` history event with paid/reserve components.
- Uses a SQL transaction at Serializable isolation for issue and a unique issue-event index for duplicate protection.

Finance/release owners must approve these **implemented** semantics; approval-hold and void behavior in planning documents must not be presented as already delivered. Retry after a successful issue currently returns a conflict rather than another successful issue response, while preserving one financial effect.

## Current State

Last independently recorded SQL Server observation: **2026-11-20 09:19:00 -05:00**.

| Item | Recorded state |
|---|---|
| Server / database | `HICD09062024\SQLEXPRESS` / `ClaimsPortal` |
| History table | `dbo.ReserveHistory`, 9 columns |
| Missing columns | `BeginningOutstandingReserve`, `ReserveChangeAmount`, `PaidAmount` |
| Existing history indexes | Clustered primary key on `ReserveHistoryId`; nonclustered `IX_ReserveHistory_ReserveId` |
| Required issue-event index | Absent, including any equivalent index under another name |
| Existing ReserveId FK | Enabled/trusted FK to `dbo.Reserves(ReserveId)`; `NO_ACTION` on delete |
| Installed creation procedure | Legacy version decrements `Reserves.Available` and inserts `PaymentReserved` during payment creation |
| Duplicate non-null PaymentIssued references | 0 duplicate groups at inspection time; must be checked again |
| Migration 023 deployment state | Its current column/index/procedure effects were absent |
| Execution history | No conventional migration-history table found; no proof that an earlier attempt never occurred |

The installed procedure was not identical to the current local initial script. **Capture the actual deployed procedure before replacement; the repository's older script is not a reliable rollback copy.**

Deployment must confirm the real target connection and deployment artifact. Do not assume every hosted instance uses the server in this table or that local, potentially uncommitted SQL is an approved release artifact.

## Required Schema Changes

### 1. Complete ReserveHistory column contract

The entity and decimal/index mappings are in [ClaimsPortalDbContext.cs:882](../Data/ClaimsPortalDbContext.cs#L882) and [ClaimsPortalDbContext.cs:256](../Data/ClaimsPortalDbContext.cs#L256).

| Column | Required database definition | Deployment action |
|---|---|---|
| `ReserveHistoryId` | `BIGINT NOT NULL IDENTITY(1,1)`, primary key | Preserve |
| `ReserveId` | `BIGINT NOT NULL`, FK to Reserves | Preserve |
| `ChangeType` | `NVARCHAR(50) NOT NULL` | Preserve |
| `Amount` | `DECIMAL(18,2) NOT NULL` | Preserve |
| `BeginningOutstandingReserve` | `DECIMAL(18,2) NULL` | Add if absent |
| `ReserveChangeAmount` | `DECIMAL(18,2) NULL` | Add if absent |
| `PaidAmount` | `DECIMAL(18,2) NULL` | Add if absent |
| `BalanceAfter` | `DECIMAL(18,2) NOT NULL` | Preserve |
| `ReferenceId` | `BIGINT NULL` | Preserve |
| `Notes` | `NVARCHAR(2000) NULL` | Preserve |
| `CreatedBy` | `NVARCHAR(100) NULL` | Preserve |
| `CreatedOn` | `DATETIMEOFFSET(7) NOT NULL`, existing UTC default | Preserve |

The three new fields have **no default and no backfill** in migration 023. Existing events retain their original fields and acquire null extension values. Setup/adjustment writers may also leave the extensions null. New PaymentIssued events populate all three.

Do not add another ledger table, make ReserveId nullable, re-key SubClaims, rewrite financial references, normalize legacy amounts, or add unimplemented future-model fields as part of this deployment.

### 2. Required indexes and relationships

**New correctness constraint:**

```sql
CREATE UNIQUE INDEX UX_ReserveHistory_PaymentIssued_ReferenceId
    ON dbo.ReserveHistory(ReferenceId)
    WHERE ChangeType = N'PaymentIssued' AND ReferenceId IS NOT NULL;
```

Its single key is `ReferenceId`: there must be at most one issue event per PaymentId across all reserves. An index keyed by `(ReserveId, ReferenceId)` is not equivalent. It must be unique, enabled, and filtered exactly to the intended issue-event population. Null references and non-issue history remain outside the uniqueness rule.

The EF mapping does not explicitly name its equivalent index. Check semantics as well as names; the SQL migration's name-based guard neither repairs an incorrectly defined same-name index nor recognizes a differently named equivalent one. Resolve either discrepancy in a reviewed DBA plan before running the migration.

**Retain and verify baseline objects:**

- ReserveHistory primary key, `IX_ReserveHistory_ReserveId`, and trusted ReserveId foreign key.
- Reserves primary key and `IX_Reserves_Claim_SubClaim`.
- Payments primary key, `IX_Payments_Claim_SubClaim`, and `IX_Payments_Status`.
- `IX_PaymentDetails_PaymentId` and `IX_PaymentAudit_PaymentId`.
- Existing Sprint 1A feature identities and all Payment/Reserve/ReserveHistory relationships.

The baseline indexes are defined in [011_Create_PaymentModule.sql](../Database/011_Create_PaymentModule.sql). Only the issue-event unique index is new in 023. Do not invent new foreign keys or tighten existing ones without independent data profiling. `ReferenceId` is a legacy polymorphic reference, not a universal PaymentId FK.

### 3. Required stored procedure update

Deploy the **entire** `CREATE OR ALTER PROCEDURE dbo.sp_CreatePaymentIfReserveAvailable` definition from [023_Payment_Issue_Ledger.sql:43](../Database/023_Payment_Issue_Ledger.sql#L43).

| Concern | Required updated behavior |
|---|---|
| Signature | Retain claim number, optional SubClaimId/reason, category, amount, and creator parameters |
| Reserve lookup | Latest eligible ReserveId using `ORDER BY ReserveId DESC` |
| Validation | Reject missing reserve, nonpositive amount, and insufficient availability |
| Payment creation | Insert Pending with both `Amount` and `CheckAmount` equal to the canonical amount |
| Reserve/history mutation | **None at payment creation**; no Available decrement and no PaymentReserved event |
| Audit | Insert correlated CreatePayment audit |
| Atomicity | Payment/audit insert transaction, TRY/CATCH, XACT_ABORT, rethrow on error |
| Result | Return generated PaymentId |

This remains a **creation** procedure, not an issue-posting procedure. The application issues through [PaymentWorkflowService.cs:153](../Services/PaymentWorkflowService.cs#L153). The procedure's reserve lookup precedes its insert transaction; do not describe it as a substitute for the service's serialized issue operation.

Inventory external jobs/manual/database callers before changing behavior. No C#/Razor caller was identified in the prior investigation, but that does not establish that no external caller exists.

### 4. Prerequisites outside migration 023

Verify `Reserves`, `Payments`, `PaymentDetails`, `PaymentAudit`, `PaymentCategories`, `PaymentReasons`, and `SubClaims` already satisfy the current application contract. In particular:

- `Payments.CheckAmount DECIMAL(18,2) NULL` is required by 023's procedure. It is defined in [011_Create_PaymentModule.sql:186](../Database/011_Create_PaymentModule.sql#L186), **not added by migration 021**.
- The current payment model also needs the body-shop/method/parts/labor/service/second-payee/address fields from [021_Payment_Enhancements.sql](../Database/021_Payment_Enhancements.sql). Confirm these are deployed if this is a full application cutover.
- Confirm payment status storage permits Pending/Approved/Issued and that legacy Draft/other statuses are inventoried, not silently mapped.
- Confirm SQL Server supports `CREATE OR ALTER PROCEDURE` (SQL Server 2016 SP1 or later), filtered indexes, and the proposed deployment transaction. Plan blocking/log-space requirements for index creation; do not assume online index support on Express.
- Confirm application/deployment accounts have the required object and metadata permissions. Include module signing/EXECUTE grants and dependent SQL callers in the procedure compatibility review.

Missing prerequisites are **stop conditions**, not permission to rerun all numbered scripts. The prior ReserveHistory inspection did not certify every column/index in the payment subsystem.

## Deployment SQL Scripts

### Release artifact and script selection

| Artifact | Use |
|---|---|
| [023_Payment_Issue_Ledger.sql](../Database/023_Payment_Issue_Ledger.sql) | The sole new database migration for this bounded release: three columns, duplicate preflight, unique index, procedure replacement |
| [011_Create_PaymentModule.sql](../Database/011_Create_PaymentModule.sql) | Baseline reference only on the inspected established database; not a blanket upgrade script |
| [021_Payment_Enhancements.sql](../Database/021_Payment_Enhancements.sql) | Prerequisite reference; deploy only if independently required/approved |
| [022_Payment_Cleanup.sql](../Database/022_Payment_Cleanup.sql) | **Not required for the ledger extension**; includes data changes/table drops and must not be bundled automatically |
| Predeployment live procedure/index/constraint exports | Preserve exact definitions, settings, permissions, and any signatures for recovery |

Freeze the reviewed SQL content in the release package and record its source revision/checksum in the change ticket. The column additions below describe what 023 already does; do not maintain a second divergent migration:

```sql
ALTER TABLE dbo.ReserveHistory
    ADD BeginningOutstandingReserve DECIMAL(18,2) NULL;
ALTER TABLE dbo.ReserveHistory
    ADD ReserveChangeAmount DECIMAL(18,2) NULL;
ALTER TABLE dbo.ReserveHistory
    ADD PaidAmount DECIMAL(18,2) NULL;
```

Use the full migration's existence guards, duplicate check, index, and procedure update, not these unguarded excerpts alone.

### Deployment order and release gates

1. **Approve/rehearse:** obtain DBA, application owner, and Finance sign-off; rehearse the exact release and recovery on a production-like SQL Server copy. Confirm schema compatibility with both the intended application and rollback application.
2. **Freeze writers:** place payment/reserve operations in maintenance; stop/drain all application instances, jobs, imports, and external procedure callers that can write financial records. Include FNOL reserve seeding/adjustment and feature financial lifecycle writers. Do not allow old create-time deduction code to run alongside issue-only posting.
3. **Capture recovery evidence:** take a verified recoverable backup under the DBA's backup policy; confirm restore capability and applicable recovery model/log chain. Export the actual live procedure and dependent permissions/signatures, column/index/constraint definitions, row counts, financial baseline, and key/reference inventory to approved restricted storage.
4. **Rerun read-only preflight:** confirm target, permissions, schema/prerequisites, duplicate groups, legacy payment exceptions, and active writers. Stop on any unexpected drift.
5. **Apply the reviewed 023 database artifact:** use one dedicated connection, correct database, fail-fast execution, and required SQL SET options. Prefer the DBA-reviewed transaction wrapper described below.
6. **Verify before enabling writers:** check all 12 history columns/types/nullability, index key/filter/uniqueness, exact procedure definition/permissions, unchanged historical rows/balances/identities, and that no transaction remains open. Any failure blocks release.
7. **Activate only the compatible application artifact:** Sprint 1A identity-preserving saves plus the Sprint 1B payment service must be active on every writer. This guide does not build, modify, or publish that artifact.
8. **Run authorized validation:** first on the rehearsal environment; production smoke tests require explicit Finance approval and designated non-settling test scope. Do not treat business payment issuance as a harmless deployment probe.
9. **Release/monitor:** retain maintenance if any financial invariant fails. Record evidence, deployment outcome, and migration artifact in the external change record; no automatic migration-history row is supplied by 023.

### Transaction and execution handling

The migration has several `GO` batches and **no encompassing migration transaction**. XACT_ABORT and the transaction inside the procedure body do not make those DDL batches atomic.

A DBA can package this **template** as a separately reviewed SQLCMD wrapper. No wrapper file is created by this guide. The example uses the previously inspected target; change and validate both target variables for another approved environment.

```sql
:On Error exit
:setvar TargetDatabase "ClaimsPortal"
:setvar ExpectedServer "HICD09062024\SQLEXPRESS"
:setvar Migration023 "C:\Projects\ClaimsPortal\Database\023_Payment_Issue_Ledger.sql"

USE [$(TargetDatabase)];
GO
IF DB_NAME() <> N'$(TargetDatabase)'
    THROW 51100, 'Incorrect deployment database.', 1;
IF CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) <> N'$(ExpectedServer)'
    THROW 51101, 'Incorrect deployment server.', 1;
IF OBJECT_ID(N'dbo.ReserveHistory', N'U') IS NULL
    THROW 51102, 'Required baseline ReserveHistory table is absent.', 1;
IF @@TRANCOUNT <> 0
    THROW 51103, 'Use a fresh dedicated deployment connection.', 1;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO
:r "$(Migration023)"
GO
IF XACT_STATE() <> 1 OR @@TRANCOUNT <> 1
    THROW 51104, 'Migration transaction is not committable.', 1;
IF COL_LENGTH(N'dbo.ReserveHistory', N'BeginningOutstandingReserve') IS NULL
   OR COL_LENGTH(N'dbo.ReserveHistory', N'ReserveChangeAmount') IS NULL
   OR COL_LENGTH(N'dbo.ReserveHistory', N'PaidAmount') IS NULL
    THROW 51105, 'Required ledger columns are absent.', 1;
IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.ReserveHistory')
      AND name = N'UX_ReserveHistory_PaymentIssued_ReferenceId'
      AND is_unique = 1 AND has_filter = 1 AND is_disabled = 0
)
    THROW 51106, 'Required enabled unique filtered index is absent.', 1;

-- These are mechanical checks, not complete definition verification.
-- V1/V2/V4 below remain mandatory release gates while writers are stopped.
COMMIT TRANSACTION;
GO
SELECT XACT_STATE() AS TransactionState, @@TRANCOUNT AS OpenTransactions;
```

The wrapper detects SQL errors and missing mechanical outcomes; it does not certify complete definition equivalence. Migration 023 skips existing same-name columns/indexes without validating definitions. Complete V1/V2/V4 before deployment to reject unexpected existing definitions and again after commit before enabling any writer. If definition verification fails, remain in maintenance and follow the recovery matrix. Do not mistake a successful wrapper exit for release approval.

An illustrative **future** invocation, after the wrapper and target are reviewed and rehearsed:

```powershell
sqlcmd -S "<approved-server>" -d "<approved-database>" -E -b -V 16 -i "<DBA-reviewed-wrapper.sql>"
```

Use the organization's approved authentication and transport settings; `-E` is only an example for an authorized integrated account. Never embed passwords in the guide or command line. Inspect the exit code and captured output, not merely the last PRINT message.

With the fresh dedicated SQLCMD connection, fail-fast exit/disconnection rolls back an uncommitted outer transaction. If an operator instead uses an interactive session, explicitly check transaction state and roll back before disconnect/reuse. Never continue to later batches after an error.

If 023 is deliberately run without an outer transaction, failure can leave columns/indexes/procedure only partly deployed. Keep writers stopped, inventory the actual state, and choose a reviewed roll-forward or recovery; do not declare an automatic rollback.

Filtered-index SET options are also relevant to subsequent data-modification connections. Validate legacy SQL callers' settings, not just the deployment session.

## Verification Queries

**Read-only examples for the authorized deployment window; none were executed for this guide.** Run metadata/preflight checks before migration and again after migration as applicable. Run column-dependent ledger queries only after the new fields exist.

### V1. Target, all history columns, and prerequisite objects

```sql
SELECT SYSDATETIMEOFFSET() AS ObservedAt,
       SERVERPROPERTY('ServerName') AS ServerName,
       SERVERPROPERTY('ProductVersion') AS ProductVersion,
       SERVERPROPERTY('ProductLevel') AS ProductLevel,
       SERVERPROPERTY('Edition') AS Edition,
       DB_NAME() AS DatabaseName,
       HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'VIEW DEFINITION')
           AS CanViewDefinitions;

SELECT c.column_id, c.name, t.name AS SqlType,
       c.max_length AS MaxLengthBytes, c.precision, c.scale,
       c.is_nullable, c.is_identity, d.definition AS DefaultDefinition
FROM sys.columns AS c
JOIN sys.types AS t ON t.user_type_id = c.user_type_id
LEFT JOIN sys.default_constraints AS d ON d.object_id = c.default_object_id
WHERE c.object_id = OBJECT_ID(N'dbo.ReserveHistory', N'U')
ORDER BY c.column_id;

SELECT required.ObjectName,
       OBJECT_ID(required.ObjectName, N'U') AS ObjectId
FROM (VALUES
    (N'dbo.ReserveHistory'), (N'dbo.Reserves'), (N'dbo.Payments'),
    (N'dbo.PaymentDetails'), (N'dbo.PaymentAudit'),
    (N'dbo.PaymentCategories'), (N'dbo.PaymentReasons'),
    (N'dbo.SubClaims')
) AS required(ObjectName);

SELECT c.name, TYPE_NAME(c.user_type_id) AS SqlType,
       c.precision, c.scale, c.is_nullable
FROM sys.columns AS c
WHERE c.object_id = OBJECT_ID(N'dbo.Payments')
  AND c.name = N'CheckAmount';
```

Expected: correct target; metadata visible; all required objects present; CheckAmount is decimal(18,2), nullable. Postmigration, all 12 history columns must match the contract above, including the three nullable decimal(18,2) extensions. SQL Server reports NVARCHAR length in **bytes**: 100/4000/200 correspond to 50/2000/100 characters. Existing-column physical order need not match model property order.

Stop if a same-name extension exists with the wrong type, scale, nullability, default, or computed behavior. A name-only existence guard will not repair it.

### V2. History indexes and foreign key

```sql
SELECT i.name, i.type_desc, i.is_unique, i.is_primary_key,
       i.is_disabled, i.has_filter, i.filter_definition,
       c.name AS ColumnName, ic.key_ordinal, ic.is_included_column
FROM sys.indexes AS i
JOIN sys.index_columns AS ic
  ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns AS c
  ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'dbo.ReserveHistory')
ORDER BY i.index_id, ic.key_ordinal, c.column_id;

SELECT fk.name, fk.is_disabled, fk.is_not_trusted,
       fk.delete_referential_action_desc,
       c.name AS ParentColumn,
       OBJECT_SCHEMA_NAME(fk.referenced_object_id) AS ReferencedSchema,
       OBJECT_NAME(fk.referenced_object_id) AS ReferencedTable,
       rc.name AS ReferencedColumn
FROM sys.foreign_keys AS fk
JOIN sys.foreign_key_columns AS fkc ON fkc.constraint_object_id = fk.object_id
JOIN sys.columns AS c
  ON c.object_id = fkc.parent_object_id AND c.column_id = fkc.parent_column_id
JOIN sys.columns AS rc
  ON rc.object_id = fkc.referenced_object_id
 AND rc.column_id = fkc.referenced_column_id
WHERE fk.parent_object_id = OBJECT_ID(N'dbo.ReserveHistory');
```

Expected: original PK and ReserveId index/FK unchanged; one approved issue-event index with a single key ReferenceId and the exact predicate semantics documented above. Check enabled/trusted state and equivalent indexes under other names. Verify the baseline indexes on other financial tables separately against their captured definitions.

### V3. Duplicate/orphan and legacy-payment release gates

```sql
-- Must return no rows before creating the unique index and after deployment.
SELECT ReferenceId, COUNT_BIG(*) AS IssueEventCount
FROM dbo.ReserveHistory
WHERE ChangeType = N'PaymentIssued' AND ReferenceId IS NOT NULL
GROUP BY ReferenceId
HAVING COUNT_BIG(*) > 1;

-- Counts are exceptions to investigate, not permission to delete or repair rows.
SELECT COUNT_BIG(*) AS OrphanReserveHistoryRows
FROM dbo.ReserveHistory AS h
LEFT JOIN dbo.Reserves AS r ON r.ReserveId = h.ReserveId
WHERE r.ReserveId IS NULL;

SELECT COUNT_BIG(*) AS IssueRowsWithoutResolvablePayment
FROM dbo.ReserveHistory AS h
LEFT JOIN dbo.Payments AS p ON p.PaymentId = h.ReferenceId
WHERE h.ChangeType = N'PaymentIssued' AND p.PaymentId IS NULL;

-- Profile missing references as well; they are outside the filtered index.
SELECT ChangeType, COUNT_BIG(*) AS HistoryRows
FROM dbo.ReserveHistory
GROUP BY ChangeType;

SELECT Status, COUNT_BIG(*) AS PaymentCount
FROM dbo.Payments
GROUP BY Status;

-- Prior create-time reservations must be classified before issue-only cutover.
SELECT p.PaymentId, p.Status, COUNT_BIG(*) AS LegacyReservationEvents
FROM dbo.Payments AS p
JOIN dbo.ReserveHistory AS h ON h.ReferenceId = p.PaymentId
WHERE h.ChangeType IN (N'PaymentReserved', N'Payment')
GROUP BY p.PaymentId, p.Status;
```

Recheck orphaned Payment/Reserve SubClaimIds and ownership consistency using the Sprint 1A baseline as well. Profile amount/check discrepancies, duplicate active reserve scopes, negative balances, reserve/Available differences, and SubClaims projection differences. Obtain Finance classification rather than assuming old `Amount` or `BalanceAfter` means outstanding reserve.

The unique index excludes null ReferenceIds, so it alone does not certify traceable history. Legacy exceptions, including already-issued payments, require an approved reconciliation/cutover policy. **Do not issue legacy Pending/Approved payments that already reserved or posted money through the new path without that policy.** No bulk balance reset, automatic status mapping, or history cleanup is part of 023.

### V4. Procedure, permissions, and transaction state

```sql
SELECT p.name, p.create_date, p.modify_date,
       m.uses_ansi_nulls, m.uses_quoted_identifier, m.definition
FROM sys.procedures AS p
LEFT JOIN sys.sql_modules AS m ON m.object_id = p.object_id
WHERE p.object_id = OBJECT_ID(N'dbo.sp_CreatePaymentIfReserveAvailable', N'P');

SELECT permission_name, state_desc, grantee_principal_id
FROM sys.database_permissions
WHERE class = 1
  AND major_id = OBJECT_ID(N'dbo.sp_CreatePaymentIfReserveAvailable', N'P');

SELECT XACT_STATE() AS TransactionState, @@TRANCOUNT AS OpenTransactions;
```

Compare the **full definition and parameter metadata** with the approved 023 artifact: no reserve UPDATE/history INSERT, Pending/CheckAmount creation, error checks, audit, and transaction handling. A matching name, modification date, or substring is not proof of equivalence. After the wrapper commits, transaction state/count must both be zero. Confirm the runtime account's effective permissions and any module signatures after replacement.

### V5. Financial invariants after controlled test issue

Use the designated rehearsal PaymentId; `0` below is a non-operational placeholder to replace only for an authorized test.

```sql
DECLARE @TestPaymentId BIGINT = 0;

SELECT p.PaymentId, p.Status, p.Amount AS PaymentAmount, p.CheckAmount,
       h.ReserveHistoryId, h.ReferenceId, h.BeginningOutstandingReserve,
       h.ReserveChangeAmount, h.PaidAmount, h.Amount AS LegacyAmount,
       h.BalanceAfter,
       CASE
         WHEN h.BeginningOutstandingReserve IS NOT NULL
          AND h.ReserveChangeAmount IS NOT NULL
          AND h.PaidAmount IS NOT NULL
          AND h.BeginningOutstandingReserve + h.ReserveChangeAmount = h.BalanceAfter
          AND h.ReserveChangeAmount = -p.Amount
          AND h.PaidAmount = p.Amount
          AND h.Amount = -p.Amount
         THEN N'PASS' ELSE N'FAIL'
       END AS IssueLedgerMath
FROM dbo.Payments AS p
LEFT JOIN dbo.ReserveHistory AS h
  ON h.ReferenceId = p.PaymentId AND h.ChangeType = N'PaymentIssued'
WHERE p.PaymentId = @TestPaymentId;
```

Require exactly one event, correct status, and PASS, not merely a nonempty result. Compare reserve/projection changes with the captured baseline for the same scope/currency. Do not compare an old event's ending balance to today's reserve after subsequent events. Null extensions on predeployment legacy events are not by themselves a migration failure.

## Rollback Plan

### Preferred recovery: preserve data and roll forward

The migration is additive. If application activation fails, keep financial writers in maintenance and retain the new nullable columns and protective index while diagnosing or deploying a compatible application rollback. Do not drop ledger fields/indexes as a reflex or re-enable a create-time deduction writer against an issue-only path.

The rollback artifact, deployment owner, decision deadline, backup/restore point, recovery model, and acceptable outage/data-loss policy must be agreed **before** deployment.

### Scenario matrix

| Failure point | Required response |
|---|---|
| Preflight/rehearsal fails | Do not deploy; document/reconcile exceptions |
| DDL/procedure error inside the uncommitted outer transaction | Fail fast, close/roll back the dedicated connection, verify actual definitions and zero open transactions; maintain writer freeze |
| Direct unwrapped 023 stops after some batches | Assume partial deployment; inventory columns/index/procedure and use a reviewed completion or recovery plan |
| Migration committed; no new financial writes | Prefer retain-additive-schema recovery. If necessary, restore the captured live procedure/settings/permissions only with a fully compatible caller set and explicit approval |
| New financial events committed | Do not remove columns, delete history, reset balances/statuses, or blindly restore legacy behavior. Finance/DBA must reconcile all post-cutover writes and approve roll-forward or controlled disaster recovery |

### Procedure and application rollback

1. Keep all writers stopped and record whether any new event/payment was committed.
2. Select a tested compatible application/procedure pair. Database-only rollback cannot enforce workflow if mixed old/new application instances remain active.
3. If a procedure rollback is authorized, use the **exact captured live definition**, settings, grants, and signatures. Do not substitute the repository's current 011 procedure.
4. The captured procedure reserved availability at creation. Reintroducing it can conflict with new issue semantics and existing post-cutover payments; do not reopen callers until their accounting treatment is approved.
5. Keep nullable ledger columns and the unique issue index by default. Verify definitions, financial baselines, references, and the full lifecycle before reopening.

### Destructive schema rollback / restore

Dropping the index/columns is **not the routine rollback**. It requires a separate DBA-reviewed script and explicit approval proving:

- Those objects did not preexist the deployment and no remaining caller/model depends on them.
- No new meaningful extension values or issue events would be lost and no duplicates could be admitted by removing protection.
- Original schema, procedure dependencies, and any newly added dependent objects are accounted for.
- Backups and a tested recovery path exist; writers remain frozen throughout.

Once financial activity occurs, retain the ledger and use an approved, attributable compensating/reconciliation process. No automatic void/reversal implementation is supplied by this migration; do not assume an operational void API exists.

A full database restore is a last-resort recovery decision, not a casual rollback command: restore into an isolated recovery target first, reconcile all post-backup writes/external payment effects, and obtain Finance/business authorization before replacing the live database. Do not discard legitimate activity to make deployment checks pass.

## Post-Deployment Validation Steps

1. **Structural:** run V1/V2/V4; compare all field definitions, index semantics, FK trust, procedure content/permissions, and zero open transactions with the approved artifact.
2. **No unintended DML:** before reopening writers, compare captured row counts, existing key/reference sets, financial balances, and historical values for ReserveHistory/Reserves/Payments/PaymentDetails/PaymentAudit/SubClaims. The DDL itself should not create or change financial events, balances, or feature IDs.
3. **Create (controlled SQL Server rehearsal):** establish a consistent reserve/projection baseline, for example outstanding/Available 100. Create a 25 payment. Expect Pending, CheckAmount 25, correlated details/audit, no history event and no reserve/paid change.
4. **Approve:** expect Approved and its audit; outstanding/Available/paid remain unchanged under the implemented no-hold behavior.
5. **Issue:** expect Issued, one IssuePayment audit and one PaymentIssued event; beginning 100, reserve change -25, paid +25, Amount -25, BalanceAfter 75. Reserve Amount/Available become 75; the matching indemnity/expense SubClaims projection changes by -25 reserve/+25 paid relative to baseline. Validate with V5.
6. **Retry/concurrency:** repeat issue with the same PaymentId, and test competing calls in rehearsal. Require at most one ledger event and one financial effect. Normal repeat requests should conflict. Capture SQL deadlocks/uniqueness failures and verify whole-transaction rollback; do not claim automatic retry or successful idempotent-response behavior that the current service does not implement.
7. **Rejected operations:** Pending issue, amount/check mismatch, insufficient outstanding reserve, and duplicate ledger reference must not leave partial payment, audit, reserve, or projection changes. Use designated negative-test fixtures, not production edits.
8. **Atomicity:** inject failures in a controlled SQL Server test environment at create/detail/audit and issue-ledger/projection/status boundaries. Verify all-or-nothing persistence. EF Core InMemory unit tests do not validate SQL Server transactions, locks, DDL, or filtered-index enforcement.
9. **Alternate callers and intake:** rehearse any real stored-procedure callers; prove create does not reserve/post. Confirm reserve setup/adjustments and FNOL draft/save/conversion still work and preserve Sprint 1A SubClaim/payment/reserve/history references.
10. **Monitor/release evidence:** watch invalid-column errors, duplicate/conflict rates, deadlocks, unresolved legacy reservations, projection variances, and reserve-seed failures. Do not rely on a successful FNOL save alone because initial reserve seeding has a pre-existing best-effort catch. Obtain DBA/application/Finance sign-off before ending maintenance.

Archive the exact release artifact, completed preflight/verification results, approved legacy exception policy, backup evidence, rehearsal results, and rollback decision in the deployment change record. This guide records no execution or production certification.
