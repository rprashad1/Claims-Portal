# ReserveHistory Schema Mismatch

## Summary

**Confirmed against SQL Server:** the code expects 12 mapped ReserveHistory fields; `dbo.ReserveHistory` currently has 9 columns. These three columns are missing:

- `BeginningOutstandingReserve DECIMAL(18,2) NULL`
- `ReserveChangeAmount DECIMAL(18,2) NULL`
- `PaidAmount DECIMAL(18,2) NULL`

The filtered unique payment-issue index is also missing, and the installed payment-creation procedure retains legacy reserve-at-creation behavior instead of the definition in migration 023.

**Migration 023 is not applied in its current form to the inspected database.** All three added columns, its unique index, and its revised procedure behavior are absent. There is no migration-history table establishing an execution record; the conclusion concerns the verified current deployment state, not proof that the script was never attempted or subsequently reverted.

This was a documentation-only investigation. No application code, SQL scripts, schema, procedures, financial rows, or migration records were changed. All database commands executed were metadata/definition SELECTs, a duplicate-group COUNT, and session-local `SET NOCOUNT ON`. None of the CREATE/ALTER examples below were executed.

## Inspection target and evidence

| Item | Observed value |
|---|---|
| SQL Server | `HICD09062024\SQLEXPRESS` |
| Database | `ClaimsPortal` |
| Table | `dbo.ReserveHistory` |
| Main metadata snapshot | `2026-11-20 09:19:00.9617702 -05:00` (SQL Server time) |
| Table creation | `2026-02-06 11:34:56.770` |
| Table last modification | `2026-02-06 11:34:56.773` |
| Installed payment procedure creation / last modification | Both `2026-02-06 11:34:56.790` |
| Metadata visibility | Database and table `VIEW DEFINITION` permissions both returned `1` |

The target was taken from the configured `ClaimsConnection` used by [Program.cs:30](../Program.cs#L30). Base and Production configuration name the same server/database; Development has no connection-string override. No connection-string environment override was present in the investigation shell. This establishes the inspected configured target, not independently the environment of every deployed application instance. Credentials are intentionally omitted.

Actual schema evidence came from `sys.tables`, `sys.schemas`, `sys.columns`, `sys.types`, `sys.identity_columns`, `sys.default_constraints`, `sys.indexes`, `sys.index_columns`, `sys.foreign_keys`, `sys.foreign_key_columns`, `sys.procedures`, and `sys.sql_modules`.

## Code Model

The entity is defined in [ClaimsPortalDbContext.cs:882](../Data/ClaimsPortalDbContext.cs#L882):

```csharp
public class ReserveHistory
{
    public long ReserveHistoryId { get; set; }
    public long ReserveId { get; set; }
    public string ChangeType { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal? BeginningOutstandingReserve { get; set; }
    public decimal? ReserveChangeAmount { get; set; }
    public decimal? PaidAmount { get; set; }
    public decimal BalanceAfter { get; set; }
    public long? ReferenceId { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset CreatedOn { get; set; } = DateTimeOffset.UtcNow;
}
```

### DbContext mapping

- The DbSet is exposed at [ClaimsPortalDbContext.cs:47](../Data/ClaimsPortalDbContext.cs#L47).
- The entity maps to `ReserveHistory`, with `ReserveHistoryId` as its key ([ClaimsPortalDbContext.cs:236](../Data/ClaimsPortalDbContext.cs#L236), [ClaimsPortalDbContext.cs:246](../Data/ClaimsPortalDbContext.cs#L246)).
- `Amount`, `BalanceAfter`, `BeginningOutstandingReserve`, `ReserveChangeAmount`, and `PaidAmount` are mapped with precision/scale `(18,2)` ([ClaimsPortalDbContext.cs:256](../Data/ClaimsPortalDbContext.cs#L256)).
- `ReferenceId` has a unique filtered index for `[ChangeType] = N'PaymentIssued' AND [ReferenceId] IS NOT NULL` ([ClaimsPortalDbContext.cs:273](../Data/ClaimsPortalDbContext.cs#L273)). The code does not explicitly name the index; migration 023 names its equivalent index `UX_ReserveHistory_PaymentIssued_ReferenceId`. Index semantics, not just its name, were checked in SQL Server.
- No property above is ignored or computed in the inspected mapping. The three nullable decimal properties are mapped columns even when a particular history writer leaves their values null.

### Fields expected by code versus actual columns

| Field | CLR type | SQL type / nullability in inspected table | Assessment |
|---|---|---|---|
| `ReserveHistoryId` | `long` | `BIGINT NOT NULL IDENTITY(1,1)` | Present; primary key |
| `ReserveId` | `long` | `BIGINT NOT NULL` | Present; foreign key to Reserves |
| `ChangeType` | `string` | `NVARCHAR(50) NOT NULL` | Present |
| `Amount` | `decimal` | `DECIMAL(18,2) NOT NULL` | Present |
| `BeginningOutstandingReserve` | `decimal?` | Absent; code requires `DECIMAL(18,2) NULL` | **Missing** |
| `ReserveChangeAmount` | `decimal?` | Absent; code requires `DECIMAL(18,2) NULL` | **Missing** |
| `PaidAmount` | `decimal?` | Absent; code requires `DECIMAL(18,2) NULL` | **Missing** |
| `BalanceAfter` | `decimal` | `DECIMAL(18,2) NOT NULL` | Present |
| `ReferenceId` | `long?` | `BIGINT NULL` | Present; required issue-uniqueness index absent |
| `Notes` | `string?` | `NVARCHAR(2000) NULL` | Present |
| `CreatedBy` | `string?` | `NVARCHAR(100) NULL` | Present |
| `CreatedOn` | `DateTimeOffset` | `DATETIMEOFFSET(7) NOT NULL`, default `SYSUTCDATETIME()` | Present |

The entity/Fluent configuration does not specify maximum string lengths. The string sizes above are the actual database constraints inherited from the initial payment schema, not explicit model length annotations. They are not missing columns.

### Writers affected by the mismatch

Payment issue explicitly supplies the three missing fields ([PaymentWorkflowService.cs:186](../Services/PaymentWorkflowService.cs#L186)):

- `BeginningOutstandingReserve`: reserve balance before issue.
- `ReserveChangeAmount`: negative issued amount.
- `PaidAmount`: positive issued amount.
- `Amount`: negative issued amount; `BalanceAfter`: the resulting balance.
- `ReferenceId`: the issued PaymentId; `ChangeType`: `PaymentIssued`.

The service also checks for an existing issue event before posting ([PaymentWorkflowService.cs:170](../Services/PaymentWorkflowService.cs#L170)). Its scalar `AnyAsync` predicate references existing fields, so that predicate alone need not fail because the new columns are absent. Inserting a populated ledger event does require those columns.

Other history writers create Setup/Increase/Decrease events without explicitly setting the three new fields: [Program.cs:292](../Program.cs#L292), [DatabaseClaimService.cs:1639](../Services/DatabaseClaimService.cs#L1639), and [DatabaseClaimService.cs:1646](../Services/DatabaseClaimService.cs#L1646). Nullable CLR properties are not a compatibility mechanism for absent SQL columns: full entity queries and mapped inserts can still reference missing columns. The exact generated SQL depends on the operation. Reserve seeding also has a pre-existing best-effort catch, so its successful parent save is not proof of schema compatibility.

No failing write was executed during this investigation. The mismatch is established by comparing mapped fields against live metadata.

## Database Schema

SQL Server returned exactly these nine columns, in the order shown. The following is a **metadata reconstruction of the existing definition**, not a script that was run:

```sql
CREATE TABLE dbo.ReserveHistory
(
    ReserveHistoryId BIGINT IDENTITY(1,1) NOT NULL,
    ReserveId BIGINT NOT NULL,
    ChangeType NVARCHAR(50) NOT NULL,
    Amount DECIMAL(18,2) NOT NULL,
    BalanceAfter DECIMAL(18,2) NOT NULL,
    ReferenceId BIGINT NULL,
    Notes NVARCHAR(2000) NULL,
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET(7) NOT NULL
        CONSTRAINT DF__ReserveHi__Creat__53D770D6
        DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK__ReserveH__B44948DB8849FBE9
        PRIMARY KEY CLUSTERED (ReserveHistoryId ASC),
    CONSTRAINT FK__ReserveHi__Reser__52E34C9D
        FOREIGN KEY (ReserveId) REFERENCES dbo.Reserves(ReserveId)
);

CREATE NONCLUSTERED INDEX IX_ReserveHistory_ReserveId
    ON dbo.ReserveHistory(ReserveId);
```

The ReserveId foreign key is enabled and trusted, with `NO_ACTION` on delete. The primary key and ReserveId index are enabled. These are the only two indexes returned for the table; there is no equivalent filtered unique ReferenceId index under another name.

This nine-column shape agrees with the ReserveHistory creation block in [011_Create_PaymentModule.sql:128](../Database/011_Create_PaymentModule.sql#L128).

## Missing Columns

| Missing column | Required definition | Migration source |
|---|---|---|
| `BeginningOutstandingReserve` | `DECIMAL(18,2) NULL` | [023_Payment_Issue_Ledger.sql:6](../Database/023_Payment_Issue_Ledger.sql#L6) |
| `ReserveChangeAmount` | `DECIMAL(18,2) NULL` | [023_Payment_Issue_Ledger.sql:10](../Database/023_Payment_Issue_Ledger.sql#L10) |
| `PaidAmount` | `DECIMAL(18,2) NULL` | [023_Payment_Issue_Ledger.sql:14](../Database/023_Payment_Issue_Ledger.sql#L14) |

There are no other missing entity properties in this comparison. In particular, `ReferenceId`, `BalanceAfter`, and `Amount` already exist and must not be added again.

The required definitions are nullable and have no default or backfill in migration 023. Existing history rows should remain unchanged, with null values for newly added optional ledger fields. Do not invent historical balances or rewrite reserve/payment references to repair a schema mismatch.

## Required ALTER statements

**For DBA review and a separately authorized deployment only. These statements were not executed.** They are the column additions already present in migration 023:

```sql
USE [ClaimsPortal];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF COL_LENGTH(N'dbo.ReserveHistory', N'BeginningOutstandingReserve') IS NULL
    ALTER TABLE dbo.ReserveHistory
        ADD BeginningOutstandingReserve DECIMAL(18,2) NULL;
GO

IF COL_LENGTH(N'dbo.ReserveHistory', N'ReserveChangeAmount') IS NULL
    ALTER TABLE dbo.ReserveHistory
        ADD ReserveChangeAmount DECIMAL(18,2) NULL;
GO

IF COL_LENGTH(N'dbo.ReserveHistory', N'PaidAmount') IS NULL
    ALTER TABLE dbo.ReserveHistory
        ADD PaidAmount DECIMAL(18,2) NULL;
GO
```

These additions address the column mismatch, but **do not complete migration 023**. The reviewed full migration must also:

1. Recheck duplicate non-null `ReferenceId` groups where `ChangeType = N'PaymentIssued'`; migration 023 deliberately throws if duplicates exist ([023_Payment_Issue_Ledger.sql:18](../Database/023_Payment_Issue_Ledger.sql#L18)). The read-only check returned **0 duplicate groups** at inspection time; that is not a guarantee for a later deployment.
2. Create the required filtered unique index ([023_Payment_Issue_Ledger.sql:29](../Database/023_Payment_Issue_Ledger.sql#L29)):

   ```sql
   CREATE UNIQUE INDEX UX_ReserveHistory_PaymentIssued_ReferenceId
       ON dbo.ReserveHistory(ReferenceId)
       WHERE ChangeType = N'PaymentIssued' AND ReferenceId IS NOT NULL;
   ```

   Use the migration's existence guard and duplicate preflight, not this isolated statement alone.
3. Replace `dbo.sp_CreatePaymentIfReserveAvailable` with the reviewed `CREATE OR ALTER PROCEDURE` definition from [023_Payment_Issue_Ledger.sql:43](../Database/023_Payment_Issue_Ledger.sql#L43).
4. Verify all three columns, index uniqueness/filter, and procedure definition after deployment. The script uses multiple `GO` batches; a failed/aborted deployment can leave only some changes applied. Its procedure transaction does not make all migration batches atomic.

Do not rerun unrelated cleanup/data-changing migrations to add these columns. In particular, [021_Payment_Enhancements.sql](../Database/021_Payment_Enhancements.sql) changes Payments, while [022_Payment_Cleanup.sql](../Database/022_Payment_Cleanup.sql) includes category/reason changes and table drops; neither supplies the missing ReserveHistory ledger fields.

## Migration status assessment

| Migration 023 effect | Actual SQL Server state | Assessment |
|---|---|---|
| Add `BeginningOutstandingReserve` | Absent | Not deployed |
| Add `ReserveChangeAmount` | Absent | Not deployed |
| Add `PaidAmount` | Absent | Not deployed |
| Unique filtered issue-event index | Absent; only PK and ReserveId index exist | Not deployed |
| Updated payment-creation procedure | Installed definition remains legacy | Not deployed |

### Installed procedure versus migration 023

The actual stored procedure was read from `sys.sql_modules`; it does **not** match the local migration:

| Behavior | Installed procedure | Migration 023 |
|---|---|---|
| Select reserve deterministically | No `ORDER BY ReserveId DESC` | Uses descending ReserveId |
| Reject nonpositive amount | No explicit positive-amount guard | `THROW 51002` for `@Amount <= 0` |
| Error handling / transaction | Legacy `RAISERROR` / `RETURN`; no explicit transaction or `SET XACT_ABORT ON` | `THROW`, `SET XACT_ABORT ON`, TRY/CATCH and explicit transaction |
| Insert `CheckAmount` | Not included | Included with `@Amount` |
| Reserve mutation during payment creation | Decrements `Reserves.Available` | Does not decrement reserves |
| History during payment creation | Inserts `ChangeType = 'PaymentReserved'` | Does not insert a reserve-history event |

The installed reserve update/history insertion is:

```sql
UPDATE dbo.Reserves
SET Available = Available - @Amount
WHERE ReserveId = @ReserveId;

INSERT INTO dbo.ReserveHistory
    (ReserveId, ChangeType, Amount, BalanceAfter, ReferenceId, CreatedBy)
VALUES
    (@ReserveId, 'PaymentReserved', -@Amount,
     (SELECT Available FROM dbo.Reserves WHERE ReserveId = @ReserveId),
     @NewPaymentId, @CreatedBy);
```

That is database-definition evidence, not a procedure call made during the investigation. The installed procedure is not identical to the current local migration 011 either: the local 011 procedure block does not contain this reservation update/history insertion ([011_Create_PaymentModule.sql:239](../Database/011_Create_PaymentModule.sql#L239)). The deployed definition, not the current repository copy of an earlier script, is the authoritative evidence for current behavior.

The application's inspected payment routes use `IPaymentWorkflowService` ([Program.cs:325](../Program.cs#L325), [Program.cs:393](../Program.cs#L393), [Program.cs:763](../Program.cs#L763)). No application caller of this stored procedure was found in the inspected C#/Razor source. Its legacy behavior is a migration fingerprint and a risk for any separate database callers, not proof that the current application executes it.

### Execution-history limitations

- No EF migration classes/snapshot or automatic `Database.Migrate` / `EnsureCreated` path was found in the inspected repository source.
- With database metadata visibility confirmed, no table matching migration-history names (`%Migration%`, `SchemaVersions`, `SchemaVersion`, or `SchemaHistory`) was found. In particular, no `__EFMigrationsHistory` table was visible.
- Therefore, there is no inspected ledger row to mark 023 applied/unapplied, and no execution audit proving it was never attempted. The live object definitions demonstrate that its current required state is absent.
- Merely having [023_Payment_Issue_Ledger.sql](../Database/023_Payment_Issue_Ledger.sql) in the working tree, or building the DbContext, does not apply its SQL changes.

## Validation boundary

No tests or builds were run for this documentation-only task. The preceding code regression tests use EF Core InMemory ([PaymentWorkflowServiceTests.cs:195](../Tests/ClaimsPortal.Tests/PaymentWorkflowServiceTests.cs#L195)); they do not validate SQL Server column/index/procedure deployment and cannot establish that migration 023 was applied.

After a separately approved schema deployment, validation should first repeat the read-only column/index/procedure checks, then exercise payment creation/approval/issue and duplicate-issue rejection in a controlled environment. Do not test financial writes against the live database as part of this read-only investigation.
