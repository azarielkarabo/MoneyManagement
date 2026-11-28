using System;
using Money.Management.Enums;
using Money.Management.Organisations;

namespace Money.Management.Entities
{
    /// <summary>
    /// One payment by one person towards a <see cref="Contribution"/>. The contributor is just a typed name:
    /// no member record or user account. The same person can pay many times; every payment stays its own row,
    /// and per-person totals group on <see cref="NormalizedContributorName"/>.
    /// </summary>
    public class ContributionPayment : ContributionTransaction
    {
        public string ContributorName { get; private set; } = null!;

        /// <summary>Grouping key: see <see cref="ContributionRules.NormalizeContributorName"/>.</summary>
        public string NormalizedContributorName { get; private set; } = null!;

        public DateTime PaymentDate { get; private set; }
        public ContributionPaymentMethod PaymentMethod { get; private set; }
        public string? ReferenceNumber { get; private set; }
        public string? Notes { get; private set; }

        protected ContributionPayment() { }

        public ContributionPayment(
            Guid id,
            Guid contributionId,
            string contributorName,
            decimal amount,
            DateTime paymentDate,
            ContributionPaymentMethod paymentMethod,
            string? referenceNumber,
            string? notes,
            Guid recordedById,
            Guid? clientRequestId)
            : base(id, contributionId, amount, recordedById, clientRequestId)
        {
            SetDetails(contributorName, paymentDate, paymentMethod, referenceNumber, notes);
        }

        /// <summary>Corrects a payment. The previous values are kept in the entity change history.</summary>
        public void Correct(
            string contributorName,
            decimal amount,
            DateTime paymentDate,
            ContributionPaymentMethod paymentMethod,
            string? referenceNumber,
            string? notes)
        {
            EnsureNotReversed();
            Amount = ContributionRules.EnsureValidAmount(amount, nameof(Amount));
            SetDetails(contributorName, paymentDate, paymentMethod, referenceNumber, notes);
        }

        /// <summary>Fixes the spelling of the contributor's name (also allowed on reversed payments, for consistent history).</summary>
        public void RenameContributor(string contributorName)
        {
            ContributorName = ContributionRules.CleanRequired(contributorName, nameof(ContributorName), OrganisationConsts.MaxContributorNameLength);
            NormalizedContributorName = ContributionRules.NormalizeContributorName(ContributorName);
        }

        private void SetDetails(
            string contributorName,
            DateTime paymentDate,
            ContributionPaymentMethod paymentMethod,
            string? referenceNumber,
            string? notes)
        {
            if (!Enum.IsDefined(typeof(ContributionPaymentMethod), paymentMethod))
                throw new ArgumentOutOfRangeException(nameof(paymentMethod));

            RenameContributor(contributorName);
            PaymentDate = paymentDate.Date;
            PaymentMethod = paymentMethod;
            ReferenceNumber = ContributionRules.CleanOptional(referenceNumber, nameof(ReferenceNumber), OrganisationConsts.MaxReferenceNumberLength);
            Notes = ContributionRules.CleanOptionalText(notes, nameof(Notes), OrganisationConsts.MaxNotesLength);
        }
    }
}
