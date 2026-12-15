using System;
using System.Threading.Tasks;
using Money.Management.Entities;
using Money.Management.Enums;
using Money.Management.Services.credits.Dtos;
using Money.Management.Services.LoanRequests;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Money.Management.Credits
{
    /// <summary>A borrower with a loan that is not closed must be topped up, not given a second loan.</summary>
    public class OneOpenLoanPerBorrowerTests : CreditTestBase
    {
        [Theory]
        [InlineData(CreditStatus.Active)]
        [InlineData(CreditStatus.Suspended)]
        [InlineData(CreditStatus.Defaulted)]
        public async Task Second_loan_is_refused_while_one_is_open(CreditStatus status)
        {
            using var _ = SignInAs(UserA);
            var borrower = await SeedBorrowerAsync();
            var first = await LendAsync(borrower.Id);
            await SetStatusAsync(first.Id, status);

            var ex = await Should.ThrowAsync<UserFriendlyException>(() => LendAsync(borrower.Id));

            ex.Code.ShouldBe(MoneyManagementDomainErrorCodes.BorrowerHasOpenLoan);
            ex.Data["BorrowerId"].ShouldBe(borrower.Id);
            (await CreditRepository.GetListAsync(c => c.BorrowerId == borrower.Id)).Count.ShouldBe(1);
        }

        [Theory]
        [InlineData(CreditStatus.PaidOff)]
        [InlineData(CreditStatus.Cancelled)]
        [InlineData(CreditStatus.WriteOff)]
        public async Task New_loan_is_allowed_once_the_previous_one_is_closed(CreditStatus status)
        {
            using var _ = SignInAs(UserA);
            var borrower = await SeedBorrowerAsync();
            var first = await LendAsync(borrower.Id);
            await SetStatusAsync(first.Id, status);

            (await LendAsync(borrower.Id)).Id.ShouldNotBe(first.Id);
        }

        [Fact]
        public async Task Active_loan_can_be_topped_up()
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);

            var result = await Credits.TopUpAsync(loan.Id, new TopUpCreditDto { Amount = 500m, InterestRate = 20m });

            result.OutstandingAmount.ShouldBe(1_900m); // 1000 + 30% + 500 + 20%
            result.Status.ShouldBe(CreditStatus.Active);
        }

        [Theory]
        [InlineData(CreditStatus.PaidOff)]
        [InlineData(CreditStatus.Suspended)]
        [InlineData(CreditStatus.Defaulted)]
        [InlineData(CreditStatus.Cancelled)]
        public async Task Loan_that_is_not_active_cannot_be_topped_up(CreditStatus status)
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);
            await SetStatusAsync(loan.Id, status);

            await Should.ThrowAsync<UserFriendlyException>(() =>
                Credits.TopUpAsync(loan.Id, new TopUpCreditDto { Amount = 500m, InterestRate = 20m }));

            var unchanged = await CreditRepository.GetAsync(loan.Id);
            unchanged.Status.ShouldBe(status);
            unchanged.OutstandingAmount.ShouldBe(1_300m);
        }

        [Fact]
        public async Task Another_borrowers_open_loan_does_not_matter()
        {
            using var _ = SignInAs(UserA);
            var borrower = await SeedBorrowerAsync();
            await LendAsync(borrower.Id);
            var other = await AddBorrowerAsync(borrower.LenderId);

            (await LendAsync(other.Id)).BorrowerId.ShouldBe(other.Id);
        }

        [Fact]
        public async Task Approving_a_loan_request_follows_the_same_rule()
        {
            using var _ = SignInAs(UserA);
            var borrower = await SeedBorrowerAsync();
            await LendAsync(borrower.Id);
            var requests = GetRequiredService<IRepository<LoanRequest, Guid>>();
            var request = await requests.InsertAsync(new LoanRequest(Guid.NewGuid(), UserB, "Test Borrower", null, null, null,
                "1 Main Road", 10_000m, borrower.LenderId, 500m, "School fees"), autoSave: true);

            var ex = await Should.ThrowAsync<UserFriendlyException>(() => GetRequiredService<ILoanRequestAppService>()
                .ApproveAsync(request.Id, new ApproveLoanRequestDto { InterestRate = 30m, ExpectedPaybackDate = DateTime.UtcNow.AddMonths(1) }));

            ex.Code.ShouldBe(MoneyManagementDomainErrorCodes.BorrowerHasOpenLoan);
            (await requests.GetAsync(request.Id)).Status.ShouldBe(LoanRequestStatus.Pending);
        }
    }
}
