using System;
using System.Linq;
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
    /// <summary>
    /// Paying one part of a loan (the original amount or a top-up), and charging interest on what a
    /// part payment leaves unpaid. The loan is 1 000 at 30% (1 300) topped up with 500 at 20% (600).
    /// </summary>
    public class PortionPaymentTests : CreditTestBase
    {
        private IPaymentAppService LoanPayments => GetRequiredService<IPaymentAppService>();

        private Task<PaymentDto> PayAsync(Guid creditId, decimal amount, Guid? portionId = null, decimal? remainingRate = null) =>
            LoanPayments.CreateAsync(new CreatePaymentDto
            {
                CreditId = creditId,
                Amount = amount,
                PaymentDate = DateTime.UtcNow,
                Method = PaymentMethod.Cash,
                Description = "Repayment",
                PortionId = portionId,
                RemainingInterestRate = remainingRate,
            });

        private async Task<(CreditDto Loan, Guid TopUpId)> LendAndTopUpAsync()
        {
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);
            await Credits.TopUpAsync(loan.Id, new TopUpCreditDto { Amount = 500m, InterestRate = 20m });
            var topUp = (await Credits.GetTopUpsAsync(loan.Id)).Items.Single();
            return (loan, topUp.Id);
        }

        private async Task<(CreditPortionDto Original, CreditPortionDto TopUp)> PortionsAsync(Guid creditId)
        {
            var portions = (await Credits.GetPortionsAsync(creditId)).Items;
            return (portions.Single(p => p.IsOriginal), portions.Single(p => !p.IsOriginal));
        }

        [Fact]
        public async Task Portions_split_the_loan_into_the_original_amount_and_each_top_up()
        {
            using var _ = SignInAs(UserA);
            var (loan, topUpId) = await LendAndTopUpAsync();

            var (original, topUp) = await PortionsAsync(loan.Id);

            original.Id.ShouldBe(loan.Id);
            original.Amount.ShouldBe(1_000m);
            original.InterestRate.ShouldBe(30m);
            original.Outstanding.ShouldBe(1_300m);
            topUp.Id.ShouldBe(topUpId);
            topUp.Outstanding.ShouldBe(600m);
        }

        [Fact]
        public async Task Paying_a_top_up_pays_only_that_top_up()
        {
            using var _ = SignInAs(UserA);
            var (loan, topUpId) = await LendAndTopUpAsync();

            await PayAsync(loan.Id, 600m, topUpId);

            var (original, topUp) = await PortionsAsync(loan.Id);
            topUp.Outstanding.ShouldBe(0m);
            original.Outstanding.ShouldBe(1_300m);
            (await Credits.GetAsync(loan.Id)).OutstandingAmount.ShouldBe(1_300m);
        }

        [Fact]
        public async Task Paying_the_whole_loan_pays_the_oldest_part_first()
        {
            using var _ = SignInAs(UserA);
            var (loan, _) = await LendAndTopUpAsync();

            await PayAsync(loan.Id, 1_400m);

            var (original, topUp) = await PortionsAsync(loan.Id);
            original.Outstanding.ShouldBe(0m);
            topUp.Outstanding.ShouldBe(500m);
        }

        [Fact]
        public async Task Paying_more_than_a_top_up_owes_goes_to_the_rest_of_the_loan()
        {
            using var _ = SignInAs(UserA);
            var (loan, topUpId) = await LendAndTopUpAsync();

            await PayAsync(loan.Id, 700m, topUpId);

            var (original, topUp) = await PortionsAsync(loan.Id);
            topUp.Outstanding.ShouldBe(0m);
            original.Outstanding.ShouldBe(1_200m);
        }

        [Fact]
        public async Task A_paid_off_top_up_takes_no_more_payments()
        {
            using var _ = SignInAs(UserA);
            var (loan, topUpId) = await LendAndTopUpAsync();
            await PayAsync(loan.Id, 600m, topUpId);

            await Should.ThrowAsync<UserFriendlyException>(() => PayAsync(loan.Id, 100m, topUpId));
        }

        [Fact]
        public async Task A_part_of_another_loan_is_refused()
        {
            using var _ = SignInAs(UserA);
            var (loan, _) = await LendAndTopUpAsync();

            await Should.ThrowAsync<UserFriendlyException>(() => PayAsync(loan.Id, 100m, Guid.NewGuid()));
        }

        // ── Interest on what is left unpaid ──────────────────────────────────

        [Fact]
        public async Task Interest_can_be_charged_on_what_a_part_payment_leaves()
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id); // 1 300 owed

            var payment = await PayAsync(loan.Id, 650m, remainingRate: 10m);

            payment.InterestAdded.ShouldBe(65m); // 10% of the 650 left
            payment.NewOutstanding.ShouldBe(715m);
            var after = await Credits.GetAsync(loan.Id);
            after.OutstandingAmount.ShouldBe(715m);
            after.TotalAmount.ShouldBe(1_365m);
            after.InterestRate.ShouldBe(30m); // the lending rate is unchanged
        }

        [Fact]
        public async Task No_interest_is_charged_when_nothing_is_left()
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);

            var payment = await PayAsync(loan.Id, 1_300m, remainingRate: 10m);

            payment.InterestAdded.ShouldBe(0m);
            (await Credits.GetAsync(loan.Id)).Status.ShouldBe(CreditStatus.PaidOff);
        }

        [Fact]
        public async Task Interest_on_a_top_up_remainder_is_added_to_that_top_up()
        {
            using var _ = SignInAs(UserA);
            var (loan, topUpId) = await LendAndTopUpAsync();

            var payment = await PayAsync(loan.Id, 300m, topUpId, remainingRate: 10m);

            payment.InterestAdded.ShouldBe(30m); // 10% of the 300 left on the top-up
            var (original, topUp) = await PortionsAsync(loan.Id);
            topUp.InterestOnRemaining.ShouldBe(30m);
            topUp.Outstanding.ShouldBe(330m);
            original.Outstanding.ShouldBe(1_300m);
            (await Credits.GetAsync(loan.Id)).OutstandingAmount.ShouldBe(1_630m);
        }

        [Fact]
        public async Task Interest_on_a_whole_loan_remainder_is_shared_across_the_parts_still_owing()
        {
            using var _ = SignInAs(UserA);
            var (loan, _) = await LendAndTopUpAsync();

            await PayAsync(loan.Id, 900m, remainingRate: 10m); // leaves 400 + 600, so 100 interest

            var (original, topUp) = await PortionsAsync(loan.Id);
            original.Outstanding.ShouldBe(440m);
            topUp.Outstanding.ShouldBe(660m);
            (await Credits.GetAsync(loan.Id)).OutstandingAmount.ShouldBe(1_100m);
        }

        [Fact]
        public async Task Deleting_the_payment_takes_its_interest_back()
        {
            using var _ = SignInAs(UserA);
            var loan = await LendAsync((await SeedBorrowerAsync()).Id);
            var payment = await PayAsync(loan.Id, 650m, remainingRate: 10m);

            await LoanPayments.DeleteAsync(payment.Id);

            var after = await Credits.GetAsync(loan.Id);
            after.OutstandingAmount.ShouldBe(1_300m);
            after.TotalAmount.ShouldBe(1_300m);
        }

        [Fact]
        public async Task Interest_on_remainders_does_not_change_the_usual_rate()
        {
            using var _ = SignInAs(UserA);
            var (loan, topUpId) = await LendAndTopUpAsync();
            await PayAsync(loan.Id, 300m, topUpId, remainingRate: 50m);

            var (original, _) = await PortionsAsync(loan.Id);
            original.InterestRate.ShouldBe(30m);
        }
    }
}
