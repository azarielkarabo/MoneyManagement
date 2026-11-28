using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using Money.Management.Services.Organisations.Dtos;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Drawing.Layout;
using PdfSharp.Pdf;
using Volo.Abp.DependencyInjection;

namespace Money.Management.Services.Organisations.Exporting
{
    public sealed record ExportedFile(byte[] Content, string FileName, string ContentType);

    /// <summary>
    /// Writes an <see cref="OrganisationReportDto"/> to CSV, Excel or PDF. Every file carries the organisation,
    /// event, period, the transaction rows and the totals. Reversed rows are marked and never part of a total.
    /// </summary>
    public class OrganisationReportExporter : ITransientDependency
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public ExportedFile Export(OrganisationReportDto report, ReportExportFormat format) => format switch
        {
            ReportExportFormat.Csv => new ExportedFile(ToCsv(report), FileName(report, "csv"), "text/csv"),
            ReportExportFormat.Excel => new ExportedFile(ToExcel(report), FileName(report, "xlsx"),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            ReportExportFormat.Pdf => new ExportedFile(ToPdf(report), FileName(report, "pdf"), "application/pdf"),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };

        // ── Shared ─────────────────────────────────────────────────────────────

        private static string FileName(OrganisationReportDto report, string extension)
        {
            // One event: name it. Several: the heading's summary would make the file name unwieldy, so leave it out.
            var eventPart = report.ContributionNames.Count == 1 ? report.ContributionNames[0] : null;
            var parts = new[] { report.OrganisationName, eventPart, report.Title, report.GeneratedAt.ToString("yyyy-MM-dd", Invariant) };
            var name = string.Join("-", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
            var safe = new string(name.Select(ch => char.IsLetterOrDigit(ch) || ch == '-' ? ch : '-').ToArray());
            while (safe.Contains("--")) safe = safe.Replace("--", "-");
            return $"{safe.Trim('-')}.{extension}";
        }

        /// <summary>Header lines shown above the table in every format.</summary>
        private static List<(string Label, string Value)> Metadata(OrganisationReportDto report)
        {
            var lines = new List<(string, string)> { ("Organisation", report.OrganisationName) };
            // Exports list every selected event, not the on-screen "5 selected events" summary.
            lines.Add(("Contribution / Event", report.ContributionNames.Count > 0 ? string.Join(", ", report.ContributionNames) : "All contributions"));
            if (!string.IsNullOrWhiteSpace(report.ContributorName)) lines.Add(("Contributor", report.ContributorName));
            lines.Add(("Reporting period", Period(report)));
            lines.Add(("Generated", report.GeneratedAt.ToString("yyyy-MM-dd HH:mm", Invariant)
                + (string.IsNullOrWhiteSpace(report.GeneratedBy) ? "" : $" by {report.GeneratedBy}")));
            return lines;
        }

        private static string Period(OrganisationReportDto report) => (report.FromDate, report.ToDate) switch
        {
            (null, null) => "All dates",
            ({ } from, null) => $"From {from:yyyy-MM-dd}",
            (null, { } to) => $"Up to {to:yyyy-MM-dd}",
            ({ } from, { } to) => $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}",
        };

        private static string FormatMoney(decimal value) =>
            (value < 0 ? "-R " : "R ") + Math.Abs(value).ToString("#,##0.00", Invariant);

        /// <summary>Display text for a cell (PDF and CSV text columns).</summary>
        private static string Display(object? value, string type) => value switch
        {
            null => string.Empty,
            DateTime d => d.ToString("yyyy-MM-dd", Invariant),
            decimal m when type == ReportColumnType.Money => FormatMoney(m),
            decimal p when type == ReportColumnType.Percent => p.ToString("0.##", Invariant) + "%",
            IFormattable f => f.ToString(null, Invariant),
            _ => value.ToString() ?? string.Empty,
        };

        private static string DisplayTotal(ReportTotalDto total) =>
            total.Type == ReportColumnType.Money ? FormatMoney(total.Value) : total.Value.ToString("#,##0", Invariant);

        // ── CSV ────────────────────────────────────────────────────────────────

        private static byte[] ToCsv(OrganisationReportDto report)
        {
            var sb = new StringBuilder();
            void Line(IEnumerable<string?> cells) => sb.AppendLine(string.Join(",", cells.Select(Escape)));

            Line(new[] { report.Title });
            foreach (var (label, value) in Metadata(report)) Line(new[] { label, value });
            sb.AppendLine();

            Line(report.Columns.Select(c => c.Label));
            foreach (var row in report.Rows)
            {
                // Numbers stay plain (no currency symbol) so spreadsheets can sum them.
                Line(row.Cells.Select((cell, i) => cell switch
                {
                    null => string.Empty,
                    DateTime d => d.ToString("yyyy-MM-dd", Invariant),
                    decimal m => m.ToString("0.00", Invariant),
                    IFormattable f => f.ToString(null, Invariant),
                    _ => cell.ToString(),
                }));
            }

            sb.AppendLine();
            Line(new[] { "Totals" });
            foreach (var total in report.Totals)
                Line(new[] { total.Label, total.Type == ReportColumnType.Money ? total.Value.ToString("0.00", Invariant) : total.Value.ToString("0", Invariant) });

            if (report.Notes.Count > 0)
            {
                sb.AppendLine();
                foreach (var note in report.Notes) Line(new[] { note });
            }

            // BOM so Excel opens the UTF-8 file with the right characters.
            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        }

        private static string Escape(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            // Neutralise spreadsheet formula injection from user-typed text.
            if ("=+-@".Contains(value[0]) && !decimal.TryParse(value, NumberStyles.Number, Invariant, out _))
                value = "'" + value;

            return value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0
                ? "\"" + value.Replace("\"", "\"\"") + "\""
                : value;
        }

        // ── Excel ──────────────────────────────────────────────────────────────

        private const string ExcelMoneyFormat = "\"R\" #,##0.00;-\"R\" #,##0.00";

        private static byte[] ToExcel(OrganisationReportDto report)
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add(SheetName(report.Title));

            var r = 1;
            sheet.Cell(r, 1).Value = report.Title;
            sheet.Cell(r, 1).Style.Font.Bold = true;
            sheet.Cell(r, 1).Style.Font.FontSize = 14;
            r++;

            foreach (var (label, value) in Metadata(report))
            {
                sheet.Cell(r, 1).Value = label;
                sheet.Cell(r, 1).Style.Font.Bold = true;
                sheet.Cell(r, 2).Value = value;
                r++;
            }

            r++;
            var headerRow = r;
            for (var c = 0; c < report.Columns.Count; c++)
            {
                var cell = sheet.Cell(r, c + 1);
                cell.Value = report.Columns[c].Label;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E6F4F1");
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            }

            foreach (var row in report.Rows)
            {
                r++;
                for (var c = 0; c < report.Columns.Count; c++)
                {
                    var cell = sheet.Cell(r, c + 1);
                    var type = report.Columns[c].Type;
                    switch (c < row.Cells.Count ? row.Cells[c] : null)
                    {
                        case null:
                            break;
                        case DateTime d:
                            cell.Value = d;
                            cell.Style.DateFormat.Format = "yyyy-mm-dd";
                            break;
                        case decimal m:
                            cell.Value = type == ReportColumnType.Percent ? m / 100m : m;
                            cell.Style.NumberFormat.Format = type == ReportColumnType.Percent ? "0.00%" : ExcelMoneyFormat;
                            break;
                        case int i:
                            cell.Value = i;
                            break;
                        case var other:
                            cell.Value = other.ToString();
                            break;
                    }

                    if (row.IsReversed)
                    {
                        cell.Style.Font.Italic = true;
                        cell.Style.Font.FontColor = XLColor.Gray;
                    }
                }
            }

            if (report.Rows.Count > 0)
                sheet.Range(headerRow, 1, r, report.Columns.Count).SetAutoFilter();

            r += 2;
            sheet.Cell(r, 1).Value = "Totals";
            sheet.Cell(r, 1).Style.Font.Bold = true;
            foreach (var total in report.Totals)
            {
                r++;
                sheet.Cell(r, 1).Value = total.Label;
                sheet.Cell(r, 2).Value = total.Value;
                sheet.Cell(r, 2).Style.Font.Bold = true;
                sheet.Cell(r, 2).Style.NumberFormat.Format = total.Type == ReportColumnType.Money ? ExcelMoneyFormat : "#,##0";
            }

            if (report.Notes.Count > 0)
            {
                r++;
                foreach (var note in report.Notes)
                {
                    r++;
                    sheet.Cell(r, 1).Value = note;
                    sheet.Cell(r, 1).Style.Font.Italic = true;
                }
            }

            sheet.Columns(1, Math.Max(2, report.Columns.Count)).AdjustToContents(headerRow, r, 10, 60);
            sheet.SheetView.FreezeRows(headerRow);

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        private static string SheetName(string title)
        {
            var cleaned = new string(title.Where(ch => !"[]:*?/\\".Contains(ch)).ToArray());
            return cleaned.Length > 31 ? cleaned[..31] : cleaned;
        }

        // ── PDF ────────────────────────────────────────────────────────────────

        private const double Margin = 36;
        private const double RowHeight = 16;
        private const string FontFamily = "Arial";

        private static byte[] ToPdf(OrganisationReportDto report)
        {
            var document = new PdfDocument();
            document.Info.Title = $"{report.OrganisationName} - {report.Title}";

            var titleFont = new XFont(FontFamily, 15, XFontStyleEx.Bold);
            var boldFont = new XFont(FontFamily, 8.5, XFontStyleEx.Bold);
            var font = new XFont(FontFamily, 8.5, XFontStyleEx.Regular);
            var italicFont = new XFont(FontFamily, 8.5, XFontStyleEx.Italic);
            var headerFill = new XSolidBrush(XColor.FromArgb(230, 244, 241));
            var reversedBrush = new XSolidBrush(XColor.FromArgb(130, 130, 130));
            var linePen = new XPen(XColor.FromArgb(210, 210, 210), 0.5);

            PdfPage page = null!;
            XGraphics gfx = null!;
            double y = 0, width = 0, bottom = 0;
            var pageNumber = 0;

            void NewPage()
            {
                gfx?.Dispose();
                page = document.AddPage();
                page.Size = PageSize.A4;
                page.Orientation = PageOrientation.Landscape;
                gfx = XGraphics.FromPdfPage(page);
                width = page.Width.Point - 2 * Margin;
                bottom = page.Height.Point - Margin - 14;
                y = Margin;
                pageNumber++;
                gfx.DrawString($"{report.OrganisationName} · {report.Title} · page {pageNumber}", italicFont, XBrushes.Gray,
                    new XRect(Margin, page.Height.Point - Margin, width, 12), XStringFormats.CenterRight);
            }

            // Column widths: proportional to the longest text, money/date columns at least 70pt.
            var weights = report.Columns.Select((col, i) =>
            {
                var longest = Math.Max(col.Label.Length,
                    report.Rows.Select(r => Display(i < r.Cells.Count ? r.Cells[i] : null, col.Type).Length).DefaultIfEmpty(0).Max());
                return Math.Clamp(longest, col.Type == ReportColumnType.Text ? 8 : 11, 40);
            }).ToList();

            void DrawHeaderRow(double[] widths)
            {
                gfx.DrawRectangle(headerFill, Margin, y, width, RowHeight);
                var x = Margin;
                for (var c = 0; c < report.Columns.Count; c++)
                {
                    DrawCell(gfx, report.Columns[c].Label, boldFont, XBrushes.Black, x, y, widths[c], IsNumeric(report.Columns[c].Type));
                    x += widths[c];
                }
                y += RowHeight;
            }

            NewPage();
            var colWidths = weights.Select(w => width * w / weights.Sum()).ToArray();

            gfx.DrawString(report.Title, titleFont, XBrushes.Black, new XRect(Margin, y, width, 20), XStringFormats.TopLeft);
            y += 24;
            foreach (var (label, value) in Metadata(report))
            {
                gfx.DrawString(label + ":", boldFont, XBrushes.Black, new XRect(Margin, y, 120, 12), XStringFormats.TopLeft);

                // Wrap long values (e.g. a list of selected events) instead of running off the page.
                var valueWidth = width - 120;
                var lines = Math.Max(1, (int)Math.Ceiling(gfx.MeasureString(value, font).Width / (valueWidth * 0.95)));
                new XTextFormatter(gfx).DrawString(value, font, XBrushes.Black, new XRect(Margin + 120, y, valueWidth, lines * 12), XStringFormats.TopLeft);
                y += lines * 12;
            }
            y += 10;

            DrawHeaderRow(colWidths);
            if (report.Rows.Count == 0)
            {
                gfx.DrawString("No transactions for this selection.", italicFont, XBrushes.Gray, new XRect(Margin, y, width, RowHeight), XStringFormats.CenterLeft);
                y += RowHeight;
            }

            foreach (var row in report.Rows)
            {
                if (y + RowHeight > bottom)
                {
                    NewPage();
                    DrawHeaderRow(colWidths);
                }

                var x = Margin;
                for (var c = 0; c < report.Columns.Count; c++)
                {
                    var text = Display(c < row.Cells.Count ? row.Cells[c] : null, report.Columns[c].Type);
                    DrawCell(gfx, text, row.IsReversed ? italicFont : font, row.IsReversed ? reversedBrush : XBrushes.Black,
                        x, y, colWidths[c], IsNumeric(report.Columns[c].Type));
                    x += colWidths[c];
                }
                y += RowHeight;
                gfx.DrawLine(linePen, Margin, y, Margin + width, y);
            }

            // Totals block
            y += 12;
            var needed = 16 + report.Totals.Count * 14 + report.Notes.Count * 12;
            if (y + needed > bottom) NewPage();

            gfx.DrawString("Totals", new XFont(FontFamily, 10, XFontStyleEx.Bold), XBrushes.Black, new XRect(Margin, y, width, 14), XStringFormats.TopLeft);
            y += 16;
            foreach (var total in report.Totals)
            {
                gfx.DrawString(total.Label, font, XBrushes.Black, new XRect(Margin, y, 220, 14), XStringFormats.TopLeft);
                gfx.DrawString(DisplayTotal(total), boldFont, XBrushes.Black, new XRect(Margin + 220, y, 140, 14), XStringFormats.TopRight);
                y += 14;
            }

            y += 8;
            foreach (var note in report.Notes)
            {
                gfx.DrawString(note, italicFont, XBrushes.Gray, new XRect(Margin, y, width, 12), XStringFormats.TopLeft);
                y += 12;
            }

            gfx.Dispose();
            using var stream = new MemoryStream();
            document.Save(stream, false);
            return stream.ToArray();
        }

        private static bool IsNumeric(string type) =>
            type is ReportColumnType.Money or ReportColumnType.Number or ReportColumnType.Percent;

        private static void DrawCell(XGraphics gfx, string text, XFont font, XBrush brush, double x, double y, double width, bool alignRight)
        {
            const double padding = 3;
            var available = width - 2 * padding;
            var fitted = text;
            if (gfx.MeasureString(fitted, font).Width > available)
            {
                while (fitted.Length > 1 && gfx.MeasureString(fitted + "…", font).Width > available)
                    fitted = fitted[..^1];
                fitted += "…";
            }

            gfx.DrawString(fitted, font, brush, new XRect(x + padding, y, available, RowHeight),
                alignRight ? XStringFormats.CenterRight : XStringFormats.CenterLeft);
        }
    }
}
