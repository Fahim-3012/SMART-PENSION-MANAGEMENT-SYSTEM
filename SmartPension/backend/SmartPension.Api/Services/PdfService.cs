using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>PDF generation with QuestPDF (Community licence). Text is English to avoid font-embedding issues.</summary>
public class PdfService
{
    private const string Primary = "#103C35";
    private const string Accent = "#D9AA55";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Money(decimal v) => "BDT " + v.ToString("N2", Inv);
    private static string Date(DateTime? d) => d?.ToString("dd MMM yyyy", Inv) ?? "-";

    private static IContainer HeadCell(IContainer c) =>
        c.Background(Primary).PaddingVertical(5).PaddingHorizontal(5).DefaultTextStyle(x => x.FontColor(Colors.White).SemiBold());

    private static IContainer BodyCell(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).PaddingHorizontal(5);

    private static void Header(IContainer c, string title, string subtitle)
    {
        c.Column(col =>
        {
            col.Item().Row(row =>
            {
                row.RelativeItem().Column(inner =>
                {
                    inner.Item().Text("Smart Pension Management System").FontSize(16).Bold().FontColor(Primary);
                    inner.Item().Text(title).FontSize(12).SemiBold();
                    inner.Item().Text(subtitle).FontSize(9).FontColor(Colors.Grey.Darken1);
                });
                row.ConstantItem(150).AlignRight().Text($"Generated {DateTime.UtcNow.ToString("dd MMM yyyy HH:mm", Inv)} UTC")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
            });
            col.Item().PaddingTop(6).LineHorizontal(2).LineColor(Accent);
        });
    }

    private static void Footer(IContainer c) => c.AlignCenter().Text(t =>
    {
        t.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
        t.Span("Page ");
        t.CurrentPageNumber();
        t.Span(" of ");
        t.TotalPages();
    });

    private static byte[] Page(string title, string subtitle, Action<ColumnDescriptor> content, bool landscape = false) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(32);
            page.DefaultTextStyle(x => x.FontSize(9));
            page.Header().Element(c => Header(c, title, subtitle));
            page.Content().PaddingVertical(12).Column(col => { col.Spacing(10); content(col); });
            page.Footer().Element(Footer);
        })).GeneratePdf();

    private static void KeyValues(ColumnDescriptor col, params (string Key, string Value)[] rows)
    {
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.RelativeColumn(2); cd.RelativeColumn(3); });
            foreach (var (k, v) in rows)
            {
                t.Cell().Element(BodyCell).Text(k).FontColor(Colors.Grey.Darken2);
                t.Cell().Element(BodyCell).Text(v).SemiBold();
            }
        });
    }

    private static void Section(ColumnDescriptor col, string title) =>
        col.Item().PaddingTop(4).Text(title).FontSize(11).Bold().FontColor(Primary);

    private static void Lines(ColumnDescriptor col, string? text)
    {
        foreach (var line in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            col.Item().Text($"•  {line}");
    }

    public byte[] PolicyCertificate(PolicyDetailDto d)
    {
        var p = d.Policy;
        return Page("Policy Document", $"{p.PolicyNumber} — {p.PlanName}", col =>
        {
            col.Item().Background(Colors.Grey.Lighten4).Padding(10).Column(box =>
            {
                box.Item().Text($"This certifies that {p.CustomerName} ({p.CustomerCode}) is insured under the plan below.").FontSize(10);
                box.Item().Text($"Status: {p.Status}").Bold().FontColor(p.Status == PolicyStatus.Active ? Primary : Colors.Red.Darken2);
            });
            Section(col, "Policy details");
            KeyValues(col,
                ("Policy number", p.PolicyNumber ?? "-"), ("Insurance type", p.TypeName), ("Plan", p.PlanName),
                ("Coverage amount", Money(p.CoverageAmount)), ("Payment frequency", p.PaymentFrequency.ToString()),
                ("Instalment amount", Money(p.InstallmentAmount)), ("Yearly premium", Money(p.AnnualPremium)),
                ("Discount applied", $"{d.DiscountPercent:0.##}%"), ("Policy period", $"{Date(p.StartDate)} – {Date(p.EndDate)}"),
                ("Insured item", d.InsuredItem ?? "-"), ("Agent", p.AgentName ?? "-"),
                ("Deductible per claim", Money(d.Plan.Deductible)), ("Claim coverage", $"{d.Plan.ClaimCoveragePercent:0.##}% of eligible loss"),
                ("Waiting period", $"{d.Plan.WaitingPeriodDays} days"), ("Grace period", $"{d.Plan.GracePeriodDays} days"));
            Section(col, "Policyholder");
            KeyValues(col, ("Name", d.Customer.FullName), ("Customer number", d.Customer.CustomerCode ?? "-"),
                ("Date of birth", Date(d.Customer.DateOfBirth)), ("NID", d.Customer.NidMasked), ("Phone", d.Customer.Phone));
            Section(col, "What is covered");
            Lines(col, d.Plan.CoverageDetails);
            if (!string.IsNullOrWhiteSpace(d.Plan.Exclusions)) { Section(col, "Exclusions"); Lines(col, d.Plan.Exclusions); }
            if (!string.IsNullOrWhiteSpace(d.Plan.Terms)) { Section(col, "Terms and conditions"); Lines(col, d.Plan.Terms); }
            Section(col, "Premium schedule");
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(cd => { cd.ConstantColumn(40); cd.RelativeColumn(2); cd.RelativeColumn(2); cd.RelativeColumn(2); cd.RelativeColumn(2); });
                t.Header(h =>
                {
                    h.Cell().Element(HeadCell).Text("#");
                    h.Cell().Element(HeadCell).Text("Invoice");
                    h.Cell().Element(HeadCell).Text("Due date");
                    h.Cell().Element(HeadCell).AlignRight().Text("Amount");
                    h.Cell().Element(HeadCell).Text("Status");
                });
                foreach (var x in d.Premiums)
                {
                    t.Cell().Element(BodyCell).Text(x.InstallmentNumber.ToString(Inv));
                    t.Cell().Element(BodyCell).Text(x.InvoiceNumber ?? "-");
                    t.Cell().Element(BodyCell).Text(Date(x.DueDate));
                    t.Cell().Element(BodyCell).AlignRight().Text(Money(x.Amount));
                    t.Cell().Element(BodyCell).Text(x.Status.ToString());
                }
            });
            col.Item().PaddingTop(10).Text("This document is system generated and valid without a signature. Verify it with the policy number at any Smart Pension office.")
                .FontSize(8).Italic().FontColor(Colors.Grey.Darken1);
        });
    }

    public byte[] Invoice(PremiumDto x, string customerName, string? customerCode)
        => Page("Premium Invoice", $"{x.InvoiceNumber} — {x.PolicyNumber}", col =>
        {
            KeyValues(col, ("Invoice number", x.InvoiceNumber ?? "-"), ("Billed to", $"{customerName} ({customerCode})"),
                ("Policy", $"{x.PolicyNumber} – {x.PlanName}"), ("Instalment", x.InstallmentNumber.ToString(Inv)),
                ("Due date", Date(x.DueDate)), ("Premium", Money(x.Amount)), ("Late fee", Money(x.LateFee)),
                ("Total due", Money(x.AmountDue)), ("Status", x.Status.ToString()));
            col.Item().PaddingTop(8).Text("Pay online from the Premiums page (bKash, Nagad, Rocket, card) or at any Smart Pension office. " +
                "A late fee applies after the due date, and the policy lapses if a premium stays unpaid beyond the grace period.")
                .FontSize(8.5f).FontColor(Colors.Grey.Darken2);
        });

    public byte[] Receipt(PremiumDto x, string customerName, string? customerCode)
        => Page("Payment Receipt", $"{x.ReceiptNumber} — {x.PolicyNumber}", col =>
        {
            col.Item().Background(Colors.Green.Lighten5).Padding(10).Text($"PAID  {Money(x.AmountPaid)}").FontSize(16).Bold().FontColor(Primary);
            KeyValues(col, ("Receipt number", x.ReceiptNumber ?? "-"), ("Invoice number", x.InvoiceNumber ?? "-"),
                ("Received from", $"{customerName} ({customerCode})"), ("Policy", $"{x.PolicyNumber} – {x.PlanName}"),
                ("Instalment", x.InstallmentNumber.ToString(Inv)), ("Premium", Money(x.Amount)), ("Late fee", Money(x.LateFee)),
                ("Total paid", Money(x.AmountPaid)), ("Payment method", x.Method?.ToString() ?? "-"),
                ("Transaction ID", x.TransactionId ?? "-"), ("Paid on", x.PaidAt?.ToString("dd MMM yyyy HH:mm", Inv) + " UTC"));
            col.Item().PaddingTop(10).Text("Thank you for your payment. This receipt is system generated and does not require a signature.")
                .FontSize(8).Italic().FontColor(Colors.Grey.Darken1);
        });

    public byte[] Statement(StatementDto s)
        => Page("Customer Statement", $"{s.CustomerName} ({s.CustomerCode}) · {Date(s.From)} – {Date(s.To)}", col =>
        {
            KeyValues(col, ("Premiums paid", Money(s.TotalPaid)), ("Claim payouts received", Money(s.TotalReceived)),
                ("Number of transactions", s.Lines.Count.ToString(Inv)));
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(cd => { cd.ConstantColumn(62); cd.RelativeColumn(1.6f); cd.RelativeColumn(3); cd.RelativeColumn(1.8f); cd.RelativeColumn(1.4f); cd.RelativeColumn(1.4f); });
                t.Header(h =>
                {
                    h.Cell().Element(HeadCell).Text("Date");
                    h.Cell().Element(HeadCell).Text("Policy");
                    h.Cell().Element(HeadCell).Text("Description");
                    h.Cell().Element(HeadCell).Text("Reference");
                    h.Cell().Element(HeadCell).AlignRight().Text("Paid");
                    h.Cell().Element(HeadCell).AlignRight().Text("Received");
                });
                if (s.Lines.Count == 0) t.Cell().ColumnSpan(6).Element(BodyCell).AlignCenter().Text("No transactions in this period.");
                foreach (var l in s.Lines)
                {
                    t.Cell().Element(BodyCell).Text(Date(l.Date));
                    t.Cell().Element(BodyCell).Text(l.PolicyNumber ?? "-");
                    t.Cell().Element(BodyCell).Text(l.Description);
                    t.Cell().Element(BodyCell).Text(l.Reference ?? "-");
                    t.Cell().Element(BodyCell).AlignRight().Text(l.Paid > 0 ? Money(l.Paid) : "");
                    t.Cell().Element(BodyCell).AlignRight().Text(l.Received > 0 ? Money(l.Received) : "");
                }
            });
        });

    public byte[] Report(ReportResult r) =>
        Page(r.Title, $"{Date(r.From)} – {Date(r.To)}", col =>
        {
            Section(col, "Summary");
            KeyValues(col, r.Totals.Select(x => (x.Label, Format(x.Value, x.Kind))).ToArray());
            Section(col, $"Details ({r.Rows.Count}{(r.Truncated ? "+, first 5,000 shown" : "")})");
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(cd => { foreach (var _ in r.Columns) cd.RelativeColumn(); });
                t.Header(h =>
                {
                    foreach (var c in r.Columns)
                    {
                        var cell = h.Cell().Element(HeadCell);
                        if (c.Kind is "money" or "number") cell.AlignRight().Text(c.Label); else cell.Text(c.Label);
                    }
                });
                if (r.Rows.Count == 0) t.Cell().ColumnSpan((uint)r.Columns.Count).Element(BodyCell).AlignCenter().Text("No records in this period.");
                foreach (var row in r.Rows)
                    foreach (var c in r.Columns)
                    {
                        var text = FormatCell(row.TryGetValue(c.Key, out var v) ? v : null, c.Kind);
                        var cell = t.Cell().Element(BodyCell);
                        if (c.Kind is "money" or "number") cell.AlignRight().Text(text); else cell.Text(text);
                    }
            });
        }, landscape: r.Columns.Count > 7);

    private static string Format(decimal v, string kind) => kind == "money" ? Money(v) : v.ToString("0.##", Inv);

    public static string FormatCell(object? v, string kind) => v switch
    {
        null => "-",
        DateTime d when kind == "datetime" => d.ToString("dd MMM yyyy HH:mm", Inv),
        DateTime d => d.ToString("dd MMM yyyy", Inv),
        decimal m when kind == "money" => m.ToString("N2", Inv),
        decimal m => m.ToString("0.##", Inv),
        IFormattable f => f.ToString(null, Inv),
        _ => v.ToString() ?? "-"
    };
}
