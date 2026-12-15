namespace Money.Management;

public static class MoneyManagementDomainErrorCodes
{
    /* You can add your business exception error codes here, as constants */

    // ── Loans ────────────────────────────────────────────────────────────────
    /// <summary>The borrower still has a loan that is not closed. The frontend offers a top-up on this code.</summary>
    public const string BorrowerHasOpenLoan = "MoneyManagement:Credits:BorrowerHasOpenLoan";

    // ── Organisations / Contributions ────────────────────────────────────────
    public const string InvalidContributionAmount = "MoneyManagement:Organisations:InvalidAmount";
    public const string InvalidContributionDates = "MoneyManagement:Organisations:InvalidDates";
    public const string OrganisationNotActive = "MoneyManagement:Organisations:OrganisationNotActive";
    public const string OrganisationHasFinancialHistory = "MoneyManagement:Organisations:OrganisationHasFinancialHistory";
    public const string ContributionNotOpen = "MoneyManagement:Organisations:ContributionNotOpen";
    public const string ContributionCancelled = "MoneyManagement:Organisations:ContributionCancelled";
    public const string ContributionHasFinancialHistory = "MoneyManagement:Organisations:ContributionHasFinancialHistory";
    public const string InvalidContributionStatusChange = "MoneyManagement:Organisations:InvalidStatusChange";
    public const string TransactionAlreadyReversed = "MoneyManagement:Organisations:TransactionAlreadyReversed";
    public const string ReversalReasonRequired = "MoneyManagement:Organisations:ReversalReasonRequired";
    public const string ContributorNameRequired = "MoneyManagement:Organisations:ContributorNameRequired";
    public const string ContributorNotFound = "MoneyManagement:Organisations:ContributorNotFound";

    /// <summary>Error codes that describe invalid input (HTTP 400) rather than a forbidden action.</summary>
    public static readonly string[] OrganisationValidationCodes =
    {
        InvalidContributionAmount,
        InvalidContributionDates,
        ReversalReasonRequired,
        ContributorNameRequired,
    };

    /// <summary>Error codes that conflict with the record's current state (HTTP 409).</summary>
    public static readonly string[] OrganisationConflictCodes =
    {
        OrganisationNotActive,
        OrganisationHasFinancialHistory,
        ContributionNotOpen,
        ContributionCancelled,
        ContributionHasFinancialHistory,
        InvalidContributionStatusChange,
        TransactionAlreadyReversed,
    };
}
