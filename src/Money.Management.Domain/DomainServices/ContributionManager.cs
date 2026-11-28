using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Money.Management.Entities;
using Money.Management.Enums;
using Money.Management.Organisations;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Money.Management.DomainServices
{
    /// <summary>
    /// Rules that span Organisation, Contribution, ContributionPayment and ContributionExpense:
    /// ownership, relationships, duplicate-submission protection, delete restrictions and the
    /// financial totals (always calculated from the transaction rows, reversed rows excluded).
    /// </summary>
    public class ContributionManager : DomainService
    {
        private readonly IRepository<Organisation, Guid> _organisationRepository;
        private readonly IRepository<Contribution, Guid> _contributionRepository;
        private readonly IRepository<ContributionPayment, Guid> _paymentRepository;
        private readonly IRepository<ContributionExpense, Guid> _expenseRepository;

        public ContributionManager(
            IRepository<Organisation, Guid> organisationRepository,
            IRepository<Contribution, Guid> contributionRepository,
            IRepository<ContributionPayment, Guid> paymentRepository,
            IRepository<ContributionExpense, Guid> expenseRepository)
        {
            _organisationRepository = organisationRepository;
            _contributionRepository = contributionRepository;
            _paymentRepository = paymentRepository;
            _expenseRepository = expenseRepository;
        }

        // ── Ownership ──────────────────────────────────────────────────────────
        // Records of another user are reported as "not found" so their existence isn't revealed.

        public async Task<Organisation> GetOwnedOrganisationAsync(Guid organisationId, Guid userId)
        {
            var organisation = await _organisationRepository.FindAsync(organisationId);
            if (organisation == null || organisation.UserId != userId)
                throw new EntityNotFoundException(typeof(Organisation), organisationId);

            return organisation;
        }

        public async Task<(Contribution Contribution, Organisation Organisation)> GetOwnedContributionAsync(Guid contributionId, Guid userId)
        {
            var contribution = await _contributionRepository.FindAsync(contributionId)
                ?? throw new EntityNotFoundException(typeof(Contribution), contributionId);

            var organisation = await _organisationRepository.FindAsync(contribution.OrganisationId);
            if (organisation == null || organisation.UserId != userId)
                throw new EntityNotFoundException(typeof(Contribution), contributionId);

            return (contribution, organisation);
        }

        public async Task<(ContributionPayment Payment, Contribution Contribution, Organisation Organisation)> GetOwnedPaymentAsync(Guid paymentId, Guid userId)
        {
            var payment = await _paymentRepository.FindAsync(paymentId)
                ?? throw new EntityNotFoundException(typeof(ContributionPayment), paymentId);

            try
            {
                var (contribution, organisation) = await GetOwnedContributionAsync(payment.ContributionId, userId);
                return (payment, contribution, organisation);
            }
            catch (EntityNotFoundException)
            {
                throw new EntityNotFoundException(typeof(ContributionPayment), paymentId);
            }
        }

        public async Task<(ContributionExpense Expense, Contribution Contribution, Organisation Organisation)> GetOwnedExpenseAsync(Guid expenseId, Guid userId)
        {
            var expense = await _expenseRepository.FindAsync(expenseId)
                ?? throw new EntityNotFoundException(typeof(ContributionExpense), expenseId);

            try
            {
                var (contribution, organisation) = await GetOwnedContributionAsync(expense.ContributionId, userId);
                return (expense, contribution, organisation);
            }
            catch (EntityNotFoundException)
            {
                throw new EntityNotFoundException(typeof(ContributionExpense), expenseId);
            }
        }

        /// <summary>Contributions (not deleted) of the user's organisations, optionally one organisation only.</summary>
        public async Task<IQueryable<Contribution>> GetOwnedContributionsQueryAsync(Guid userId, Guid? organisationId = null)
        {
            var organisations = await _organisationRepository.GetQueryableAsync();
            var contributions = await _contributionRepository.GetQueryableAsync();

            var ownedOrganisationIds = organisations
                .Where(o => o.UserId == userId && (!organisationId.HasValue || o.Id == organisationId.Value))
                .Select(o => o.Id);

            return contributions.Where(c => ownedOrganisationIds.Contains(c.OrganisationId));
        }

        // ── Creating ───────────────────────────────────────────────────────────

        public Contribution CreateContribution(
            Organisation organisation,
            string name,
            string? description,
            decimal? expectedAmount,
            decimal? targetAmount,
            DateTime startDate,
            DateTime? dueDate)
        {
            organisation.EnsureCanAddContributions();

            return new Contribution(
                GuidGenerator.Create(), organisation.Id, name, description, expectedAmount, targetAmount, startDate, dueDate);
        }

        /// <summary>
        /// Records a payment. When <paramref name="clientRequestId"/> was already used for this contribution
        /// (a repeated click or retry), the existing payment is returned and nothing new is saved.
        /// </summary>
        public async Task<(ContributionPayment Payment, bool Created)> RecordPaymentAsync(
            Contribution contribution,
            string contributorName,
            decimal amount,
            DateTime paymentDate,
            ContributionPaymentMethod paymentMethod,
            string? referenceNumber,
            string? notes,
            Guid recordedById,
            Guid? clientRequestId)
        {
            if (clientRequestId.HasValue)
            {
                var existing = await _paymentRepository.FirstOrDefaultAsync(p =>
                    p.ContributionId == contribution.Id && p.ClientRequestId == clientRequestId.Value);
                if (existing != null) return (existing, false);
            }

            contribution.EnsureCanAcceptPayments();

            var payment = new ContributionPayment(
                GuidGenerator.Create(), contribution.Id, contributorName, amount, paymentDate, paymentMethod,
                referenceNumber, notes, recordedById, clientRequestId);

            await _paymentRepository.InsertAsync(payment, autoSave: true);
            return (payment, true);
        }

        /// <summary>Records an expense, with the same duplicate-submission protection as payments.</summary>
        public async Task<(ContributionExpense Expense, bool Created)> RecordExpenseAsync(
            Contribution contribution,
            string description,
            decimal amount,
            DateTime expenseDate,
            string? notes,
            Guid recordedById,
            Guid? clientRequestId)
        {
            if (clientRequestId.HasValue)
            {
                var existing = await _expenseRepository.FirstOrDefaultAsync(e =>
                    e.ContributionId == contribution.Id && e.ClientRequestId == clientRequestId.Value);
                if (existing != null) return (existing, false);
            }

            contribution.EnsureCanAcceptExpenses();

            var expense = new ContributionExpense(
                GuidGenerator.Create(), contribution.Id, description, amount, expenseDate, notes, recordedById, clientRequestId);

            await _expenseRepository.InsertAsync(expense, autoSave: true);
            return (expense, true);
        }

        // ── Correcting ─────────────────────────────────────────────────────────

        public void CorrectPayment(
            ContributionPayment payment,
            Contribution contribution,
            string contributorName,
            decimal amount,
            DateTime paymentDate,
            ContributionPaymentMethod paymentMethod,
            string? referenceNumber,
            string? notes)
        {
            contribution.EnsureCanAcceptPayments();
            payment.Correct(contributorName, amount, paymentDate, paymentMethod, referenceNumber, notes);
        }

        public void CorrectExpense(ContributionExpense expense, Contribution contribution, string description, decimal amount, DateTime expenseDate, string? notes)
        {
            contribution.EnsureCanAcceptExpenses();
            expense.Correct(description, amount, expenseDate, notes);
        }

        /// <summary>
        /// Renames every payment of one contributor in a contribution, e.g. to merge "Jon Smith" into "John Smith".
        /// Matches on the normalised name only. Returns the number of payments changed.
        /// </summary>
        public async Task<int> RenameContributorAsync(Contribution contribution, string currentName, string newName)
        {
            // Renaming is a correction, allowed on open and closed contributions but not cancelled ones.
            contribution.EnsureCanAcceptExpenses();

            var normalizedCurrent = ContributionRules.NormalizeContributorName(currentName);
            var payments = await _paymentRepository.GetListAsync(p =>
                p.ContributionId == contribution.Id && p.NormalizedContributorName == normalizedCurrent);

            if (payments.Count == 0)
            {
                throw new BusinessException(MoneyManagementDomainErrorCodes.ContributorNotFound, "No payments were found for that contributor.")
                    .WithData("ContributorName", currentName);
            }

            foreach (var payment in payments)
                payment.RenameContributor(newName);

            await _paymentRepository.UpdateManyAsync(payments, autoSave: true);
            return payments.Count;
        }

        // ── Deleting ───────────────────────────────────────────────────────────

        /// <summary>True when any payment or expense (reversed ones included) exists for the contribution.</summary>
        public async Task<bool> HasFinancialHistoryAsync(Guid contributionId) =>
            await _paymentRepository.AnyAsync(p => p.ContributionId == contributionId)
            || await _expenseRepository.AnyAsync(e => e.ContributionId == contributionId);

        public async Task<bool> OrganisationHasFinancialHistoryAsync(Guid organisationId)
        {
            var contributionIds = (await _contributionRepository.GetQueryableAsync())
                .Where(c => c.OrganisationId == organisationId)
                .Select(c => c.Id);

            var payments = await _paymentRepository.GetQueryableAsync();
            var expenses = await _expenseRepository.GetQueryableAsync();

            return await AsyncExecuter.AnyAsync(payments.Where(p => contributionIds.Contains(p.ContributionId)))
                || await AsyncExecuter.AnyAsync(expenses.Where(e => contributionIds.Contains(e.ContributionId)));
        }

        /// <summary>Deletes (soft) a contribution that has no money on record. Otherwise it must be cancelled.</summary>
        public async Task DeleteContributionAsync(Contribution contribution)
        {
            if (await HasFinancialHistoryAsync(contribution.Id))
            {
                throw new BusinessException(
                        MoneyManagementDomainErrorCodes.ContributionHasFinancialHistory,
                        "This contribution has payments or expenses on record, so it can't be deleted. Cancel or close it instead.")
                    .WithData("ContributionId", contribution.Id);
            }

            await _contributionRepository.DeleteAsync(contribution);
        }

        /// <summary>Deletes (soft) an organisation and its empty contributions. With money on record it must be archived.</summary>
        public async Task DeleteOrganisationAsync(Organisation organisation)
        {
            if (await OrganisationHasFinancialHistoryAsync(organisation.Id))
            {
                throw new BusinessException(
                        MoneyManagementDomainErrorCodes.OrganisationHasFinancialHistory,
                        "This organisation has payments or expenses on record, so it can't be deleted. Archive it instead.")
                    .WithData("OrganisationId", organisation.Id);
            }

            var contributions = await _contributionRepository.GetListAsync(c => c.OrganisationId == organisation.Id);
            await _contributionRepository.DeleteManyAsync(contributions);
            await _organisationRepository.DeleteAsync(organisation);
        }

        // ── Financial totals ───────────────────────────────────────────────────

        /// <summary>Per-contribution figures for the given contributions (missing ids get zeros).</summary>
        public async Task<Dictionary<Guid, ContributionFinancials>> GetFinancialsAsync(IReadOnlyCollection<Contribution> contributions)
        {
            var ids = contributions.Select(c => c.Id).ToList();
            var result = contributions.ToDictionary(c => c.Id, c => ContributionFinancials.Empty with { TargetAmount = c.TargetAmount });
            if (ids.Count == 0) return result;

            var payments = await _paymentRepository.GetQueryableAsync();
            var paymentTotals = await AsyncExecuter.ToListAsync(
                payments
                    .Where(p => ids.Contains(p.ContributionId) && !p.IsReversed)
                    .GroupBy(p => p.ContributionId)
                    .Select(g => new
                    {
                        ContributionId = g.Key,
                        Total = g.Sum(p => p.Amount),
                        Count = g.Count(),
                        Contributors = g.Select(p => p.NormalizedContributorName).Distinct().Count(),
                    }));

            var expenses = await _expenseRepository.GetQueryableAsync();
            var expenseTotals = await AsyncExecuter.ToListAsync(
                expenses
                    .Where(e => ids.Contains(e.ContributionId) && !e.IsReversed)
                    .GroupBy(e => e.ContributionId)
                    .Select(g => new { ContributionId = g.Key, Total = g.Sum(e => e.Amount) }));

            foreach (var p in paymentTotals)
            {
                result[p.ContributionId] = result[p.ContributionId] with
                {
                    TotalCollected = p.Total,
                    PaymentCount = p.Count,
                    ContributorCount = p.Contributors,
                };
            }

            foreach (var e in expenseTotals)
                result[e.ContributionId] = result[e.ContributionId] with { TotalExpenses = e.Total };

            return result;
        }

        public async Task<ContributionFinancials> GetFinancialsAsync(Contribution contribution) =>
            (await GetFinancialsAsync(new[] { contribution }))[contribution.Id];

        /// <summary>
        /// Combined figures across a set of contributions (an organisation, or all of a user's organisations).
        /// The contributor count is the number of distinct names across the set. No target is combined.
        /// </summary>
        public async Task<ContributionFinancials> GetCombinedFinancialsAsync(IQueryable<Contribution> contributions)
        {
            var ids = contributions.Select(c => c.Id);
            var payments = (await _paymentRepository.GetQueryableAsync()).Where(p => ids.Contains(p.ContributionId) && !p.IsReversed);
            var expenses = (await _expenseRepository.GetQueryableAsync()).Where(e => ids.Contains(e.ContributionId) && !e.IsReversed);

            var collected = await AsyncExecuter.SumAsync(payments, p => (decimal?)p.Amount) ?? 0m;
            var paymentCount = await AsyncExecuter.CountAsync(payments);
            var contributorCount = await AsyncExecuter.CountAsync(payments.Select(p => p.NormalizedContributorName).Distinct());
            var spent = await AsyncExecuter.SumAsync(expenses, e => (decimal?)e.Amount) ?? 0m;

            return new ContributionFinancials(null, collected, spent, paymentCount, contributorCount);
        }
    }
}
