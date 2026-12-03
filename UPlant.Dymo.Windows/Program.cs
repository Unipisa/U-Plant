namespace UPlant.Dymo.Windows;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        using var guard = new Mutex(true, @"Local\UPlant.Dymo.Windows", out var acquired);
        if (!acquired) return 1;
        const string title = "UPlant · Stampa Bluetooth";
        var sent = false;
        try
        {
            if (args is not ["--portal", var portal, var launch])
                throw new FormatException("Apri la stampa dal portale UPlant dopo aver registrato il programma.");
            var label = Task.Run(() => LabelRequest.RedeemAsync(launch, portal)).GetAwaiter().GetResult();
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
            Task.Run(() => WindowsDymo640.PrintAsync(printer, packets, () => sent = true, _ => { }))
                .GetAwaiter().GetResult();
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
