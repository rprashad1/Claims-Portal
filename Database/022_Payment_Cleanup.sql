-- ============================================================================
-- 022_Payment_Cleanup.sql
-- Per user direction:
--   1. Reimbursement is NOT a payment category — it's a payment reason
--      (an offset / negative payment). Remove from PaymentCategories,
--      add as a PaymentReason under Indemnity.
--   2. Drop unused tables with no data: PaymentFiles, PaymentBatches.
--      (PaymentDetails is KEPT — breakdown lines save there.)
-- Idempotent: safe to run multiple times.
-- ============================================================================

SET NOCOUNT ON;
GO

-- 1. Move Reimbursement from category to reason -----------------------------

-- Remove any payment reasons that belonged to the REIMBURSE category
DELETE FROM dbo.PaymentReasons
WHERE CategoryId IN (SELECT CategoryId FROM dbo.PaymentCategories WHERE CategoryCode = 'REIMBURSE');
PRINT 'Removed reasons under REIMBURSE category';
GO

-- Remove the REIMBURSE category
IF EXISTS (SELECT 1 FROM dbo.PaymentCategories WHERE CategoryCode = 'REIMBURSE')
BEGIN
    DELETE FROM dbo.PaymentCategories WHERE CategoryCode = 'REIMBURSE';
    PRINT 'Removed Reimbursement from PaymentCategories';
END
GO

-- Add Reimbursement as a payment reason under Indemnity
IF NOT EXISTS (SELECT 1 FROM dbo.PaymentReasons WHERE ReasonCode = 'REIMBURSEMENT')
BEGIN
    INSERT INTO dbo.PaymentReasons (CategoryId, ReasonCode, ReasonName, Description, IsActive, CreatedBy, CreatedOn)
    SELECT CategoryId, 'REIMBURSEMENT', 'Reimbursement', 'Offset / negative payment (reimbursement)', 1, 'system', SYSUTCDATETIME()
    FROM dbo.PaymentCategories WHERE CategoryCode = 'INDEMNITY';
    PRINT 'Added Reimbursement as a payment reason under Indemnity';
END
GO

-- 2. Drop unused tables (no data) -------------------------------------------

-- PaymentFiles references PaymentBatches, so drop it first
IF OBJECT_ID('dbo.PaymentFiles', 'U') IS NOT NULL
BEGIN
    DROP TABLE dbo.PaymentFiles;
    PRINT 'Dropped table: PaymentFiles';
END
GO

IF OBJECT_ID('dbo.PaymentBatches', 'U') IS NOT NULL
BEGIN
    -- Remove BatchId FK/column from Payments first
    IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Payments_PaymentBatches')
    BEGIN
        ALTER TABLE dbo.Payments DROP CONSTRAINT FK_Payments_PaymentBatches;
        PRINT 'Dropped FK: FK_Payments_PaymentBatches';
    END
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'BatchId')
    BEGIN
        ALTER TABLE dbo.Payments DROP COLUMN BatchId;
        PRINT 'Dropped column: Payments.BatchId';
    END
    DROP TABLE dbo.PaymentBatches;
    PRINT 'Dropped table: PaymentBatches';
END
GO

PRINT '022_Payment_Cleanup.sql completed.';
GO
