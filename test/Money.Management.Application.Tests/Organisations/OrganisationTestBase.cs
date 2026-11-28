using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Money.Management.Enums;
using Money.Management.Services.Organisations;
using Money.Management.Services.Organisations.Dtos;
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Volo.Abp.Testing;

namespace Money.Management.Organisations
{
    public abstract class OrganisationTestBase : AbpIntegratedTest<MoneyManagementApplicationTestModule>
    {
        protected static readonly Guid UserA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        protected static readonly Guid UserB = Guid.Parse("22222222-2222-2222-2222-222222222222");

        protected IOrganisationAppService Organisations => GetRequiredService<IOrganisationAppService>();
        protected IContributionAppService Contributions => GetRequiredService<IContributionAppService>();
        protected IContributionPaymentAppService Payments => GetRequiredService<IContributionPaymentAppService>();
        protected IContributionExpenseAppService Expenses => GetRequiredService<IContributionExpenseAppService>();
        protected IOrganisationDashboardAppService Dashboard => GetRequiredService<IOrganisationDashboardAppService>();
        protected IOrganisationReportAppService Reports => GetRequiredService<IOrganisationReportAppService>();
        protected TestPermissionChecker PermissionChecker => GetRequiredService<TestPermissionChecker>();

        protected override void SetAbpApplicationCreationOptions(AbpApplicationCreationOptions options) => options.UseAutofac();

        /// <summary>Runs the code as the given signed-in user.</summary>
        protected IDisposable SignInAs(Guid userId) =>
            GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(AbpClaimTypes.UserId, userId.ToString()), new Claim(AbpClaimTypes.UserName, $"user-{userId:N}") },
                "Test")));

        protected Task<OrganisationDto> CreateOrganisationAsync(string name = "Pretoria Community Society") =>
            Organisations.CreateAsync(new CreateOrganisationDto { Name = name, ContactNumber = "012 345 6789" });

        protected Task<ContributionDto> CreateContributionAsync(Guid organisationId, string name = "2026 End Year Function", decimal? target = 10_000m) =>
            Contributions.CreateAsync(new CreateContributionDto
            {
                OrganisationId = organisationId,
                Name = name,
                TargetAmount = target,
                ExpectedAmount = 500m,
                StartDate = new DateTime(2026, 11, 1),
                DueDate = new DateTime(2026, 12, 15),
            });

        protected Task<ContributionPaymentDto> PayAsync(Guid contributionId, string name, decimal amount, DateTime? date = null, Guid? requestId = null) =>
            Payments.CreateAsync(new CreateContributionPaymentDto
            {
                ContributionId = contributionId,
                ContributorName = name,
                Amount = amount,
                PaymentDate = date ?? new DateTime(2026, 11, 28),
                PaymentMethod = ContributionPaymentMethod.Cash,
                ClientRequestId = requestId,
            });

        protected Task<ContributionExpenseDto> SpendAsync(Guid contributionId, string description, decimal amount) =>
            Expenses.CreateAsync(new CreateContributionExpenseDto
            {
                ContributionId = contributionId,
                Description = description,
                Amount = amount,
                ExpenseDate = new DateTime(2026, 12, 1),
            });
    }
}
