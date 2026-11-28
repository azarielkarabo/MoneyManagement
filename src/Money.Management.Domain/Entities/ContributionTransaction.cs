using System;
using Money.Management.Organisations;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Money.Management.Entities
{
    /// <summary>
    /// Base for money moving in or out of a <see cref="Contribution"/>. These rows are never deleted:
    /// a mistake is either corrected (each change is kept in ABP's entity history) or reversed,
    /// which keeps the row on record but excludes it from every total.
    /// Not soft-deletable on purpose, so a record cannot disappear quietly.
    /// </summary>
    public abstract class ContributionTransaction : AuditedAggregateRoot<Guid>
    {
        public Guid ContributionId { get; protected set; }
        public decimal Amount { get; protected set; }

        /// <summary>The user who recorded the transaction.</summary>
        public Guid RecordedById { get; protected set; }

        /// <summary>
        /// Sent by the client once per form submission. A repeat with the same value (double click,
        /// network retry) returns the existing record instead of creating a second one.
        /// </summary>
        public Guid? ClientRequestId { get; protected set; }

        public bool IsReversed { get; protected set; }
        public DateTime? ReversedTime { get; protected set; }
        public Guid? ReversedById { get; protected set; }
        public string? ReversalReason { get; protected set; }

        protected ContributionTransaction() { }

        protected ContributionTransaction(Guid id, Guid contributionId, decimal amount, Guid recordedById, Guid? clientRequestId)
            : base(id)
        {
            ContributionId = contributionId;
            Amount = ContributionRules.EnsureValidAmount(amount, nameof(Amount));
            RecordedById = recordedById;
            ClientRequestId = clientRequestId;
        }

        public void Reverse(Guid reversedById, string? reason, DateTime now)
        {
            EnsureNotReversed();
            ReversalReason = ContributionRules.EnsureReason(reason);
            IsReversed = true;
            ReversedById = reversedById;
            ReversedTime = now;
        }

        protected void EnsureNotReversed()
        {
            if (IsReversed)
            {
                throw new BusinessException(
                        MoneyManagementDomainErrorCodes.TransactionAlreadyReversed,
                        "This transaction has been reversed and can no longer be changed.")
                    .WithData("TransactionId", Id);
            }
        }
    }
}
