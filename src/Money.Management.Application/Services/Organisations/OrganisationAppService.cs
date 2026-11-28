using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Money.Management.Entities;
using Money.Management.Enums;
using Money.Management.Permissions;
using Money.Management.Services.Organisations.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Uow;

namespace Money.Management.Services.Organisations
{
    [Authorize(MoneyManagementPermissions.Organisations.Default)]
    public class OrganisationAppService : OrganisationAppServiceBase, IOrganisationAppService
    {
        public async Task<OrganisationDto> GetAsync(Guid id)
        {
            var organisation = await ContributionManager.GetOwnedOrganisationAsync(id, CurrentUserId);
            return (await MapOrganisationsAsync(new List<Organisation> { organisation }))[0];
        }

        public async Task<PagedResultDto<OrganisationDto>> GetListAsync(GetOrganisationsInput input)
        {
            var userId = CurrentUserId;
            var organisations = (await OrganisationRepository.GetQueryableAsync()).Where(o => o.UserId == userId);

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                var filter = input.Filter.Trim();
                organisations = organisations.Where(o =>
                    o.Name.Contains(filter)
                    || (o.Description != null && o.Description.Contains(filter))
                    || (o.ContactNumber != null && o.ContactNumber.Contains(filter)));
            }

            if (input.Status.HasValue)
                organisations = organisations.Where(o => o.Status == input.Status.Value);

            var totalCount = await AsyncExecuter.CountAsync(organisations);

            // Calculated columns are part of the query so they can be sorted on server side.
            var contributions = await ContributionRepository.GetQueryableAsync();
            var payments = (await PaymentRepository.GetQueryableAsync()).Where(p => !p.IsReversed);
            var rows = organisations.Select(o => new
            {
                Organisation = o,
                ContributionCount = contributions.Count(c => c.OrganisationId == o.Id),
                TotalCollected = payments
                    .Where(p => contributions.Any(c => c.Id == p.ContributionId && c.OrganisationId == o.Id))
                    .Sum(p => (decimal?)p.Amount) ?? 0m,
            });

            var (field, descending) = ParseSorting(input.Sorting, "creationtime", true);
            var sorted = field switch
            {
                "name" => OrderBy(rows, r => r.Organisation.Name, descending),
                "status" => OrderBy(rows, r => r.Organisation.Status, descending),
                "contributioncount" => OrderBy(rows, r => r.ContributionCount, descending),
                "totalcollected" => OrderBy(rows, r => r.TotalCollected, descending),
                _ => OrderBy(rows, r => r.Organisation.CreationTime, descending),
            };

            var page = await AsyncExecuter.ToListAsync(
                sorted.ThenBy(r => r.Organisation.Id).Skip(input.SkipCount).Take(input.MaxResultCount).Select(r => r.Organisation));

            return new PagedResultDto<OrganisationDto>(totalCount, await MapOrganisationsAsync(page));
        }

        public async Task<ListResultDto<OrganisationLookupDto>> GetLookupAsync()
        {
            var userId = CurrentUserId;
            var organisations = await OrganisationRepository.GetListAsync(o => o.UserId == userId);

            return new ListResultDto<OrganisationLookupDto>(
                organisations
                    .OrderBy(o => o.Status == OrganisationStatus.Active ? 0 : 1)
                    .ThenBy(o => o.Name)
                    .Select(o => new OrganisationLookupDto { Id = o.Id, Name = o.Name, Status = o.Status })
                    .ToList());
        }

        [Authorize(MoneyManagementPermissions.Organisations.Create)]
        public async Task<OrganisationDto> CreateAsync(CreateOrganisationDto input)
        {
            var organisation = new Organisation(
                GuidGenerator.Create(), CurrentUserId, input.Name, input.Description, input.ContactNumber, input.Status);

            await OrganisationRepository.InsertAsync(organisation, autoSave: true);
            return (await MapOrganisationsAsync(new List<Organisation> { organisation }))[0];
        }

        [Authorize(MoneyManagementPermissions.Organisations.Edit)]
        public async Task<OrganisationDto> UpdateAsync(Guid id, UpdateOrganisationDto input)
        {
            var organisation = await ContributionManager.GetOwnedOrganisationAsync(id, CurrentUserId);
            ApplyConcurrencyStamp(organisation, input.ConcurrencyStamp);

            organisation.Update(input.Name, input.Description, input.ContactNumber);
            organisation.SetStatus(input.Status);

            await OrganisationRepository.UpdateAsync(organisation, autoSave: true);
            return (await MapOrganisationsAsync(new List<Organisation> { organisation }))[0];
        }

        [Authorize(MoneyManagementPermissions.Organisations.Delete)]
        [UnitOfWork(isTransactional: true)]
        public async Task DeleteAsync(Guid id)
        {
            var organisation = await ContributionManager.GetOwnedOrganisationAsync(id, CurrentUserId);
            await ContributionManager.DeleteOrganisationAsync(organisation);
        }

        private async Task<List<OrganisationDto>> MapOrganisationsAsync(List<Organisation> organisations)
        {
            if (organisations.Count == 0) return new List<OrganisationDto>();

            var organisationIds = organisations.Select(o => o.Id).ToList();
            var contributions = await ContributionRepository.GetListAsync(c => organisationIds.Contains(c.OrganisationId));
            var financials = await ContributionManager.GetFinancialsAsync(contributions);
            var withHistory = await GetContributionIdsWithHistoryAsync(contributions.Select(c => c.Id).ToList());

            return organisations.Select(o =>
            {
                var own = contributions.Where(c => c.OrganisationId == o.Id).ToList();
                var dto = ObjectMapper.Map<Organisation, OrganisationDto>(o);
                dto.ContributionCount = own.Count;
                dto.TotalCollected = own.Sum(c => financials[c.Id].TotalCollected);
                dto.TotalExpenses = own.Sum(c => financials[c.Id].TotalExpenses);
                dto.AvailableBalance = dto.TotalCollected - dto.TotalExpenses;
                dto.HasFinancialHistory = own.Any(c => withHistory.Contains(c.Id));
                return dto;
            }).ToList();
        }
    }
}
