using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Money.Management.Organisations;

namespace Money.Management.Services.Organisations.Dtos
{
    public enum OrganisationReportType
    {
        /// <summary>Per event: status, target, collected, expenses, balance.</summary>
        OrganisationFinancialSummary = 0,

        /// <summary>Per event: target vs collected, remaining, progress, contributors.</summary>
        ContributionCollection = 1,

        /// <summary>Every payment (reversed ones marked).</summary>
        ContributorPaymentRegister = 2,

        /// <summary>One contributor's payments. Needs ContributorName.</summary>
        ContributorStatement = 3,

        /// <summary>Every expense (reversed ones marked).</summary>
        EventExpenses = 4,

        /// <summary>Per month: income, expenses, net.</summary>
        IncomeVsExpenses = 5,
    }

    public enum ReportExportFormat
    {
        Csv = 0,
        Excel = 1,
        Pdf = 2,
    }

    public class OrganisationReportInput : IValidatableObject
    {
        [Required]
        [EnumDataType(typeof(OrganisationReportType))]
        public OrganisationReportType ReportType { get; set; }

        /// <summary>Limit to one organisation; leave empty to report across all of the user's organisations.</summary>
        public Guid? OrganisationId { get; set; }

        /// <summary>Limit to these contributions/events (any organisation); leave empty for every event in scope.</summary>
        public List<Guid>? ContributionIds { get; set; }

        /// <summary>Limit to one contribution/event (shorthand for a single <see cref="ContributionIds"/> entry).</summary>
        public Guid? ContributionId { get; set; }

        public List<Guid> GetSelectedContributionIds()
        {
            var ids = new List<Guid>(ContributionIds ?? new List<Guid>());
            if (ContributionId.HasValue) ids.Add(ContributionId.Value);
            return ids.Where(id => id != Guid.Empty).Distinct().ToList();
        }

        /// <summary>Required for <see cref="OrganisationReportType.ContributorStatement"/>.</summary>
        [StringLength(OrganisationConsts.MaxContributorNameLength)]
        public string? ContributorName { get; set; }

        /// <summary>Transactions dated on or after.</summary>
        public DateTime? FromDate { get; set; }

        /// <summary>Transactions dated on or before.</summary>
        public DateTime? ToDate { get; set; }

        /// <summary>List reversed transactions (marked, never counted in totals).</summary>
        public bool IncludeReversed { get; set; } = true;

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (ReportType == OrganisationReportType.ContributorStatement && string.IsNullOrWhiteSpace(ContributorName))
                yield return new ValidationResult("Contributor name is required for a contributor statement.", new[] { nameof(ContributorName) });

            if (GetSelectedContributionIds().Count > 500)
                yield return new ValidationResult("Select at most 500 events.", new[] { nameof(ContributionIds) });

            if (FromDate.HasValue && ToDate.HasValue && FromDate.Value.Date > ToDate.Value.Date)
                yield return new ValidationResult("The start of the period must be before its end.", new[] { nameof(FromDate), nameof(ToDate) });
        }
    }

    public class OrganisationReportExportInput : OrganisationReportInput
    {
        [EnumDataType(typeof(ReportExportFormat))]
        public ReportExportFormat Format { get; set; }
    }

    /// <summary>
    /// A report as a table plus totals, used both for on-screen display and for every export format,
    /// so screen and file always show the same figures.
    /// </summary>
    public class OrganisationReportDto
    {
        public OrganisationReportType ReportType { get; set; }
        public string Title { get; set; } = null!;
        /// <summary>The organisation reported on, or "All organisations".</summary>
        public string OrganisationName { get; set; } = null!;

        /// <summary>Selected event names for headings ("A, B, C" or "5 selected events"); null when every event is included.</summary>
        public string? ContributionName { get; set; }

        /// <summary>Every selected event; empty when every event is included.</summary>
        public List<string> ContributionNames { get; set; } = new();
        public string? ContributorName { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public DateTime GeneratedAt { get; set; }

        /// <summary>Display name of the user who generated the report.</summary>
        public string? GeneratedBy { get; set; }

        /// <summary>Headline figures for the report's scope (reversed transactions excluded, but counted separately).</summary>
        public ReportSummaryDto Summary { get; set; } = new();

        public List<ReportColumnDto> Columns { get; set; } = new();
        public List<ReportRowDto> Rows { get; set; } = new();
        public List<ReportTotalDto> Totals { get; set; } = new();

        /// <summary>Explanations printed under the table, e.g. how reversed transactions are treated.</summary>
        public List<string> Notes { get; set; } = new();
    }

    public class ReportSummaryDto
    {
        public decimal TotalCollected { get; set; }
        public int PaymentCount { get; set; }
        public decimal TotalExpenses { get; set; }
        public int ExpenseCount { get; set; }

        /// <summary>Collected - Expenses.</summary>
        public decimal AvailableBalance { get; set; }

        /// <summary>Distinct contributor names (case and spacing ignored).</summary>
        public int ContributorCount { get; set; }

        /// <summary>Events in the report's scope.</summary>
        public int EventCount { get; set; }

        /// <summary>Reversed payments and expenses in scope: listed for the record, never in the totals above.</summary>
        public int ReversedCount { get; set; }
        public decimal ReversedAmount { get; set; }
    }

    public static class ReportColumnType
    {
        public const string Text = "text";
        public const string Money = "money";
        public const string Date = "date";
        public const string Number = "number";
        public const string Percent = "percent";
    }

    public class ReportColumnDto
    {
        public string Key { get; set; } = null!;
        public string Label { get; set; } = null!;

        /// <summary>One of <see cref="ReportColumnType"/>.</summary>
        public string Type { get; set; } = ReportColumnType.Text;
    }

    public class ReportRowDto
    {
        /// <summary>The event the row belongs to (null for rows that aren't about one event, e.g. a month).</summary>
        public Guid? ContributionId { get; set; }

        /// <summary>Values in column order: string, decimal, int, DateTime or null.</summary>
        public List<object?> Cells { get; set; } = new();

        /// <summary>A reversed transaction: listed for the record, excluded from totals.</summary>
        public bool IsReversed { get; set; }
    }

    public class ReportTotalDto
    {
        public string Label { get; set; } = null!;
        public decimal Value { get; set; }

        /// <summary><see cref="ReportColumnType.Money"/> or <see cref="ReportColumnType.Number"/>.</summary>
        public string Type { get; set; } = ReportColumnType.Money;
    }
}
