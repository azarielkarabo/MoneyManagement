using System;
using System.ComponentModel.DataAnnotations;
using Money.Management.Enums;
using Money.Management.Organisations;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;

namespace Money.Management.Services.Organisations.Dtos
{
    public class OrganisationDto : AuditedEntityDto<Guid>, IHasConcurrencyStamp
    {
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public string? ContactNumber { get; set; }
        public OrganisationStatus Status { get; set; }
        public string ConcurrencyStamp { get; set; } = null!;

        // Calculated from the transaction rows (reversed ones excluded).
        public int ContributionCount { get; set; }
        public decimal TotalCollected { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal AvailableBalance { get; set; }

        /// <summary>True when any payment or expense exists (reversed included): the organisation can't be deleted, only archived.</summary>
        public bool HasFinancialHistory { get; set; }
    }

    public class OrganisationLookupDto : EntityDto<Guid>
    {
        public string Name { get; set; } = null!;
        public OrganisationStatus Status { get; set; }
    }

    public class GetOrganisationsInput : PagedAndSortedResultRequestDto
    {
        /// <summary>Searches name, description and contact number.</summary>
        public string? Filter { get; set; }
        public OrganisationStatus? Status { get; set; }
    }

    public class CreateOrganisationDto
    {
        [Required]
        [StringLength(OrganisationConsts.MaxNameLength)]
        public string Name { get; set; } = null!;

        [StringLength(OrganisationConsts.MaxDescriptionLength)]
        public string? Description { get; set; }

        [StringLength(OrganisationConsts.MaxContactNumberLength)]
        [RegularExpression(@"^[0-9+()\-\s]*$", ErrorMessage = "Contact number may only contain digits, spaces, +, - and brackets.")]
        public string? ContactNumber { get; set; }

        [EnumDataType(typeof(OrganisationStatus))]
        public OrganisationStatus Status { get; set; } = OrganisationStatus.Active;
    }

    public class UpdateOrganisationDto : CreateOrganisationDto, IHasConcurrencyStamp
    {
        /// <summary>From the DTO that was edited; a stale value means someone else changed it first (HTTP 409).</summary>
        public string ConcurrencyStamp { get; set; } = null!;
    }
}
