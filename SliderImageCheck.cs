namespace BMWW;

/// <summary>
/// Fix sheet C18: sukat ng isang slider image (Rvs_OscPhs_*.png) at paghahambing sa mga base sample.
/// Purong computation (walang WPF / file), BGRA ang input.
/// </summary>
public static class SliderImageCheck
{
    public sealed record Features(int Width, int Height, int Background, int Peak, int Area, int Blobs, bool TouchesEdge)
    {
        /// <summary>Isang buong bilog na liwanag sa loob ng picture.</summary>
        public bool IsSpot => Blobs == 1 && !TouchesEdge;

        /// <summary>Malinaw na spot (hindi ang mahinang liwanag sa gilid ng rough).</summary>
        public bool IsBrightSpot => IsSpot && Peak >= 200;
    }

    private const int MinContrast = 40;     // peak - background; mas mababa = walang liwanag
    private const int MinBlob = 12;         // mas maliit = noise

    public static Features Measure(byte[] bgra, int width, int height)
    {
        int n = width * height;
        var lum = new int[n];
        var hist = new int[256];
        int used = 0;
        for (int i = 0; i < n; i++)
        {
            int b = bgra[i * 4], g = bgra[i * 4 + 1], r = bgra[i * 4 + 2];
            if (g > r + 40) { lum[i] = -1; continue; }          // berdeng crosshair ng machine: hindi kasama
            lum[i] = (r * 299 + g * 587 + b * 114) / 1000;
            hist[lum[i]]++; used++;
        }
        int Percentile(double p)
        {
            int target = (int)(used * p), sum = 0;
            for (int v = 0; v < 256; v++) { sum += hist[v]; if (sum > target) return v; }
            return 255;
        }
        if (used == 0) return new Features(width, height, 0, 0, 0, 0, false);

        int background = Percentile(0.5), peak = Percentile(0.995);
        if (peak - background < MinContrast) return new Features(width, height, background, peak, 0, 0, false);

        int limit = (background + peak) / 2, area = 0, blobs = 0;
        bool edge = false;
        var seen = new bool[n];
        var stack = new Stack<int>();
        for (int start = 0; start < n; start++)
        {
            if (seen[start] || lum[start] <= limit) continue;
            int size = 0;
            bool atEdge = false;
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int p = stack.Pop(), x = p % width, y = p / width;
                size++;
                if (x == 0 || y == 0 || x == width - 1 || y == height - 1) atEdge = true;
                void Visit(int q) { if (!seen[q] && lum[q] > limit) { seen[q] = true; stack.Push(q); } }
                if (x > 0) Visit(p - 1);
                if (x < width - 1) Visit(p + 1);
                if (y > 0) Visit(p - width);
                if (y < height - 1) Visit(p + width);
            }
            if (size < MinBlob) continue;
            blobs++; area += size; edge |= atEdge;
        }
        return new Features(width, height, background, peak, area, blobs, edge);
    }

    /// <summary>
    /// Tugma sa base? Ang base na isang buong spot ay para sa kahit anong laki ng picture; ang ibang base (rough) ay para sa kapareho ng laki.
    /// </summary>
    public static bool Matches(Features image, Features baseline)
    {
        if (Math.Abs(image.Background - baseline.Background) > 30) return false;
        if (image.Peak < baseline.Peak - 50) return false;
        if (baseline.IsBrightSpot) { if (!image.IsSpot) return false; }
        else if (image.Width != baseline.Width || image.Height != baseline.Height) return false;
        return image.Area >= baseline.Area * 0.4 && image.Area <= baseline.Area * 2.5;
    }
}
