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
    public static byte[][] Encode(LabelRequest label)
    {
        const int height = Dymo640PrintJob.HeadDots;
        const int textLeft = 156;
        const int rightMargin = 18;
        var qr = CreateQr(label.Url);
        var module = Math.Min(height / qr.Height, textLeft / (qr.Width + 8));
        if (module < 2) throw new FormatException("L'indirizzo è troppo lungo per il QR da 24 mm.");

        string[] lines = [label.Name, label.Ipen, label.Number];
        using var font = new Font("Segoe UI", 30, FontStyle.Bold, GraphicsUnit.Pixel);
        using var format = StringFormat.GenericTypographic;
        using var measure = new Bitmap(1, 1);
        using var measureGraphics = Graphics.FromImage(measure);
        var width = textLeft + (int)Math.Ceiling(lines.Max(line => measureGraphics.MeasureString(line, font, PointF.Empty, format).Width))
            + rightMargin;
        if (width > Dymo640PrintJob.MaxColumns) throw new FormatException("Il testo è troppo lungo per l'etichetta.");

        using var image = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(image);
        graphics.Clear(Color.White);
        var left = (textLeft - qr.Width * module) / 2;
        var top = (height - qr.Height * module) / 2;
        for (var y = 0; y < qr.Height; y++)
        for (var x = 0; x < qr.Width; x++)
            if (qr[x, y]) graphics.FillRectangle(Brushes.Black, left + x * module, top + y * module, module, module);

        for (var index = 0; index < lines.Length; index++)
            graphics.DrawString(lines[index], font, Brushes.Black, new PointF(textLeft, 9 + index * 36), format);

        var raster = new byte[width * height / 8];
        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
            if (image.GetPixel(x, y).R < 128)
                raster[x * (height / 8) + (height - 1 - y) / 8] |= (byte)(0x80 >> (y % 8));
        return Dymo640PrintJob.Encode(width, raster, label.Copies).ToArray();
    }

    private static BitMatrix CreateQr(string url)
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
