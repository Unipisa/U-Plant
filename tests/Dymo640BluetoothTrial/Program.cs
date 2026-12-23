using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using UPlant.Mobile;
using UPlant.Dymo.Windows;
using ZXing;
using ZXing.Common;
using UPlant.Services;

return await Trial.RunAsync(args);

internal static class Trial
{
    private const string SampleUrl = "https://uplant.example.org/Individui/Details/11111111-1111-4111-8111-111111111111";
    private static readonly LabelRequest Sample = new("Hypericum olympicum", "GR-0-IB-002585", "0002", SampleUrl, 1, false);

    public static async Task<int> RunAsync(string[] args)
    {
        var sent = false;
        try
        {
            if (args is ["--self-test"])
            {
                VerifyEncoding();
                VerifyTapeLayouts();
                return 0;
            }
            if (args.Length != 0 && args is not (["--scan"] or ["--label-19"] or ["--seed-12"] or ["--seed-12-qr"]))
            {
                Console.Error.WriteLine("Uso: Dymo640BluetoothTrial [--scan | --self-test | --label-19 | --seed-12 | --seed-12-qr]");
                return 2;
            }

            await WindowsDymo640.CheckAdapterAsync();

            Console.WriteLine("Cerco una DYMO 640CB via Bluetooth…");
            var devices = await WindowsDymo640.ScanAsync();
            foreach (var printer in devices)
            {
                Console.WriteLine($"Trovata: {printer.Name} [{printer.Address:X12}]");
            }
            if (devices.Length == 0)
            {
                throw new IOException("Nessuna 640CB rilevata. Accendila, avvicinala al PC e chiudi l'app che la usa sul telefono.");
            }
            if (args is ["--scan"])
            {
                return 0;
            }
            if (devices.Length != 1)
            {
                throw new IOException("Ci sono più stampanti compatibili. Lascia accesa solo quella da provare.");
            }

            var tape = args is ["--label-19"] ? 19 : args is ["--seed-12"] or ["--seed-12-qr"] ? 12 : 24;
            Console.Write($"Con il cavo USB staccato e il nastro da {tape} mm inserito, digita STAMPA per inviare una sola etichetta: ");
            if (!string.Equals(Console.ReadLine()?.Trim(), "STAMPA", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Prova annullata.");
                return 0;
            }

            var target = devices[0];
            var packets = tape switch
            {
                19 => WindowsLabel.Encode(Sample with { Format = LabelRequest.Individual19 }),
                12 when args is ["--seed-12-qr"] => WindowsLabel.Encode(SeedQrSample("https://uplant.example.org/")),
                12 => WindowsLabel.Encode(Sample with { Format = LabelRequest.Seed12, Number = "", Url = "" }),
                _ => CreatePackets()
            };
            await WindowsDymo640.PrintAsync(target, packets, () => sent = true, Console.WriteLine);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex is TimeoutException ? "Tempo massimo di attesa superato." : ex.Message);
            if (sent)
            {
                Console.Error.WriteLine("Controlla se è uscita l'etichetta prima di riprovare.");
            }
            return 1;
        }
    }

    private static byte[][] CreatePackets()
    {
        const int width = 300;
        const int height = Dymo640PrintJob.HeadDots;
        using var image = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(image))
        using (var font = new Font(FontFamily.GenericSansSerif, 29, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            graphics.Clear(Color.White);
            graphics.DrawString("UPLANT PC BLE", font, Brushes.Black, new Rectangle(0, 0, width, height), format);
        }

        var raster = new byte[width * height / 8];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (image.GetPixel(x, y).R < 128)
                {
                    var index = x * (height / 8) + (height - 1 - y) / 8;
                    raster[index] |= (byte)(0x80 >> (y % 8));
                }
            }
        }
        return Dymo640PrintJob.Encode(width, raster).ToArray();
    }

    private static void VerifyEncoding()
    {
        var packets = CreatePackets();
        var body = packets.Skip(1).SelectMany(packet => packet.Skip(1)).SkipLast(2).ToArray();
        if (packets[0].Length != 9 || BinaryPrimitives.ReadInt32LittleEndian(packets[0].AsSpan(4, 4)) != body.Length
            || body[8] != 1 || Dymo640PrintJob.Encode(300, new byte[4800], 3).Skip(1).First()[9] != 3
            || BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(13, 4)) != 300
            || body.AsSpan(21, 4800).IndexOfAnyExcept((byte)0) < 0
            || !packets[^1].AsSpan(^2).SequenceEqual(new byte[] { 0x12, 0x34 }))
        {
            throw new IOException("Il lavoro di prova non ha il formato atteso.");
        }
        Console.WriteLine($"Verifica locale riuscita: una copia, {packets.Length} scritture, massimo {packets.Max(packet => packet.Length)} byte.");
    }

    private static void VerifyTapeLayouts()
    {
        const string id = "11111111-1111-4111-8111-111111111111";
        foreach (var (portal, route, minimumModule) in new[]
        {
            ("https://localhost:7038/", "Individui/Details/" + id, 3),
            ("https://uplant.sma.unipi.it/", "Individui/Details/" + id, 3),
            ("https://uplant.example.org/collezioni/", "Individui/Details?id=" + id, 2)
        })
        {
            var url = portal + route;
            var (width, raster) = ReadRaster(WindowsLabel.Encode(Sample with { Url = url, Format = LabelRequest.Individual19 }), 100);
            if (ReadQr(width, raster)?.Text is not { } decoded
                || !IndividualQrLink.TryParse(new Uri(portal), decoded, out var decodedId) || decodedId != Guid.Parse(id))
                throw new IOException("Il QR da 19 mm non restituisce l'indirizzo dell'individuo.");

            // The first black bar of the top-left finder pattern is seven modules long.
            var qrTop = Enumerable.Range(0, Dymo640PrintJob.HeadDots)
                .First(y => Array.IndexOf(raster, (byte)0, y * width, 42) >= 0);
            var left = Array.IndexOf(raster, (byte)0, qrTop * width, 42);
            var run = Array.IndexOf(raster, (byte)255, left) - left;
            var module = run / 7;
            if (run % 7 != 0 || module < minimumModule || qrTop < 4 * module || left % width < 4 * module)
                throw new IOException($"Dimensionamento del QR inatteso per {portal}: {module} punti per modulo.");
            Console.WriteLine($"QR da 19 mm su {portal}: {module} punti per modulo.");
        }

        var longName = Sample with { Format = LabelRequest.Individual19, Name = "Chrysanthemum leucanthemifolium" };
        var wrapped = WindowsLabel.Individual19Lines(longName, text => text.Length * 13);
        if (wrapped[0] != "Chrysanthemum" || wrapped[1] != "leucanthemifolium")
            throw new IOException("Il binomio lungo deve andare a capo sul nastro da 19 mm.");
        var extended = WindowsLabel.Individual19Lines(longName with { Name = "Quercus robur fastigiata longissima" }, text => text.Length * 13);
        if (extended[0] != "Quercus robur" || extended[1] != "fastigiata longissima")
            throw new IOException("Il nome esteso deve andare a capo dopo la specie.");
        var detailed = Sample with
        {
            Format = LabelRequest.Individual19,
            Name = "Rhododendron ferrugineum subsp. test var. alba 'Rosea'",
            Ipen = "IT-0-PI-1234567890123456789012345678901234567890"
        };
        var lines = WindowsLabel.Individual19Lines(detailed, text => text.Length);
        if (lines.Length != 4 || lines[0] != "Rhododendron ferrugineum" || lines[1] != "subsp. test var. alba 'Rosea'"
            || lines[2] != detailed.Ipen || lines[3] != "0002")
            throw new IOException("Testo incompleto sulle quattro righe da 19 mm.");
        var fullNumber = Sample with { Ipen = "xx-0-PI-2026-0373", Number = "2026-0373/0001" };
        if (!WindowsLabel.Individual19Lines(fullNumber, text => text.Length).SequenceEqual(new[] { Sample.Name, fullNumber.Ipen, "0001" }))
            throw new IOException("Dopo l'IPEN deve comparire solo il numero breve dell'individuo.");
        var (longWidth, longRaster) = ReadRaster(WindowsLabel.Encode(detailed), 100);
        if (ReadQr(longWidth, longRaster) == null)
            throw new IOException("QR non leggibile con nome esteso.");

        var (seedWidth, seedRaster) = ReadRaster(WindowsLabel.Encode(Sample with
        {
            Format = LabelRequest.Seed12, Url = "", Number = ""
        }), 60);
        if (ReadQr(seedWidth, seedRaster) != null)
            throw new IOException("L'etichetta da 12 mm contiene un QR.");
        foreach (var portal in new[] { "https://localhost:7038/", "https://uplant.sma.unipi.it/", "https://dev3.adm.unipi.it/UPlant/" })
        {
            var sample = SeedQrSample(portal);
            var (width, raster) = ReadRaster(WindowsLabel.Encode(sample), 60);
            if (!Uri.TryCreate(ReadQr(width, raster)?.Text, UriKind.Absolute, out var seedUri) || seedUri != new Uri(sample.Url))
                throw new IOException($"Il QR da 12 mm non restituisce l'indirizzo dell'accessione per {portal}.");
            Console.WriteLine($"QR da 12 mm decodificato per {portal}.");

            var individualId = Guid.Parse(id);
            var individual = Sample with
            {
                Format = LabelRequest.Individual12,
                Url = portal + CompactLabelQr.IndividualPath + CompactLabelQr.Encode(individualId)
            };
            var (individualWidth, individualRaster) = ReadRaster(WindowsLabel.Encode(individual), 60);
            if (ReadQr(individualWidth, individualRaster)?.Text is not { } link
                || !IndividualQrLink.TryParse(new Uri(portal), link, out var decodedId) || decodedId != individualId
                || IndividualQrLink.TryParse(new Uri(portal), sample.Url, out _)
                || IndividualQrLink.TryParse(new Uri(portal + "altro/"), link, out _))
                throw new IOException($"Il QR da 12 mm non identifica correttamente l'individuo per {portal}.");
            Console.WriteLine($"QR individuo da 12 mm decodificato per {portal}.");
        }
        Console.WriteLine("Verifica raster riuscita per i formati da 19 e 12 mm.");
    }

    private static LabelRequest SeedQrSample(string portal) => Sample with
    {
        Format = LabelRequest.Seed12Qr,
        Number = "",
        Url = portal + CompactLabelQr.SeedPath + CompactLabelQr.Encode(Guid.Parse("d53f5c64-304f-4982-af69-51558d5eddd3"))
    };

    private static (int Width, byte[] Pixels) ReadRaster(byte[][] packets, int printableRows)
    {
        const int height = Dymo640PrintJob.HeadDots;
        const int bytesPerColumn = height / 8;
        var body = packets.Skip(1).SelectMany(packet => packet.Skip(1)).SkipLast(2).ToArray();
        var width = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(13, 4));
        var pixels = new byte[width * height];
        var margin = (height - printableRows) / 2;
        var hasInk = false;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var value = body[21 + x * bytesPerColumn + (height - 1 - y) / 8];
            var black = (value & (0x80 >> (y % 8))) != 0;
            if (black && (y < margin || y >= height - margin))
                throw new IOException("Il raster contiene punti fuori dalla fascia stampabile.");
            pixels[y * width + x] = black ? (byte)0 : (byte)255;
            hasInk |= black;
        }
        if (!hasInk) throw new IOException("Il raster è vuoto.");
        return (width, pixels);
    }

    private static Result? ReadQr(int width, byte[] pixels) => new BarcodeReaderGeneric
    {
        Options = new DecodingOptions { PossibleFormats = [BarcodeFormat.QR_CODE], TryHarder = true }
    }.Decode(pixels, width, Dymo640PrintJob.HeadDots, RGBLuminanceSource.BitmapFormat.Gray8);

}
