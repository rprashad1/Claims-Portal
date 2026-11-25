-- ============================================================================
-- 021_Payment_Enhancements.sql
-- Adds payment enhancements to dbo.Payments:
--   - Body Shop payment flag (Yes/No toggle, default No)
--   - Payment Method (FieldCheck / Check / ACH)
--   - Separate Part and Labor amounts (NYDFS tracking)
--   - Second payee (attorney C/O scenario) with own name/address snapshots
--   - Payee address snapshot (defaults to Payee 2 address when two payees)
-- Idempotent: safe to run multiple times.
-- ============================================================================

SET NOCOUNT ON;
GO

-- IsBodyShopPayment: Body Shop payment toggle (default No/Standard)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'IsBodyShopPayment')
BEGIN
    ALTER TABLE dbo.Payments ADD IsBodyShopPayment BIT NOT NULL CONSTRAINT DF_Payments_IsBodyShopPayment DEFAULT (0);
    PRINT 'Added column: IsBodyShopPayment';
END
GO

-- PaymentMethod: 'FieldCheck' (field/manual check), 'Check', 'ACH'
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'PaymentMethod')
BEGIN
    ALTER TABLE dbo.Payments ADD PaymentMethod NVARCHAR(50) NULL;
    PRINT 'Added column: PaymentMethod';
END
GO

-- PartsAmount: body shop part amount (tracked separately per NYDFS)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'PartsAmount')
BEGIN
    ALTER TABLE dbo.Payments ADD PartsAmount DECIMAL(18,2) NULL;
    PRINT 'Added column: PartsAmount';
END
GO

-- LaborAmount: body shop labor amount (tracked separately per NYDFS)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'LaborAmount')
BEGIN
    ALTER TABLE dbo.Payments ADD LaborAmount DECIMAL(18,2) NULL;
    PRINT 'Added column: LaborAmount';
END
GO

-- ServiceAmount: body shop service amount (included in check amount calc)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'ServiceAmount')
BEGIN
    ALTER TABLE dbo.Payments ADD ServiceAmount DECIMAL(18,2) NULL;
    PRINT 'Added column: ServiceAmount';
END
GO

-- Payee2Id: optional second payee reference (attorney C/O scenario)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'Payee2Id')
BEGIN
    ALTER TABLE dbo.Payments ADD Payee2Id BIGINT NULL;
    PRINT 'Added column: Payee2Id';
END
GO

-- Payee2Id stores the source party's ID directly (ClaimantId/VendorId/EntityId).
-- No FK to dbo.Payees — snapshot fields carry the display name/address.

-- Payee2Name: snapshot of second payee name
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'Payee2Name')
BEGIN
    ALTER TABLE dbo.Payments ADD Payee2Name NVARCHAR(250) NULL;
    PRINT 'Added column: Payee2Name';
END
GO

-- Payee2Address: snapshot of second payee address
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'Payee2Address')
BEGIN
    ALTER TABLE dbo.Payments ADD Payee2Address NVARCHAR(1000) NULL;
    PRINT 'Added column: Payee2Address';
END
GO

-- PayeeAddress: editable snapshot of the payee (check) address.
-- When two payees, defaults to Payee 2's address (C/O scenario).
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payments') AND name = 'PayeeAddress')
BEGIN
    ALTER TABLE dbo.Payments ADD PayeeAddress NVARCHAR(1000) NULL;
    PRINT 'Added column: PayeeAddress';
END
GO

PRINT '021_Payment_Enhancements.sql completed.';
GO
