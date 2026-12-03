using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using UPlant.Mobile;
using UPlant.Dymo.Windows;

return await Trial.RunAsync(args);

internal static class Trial
{
    public static async Task<int> RunAsync(string[] args)
    {
        var sent = false;
        try
        {
            if (args is ["--self-test"])
            {
                VerifyEncoding();
                return 0;
            }
            if (args.Length != 0 && args is not ["--scan"])
            {
                Console.Error.WriteLine("Uso: Dymo640BluetoothTrial [--scan | --self-test]");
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

            Console.Write("Con il cavo USB staccato e il nastro da 24 mm inserito, digita STAMPA per inviare una sola etichetta: ");
            if (!string.Equals(Console.ReadLine()?.Trim(), "STAMPA", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Prova annullata.");
                return 0;
            }

            var target = devices[0];
            await WindowsDymo640.PrintAsync(target, CreatePackets(), () => sent = true, Console.WriteLine);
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

}
