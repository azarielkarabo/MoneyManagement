using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Money.Management.Entities;
using Money.Management.Permissions;
using Money.Management.Services.Organisations.Dtos;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Uow;

namespace Money.Management.Services.Organisations
{
    /// <summary>Money spent on an event. Corrected or reversed, never deleted.</summary>
    [Authorize(MoneyManagementPermissions.ContributionExpenses.Default)]
    public class ContributionExpenseAppService : OrganisationAppServiceBase, IContributionExpenseAppService
    {
        public async Task<ContributionExpenseDto> GetAsync(Guid id)
        {
            var (expense, _, _) = await ContributionManager.GetOwnedExpenseAsync(id, CurrentUserId);
            return (await MapAsync(new List<ContributionExpense> { expense }))[0];
        }

        public async Task<PagedResultDto<ContributionExpenseDto>> GetListAsync(GetContributionExpensesInput input)
        {
            await ContributionManager.GetOwnedContributionAsync(input.ContributionId, CurrentUserId);

            var expenses = (await ExpenseRepository.GetQueryableAsync()).Where(e => e.ContributionId == input.ContributionId);

            if (!input.IncludeReversed)
                expenses = expenses.Where(e => !e.IsReversed);

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                var filter = input.Filter.Trim();
                expenses = expenses.Where(e => e.Description.Contains(filter) || (e.Notes != null && e.Notes.Contains(filter)));
            }

            if (input.FromDate.HasValue)
            {
                var from = input.FromDate.Value.Date;
                expenses = expenses.Where(e => e.ExpenseDate >= from);
            }

            if (input.ToDate.HasValue)
            {
                var to = input.ToDate.Value.Date;
                expenses = expenses.Where(e => e.ExpenseDate <= to);
            }

            var totalCount = await AsyncExecuter.CountAsync(expenses);

            var (field, descending) = ParseSorting(input.Sorting, "expensedate", true);
            var sorted = field switch
            {
                "description" => OrderBy(expenses, e => e.Description, descending),
                "amount" => OrderBy(expenses, e => e.Amount, descending),
                _ => OrderBy(expenses, e => e.ExpenseDate, descending),
            };

            var page = await AsyncExecuter.ToListAsync(
                sorted.ThenByDescending(e => e.CreationTime).Skip(input.SkipCount).Take(input.MaxResultCount));

            return new PagedResultDto<ContributionExpenseDto>(totalCount, await MapAsync(page));
        }

        [Authorize(MoneyManagementPermissions.ContributionExpenses.Create)]
        [UnitOfWork(isTransactional: true)]
        public async Task<ContributionExpenseDto> CreateAsync(CreateContributionExpenseDto input)
        {
            var (contribution, _) = await ContributionManager.GetOwnedContributionAsync(input.ContributionId, CurrentUserId);

            var (expense, _) = await ContributionManager.RecordExpenseAsync(
                contribution, input.Description, input.Amount, input.ExpenseDate, input.Notes, CurrentUserId, input.ClientRequestId);

            return (await MapAsync(new List<ContributionExpense> { expense }))[0];
        }

        [Authorize(MoneyManagementPermissions.ContributionExpenses.Edit)]
        [UnitOfWork(isTransactional: true)]
        public async Task<ContributionExpenseDto> UpdateAsync(Guid id, UpdateContributionExpenseDto input)
        {
            var (expense, contribution, _) = await ContributionManager.GetOwnedExpenseAsync(id, CurrentUserId);
            ApplyConcurrencyStamp(expense, input.ConcurrencyStamp);

            ContributionManager.CorrectExpense(expense, contribution, input.Description, input.Amount, input.ExpenseDate, input.Notes);

            await ExpenseRepository.UpdateAsync(expense, autoSave: true);
            return (await MapAsync(new List<ContributionExpense> { expense }))[0];
        }

        [Authorize(MoneyManagementPermissions.ContributionExpenses.Reverse)]
        [UnitOfWork(isTransactional: true)]
        public async Task<ContributionExpenseDto> ReverseAsync(Guid id, ReverseTransactionDto input)
        {
            var (expense, _, _) = await ContributionManager.GetOwnedExpenseAsync(id, CurrentUserId);
            expense.Reverse(CurrentUserId, input.Reason, Clock.Now);

            await ExpenseRepository.UpdateAsync(expense, autoSave: true);
            return (await MapAsync(new List<ContributionExpense> { expense }))[0];
        }

        public async Task<List<TransactionChangeDto>> GetChangeHistoryAsync(Guid id)
        {
            await ContributionManager.GetOwnedExpenseAsync(id, CurrentUserId);
            return await GetEntityHistoryAsync<ContributionExpense>(id);
        }

        private async Task<List<ContributionExpenseDto>> MapAsync(List<ContributionExpense> expenses)
        {
            var names = await GetUserNamesAsync(expenses.Select(e => (Guid?)e.RecordedById).Concat(expenses.Select(e => e.ReversedById)));

            return expenses.Select(e =>
            {
                var dto = ObjectMapper.Map<ContributionExpense, ContributionExpenseDto>(e);
                dto.RecordedByName = names.GetValueOrDefault(e.RecordedById);
                dto.ReversedByName = e.ReversedById.HasValue ? names.GetValueOrDefault(e.ReversedById.Value) : null;
                return dto;
            }).ToList();
        }
    }
}
