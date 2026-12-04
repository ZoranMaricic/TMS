using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Tms.Modules.Documents.Core.Pdf;

// Local copy of finance/invoices/print-data.
public sealed record InvoicePrintRequest(Guid InvoiceId);
public sealed record PrintPartyBlock(string Name, string? Address, string? TaxId, string? RegistrationNumber, string? BankAccount);
public sealed record PrintLine(string OrderNumber, string? Description, string? Code, IReadOnlyDictionary<string, string> Params, string Net,
    string TaxRateCode, string TaxKind, string TaxPercent, string TaxAmount, string? LegalBasisCode);
public sealed record PrintTax(string TaxRateCode, string TaxKind, string Percent, string? LegalBasisCode, string Net, string Tax);
public sealed record PrintAdvance(string Number, string Amount);
public sealed record InvoicePrintData(Guid InvoiceId, string Number, string Kind, string Currency, DateOnly IssueDate, DateOnly? SupplyDate, DateOnly? DueDate,
    PrintPartyBlock Issuer, PrintPartyBlock Client, IReadOnlyList<PrintLine> Lines, IReadOnlyList<PrintTax> TaxBreakdown, string Net, string Tax,
    string Total, IReadOnlyList<PrintAdvance> Advances, string AmountDue, string DefaultLanguage, string? Note);

/// <summary>
/// Label catalog for printed documents. Wording lives in embedded resource files (Pdf/Labels/invoice.{lang}.json), never in code.
/// Missing keys fall back to English, then to the key itself.
/// </summary>
public static class PdfLabels
{
    public static readonly IReadOnlyList<string> Languages = ["sr", "en"];
    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> Cache = new();

    public static IReadOnlyDictionary<string, string> For(string language) => Cache.GetOrAdd(language, lang =>
    {
        var asm = typeof(PdfLabels).Assembly;
        var name = asm.GetManifestResourceNames().SingleOrDefault(n => n.EndsWith($"invoice.{lang}.json", StringComparison.Ordinal));
        if (name is null) return new Dictionary<string, string>();
        using var stream = asm.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    });

    public static string T(string language, string key, IReadOnlyDictionary<string, string>? parameters = null)
    {
        var text = For(language).GetValueOrDefault(key) ?? For("en").GetValueOrDefault(key) ?? key;
        if (parameters is not null)
            foreach (var (k, v) in parameters) text = text.Replace("{" + k + "}", v, StringComparison.Ordinal);
        return text;
    }
}

/// <summary>Renders an invoice PDF (QuestPDF, Community license) in the requested language.</summary>
public static class InvoicePdfRenderer
{
    static InvoicePdfRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(InvoicePrintData d, string language)
    {
        string L(string key, IReadOnlyDictionary<string, string>? p = null) => PdfLabels.T(language, key, p);
        var culture = CultureInfo.GetCultureInfo(language == "sr" ? "sr-Latn-RS" : "en-GB");
        string Money(string amount) => decimal.Parse(amount, CultureInfo.InvariantCulture).ToString("#,##0.00", culture) + " " + d.Currency;
        string Date(DateOnly? date) => date?.ToString("d", culture) ?? "—";
        string TaxLabel(string kind, string percent) => L($"taxRate.{kind}", new Dictionary<string, string> { ["percent"] = percent });
        string LineText(PrintLine l) => l.Code is null ? l.Description ?? "" : L($"line.{l.Code}", l.Params);

        return QuestPDF.Fluent.Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(t => t.FontSize(9.5f));

            page.Header().Column(col =>
            {
                col.Item().Row(row =>
                {
                    row.RelativeItem().Text(L($"title.{d.Kind}")).FontSize(18).Bold();
                    row.ConstantItem(200).AlignRight().Text($"{L("number")} {d.Number}").FontSize(12).SemiBold();
                });
                col.Item().PaddingTop(12).Row(row =>
                {
                    void Party(IContainer c, string title, PrintPartyBlock p) => c.Column(x =>
                    {
                        x.Item().Text(title).FontColor(Colors.Grey.Darken1);
                        x.Item().Text(p.Name).SemiBold();
                        if (p.Address is { Length: > 0 }) x.Item().Text(p.Address);
                        if (p.TaxId is { Length: > 0 }) x.Item().Text($"{L("taxId")}: {p.TaxId}");
                        if (p.RegistrationNumber is { Length: > 0 }) x.Item().Text($"{L("registrationNumber")}: {p.RegistrationNumber}");
                        if (p.BankAccount is { Length: > 0 }) x.Item().Text($"{L("bankAccount")}: {p.BankAccount}");
                    });
                    Party(row.RelativeItem(), L("issuer"), d.Issuer);
                    Party(row.RelativeItem(), L("client"), d.Client);
                    row.ConstantItem(150).Column(x =>
                    {
                        x.Item().Text($"{L("issueDate")}: {Date(d.IssueDate)}");
                        x.Item().Text($"{L("supplyDate")}: {Date(d.SupplyDate)}");
                        x.Item().Text($"{L("dueDate")}: {Date(d.DueDate)}");
                    });
                });
            });

            page.Content().PaddingTop(18).Column(col =>
            {
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => { c.RelativeColumn(5); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); });
                    table.Header(h =>
                    {
                        foreach (var key in new[] { "col.item", "col.order", "col.net", "col.tax", "col.taxAmount" })
                            h.Cell().BorderBottom(1).PaddingVertical(4).PaddingLeft(key == "col.tax" ? 10 : 0).Text(L(key)).SemiBold();
                    });
                    foreach (var l in d.Lines)
                    {
                        table.Cell().PaddingVertical(3).Text(LineText(l));
                        table.Cell().PaddingVertical(3).Text(l.OrderNumber);
                        table.Cell().PaddingVertical(3).AlignRight().Text(Money(l.Net));
                        table.Cell().PaddingVertical(3).PaddingLeft(10).Text(TaxLabel(l.TaxKind, l.TaxPercent));
                        table.Cell().PaddingVertical(3).AlignRight().Text(Money(l.TaxAmount));
                    }
                });

                col.Item().PaddingTop(12).AlignRight().Width(260).Column(t =>
                {
                    void Row(string label, string value, bool bold = false) => t.Item().Row(r =>
                    {
                        var left = r.RelativeItem().Text(label);
                        var right = r.ConstantItem(110).AlignRight().Text(value);
                        if (bold) { left.Bold(); right.Bold(); }
                    });
                    Row(L("net"), Money(d.Net));
                    foreach (var tax in d.TaxBreakdown) Row(TaxLabel(tax.TaxKind, tax.Percent), Money(tax.Tax));
                    Row(L("total"), Money(d.Total), bold: true);
                    foreach (var a in d.Advances)
                        Row(L("advanceApplied", new Dictionary<string, string> { ["number"] = a.Number }), "−" + Money(a.Amount));
                    if (d.Kind != "proforma") Row(L("amountDue"), Money(d.AmountDue), bold: true);
                });

                foreach (var basis in d.TaxBreakdown.Select(t => t.LegalBasisCode).Where(b => b is not null).Distinct())
                    col.Item().PaddingTop(10).Text(L($"legal.{basis}")).Italic();
                if (d.Note is { Length: > 0 }) col.Item().PaddingTop(10).Text($"{L("note")}: {d.Note}");
            });

            page.Footer().AlignCenter().Text(t => { t.Span($"{L("footer")} · {d.Number} · "); t.CurrentPageNumber(); });
        })).GeneratePdf();
    }
}
