using Money.Management.Enums;
using System;
using System.ComponentModel.DataAnnotations;

namespace Money.Management.Services.Payments.Dtos
{
    public class CreatePaymentDto
    {
        [Required]
        public Guid CreditId { get; set; }

        [Required]
        [Range(0.01, double.MaxValue, ErrorMessage = "Payment amount must be greater than 0")]
        public decimal Amount { get; set; }

        [Required]
        public DateTime PaymentDate { get; set; }

        [Required]
        public PaymentMethod Method { get; set; }

        // The part of the loan to pay: the loan's id for the original amount or a top-up's id
        // (see CreditAppService.GetPortionsAsync). Leave empty to pay the whole loan, oldest parts first.
        public Guid? PortionId { get; set; }

        // When the payment leaves something unpaid, the agreed rate (%) to charge on the remainder.
        // Leave empty to charge nothing. Ignored when nothing is left to pay.
        [Range(0, 100, ErrorMessage = "Interest rate on the remaining balance must be between 0 and 100")]
        public decimal? RemainingInterestRate { get; set; }

        [StringLength(500)]
        public string Description { get; set; }
    }
}
