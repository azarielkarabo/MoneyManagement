using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Money.Management.Permissions;
using Money.Management.Services.Organisations.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Uow;

namespace Money.Management.Services.Organisations
{
    [Authorize(MoneyManagementPermissions.Contributions.Default)]
    public class ContributionAppService : OrganisationAppServiceBase, IContributionAppService
    {
        public async Task<ContributionDto> GetAsync(Guid id)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(id, CurrentUserId);
            return await MapContributionAsync(contribution);
        }

        public async Task<PagedResultDto<ContributionDto>> GetListAsync(GetContributionsInput input)
        {
            var contributions = await ContributionManager.GetOwnedContributionsQueryAsync(CurrentUserId, input.OrganisationId);

            if (input.Status.HasValue)
                contributions = contributions.Where(c => c.Status == input.Status.Value);

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                var filter = input.Filter.Trim();
                contributions = contributions.Where(c =>
                    c.Name.Contains(filter) || (c.Description != null && c.Description.Contains(filter)));
            }

            if (input.FromDate.HasValue)
            {
                var from = input.FromDate.Value.Date;
                contributions = contributions.Where(c => c.StartDate >= from);
            }

            if (input.ToDate.HasValue)
            {
                var to = input.ToDate.Value.Date;
                contributions = contributions.Where(c => c.StartDate <= to);
            }

            var totalCount = await AsyncExecuter.CountAsync(contributions);

            var organisations = await OrganisationRepository.GetQueryableAsync();
            var payments = (await PaymentRepository.GetQueryableAsync()).Where(p => !p.IsReversed);
            var rows = contributions.Select(c => new
            {
                Contribution = c,
                OrganisationName = organisations.Where(o => o.Id == c.OrganisationId).Select(o => o.Name).FirstOrDefault(),
                TotalCollected = payments.Where(p => p.ContributionId == c.Id).Sum(p => (decimal?)p.Amount) ?? 0m,
            });

            var (field, descending) = ParseSorting(input.Sorting, "startdate", true);
            var sorted = field switch
            {
                "name" => OrderBy(rows, r => r.Contribution.Name, descending),
                "organisationname" => OrderBy(rows, r => r.OrganisationName, descending),
                "status" => OrderBy(rows, r => r.Contribution.Status, descending),
                "targetamount" => OrderBy(rows, r => r.Contribution.TargetAmount, descending),
                "duedate" => OrderBy(rows, r => r.Contribution.DueDate, descending),
                "totalcollected" => OrderBy(rows, r => r.TotalCollected, descending),
                "creationtime" => OrderBy(rows, r => r.Contribution.CreationTime, descending),
                _ => OrderBy(rows, r => r.Contribution.StartDate, descending),
            };

            var page = await AsyncExecuter.ToListAsync(
                sorted.ThenBy(r => r.Contribution.Id).Skip(input.SkipCount).Take(input.MaxResultCount).Select(r => r.Contribution));

            return new PagedResultDto<ContributionDto>(totalCount, await MapContributionsAsync(page));
        }

        [Authorize(MoneyManagementPermissions.Contributions.Create)]
        public async Task<ContributionDto> CreateAsync(CreateContributionDto input)
        {
            var organisation = await ContributionManager.GetOwnedOrganisationAsync(input.OrganisationId, CurrentUserId);

            var contribution = ContributionManager.CreateContribution(
                organisation, input.Name, input.Description, input.ExpectedAmount, input.TargetAmount, input.StartDate, input.DueDate);

            await ContributionRepository.InsertAsync(contribution, autoSave: true);
            return await MapContributionAsync(contribution);
        }

        [Authorize(MoneyManagementPermissions.Contributions.Edit)]
        public async Task<ContributionDto> UpdateAsync(Guid id, UpdateContributionDto input)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(id, CurrentUserId);
            ApplyConcurrencyStamp(contribution, input.ConcurrencyStamp);

            contribution.Update(input.Name, input.Description, input.ExpectedAmount, input.TargetAmount, input.StartDate, input.DueDate);

            await ContributionRepository.UpdateAsync(contribution, autoSave: true);
            return await MapContributionAsync(contribution);
        }

        [Authorize(MoneyManagementPermissions.Contributions.ManageStatus)]
        public async Task<ContributionDto> CloseAsync(Guid id)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(id, CurrentUserId);
            contribution.Close(Clock.Now);

            await ContributionRepository.UpdateAsync(contribution, autoSave: true);
            return await MapContributionAsync(contribution);
        }

        [Authorize(MoneyManagementPermissions.Contributions.ManageStatus)]
        public async Task<ContributionDto> ReopenAsync(Guid id)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(id, CurrentUserId);
            contribution.Reopen();

            await ContributionRepository.UpdateAsync(contribution, autoSave: true);
            return await MapContributionAsync(contribution);
        }

        [Authorize(MoneyManagementPermissions.Contributions.ManageStatus)]
        public async Task<ContributionDto> CancelAsync(Guid id, CancelContributionDto input)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(id, CurrentUserId);
            contribution.Cancel(input.Reason, Clock.Now);

            await ContributionRepository.UpdateAsync(contribution, autoSave: true);
            return await MapContributionAsync(contribution);
        }

        [Authorize(MoneyManagementPermissions.Contributions.Delete)]
        [UnitOfWork(isTransactional: true)]
        public async Task DeleteAsync(Guid id)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(id, CurrentUserId);
            await ContributionManager.DeleteContributionAsync(contribution);
        }
    }
}
