using System;
using Money.Management.Entities;
using Money.Management.Enums;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Money.Management.Organisations
{
    /// <summary>Pure domain rules: no database, no services.</summary>
    public class ContributionDomainRulesTests
    {
        private static readonly DateTime Now = new(2026, 11, 28, 10, 0, 0);

        private static Contribution NewContribution(decimal? target = 10_000m) =>
            new(Guid.NewGuid(), Guid.NewGuid(), "2026 End Year Function", null, 500m, target, new DateTime(2026, 11, 1), new DateTime(2026, 12, 15));

        private static ContributionPayment NewPayment(decimal amount = 200m) =>
            new(Guid.NewGuid(), Guid.NewGuid(), "John", amount, Now, ContributionPaymentMethod.Cash, null, null, Guid.NewGuid(), null);

        // ── Calculations ─────────────────────────────────────────────────────

        [Fact]
        public void Financials_follow_the_specified_formulas()
        {
            var f = new ContributionFinancials(10_000m, TotalCollected: 2_250m, TotalExpenses: 4_000m, PaymentCount: 4, ContributorCount: 3);

            f.RemainingTarget.ShouldBe(7_750m);
            f.EventBalance.ShouldBe(-1_750m);
            f.CollectionProgress.ShouldBe(22.5m);
        }

        [Fact]
        public void Remaining_target_never_goes_below_zero_and_progress_can_pass_100()
        {
            var f = new ContributionFinancials(1_000m, 1_250m, 0m, 3, 2);

            f.RemainingTarget.ShouldBe(0m);
            f.CollectionProgress.ShouldBe(125m);
        }

        [Fact]
        public void Without_a_target_there_is_no_remaining_target_or_progress()
        {
            var f = new ContributionFinancials(null, 800m, 300m, 2, 2);

            f.RemainingTarget.ShouldBeNull();
            f.CollectionProgress.ShouldBeNull();
            f.EventBalance.ShouldBe(500m);
        }

        // ── Money validation ─────────────────────────────────────────────────

        [Theory]
        [InlineData("0")]
        [InlineData("-5")]
        [InlineData("10.005")]
        public void Invalid_amounts_are_rejected(string amount)
        {
            var ex = Should.Throw<BusinessException>(() => ContributionRules.EnsureValidAmount(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), "Amount"));
            ex.Code.ShouldBe(MoneyManagementDomainErrorCodes.InvalidContributionAmount);
        }

        [Fact]
        public void Payment_with_zero_amount_cannot_be_created()
        {
            Should.Throw<BusinessException>(() => NewPayment(0m));
        }

        [Fact]
        public void Two_decimal_amounts_are_accepted()
        {
            ContributionRules.EnsureValidAmount(10.5m, "Amount").ShouldBe(10.5m);
            ContributionRules.EnsureValidAmount(0.01m, "Amount").ShouldBe(0.01m);
        }

        // ── Contributor names ────────────────────────────────────────────────

        [Fact]
        public void Name_matching_ignores_case_and_spacing_but_not_spelling()
        {
            ContributionRules.NormalizeContributorName("  john   SMITH ").ShouldBe(ContributionRules.NormalizeContributorName("John Smith"));
            ContributionRules.NormalizeContributorName("Jon Smith").ShouldNotBe(ContributionRules.NormalizeContributorName("John Smith"));
        }

        [Fact]
        public void Contributor_name_is_required()
        {
            Should.Throw<Exception>(() =>
                new ContributionPayment(Guid.NewGuid(), Guid.NewGuid(), "   ", 10m, Now, ContributionPaymentMethod.Cash, null, null, Guid.NewGuid(), null));
        }

        // ── Contribution status ──────────────────────────────────────────────

        [Fact]
        public void Due_date_before_start_date_is_rejected()
        {
            var ex = Should.Throw<BusinessException>(() =>
                new Contribution(Guid.NewGuid(), Guid.NewGuid(), "Outing", null, null, null, new DateTime(2026, 12, 10), new DateTime(2026, 12, 1)));
            ex.Code.ShouldBe(MoneyManagementDomainErrorCodes.InvalidContributionDates);
        }

        [Fact]
        public void Closed_contribution_takes_expenses_but_not_payments_and_can_reopen()
        {
            var c = NewContribution();
            c.Close(Now);

            Should.Throw<BusinessException>(() => c.EnsureCanAcceptPayments()).Code.ShouldBe(MoneyManagementDomainErrorCodes.ContributionNotOpen);
            Should.NotThrow(() => c.EnsureCanAcceptExpenses());

            c.Reopen();
            c.Status.ShouldBe(ContributionStatus.Open);
            Should.NotThrow(() => c.EnsureCanAcceptPayments());
        }

        [Fact]
        public void Cancelled_contribution_is_final()
        {
            var c = NewContribution();
            c.Cancel("Event called off", Now);

            c.Status.ShouldBe(ContributionStatus.Cancelled);
            Should.Throw<BusinessException>(() => c.EnsureCanAcceptExpenses());
            Should.Throw<BusinessException>(() => c.EnsureCanAcceptPayments());
            Should.Throw<BusinessException>(() => c.Reopen());
            Should.Throw<BusinessException>(() => c.Update("New name", null, null, null, Now, null));
        }

        [Fact]
        public void Cancelling_needs_a_reason()
        {
            Should.Throw<BusinessException>(() => NewContribution().Cancel("  ", Now))
                .Code.ShouldBe(MoneyManagementDomainErrorCodes.ReversalReasonRequired);
        }

        // ── Reversals ────────────────────────────────────────────────────────

        [Fact]
        public void Reversed_payment_cannot_be_reversed_again_or_corrected()
        {
            var payment = NewPayment();
            payment.Reverse(Guid.NewGuid(), "Captured twice", Now);

            payment.IsReversed.ShouldBeTrue();
            payment.ReversalReason.ShouldBe("Captured twice");
            Should.Throw<BusinessException>(() => payment.Reverse(Guid.NewGuid(), "Again", Now))
                .Code.ShouldBe(MoneyManagementDomainErrorCodes.TransactionAlreadyReversed);
            Should.Throw<BusinessException>(() => payment.Correct("John", 300m, Now, ContributionPaymentMethod.Eft, null, null));
        }

        [Fact]
        public void Reversal_needs_a_reason()
        {
            Should.Throw<BusinessException>(() => NewPayment().Reverse(Guid.NewGuid(), "", Now));
        }

        [Fact]
        public void Organisation_that_is_not_active_cannot_take_new_contributions()
        {
            var org = new Organisation(Guid.NewGuid(), Guid.NewGuid(), "Society", null, null, OrganisationStatus.Archived);
            Should.Throw<BusinessException>(() => org.EnsureCanAddContributions())
                .Code.ShouldBe(MoneyManagementDomainErrorCodes.OrganisationNotActive);
        }
    }
}
