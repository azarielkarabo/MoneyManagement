using System;
using System.Threading.Tasks;
using Money.Management.Enums;
using Money.Management.Services.credits.Dtos;
using Money.Management.Services.Payments;
using Money.Management.Services.Payments.Dtos;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Money.Management.Credits
{
    public class PaymentAndRateTests : CreditTestBase
    {
        private IPaymentAppService LoanPayments => GetRequiredService<IPaymentAppService>();

        private Task<PaymentDto> RepayAsync(Guid creditId, decimal amount) => LoanPayments.CreateAsync(new CreatePaymentDto
        {
            CreditId = creditId,
            Amount = amount,
            PaymentDate = DateTime.UtcNow,
            Method = PaymentMethod.Cash,
            Description = "Repayment",
        });

        // ── Overpayments (a loan of 1 000 at 30% is 1 300 to repay) ──────────

        [Theory]
        [InlineData(1300)]
        [InlineData(1500)]
        public async Task Paying_the_balance_or_more_closes_the_loan(int amount)
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);

            await RepayAsync(loan.Id, amount);

            var closed = await Credits.GetAsync(loan.Id);
            closed.Status.ShouldBe(CreditStatus.PaidOff);
            closed.OutstandingAmount.ShouldBe(0m);
            closed.AmountPaid.ShouldBe(amount); // the full amount received is kept
        }

        [Fact]
        public async Task Deleting_an_overpayment_restores_the_real_balance()
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);
            await RepayAsync(loan.Id, 300m);
            var overpayment = await RepayAsync(loan.Id, 1_500m);

            await LoanPayments.DeleteAsync(overpayment.Id);

            var reopened = await Credits.GetAsync(loan.Id);
            reopened.Status.ShouldBe(CreditStatus.Active);
            reopened.OutstandingAmount.ShouldBe(1_000m);
            reopened.AmountPaid.ShouldBe(300m);
        }

        [Fact]
        public async Task A_closed_loan_takes_no_more_payments()
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);
            await RepayAsync(loan.Id, 1_500m);

            await Should.ThrowAsync<UserFriendlyException>(() => RepayAsync(loan.Id, 100m));
        }

        // ── Usual interest rate ──────────────────────────────────────────────

        private async Task LendAndCloseAsync(Guid borrowerId, decimal rate) =>
            await SetStatusAsync((await LendAsync(borrowerId, rate)).Id, CreditStatus.PaidOff);

        [Fact]
        public async Task No_history_gives_no_rate()
        {
            using var _ = SignInAs(UserA);

            var usual = await Credits.GetUsualInterestRateAsync((await SeedBorrowerAsync()).Id);

            usual.Rate.ShouldBeNull();
            usual.TotalCount.ShouldBe(0);
        }

        [Fact]
        public async Task Most_used_rate_wins_over_the_latest_one()
        {
            using var _ = SignInAs(UserA);
            var borrower = await SeedBorrowerAsync();
            await LendAndCloseAsync(borrower.Id, 40m);
            await LendAndCloseAsync(borrower.Id, 40m);
            await LendAndCloseAsync(borrower.Id, 25m);

            var usual = await Credits.GetUsualInterestRateAsync(borrower.Id);

            usual.Rate.ShouldBe(40m);
            usual.TimesUsed.ShouldBe(2);
            usual.TotalCount.ShouldBe(3);
        }

        [Fact]
        public async Task Latest_rate_wins_a_tie()
        {
            using var _ = SignInAs(UserA);
            var borrower = await SeedBorrowerAsync();
            await LendAndCloseAsync(borrower.Id, 40m);
            await LendAndCloseAsync(borrower.Id, 25m);

            (await Credits.GetUsualInterestRateAsync(borrower.Id)).Rate.ShouldBe(25m);
        }

        [Fact]
        public async Task Top_ups_count_at_their_own_rate_and_do_not_blend_the_loan_rate()
        {
            using var _ = SignInAs(UserA);
            var borrower = await SeedBorrowerAsync();
            var loan = await LendAsync(borrower.Id, rate: 40m);
            await Credits.TopUpAsync(loan.Id, new TopUpCreditDto { Amount = 500m, InterestRate = 10m });
            await Credits.TopUpAsync(loan.Id, new TopUpCreditDto { Amount = 200m, InterestRate = 40m });

            var usual = await Credits.GetUsualInterestRateAsync(borrower.Id);

            usual.Rate.ShouldBe(40m);
            usual.TimesUsed.ShouldBe(2);
            usual.TotalCount.ShouldBe(3);
        }
    }
}
