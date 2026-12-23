using Money.Management.CustomExceptions;
using Money.Management.DomainServices;
using Money.Management.Entities;
using Money.Management.Enums;
using Money.Management.Permissions;
using Money.Management.Services.Payments;
using Money.Management.Services.Payments.Dtos;
using Microsoft.AspNetCore.Authorization;
using System;
using Volo.Abp;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Users;

namespace Money.Management.Services
{
    public class PaymentAppService : ApplicationService, IPaymentAppService
    {
        private readonly IRepository<Payment, Guid> _paymentRepository;
        private readonly IRepository<Credit, Guid> _creditRepository;
        private readonly IRepository<Borrower, Guid> _borrowerRepository;
        private readonly IRepository<CreditTopUp, Guid> _topUpRepository;
        private readonly CreditManager _creditManager;
        private readonly BorrowerManager _borrowerManager;
        private readonly LenderManager _lenderManager;
        private readonly ICurrentUser _currentUser;

        public PaymentAppService(
            IRepository<Payment, Guid> paymentRepository,
            IRepository<Credit, Guid> creditRepository,
            IRepository<Borrower, Guid> borrowerRepository,
            IRepository<CreditTopUp, Guid> topUpRepository,
            CreditManager creditManager,
            BorrowerManager borrowerManager,
            LenderManager lenderManager,
            ICurrentUser currentUser)
        {
            _paymentRepository = paymentRepository;
            _creditRepository = creditRepository;
            _borrowerRepository = borrowerRepository;
            _topUpRepository = topUpRepository;
            _creditManager = creditManager;
            _borrowerManager = borrowerManager;
            _lenderManager = lenderManager;
            _currentUser = currentUser;
        }

        private async Task<Guid> GetCurrentLenderIdAsync()
        {
            var lender = await _lenderManager.GetCurrentLenderAsync();
            return lender.Id;
        }


        // Admins see everything (null = no lender filter); lenders only see their own data.
        private async Task<Guid?> GetLenderScopeAsync()
        {
            if (CurrentUser.IsInRole("admin"))
            {
                return null;
            }
            return (await _lenderManager.GetCurrentLenderAsync()).Id;
        }

        [Authorize(MoneyManagementPermissions.Payments.Default)]
        public async Task<PaymentDto> GetAsync(Guid id)
        {
            var payment = await _paymentRepository.GetAsync(id);
            return ObjectMapper.Map<Payment, PaymentDto>(payment);
        }

        [Authorize(MoneyManagementPermissions.Payments.Default)]
        public async Task<PagedResultDto<PaymentDto>> GetListAsync(GetPaymentsInput input)
        {
            var lenderId = await GetLenderScopeAsync();
            var queryable = await _paymentRepository.GetQueryableAsync();

            // Get credits for this lender to filter payments
            var lenderCreditIds = (await _creditRepository.GetListAsync(c => (lenderId == null || c.LenderId == lenderId)))
                .Select(c => c.Id)
                .ToList();

            queryable = queryable.Where(p => lenderCreditIds.Contains(p.CreditId));

            // Apply filtering
            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                queryable = queryable.Where(p =>
                    (p.Description != null && p.Description.Contains(input.Filter)));
            }

            if (input.BorrowerId.HasValue)
            {
                queryable = queryable.Where(p => p.BorrowerId == input.BorrowerId.Value);
            }

            if (input.CreditId.HasValue)
            {
                queryable = queryable.Where(p => p.CreditId == input.CreditId.Value);
            }

            if (input.Method.HasValue)
            {
                queryable = queryable.Where(p => p.Method == input.Method.Value);
            }

            if (input.FromDate.HasValue)
            {
                queryable = queryable.Where(p => p.PaymentDate >= input.FromDate.Value);
            }

            if (input.ToDate.HasValue)
            {
                queryable = queryable.Where(p => p.PaymentDate <= input.ToDate.Value);
            }

            var totalCount = await AsyncExecuter.CountAsync(queryable);

            queryable = queryable
                .OrderByDescending(p => p.PaymentDate)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount);

            var payments = await AsyncExecuter.ToListAsync(queryable);
            var dtos = ObjectMapper.Map<List<Payment>, List<PaymentDto>>(payments);

            return new PagedResultDto<PaymentDto>(totalCount, dtos);
        }

        [Authorize(MoneyManagementPermissions.Payments.Create)]
        public async Task<PaymentDto> CreateAsync(CreatePaymentDto input)
        {
            EnsureNotAdmin();
            var lenderId = await GetLenderScopeAsync();
            var credit = await _creditRepository.GetAsync(input.CreditId);

            // Verify credit belongs to current lender
            if (lenderId != null && credit.LenderId != lenderId)
            {
                throw new UnauthorizedAccessException("You do not have permission to record payment for this credit.");
            }

            // Paying more than is owed is allowed (it closes the loan), but something must be owed.
            if (credit.OutstandingAmount <= 0)
            {
                throw new UserFriendlyException("This loan has nothing left to pay.");
            }

            // Validate payment amount is positive
            if (input.Amount <= 0)
            {
                throw new InvalidPaymentAmountException(input.Amount);
            }

            // Cannot make payment on suspended or rejected credit
            if (credit.Status == CreditStatus.Suspended || credit.Status == CreditStatus.Rejected)
            {
                throw new InvalidOperationException($"Cannot record payment on a {credit.Status} credit.");
            }

            // A payment may be for one part of the loan (the original amount or a top-up).
            // What is left on that part, or on the whole loan, decides any interest on the remainder.
            var remainingAfter = Math.Max(0, credit.OutstandingAmount - input.Amount);
            if (input.PortionId.HasValue)
            {
                var portions = CreditPortionCalculator.Calculate(
                    credit,
                    await _topUpRepository.GetListAsync(t => t.CreditId == credit.Id),
                    await _paymentRepository.GetListAsync(p => p.CreditId == credit.Id));
                var portion = portions.FirstOrDefault(p => p.Id == input.PortionId.Value)
                    ?? throw new UserFriendlyException("That part of the loan was not found on this loan.");
                if (portion.Outstanding <= 0)
                {
                    throw new UserFriendlyException(portion.IsOriginal
                        ? "The original loan amount is already paid off. Pay a top-up or the whole loan instead."
                        : "This top-up is already paid off. Pay another top-up or the whole loan instead.");
                }
                remainingAfter = Math.Max(0, portion.Outstanding - input.Amount);
            }

            var interestAdded = input.RemainingInterestRate is > 0 && remainingAfter > 0
                ? Math.Round(remainingAfter * (input.RemainingInterestRate.Value / 100), 2)
                : 0m;

            // Get borrower for reference
            var borrower = await _borrowerRepository.GetAsync(credit.BorrowerId);

            // Create payment entity
            var payment = new Payment(
                GuidGenerator.Create(),
                credit.LenderId, // the loan's lender (an admin may record it for them)
                input.CreditId,
                credit.BorrowerId,
                borrower.FullName,
                input.Amount,
                input.PaymentDate,
                credit.OutstandingAmount,
                input.Method,
                input.Description
            )
            {
                PortionId = input.PortionId,
                RemainingInterestRate = interestAdded > 0 ? input.RemainingInterestRate : null,
                InterestAdded = interestAdded,
            };
            // The balance after this payment includes the interest charged on what is left.
            payment.NewOutstanding += interestAdded;

            await _paymentRepository.InsertAsync(payment);

            // Use domain service to record payment on credit
            await _creditManager.RecordPaymentAsync(input.CreditId, input.Amount);
            credit.AddInterestOnRemaining(interestAdded);
            await _creditRepository.UpdateAsync(credit);

            // Update borrower financials using domain service
            await _borrowerManager.UpdateFinancialSummaryAsync(credit.BorrowerId);

            await CurrentUnitOfWork.SaveChangesAsync();

            return await GetAsync(payment.Id);
        }

        [Authorize(MoneyManagementPermissions.Payments.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            EnsureNotAdmin();
            var lenderId = await GetLenderScopeAsync();
            var payment = await _paymentRepository.GetAsync(id);
            var credit = await _creditRepository.GetAsync(payment.CreditId);

            // Verify credit belongs to current lender
            if (lenderId != null && credit.LenderId != lenderId)
            {
                throw new UnauthorizedAccessException("You do not have permission to delete this payment.");
            }

            // Reverse payment on credit
            // Worked out from the totals: adding the amount back would be wrong for an overpayment.
            credit.AmountPaid -= payment.Amount;
            credit.OutstandingAmount = Math.Max(0, credit.TotalAmount - credit.AmountPaid);
            // Interest charged on the remainder came with this payment, so it goes too.
            credit.RemoveInterestOnRemaining(payment.InterestAdded);

            // Update credit status
            // The expected payback date never changes the status; it only rates the borrower.
            if (credit.OutstandingAmount > 0)
            {
                credit.Status = CreditStatus.Active;
            }

            await _creditRepository.UpdateAsync(credit);
            await _paymentRepository.DeleteAsync(id);

            // Update borrower financials using domain service
            await _borrowerManager.UpdateFinancialSummaryAsync(credit.BorrowerId);
        }

        [Authorize(MoneyManagementPermissions.Payments.Default)]
        public async Task<List<PaymentsByBorrowerDto>> GetPaymentsByBorrowerAsync(
            GetPaymentsInput input)
        {
            var lenderId = await GetLenderScopeAsync();

            // Get all credits for this lender
            var lenderCredits = await _creditRepository.GetListAsync(c => (lenderId == null || c.LenderId == lenderId));
            var lenderCreditIds = lenderCredits.Select(c => c.Id).ToList();

            var queryable = await _paymentRepository.GetQueryableAsync();

            // Filter by lender's credits
            queryable = queryable.Where(p => lenderCreditIds.Contains(p.CreditId));

            // Apply date filters
            if (input.FromDate.HasValue)
            {
                queryable = queryable.Where(p => p.PaymentDate >= input.FromDate.Value);
            }

            if (input.ToDate.HasValue)
            {
                queryable = queryable.Where(p => p.PaymentDate <= input.ToDate.Value);
            }

            var payments = await AsyncExecuter.ToListAsync(queryable);

            // Group by borrower
            var groupedPayments = payments
                .GroupBy(p => p.BorrowerId)
                .Select(g => new PaymentsByBorrowerDto
                {
                    BorrowerId = g.Key,
                    BorrowerName = g.First().BorrowerName,
                    TotalPaid = g.Sum(p => p.Amount),
                    PaymentCount = g.Count(),
                    LastPaymentDate = g.Max(p => p.PaymentDate),
                    Payments = ObjectMapper.Map<List<Payment>, List<PaymentDto>>(
                        g.OrderByDescending(p => p.PaymentDate).ToList())
                })
                .OrderByDescending(g => g.TotalPaid)
                .ToList();

            return groupedPayments;
        }

        [Authorize(MoneyManagementPermissions.Payments.Approve)]
        public async Task<PaymentDto> ApprovePaymentAsync(Guid id)
        {
            EnsureNotAdmin();
            var lenderId = await GetLenderScopeAsync();
            var payment = await _paymentRepository.GetAsync(id);
            var credit = await _creditRepository.GetAsync(payment.CreditId);

            // Verify credit belongs to current lender
            if (lenderId != null && credit.LenderId != lenderId)
            {
                throw new UnauthorizedAccessException("You do not have permission to approve this payment.");
            }

            // Add approval logic here if needed
            return ObjectMapper.Map<Payment, PaymentDto>(payment);
        }

        [Authorize(MoneyManagementPermissions.Payments.Default)]
        public async Task<decimal> GetTotalPaymentsAsync(
            Guid? borrowerId = null,
            Guid? creditId = null)
        {
            var lenderId = await GetLenderScopeAsync();

            var queryable = await _paymentRepository.GetQueryableAsync();

            // Get all credits for this lender
            var lenderCreditIds = (await _creditRepository.GetListAsync(c => (lenderId == null || c.LenderId == lenderId)))
                .Select(c => c.Id)
                .ToList();

            queryable = queryable.Where(p => lenderCreditIds.Contains(p.CreditId));

            if (borrowerId.HasValue)
            {
                queryable = queryable.Where(p => p.BorrowerId == borrowerId.Value);
            }

            if (creditId.HasValue)
            {
                queryable = queryable.Where(p => p.CreditId == creditId.Value);
            }

            var payments = await AsyncExecuter.ToListAsync(queryable);
            return payments.Sum(p => p.Amount);
        }

        [Authorize(MoneyManagementPermissions.Payments.Default)]
        public async Task<List<PaymentDto>> GetRecentPaymentsAsync(int count = 10)
        {
            var lenderId = await GetLenderScopeAsync();

            // Get all credits for this lender
            var lenderCreditIds = (await _creditRepository.GetListAsync(c => (lenderId == null || c.LenderId == lenderId)))
                .Select(c => c.Id)
                .ToList();

            var queryable = await _paymentRepository.GetQueryableAsync();

            queryable = queryable
                .Where(p => lenderCreditIds.Contains(p.CreditId))
                .OrderByDescending(p => p.PaymentDate)
                .Take(count);

            var payments = await AsyncExecuter.ToListAsync(queryable);
            return ObjectMapper.Map<List<Payment>, List<PaymentDto>>(payments);
        }

        /// <summary>
        /// Administrators see every lender's book but cannot change it:
        /// loans and payments belong to the lender who issued them.
        /// </summary>
        private void EnsureNotAdmin()
        {
            if (CurrentUser.IsInRole("admin"))
                throw new Volo.Abp.UserFriendlyException(
                    "Administrators can view loans and payments but not change them. They are managed by the lender who issued the loan.");
        }

    }
}