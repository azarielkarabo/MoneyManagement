using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Money.Management.Services.Organisations.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Money.Management.Services.Organisations
{
    // All services only ever see the signed-in user's own organisations; anything else is "not found".

    public interface IOrganisationAppService : IApplicationService
    {
        Task<OrganisationDto> GetAsync(Guid id);
        Task<PagedResultDto<OrganisationDto>> GetListAsync(GetOrganisationsInput input);

        /// <summary>Id/name pairs for pickers.</summary>
        Task<ListResultDto<OrganisationLookupDto>> GetLookupAsync();

        Task<OrganisationDto> CreateAsync(CreateOrganisationDto input);
        Task<OrganisationDto> UpdateAsync(Guid id, UpdateOrganisationDto input);

        /// <summary>Only for organisations without any payments or expenses; otherwise archive it (status).</summary>
        Task DeleteAsync(Guid id);
    }

    public interface IContributionAppService : IApplicationService
    {
        Task<ContributionDto> GetAsync(Guid id);
        Task<PagedResultDto<ContributionDto>> GetListAsync(GetContributionsInput input);
        Task<ContributionDto> CreateAsync(CreateContributionDto input);
        Task<ContributionDto> UpdateAsync(Guid id, UpdateContributionDto input);
        Task<ContributionDto> CloseAsync(Guid id);
        Task<ContributionDto> ReopenAsync(Guid id);
        Task<ContributionDto> CancelAsync(Guid id, CancelContributionDto input);

        /// <summary>Only for contributions without any payments or expenses; otherwise close or cancel it.</summary>
        Task DeleteAsync(Guid id);
    }

    public interface IContributionPaymentAppService : IApplicationService
    {
        Task<ContributionPaymentDto> GetAsync(Guid id);
        Task<PagedResultDto<ContributionPaymentDto>> GetListAsync(GetContributionPaymentsInput input);
        Task<ContributionPaymentDto> CreateAsync(CreateContributionPaymentDto input);
        Task<ContributionPaymentDto> UpdateAsync(Guid id, UpdateContributionPaymentDto input);

        /// <summary>Payments are never deleted: a reversed payment stays listed but is excluded from all totals.</summary>
        Task<ContributionPaymentDto> ReverseAsync(Guid id, ReverseTransactionDto input);

        Task<List<TransactionChangeDto>> GetChangeHistoryAsync(Guid id);

        /// <summary>Payments grouped per contributor (reversed excluded), each payment still kept individually.</summary>
        Task<ListResultDto<ContributorSummaryDto>> GetContributorSummariesAsync(GetContributorSummariesInput input);

        /// <summary>Fixes a contributor's name on all their payments in one contribution (e.g. merge a misspelling).</summary>
        Task<RenameContributorResultDto> RenameContributorAsync(RenameContributorDto input);
    }

    public interface IContributionExpenseAppService : IApplicationService
    {
        Task<ContributionExpenseDto> GetAsync(Guid id);
        Task<PagedResultDto<ContributionExpenseDto>> GetListAsync(GetContributionExpensesInput input);
        Task<ContributionExpenseDto> CreateAsync(CreateContributionExpenseDto input);
        Task<ContributionExpenseDto> UpdateAsync(Guid id, UpdateContributionExpenseDto input);
        Task<ContributionExpenseDto> ReverseAsync(Guid id, ReverseTransactionDto input);
        Task<List<TransactionChangeDto>> GetChangeHistoryAsync(Guid id);
    }

    public interface IOrganisationDashboardAppService : IApplicationService
    {
        Task<OrganisationOverviewDto> GetOverviewAsync();
        Task<OrganisationSummaryDto> GetOrganisationSummaryAsync(Guid organisationId);
    }

    public interface IOrganisationReportAppService : IApplicationService
    {
        Task<OrganisationReportDto> GetReportAsync(OrganisationReportInput input);

        /// <summary>The same report as a CSV, Excel (.xlsx) or PDF download.</summary>
        Task<IRemoteStreamContent> GetExportAsync(OrganisationReportExportInput input);
    }
}
