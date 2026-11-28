using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Money.Management.Entities;
using Money.Management.Enums;
using Money.Management.Organisations;
using Money.Management.Permissions;
using Money.Management.Services.Organisations.Dtos;
using Money.Management.Services.Organisations.Exporting;
using Volo.Abp.Content;
using Volo.Abp.Domain.Entities;

namespace Money.Management.Services.Organisations
{
    /// <summary>
    /// Organisation reports. Every figure is calculated from the payment and expense rows; reversed rows can be
    /// listed for the record but are never counted in a total. Screen and exports use the same report data.
    /// </summary>
    [Authorize(MoneyManagementPermissions.OrganisationReports.Default)]
    public class OrganisationReportAppService : OrganisationAppServiceBase, IOrganisationReportAppService
    {
        private const string ReversedNote = "Reversed transactions are listed for the audit record but are excluded from every total.";
        private const string CurrencyNote = "Amounts are in South African Rand (R).";

        private readonly OrganisationReportExporter _exporter;

        public OrganisationReportAppService(OrganisationReportExporter exporter)
        {
            _exporter = exporter;
        }

        public async Task<OrganisationReportDto> GetReportAsync(OrganisationReportInput input)
        {
            var data = await LoadAsync(input);

            var report = input.ReportType switch
            {
                OrganisationReportType.OrganisationFinancialSummary => BuildFinancialSummary(data),
                OrganisationReportType.ContributionCollection => BuildCollectionReport(data),
                OrganisationReportType.ContributorPaymentRegister => BuildPaymentRegister(data),
                OrganisationReportType.ContributorStatement => BuildContributorStatement(data),
                OrganisationReportType.EventExpenses => BuildExpensesReport(data),
                OrganisationReportType.IncomeVsExpenses => BuildIncomeVsExpenses(data),
                _ => throw new ArgumentOutOfRangeException(nameof(input.ReportType)),
            };

            report.ReportType = input.ReportType;
            report.OrganisationName = data.Organisation.Name;
            report.ContributionName = data.SingleContribution?.Name;
            report.FromDate = input.FromDate?.Date;
            report.ToDate = input.ToDate?.Date;
            report.GeneratedAt = Clock.Now;
            report.Notes.Add(CurrencyNote);
            return report;
        }

        [Authorize(MoneyManagementPermissions.OrganisationReports.Export)]
        public async Task<IRemoteStreamContent> GetExportAsync(OrganisationReportExportInput input)
        {
            var report = await GetReportAsync(input);
            var file = _exporter.Export(report, input.Format);
            return new RemoteStreamContent(new MemoryStream(file.Content), file.FileName, file.ContentType);
        }

        // ── Data ───────────────────────────────────────────────────────────────

        private sealed class ReportData
        {
            public Organisation Organisation { get; init; } = null!;
            public Contribution? SingleContribution { get; init; }
            public List<Contribution> Contributions { get; init; } = new();

            /// <summary>Payments/expenses in the period, reversed included (callers decide).</summary>
            public List<ContributionPayment> Payments { get; init; } = new();
            public List<ContributionExpense> Expenses { get; init; } = new();
            public Dictionary<Guid, string> UserNames { get; init; } = new();
            public OrganisationReportInput Input { get; init; } = null!;

            public string ContributionName(Guid id) => Contributions.FirstOrDefault(c => c.Id == id)?.Name ?? string.Empty;
        }

        private async Task<ReportData> LoadAsync(OrganisationReportInput input)
        {
            var organisation = await ContributionManager.GetOwnedOrganisationAsync(input.OrganisationId, CurrentUserId);

            var contributions = await ContributionRepository.GetListAsync(c => c.OrganisationId == organisation.Id);
            Contribution? single = null;
            if (input.ContributionId.HasValue)
            {
                single = contributions.FirstOrDefault(c => c.Id == input.ContributionId.Value)
                    ?? throw new EntityNotFoundException(typeof(Contribution), input.ContributionId.Value);
                contributions = new List<Contribution> { single };
            }

            var ids = contributions.Select(c => c.Id).ToList();
            var from = input.FromDate?.Date;
            var to = input.ToDate?.Date;

            var payments = await PaymentRepository.GetListAsync(p =>
                ids.Contains(p.ContributionId)
                && (!from.HasValue || p.PaymentDate >= from.Value)
                && (!to.HasValue || p.PaymentDate <= to.Value));

            var expenses = await ExpenseRepository.GetListAsync(e =>
                ids.Contains(e.ContributionId)
                && (!from.HasValue || e.ExpenseDate >= from.Value)
                && (!to.HasValue || e.ExpenseDate <= to.Value));

            var userNames = await GetUserNamesAsync(
                payments.Select(p => (Guid?)p.RecordedById).Concat(expenses.Select(e => (Guid?)e.RecordedById)));

            return new ReportData
            {
                Organisation = organisation,
                SingleContribution = single,
                Contributions = contributions.OrderBy(c => c.StartDate).ThenBy(c => c.Name).ToList(),
                Payments = payments.OrderBy(p => p.PaymentDate).ThenBy(p => p.CreationTime).ToList(),
                Expenses = expenses.OrderBy(e => e.ExpenseDate).ThenBy(e => e.CreationTime).ToList(),
                UserNames = userNames,
                Input = input,
            };
        }

        private static ContributionFinancials FinancialsOf(ReportData data, Contribution contribution)
        {
            var payments = data.Payments.Where(p => p.ContributionId == contribution.Id && !p.IsReversed).ToList();
            var expenses = data.Expenses.Where(e => e.ContributionId == contribution.Id && !e.IsReversed);

            return new ContributionFinancials(
                contribution.TargetAmount,
                payments.Sum(p => p.Amount),
                expenses.Sum(e => e.Amount),
                payments.Count,
                payments.Select(p => p.NormalizedContributorName).Distinct().Count());
        }

        // ── Reports ────────────────────────────────────────────────────────────

        private static OrganisationReportDto BuildFinancialSummary(ReportData data)
        {
            var report = NewReport("Organisation Financial Summary",
                ("event", "Contribution / Event", ReportColumnType.Text),
                ("status", "Status", ReportColumnType.Text),
                ("startDate", "Start date", ReportColumnType.Date),
                ("target", "Target", ReportColumnType.Money),
                ("collected", "Collected", ReportColumnType.Money),
                ("expenses", "Expenses", ReportColumnType.Money),
                ("balance", "Event balance", ReportColumnType.Money));

            foreach (var c in data.Contributions)
            {
                var f = FinancialsOf(data, c);
                report.Rows.Add(Row(c.Name, StatusLabel(c.Status), c.StartDate, c.TargetAmount, f.TotalCollected, f.TotalExpenses, f.EventBalance));
            }

            var collected = data.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount);
            var spent = data.Expenses.Where(e => !e.IsReversed).Sum(e => e.Amount);
            report.Totals.Add(Number("Contributions / events", data.Contributions.Count));
            report.Totals.Add(Money("Total collected", collected));
            report.Totals.Add(Money("Total expenses", spent));
            report.Totals.Add(Money("Available balance", collected - spent));
            report.Notes.Add(ReversedNote);
            return report;
        }

        private static OrganisationReportDto BuildCollectionReport(ReportData data)
        {
            var report = NewReport("Contribution Collection Report",
                ("event", "Contribution / Event", ReportColumnType.Text),
                ("status", "Status", ReportColumnType.Text),
                ("dueDate", "Due date", ReportColumnType.Date),
                ("expected", "Expected per person", ReportColumnType.Money),
                ("target", "Target", ReportColumnType.Money),
                ("collected", "Collected", ReportColumnType.Money),
                ("remaining", "Remaining target", ReportColumnType.Money),
                ("progress", "Progress", ReportColumnType.Percent),
                ("contributors", "Contributors", ReportColumnType.Number),
                ("payments", "Payments", ReportColumnType.Number));

            foreach (var c in data.Contributions)
            {
                var f = FinancialsOf(data, c);
                report.Rows.Add(Row(c.Name, StatusLabel(c.Status), c.DueDate, c.ExpectedAmount, c.TargetAmount, f.TotalCollected,
                    f.RemainingTarget, f.CollectionProgress, f.ContributorCount, f.PaymentCount));
            }

            var active = data.Payments.Where(p => !p.IsReversed).ToList();
            report.Totals.Add(Money("Total target", data.Contributions.Sum(c => c.TargetAmount ?? 0m)));
            report.Totals.Add(Money("Total collected", active.Sum(p => p.Amount)));
            report.Totals.Add(Money("Total remaining target", data.Contributions.Sum(c => FinancialsOf(data, c).RemainingTarget ?? 0m)));
            report.Totals.Add(Number("Unique contributors", active.Select(p => p.NormalizedContributorName).Distinct().Count()));
            report.Totals.Add(Number("Payment transactions", active.Count));
            report.Notes.Add(ReversedNote);
            return report;
        }

        private static OrganisationReportDto BuildPaymentRegister(ReportData data)
        {
            var report = NewReport("Contributor Payment Register",
                ("date", "Payment date", ReportColumnType.Date),
                ("event", "Contribution / Event", ReportColumnType.Text),
                ("contributor", "Contributor", ReportColumnType.Text),
                ("method", "Method", ReportColumnType.Text),
                ("reference", "Reference", ReportColumnType.Text),
                ("notes", "Notes", ReportColumnType.Text),
                ("recordedBy", "Recorded by", ReportColumnType.Text),
                ("status", "Status", ReportColumnType.Text),
                ("amount", "Amount", ReportColumnType.Money));

            AddPaymentRows(report, data, data.Payments);

            var active = data.Payments.Where(p => !p.IsReversed).ToList();
            var reversed = data.Payments.Where(p => p.IsReversed).ToList();
            report.Totals.Add(Money("Total collected", active.Sum(p => p.Amount)));
            report.Totals.Add(Number("Payment transactions", active.Count));
            report.Totals.Add(Number("Unique contributors", active.Select(p => p.NormalizedContributorName).Distinct().Count()));
            report.Totals.Add(Number("Reversed payments", reversed.Count));
            report.Totals.Add(Money("Reversed amount (excluded)", reversed.Sum(p => p.Amount)));
            report.Notes.Add(ReversedNote);
            return report;
        }

        private static OrganisationReportDto BuildContributorStatement(ReportData data)
        {
            var normalized = ContributionRules.NormalizeContributorName(data.Input.ContributorName);
            var payments = data.Payments.Where(p => p.NormalizedContributorName == normalized).ToList();

            var report = NewReport("Contributor Individual Statement",
                ("date", "Payment date", ReportColumnType.Date),
                ("event", "Contribution / Event", ReportColumnType.Text),
                ("method", "Method", ReportColumnType.Text),
                ("reference", "Reference", ReportColumnType.Text),
                ("notes", "Notes", ReportColumnType.Text),
                ("status", "Status", ReportColumnType.Text),
                ("amount", "Amount", ReportColumnType.Money));

            report.ContributorName = payments.LastOrDefault()?.ContributorName ?? data.Input.ContributorName!.Trim();

            foreach (var p in payments)
            {
                if (p.IsReversed && !data.Input.IncludeReversed) continue;
                report.Rows.Add(new ReportRowDto
                {
                    IsReversed = p.IsReversed,
                    Cells = { p.PaymentDate, data.ContributionName(p.ContributionId), MethodLabel(p.PaymentMethod), p.ReferenceNumber, p.Notes, TransactionStatus(p), p.Amount },
                });
            }

            var active = payments.Where(p => !p.IsReversed).ToList();
            report.Totals.Add(Money("Total contributed", active.Sum(p => p.Amount)));
            report.Totals.Add(Number("Payments", active.Count));
            report.Notes.Add("Payments are matched on the contributor's name, ignoring case and spacing.");
            report.Notes.Add(ReversedNote);
            return report;
        }

        private static OrganisationReportDto BuildExpensesReport(ReportData data)
        {
            var report = NewReport("Event Expenses Report",
                ("date", "Expense date", ReportColumnType.Date),
                ("event", "Contribution / Event", ReportColumnType.Text),
                ("description", "Description", ReportColumnType.Text),
                ("notes", "Notes", ReportColumnType.Text),
                ("recordedBy", "Recorded by", ReportColumnType.Text),
                ("status", "Status", ReportColumnType.Text),
                ("amount", "Amount", ReportColumnType.Money));

            foreach (var e in data.Expenses)
            {
                if (e.IsReversed && !data.Input.IncludeReversed) continue;
                report.Rows.Add(new ReportRowDto
                {
                    IsReversed = e.IsReversed,
                    Cells = { e.ExpenseDate, data.ContributionName(e.ContributionId), e.Description, e.Notes,
                        data.UserNames.GetValueOrDefault(e.RecordedById), TransactionStatus(e), e.Amount },
                });
            }

            var active = data.Expenses.Where(e => !e.IsReversed).ToList();
            var reversed = data.Expenses.Where(e => e.IsReversed).ToList();
            report.Totals.Add(Money("Total expenses", active.Sum(e => e.Amount)));
            report.Totals.Add(Number("Expense transactions", active.Count));
            report.Totals.Add(Number("Reversed expenses", reversed.Count));
            report.Totals.Add(Money("Reversed amount (excluded)", reversed.Sum(e => e.Amount)));
            report.Notes.Add(ReversedNote);
            return report;
        }

        private static OrganisationReportDto BuildIncomeVsExpenses(ReportData data)
        {
            var report = NewReport("Income vs Expenses Report",
                ("month", "Month", ReportColumnType.Text),
                ("income", "Income (collected)", ReportColumnType.Money),
                ("expenses", "Expenses", ReportColumnType.Money),
                ("net", "Net", ReportColumnType.Money),
                ("balance", "Running balance", ReportColumnType.Money));

            var income = data.Payments.Where(p => !p.IsReversed)
                .GroupBy(p => new DateTime(p.PaymentDate.Year, p.PaymentDate.Month, 1))
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
            var spent = data.Expenses.Where(e => !e.IsReversed)
                .GroupBy(e => new DateTime(e.ExpenseDate.Year, e.ExpenseDate.Month, 1))
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));

            var running = 0m;
            foreach (var month in income.Keys.Union(spent.Keys).OrderBy(m => m))
            {
                var inMonth = income.GetValueOrDefault(month);
                var outMonth = spent.GetValueOrDefault(month);
                running += inMonth - outMonth;
                report.Rows.Add(Row(month.ToString("MMM yyyy", CultureInfo.InvariantCulture), inMonth, outMonth, inMonth - outMonth, running));
            }

            var totalIncome = income.Values.Sum();
            var totalSpent = spent.Values.Sum();
            report.Totals.Add(Money("Total income", totalIncome));
            report.Totals.Add(Money("Total expenses", totalSpent));
            report.Totals.Add(Money("Net (income - expenses)", totalIncome - totalSpent));
            report.Notes.Add(ReversedNote);
            return report;
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        private static void AddPaymentRows(OrganisationReportDto report, ReportData data, IEnumerable<ContributionPayment> payments)
        {
            foreach (var p in payments)
            {
                if (p.IsReversed && !data.Input.IncludeReversed) continue;
                report.Rows.Add(new ReportRowDto
                {
                    IsReversed = p.IsReversed,
                    Cells = { p.PaymentDate, data.ContributionName(p.ContributionId), p.ContributorName, MethodLabel(p.PaymentMethod),
                        p.ReferenceNumber, p.Notes, data.UserNames.GetValueOrDefault(p.RecordedById), TransactionStatus(p), p.Amount },
                });
            }
        }

        private static OrganisationReportDto NewReport(string title, params (string Key, string Label, string Type)[] columns) => new()
        {
            Title = title,
            Columns = columns.Select(c => new ReportColumnDto { Key = c.Key, Label = c.Label, Type = c.Type }).ToList(),
        };

        private static ReportRowDto Row(params object?[] cells) => new() { Cells = cells.ToList() };
        private static ReportTotalDto Money(string label, decimal value) => new() { Label = label, Value = value, Type = ReportColumnType.Money };
        private static ReportTotalDto Number(string label, decimal value) => new() { Label = label, Value = value, Type = ReportColumnType.Number };

        private static string TransactionStatus(ContributionTransaction t) =>
            t.IsReversed ? $"Reversed: {t.ReversalReason}" : "Recorded";

        public static string StatusLabel(ContributionStatus status) => status switch
        {
            ContributionStatus.Open => "Open",
            ContributionStatus.Closed => "Closed",
            ContributionStatus.Cancelled => "Cancelled",
            _ => status.ToString(),
        };

        public static string MethodLabel(ContributionPaymentMethod method) => method switch
        {
            ContributionPaymentMethod.Cash => "Cash",
            ContributionPaymentMethod.Eft => "EFT",
            ContributionPaymentMethod.BankTransfer => "Bank transfer",
            ContributionPaymentMethod.Card => "Card",
            _ => "Other",
        };
    }
}
