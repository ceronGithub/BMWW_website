using System.Globalization;
using System.IO;
using System.Text;

namespace Slider_lapping;

/// <summary>Isang larawan (JPEG) na magiging isang pahina ng PDF.</summary>
public record PdfImage(byte[] Jpeg, int Width, int Height);

/// <summary>
/// Maliit na PDF writer (walang NuGet): bawat larawan ay isang A4 landscape na pahina, nakasentro at kasya sa pahina.
/// Ginagamit ng Endorsement para sa report ng shift (isang pahina kada machine).
/// </summary>
public static class PdfBuilder
{
    private const double PageW = 841.89;     // A4 landscape (points)
    private const double PageH = 595.28;
    private const double Margin = 20;

    public static byte[] Build(IReadOnlyList<PdfImage> images)
    {
        var ms = new MemoryStream();
        int n = images.Count;
        var offsets = new long[3 + 3 * n];       // index = object number (0 ay hindi ginagamit)

        void Text(string s) { var b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); }
        void Begin(int id) { offsets[id] = ms.Position; Text($"{id} 0 obj\n"); }
        void End() => Text("endobj\n");
        string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        Text("%PDF-1.4\n");
        Begin(1); Text("<< /Type /Catalog /Pages 2 0 R >>\n"); End();
        var kids = string.Join(" ", Enumerable.Range(0, n).Select(i => $"{3 + 3 * i} 0 R"));
        Begin(2); Text($"<< /Type /Pages /Kids [{kids}] /Count {n} >>\n"); End();

        for (int i = 0; i < n; i++)
        {
            int pageId = 3 + 3 * i, contentId = 4 + 3 * i, imageId = 5 + 3 * i;
            var im = images[i];

            double scale = Math.Min((PageW - 2 * Margin) / im.Width, (PageH - 2 * Margin) / im.Height);
            double w = im.Width * scale, h = im.Height * scale;
            double x = (PageW - w) / 2, y = (PageH - h) / 2;

            Begin(pageId);
            Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(PageW)} {Num(PageH)}] " +
                 $"/Resources << /XObject << /Im0 {imageId} 0 R >> >> /Contents {contentId} 0 R >>\n");
            End();

            var content = $"q {Num(w)} 0 0 {Num(h)} {Num(x)} {Num(y)} cm /Im0 Do Q\n";
            Begin(contentId);
            Text($"<< /Length {content.Length} >>\nstream\n");
            Text(content);
            Text("endstream\n");
            End();

            Begin(imageId);
            Text($"<< /Type /XObject /Subtype /Image /Width {im.Width} /Height {im.Height} " +
                 $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {im.Jpeg.Length} >>\nstream\n");
            ms.Write(im.Jpeg, 0, im.Jpeg.Length);
            Text("\nendstream\n");
            End();
        }

        long xref = ms.Position;
        Text($"xref\n0 {offsets.Length}\n");
        Text("0000000000 65535 f \n");
        for (int id = 1; id < offsets.Length; id++)
            Text(offsets[id].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Text($"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }
}
