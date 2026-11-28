namespace Money.Management.Enums
{
    public enum OrganisationStatus
    {
        Active = 0,
        Inactive = 1,

        /// <summary>Kept for history; no new contributions. Used instead of deleting an organisation with money on record.</summary>
        Archived = 2
    }
}
