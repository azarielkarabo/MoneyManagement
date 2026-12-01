using Money.Management.Enums;
using System;
using Volo.Abp.Application.Dtos;

namespace Money.Management.Services.credits.Dtos
{
    public class OverdueCreditDto : EntityDto<Guid>
    {
        public Guid BorrowerId { get; set; }
        public string BorrowerName { get; set; }
        public string BorrowerPhone { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal OutstandingAmount { get; set; }
        public decimal AmountPaid { get; set; }
        public DateTime DueDate { get; set; }
        /// <summary>Days past the expected payback date (0 if not yet due).</summary>
        public int DaysOverdue { get; set; }
        /// <summary>Days since the last payment, or since the loan was issued if nothing has been paid.</summary>
        public int DaysWithoutPayment { get; set; }
        /// <summary>Past the payback date by more than the grace period.</summary>
        public bool IsPastDue { get; set; }
        /// <summary>No payment received for more than a month.</summary>
        public bool NoPaymentForOverAMonth { get; set; }
        public OverdueSeverity Severity { get; set; }
        public DateTime? LastPaymentDate { get; set; }
        public decimal? LastPaymentAmount { get; set; }
        public decimal PaymentProgress { get; set; }
    }
}
