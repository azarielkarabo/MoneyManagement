namespace Money.Management.Organisations
{
    /// <summary>Field limits shared by the Organisations/Contributions entities, DTOs and EF mapping.</summary>
    public static class OrganisationConsts
    {
        public const int MaxNameLength = 200;
        public const int MaxDescriptionLength = 1000;
        public const int MaxContactNumberLength = 30;

        public const int MaxContributionNameLength = 200;
        public const int MaxContributionDescriptionLength = 2000;

        public const int MaxContributorNameLength = 200;
        public const int MaxReferenceNumberLength = 100;
        public const int MaxNotesLength = 1000;
        public const int MaxExpenseDescriptionLength = 500;
        public const int MaxReasonLength = 500;

        /// <summary>Largest value a decimal(18,2) column can hold.</summary>
        public const double MaxAmount = 9999999999999999.99;
        public const double MinAmount = 0.01;
    }
}
