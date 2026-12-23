using Money.Management.Enums;
using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace Money.Management.Entities
{
    public class Payment : FullAuditedAggregateRoot<Guid>
    {
        public Guid LenderId { get; set; }
        public Guid CreditId { get; set; }
        public Guid BorrowerId { get; set; }
        public string BorrowerName { get; set; }

        public decimal Amount { get; set; }
        public DateTime PaymentDate { get; set; }

        public decimal PreviousOutstanding { get; set; }
        public decimal NewOutstanding { get; set; }

        public string? Description { get; set; }
        public PaymentMethod Method { get; set; }

        /// <summary>
        /// The part of the loan this payment was meant for: the loan's own id for the original
        /// amount, a top-up's id for that top-up, or null for a payment on the whole loan.
        /// See <see cref="DomainServices.CreditPortionCalculator"/>.
        /// </summary>
        public Guid? PortionId { get; set; }

        /// <summary>Rate (%) agreed to charge on what was left unpaid after this payment, if any.</summary>
        public decimal? RemainingInterestRate { get; set; }

        /// <summary>Interest added to the loan on the unpaid remainder (0 when none was charged).</summary>
        public decimal InterestAdded { get; set; }

        // Navigation properties
        public Lender Lender { get; set; }
        public Credit Credit { get; set; }
        public Borrower Borrower { get; set; }

        // The part that went towards the loan; anything above the balance at the time was overpaid.
        public decimal GetAppliedAmount() => PreviousOutstanding > 0 ? Math.Min(Amount, PreviousOutstanding) : Amount;

        protected Payment()
        {
        }

        public Payment(
            Guid id,
            Guid lenderId,
            Guid creditId,
            Guid borrowerId,
            string borrowerName,
            decimal amount,
            DateTime paymentDate,
            decimal previousOutstanding,
            PaymentMethod method,
            string? description = null
        ) : base(id)
        {
            LenderId = lenderId;
            CreditId = creditId;
            BorrowerId = borrowerId;
            BorrowerName = borrowerName;
            Amount = amount;
            PaymentDate = paymentDate;
            PreviousOutstanding = previousOutstanding;
            NewOutstanding = Math.Max(0, previousOutstanding - amount);
            Method = method;
            Description = description;
        }
    }
}

