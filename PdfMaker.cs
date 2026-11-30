using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FamilyDocs;

/// <summary>Builds a simple PDF (one A4 page per image) without any external library.</summary>
public static class PdfMaker
{
    private const double PageW = 595.28, PageH = 841.89, Margin = 24;
    private const int MaxPixels = 2400;

    public static byte[] FromImages(IList<(string Path, int Rotation)> images)
    {
        var jpegs = images.Select(i => ToJpeg(i.Path, i.Rotation)).ToList();

        using var ms = new MemoryStream();
        var offsets = new List<long>();
        void W(string s) { var b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); }
        void Obj(int n) { while (offsets.Count < n) offsets.Add(0); offsets[n - 1] = ms.Position; W($"{n} 0 obj\n"); }
        string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        W("%PDF-1.4\n%âãÏÓ\n");
        int pageCount = jpegs.Count;
        // object numbers: 1 catalog, 2 pages, then per page: page, contents, image
        var kids = string.Join(" ", Enumerable.Range(0, pageCount).Select(i => $"{3 + i * 3} 0 R"));

        Obj(1); W("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Obj(2); W($"<< /Type /Pages /Kids [{kids}] /Count {pageCount} >>\nendobj\n");

        for (int i = 0; i < pageCount; i++)
        {
            var (data, w, h) = jpegs[i];
            int pageObj = 3 + i * 3, contObj = pageObj + 1, imgObj = pageObj + 2;

            double scale = Math.Min((PageW - 2 * Margin) / w, (PageH - 2 * Margin) / h);
            double dw = w * scale, dh = h * scale;
            double x = (PageW - dw) / 2, y = (PageH - dh) / 2;
            var content = $"q {F(dw)} 0 0 {F(dh)} {F(x)} {F(y)} cm /Im0 Do Q\n";

            Obj(pageObj);
            W($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {F(PageW)} {F(PageH)}] " +
              $"/Resources << /XObject << /Im0 {imgObj} 0 R >> >> /Contents {contObj} 0 R >>\nendobj\n");

            Obj(contObj);
            W($"<< /Length {content.Length} >>\nstream\n{content}endstream\nendobj\n");

            Obj(imgObj);
            W($"<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace /DeviceRGB " +
              $"/BitsPerComponent 8 /Filter /DCTDecode /Length {data.Length} >>\nstream\n");
            ms.Write(data, 0, data.Length);
            W("\nendstream\nendobj\n");
        }

        long xref = ms.Position;
        W($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) W($"{o:D10} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    private static (byte[] Data, int W, int H) ToJpeg(string path, int rotation)
    {
        BitmapSource src = LoadBitmap(path);
        if (rotation % 360 != 0)
            src = new TransformedBitmap(src, new RotateTransform(rotation));

        double scale = Math.Min(1.0, (double)MaxPixels / Math.Max(src.PixelWidth, src.PixelHeight));
        int w = Math.Max(1, (int)Math.Round(src.PixelWidth * scale));
        int h = Math.Max(1, (int)Math.Round(src.PixelHeight * scale));

        // draw on white (removes PNG transparency) and resize
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            dc.DrawImage(src, new Rect(0, 0, w, h));
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var rgb = new FormatConvertedBitmap(rtb, PixelFormats.Bgr24, null, 0);

        var enc = new JpegBitmapEncoder { QualityLevel = 88 };
        enc.Frames.Add(BitmapFrame.Create(rgb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return (ms.ToArray(), w, h);
    }

    public static BitmapSource LoadBitmap(string path, int decodeWidth = 0)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
        bi.UriSource = new Uri(path);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    /// <summary>Reads the EXIF orientation of phone photos so they are not sideways.</summary>
    public static int ExifRotation(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var frame = BitmapFrame.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (frame.Metadata is BitmapMetadata md && md.ContainsQuery("System.Photo.Orientation"))
            {
                var o = Convert.ToInt32(md.GetQuery("System.Photo.Orientation"));
                return o switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
            }
        }
        catch { }
        return 0;
    }
}
