using System.Data;
using System.Text.Json;
using ClaimsPortal.Data;
using ClaimsPortal.Models.Dto;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClaimsPortal.Services;

public enum PaymentWorkflowResultCode
{
    Success,
    NotFound,
    InvalidAmount,
    NoReserve,
    InsufficientReserve,
    InvalidStatus,
    DuplicatePosting
}

public sealed record PaymentWorkflowResult(PaymentWorkflowResultCode Code, long? PaymentId = null);

public interface IPaymentWorkflowService
{
    Task<PaymentWorkflowResult> CreateAsync(CreatePaymentDto dto, string paymentMethod, CancellationToken cancellationToken);
    Task<PaymentWorkflowResult> ApproveAsync(long paymentId, string? performedBy, CancellationToken cancellationToken);
    Task<PaymentWorkflowResult> IssueAsync(long paymentId, string? performedBy, CancellationToken cancellationToken);
}

public sealed class PaymentWorkflowService(ClaimsPortalDbContext db) : IPaymentWorkflowService
{
    public async Task<PaymentWorkflowResult> CreateAsync(
        CreatePaymentDto dto,
        string paymentMethod,
        CancellationToken cancellationToken)
    {
        if (dto.Amount <= 0 || (dto.CheckAmount.HasValue && dto.CheckAmount.Value != dto.Amount))
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.InvalidAmount);

        await using var transaction = await BeginTransactionIfRelationalAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var reserve = await FindReserveAsync(dto.ClaimNumber, dto.SubClaimId, dto.CategoryId, cancellationToken);
        if (reserve is null)
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.NoReserve);
        if (reserve.Available < dto.Amount)
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.InsufficientReserve);

        var now = DateTimeOffset.UtcNow;
        var payment = new Payment
        {
            ClaimNumber = dto.ClaimNumber,
            SubClaimId = dto.SubClaimId,
            CategoryId = dto.CategoryId,
            ReasonId = dto.ReasonId,
            DateOfServiceFrom = dto.DateOfServiceFrom,
            DateOfServiceTo = dto.DateOfServiceTo,
            InvoiceNumber = dto.InvoiceNumber,
            Is1099 = dto.Is1099,
            Amount = dto.Amount,
            CheckAmount = dto.Amount,
            IsBodyShopPayment = dto.IsBodyShopPayment,
            PaymentMethod = paymentMethod,
            PartsAmount = dto.PartsAmount,
            LaborAmount = dto.LaborAmount,
            ServiceAmount = dto.ServiceAmount,
            CheckNumber = dto.CheckNumber,
            BankNumber = dto.BankNumber,
            CheckDetails = dto.CheckDetails,
            PayeeId = dto.PayeeId,
            PayeeName = dto.PayeeName,
            PayeeAddress = dto.PayeeAddress,
            Payee2Id = dto.Payee2Id,
            Payee2Name = dto.Payee2Name,
            Payee2Address = dto.Payee2Address,
            MailToId = dto.MailToId,
            MailToName = dto.MailToName,
            MailToAddress = dto.MailToAddress,
            Status = "Pending",
            CreatedBy = dto.CreatedBy,
            CreatedOn = now
        };

        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);

        db.PaymentDetails.AddRange((dto.Details ?? [])
            .Select(detail => new PaymentDetail
            {
                PaymentId = payment.PaymentId,
                BreakdownId = detail.BreakdownId,
                Amount = detail.Amount,
                Notes = detail.Notes
            }));
        db.PaymentAudit.Add(new PaymentAudit
        {
            PaymentId = payment.PaymentId,
            Action = "CreatePayment",
            NewValues = JsonSerializer.Serialize(new
            {
                payment.Amount,
                payment.PaymentMethod,
                payment.IsBodyShopPayment,
                payment.PayeeName,
                payment.Payee2Name
            }),
            PerformedBy = dto.CreatedBy,
            PerformedOn = now
        });

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        return new PaymentWorkflowResult(PaymentWorkflowResultCode.Success, payment.PaymentId);
    }

    public async Task<PaymentWorkflowResult> ApproveAsync(
        long paymentId,
        string? performedBy,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(IsolationLevel.ReadCommitted, cancellationToken);

        var payment = await db.Payments.FirstOrDefaultAsync(p => p.PaymentId == paymentId, cancellationToken);
        if (payment is null)
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.NotFound);
        if (!string.Equals(payment.Status, "Pending", StringComparison.OrdinalIgnoreCase))
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.InvalidStatus, paymentId);

        var now = DateTimeOffset.UtcNow;
        var oldStatus = payment.Status;
        payment.Status = "Approved";
        payment.ModifiedBy = performedBy;
        payment.ModifiedOn = now;
        db.PaymentAudit.Add(new PaymentAudit
        {
            PaymentId = payment.PaymentId,
            Action = "ApprovePayment",
            OldValues = JsonSerializer.Serialize(new { Status = oldStatus }),
            NewValues = JsonSerializer.Serialize(new { Status = payment.Status }),
            PerformedBy = performedBy,
            PerformedOn = now
        });

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        return new PaymentWorkflowResult(PaymentWorkflowResultCode.Success, payment.PaymentId);
    }

    public async Task<PaymentWorkflowResult> IssueAsync(
        long paymentId,
        string? performedBy,
        CancellationToken cancellationToken)
    {
        await using var transaction = await BeginTransactionIfRelationalAsync(IsolationLevel.Serializable, cancellationToken);

        var payment = await db.Payments.FirstOrDefaultAsync(p => p.PaymentId == paymentId, cancellationToken);
        if (payment is null)
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.NotFound);
        if (!string.Equals(payment.Status, "Approved", StringComparison.OrdinalIgnoreCase))
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.InvalidStatus, paymentId);

        var amount = payment.Amount;
        if (amount <= 0 || (payment.CheckAmount.HasValue && payment.CheckAmount.Value != amount))
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.InvalidAmount, paymentId);

        if (await db.ReserveHistory.AnyAsync(
                history => history.ChangeType == "PaymentIssued" && history.ReferenceId == paymentId,
                cancellationToken))
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.DuplicatePosting, paymentId);

        var reserve = await FindReserveAsync(payment.ClaimNumber, payment.SubClaimId, payment.CategoryId, cancellationToken);
        if (reserve is null)
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.NoReserve, paymentId);
        if (reserve.Amount < amount)
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.InsufficientReserve, paymentId);

        var now = DateTimeOffset.UtcNow;
        var beginningReserve = reserve.Amount;
        reserve.Amount -= amount;
        reserve.Available = reserve.Amount;

        db.ReserveHistory.Add(new ReserveHistory
        {
            ReserveId = reserve.ReserveId,
            ChangeType = "PaymentIssued",
            Amount = -amount,
            BeginningOutstandingReserve = beginningReserve,
            ReserveChangeAmount = -amount,
            PaidAmount = amount,
            BalanceAfter = reserve.Amount,
            ReferenceId = payment.PaymentId,
            Notes = $"Payment issued ({payment.PaymentId})",
            CreatedBy = performedBy,
            CreatedOn = now
        });

        if (payment.SubClaimId.HasValue)
        {
            var subClaim = await db.SubClaims.FirstOrDefaultAsync(
                sub => sub.SubClaimId == payment.SubClaimId.Value,
                cancellationToken);
            if (subClaim is not null)
            {
                var categoryCode = await db.PaymentCategories
                    .Where(category => category.CategoryId == payment.CategoryId)
                    .Select(category => category.CategoryCode)
                    .FirstOrDefaultAsync(cancellationToken);

                if (string.Equals(categoryCode, "INDEMNITY", StringComparison.OrdinalIgnoreCase))
                {
                    subClaim.IndemnityReserve = reserve.Amount;
                    subClaim.IndemnityPaid += amount;
                }
                else if (string.Equals(categoryCode, "EXPENSE", StringComparison.OrdinalIgnoreCase))
                {
                    subClaim.ExpenseReserve = reserve.Amount;
                    subClaim.ExpensePaid += amount;
                }
            }
        }

        var oldStatus = payment.Status;
        payment.Status = "Issued";
        payment.ModifiedBy = performedBy;
        payment.ModifiedOn = now;
        db.PaymentAudit.Add(new PaymentAudit
        {
            PaymentId = payment.PaymentId,
            Action = "IssuePayment",
            OldValues = JsonSerializer.Serialize(new { Status = oldStatus }),
            NewValues = JsonSerializer.Serialize(new { Status = payment.Status, Amount = amount }),
            PerformedBy = performedBy,
            PerformedOn = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            return new PaymentWorkflowResult(PaymentWorkflowResultCode.DuplicatePosting, paymentId);
        }

        return new PaymentWorkflowResult(PaymentWorkflowResultCode.Success, payment.PaymentId);
    }

    private Task<Reserve?> FindReserveAsync(
        string? claimNumber,
        long? subClaimId,
        int categoryId,
        CancellationToken cancellationToken)
    {
        return db.Reserves
            .Where(reserve =>
                reserve.IsActive &&
                reserve.CategoryId == categoryId &&
                reserve.ClaimNumber == claimNumber &&
                (subClaimId == null || reserve.SubClaimId == subClaimId))
            .OrderByDescending(reserve => reserve.ReserveId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        IsolationLevel isolationLevel,
        CancellationToken cancellationToken)
    {
        return db.Database.IsRelational()
            ? BeginTransactionAsync(isolationLevel, cancellationToken)
            : Task.FromResult<IDbContextTransaction?>(null);
    }

    private async Task<IDbContextTransaction?> BeginTransactionAsync(
        IsolationLevel isolationLevel,
        CancellationToken cancellationToken)
    {
        return await db.Database.BeginTransactionAsync(isolationLevel, cancellationToken);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        return exception.GetBaseException() is SqlException { Number: 2601 or 2627 };
    }
}
