SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
GO

IF COL_LENGTH('dbo.ReserveHistory', 'BeginningOutstandingReserve') IS NULL
    ALTER TABLE dbo.ReserveHistory ADD BeginningOutstandingReserve DECIMAL(18,2) NULL;
GO

IF COL_LENGTH('dbo.ReserveHistory', 'ReserveChangeAmount') IS NULL
    ALTER TABLE dbo.ReserveHistory ADD ReserveChangeAmount DECIMAL(18,2) NULL;
GO

IF COL_LENGTH('dbo.ReserveHistory', 'PaidAmount') IS NULL
    ALTER TABLE dbo.ReserveHistory ADD PaidAmount DECIMAL(18,2) NULL;
GO

IF EXISTS
(
    SELECT ReferenceId
    FROM dbo.ReserveHistory
    WHERE ChangeType = N'PaymentIssued' AND ReferenceId IS NOT NULL
    GROUP BY ReferenceId
    HAVING COUNT(*) > 1
)
    THROW 51000, 'Duplicate PaymentIssued history rows exist; reconcile them before applying this index.', 1;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.ReserveHistory')
      AND name = N'UX_ReserveHistory_PaymentIssued_ReferenceId'
)
BEGIN
    CREATE UNIQUE INDEX UX_ReserveHistory_PaymentIssued_ReferenceId
        ON dbo.ReserveHistory(ReferenceId)
        WHERE ChangeType = N'PaymentIssued' AND ReferenceId IS NOT NULL;
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_CreatePaymentIfReserveAvailable
    @ClaimNumber NVARCHAR(50),
    @SubClaimId BIGINT = NULL,
    @CategoryId INT,
    @ReasonId BIGINT = NULL,
    @Amount DECIMAL(18,2),
    @CreatedBy NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @ReserveId BIGINT;
    DECLARE @Available DECIMAL(18,2);
    SELECT TOP (1) @ReserveId = ReserveId, @Available = Available
    FROM dbo.Reserves
    WHERE ClaimNumber = @ClaimNumber
      AND (SubClaimId = @SubClaimId OR SubClaimId IS NULL)
      AND CategoryId = @CategoryId
      AND IsActive = 1
    ORDER BY ReserveId DESC;

    IF @ReserveId IS NULL OR @Available IS NULL
        THROW 51001, 'No reserve found for claim/feature/category.', 1;
    IF @Amount <= 0
        THROW 51002, 'Payment amount must be positive.', 1;
    IF @Available < @Amount
        THROW 51003, 'Insufficient reserve available.', 1;

    DECLARE @NewPaymentId BIGINT;
    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO dbo.Payments
            (ClaimNumber, SubClaimId, CategoryId, ReasonId, Amount, CheckAmount, Status, CreatedBy)
        VALUES
            (@ClaimNumber, @SubClaimId, @CategoryId, @ReasonId, @Amount, @Amount, N'Pending', @CreatedBy);

        SET @NewPaymentId = CONVERT(BIGINT, SCOPE_IDENTITY());

        INSERT INTO dbo.PaymentAudit (PaymentId, Action, NewValues, PerformedBy)
        VALUES
            (@NewPaymentId, N'CreatePayment', CONCAT(N'{"Amount":', CONVERT(NVARCHAR(50), @Amount), N'}'), @CreatedBy);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;

    SELECT @NewPaymentId AS PaymentId;
END
GO
