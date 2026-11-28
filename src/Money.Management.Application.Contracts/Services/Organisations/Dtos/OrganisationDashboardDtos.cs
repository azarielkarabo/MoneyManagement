using System;
using System.Collections.Generic;
using Money.Management.Enums;

namespace Money.Management.Services.Organisations.Dtos
{
    /// <summary>Across all of the signed-in user's organisations.</summary>
    public class OrganisationOverviewDto
    {
        public int OrganisationCount { get; set; }
        public int ActiveOrganisationCount { get; set; }
        public int ContributionCount { get; set; }
        public int OpenContributionCount { get; set; }
        public decimal TotalCollected { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal AvailableBalance { get; set; }
        public int PaymentCount { get; set; }

        /// <summary>Open contributions, soonest due first.</summary>
        public List<ContributionDto> OpenContributions { get; set; } = new();
        public List<RecentContributionPaymentDto> RecentPayments { get; set; } = new();
    }

    public class OrganisationSummaryDto
    {
        public Guid OrganisationId { get; set; }
        public string OrganisationName { get; set; } = null!;
        public OrganisationStatus Status { get; set; }

        public int TotalContributions { get; set; }
        public int OpenContributions { get; set; }
        public int ClosedContributions { get; set; }
        public int CancelledContributions { get; set; }

        public decimal TotalCollected { get; set; }
        public decimal TotalExpenses { get; set; }

        /// <summary>Collected - Expenses across all the organisation's contributions.</summary>
        public decimal AvailableBalance { get; set; }

        public int PaymentCount { get; set; }

        /// <summary>Distinct contributor names across the organisation.</summary>
        public int ContributorCount { get; set; }
    }

    public class RecentContributionPaymentDto
    {
        public Guid Id { get; set; }
        public Guid ContributionId { get; set; }
        public string ContributionName { get; set; } = null!;
        public Guid OrganisationId { get; set; }
        public string OrganisationName { get; set; } = null!;
        public string ContributorName { get; set; } = null!;
        public decimal Amount { get; set; }
        public DateTime PaymentDate { get; set; }
        public ContributionPaymentMethod PaymentMethod { get; set; }
    }
}
