using Android.Graphics;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;
using ZXing.QrCode.Internal;
using Color = Android.Graphics.Color;
using Paint = Android.Graphics.Paint;

namespace UPlant.Mobile;

internal static class Dymo640IndividualLabel
{
    public static byte[][]? CreatePackets(IndividualLabel label)
    {
        const int height = Dymo640PrintJob.HeadDots;
        const int quietModules = 4;
        const int preferredQrVersion = 6;
        const int preferredQrWidth = 41;
        const int textLeft = 156;
        const int rightMargin = 18;

        if (!Uri.TryCreate(label.Url, UriKind.Absolute, out var url) || url.Scheme is not ("https" or "http"))
        {
            return null;
        }

        BitMatrix qr;
        try
        {
            var hints = new Dictionary<EncodeHintType, object>
            {
                [EncodeHintType.MARGIN] = 0,
                [EncodeHintType.ERROR_CORRECTION] = ErrorCorrectionLevel.L
            };
            var writer = new QRCodeWriter();
            qr = writer.encode(label.Url, BarcodeFormat.QR_CODE, 0, 0, hints);
            if (qr.Width <= preferredQrWidth)
            {
                // A 41-module symbol at three dots per module fills 123 of the 128 head dots.
                hints[EncodeHintType.QR_VERSION] = preferredQrVersion;
                hints[EncodeHintType.ERROR_CORRECTION] = ErrorCorrectionLevel.M;
                try
                {
                    qr = writer.encode(label.Url, BarcodeFormat.QR_CODE, 0, 0, hints);
                }
                catch (WriterException) when (qr.Width < preferredQrWidth)
                {
                    hints[EncodeHintType.ERROR_CORRECTION] = ErrorCorrectionLevel.L;
                    qr = writer.encode(label.Url, BarcodeFormat.QR_CODE, 0, 0, hints);
                }
                catch (WriterException)
                {
                    // This payload already uses all the space at level L.
                }
            }
        }
        catch (WriterException)
        {
            return null;
        }

        // Center the QR in the 128-dot raster. On 24 mm tape, the blank space outside
        // the printable band also contributes to the top and bottom quiet zones.
        // Across the length of the tape, the full quiet zone fits before the text.
        var moduleSize = Math.Min(height / qr.Height, textLeft / (qr.Width + quietModules * 2));
        if (moduleSize < 2)
        {
            return null;
        }

        var lines = new[] { label.Name ?? "", label.Ipen ?? "", label.Number ?? "" };
        using var paint = new Paint(PaintFlags.AntiAlias) { Color = Color.Black, TextSize = 30 };
        paint.SetTypeface(Typeface.DefaultBold);
        var columns = textLeft + (int)Math.Ceiling(lines.Max(line => paint.MeasureText(line))) + rightMargin;
        if (columns > Dymo640PrintJob.MaxColumns)
        {
            return null;
        }

        using var bitmap = Bitmap.CreateBitmap(columns, height, Bitmap.Config.Argb8888!)!;
        using var canvas = new Canvas(bitmap);
        using var qrPaint = new Paint { Color = Color.Black };
        canvas.DrawColor(Color.White);
        var qrLeft = (textLeft - qr.Width * moduleSize) / 2;
        var qrTop = (height - qr.Height * moduleSize) / 2;
        for (var y = 0; y < qr.Height; y++)
        {
            for (var x = 0; x < qr.Width; x++)
            {
                if (qr[x, y])
                {
                    var left = qrLeft + x * moduleSize;
                    var top = qrTop + y * moduleSize;
                    canvas.DrawRect(left, top, left + moduleSize, top + moduleSize, qrPaint);
                }
            }
        }
        for (var i = 0; i < lines.Length; i++)
        {
            canvas.DrawText(lines[i], textLeft, 39 + i * 36, paint);
        }

        var pixels = new int[columns * height];
        bitmap.GetPixels(pixels, 0, columns, 0, 0, columns, height);
        var raster = new byte[pixels.Length / 8];
        var bytesPerColumn = height / 8;
        for (var x = 0; x < columns; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if ((pixels[y * columns + x] & 0xFF) < 128)
                {
                    // Number the head bytes from the bottom. Within each byte the upper dot is the high bit.
                    var index = x * bytesPerColumn + bytesPerColumn - 1 - y / 8;
                    raster[index] |= (byte)(0x80 >> (y % 8));
                }
            }
        }
        return Dymo640PrintJob.Encode(columns, raster).ToArray();
    }
}
