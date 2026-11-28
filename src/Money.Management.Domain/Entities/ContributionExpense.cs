using System;
using Money.Management.Organisations;

namespace Money.Management.Entities
{
    /// <summary>Money spent on a <see cref="Contribution"/>/event, e.g. venue, catering or transport.</summary>
    public class ContributionExpense : ContributionTransaction
    {
        public string Description { get; private set; } = null!;
        public DateTime ExpenseDate { get; private set; }
        public string? Notes { get; private set; }

        protected ContributionExpense() { }

        public ContributionExpense(
            Guid id,
            Guid contributionId,
            string description,
            decimal amount,
            DateTime expenseDate,
            string? notes,
            Guid recordedById,
            Guid? clientRequestId)
            : base(id, contributionId, amount, recordedById, clientRequestId)
        {
            SetDetails(description, expenseDate, notes);
        }

        /// <summary>Corrects an expense. The previous values are kept in the entity change history.</summary>
        public void Correct(string description, decimal amount, DateTime expenseDate, string? notes)
        {
            EnsureNotReversed();
            Amount = ContributionRules.EnsureValidAmount(amount, nameof(Amount));
            SetDetails(description, expenseDate, notes);
        }

        private void SetDetails(string description, DateTime expenseDate, string? notes)
        {
            Description = ContributionRules.CleanRequired(description, nameof(Description), OrganisationConsts.MaxExpenseDescriptionLength);
            ExpenseDate = expenseDate.Date;
            Notes = ContributionRules.CleanOptionalText(notes, nameof(Notes), OrganisationConsts.MaxNotesLength);
        }
    }
}
