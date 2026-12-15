namespace Money.Management.Services.credits.Dtos
{
    /// <summary>The interest rate a lender normally charges a borrower, from their past loans and top-ups.</summary>
    public class UsualInterestRateDto
    {
        /// <summary>The rate (%) used most often, the latest one on a tie. Null when there is no history.</summary>
        public decimal? Rate { get; set; }

        /// <summary>How many of the past loans and top-ups used this rate.</summary>
        public int TimesUsed { get; set; }

        /// <summary>All past loans and top-ups looked at.</summary>
        public int TotalCount { get; set; }
    }
}
