using Tms.Modules.Documents.Core.Pdf;

namespace Tms.UnitTests;

public class InvoicePdfTests
{
    private static InvoicePrintData Data() => new(Guid.NewGuid(), "F-2026-0104", "final", "EUR", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1),
        new DateOnly(2026, 12, 16), new PrintPartyBlock("Primer firma d.o.o.", "Kneza Miloša 10, Beograd", "100000001", "21000001", "160-1"),
        new PrintPartyBlock("Klijent Alfa d.o.o.", "Bulevar oslobođenja 12", "101234567", null, null),
        [
            new PrintLine("N-2026-0184", "Prevoz Beograd → Plovdiv", null, new Dictionary<string, string>(), "1200.00", "exempt_international_transport", "exempt", "0", "0.00", "rs_vat_act_art_24_1_7"),
            new PrintLine("N-2026-0184", null, "advance_for_order", new Dictionary<string, string> { ["order"] = "N-2026-0184", ["route"] = "Beograd → Plovdiv" }, "40.00", "vat_standard", "standard", "20", "8.00", null),
        ],
        [new PrintTax("exempt_international_transport", "exempt", "0", "rs_vat_act_art_24_1_7", "1200.00", "0.00")],
        "1240.00", "8.00", "1248.00", [new PrintAdvance("AF-0031", "620.00")], "628.00", "sr", null);

    [Theory]
    [InlineData("sr")]
    [InlineData("en")]
    public void Renders_a_pdf_in_each_language(string language)
    {
        var pdf = InvoicePdfRenderer.Render(Data(), language);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.True(pdf.Length > 1000);
    }

    [Fact]
    public void Labels_come_from_resource_files_with_params_and_english_fallback()
    {
        Assert.Equal("Faktura", PdfLabels.T("sr", "title.final"));
        Assert.Equal("Invoice", PdfLabels.T("en", "title.final"));
        Assert.Equal("Avans za nalog N-1 (A → B)", PdfLabels.T("sr", "line.advance_for_order", new Dictionary<string, string> { ["order"] = "N-1", ["route"] = "A → B" }));
        Assert.Equal("Invoice", PdfLabels.T("de", "title.final"));
        Assert.Equal(PdfLabels.For("en").Keys.OrderBy(k => k), PdfLabels.For("sr").Keys.OrderBy(k => k));
    }
}
