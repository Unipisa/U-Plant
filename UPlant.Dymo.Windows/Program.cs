namespace UPlant.Dymo.Windows;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--verify", var verificationPortal, var verificationLaunch])
        {
            try { return WindowsLabel.Encode(LabelRequest.Parse(verificationLaunch, verificationPortal)).Length > 1 ? 0 : 1; }
            catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException) { return 2; }
        }

        using var guard = new Mutex(true, @"Local\UPlant.Dymo.Windows", out var acquired);
        if (!acquired) return 1;
        const string title = "UPlant · Stampa Bluetooth";
        var sent = false;
        try
        {
            if (args is not ["--portal", var portal, var launch])
                throw new FormatException("Apri la stampa dal portale UPlant dopo aver registrato il programma.");
            var label = LabelRequest.Parse(launch, portal);
            var packets = WindowsLabel.Encode(label);
            var devices = Task.Run(async () =>
            {
                await WindowsDymo640.CheckAdapterAsync();
                return await WindowsDymo640.ScanAsync();
            }).GetAwaiter().GetResult();
            if (devices.Length != 1)
                throw new IOException(devices.Length == 0 ? "Nessuna DYMO 640CB trovata via Bluetooth." :
                    "Sono state trovate più DYMO 640CB. Lascia accesa solo quella che vuoi usare.");
            var printer = devices[0];
            var confirmation = $"Stampare una copia da UPlant su {printer.Name} ({printer.Address:X12})?\n\n"
                + $"{label.Name}\n{label.Ipen}\n{label.Number}\n\nUsa il nastro da 24 mm.";
            if (MessageBox.Show(confirmation, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return 0;

            Task.Run(() => WindowsDymo640.PrintAsync(printer, packets, () => sent = true, _ => { }))
                .GetAwaiter().GetResult();
            MessageBox.Show("Stampa confermata dalla DYMO.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception ex)
        {
            var message = ex is TimeoutException ? "Tempo massimo di attesa Bluetooth superato." : ex.Message;
            if (sent) message += "\nControlla se è uscita l'etichetta prima di riprovare.";
            MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}
