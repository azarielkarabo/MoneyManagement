using System;

namespace Money.Management.Services.credits.Dtos
{
    // One part of a loan, the amount first lent or one top-up, with what is still owed on it.
    // Pay a part by sending its Id as CreatePaymentDto.PortionId.
    public class CreditPortionDto
    {
        /// <summary>The loan's id for the original amount, otherwise the top-up's id.</summary>
        public Guid Id { get; set; }
        public Guid CreditId { get; set; }
        public bool IsOriginal { get; set; }
        public DateTime Date { get; set; }
        public decimal Amount { get; set; }
        public decimal InterestRate { get; set; }
        public decimal InterestAmount { get; set; }
        /// <summary>Interest charged on this part's remainder after part payments.</summary>
        public decimal InterestOnRemaining { get; set; }
        public decimal TotalDue { get; set; }
        public decimal Paid { get; set; }
        public decimal Outstanding { get; set; }
        public string? Note { get; set; }
    }
}
