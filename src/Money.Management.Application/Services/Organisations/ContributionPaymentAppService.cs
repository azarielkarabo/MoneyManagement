using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Money.Management.Entities;
using Money.Management.Organisations;
using Money.Management.Permissions;
using Money.Management.Services.Organisations.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Uow;

namespace Money.Management.Services.Organisations
{
    /// <summary>
    /// The contributor payment register. Every payment is its own transaction; payments are corrected or
    /// reversed, never deleted. Each write runs in a database transaction (ABP unit of work).
    /// </summary>
    [Authorize(MoneyManagementPermissions.ContributionPayments.Default)]
    public class ContributionPaymentAppService : OrganisationAppServiceBase, IContributionPaymentAppService
    {
        public async Task<ContributionPaymentDto> GetAsync(Guid id)
        {
            var (payment, _, _) = await ContributionManager.GetOwnedPaymentAsync(id, CurrentUserId);
            return (await MapAsync(new List<ContributionPayment> { payment }))[0];
        }

        public async Task<PagedResultDto<ContributionPaymentDto>> GetListAsync(GetContributionPaymentsInput input)
        {
            await ContributionManager.GetOwnedContributionAsync(input.ContributionId, CurrentUserId);

            var payments = (await PaymentRepository.GetQueryableAsync()).Where(p => p.ContributionId == input.ContributionId);

            if (!input.IncludeReversed)
                payments = payments.Where(p => !p.IsReversed);

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                var filter = input.Filter.Trim();
                var normalizedFilter = filter.ToUpperInvariant();
                payments = payments.Where(p =>
                    p.NormalizedContributorName.Contains(normalizedFilter)
                    || (p.ReferenceNumber != null && p.ReferenceNumber.Contains(filter))
                    || (p.Notes != null && p.Notes.Contains(filter)));
            }

            if (input.FromDate.HasValue)
            {
                var from = input.FromDate.Value.Date;
                payments = payments.Where(p => p.PaymentDate >= from);
            }

            if (input.ToDate.HasValue)
            {
                var to = input.ToDate.Value.Date;
                payments = payments.Where(p => p.PaymentDate <= to);
            }

            if (input.PaymentMethod.HasValue)
                payments = payments.Where(p => p.PaymentMethod == input.PaymentMethod.Value);

            var totalCount = await AsyncExecuter.CountAsync(payments);

            var (field, descending) = ParseSorting(input.Sorting, "paymentdate", true);
            var sorted = field switch
            {
                "contributorname" => OrderBy(payments, p => p.ContributorName, descending),
                "amount" => OrderBy(payments, p => p.Amount, descending),
                "paymentmethod" => OrderBy(payments, p => p.PaymentMethod, descending),
                "referencenumber" => OrderBy(payments, p => p.ReferenceNumber, descending),
                _ => OrderBy(payments, p => p.PaymentDate, descending),
            };

            var page = await AsyncExecuter.ToListAsync(
                sorted.ThenByDescending(p => p.CreationTime).Skip(input.SkipCount).Take(input.MaxResultCount));

            return new PagedResultDto<ContributionPaymentDto>(totalCount, await MapAsync(page));
        }

        [Authorize(MoneyManagementPermissions.ContributionPayments.Create)]
        [UnitOfWork(isTransactional: true)]
        public async Task<ContributionPaymentDto> CreateAsync(CreateContributionPaymentDto input)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(input.ContributionId, CurrentUserId);

            var (payment, _) = await ContributionManager.RecordPaymentAsync(
                contribution,
                input.ContributorName,
                input.Amount,
                input.PaymentDate,
                input.PaymentMethod,
                input.ReferenceNumber,
                input.Notes,
                CurrentUserId,
                input.ClientRequestId);

            return (await MapAsync(new List<ContributionPayment> { payment }))[0];
        }

        [Authorize(MoneyManagementPermissions.ContributionPayments.Edit)]
        [UnitOfWork(isTransactional: true)]
        public async Task<ContributionPaymentDto> UpdateAsync(Guid id, UpdateContributionPaymentDto input)
        {
            var (payment, contribution, _) = await ContributionManager.GetOwnedPaymentAsync(id, CurrentUserId);
            ApplyConcurrencyStamp(payment, input.ConcurrencyStamp);

            ContributionManager.CorrectPayment(
                payment, contribution, input.ContributorName, input.Amount, input.PaymentDate,
                input.PaymentMethod, input.ReferenceNumber, input.Notes);

            await PaymentRepository.UpdateAsync(payment, autoSave: true);
            return (await MapAsync(new List<ContributionPayment> { payment }))[0];
        }

        [Authorize(MoneyManagementPermissions.ContributionPayments.Reverse)]
        [UnitOfWork(isTransactional: true)]
        public async Task<ContributionPaymentDto> ReverseAsync(Guid id, ReverseTransactionDto input)
        {
            var (payment, _, _) = await ContributionManager.GetOwnedPaymentAsync(id, CurrentUserId);
            payment.Reverse(CurrentUserId, input.Reason, Clock.Now);

            await PaymentRepository.UpdateAsync(payment, autoSave: true);
            return (await MapAsync(new List<ContributionPayment> { payment }))[0];
        }

        public async Task<List<TransactionChangeDto>> GetChangeHistoryAsync(Guid id)
        {
            await ContributionManager.GetOwnedPaymentAsync(id, CurrentUserId);
            return await GetEntityHistoryAsync<ContributionPayment>(id);
        }

        public async Task<ListResultDto<ContributorSummaryDto>> GetContributorSummariesAsync(GetContributorSummariesInput input)
        {
            await ContributionManager.GetOwnedContributionAsync(input.ContributionId, CurrentUserId);

            var payments = await PaymentRepository.GetListAsync(p => p.ContributionId == input.ContributionId && !p.IsReversed);

            var summaries = payments
                .GroupBy(p => p.NormalizedContributorName)
                .Select(g =>
                {
                    var newestFirst = g.OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.CreationTime).ToList();
                    return new ContributorSummaryDto
                    {
                        ContributorName = newestFirst[0].ContributorName,
                        NameVariants = g.Select(p => p.ContributorName).Distinct().OrderBy(n => n).ToList(),
                        TotalAmount = g.Sum(p => p.Amount),
                        PaymentCount = g.Count(),
                        FirstPaymentDate = g.Min(p => p.PaymentDate),
                        LastPaymentDate = g.Max(p => p.PaymentDate),
                    };
                });

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                var filter = input.Filter.Trim();
                summaries = summaries.Where(s => s.NameVariants.Any(n => n.Contains(filter, StringComparison.OrdinalIgnoreCase)));
            }

            return new ListResultDto<ContributorSummaryDto>(
                summaries.OrderByDescending(s => s.TotalAmount).ThenBy(s => s.ContributorName).ToList());
        }

        [Authorize(MoneyManagementPermissions.ContributionPayments.Edit)]
        [UnitOfWork(isTransactional: true)]
        public async Task<RenameContributorResultDto> RenameContributorAsync(RenameContributorDto input)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(input.ContributionId, CurrentUserId);
            var count = await ContributionManager.RenameContributorAsync(contribution, input.CurrentName, input.NewName);
            return new RenameContributorResultDto { UpdatedPaymentCount = count };
        }

        private async Task<List<ContributionPaymentDto>> MapAsync(List<ContributionPayment> payments)
        {
            var names = await GetUserNamesAsync(payments.Select(p => (Guid?)p.RecordedById).Concat(payments.Select(p => p.ReversedById)));

            return payments.Select(p =>
            {
                var dto = ObjectMapper.Map<ContributionPayment, ContributionPaymentDto>(p);
                dto.RecordedByName = names.GetValueOrDefault(p.RecordedById);
                dto.ReversedByName = p.ReversedById.HasValue ? names.GetValueOrDefault(p.ReversedById.Value) : null;
                return dto;
            }).ToList();
        }
    }
}
