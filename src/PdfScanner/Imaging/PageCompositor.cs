using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PdfScanner.Imaging;

/// <summary>
/// Places the real content of one scan onto an existing page, below whatever is
/// already on it. Typical use: the back of an ID card scanned on a flatbed is
/// cropped out of its (mostly blank) page and laid under the front on page 1.
/// </summary>
[SupportedOSPlatform("windows")]
public static class PageCompositor
{
    private const int FallbackDpi = 200;

    /// <summary>Space left between the existing content and the added content.</summary>
    private const double GapInches = 1.0;

    /// <summary>Margin kept free at the page edges when placing content.</summary>
    private const double MarginInches = 0.2;

    // ---- content detection tuning -------------------------------------
    /// <summary>Detection grid cell size (~1.3 mm).</summary>
    private const double CellInches = 0.05;

    /// <summary>A cell is "content" when at least this share of its pixels is ink.</summary>
    private const double CellInkShare = 0.12;

    /// <summary>Cells closer than this are treated as one block (joins lines of text).</summary>
    private const double JoinInches = 0.15;

    /// <summary>Blocks thinner than this are scanner lines / lid shadows, not content.</summary>
    private const double MinThicknessInches = 0.12;

    /// <summary>Smaller blocks are kept only if at least this share of the biggest one.</summary>
    private const double KeepShareOfLargest = 0.15;

    /// <summary>
    /// Isolated groups of fewer cells than this (~10 mm²) are dust / hair, removed
    /// before nearby marks are joined – otherwise a speck next to the card stretches its box.
    /// </summary>
    private const int MinSpeckCells = 6;

    /// <summary>A pixel is ink when a channel differs from the paper colour by more than this.</summary>
    private const int InkDistance = 32;

    /// <summary>
    /// Crop the content of <paramref name="addPath"/> and draw it on
    /// <paramref name="basePath"/> (rewritten in place) below that page's content,
    /// keeping the physical size where it fits. The page size never changes; content
    /// that does not fit is shrunk. Returns false (and changes nothing) when the
    /// added scan looks blank.
    /// </summary>
    public static bool AppendContent(string basePath, string addPath)
    {
        using Bitmap basePage = ImageOps.LoadDetached(basePath);
        using Bitmap addPage = ImageOps.LoadDetached(addPath);

        float baseDpi = Dpi(basePage);
        float addDpi = Dpi(addPage);

        Rectangle? addBox = FindContentBounds(addPage);
        if (addBox is not Rectangle src)
            return false;

        Rectangle? baseBox = FindContentBounds(basePage);

        int margin = (int)Math.Round(MarginInches * baseDpi);
        // Both content boxes carry ~1 cell of breathing room; take it out of the gap
        // so the visible space between the two pieces is close to GapInches.
        int gap = (int)Math.Round((GapInches - 2 * CellInches) * baseDpi);

        // Same physical size on the base page, even if the two scans differ in DPI.
        double scale = baseDpi / addDpi;
        double w = src.Width * scale;
        double h = src.Height * scale;

        // Never wider than the page.
        double maxW = basePage.Width - 2 * margin;
        if (w > maxW)
        {
            h *= maxW / w;
            w = maxW;
        }

        int y = baseBox is Rectangle b ? b.Bottom + gap : margin;

        // The page keeps its size: shrink the added content to fit the room left.
        // If there is barely any room, close up the gap rather than shrink to nothing.
        int minH = (int)Math.Min(h, 0.75 * baseDpi);
        if (basePage.Height - margin - y < minH)
            y = Math.Max(margin, basePage.Height - margin - minH);

        double room = basePage.Height - margin - y;
        if (h > room)
        {
            double fit = Math.Max(0.01, room / h);
            w *= fit;
            h *= fit;
        }

        // Line up with the left edge of the existing content, pushed left if needed.
        int x = baseBox?.Left ?? margin;
        x = Math.Max(margin, Math.Min(x, basePage.Width - margin - (int)Math.Ceiling(w)));

        using var output = new Bitmap(basePage.Width, basePage.Height, PixelFormat.Format24bppRgb);
        output.SetResolution(baseDpi, Dpi(basePage, vertical: true));
        using (Graphics g = Graphics.FromImage(output))
        {
            g.Clear(Color.White);
            g.DrawImageUnscaled(basePage, 0, 0);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            var dest = new Rectangle(x, y, Math.Max(1, (int)Math.Round(w)), Math.Max(1, (int)Math.Round(h)));
            using var attributes = new ImageAttributes();
            attributes.SetWrapMode(WrapMode.TileFlipXY); // no grey fringe at the crop edges
            g.DrawImage(addPage, dest, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, attributes);
        }

        output.Save(basePath, ImageFormat.Png);
        return true;
    }

    /// <summary>
    /// Bounding box of the real content of a scan (e.g. the card lying on the glass),
    /// or null if it looks blank.
    /// <para>
    /// Works on a coarse grid so dust specks never count, measures the paper colour
    /// from the scan itself, joins nearby marks into blocks, drops thin scanner
    /// lines along the glass edges, and keeps the biggest block plus any other
    /// substantial ones.
    /// </para>
    /// </summary>
    public static Rectangle? FindContentBounds(Bitmap bitmap)
    {
        int width = bitmap.Width, height = bitmap.Height;
        if (width < 8 || height < 8)
            return null;

        float dpi = Dpi(bitmap);
        int cell = Math.Max(3, (int)Math.Round(CellInches * dpi));
        int gw = (width + cell - 1) / cell;
        int gh = (height + cell - 1) / cell;

        bool[] ink = InkGrid(bitmap, cell, gw, gh);
        ClearEdgeLines(ink, gw, gh, (int)Math.Ceiling(0.3 / CellInches));
        ClearSpecks(ink, gw, gh, MinSpeckCells);

        // Join cells into blocks: dilate, then label connected regions.
        int join = Math.Max(1, (int)Math.Round(JoinInches / CellInches));
        bool[] grown = Dilate(ink, gw, gh, join);
        int[] label = new int[gw * gh];
        var blocks = new List<Block>();
        var stack = new Stack<int>();

        for (int start = 0; start < label.Length; start++)
        {
            if (!grown[start] || label[start] != 0)
                continue;

            var block = new Block { MinX = int.MaxValue, MinY = int.MaxValue, MaxX = -1, MaxY = -1 };
            int id = blocks.Count + 1;
            label[start] = id;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int cx = i % gw, cy = i / gw;
                if (ink[i])
                {
                    // Extent and size come from real ink cells, not the dilated halo.
                    block.Cells++;
                    block.MinX = Math.Min(block.MinX, cx);
                    block.MaxX = Math.Max(block.MaxX, cx);
                    block.MinY = Math.Min(block.MinY, cy);
                    block.MaxY = Math.Max(block.MaxY, cy);
                }

                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= gw || ny >= gh)
                        continue;
                    int n = ny * gw + nx;
                    if (grown[n] && label[n] == 0)
                    {
                        label[n] = id;
                        stack.Push(n);
                    }
                }
            }

            blocks.Add(block);
        }

        int minThick = Math.Max(1, (int)Math.Round(MinThicknessInches / CellInches));
        blocks.RemoveAll(bk => bk.Cells == 0 ||
                               bk.MaxX - bk.MinX + 1 < minThick ||
                               bk.MaxY - bk.MinY + 1 < minThick);
        if (blocks.Count == 0)
            return null;

        int largest = 0;
        foreach (Block bk in blocks)
            largest = Math.Max(largest, bk.Cells);

        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        foreach (Block bk in blocks)
        {
            if (bk.Cells < largest * KeepShareOfLargest)
                continue;
            x0 = Math.Min(x0, bk.MinX);
            y0 = Math.Min(y0, bk.MinY);
            x1 = Math.Max(x1, bk.MaxX);
            y1 = Math.Max(y1, bk.MaxY);
        }

        // One extra cell all round recovers edge cells that were only partly covered.
        return Rectangle.FromLTRB(
            Math.Max(0, (x0 - 1) * cell),
            Math.Max(0, (y0 - 1) * cell),
            Math.Min(width, (x1 + 2) * cell),
            Math.Min(height, (y1 + 2) * cell));
    }

    // ------------------------------------------------------------------

    private sealed class Block
    {
        public int Cells, MinX, MinY, MaxX, MaxY;
    }

    /// <summary>Grid of cells that are mostly ink (differ from the paper colour).</summary>
    private static bool[] InkGrid(Bitmap bitmap, int cell, int gw, int gh)
    {
        int width = bitmap.Width, height = bitmap.Height;
        var counts = new int[gw * gh];

        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var line = new byte[width * 3];
            (int pb, int pg, int pr) = PaperColour(data, line);

            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, line, 0, line.Length);
                int rowBase = (y / cell) * gw;
                for (int x = 0, i = 0; x < width; x++, i += 3)
                {
                    if (Math.Abs(line[i] - pb) > InkDistance ||
                        Math.Abs(line[i + 1] - pg) > InkDistance ||
                        Math.Abs(line[i + 2] - pr) > InkDistance)
                    {
                        counts[rowBase + x / cell]++;
                    }
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        var ink = new bool[gw * gh];
        for (int cy = 0; cy < gh; cy++)
        {
            int ch = Math.Min(cell, height - cy * cell);
            for (int cx = 0; cx < gw; cx++)
            {
                int cw = Math.Min(cell, width - cx * cell);
                int idx = cy * gw + cx;
                ink[idx] = counts[idx] >= CellInkShare * cw * ch;
            }
        }

        return ink;
    }

    /// <summary>
    /// The paper / scanner-lid colour: the most common colour among the brighter
    /// pixels (most of a flatbed scan of a card is empty glass).
    /// </summary>
    private static (int b, int g, int r) PaperColour(BitmapData data, byte[] line)
    {
        var hist = new int[3, 64]; // 4-level buckets per channel
        int step = Math.Max(1, Math.Min(data.Width, data.Height) / 300);

        for (int y = 0; y < data.Height; y += step)
        {
            Marshal.Copy(data.Scan0 + y * data.Stride, line, 0, data.Width * 3);
            for (int x = 0; x < data.Width; x += step)
            {
                int i = x * 3;
                if (line[i] + line[i + 1] + line[i + 2] < 3 * 150)
                    continue; // clearly not paper
                hist[0, line[i] >> 2]++;
                hist[1, line[i + 1] >> 2]++;
                hist[2, line[i + 2] >> 2]++;
            }
        }

        int Mode(int c)
        {
            int best = 63;
            for (int v = 0; v < 64; v++)
                if (hist[c, v] > hist[c, best])
                    best = v;
            return hist[c, best] == 0 ? 255 : (best << 2) + 2;
        }

        return (Mode(0), Mode(1), Mode(2));
    }

    /// <summary>
    /// Remove long straight runs of ink cells hugging an image edge – the grey line
    /// or lid shadow a flatbed leaves at the border of the glass.
    /// </summary>
    private static void ClearEdgeLines(bool[] ink, int gw, int gh, int band)
    {
        band = Math.Min(band, Math.Min(gw, gh) / 4);

        for (int k = 0; k < band; k++)
        {
            foreach (int cy in new[] { k, gh - 1 - k })
            {
                int n = 0;
                for (int cx = 0; cx < gw; cx++)
                    if (ink[cy * gw + cx]) n++;
                if (n > gw * 0.6)
                    for (int cx = 0; cx < gw; cx++) ink[cy * gw + cx] = false;
            }

            foreach (int cx in new[] { k, gw - 1 - k })
            {
                int n = 0;
                for (int cy = 0; cy < gh; cy++)
                    if (ink[cy * gw + cx]) n++;
                if (n > gh * 0.6)
                    for (int cy = 0; cy < gh; cy++) ink[cy * gw + cx] = false;
            }
        }
    }

    /// <summary>Clear 8-connected groups of ink cells smaller than <paramref name="minCells"/>.</summary>
    private static void ClearSpecks(bool[] ink, int gw, int gh, int minCells)
    {
        var seen = new bool[ink.Length];
        var group = new List<int>();
        var stack = new Stack<int>();

        for (int start = 0; start < ink.Length; start++)
        {
            if (!ink[start] || seen[start])
                continue;

            group.Clear();
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                group.Add(i);
                int cx = i % gw, cy = i / gw;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= gw || ny >= gh)
                        continue;
                    int n = ny * gw + nx;
                    if (ink[n] && !seen[n])
                    {
                        seen[n] = true;
                        stack.Push(n);
                    }
                }
            }

            if (group.Count < minCells)
                foreach (int i in group)
                    ink[i] = false;
        }
    }

    private static bool[] Dilate(bool[] src, int gw, int gh, int r)
    {
        // Separable square dilation: rows then columns.
        var tmp = new bool[src.Length];
        for (int y = 0; y < gh; y++)
        {
            int last = int.MinValue / 2;
            for (int x = 0; x < gw; x++)
                if (src[y * gw + x]) last = x;
                else if (x - last <= r) tmp[y * gw + x] = true;
            last = int.MaxValue / 2;
            for (int x = gw - 1; x >= 0; x--)
            {
                if (src[y * gw + x]) { last = x; tmp[y * gw + x] = true; }
                else if (last - x <= r) tmp[y * gw + x] = true;
            }
        }

        var dst = new bool[src.Length];
        for (int x = 0; x < gw; x++)
        {
            int last = int.MinValue / 2;
            for (int y = 0; y < gh; y++)
                if (tmp[y * gw + x]) { last = y; dst[y * gw + x] = true; }
                else if (y - last <= r) dst[y * gw + x] = true;
            last = int.MaxValue / 2;
            for (int y = gh - 1; y >= 0; y--)
                if (tmp[y * gw + x]) last = y;
                else if (last - y <= r) dst[y * gw + x] = true;
        }

        return dst;
    }

    private static float Dpi(Image image, bool vertical = false)
    {
        float v = vertical ? image.VerticalResolution : image.HorizontalResolution;
        return v >= 50 ? v : FallbackDpi;
    }
}
