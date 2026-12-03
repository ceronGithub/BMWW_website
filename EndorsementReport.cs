using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Slider_lapping;

/// <summary>Isang na-render na pahina ng report (isang machine): larawan para sa print at JPEG para sa PDF.</summary>
public sealed class ReportPage
{
    public BitmapSource Bitmap { get; init; } = null!;
    public byte[] Jpeg { get; init; } = Array.Empty<byte>();
    public int Width { get; init; }
    public int Height { get; init; }
}

/// <summary>Resulta ng pag-save ng PDF ng report: kung saan nasulat (null = hindi nasulat) at ang error kung may pumalpak.</summary>
public record ReportSaveResult(string? SavingFile, string? ServerFile, string? Error);

/// <summary>
/// Sec 11.5 - Endorsement report (isang pahina kada machine, design B):
///   Saving path : [Saving path]\endorsement\[petsa]-[shift]\Endorsement_[petsa]-[shift].pdf
///   Server path : [Server path]\endorsement\[petsa]-[shift]\Endorsement_[petsa]-[shift].pdf
/// Kusang nagagawa pagpasok ng bagong shift (ang shift na katatapos). May PRINT at EMAIL (Outlook / Gmail) sa Endorsement tab.
/// Ang pag-render ay sa UI thread; ang pagsulat ng file ay puwede sa background.
/// </summary>
public static class EndorsementReport
{
    public const string Folder = "endorsement";
    private const double PageWidth = 1280;      // lapad ng page sa pag-render (dip)
    private const double Scale = 2;             // 2x para malinaw sa print at PDF

    // ---------- pangalan at path ----------

    /// <summary>"2026-12-03|Morning" -> "2026-12-03-Morning" (pangalan ng folder at file).</summary>
    public static string NameOf(string shiftKey) => shiftKey.Replace('|', '-');

    public static string FileName(string shiftKey) => "Endorsement_" + NameOf(shiftKey) + ".pdf";

    private static string? ReportRoot(string? basePath) =>
        string.IsNullOrWhiteSpace(basePath) ? null : Path.Combine(basePath.Trim(), Folder);

    public static string? SavingRoot(AppSettings s) => ReportRoot(s.SavingPath);
    public static string? ServerRoot(AppSettings s) => ReportRoot(s.ServerPath);

    /// <summary>Pinakabagong PDF ng report (Saving path o Server path); null kung wala pa.</summary>
    public static string? LatestPdf(AppSettings s)
    {
        string? best = null;
        DateTime bestTime = DateTime.MinValue;
        foreach (var root in new[] { SavingRoot(s), ServerRoot(s) })     // Saving muna: ito ang panalo kapag magkapareho ng oras
        {
            if (root == null) continue;
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var f in Directory.EnumerateFiles(root, "Endorsement_*.pdf", SearchOption.AllDirectories))
                {
                    var t = File.GetLastWriteTime(f);
                    if (best == null || t > bestTime) { best = f; bestTime = t; }
                }
            }
            catch (Exception ex) { ErrorTrap.Log("Endorsement latest pdf " + root, ex); }
        }
        return best;
    }

    // ---------- render ----------

    /// <summary>I-render ang bawat card bilang isang pahina. Tawagin sa UI thread.</summary>
    public static List<ReportPage> RenderPages(IEnumerable<EndorsementCard> cards)
    {
        var list = new List<ReportPage>();
        foreach (var c in cards) list.Add(RenderPage(c));
        return list;
    }

    private static ReportPage RenderPage(EndorsementCard card)
    {
        var oldActions = card.ShowActions;
        card.ShowActions = false;                   // walang "Open Path Directory" sa report
        try
        {
            var page = new EndorsementPage { DataContext = card };
            var host = new Border { Background = Brushes.White, Padding = new Thickness(18), Width = PageWidth, Child = page };
            TextElement.SetFontFamily(host, new FontFamily("Segoe UI"));
            TextElement.SetFontSize(host, 13);
            if (Application.Current.TryFindResource("InkBrush") is Brush ink) TextElement.SetForeground(host, ink);

            host.Measure(new Size(PageWidth, double.PositiveInfinity));
            host.Arrange(new Rect(0, 0, host.DesiredSize.Width, host.DesiredSize.Height));
            host.UpdateLayout();

            int w = (int)Math.Ceiling(host.DesiredSize.Width * Scale);
            int h = (int)Math.Ceiling(host.DesiredSize.Height * Scale);
            var rtb = new RenderTargetBitmap(w, h, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            rtb.Render(host);
            rtb.Freeze();

            var enc = new JpegBitmapEncoder { QualityLevel = 92 };
            enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(rtb, PixelFormats.Bgr24, null, 0)));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return new ReportPage { Bitmap = rtb, Jpeg = ms.ToArray(), Width = w, Height = h };
        }
        finally { card.ShowActions = oldActions; }
    }

    // ---------- PDF ----------

    /// <summary>Isulat ang PDF sa Saving path at Server path (puwede sa background thread). Papalitan ang file ng parehong shift.</summary>
    public static ReportSaveResult SavePdf(AppSettings s, string shiftKey, IReadOnlyList<ReportPage> pages)
    {
        var bytes = PdfBuilder.Build(pages.Select(p => new PdfImage(p.Jpeg, p.Width, p.Height)).ToList());
        var name = NameOf(shiftKey);
        string? savingFile = null, serverFile = null;
        var errors = new List<string>();

        foreach (var (label, root) in new[] { ("Saving path", SavingRoot(s)), ("Server path", ServerRoot(s)) })
        {
            if (root == null) continue;
            try
            {
                var dir = Path.Combine(root, name);
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, FileName(shiftKey));
                File.WriteAllBytes(file, bytes);
                if (label == "Saving path") savingFile = file; else serverFile = file;
            }
            catch (Exception ex)
            {
                errors.Add(label + ": " + ex.Message);
                ErrorTrap.Log("Endorsement pdf " + label, ex);
            }
        }
        return new ReportSaveResult(savingFile, serverFile, errors.Count == 0 ? null : string.Join(" | ", errors));
    }

    // ---------- print ----------

    /// <summary>Print ng mga pahina (A4, isang machine kada pahina). False kung kinansela ng user.</summary>
    public static bool Print(IReadOnlyList<ReportPage> pages, string title)
    {
        var pd = new PrintDialog();
        pd.PrintTicket.PageOrientation = System.Printing.PageOrientation.Landscape;
        if (pd.ShowDialog() != true) return false;

        double w = pd.PrintableAreaWidth, h = pd.PrintableAreaHeight;
        const double margin = 24;
        bool paperPortrait = h > w;

        var doc = new FixedDocument();
        doc.DocumentPaginator.PageSize = new Size(w, h);
        foreach (var p in pages)
        {
            var img = new Image { Source = p.Bitmap, Stretch = Stretch.Uniform };
            if (paperPortrait && p.Width > p.Height) img.LayoutTransform = new RotateTransform(90);     // papel na portrait: ikutin ang larawan

            var fit = new Viewbox { Width = Math.Max(10, w - 2 * margin), Height = Math.Max(10, h - 2 * margin), Child = img };
            var fp = new FixedPage { Width = w, Height = h };
            FixedPage.SetLeft(fit, margin);
            FixedPage.SetTop(fit, margin);
            fp.Children.Add(fit);
            fp.Measure(new Size(w, h));
            fp.Arrange(new Rect(0, 0, w, h));
            fp.UpdateLayout();

            var content = new PageContent();
            ((IAddChild)content).AddChild(fp);
            doc.Pages.Add(content);
        }
        pd.PrintDocument(doc.DocumentPaginator, title);
        return true;
    }

    // ---------- email ----------

    /// <summary>
    /// Outlook (desktop): bagong mensahe na nakakabit na ang PDF; ang user ang magpipindot ng Send.
    /// Ibabalik ang error message kung hindi nagawa (walang Outlook desktop), null kung ok.
    /// </summary>
    public static string? EmailOutlook(string pdf, string subject, string body)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Outlook.Application");
            if (type == null)
            {
                Reveal(pdf);
                return "Outlook (desktop) was not found on this PC. The report folder was opened so you can attach the PDF yourself, or use the Gmail option.";
            }
            dynamic app = Activator.CreateInstance(type)!;
            dynamic mail = app.CreateItem(0);       // 0 = olMailItem
            mail.Subject = subject;
            mail.Body = body;
            mail.Attachments.Add(pdf);
            mail.Display(false);
            return null;
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement outlook", ex);
            Reveal(pdf);
            return "Outlook could not create the message (" + ex.Message + "). The report folder was opened so you can attach the PDF yourself.";
        }
    }

    /// <summary>
    /// Gmail (browser): bubukas ang bagong mensahe sa browser; hindi nakakabit ng file ang web Gmail,
    /// kaya binubuksan din ang folder na naka-select ang PDF para i-drag ng user sa mensahe.
    /// </summary>
    public static string? EmailGmail(string pdf, string subject, string body)
    {
        try
        {
            var url = "https://mail.google.com/mail/?view=cm&fs=1&su=" + Uri.EscapeDataString(subject) +
                      "&body=" + Uri.EscapeDataString(body);
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            Reveal(pdf);
            return null;
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement gmail", ex);
            return "Gmail could not be opened: " + ex.Message;
        }
    }

    /// <summary>Buksan ang folder sa Explorer na naka-select ang file.</summary>
    public static void Reveal(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { ErrorTrap.Log("Endorsement reveal " + path, ex); }
    }
}
