using System;
using System.Threading;
using System.Threading.Tasks;
using ClaimsPortal.Data;
using ClaimsPortal.Models.Dto;
using ClaimsPortal.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ClaimsPortal.Tests;

public sealed class PaymentWorkflowServiceTests
{
    [Fact]
    public async Task CreateAsync_PersistsPendingPaymentDetailsAndCorrelatedAuditWithoutFinancialImpact()
    {
        await using var db = CreateContext();
        var (reserve, _) = await SeedFinancialStateAsync(db);
        var service = new PaymentWorkflowService(db);

        var result = await service.CreateAsync(CreatePaymentDto(), "Check", CancellationToken.None);

        Assert.Equal(PaymentWorkflowResultCode.Success, result.Code);
        var payment = await db.Payments.SingleAsync();
        var audit = await db.PaymentAudit.SingleAsync();
        var persistedReserve = await db.Reserves.SingleAsync();

        Assert.Equal("Pending", payment.Status);
        Assert.Equal(100m, persistedReserve.Amount);
        Assert.Equal(100m, persistedReserve.Available);
        Assert.Empty(await db.ReserveHistory.ToListAsync());
        Assert.Equal(25m, payment.Amount);
        Assert.Equal(25m, payment.CheckAmount);
        Assert.Equal(payment.PaymentId, audit.PaymentId);
        Assert.Single(await db.PaymentDetails.ToListAsync());
        Assert.Equal(reserve.ReserveId, persistedReserve.ReserveId);
    }

    [Fact]
    public async Task ApproveAsync_ChangesStatusAndAuditsWithoutFinancialImpact()
    {
        await using var db = CreateContext();
        await SeedFinancialStateAsync(db);
        var service = new PaymentWorkflowService(db);
        var created = await service.CreateAsync(CreatePaymentDto(), "Check", CancellationToken.None);

        var result = await service.ApproveAsync(created.PaymentId!.Value, "approver", CancellationToken.None);

        Assert.Equal(PaymentWorkflowResultCode.Success, result.Code);
        Assert.Equal("Approved", (await db.Payments.SingleAsync()).Status);
        Assert.Equal(100m, (await db.Reserves.SingleAsync()).Amount);
        Assert.Equal(100m, (await db.Reserves.SingleAsync()).Available);
        Assert.Empty(await db.ReserveHistory.ToListAsync());
        Assert.All(await db.PaymentAudit.ToListAsync(), audit => Assert.Equal(created.PaymentId, audit.PaymentId));
        Assert.Equal(2, await db.PaymentAudit.CountAsync());
    }

    [Fact]
    public async Task IssueAsync_RejectsPendingPaymentWithoutFinancialImpact()
    {
        await using var db = CreateContext();
        await SeedFinancialStateAsync(db);
        var service = new PaymentWorkflowService(db);
        var created = await service.CreateAsync(CreatePaymentDto(), "Check", CancellationToken.None);

        var result = await service.IssueAsync(created.PaymentId!.Value, "issuer", CancellationToken.None);

        Assert.Equal(PaymentWorkflowResultCode.InvalidStatus, result.Code);
        Assert.Equal("Pending", (await db.Payments.SingleAsync()).Status);
        Assert.Equal(100m, (await db.Reserves.SingleAsync()).Amount);
        Assert.Empty(await db.ReserveHistory.ToListAsync());
        Assert.Single(await db.PaymentAudit.ToListAsync());
    }

    [Fact]
    public async Task IssueAsync_PostsOneReserveAndPaidMovementAndUpdatesSubClaimSummary()
    {
        await using var db = CreateContext();
        await SeedFinancialStateAsync(db);
        var service = new PaymentWorkflowService(db);
        var created = await service.CreateAsync(CreatePaymentDto(), "Check", CancellationToken.None);
        await service.ApproveAsync(created.PaymentId!.Value, "approver", CancellationToken.None);

        var result = await service.IssueAsync(created.PaymentId.Value, "issuer", CancellationToken.None);

        Assert.Equal(PaymentWorkflowResultCode.Success, result.Code);
        var reserve = await db.Reserves.SingleAsync();
        var subClaim = await db.SubClaims.SingleAsync();
        var history = await db.ReserveHistory.SingleAsync();
        var payment = await db.Payments.SingleAsync();

        Assert.Equal("Issued", payment.Status);
        Assert.Equal(75m, reserve.Amount);
        Assert.Equal(75m, reserve.Available);
        Assert.Equal(75m, subClaim.IndemnityReserve);
        Assert.Equal(25m, subClaim.IndemnityPaid);
        Assert.Equal("PaymentIssued", history.ChangeType);
        Assert.Equal(-25m, history.Amount);
        Assert.Equal(100m, history.BeginningOutstandingReserve);
        Assert.Equal(-25m, history.ReserveChangeAmount);
        Assert.Equal(25m, history.PaidAmount);
        Assert.Equal(75m, history.BalanceAfter);
        Assert.Equal(created.PaymentId, history.ReferenceId);
        Assert.Equal(3, await db.PaymentAudit.CountAsync());
        Assert.All(await db.PaymentAudit.ToListAsync(), audit => Assert.Equal(created.PaymentId, audit.PaymentId));
    }

    [Fact]
    public async Task IssueAsync_DoesNotDecrementAvailableAgainForPreviouslyReservedPayment()
    {
        await using var db = CreateContext();
        var (reserve, _) = await SeedFinancialStateAsync(db);
        var service = new PaymentWorkflowService(db);
        var created = await service.CreateAsync(CreatePaymentDto(), "Check", CancellationToken.None);
        await service.ApproveAsync(created.PaymentId!.Value, "approver", CancellationToken.None);

        reserve.Available = 75m;
        await db.SaveChangesAsync();

        await service.IssueAsync(created.PaymentId.Value, "issuer", CancellationToken.None);

        Assert.Equal(75m, reserve.Amount);
        Assert.Equal(75m, reserve.Available);
        Assert.Single(await db.ReserveHistory.ToListAsync());
    }

    [Fact]
    public async Task IssueAsync_RejectsReissueWithoutAdditionalFinancialChanges()
    {
        await using var db = CreateContext();
        await SeedFinancialStateAsync(db);
        var service = new PaymentWorkflowService(db);
        var created = await service.CreateAsync(CreatePaymentDto(), "Check", CancellationToken.None);
        await service.ApproveAsync(created.PaymentId!.Value, "approver", CancellationToken.None);
        await service.IssueAsync(created.PaymentId.Value, "issuer", CancellationToken.None);

        var retry = await service.IssueAsync(created.PaymentId.Value, "issuer", CancellationToken.None);

        Assert.Equal(PaymentWorkflowResultCode.InvalidStatus, retry.Code);
        Assert.Equal(75m, (await db.Reserves.SingleAsync()).Amount);
        Assert.Single(await db.ReserveHistory.ToListAsync());
        Assert.Equal(3, await db.PaymentAudit.CountAsync());
    }

    [Fact]
    public async Task IssueAsync_RejectsPaymentWithExistingIssueLedgerEvent()
    {
        await using var db = CreateContext();
        await SeedFinancialStateAsync(db);
        var payment = new Payment
        {
            ClaimNumber = "CLM-1",
            SubClaimId = 12,
            CategoryId = 1,
            Amount = 25m,
            CheckAmount = 25m,
            Status = "Approved"
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        db.ReserveHistory.Add(new ReserveHistory
        {
            ReserveId = (await db.Reserves.SingleAsync()).ReserveId,
            ChangeType = "PaymentIssued",
            Amount = -25m,
            ReferenceId = payment.PaymentId
        });
        await db.SaveChangesAsync();

        var result = await new PaymentWorkflowService(db).IssueAsync(payment.PaymentId, "issuer", CancellationToken.None);

        Assert.Equal(PaymentWorkflowResultCode.DuplicatePosting, result.Code);
        Assert.Equal("Approved", payment.Status);
        Assert.Equal(100m, (await db.Reserves.SingleAsync()).Amount);
        Assert.Single(await db.ReserveHistory.ToListAsync());
        Assert.Empty(await db.PaymentAudit.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_RejectsCheckAmountMismatchWithoutWritingRecords()
    {
        await using var db = CreateContext();
        await SeedFinancialStateAsync(db);
        var dto = CreatePaymentDto();
        dto.CheckAmount = 30m;

        var result = await new PaymentWorkflowService(db).CreateAsync(dto, "Check", CancellationToken.None);

        Assert.Equal(PaymentWorkflowResultCode.InvalidAmount, result.Code);
        Assert.Empty(await db.Payments.ToListAsync());
        Assert.Empty(await db.PaymentAudit.ToListAsync());
        Assert.Empty(await db.ReserveHistory.ToListAsync());
    }

    private static ClaimsPortalDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ClaimsPortalDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ClaimsPortalDbContext(options);
    }

    private static async Task<(Reserve Reserve, SubClaim SubClaim)> SeedFinancialStateAsync(ClaimsPortalDbContext db)
    {
        var reserve = new Reserve
        {
            ClaimNumber = "CLM-1",
            SubClaimId = 12,
            CategoryId = 1,
            Amount = 100m,
            Available = 100m
        };
        var subClaim = new SubClaim
        {
            SubClaimId = 12,
            FnolId = 1,
            ClaimNumber = "CLM-1",
            IndemnityReserve = 100m
        };
        db.Reserves.Add(reserve);
        db.SubClaims.Add(subClaim);
        db.PaymentCategories.Add(new PaymentCategory
        {
            CategoryId = 1,
            CategoryCode = "INDEMNITY",
            CategoryName = "Indemnity"
        });
        await db.SaveChangesAsync();
        return (reserve, subClaim);
    }

    private static CreatePaymentDto CreatePaymentDto()
    {
        return new CreatePaymentDto
        {
            ClaimNumber = "CLM-1",
            SubClaimId = 12,
            CategoryId = 1,
            Amount = 25m,
            CheckAmount = 25m,
            PaymentMethod = "Check",
            CreatedBy = "creator",
            Details =
            [
                new PaymentDetailCreateDto { Amount = 25m, Notes = "test detail" }
            ]
        };
    }
}
