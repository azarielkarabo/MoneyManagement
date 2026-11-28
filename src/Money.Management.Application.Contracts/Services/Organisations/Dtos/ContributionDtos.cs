using System;
using System.ComponentModel.DataAnnotations;
using Money.Management.Enums;
using Money.Management.Organisations;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;

namespace Money.Management.Services.Organisations.Dtos
{
    /// <summary>Money figures for an event, calculated from payments and expenses (reversed excluded).</summary>
    public class ContributionFinancialsDto
    {
        public decimal? TargetAmount { get; set; }
        public decimal TotalCollected { get; set; }
        public decimal TotalExpenses { get; set; }

        /// <summary>MAX(Target - Collected, 0); null when there is no target.</summary>
        public decimal? RemainingTarget { get; set; }

        /// <summary>Collected - Expenses; negative when more was spent than collected.</summary>
        public decimal EventBalance { get; set; }

        /// <summary>Collected as % of target (2 decimals, may exceed 100); null when there is no target.</summary>
        public decimal? CollectionProgress { get; set; }

        /// <summary>Distinct contributor names (case and spacing ignored).</summary>
        public int ContributorCount { get; set; }
        public int PaymentCount { get; set; }
    }

    public class ContributionDto : AuditedEntityDto<Guid>, IHasConcurrencyStamp
    {
        public Guid OrganisationId { get; set; }
        public string OrganisationName { get; set; } = null!;
        public string Name { get; set; } = null!;
        public string? Description { get; set; }
        public decimal? ExpectedAmount { get; set; }
        public decimal? TargetAmount { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime? DueDate { get; set; }
        public ContributionStatus Status { get; set; }
        public DateTime? ClosedTime { get; set; }
        public DateTime? CancelledTime { get; set; }
        public string? CancellationReason { get; set; }
        public string ConcurrencyStamp { get; set; } = null!;

        public ContributionFinancialsDto Financials { get; set; } = new();

        /// <summary>True when any payment or expense exists: can't be deleted, only closed or cancelled.</summary>
        public bool HasFinancialHistory { get; set; }
    }

    public class GetContributionsInput : PagedAndSortedResultRequestDto
    {
        public Guid? OrganisationId { get; set; }
        public ContributionStatus? Status { get; set; }

        /// <summary>Searches the event name and description.</summary>
        public string? Filter { get; set; }

        /// <summary>Start date on or after.</summary>
        public DateTime? FromDate { get; set; }

        /// <summary>Start date on or before.</summary>
        public DateTime? ToDate { get; set; }
    }

    public class CreateContributionDto
    {
        [Required]
        public Guid OrganisationId { get; set; }

        [Required]
        [StringLength(OrganisationConsts.MaxContributionNameLength)]
        public string Name { get; set; } = null!;

        [StringLength(OrganisationConsts.MaxContributionDescriptionLength)]
        public string? Description { get; set; }

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Expected amount must be greater than zero.")]
        public decimal? ExpectedAmount { get; set; }

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Target amount must be greater than zero.")]
        public decimal? TargetAmount { get; set; }

        [Required]
        public DateTime StartDate { get; set; }

        public DateTime? DueDate { get; set; }
    }

    /// <summary>The organisation of a contribution can't be changed; status changes have their own endpoints.</summary>
    public class UpdateContributionDto : IHasConcurrencyStamp
    {
        [Required]
        [StringLength(OrganisationConsts.MaxContributionNameLength)]
        public string Name { get; set; } = null!;

        [StringLength(OrganisationConsts.MaxContributionDescriptionLength)]
        public string? Description { get; set; }

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Expected amount must be greater than zero.")]
        public decimal? ExpectedAmount { get; set; }

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Target amount must be greater than zero.")]
        public decimal? TargetAmount { get; set; }

        [Required]
        public DateTime StartDate { get; set; }

        public DateTime? DueDate { get; set; }

        public string ConcurrencyStamp { get; set; } = null!;
    }

    public class CancelContributionDto
    {
        [Required]
        [StringLength(OrganisationConsts.MaxReasonLength, MinimumLength = 1)]
        public string Reason { get; set; } = null!;
    }
}
