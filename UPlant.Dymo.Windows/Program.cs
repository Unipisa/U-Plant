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
            if (devices.Length == 0)
                throw new IOException("Nessuna DYMO 640CB trovata via Bluetooth.");
            if (devices.Length > 1 && !label.AllowPrinterSelection)
                throw new IOException("Sono state trovate più DYMO 640CB. Lascia accesa solo quella che vuoi usare.");
            var printer = devices.Length == 1 ? devices[0] : SelectPrinter(devices, title);
            if (printer == null) return 0;
            Task.Run(() => WindowsDymo640.PrintAsync(printer, packets, () => sent = true, _ => { }, label.Copies))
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

    private static WindowsDymo640.Printer? SelectPrinter(WindowsDymo640.Printer[] devices, string title)
    {
        using var dialog = new Form
        {
            Text = title, ClientSize = new Size(420, 116), StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false
        };
        var picker = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Stampante DYMO",
            Location = new Point(12, 30), Width = 396
        };
        foreach (var device in devices)
            picker.Items.Add($"{device.Name} ({device.Address:X12})");
        var print = new Button { Text = "Stampa", Enabled = false, DialogResult = DialogResult.OK,
            Location = new Point(244, 76), Width = 80 };
        var cancel = new Button { Text = "Annulla", DialogResult = DialogResult.Cancel,
            Location = new Point(328, 76), Width = 80 };
        picker.SelectedIndexChanged += (_, _) => print.Enabled = picker.SelectedIndex >= 0;
        dialog.Controls.Add(new Label { Text = "Scegli la stampante Bluetooth", Location = new Point(12, 8), AutoSize = true });
        dialog.Controls.AddRange([picker, print, cancel]);
        dialog.AcceptButton = print;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog() == DialogResult.OK ? devices[picker.SelectedIndex] : null;
    }
}
