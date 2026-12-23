using System.Drawing;
using System.Drawing.Imaging;
using UPlant.Mobile;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using ZXing.QrCode.Internal;
using FormatException = System.FormatException;

namespace UPlant.Dymo.Windows;

internal static class WindowsLabel
{
    private const int QuietZoneModules = 4;
    private const int PreferredTextWidth = 375;

    public static byte[][] Encode(LabelRequest label)
    {
        const int height = Dymo640PrintJob.HeadDots;
        const int rightMargin = 18;
        var (printableRows, fontSize, linePitch) = label.Format switch
        {
            LabelRequest.Individual19 => (100, 19, 25),
            LabelRequest.Individual12 => (60, 16, 19),
            LabelRequest.Seed12 or LabelRequest.Seed12Qr => (60, 20, 25),
            null => (height, 30, 36),
            _ => throw new FormatException("Formato etichetta non riconosciuto.")
        };
        var seed = label.Format is LabelRequest.Seed12 or LabelRequest.Seed12Qr;
        var narrowQr = label.Format != null;
        var qr = label.Format == LabelRequest.Seed12 ? null
            : narrowQr ? CreateNarrowQr(label.Url, printableRows) : CreateLegacyQr(label.Url);
        var module = qr == null ? 0 : narrowQr
            ? NarrowModuleSize(qr, printableRows)
            : Math.Min(height / qr.Height, 156 / (qr.Width + 2 * QuietZoneModules));
        if (qr != null && module < 2)
            throw new FormatException($"L'indirizzo è troppo lungo per il QR da {(printableRows == 60 ? 12 : narrowQr ? 19 : 24)} mm.");
        var textLeft = qr == null ? 12 : narrowQr ? 12 + (qr.Width + 2 * QuietZoneModules) * module : 156;

        string[] lines = seed ? [label.Name, label.Ipen] : [label.Name, label.Ipen, label.Number];
        using var baseFont = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var format = StringFormat.GenericTypographic;
        using var measure = new Bitmap(1, 1);
        using var measureGraphics = Graphics.FromImage(measure);
        float Measure(string line, Font font) => measureGraphics.MeasureString(line, font, PointF.Empty, format).Width;
        if (label.Format == LabelRequest.Individual19)
        {
            lines = Individual19Lines(label, line => Measure(line, baseFont));
            linePitch = printableRows / Math.Max(2, lines.Length);
            fontSize = lines.Length switch { 4 => 19, 3 => 24, _ => 30 };
        }
        using var font = new Font(baseFont.FontFamily, fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        float SizeFor(string line)
        {
            if (label.Format != LabelRequest.Individual19) return fontSize;
            // Aim for about 53 mm of text at 180 dpi, then extend the tape for readability.
            var measured = Measure(line, font);
            return measured <= PreferredTextWidth ? fontSize : Math.Max(15, MathF.Floor(fontSize * PreferredTextWidth / measured));
        }
        var sizes = lines.Select(SizeFor).ToArray();
        var widest = 0f;
        for (var i = 0; i < lines.Length; i++)
        {
            using var fitted = new Font(font.FontFamily, sizes[i], font.Style, GraphicsUnit.Pixel);
            widest = Math.Max(widest, Measure(lines[i], fitted));
        }
        var width = Math.Max(150, textLeft + (int)Math.Ceiling(widest) + rightMargin);
        if (width > Dymo640PrintJob.MaxColumns) throw new FormatException("Il testo è troppo lungo per l'etichetta.");

        using var image = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(image);
        graphics.Clear(Color.White);
        if (qr != null)
        {
            var left = narrowQr ? 6 + QuietZoneModules * module : (textLeft - qr.Width * module) / 2;
            var top = (height - qr.Height * module) / 2;
            for (var y = 0; y < qr.Height; y++)
            for (var x = 0; x < qr.Width; x++)
                if (qr[x, y]) graphics.FillRectangle(Brushes.Black, left + x * module, top + y * module, module, module);
        }

        var textTop = label.Format == null ? 9 : (height - lines.Length * linePitch) / 2;
        for (var index = 0; index < lines.Length; index++)
        {
            using var fitted = new Font(font.FontFamily, sizes[index], font.Style, GraphicsUnit.Pixel);
            var y = textTop + index * linePitch + (fontSize - sizes[index]) / 2;
            graphics.DrawString(lines[index], fitted, Brushes.Black, new PointF(textLeft, y), format);
        }

        var raster = new byte[width * height / 8];
        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
            if (image.GetPixel(x, y).R < 128)
                raster[x * (height / 8) + (height - 1 - y) / 8] |= (byte)(0x80 >> (y % 8));
        return Dymo640PrintJob.Encode(width, raster, label.Copies).ToArray();
    }

    internal static string[] Individual19Lines(LabelRequest label, Func<string, float> measure)
    {
        var name = label.Name.Trim();
        var split = new[] { " subsp. ", " var. ", " '" }
            .Select(marker => name.IndexOf(marker, StringComparison.OrdinalIgnoreCase))
            .Where(i => i > 0).DefaultIfEmpty(name.Length).Min();
        if (split == name.Length && measure(name) > PreferredTextWidth)
        {
            // Keep the binomial together when there is a suffix, otherwise wrap between its words.
            var genusEnd = name.IndexOf(' ');
            if (genusEnd > 0)
            {
                var speciesEnd = name.IndexOf(' ', genusEnd + 1);
                split = speciesEnd > 0 ? speciesEnd : genusEnd;
            }
        }
        var first = name[..split];
        var second = name[split..].Trim();
        var ipen = label.Ipen.Trim();
        var number = label.Number.Trim();
        number = number[(number.LastIndexOf('/') + 1)..];
        var lines = new List<string> { first };
        if (second.Length > 0) lines.Add(second);
        if (ipen.Length > 0) lines.Add(ipen);
        if (number.Length > 0) lines.Add(number);
        return lines.ToArray();
    }

    private static BitMatrix CreateNarrowQr(string url, int rows)
    {
        var medium = CreateQrWriterMatrix(url, ErrorCorrectionLevel.M);
        var low = CreateQrWriterMatrix(url, ErrorCorrectionLevel.L);
        var best = NarrowModuleSize(low, rows) > NarrowModuleSize(medium, rows) ? low : medium;

        // The scheme and host are case-insensitive. Uppercase lets ZXing encode the authority
        // in alphanumeric mode while preserving the case-sensitive path and accession/individual code.
        if (NarrowModuleSize(best, rows) < 2 && Uri.TryCreate(url, UriKind.Absolute, out var address))
        {
            var optimizedUrl = address.GetLeftPart(UriPartial.Authority).ToUpperInvariant() + address.PathAndQuery;
            foreach (var correction in new[] { ErrorCorrectionLevel.M, ErrorCorrectionLevel.L })
            {
                var optimized = CreateQrWriterMatrix(optimizedUrl, correction, compact: true);
                if (NarrowModuleSize(optimized, rows) > NarrowModuleSize(best, rows)) best = optimized;
            }
        }

        // The portal accepts the same GUID without hyphens. Use that URI only if it permits larger modules.
        var compactUrl = CompactIndividualUrl(url);
        if (compactUrl != url)
        {
            foreach (var correction in new[] { ErrorCorrectionLevel.M, ErrorCorrectionLevel.L })
            {
                var compact = CreateQrWriterMatrix(compactUrl, correction);
                if (NarrowModuleSize(compact, rows) > NarrowModuleSize(best, rows)) best = compact;
            }
        }
        return best;
    }

    private static int NarrowModuleSize(BitMatrix qr, int printableRows) => Math.Min(printableRows / qr.Height,
        Dymo640PrintJob.HeadDots / (qr.Height + 2 * QuietZoneModules));

    private static string CompactIndividualUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address)) return url;
        var path = address.AbsolutePath;
        var idStart = path.LastIndexOf('/') + 1;
        if (Guid.TryParseExact(path.AsSpan(idStart), "D", out var pathId))
            return address.GetLeftPart(UriPartial.Authority) + path[..idStart] + pathId.ToString("N") + address.Query;

        var query = address.Query.TrimStart('?').Split('&');
        for (var index = 0; index < query.Length; index++)
        {
            var entry = query[index];
            if (entry.StartsWith("id=", StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(entry.AsSpan(3), "D", out var queryId))
            {
                query[index] = entry[..3] + queryId.ToString("N");
                return address.GetLeftPart(UriPartial.Path) + "?" + string.Join("&", query);
            }
        }
        return url;
    }

    private static BitMatrix CreateQrWriterMatrix(string url, ErrorCorrectionLevel correction, bool compact = false) =>
        new QRCodeWriter().encode(url, BarcodeFormat.QR_CODE, 0, 0, new Dictionary<EncodeHintType, object>
        {
            [EncodeHintType.MARGIN] = 0,
            [EncodeHintType.ERROR_CORRECTION] = correction,
            [EncodeHintType.QR_COMPACT] = compact
        });

    private static BitMatrix CreateLegacyQr(string url)
    {
        var writer = new QRCodeWriter();
        var hints = new Dictionary<EncodeHintType, object>
        {
            [EncodeHintType.MARGIN] = 0,
            [EncodeHintType.QR_VERSION] = 6,
            [EncodeHintType.ERROR_CORRECTION] = ErrorCorrectionLevel.M
        };
        try { return writer.encode(url, BarcodeFormat.QR_CODE, 0, 0, hints); }
        catch (WriterException)
        {
            hints[EncodeHintType.ERROR_CORRECTION] = ErrorCorrectionLevel.L;
            try { return writer.encode(url, BarcodeFormat.QR_CODE, 0, 0, hints); }
            catch (WriterException)
            {
                hints.Remove(EncodeHintType.QR_VERSION);
                return writer.encode(url, BarcodeFormat.QR_CODE, 0, 0, hints);
            }
        }
    }
}
