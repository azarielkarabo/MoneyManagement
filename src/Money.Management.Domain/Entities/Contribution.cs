using System;
using Money.Management.Enums;
using Money.Management.Organisations;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Money.Management.Entities
{
    /// <summary>
    /// An event or collection activity of an <see cref="Organisation"/>, e.g. "2026 End Year Function".
    /// Totals are never stored here; they are calculated from <see cref="ContributionPayment"/> and
    /// <see cref="ContributionExpense"/> rows (see <see cref="ContributionFinancials"/>).
    /// </summary>
    public class Contribution : FullAuditedAggregateRoot<Guid>
    {
        public Guid OrganisationId { get; private set; }
        public string Name { get; private set; } = null!;
        public string? Description { get; private set; }

        /// <summary>Suggested amount per contributor (optional).</summary>
        public decimal? ExpectedAmount { get; private set; }

        /// <summary>Total the event aims to raise (optional).</summary>
        public decimal? TargetAmount { get; private set; }

        public DateTime StartDate { get; private set; }
        public DateTime? DueDate { get; private set; }
        public ContributionStatus Status { get; private set; }

        public DateTime? ClosedTime { get; private set; }
        public DateTime? CancelledTime { get; private set; }
        public string? CancellationReason { get; private set; }

        protected Contribution() { }

        public Contribution(
            Guid id,
            Guid organisationId,
            string name,
            string? description,
            decimal? expectedAmount,
            decimal? targetAmount,
            DateTime startDate,
            DateTime? dueDate)
            : base(id)
        {
            OrganisationId = organisationId;
            Status = ContributionStatus.Open;
            Update(name, description, expectedAmount, targetAmount, startDate, dueDate);
        }

        public void Update(
            string name,
            string? description,
            decimal? expectedAmount,
            decimal? targetAmount,
            DateTime startDate,
            DateTime? dueDate)
        {
            if (Status == ContributionStatus.Cancelled)
                throw CancelledError();

            if (dueDate.HasValue && dueDate.Value.Date < startDate.Date)
            {
                throw new BusinessException(
                    MoneyManagementDomainErrorCodes.InvalidContributionDates,
                    "The due date cannot be before the start date.");
            }

            Name = ContributionRules.CleanRequired(name, nameof(Name), OrganisationConsts.MaxContributionNameLength);
            Description = ContributionRules.CleanOptionalText(description, nameof(Description), OrganisationConsts.MaxContributionDescriptionLength);
            ExpectedAmount = ContributionRules.EnsureValidOptionalAmount(expectedAmount, "Expected amount");
            TargetAmount = ContributionRules.EnsureValidOptionalAmount(targetAmount, "Target amount");
            StartDate = startDate.Date;
            DueDate = dueDate?.Date;
        }

        /// <summary>Stops collecting. Expenses can still be recorded.</summary>
        public void Close(DateTime now)
        {
            if (Status != ContributionStatus.Open)
                throw InvalidStatusChange("Only an open contribution can be closed.");

            Status = ContributionStatus.Closed;
            ClosedTime = now;
        }

        public void Reopen()
        {
            if (Status != ContributionStatus.Closed)
                throw InvalidStatusChange("Only a closed contribution can be reopened.");

            Status = ContributionStatus.Open;
            ClosedTime = null;
        }

        /// <summary>Calls the event off. Final; existing transactions stay on record.</summary>
        public void Cancel(string? reason, DateTime now)
        {
            if (Status == ContributionStatus.Cancelled)
                throw InvalidStatusChange("This contribution is already cancelled.");

            CancellationReason = ContributionRules.EnsureReason(reason);
            Status = ContributionStatus.Cancelled;
            CancelledTime = now;
        }

        public void EnsureCanAcceptPayments()
        {
            if (Status != ContributionStatus.Open)
            {
                throw new BusinessException(
                        MoneyManagementDomainErrorCodes.ContributionNotOpen,
                        "Payments can only be recorded or changed while the contribution is open.")
                    .WithData("ContributionId", Id);
            }
        }

        public void EnsureCanAcceptExpenses()
        {
            if (Status == ContributionStatus.Cancelled)
                throw CancelledError();
        }

        private BusinessException CancelledError() =>
            new BusinessException(
                    MoneyManagementDomainErrorCodes.ContributionCancelled,
                    "This contribution has been cancelled and can no longer be changed.")
                .WithData("ContributionId", Id);

        private BusinessException InvalidStatusChange(string message) =>
            new BusinessException(MoneyManagementDomainErrorCodes.InvalidContributionStatusChange, message)
                .WithData("ContributionId", Id)
                .WithData("Status", Status.ToString());
    }
}
