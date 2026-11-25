using System;

namespace ClaimsPortal.Models.Dto
{
    /// <summary>Identifies the actor performing a payment status transition.</summary>
    public sealed record PaymentTransitionDto(string? CreatedBy);

    public class CreatePaymentDto
    {
        public string? ClaimNumber { get; set; }
        public long? SubClaimId { get; set; }
        public int CategoryId { get; set; }
        public long? ReasonId { get; set; }
        public decimal Amount { get; set; }
        public decimal? CheckAmount { get; set; }
        public bool IsBodyShopPayment { get; set; } = false;
        public string? PaymentMethod { get; set; }
        public decimal? PartsAmount { get; set; }
        public decimal? LaborAmount { get; set; }
        public decimal? ServiceAmount { get; set; }
        public DateTime? DateOfServiceFrom { get; set; }
        public DateTime? DateOfServiceTo { get; set; }
        public string? InvoiceNumber { get; set; }
        public bool Is1099 { get; set; } = true;
        public string? CheckNumber { get; set; }
        public string? BankNumber { get; set; }
        public string? CheckDetails { get; set; }
        public long? PayeeId { get; set; }
        public string? PayeeName { get; set; }
        public string? PayeeAddress { get; set; }
        public long? Payee2Id { get; set; }
        public string? Payee2Name { get; set; }
        public string? Payee2Address { get; set; }
        public long? MailToId { get; set; }
        public string? MailToName { get; set; }
        public string? MailToAddress { get; set; }
        public List<PaymentDetailCreateDto>? Details { get; set; }
        public string? CreatedBy { get; set; }
    }

    public class PaymentDetailCreateDto
    {
        public long? BreakdownId { get; set; }
        public decimal Amount { get; set; }
        public string? Notes { get; set; }
    }

    public class PaymentReasonDto
    {
        public long ReasonId { get; set; }
        public int CategoryId { get; set; }
        public string ReasonCode { get; set; } = string.Empty;
        public string ReasonName { get; set; } = string.Empty;
    }

    public class PaymentBreakdownDto
    {
        public long BreakdownId { get; set; }
        public long ReasonId { get; set; }
        public string BreakdownCode { get; set; } = string.Empty;
        public string BreakdownName { get; set; } = string.Empty;
    }

    public class ReserveAdjustDto
    {
        public string? ClaimNumber { get; set; }
        public long? SubClaimId { get; set; }
        public int CategoryId { get; set; }
        public decimal AdjustmentAmount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? CreatedBy { get; set; }
    }
}
