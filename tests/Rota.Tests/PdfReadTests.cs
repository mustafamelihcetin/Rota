using Rota.Core;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Rota.Tests;

public class PdfReadTests
{
    [Fact]
    public void ReadText_ExtractsTextFromPdf()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(PageSize.A4).AddText("Kubernetes Docker", 12, new PdfPoint(25, 700), font);
        var path = Path.Combine(Path.GetTempPath(), $"rota-test-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, builder.Build());
        try { Assert.Contains("Kubernetes", Store.ReadText(path)); }
        finally { File.Delete(path); }
    }
}
