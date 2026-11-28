using System;

namespace Money.Management.Organisations
{
    /// <summary>
    /// The money figures for one contribution/event (or a group of them), always derived from the
    /// transaction rows with reversed payments and expenses excluded. Never stored.
    /// </summary>
    public sealed record ContributionFinancials(
        decimal? TargetAmount,
        decimal TotalCollected,
        decimal TotalExpenses,
        int PaymentCount,
        int ContributorCount)
    {
        public static readonly ContributionFinancials Empty = new(null, 0m, 0m, 0, 0);

        /// <summary>MAX(Target - Collected, 0); null when no target was set.</summary>
        public decimal? RemainingTarget =>
            TargetAmount.HasValue ? Math.Max(TargetAmount.Value - TotalCollected, 0m) : null;

        /// <summary>Collected - Expenses. Negative when the event spent more than it collected.</summary>
        public decimal EventBalance => TotalCollected - TotalExpenses;

        /// <summary>Collected as a % of target, 2 decimals, not capped (can pass 100). Null without a target.</summary>
        public decimal? CollectionProgress =>
            TargetAmount is > 0
                ? decimal.Round(TotalCollected / TargetAmount.Value * 100m, 2, MidpointRounding.AwayFromZero)
                : null;
    }
}
