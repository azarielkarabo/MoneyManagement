using Money.Management.CustomExceptions;
using Money.Management.Entities;
using Money.Management.Enums;
using Money.Management.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Guids;

namespace Money.Management.DomainServices
{
    public class CreditManager : DomainService
    {
        private readonly IRepository<Credit, Guid> _creditRepository;
        private readonly IRepository<Borrower, Guid> _borrowerRepository;
        private readonly ILocalEventBus _localEventBus;

        public CreditManager(
            IRepository<Credit, Guid> creditRepository,
            IRepository<Borrower, Guid> borrowerRepository,
            ILocalEventBus localEventBus)
        {
            _creditRepository = creditRepository;
            _borrowerRepository = borrowerRepository;
            _localEventBus = localEventBus;
        }

        public async Task<Credit> CreateAsync(
            Guid borrowerId,
            Guid lenderId,
            decimal principalAmount,
            decimal interestRate,
            int termMonths,
            DateTime dueDate,
            string purpose = null)
        {
            var borrower = await _borrowerRepository.GetAsync(borrowerId);

            // Validate dates
            var today = DateTime.UtcNow;
            if (dueDate <= today)
            {
                throw new InvalidMoneyDatesException();
            }

            // Validate principal amount
            if (principalAmount <= 0)
            {
                throw new InvalidPrincipalAmountException(principalAmount);
            }

            // Validate term months
            if (termMonths <= 0)
            {
                throw new InvalidOperationException("Term months must be greater than 0.");
            }

            // Validate interest rate
            if (interestRate < 0)
            {
                throw new InvalidOperationException("Interest rate cannot be negative.");
            }

            var credit = new Credit(
                GuidGenerator.Create(),
                borrowerId,
                lenderId,
                principalAmount,
                interestRate,
                termMonths,
                dueDate,
                purpose
            );

            // Publish event
            await _localEventBus.PublishAsync(new CreditCreatedEvent(credit));

            return credit;
        }

        /// <summary>
        /// A borrower can only have one open loan at a time; extra money goes on that loan as a top-up.
        /// Open means it still has a balance and was not paid off, rejected, cancelled or written off
        /// (the same rule as isOpenLoan on the frontend).
        /// </summary>
        public async Task EnsureNoOpenLoanAsync(Guid borrowerId)
        {
            var openLoan = await _creditRepository.FirstOrDefaultAsync(c =>
                c.BorrowerId == borrowerId &&
                c.OutstandingAmount > 0 &&
                c.Status != CreditStatus.PaidOff &&
                c.Status != CreditStatus.Rejected &&
                c.Status != CreditStatus.Cancelled &&
                c.Status != CreditStatus.WriteOff);

            if (openLoan != null)
            {
                throw new UserFriendlyException(
                        "This borrower already has a loan that is not closed. Top up that loan instead of creating a new one.",
                        MoneyManagementDomainErrorCodes.BorrowerHasOpenLoan)
                    .WithData("BorrowerId", borrowerId);
            }
        }

        public async Task RecordPaymentAsync(Guid creditId, decimal amount)
        {
            var credit = await _creditRepository.GetAsync(creditId);

            if (amount <= 0)
            {
                throw new InvalidPaymentAmountException(amount);
            }

            // More than the balance is fine: the loan is closed and AmountPaid keeps the full amount received.
            if (credit.OutstandingAmount <= 0)
            {
                throw new UserFriendlyException("This loan has nothing left to pay.");
            }

            if (credit.Status == CreditStatus.Suspended || credit.Status == CreditStatus.Rejected)
            {
                throw new InvalidOperationException($"Cannot record payment on a {credit.Status} credit.");
            }

            credit.RecordPayment(amount);
            await _creditRepository.UpdateAsync(credit);

            // Publish payment recorded event
            await _localEventBus.PublishAsync(new CreditPaymentRecordedEvent(credit, amount));
        }

        public async Task CheckAndUpdateOverdueMoneysAsync()
        {
            // Loans are no longer marked Overdue by date; move any that were back to Active.
            // Lateness is worked out from the expected payback date when rating borrowers.
            var updatedMoneys = await _creditRepository
                .GetListAsync(l => l.Status == CreditStatus.Overdue);

            foreach (var credit in updatedMoneys)
            {
                credit.CheckOverdueStatus();
            }

            if (updatedMoneys.Any())
            {
                await _creditRepository.UpdateManyAsync(updatedMoneys);
            }
        }

        public async Task<decimal> CalculateTotalOutstandingAsync(Guid borrowerId)
        {
            var credits = await _creditRepository.GetListAsync(l =>
                l.BorrowerId == borrowerId &&
                (l.Status == CreditStatus.Active || l.Status == CreditStatus.Overdue));

            return credits.Sum(l => l.OutstandingAmount);
        }

        public async Task<int> GetActiveMoneysCountAsync(Guid borrowerId)
        {
            return await _creditRepository.CountAsync(l =>
                l.BorrowerId == borrowerId &&
                (l.Status == CreditStatus.Active || l.Status == CreditStatus.Overdue));
        }

        public async Task<int> GetTotalMoneysCountAsync(Guid borrowerId)
        {
            return await _creditRepository.CountAsync(l =>
                l.BorrowerId == borrowerId &&
                l.Status != CreditStatus.Rejected);
        }

        public async Task<decimal> GetTotalBorrowedAsync(Guid borrowerId)
        {
            var credits = await _creditRepository.GetListAsync(l =>
                l.BorrowerId == borrowerId &&
                l.Status != CreditStatus.Rejected);

            return credits.Sum(l => l.TotalAmount);
        }
    }
}