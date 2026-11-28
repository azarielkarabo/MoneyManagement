using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Money.Management.Enums;
using Money.Management.Permissions;
using Money.Management.Services.Organisations.Dtos;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;
using Xunit;

namespace Money.Management.Organisations
{
    /// <summary>The real app services, domain service and EF mapping end to end (in-memory database).</summary>
    public class OrganisationContributionIntegrationTests : OrganisationTestBase
    {
        // ── The acceptance scenario ─────────────────────────────────────────

        [Fact]
        public async Task Pretoria_Community_Society_end_year_function_scenario()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync("Pretoria Community Society");
            var function = await CreateContributionAsync(org.Id, "2026 End Year Function", target: 10_000m);

            await PayAsync(function.Id, "John", 500m);
            await PayAsync(function.Id, "Peter", 500m);
            await PayAsync(function.Id, "Mary", 1_000m);
            await PayAsync(function.Id, "John", 250m, new DateTime(2026, 11, 30));

            var afterPayments = await Contributions.GetAsync(function.Id);
            afterPayments.OrganisationName.ShouldBe("Pretoria Community Society");
            afterPayments.Financials.TotalCollected.ShouldBe(2_250m);
            afterPayments.Financials.ContributorCount.ShouldBe(3);
            afterPayments.Financials.PaymentCount.ShouldBe(4);
            afterPayments.Financials.RemainingTarget.ShouldBe(7_750m);
            afterPayments.Financials.CollectionProgress.ShouldBe(22.5m);

            var contributors = await Payments.GetContributorSummariesAsync(new GetContributorSummariesInput { ContributionId = function.Id });
            var john = contributors.Items.Single(c => c.ContributorName == "John");
            john.TotalAmount.ShouldBe(750m);
            john.PaymentCount.ShouldBe(2);

            // Every payment is still its own transaction.
            var register = await Payments.GetListAsync(new GetContributionPaymentsInput { ContributionId = function.Id });
            register.TotalCount.ShouldBe(4);
            register.Items.Count(p => p.ContributorName == "John").ShouldBe(2);

            await SpendAsync(function.Id, "Venue", 2_000m);
            await SpendAsync(function.Id, "Catering", 1_500m);
            await SpendAsync(function.Id, "Transport", 500m);

            var afterExpenses = await Contributions.GetAsync(function.Id);
            afterExpenses.Financials.TotalExpenses.ShouldBe(4_000m);
            afterExpenses.Financials.EventBalance.ShouldBe(-1_750m);

            var orgSummary = await Dashboard.GetOrganisationSummaryAsync(org.Id);
            orgSummary.TotalCollected.ShouldBe(2_250m);
            orgSummary.TotalExpenses.ShouldBe(4_000m);
            orgSummary.AvailableBalance.ShouldBe(-1_750m);
            orgSummary.TotalContributions.ShouldBe(1);
        }

        // ── Organisations ───────────────────────────────────────────────────

        [Fact]
        public async Task Organisation_can_be_created_edited_and_listed_with_calculated_totals()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync("Soshanguve Burial Society");
            org.Status.ShouldBe(OrganisationStatus.Active);
            org.CreatorId.ShouldBe(UserA);

            var updated = await Organisations.UpdateAsync(org.Id, new UpdateOrganisationDto
            {
                Name = "  Soshanguve   Burial Society ",
                Description = "Monthly burial society",
                ContactNumber = "082 000 0000",
                Status = OrganisationStatus.Active,
                ConcurrencyStamp = org.ConcurrencyStamp,
            });
            updated.Name.ShouldBe("Soshanguve Burial Society");
            updated.Description.ShouldBe("Monthly burial society");

            var c1 = await CreateContributionAsync(org.Id, "December Outing", 5_000m);
            await CreateContributionAsync(org.Id, "Funeral Contribution", null);
            await PayAsync(c1.Id, "Thabo", 300m);

            await CreateOrganisationAsync("Another Club");

            var list = await Organisations.GetListAsync(new GetOrganisationsInput { Filter = "Burial", MaxResultCount = 10 });
            list.TotalCount.ShouldBe(1);
            list.Items[0].ContributionCount.ShouldBe(2);
            list.Items[0].TotalCollected.ShouldBe(300m);
            list.Items[0].HasFinancialHistory.ShouldBeTrue();

            var sorted = await Organisations.GetListAsync(new GetOrganisationsInput { Sorting = "totalCollected desc", MaxResultCount = 10 });
            sorted.Items.First().Id.ShouldBe(org.Id);
        }

        [Fact]
        public async Task Organisation_with_financial_history_cannot_be_deleted_but_can_be_archived()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var contribution = await CreateContributionAsync(org.Id);
            var payment = await PayAsync(contribution.Id, "John", 100m);
            await Payments.ReverseAsync(payment.Id, new ReverseTransactionDto { Reason = "Test" });

            // Even a reversed payment is financial history.
            var ex = await Should.ThrowAsync<BusinessException>(() => Organisations.DeleteAsync(org.Id));
            ex.Code.ShouldBe(MoneyManagementDomainErrorCodes.OrganisationHasFinancialHistory);

            var current = await Organisations.GetAsync(org.Id);
            var archived = await Organisations.UpdateAsync(org.Id, new UpdateOrganisationDto
            {
                Name = current.Name,
                Status = OrganisationStatus.Archived,
                ConcurrencyStamp = current.ConcurrencyStamp,
            });
            archived.Status.ShouldBe(OrganisationStatus.Archived);

            var noNew = await Should.ThrowAsync<BusinessException>(() => CreateContributionAsync(org.Id, "AGM"));
            noNew.Code.ShouldBe(MoneyManagementDomainErrorCodes.OrganisationNotActive);
        }

        [Fact]
        public async Task Organisation_without_money_can_be_deleted()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            await CreateContributionAsync(org.Id);

            await Organisations.DeleteAsync(org.Id);

            await Should.ThrowAsync<EntityNotFoundException>(() => Organisations.GetAsync(org.Id));
        }

        // ── Contributions ───────────────────────────────────────────────────

        [Fact]
        public async Task Contributions_are_listed_per_organisation_and_filtered_by_status()
        {
            using var _ = SignInAs(UserA);

            var orgA = await CreateOrganisationAsync("Society A");
            var orgB = await CreateOrganisationAsync("Society B");
            var agm = await CreateContributionAsync(orgA.Id, "Annual General Meeting");
            await CreateContributionAsync(orgA.Id, "Birthday Celebration");
            await CreateContributionAsync(orgB.Id, "Monthly Society Contribution");

            var ofA = await Contributions.GetListAsync(new GetContributionsInput { OrganisationId = orgA.Id });
            ofA.TotalCount.ShouldBe(2);
            ofA.Items.ShouldAllBe(c => c.OrganisationId == orgA.Id && c.OrganisationName == "Society A");

            await Contributions.CloseAsync(agm.Id);
            var closed = await Contributions.GetListAsync(new GetContributionsInput { Status = ContributionStatus.Closed });
            closed.Items.Single().Id.ShouldBe(agm.Id);

            (await Contributions.GetListAsync(new GetContributionsInput())).TotalCount.ShouldBe(3);
        }

        [Fact]
        public async Task Contribution_can_be_updated_closed_reopened_and_cancelled()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);

            var updated = await Contributions.UpdateAsync(c.Id, new UpdateContributionDto
            {
                Name = "2026 End Year Function (Gala)",
                TargetAmount = 12_000m,
                StartDate = c.StartDate,
                DueDate = c.DueDate,
                ConcurrencyStamp = c.ConcurrencyStamp,
            });
            updated.Name.ShouldBe("2026 End Year Function (Gala)");
            updated.Financials.TargetAmount.ShouldBe(12_000m);
            updated.OrganisationId.ShouldBe(org.Id);

            (await Contributions.CloseAsync(c.Id)).Status.ShouldBe(ContributionStatus.Closed);
            var closedPayment = await Should.ThrowAsync<BusinessException>(() => PayAsync(c.Id, "Late Larry", 50m));
            closedPayment.Code.ShouldBe(MoneyManagementDomainErrorCodes.ContributionNotOpen);
            await SpendAsync(c.Id, "Final venue bill", 100m); // expenses still allowed once closed

            (await Contributions.ReopenAsync(c.Id)).Status.ShouldBe(ContributionStatus.Open);
            await PayAsync(c.Id, "Late Larry", 50m);

            var cancelled = await Contributions.CancelAsync(c.Id, new CancelContributionDto { Reason = "Venue unavailable" });
            cancelled.Status.ShouldBe(ContributionStatus.Cancelled);
            cancelled.CancellationReason.ShouldBe("Venue unavailable");
            await Should.ThrowAsync<BusinessException>(() => SpendAsync(c.Id, "Deposit", 10m));

            // Money already on record stays on record.
            (await Contributions.GetAsync(c.Id)).Financials.TotalCollected.ShouldBe(50m);

            var delete = await Should.ThrowAsync<BusinessException>(() => Contributions.DeleteAsync(c.Id));
            delete.Code.ShouldBe(MoneyManagementDomainErrorCodes.ContributionHasFinancialHistory);
        }

        [Fact]
        public async Task Stale_concurrency_stamp_is_rejected()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var first = await Organisations.UpdateAsync(org.Id, new UpdateOrganisationDto { Name = "First edit", ConcurrencyStamp = org.ConcurrencyStamp });
            first.ConcurrencyStamp.ShouldNotBe(org.ConcurrencyStamp);

            await Should.ThrowAsync<Exception>(() =>
                Organisations.UpdateAsync(org.Id, new UpdateOrganisationDto { Name = "Second edit", ConcurrencyStamp = org.ConcurrencyStamp }));
        }

        // ── Payments ────────────────────────────────────────────────────────

        [Fact]
        public async Task Reversed_payment_stays_in_register_but_leaves_every_total()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);
            await PayAsync(c.Id, "John", 500m);
            var mistake = await PayAsync(c.Id, "Peter", 900m);

            var reversed = await Payments.ReverseAsync(mistake.Id, new ReverseTransactionDto { Reason = "Captured the wrong amount" });
            reversed.IsReversed.ShouldBeTrue();
            reversed.ReversedById.ShouldBe(UserA);

            var details = await Contributions.GetAsync(c.Id);
            details.Financials.TotalCollected.ShouldBe(500m);
            details.Financials.ContributorCount.ShouldBe(1);
            details.Financials.PaymentCount.ShouldBe(1);

            (await Payments.GetListAsync(new GetContributionPaymentsInput { ContributionId = c.Id })).TotalCount.ShouldBe(2);
            (await Payments.GetListAsync(new GetContributionPaymentsInput { ContributionId = c.Id, IncludeReversed = false })).TotalCount.ShouldBe(1);

            var again = await Should.ThrowAsync<BusinessException>(() => Payments.ReverseAsync(mistake.Id, new ReverseTransactionDto { Reason = "x" }));
            again.Code.ShouldBe(MoneyManagementDomainErrorCodes.TransactionAlreadyReversed);
        }

        [Fact]
        public async Task Repeated_submission_with_the_same_request_id_records_one_payment()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);
            var requestId = Guid.NewGuid();

            var first = await PayAsync(c.Id, "John", 200m, requestId: requestId);
            var second = await PayAsync(c.Id, "John", 200m, requestId: requestId);

            second.Id.ShouldBe(first.Id);
            (await Contributions.GetAsync(c.Id)).Financials.TotalCollected.ShouldBe(200m);

            // Without a request id, a genuine second payment is recorded.
            await PayAsync(c.Id, "John", 200m);
            (await Contributions.GetAsync(c.Id)).Financials.TotalCollected.ShouldBe(400m);
        }

        [Fact]
        public async Task Correcting_a_payment_recalculates_the_totals()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);
            var payment = await PayAsync(c.Id, "Jon", 150m);

            var corrected = await Payments.UpdateAsync(payment.Id, new UpdateContributionPaymentDto
            {
                ContributorName = "John",
                Amount = 250m,
                PaymentDate = payment.PaymentDate,
                PaymentMethod = ContributionPaymentMethod.Eft,
                ReferenceNumber = "EFT-0042",
                ConcurrencyStamp = payment.ConcurrencyStamp,
            });

            corrected.Amount.ShouldBe(250m);
            corrected.ContributorName.ShouldBe("John");
            (await Contributions.GetAsync(c.Id)).Financials.TotalCollected.ShouldBe(250m);
        }

        [Fact]
        public async Task Names_group_by_case_and_spacing_and_misspellings_can_be_merged()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);
            await PayAsync(c.Id, "John Smith", 200m);
            await PayAsync(c.Id, "john  smith", 150m);
            await PayAsync(c.Id, "Jon Smith", 150m);

            var before = await Payments.GetContributorSummariesAsync(new GetContributorSummariesInput { ContributionId = c.Id });
            before.Items.Count.ShouldBe(2); // "Jon" is not assumed to be "John"
            before.Items.Single(s => s.TotalAmount == 350m).NameVariants.Count.ShouldBe(2);

            var result = await Payments.RenameContributorAsync(new RenameContributorDto { ContributionId = c.Id, CurrentName = "Jon Smith", NewName = "John Smith" });
            result.UpdatedPaymentCount.ShouldBe(1);

            var after = await Payments.GetContributorSummariesAsync(new GetContributorSummariesInput { ContributionId = c.Id });
            after.Items.Single().TotalAmount.ShouldBe(500m);
            after.Items.Single().PaymentCount.ShouldBe(3);
            (await Payments.GetListAsync(new GetContributionPaymentsInput { ContributionId = c.Id })).TotalCount.ShouldBe(3);
        }

        [Fact]
        public async Task Payment_register_can_be_searched_and_filtered_by_date()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);
            await PayAsync(c.Id, "John", 200m, new DateTime(2026, 11, 28));
            await PayAsync(c.Id, "Mary", 150m, new DateTime(2026, 11, 30));
            await PayAsync(c.Id, "John", 150m, new DateTime(2026, 12, 5));

            (await Payments.GetListAsync(new GetContributionPaymentsInput { ContributionId = c.Id, Filter = "john" })).TotalCount.ShouldBe(2);
            (await Payments.GetListAsync(new GetContributionPaymentsInput
            {
                ContributionId = c.Id,
                FromDate = new DateTime(2026, 11, 29),
                ToDate = new DateTime(2026, 11, 30),
            })).Items.Single().ContributorName.ShouldBe("Mary");
        }

        // ── Validation that the frontend can't bypass ───────────────────────

        [Fact]
        public async Task Zero_negative_and_over_precise_amounts_are_rejected_by_the_api()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);

            await Should.ThrowAsync<AbpValidationException>(() => PayAsync(c.Id, "John", 0m));
            await Should.ThrowAsync<AbpValidationException>(() => PayAsync(c.Id, "John", -10m));
            var precise = await Should.ThrowAsync<BusinessException>(() => PayAsync(c.Id, "John", 10.555m));
            precise.Code.ShouldBe(MoneyManagementDomainErrorCodes.InvalidContributionAmount);
            await Should.ThrowAsync<AbpValidationException>(() => PayAsync(c.Id, "", 10m));
            await Should.ThrowAsync<AbpValidationException>(() => SpendAsync(c.Id, "Venue", 0m));

            (await Contributions.GetAsync(c.Id)).Financials.PaymentCount.ShouldBe(0);
        }

        // ── Security ────────────────────────────────────────────────────────

        [Fact]
        public async Task Other_users_cannot_see_or_change_an_organisation()
        {
            Guid orgId, contributionId, paymentId;
            using (SignInAs(UserA))
            {
                var org = await CreateOrganisationAsync();
                var c = await CreateContributionAsync(org.Id);
                var p = await PayAsync(c.Id, "John", 100m);
                (orgId, contributionId, paymentId) = (org.Id, c.Id, p.Id);
            }

            using (SignInAs(UserB))
            {
                (await Organisations.GetListAsync(new GetOrganisationsInput())).TotalCount.ShouldBe(0);
                (await Contributions.GetListAsync(new GetContributionsInput())).TotalCount.ShouldBe(0);
                (await Dashboard.GetOverviewAsync()).TotalCollected.ShouldBe(0m);

                await Should.ThrowAsync<EntityNotFoundException>(() => Organisations.GetAsync(orgId));
                await Should.ThrowAsync<EntityNotFoundException>(() => Organisations.DeleteAsync(orgId));
                await Should.ThrowAsync<EntityNotFoundException>(() => CreateContributionAsync(orgId, "Hijack"));
                await Should.ThrowAsync<EntityNotFoundException>(() => Contributions.GetAsync(contributionId));
                await Should.ThrowAsync<EntityNotFoundException>(() => PayAsync(contributionId, "Mallory", 999m));
                await Should.ThrowAsync<EntityNotFoundException>(() => Payments.ReverseAsync(paymentId, new ReverseTransactionDto { Reason = "x" }));
                await Should.ThrowAsync<EntityNotFoundException>(() => Payments.GetListAsync(new GetContributionPaymentsInput { ContributionId = contributionId }));
                await Should.ThrowAsync<EntityNotFoundException>(() => Reports.GetReportAsync(new OrganisationReportInput
                {
                    OrganisationId = orgId,
                    ReportType = OrganisationReportType.ContributorPaymentRegister,
                }));
            }

            using (SignInAs(UserA))
            {
                (await Contributions.GetAsync(contributionId)).Financials.TotalCollected.ShouldBe(100m);
            }
        }

        [Fact]
        public async Task Payment_changes_need_their_permissions()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);
            var payment = await PayAsync(c.Id, "John", 100m);

            PermissionChecker.Denied.Add(MoneyManagementPermissions.ContributionPayments.Reverse);
            PermissionChecker.Denied.Add(MoneyManagementPermissions.ContributionPayments.Edit);
            PermissionChecker.Denied.Add(MoneyManagementPermissions.ContributionPayments.Create);

            await Should.ThrowAsync<AbpAuthorizationException>(() => Payments.ReverseAsync(payment.Id, new ReverseTransactionDto { Reason = "x" }));
            await Should.ThrowAsync<AbpAuthorizationException>(() => PayAsync(c.Id, "Peter", 100m));
            await Should.ThrowAsync<AbpAuthorizationException>(() => Payments.UpdateAsync(payment.Id, new UpdateContributionPaymentDto
            {
                ContributorName = "John",
                Amount = 1m,
                PaymentDate = payment.PaymentDate,
                ConcurrencyStamp = payment.ConcurrencyStamp,
            }));

            PermissionChecker.Denied.Clear();
            (await Payments.GetAsync(payment.Id)).IsReversed.ShouldBeFalse();
            (await Contributions.GetAsync(c.Id)).Financials.TotalCollected.ShouldBe(100m);
        }

        [Fact]
        public async Task Payment_corrections_and_reversals_are_kept_in_the_change_history()
        {
            using var _ = SignInAs(UserA);
            var auditing = GetRequiredService<IAuditingManager>();

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);

            // Each HTTP request runs in an auditing scope; do the same here.
            async Task<T> Audited<T>(Func<Task<T>> action)
            {
                using var scope = auditing.BeginScope();
                var result = await action();
                await scope.SaveAsync();
                return result;
            }

            var payment = await Audited(() => PayAsync(c.Id, "Jon", 150m));
            var corrected = await Audited(() => Payments.UpdateAsync(payment.Id, new UpdateContributionPaymentDto
            {
                ContributorName = "John",
                Amount = 200m,
                PaymentDate = payment.PaymentDate,
                ConcurrencyStamp = payment.ConcurrencyStamp,
            }));
            await Audited(() => Payments.ReverseAsync(corrected.Id, new ReverseTransactionDto { Reason = "Paid by another member" }));

            var history = await Payments.GetChangeHistoryAsync(payment.Id);

            history.Count.ShouldBe(3);
            history[^1].ChangeType.ShouldBe("Created");
            var amountChange = history.SelectMany(h => h.PropertyChanges).First(p => p.PropertyName == "Amount");
            amountChange.OriginalValue.ShouldBe("150");
            amountChange.NewValue.ShouldBe("200");
            history[0].PropertyChanges.ShouldContain(p => p.PropertyName == "ReversalReason" && p.NewValue == "Paid by another member");
        }

        // ── Expenses ────────────────────────────────────────────────────────

        [Fact]
        public async Task Expenses_can_be_corrected_and_reversed_with_a_reason()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync();
            var c = await CreateContributionAsync(org.Id);
            var venue = await SpendAsync(c.Id, "Venue", 2_000m);
            var catering = await SpendAsync(c.Id, "Catering", 1_500m);

            await Expenses.UpdateAsync(venue.Id, new UpdateContributionExpenseDto
            {
                Description = "Venue hire",
                Amount = 2_200m,
                ExpenseDate = venue.ExpenseDate,
                ConcurrencyStamp = venue.ConcurrencyStamp,
            });
            await Expenses.ReverseAsync(catering.Id, new ReverseTransactionDto { Reason = "Caterer refunded" });

            (await Contributions.GetAsync(c.Id)).Financials.TotalExpenses.ShouldBe(2_200m);
            (await Expenses.GetListAsync(new GetContributionExpensesInput { ContributionId = c.Id })).TotalCount.ShouldBe(2);
            await Should.ThrowAsync<AbpValidationException>(() => Expenses.ReverseAsync(venue.Id, new ReverseTransactionDto { Reason = "" }));
        }

        // ── Reports and exports ─────────────────────────────────────────────

        [Fact]
        public async Task Reports_use_transaction_rows_and_exclude_reversals_from_totals()
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync("Pretoria Community Society");
            var c = await CreateContributionAsync(org.Id);
            await PayAsync(c.Id, "John", 500m);
            await PayAsync(c.Id, "Mary", 1_000m);
            await PayAsync(c.Id, "John", 250m, new DateTime(2026, 12, 2));
            var wrong = await PayAsync(c.Id, "Peter", 400m);
            await Payments.ReverseAsync(wrong.Id, new ReverseTransactionDto { Reason = "Duplicate" });
            await SpendAsync(c.Id, "Venue", 2_000m);

            var register = await Reports.GetReportAsync(new OrganisationReportInput
            {
                OrganisationId = org.Id,
                ContributionId = c.Id,
                ReportType = OrganisationReportType.ContributorPaymentRegister,
            });
            register.OrganisationName.ShouldBe("Pretoria Community Society");
            register.ContributionName.ShouldBe("2026 End Year Function");
            register.Rows.Count.ShouldBe(4);
            register.Rows.Count(r => r.IsReversed).ShouldBe(1);
            register.Totals.Single(t => t.Label == "Total collected").Value.ShouldBe(1_750m);
            register.Totals.Single(t => t.Label == "Reversed amount (excluded)").Value.ShouldBe(400m);
            register.Summary.ReversedCount.ShouldBe(1);
            register.Summary.ReversedAmount.ShouldBe(400m);
            register.Summary.TotalCollected.ShouldBe(1_750m);
            register.Summary.ContributorCount.ShouldBe(2);

            var statement = await Reports.GetReportAsync(new OrganisationReportInput
            {
                OrganisationId = org.Id,
                ReportType = OrganisationReportType.ContributorStatement,
                ContributorName = "  JOHN ",
            });
            statement.ContributorName.ShouldBe("John");
            statement.Totals.Single(t => t.Label == "Total contributed").Value.ShouldBe(750m);
            statement.Summary.TotalCollected.ShouldBe(750m); // only John's payments
            statement.Summary.TotalExpenses.ShouldBe(0m);
            statement.Summary.ContributorCount.ShouldBe(1);

            var summary = await Reports.GetReportAsync(new OrganisationReportInput { OrganisationId = org.Id, ReportType = OrganisationReportType.OrganisationFinancialSummary });
            summary.Totals.Single(t => t.Label == "Available balance").Value.ShouldBe(-250m);

            var november = await Reports.GetReportAsync(new OrganisationReportInput
            {
                OrganisationId = org.Id,
                ReportType = OrganisationReportType.IncomeVsExpenses,
                FromDate = new DateTime(2026, 11, 1),
                ToDate = new DateTime(2026, 11, 30),
            });
            november.Totals.Single(t => t.Label == "Total income").Value.ShouldBe(1_500m);
            november.Totals.Single(t => t.Label == "Total expenses").Value.ShouldBe(0m);

            await Should.ThrowAsync<AbpValidationException>(() => Reports.GetReportAsync(new OrganisationReportInput
            {
                OrganisationId = org.Id,
                ReportType = OrganisationReportType.ContributorStatement,
            }));
        }

        [Fact]
        public async Task Reports_can_span_all_organisations_and_any_selection_of_events()
        {
            Guid foreignEventId;
            using (SignInAs(UserB))
            {
                var foreignOrg = await CreateOrganisationAsync("Someone else's club");
                var foreignEvent = await CreateContributionAsync(foreignOrg.Id, "Their event");
                await PayAsync(foreignEvent.Id, "Outsider", 9_999m);
                foreignEventId = foreignEvent.Id;
            }

            using var _ = SignInAs(UserA);

            var choir = await CreateOrganisationAsync("CVC Choral");
            var society = await CreateOrganisationAsync("Pretoria Community Society");
            var yearEnd = await CreateContributionAsync(choir.Id, "Year End Function");
            var outing = await CreateContributionAsync(choir.Id, "December Outing");
            var agm = await CreateContributionAsync(society.Id, "Annual General Meeting");
            await PayAsync(yearEnd.Id, "John", 2_210m);
            await PayAsync(outing.Id, "Mary", 300m);
            await PayAsync(agm.Id, "Peter", 100m);
            await SpendAsync(outing.Id, "Bus", 50m);

            // No organisation chosen: every organisation of the user, with an Organisation column.
            var all = await Reports.GetReportAsync(new OrganisationReportInput { ReportType = OrganisationReportType.OrganisationFinancialSummary });
            all.OrganisationName.ShouldBe("All organisations");
            all.ContributionName.ShouldBeNull();
            all.Columns[0].Key.ShouldBe("organisation");
            all.Rows.Count.ShouldBe(3);
            all.Rows.ShouldAllBe(r => r.ContributionId.HasValue);
            all.Rows.Select(r => (string?)r.Cells[0]).Distinct().OrderBy(n => n).ShouldBe(new[] { "CVC Choral", "Pretoria Community Society" });
            all.Totals.Single(t => t.Label == "Total collected").Value.ShouldBe(2_610m); // the other user's R9,999 is not included
            all.Totals.Single(t => t.Label == "Total expenses").Value.ShouldBe(50m);
            all.Summary.TotalCollected.ShouldBe(2_610m);
            all.Summary.PaymentCount.ShouldBe(3);
            all.Summary.TotalExpenses.ShouldBe(50m);
            all.Summary.ExpenseCount.ShouldBe(1);
            all.Summary.AvailableBalance.ShouldBe(2_560m);
            all.Summary.ContributorCount.ShouldBe(3);
            all.Summary.EventCount.ShouldBe(3);
            all.GeneratedBy.ShouldNotBeNullOrWhiteSpace();

            // Several events, across organisations.
            var picked = await Reports.GetReportAsync(new OrganisationReportInput
            {
                ReportType = OrganisationReportType.ContributorPaymentRegister,
                ContributionIds = new() { outing.Id, agm.Id },
            });
            picked.ContributionNames.ShouldBe(new[] { "December Outing", "Annual General Meeting" }, ignoreOrder: true);
            picked.Rows.Count.ShouldBe(2);
            picked.Columns.ShouldContain(c => c.Key == "organisation");
            picked.Totals.Single(t => t.Label == "Total collected").Value.ShouldBe(400m);

            // Several events within one organisation: no Organisation column needed.
            var oneOrg = await Reports.GetReportAsync(new OrganisationReportInput
            {
                ReportType = OrganisationReportType.ContributionCollection,
                OrganisationId = choir.Id,
                ContributionIds = new() { yearEnd.Id, outing.Id },
            });
            oneOrg.OrganisationName.ShouldBe("CVC Choral");
            oneOrg.Columns.ShouldNotContain(c => c.Key == "organisation");
            oneOrg.Totals.Single(t => t.Label == "Total collected").Value.ShouldBe(2_510m);

            // An event outside the chosen organisation, or someone else's event, is refused.
            await Should.ThrowAsync<EntityNotFoundException>(() => Reports.GetReportAsync(new OrganisationReportInput
            {
                ReportType = OrganisationReportType.ContributionCollection,
                OrganisationId = choir.Id,
                ContributionIds = new() { agm.Id },
            }));
            await Should.ThrowAsync<EntityNotFoundException>(() => Reports.GetReportAsync(new OrganisationReportInput
            {
                ReportType = OrganisationReportType.ContributorPaymentRegister,
                ContributionIds = new() { yearEnd.Id, foreignEventId },
            }));

            // A cross-organisation export lists the organisation and every selected event.
            var csv = await Reports.GetExportAsync(new OrganisationReportExportInput
            {
                ReportType = OrganisationReportType.ContributorPaymentRegister,
                ContributionIds = new() { outing.Id, agm.Id },
                Format = ReportExportFormat.Csv,
            });
            using var reader = new StreamReader(csv.GetStream());
            var text = await reader.ReadToEndAsync();
            text.ShouldContain("All organisations");
            text.ShouldContain("December Outing");
            text.ShouldContain("Annual General Meeting");
            text.ShouldContain("Organisation,Contribution / Event");
        }

        [Theory]
        [InlineData(ReportExportFormat.Csv, "text/csv", ".csv")]
        [InlineData(ReportExportFormat.Excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx")]
        [InlineData(ReportExportFormat.Pdf, "application/pdf", ".pdf")]
        public async Task Every_report_exports_in_every_format(ReportExportFormat format, string contentType, string extension)
        {
            using var _ = SignInAs(UserA);

            var org = await CreateOrganisationAsync("Pretoria Community Society");
            var c = await CreateContributionAsync(org.Id);
            await PayAsync(c.Id, "John, \"JJ\" Smith", 500m);
            await PayAsync(c.Id, "=Mary", 1_000m);
            await SpendAsync(c.Id, "Venue", 2_000m);

            foreach (var type in Enum.GetValues<OrganisationReportType>())
            {
                var file = await Reports.GetExportAsync(new OrganisationReportExportInput
                {
                    OrganisationId = org.Id,
                    ContributionId = c.Id,
                    ReportType = type,
                    ContributorName = type == OrganisationReportType.ContributorStatement ? "John, \"JJ\" Smith" : null,
                    Format = format,
                });

                file.ContentType.ShouldBe(contentType);
                file.FileName.ShouldEndWith(extension);
                file.FileName.ShouldStartWith("Pretoria-Community-Society");

                using var ms = new MemoryStream();
                await file.GetStream().CopyToAsync(ms);
                var bytes = ms.ToArray();
                bytes.Length.ShouldBeGreaterThan(100);

                switch (format)
                {
                    case ReportExportFormat.Pdf:
                        Encoding.ASCII.GetString(bytes, 0, 4).ShouldBe("%PDF");
                        break;
                    case ReportExportFormat.Excel:
                        Encoding.ASCII.GetString(bytes, 0, 2).ShouldBe("PK");
                        break;
                    case ReportExportFormat.Csv:
                        var text = Encoding.UTF8.GetString(bytes);
                        text.ShouldContain("Pretoria Community Society");
                        text.ShouldContain("2026 End Year Function");
                        text.ShouldContain("Reporting period");
                        text.ShouldNotContain(",=Mary"); // formula injection neutralised
                        break;
                }
            }
        }
    }
}
