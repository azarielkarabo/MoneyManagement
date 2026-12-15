using System;
using System.Threading.Tasks;
using Money.Management.Entities;
using Money.Management.Enums;
using Money.Management.Organisations;
using Money.Management.Services.credits;
using Money.Management.Services.credits.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Money.Management.Credits
{
    /// <summary>A lender (UserA) with a borrower (UserB), and shortcuts to lend to them.</summary>
    public abstract class CreditTestBase : OrganisationTestBase
    {
        protected ICreditAppService Credits => GetRequiredService<ICreditAppService>();
        protected IRepository<Credit, Guid> CreditRepository => GetRequiredService<IRepository<Credit, Guid>>();

        protected async Task<Borrower> SeedBorrowerAsync()
        {
            // The lender and borrower records point at real accounts.
            var users = GetRequiredService<IRepository<IdentityUser, Guid>>();
            await users.InsertAsync(new IdentityUser(UserA, "lender", "lender@example.com"), autoSave: true);
            await users.InsertAsync(new IdentityUser(UserB, "borrower", "borrower@example.com"), autoSave: true);

            var lender = new Lender(Guid.NewGuid(), UserA, "Owner");
            await GetRequiredService<IRepository<Lender, Guid>>().InsertAsync(lender, autoSave: true);
            return await AddBorrowerAsync(lender.Id);
        }

        protected async Task<Borrower> AddBorrowerAsync(Guid lenderId)
        {
            var borrower = new Borrower(Guid.NewGuid(), lenderId, "Test", "Borrower", null,
                IdentificationType.SouthAfricanId, null, null, "1 Main Road", 10_000m);
            borrower.AssignUser(UserB);
            return await GetRequiredService<IRepository<Borrower, Guid>>().InsertAsync(borrower, autoSave: true);
        }

        protected Task<CreditDto> LendAsync(Guid borrowerId, decimal rate = 30m, decimal principal = 1_000m) => Credits.CreateAsync(new CreateCreditDto
        {
            BorrowerId = borrowerId,
            PrincipalAmount = principal,
            InterestRate = rate,
            DisbursementDate = DateTime.UtcNow,
            DueDate = DateTime.UtcNow.AddMonths(1),
        });

        protected async Task SetStatusAsync(Guid creditId, CreditStatus status)
        {
            var credit = await CreditRepository.GetAsync(creditId);
            credit.Status = status;
            await CreditRepository.UpdateAsync(credit, autoSave: true);
        }
    }
}
