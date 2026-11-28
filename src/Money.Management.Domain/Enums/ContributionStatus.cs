namespace Money.Management.Enums
{
    public enum ContributionStatus
    {
        /// <summary>Collecting: payments and expenses can be recorded.</summary>
        Open = 0,

        /// <summary>Collection finished: no new payments, expenses can still be settled. Can be reopened.</summary>
        Closed = 1,

        /// <summary>Event called off: no new payments or expenses. Final.</summary>
        Cancelled = 2
    }
}
