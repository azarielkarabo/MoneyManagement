using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Money.Management.Enums;
using Money.Management.Permissions;
using Money.Management.Services.Organisations.Dtos;

namespace Money.Management.Services.Organisations
{
    [Authorize(MoneyManagementPermissions.Organisations.Default)]
    public class OrganisationDashboardAppService : OrganisationAppServiceBase, IOrganisationDashboardAppService
    {
        private const int RecentPaymentCount = 10;
        private const int OpenContributionCount = 6;

        public async Task<OrganisationOverviewDto> GetOverviewAsync()
        {
            var userId = CurrentUserId;
            var organisations = (await OrganisationRepository.GetQueryableAsync()).Where(o => o.UserId == userId);
            var contributions = await ContributionManager.GetOwnedContributionsQueryAsync(userId);
            var totals = await ContributionManager.GetCombinedFinancialsAsync(contributions);

            var openContributions = await AsyncExecuter.ToListAsync(
                contributions
                    .Where(c => c.Status == ContributionStatus.Open)
                    .OrderBy(c => c.DueDate == null)
                    .ThenBy(c => c.DueDate)
                    .ThenByDescending(c => c.StartDate)
                    .Take(OpenContributionCount));

            var contributionIds = contributions.Select(c => c.Id);
            var recent = await AsyncExecuter.ToListAsync(
                (await PaymentRepository.GetQueryableAsync())
                    .Where(p => contributionIds.Contains(p.ContributionId) && !p.IsReversed)
                    .OrderByDescending(p => p.PaymentDate)
                    .ThenByDescending(p => p.CreationTime)
                    .Take(RecentPaymentCount));

            var recentContributionIds = recent.Select(p => p.ContributionId).Distinct().ToList();
            var recentContributions = await ContributionRepository.GetListAsync(c => recentContributionIds.Contains(c.Id));
            var recentOrganisationIds = recentContributions.Select(c => c.OrganisationId).Distinct().ToList();
            var recentOrganisations = await OrganisationRepository.GetListAsync(o => recentOrganisationIds.Contains(o.Id));

            return new OrganisationOverviewDto
            {
                OrganisationCount = await AsyncExecuter.CountAsync(organisations),
                ActiveOrganisationCount = await AsyncExecuter.CountAsync(organisations.Where(o => o.Status == OrganisationStatus.Active)),
                ContributionCount = await AsyncExecuter.CountAsync(contributions),
                OpenContributionCount = await AsyncExecuter.CountAsync(contributions.Where(c => c.Status == ContributionStatus.Open)),
                TotalCollected = totals.TotalCollected,
                TotalExpenses = totals.TotalExpenses,
                AvailableBalance = totals.EventBalance,
                PaymentCount = totals.PaymentCount,
                OpenContributions = await MapContributionsAsync(openContributions),
                RecentPayments = recent.Select(p =>
                {
                    var contribution = recentContributions.First(c => c.Id == p.ContributionId);
                    var organisation = recentOrganisations.First(o => o.Id == contribution.OrganisationId);
                    return new RecentContributionPaymentDto
                    {
                        Id = p.Id,
                        ContributionId = contribution.Id,
                        ContributionName = contribution.Name,
                        OrganisationId = organisation.Id,
                        OrganisationName = organisation.Name,
                        ContributorName = p.ContributorName,
                        Amount = p.Amount,
                        PaymentDate = p.PaymentDate,
                        PaymentMethod = p.PaymentMethod,
                    };
                }).ToList(),
            };
        }

        public async Task<OrganisationSummaryDto> GetOrganisationSummaryAsync(Guid organisationId)
        {
            var organisation = await ContributionManager.GetOwnedOrganisationAsync(organisationId, CurrentUserId);
            var contributions = await ContributionManager.GetOwnedContributionsQueryAsync(CurrentUserId, organisationId);
            var totals = await ContributionManager.GetCombinedFinancialsAsync(contributions);

            var statusCounts = await AsyncExecuter.ToListAsync(
                contributions.GroupBy(c => c.Status).Select(g => new { Status = g.Key, Count = g.Count() }));
            int CountOf(ContributionStatus status) => statusCounts.FirstOrDefault(s => s.Status == status)?.Count ?? 0;

            return new OrganisationSummaryDto
            {
                OrganisationId = organisation.Id,
                OrganisationName = organisation.Name,
                Status = organisation.Status,
                TotalContributions = statusCounts.Sum(s => s.Count),
                OpenContributions = CountOf(ContributionStatus.Open),
                ClosedContributions = CountOf(ContributionStatus.Closed),
                CancelledContributions = CountOf(ContributionStatus.Cancelled),
                TotalCollected = totals.TotalCollected,
                TotalExpenses = totals.TotalExpenses,
                AvailableBalance = totals.EventBalance,
                PaymentCount = totals.PaymentCount,
                ContributorCount = totals.ContributorCount,
            };
        }
    }
}
