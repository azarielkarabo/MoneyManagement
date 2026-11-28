namespace Money.Management.Permissions;
public static class MoneyManagementPermissions
{
    public const string GroupName = "MoneyManagement";

    public static class Borrowers
    {
        public const string Default = GroupName + ".Borrowers";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string ViewFinancials = Default + ".ViewFinancials";
    }

    public static class Credits
    {
        public const string Default = GroupName + ".credits";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string Approve = Default + ".Approve";
        public const string WriteOff = Default + ".WriteOff";
    }

    public static class Payments
    {
        public const string Default = GroupName + ".Payments";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string Approve = Default + ".Approve";
    }

    public static class Dashboard
    {
        public const string Default = GroupName + ".Dashboard";
        public const string ViewFinancials = Default + ".ViewFinancials";
    }

    public static class Reports
    {
        public const string Default = GroupName + ".Reports";
        public const string Generate = Default + ".Generate";
        public const string Export = Default + ".Export";
    }

    public static class Loans
    {
        public const string Default = GroupName + ".Loans";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string MakeRepayment = Default + ".MakeRepayment";
    }

    public static class Budgets
    {
        public const string Default = GroupName + ".Budgets";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string ManageItems = Default + ".ManageItems";
    }

    public static class Lenders
    {
        public const string Default = GroupName + ".Lenders";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class LenderApplications
    {
        public const string Default = GroupName + ".LenderApplications";
        public const string Approve = Default + ".Approve";
        public const string Reject = Default + ".Reject";
    }

    public static class Accounts
    {
        public const string Default = GroupName + ".Accounts";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string Transfer = Default + ".Transfer";
    }

    // ── Organisations / Societies (always scoped to the user's own organisations) ──

    public static class Organisations
    {
        public const string Default = GroupName + ".Organisations";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
    }

    public static class Contributions
    {
        public const string Default = GroupName + ".Contributions";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";

        /// <summary>Close, reopen and cancel.</summary>
        public const string ManageStatus = Default + ".ManageStatus";
    }

    public static class ContributionPayments
    {
        public const string Default = GroupName + ".ContributionPayments";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Reverse = Default + ".Reverse";
    }

    public static class ContributionExpenses
    {
        public const string Default = GroupName + ".ContributionExpenses";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Reverse = Default + ".Reverse";
    }

    public static class OrganisationReports
    {
        public const string Default = GroupName + ".OrganisationReports";
        public const string Export = Default + ".Export";
    }
}
