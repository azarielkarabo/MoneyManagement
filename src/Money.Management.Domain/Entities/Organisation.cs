using System;
using Money.Management.Enums;
using Money.Management.Organisations;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Money.Management.Entities
{
    /// <summary>
    /// A society, club or group that collects money for events. Not a membership register:
    /// contributors are captured by name on each <see cref="ContributionPayment"/>.
    /// Owned by the user who created it (<see cref="UserId"/>); nobody else can see it.
    /// </summary>
    public class Organisation : FullAuditedAggregateRoot<Guid>
    {
        public Guid UserId { get; private set; }
        public string Name { get; private set; } = null!;
        public string? Description { get; private set; }
        public string? ContactNumber { get; private set; }
        public OrganisationStatus Status { get; private set; }

        protected Organisation() { }

        public Organisation(Guid id, Guid userId, string name, string? description, string? contactNumber, OrganisationStatus status)
            : base(id)
        {
            UserId = userId;
            Update(name, description, contactNumber);
            SetStatus(status);
        }

        public void Update(string name, string? description, string? contactNumber)
        {
            Name = ContributionRules.CleanRequired(name, nameof(Name), OrganisationConsts.MaxNameLength);
            Description = ContributionRules.CleanOptionalText(description, nameof(Description), OrganisationConsts.MaxDescriptionLength);
            ContactNumber = ContributionRules.CleanOptional(contactNumber, nameof(ContactNumber), OrganisationConsts.MaxContactNumberLength);
        }

        public void SetStatus(OrganisationStatus status)
        {
            if (!Enum.IsDefined(typeof(OrganisationStatus), status))
                throw new ArgumentOutOfRangeException(nameof(status));

            Status = status;
        }

        public void EnsureCanAddContributions()
        {
            if (Status != OrganisationStatus.Active)
            {
                throw new BusinessException(
                        MoneyManagementDomainErrorCodes.OrganisationNotActive,
                        "New contributions can only be added to an active organisation.")
                    .WithData("OrganisationId", Id);
            }
        }
    }
}
