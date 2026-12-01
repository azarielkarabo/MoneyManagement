using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Money.Management.Entities;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.Uow;

namespace Money.Management.LiveUpdates;

/// <summary>
/// Turns entity changes into a single "DataChanged" push per unit of work, sent only after the
/// transaction commits, so a client that refetches on the signal always reads the new data.
/// The message carries entity type names only (no ids or amounts); each client refetches through
/// the normal, permission-scoped endpoints.
/// </summary>
public class LiveUpdatePublisher :
    ITransientDependency,
    ILocalEventHandler<EntityChangedEventData<Loan>>,
    ILocalEventHandler<EntityChangedEventData<LoanRepayment>>,
    ILocalEventHandler<EntityChangedEventData<LoanRequest>>,
    ILocalEventHandler<EntityChangedEventData<Credit>>,
    ILocalEventHandler<EntityChangedEventData<CreditReminder>>,
    ILocalEventHandler<EntityChangedEventData<Payment>>,
    ILocalEventHandler<EntityChangedEventData<Borrower>>,
    ILocalEventHandler<EntityChangedEventData<BorrowerApplication>>,
    ILocalEventHandler<EntityChangedEventData<Lender>>,
    ILocalEventHandler<EntityChangedEventData<LenderApplication>>,
    ILocalEventHandler<EntityChangedEventData<CapitalTransaction>>,
    ILocalEventHandler<EntityChangedEventData<Budget>>,
    ILocalEventHandler<EntityChangedEventData<BudgetItem>>,
    ILocalEventHandler<EntityChangedEventData<ExpenseEntry>>,
    ILocalEventHandler<EntityChangedEventData<FinancialAccount>>,
    ILocalEventHandler<EntityChangedEventData<AccountTransfer>>,
    ILocalEventHandler<EntityChangedEventData<Organisation>>,
    ILocalEventHandler<EntityChangedEventData<Contribution>>,
    // Abstract base: ABP raises the event for the base type too, so this covers every transaction subtype.
    ILocalEventHandler<EntityChangedEventData<ContributionTransaction>>
{
    /// <summary>Entity names collected per open unit of work (keyed by UoW id; child UoWs share the parent's id).</summary>
    private static readonly ConcurrentDictionary<Guid, HashSet<string>> Pending = new();

    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IHubContext<LiveUpdatesHub> _hubContext;
    private readonly ILogger<LiveUpdatePublisher> _logger;

    public LiveUpdatePublisher(
        IUnitOfWorkManager unitOfWorkManager,
        IHubContext<LiveUpdatesHub> hubContext,
        ILogger<LiveUpdatePublisher> logger)
    {
        _unitOfWorkManager = unitOfWorkManager;
        _hubContext = hubContext;
        _logger = logger;
    }

    public Task HandleEventAsync(EntityChangedEventData<Loan> e) => QueueAsync(nameof(Loan));
    public Task HandleEventAsync(EntityChangedEventData<LoanRepayment> e) => QueueAsync(nameof(LoanRepayment));
    public Task HandleEventAsync(EntityChangedEventData<LoanRequest> e) => QueueAsync(nameof(LoanRequest));
    public Task HandleEventAsync(EntityChangedEventData<Credit> e) => QueueAsync(nameof(Credit));
    public Task HandleEventAsync(EntityChangedEventData<CreditReminder> e) => QueueAsync(nameof(CreditReminder));
    public Task HandleEventAsync(EntityChangedEventData<Payment> e) => QueueAsync(nameof(Payment));
    public Task HandleEventAsync(EntityChangedEventData<Borrower> e) => QueueAsync(nameof(Borrower));
    public Task HandleEventAsync(EntityChangedEventData<BorrowerApplication> e) => QueueAsync(nameof(BorrowerApplication));
    public Task HandleEventAsync(EntityChangedEventData<Lender> e) => QueueAsync(nameof(Lender));
    public Task HandleEventAsync(EntityChangedEventData<LenderApplication> e) => QueueAsync(nameof(LenderApplication));
    public Task HandleEventAsync(EntityChangedEventData<CapitalTransaction> e) => QueueAsync(nameof(CapitalTransaction));
    public Task HandleEventAsync(EntityChangedEventData<Budget> e) => QueueAsync(nameof(Budget));
    public Task HandleEventAsync(EntityChangedEventData<BudgetItem> e) => QueueAsync(nameof(BudgetItem));
    public Task HandleEventAsync(EntityChangedEventData<ExpenseEntry> e) => QueueAsync(nameof(ExpenseEntry));
    public Task HandleEventAsync(EntityChangedEventData<FinancialAccount> e) => QueueAsync(nameof(FinancialAccount));
    public Task HandleEventAsync(EntityChangedEventData<AccountTransfer> e) => QueueAsync(nameof(AccountTransfer));
    public Task HandleEventAsync(EntityChangedEventData<Organisation> e) => QueueAsync(nameof(Organisation));
    public Task HandleEventAsync(EntityChangedEventData<Contribution> e) => QueueAsync(nameof(Contribution));
    public Task HandleEventAsync(EntityChangedEventData<ContributionTransaction> e) => QueueAsync(nameof(ContributionTransaction));

    private Task QueueAsync(string entity)
    {
        var uow = _unitOfWorkManager.Current;
        if (uow == null)
        {
            return SendAsync(new[] { entity });
        }

        var isFirst = false;
        var set = Pending.GetOrAdd(uow.Id, _ =>
        {
            isFirst = true;
            return new HashSet<string>();
        });
        lock (set)
        {
            set.Add(entity);
        }

        if (isFirst)
        {
            uow.OnCompleted(() =>
            {
                if (!Pending.TryRemove(uow.Id, out var entities))
                {
                    return Task.CompletedTask;
                }
                string[] names;
                lock (entities)
                {
                    names = entities.ToArray();
                }
                return SendAsync(names);
            });
            // Rolled back or failed: nothing committed, so drop the batch without sending.
            uow.Disposed += (_, _) => Pending.TryRemove(uow.Id, out _);
        }

        return Task.CompletedTask;
    }

    private async Task SendAsync(string[] entities)
    {
        try
        {
            await _hubContext.Clients.All.SendAsync(
                LiveUpdatesHub.DataChangedMethod,
                new { entities, changedAt = DateTime.UtcNow });
        }
        catch (Exception ex)
        {
            // A missed push only means a client refreshes later; it must never fail the request.
            _logger.LogWarning(ex, "Failed to push live update for {Entities}", string.Join(",", entities));
        }
    }
}
