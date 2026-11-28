using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Money.Management.DomainServices;
using Money.Management.Entities;
using Money.Management.Organisations;
using Money.Management.Services.Organisations.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.AuditLogging;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Money.Management.Services.Organisations
{
    /// <summary>Shared plumbing for the Organisations/Contributions app services.</summary>
    public abstract class OrganisationAppServiceBase : ApplicationService
    {
        // Change-history fields that are bookkeeping, not business data.
        private static readonly HashSet<string> HiddenHistoryProperties = new()
        {
            "ConcurrencyStamp", "ExtraProperties", "LastModificationTime", "LastModifierId",
            "NormalizedContributorName", "ClientRequestId",
        };

        protected ContributionManager ContributionManager => LazyServiceProvider.LazyGetRequiredService<ContributionManager>();
        protected IRepository<Organisation, Guid> OrganisationRepository => LazyServiceProvider.LazyGetRequiredService<IRepository<Organisation, Guid>>();
        protected IRepository<Contribution, Guid> ContributionRepository => LazyServiceProvider.LazyGetRequiredService<IRepository<Contribution, Guid>>();
        protected IRepository<ContributionPayment, Guid> PaymentRepository => LazyServiceProvider.LazyGetRequiredService<IRepository<ContributionPayment, Guid>>();
        protected IRepository<ContributionExpense, Guid> ExpenseRepository => LazyServiceProvider.LazyGetRequiredService<IRepository<ContributionExpense, Guid>>();
        protected IIdentityUserRepository UserRepository => LazyServiceProvider.LazyGetRequiredService<IIdentityUserRepository>();
        protected IAuditLogRepository AuditLogRepository => LazyServiceProvider.LazyGetRequiredService<IAuditLogRepository>();

        protected Guid CurrentUserId =>
            CurrentUser.Id ?? throw new AbpAuthorizationException("You must be signed in.");

        /// <summary>Display names (full name, else user name) for the given user ids.</summary>
        protected async Task<Dictionary<Guid, string>> GetUserNamesAsync(IEnumerable<Guid?> userIds)
        {
            var ids = userIds.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
            if (ids.Count == 0) return new Dictionary<Guid, string>();

            var users = await UserRepository.GetListByIdsAsync(ids);
            return users.ToDictionary(
                u => u.Id,
                u => string.Join(" ", new[] { u.Name, u.Surname }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } full
                    ? full
                    : u.UserName);
        }

        protected ContributionFinancialsDto MapFinancials(ContributionFinancials financials) => new()
        {
            TargetAmount = financials.TargetAmount,
            TotalCollected = financials.TotalCollected,
            TotalExpenses = financials.TotalExpenses,
            RemainingTarget = financials.RemainingTarget,
            EventBalance = financials.EventBalance,
            CollectionProgress = financials.CollectionProgress,
            ContributorCount = financials.ContributorCount,
            PaymentCount = financials.PaymentCount,
        };

        /// <summary>Maps contributions with their organisation name, calculated figures and history flag.</summary>
        protected async Task<List<ContributionDto>> MapContributionsAsync(IReadOnlyCollection<Contribution> contributions)
        {
            if (contributions.Count == 0) return new List<ContributionDto>();

            var ids = contributions.Select(c => c.Id).ToList();
            var organisationIds = contributions.Select(c => c.OrganisationId).Distinct().ToList();

            var financials = await ContributionManager.GetFinancialsAsync(contributions);
            var organisationNames = (await OrganisationRepository.GetListAsync(o => organisationIds.Contains(o.Id)))
                .ToDictionary(o => o.Id, o => o.Name);
            var withHistory = await GetContributionIdsWithHistoryAsync(ids);

            return contributions.Select(c =>
            {
                var dto = ObjectMapper.Map<Contribution, ContributionDto>(c);
                dto.OrganisationName = organisationNames.GetValueOrDefault(c.OrganisationId, string.Empty);
                dto.Financials = MapFinancials(financials[c.Id]);
                dto.HasFinancialHistory = withHistory.Contains(c.Id);
                return dto;
            }).ToList();
        }

        protected async Task<ContributionDto> MapContributionAsync(Contribution contribution) =>
            (await MapContributionsAsync(new[] { contribution }))[0];

        /// <summary>Ids of the given contributions that have any payment or expense (reversed included).</summary>
        protected async Task<HashSet<Guid>> GetContributionIdsWithHistoryAsync(List<Guid> contributionIds)
        {
            var payments = await PaymentRepository.GetQueryableAsync();
            var expenses = await ExpenseRepository.GetQueryableAsync();

            var fromPayments = await AsyncExecuter.ToListAsync(
                payments.Where(p => contributionIds.Contains(p.ContributionId)).Select(p => p.ContributionId).Distinct());
            var fromExpenses = await AsyncExecuter.ToListAsync(
                expenses.Where(e => contributionIds.Contains(e.ContributionId)).Select(e => e.ContributionId).Distinct());

            return fromPayments.Concat(fromExpenses).ToHashSet();
        }

        /// <summary>Who changed what on a payment or expense, newest first, from ABP's entity change history.</summary>
        protected async Task<List<TransactionChangeDto>> GetEntityHistoryAsync<TEntity>(Guid id)
        {
            var changes = await AuditLogRepository.GetEntityChangesWithUsernameAsync(id.ToString(), typeof(TEntity).FullName!);

            return changes
                .OrderByDescending(c => c.EntityChange.ChangeTime)
                .Select(c => new TransactionChangeDto
                {
                    ChangeTime = c.EntityChange.ChangeTime,
                    ChangeType = c.EntityChange.ChangeType.ToString(),
                    UserName = c.UserName,
                    PropertyChanges = c.EntityChange.PropertyChanges
                        .Where(p => !HiddenHistoryProperties.Contains(p.PropertyName))
                        .Select(p => new TransactionPropertyChangeDto
                        {
                            PropertyName = p.PropertyName,
                            OriginalValue = Unquote(p.OriginalValue),
                            NewValue = Unquote(p.NewValue),
                        })
                        .ToList(),
                })
                .Where(c => c.PropertyChanges.Count > 0 || c.ChangeType != "Updated")
                .ToList();
        }

        // Entity history stores values JSON-encoded ("\"John\""); show them plain.
        private static string? Unquote(string? value) =>
            value is { Length: >= 2 } && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;

        /// <summary>Splits ABP's "field desc" sorting into the field name (lower case) and direction.</summary>
        protected static (string Field, bool Descending) ParseSorting(string? sorting, string defaultField, bool defaultDescending)
        {
            if (string.IsNullOrWhiteSpace(sorting)) return (defaultField, defaultDescending);

            var parts = sorting.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var descending = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
            return (parts[0].ToLowerInvariant(), descending);
        }

        protected static IOrderedQueryable<T> OrderBy<T, TKey>(IQueryable<T> query, System.Linq.Expressions.Expression<Func<T, TKey>> key, bool descending) =>
            descending ? query.OrderByDescending(key) : query.OrderBy(key);

        /// <summary>
        /// Uses the stamp the client edited against, so saving over someone else's newer change fails
        /// with a concurrency error (HTTP 409) instead of silently overwriting it.
        /// </summary>
        protected static void ApplyConcurrencyStamp(IHasConcurrencyStamp entity, string? concurrencyStamp)
        {
            if (!string.IsNullOrEmpty(concurrencyStamp))
                entity.ConcurrencyStamp = concurrencyStamp;
        }
    }
}
