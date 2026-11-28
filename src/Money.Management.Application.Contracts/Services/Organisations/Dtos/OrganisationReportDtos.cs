using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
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

        [Required]
        public Guid OrganisationId { get; set; }

        /// <summary>Limit to one contribution/event.</summary>
        public Guid? ContributionId { get; set; }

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
        public string OrganisationName { get; set; } = null!;
        public string? ContributionName { get; set; }
        public string? ContributorName { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public DateTime GeneratedAt { get; set; }

        public List<ReportColumnDto> Columns { get; set; } = new();
        public List<ReportRowDto> Rows { get; set; } = new();
        public List<ReportTotalDto> Totals { get; set; } = new();

        /// <summary>Explanations printed under the table, e.g. how reversed transactions are treated.</summary>
        public List<string> Notes { get; set; } = new();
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
