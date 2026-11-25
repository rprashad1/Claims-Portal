/*
  011_Create_PaymentModule.sql
  Creates tables required for claims payment processing:
    - PaymentCategories, PaymentReasons, PaymentBreakdowns
    - Payments, PaymentDetails (breakdown lines)
    - Reserves, ReserveHistory
    - PaymentBatches, PaymentFiles
    - Payees (payee/mail-to storage)
    - PaymentAudit

  Notes:
    - Assumes existing `Claims` (ClaimNumber) and `SubClaims` (SubClaimId) tables.
    - Uses bigint for identifier columns to match application models.
    - Amounts use decimal(18,2).
    - Statuses are simple nvarchar values (Draft, Pending, Issued, Voided, Reimbursed).
*/

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- Payment category lookup (Expense / Indemnity / Reimbursement)
IF OBJECT_ID('dbo.PaymentCategories','U') IS NULL
BEGIN
  CREATE TABLE dbo.PaymentCategories (
    CategoryId INT IDENTITY(1,1) PRIMARY KEY,
    CategoryCode NVARCHAR(50) NOT NULL UNIQUE,
    CategoryName NVARCHAR(100) NOT NULL,
    Description NVARCHAR(400) NULL,
    IsActive BIT NOT NULL DEFAULT 1
  );

  INSERT INTO dbo.PaymentCategories (CategoryCode, CategoryName, Description)
  VALUES
    ('INDEMNITY','Indemnity','Bodily injury / loss payments'),
    ('EXPENSE','Expense','Expense type payments (legal, medical review, vendor)'),
    ('REIMBURSE','Reimbursement','Reimbursement and overpayment handling');
END
GO

-- Payment reasons (maintainable by admin). Each reason belongs to a category.
IF OBJECT_ID('dbo.PaymentReasons','U') IS NULL
BEGIN
  CREATE TABLE dbo.PaymentReasons (
    ReasonId BIGINT IDENTITY(1,1) PRIMARY KEY,
    CategoryId INT NOT NULL REFERENCES dbo.PaymentCategories(CategoryId),
    ReasonCode NVARCHAR(100) NOT NULL,
    ReasonName NVARCHAR(200) NOT NULL,
    Description NVARCHAR(1000) NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME()
  );

  -- sample reasons
  INSERT INTO dbo.PaymentReasons (CategoryId, ReasonCode, ReasonName)
  SELECT CategoryId, 'LOSS_PAY', 'Loss Payment'
  FROM dbo.PaymentCategories WHERE CategoryCode = 'INDEMNITY';

  INSERT INTO dbo.PaymentReasons (CategoryId, ReasonCode, ReasonName)
  SELECT CategoryId, 'LEGAL_FEE', 'Legal Fee'
  FROM dbo.PaymentCategories WHERE CategoryCode = 'EXPENSE';
END
GO

-- Payment breakdown types (e.g., Parts, Labor for Body Shop; or coverage breakdowns)
IF OBJECT_ID('dbo.PaymentBreakdowns','U') IS NULL
BEGIN
  CREATE TABLE dbo.PaymentBreakdowns (
    BreakdownId BIGINT IDENTITY(1,1) PRIMARY KEY,
    ReasonId BIGINT NOT NULL REFERENCES dbo.PaymentReasons(ReasonId),
    BreakdownCode NVARCHAR(100) NOT NULL,
    BreakdownName NVARCHAR(200) NOT NULL,
    Description NVARCHAR(1000) NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME()
  );

  -- sample breakdowns
  INSERT INTO dbo.PaymentBreakdowns (ReasonId, BreakdownCode, BreakdownName)
  SELECT r.ReasonId, 'PARTS', 'Parts' FROM dbo.PaymentReasons r WHERE r.ReasonCode = 'LOSS_PAY';
  INSERT INTO dbo.PaymentBreakdowns (ReasonId, BreakdownCode, BreakdownName)
  SELECT r.ReasonId, 'LABOR', 'Labor' FROM dbo.PaymentReasons r WHERE r.ReasonCode = 'LOSS_PAY';
  INSERT INTO dbo.PaymentBreakdowns (ReasonId, BreakdownCode, BreakdownName)
  SELECT r.ReasonId, 'FEE', 'Fee' FROM dbo.PaymentReasons r WHERE r.ReasonCode = 'LEGAL_FEE';
END
GO

-- Payees (master for payee entities; payments store snapshot name/address)
IF OBJECT_ID('dbo.Payees','U') IS NULL
BEGIN
  CREATE TABLE dbo.Payees (
    PayeeId BIGINT IDENTITY(1,1) PRIMARY KEY,
    EntityType NVARCHAR(50) NULL, -- e.g., 'Person','Vendor','Carrier'
    EntityId BIGINT NULL, -- optional FK to an entity table
    Name NVARCHAR(250) NOT NULL,
    Address NVARCHAR(1000) NULL,
    Telephone NVARCHAR(50) NULL,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME()
  );
END
GO

-- Reserves (per claim/feature and category)
IF OBJECT_ID('dbo.Reserves','U') IS NULL
BEGIN
  CREATE TABLE dbo.Reserves (
    ReserveId BIGINT IDENTITY(1,1) PRIMARY KEY,
    ClaimNumber NVARCHAR(50) NULL,
    SubClaimId BIGINT NULL, -- FK to SubClaims.SubClaimId if available
    CategoryId INT NOT NULL REFERENCES dbo.PaymentCategories(CategoryId),
    Amount DECIMAL(18,2) NOT NULL DEFAULT 0,
    Available DECIMAL(18,2) NOT NULL DEFAULT 0,
    Currency NVARCHAR(10) NULL DEFAULT 'USD',
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME(),
    IsActive BIT NOT NULL DEFAULT 1
  );

  CREATE INDEX IX_Reserves_Claim_SubClaim ON dbo.Reserves(ClaimNumber, SubClaimId);
END
GO

-- Reserve history (changes to reserves)
IF OBJECT_ID('dbo.ReserveHistory','U') IS NULL
BEGIN
  CREATE TABLE dbo.ReserveHistory (
    ReserveHistoryId BIGINT IDENTITY(1,1) PRIMARY KEY,
    ReserveId BIGINT NOT NULL REFERENCES dbo.Reserves(ReserveId),
    ChangeType NVARCHAR(50) NOT NULL, -- Setup/Increase/Decrease/Payment/Voided/Reimbursement
    Amount DECIMAL(18,2) NOT NULL,
    BalanceAfter DECIMAL(18,2) NOT NULL,
    ReferenceId BIGINT NULL, -- e.g., PaymentId or other
    Notes NVARCHAR(2000) NULL,
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME()
  );
  CREATE INDEX IX_ReserveHistory_ReserveId ON dbo.ReserveHistory(ReserveId);
END
GO

-- Payment batches (end-of-day files)
IF OBJECT_ID('dbo.PaymentBatches','U') IS NULL
BEGIN
  CREATE TABLE dbo.PaymentBatches (
    BatchId BIGINT IDENTITY(1,1) PRIMARY KEY,
    BatchDate DATE NOT NULL,
    FileName NVARCHAR(500) NULL,
    Status NVARCHAR(50) NOT NULL DEFAULT 'Created', -- Created, Generated, Sent
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME()
  );
END
GO

-- Payment files metadata (for tracking generated files)
IF OBJECT_ID('dbo.PaymentFiles','U') IS NULL
BEGIN
  CREATE TABLE dbo.PaymentFiles (
    PaymentFileId BIGINT IDENTITY(1,1) PRIMARY KEY,
    BatchId BIGINT NOT NULL REFERENCES dbo.PaymentBatches(BatchId),
    FileName NVARCHAR(500) NOT NULL,
    FilePath NVARCHAR(2000) NOT NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME()
  );
END
GO

-- Payments master
IF OBJECT_ID('dbo.Payments','U') IS NULL
BEGIN
  CREATE TABLE dbo.Payments (
    PaymentId BIGINT IDENTITY(1,1) PRIMARY KEY,
    ClaimNumber NVARCHAR(50) NULL,
    SubClaimId BIGINT NULL,
    CategoryId INT NOT NULL REFERENCES dbo.PaymentCategories(CategoryId),
    ReasonId BIGINT NULL REFERENCES dbo.PaymentReasons(ReasonId),
    DateOfServiceFrom DATE NULL,
    DateOfServiceTo DATE NULL,
    InvoiceNumber NVARCHAR(200) NULL,
    Is1099 BIT NOT NULL DEFAULT 1,
    Amount DECIMAL(18,2) NOT NULL,
    CheckAmount DECIMAL(18,2) NULL,
    CheckNumber NVARCHAR(100) NULL,
    BankNumber NVARCHAR(100) NULL,
    CheckDetails NVARCHAR(1000) NULL,
    PayeeId BIGINT NULL REFERENCES dbo.Payees(PayeeId), -- entity reference
    PayeeName NVARCHAR(250) NULL, -- snapshot for check printing
    MailToId BIGINT NULL REFERENCES dbo.Payees(PayeeId),
    MailToName NVARCHAR(250) NULL,
    MailToAddress NVARCHAR(1000) NULL,
    Status NVARCHAR(50) NOT NULL DEFAULT 'Draft', -- Draft, Pending, Issued, Voided, Reimbursed
    BatchId BIGINT NULL REFERENCES dbo.PaymentBatches(BatchId),
    CreatedBy NVARCHAR(100) NULL,
    CreatedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME(),
    ModifiedBy NVARCHAR(100) NULL,
    ModifiedOn DATETIMEOFFSET NULL,
    LinkedPaymentId BIGINT NULL -- link to original payment for voids/reimbursements
  );

  CREATE INDEX IX_Payments_Claim_SubClaim ON dbo.Payments(ClaimNumber, SubClaimId);
  CREATE INDEX IX_Payments_Status ON dbo.Payments(Status);
END
GO

-- Payment detail lines for breakdown amounts (e.g., Parts, Labor)
IF OBJECT_ID('dbo.PaymentDetails','U') IS NULL
BEGIN
  CREATE TABLE dbo.PaymentDetails (
    PaymentDetailId BIGINT IDENTITY(1,1) PRIMARY KEY,
    PaymentId BIGINT NOT NULL REFERENCES dbo.Payments(PaymentId) ON DELETE CASCADE,
    BreakdownId BIGINT NULL REFERENCES dbo.PaymentBreakdowns(BreakdownId),
    Amount DECIMAL(18,2) NOT NULL,
    Notes NVARCHAR(2000) NULL
  );
  CREATE INDEX IX_PaymentDetails_PaymentId ON dbo.PaymentDetails(PaymentId);
END
GO

-- Payment audit trail for all actions on payments
IF OBJECT_ID('dbo.PaymentAudit','U') IS NULL
BEGIN
  CREATE TABLE dbo.PaymentAudit (
    PaymentAuditId BIGINT IDENTITY(1,1) PRIMARY KEY,
    PaymentId BIGINT NULL, -- may be null for batch-level actions
    Action NVARCHAR(100) NOT NULL,
    OldValues NVARCHAR(MAX) NULL,
    NewValues NVARCHAR(MAX) NULL,
    PerformedBy NVARCHAR(100) NULL,
    PerformedOn DATETIMEOFFSET NOT NULL DEFAULT SYSUTCDATETIME()
  );
  CREATE INDEX IX_PaymentAudit_PaymentId ON dbo.PaymentAudit(PaymentId);
END
GO

-- Stored procedure example: Reserve check and payment create (simplified)
IF OBJECT_ID('dbo.sp_CreatePaymentIfReserveAvailable','P') IS NULL
BEGIN
  EXEC('CREATE PROCEDURE dbo.sp_CreatePaymentIfReserveAvailable
    @ClaimNumber NVARCHAR(50),
    @SubClaimId BIGINT = NULL,
    @CategoryId INT,
    @ReasonId BIGINT = NULL,
    @Amount DECIMAL(18,2),
    @CreatedBy NVARCHAR(100)
  AS
  BEGIN
    SET NOCOUNT ON;
    DECLARE @ReserveId BIGINT; DECLARE @Available DECIMAL(18,2);
    SELECT TOP (1) @ReserveId = ReserveId, @Available = Available FROM dbo.Reserves
      WHERE ClaimNumber = @ClaimNumber AND (SubClaimId = @SubClaimId OR SubClaimId IS NULL) AND CategoryId = @CategoryId AND IsActive = 1;
    IF @ReserveId IS NULL OR @Available IS NULL
    BEGIN
      RAISERROR (''No reserve found for claim/feature/category'',16,1);
      RETURN;
    END
    IF @Available < @Amount
    BEGIN
      RAISERROR (''Insufficient reserve available.'',16,1);
      RETURN;
    END

    INSERT INTO dbo.Payments (ClaimNumber, SubClaimId, CategoryId, ReasonId, Amount, Status, CreatedBy)
    VALUES (@ClaimNumber, @SubClaimId, @CategoryId, @ReasonId, @Amount, ''Pending'', @CreatedBy);

    DECLARE @NewPaymentId BIGINT = SCOPE_IDENTITY();

    INSERT INTO dbo.PaymentAudit (PaymentId, Action, NewValues, PerformedBy)
    VALUES (@NewPaymentId, ''CreatePayment'', CONCAT(''{"Amount":'',@Amount,''}''), @CreatedBy);

    SELECT @NewPaymentId AS PaymentId;
  END');
END
GO

-- End of script
