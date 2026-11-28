using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Money.Management.Enums;
using Money.Management.Organisations;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;

namespace Money.Management.Services.Organisations.Dtos
{
    // ── Payments ────────────────────────────────────────────────────────────

    public class ContributionPaymentDto : AuditedEntityDto<Guid>, IHasConcurrencyStamp
    {
        public Guid ContributionId { get; set; }
        public string ContributorName { get; set; } = null!;
        public decimal Amount { get; set; }
        public DateTime PaymentDate { get; set; }
        public ContributionPaymentMethod PaymentMethod { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? Notes { get; set; }

        public Guid RecordedById { get; set; }
        public string? RecordedByName { get; set; }

        public bool IsReversed { get; set; }
        public DateTime? ReversedTime { get; set; }
        public Guid? ReversedById { get; set; }
        public string? ReversedByName { get; set; }
        public string? ReversalReason { get; set; }

        public string ConcurrencyStamp { get; set; } = null!;
    }

    public class GetContributionPaymentsInput : PagedAndSortedResultRequestDto
    {
        [Required]
        public Guid ContributionId { get; set; }

        /// <summary>Searches contributor name, reference number and notes.</summary>
        public string? Filter { get; set; }

        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public ContributionPaymentMethod? PaymentMethod { get; set; }

        /// <summary>Reversed payments are shown (marked) by default so the register stays complete.</summary>
        public bool IncludeReversed { get; set; } = true;
    }

    public class CreateContributionPaymentDto
    {
        [Required]
        public Guid ContributionId { get; set; }

        [Required]
        [StringLength(OrganisationConsts.MaxContributorNameLength, MinimumLength = 1)]
        public string ContributorName { get; set; } = null!;

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Amount must be greater than zero.")]
        public decimal Amount { get; set; }

        [Required]
        public DateTime PaymentDate { get; set; }

        [EnumDataType(typeof(ContributionPaymentMethod))]
        public ContributionPaymentMethod PaymentMethod { get; set; }

        [StringLength(OrganisationConsts.MaxReferenceNumberLength)]
        public string? ReferenceNumber { get; set; }

        [StringLength(OrganisationConsts.MaxNotesLength)]
        public string? Notes { get; set; }

        /// <summary>Generated once per form by the client; resubmitting the same value never creates a duplicate.</summary>
        public Guid? ClientRequestId { get; set; }
    }

    public class UpdateContributionPaymentDto : IHasConcurrencyStamp
    {
        [Required]
        [StringLength(OrganisationConsts.MaxContributorNameLength, MinimumLength = 1)]
        public string ContributorName { get; set; } = null!;

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Amount must be greater than zero.")]
        public decimal Amount { get; set; }

        [Required]
        public DateTime PaymentDate { get; set; }

        [EnumDataType(typeof(ContributionPaymentMethod))]
        public ContributionPaymentMethod PaymentMethod { get; set; }

        [StringLength(OrganisationConsts.MaxReferenceNumberLength)]
        public string? ReferenceNumber { get; set; }

        [StringLength(OrganisationConsts.MaxNotesLength)]
        public string? Notes { get; set; }

        public string ConcurrencyStamp { get; set; } = null!;
    }

    /// <summary>One person's payments to one contribution, grouped by name (case and spacing ignored).</summary>
    public class ContributorSummaryDto
    {
        /// <summary>The spelling used on the most recent payment.</summary>
        public string ContributorName { get; set; } = null!;

        /// <summary>Every spelling seen for this person, so near-duplicates can be spotted and renamed.</summary>
        public List<string> NameVariants { get; set; } = new();

        public decimal TotalAmount { get; set; }
        public int PaymentCount { get; set; }
        public DateTime FirstPaymentDate { get; set; }
        public DateTime LastPaymentDate { get; set; }
    }

    public class GetContributorSummariesInput
    {
        [Required]
        public Guid ContributionId { get; set; }

        public string? Filter { get; set; }
    }

    public class RenameContributorDto
    {
        [Required]
        public Guid ContributionId { get; set; }

        [Required]
        [StringLength(OrganisationConsts.MaxContributorNameLength, MinimumLength = 1)]
        public string CurrentName { get; set; } = null!;

        [Required]
        [StringLength(OrganisationConsts.MaxContributorNameLength, MinimumLength = 1)]
        public string NewName { get; set; } = null!;
    }

    public class RenameContributorResultDto
    {
        public int UpdatedPaymentCount { get; set; }
    }

    // ── Expenses ────────────────────────────────────────────────────────────

    public class ContributionExpenseDto : AuditedEntityDto<Guid>, IHasConcurrencyStamp
    {
        public Guid ContributionId { get; set; }
        public string Description { get; set; } = null!;
        public decimal Amount { get; set; }
        public DateTime ExpenseDate { get; set; }
        public string? Notes { get; set; }

        public Guid RecordedById { get; set; }
        public string? RecordedByName { get; set; }

        public bool IsReversed { get; set; }
        public DateTime? ReversedTime { get; set; }
        public Guid? ReversedById { get; set; }
        public string? ReversedByName { get; set; }
        public string? ReversalReason { get; set; }

        public string ConcurrencyStamp { get; set; } = null!;
    }

    public class GetContributionExpensesInput : PagedAndSortedResultRequestDto
    {
        [Required]
        public Guid ContributionId { get; set; }

        /// <summary>Searches description and notes.</summary>
        public string? Filter { get; set; }

        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public bool IncludeReversed { get; set; } = true;
    }

    public class CreateContributionExpenseDto
    {
        [Required]
        public Guid ContributionId { get; set; }

        [Required]
        [StringLength(OrganisationConsts.MaxExpenseDescriptionLength, MinimumLength = 1)]
        public string Description { get; set; } = null!;

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Amount must be greater than zero.")]
        public decimal Amount { get; set; }

        [Required]
        public DateTime ExpenseDate { get; set; }

        [StringLength(OrganisationConsts.MaxNotesLength)]
        public string? Notes { get; set; }

        public Guid? ClientRequestId { get; set; }
    }

    public class UpdateContributionExpenseDto : IHasConcurrencyStamp
    {
        [Required]
        [StringLength(OrganisationConsts.MaxExpenseDescriptionLength, MinimumLength = 1)]
        public string Description { get; set; } = null!;

        [Range(OrganisationConsts.MinAmount, OrganisationConsts.MaxAmount, ErrorMessage = "Amount must be greater than zero.")]
        public decimal Amount { get; set; }

        [Required]
        public DateTime ExpenseDate { get; set; }

        [StringLength(OrganisationConsts.MaxNotesLength)]
        public string? Notes { get; set; }

        public string ConcurrencyStamp { get; set; } = null!;
    }

    // ── Shared ──────────────────────────────────────────────────────────────

    public class ReverseTransactionDto
    {
        [Required]
        [StringLength(OrganisationConsts.MaxReasonLength, MinimumLength = 1)]
        public string Reason { get; set; } = null!;
    }

    /// <summary>One change from ABP's entity change history (who changed what, from/to).</summary>
    public class TransactionChangeDto
    {
        public DateTime ChangeTime { get; set; }

        /// <summary>Created, Updated or Deleted.</summary>
        public string ChangeType { get; set; } = null!;
        public string? UserName { get; set; }
        public List<TransactionPropertyChangeDto> PropertyChanges { get; set; } = new();
    }

    public class TransactionPropertyChangeDto
    {
        public string PropertyName { get; set; } = null!;
        public string? OriginalValue { get; set; }
        public string? NewValue { get; set; }
    }
}
