using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

static class Setup
{
    const string Protocol = @"Software\Classes\uplant-dymo";
    const string Command = @"shell\open\command";
    const string Client = "UPlant.Dymo.Windows.exe";
    const string DefaultPortal = "https://uplant.sma.unipi.it/";
    const string Title = "UPlant | DYMO Bluetooth";

    static string Read(string key, string name)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(key))
            return k == null ? "" : k.GetValue(name) as string ?? "";
    }

    static string Portal(string input)
    {
        Uri uri;
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out uri) ||
            uri.Scheme != "https" || uri.UserInfo.Length != 0 || uri.Query.Length != 0 ||
            uri.Fragment.Length != 0 || input.IndexOfAny(new[]{'"', '\r', '\n'}) >= 0)
            throw new ArgumentException("Inserisci un indirizzo HTTPS valido, incluso il percorso del portale, senza parametri.");
        return uri.AbsoluteUri.TrimEnd('/') + "/";
    }

    static string Parse(string command, out string exe)
    {
        var match = Regex.Match(command, "^\u0022([^\u0022]+)\u0022 --portal \u0022([^\u0022]+)\u0022 \u0022%1\u0022$");
        exe = match.Groups[1].Value;
        if (!match.Success || !String.Equals(Path.GetFileName(exe), Client, StringComparison.OrdinalIgnoreCase)
            || !Path.IsPathRooted(exe))
            throw new InvalidOperationException("Il protocollo DYMO è associato a un comando non riconosciuto. Nessuna modifica eseguita.");
        return Portal(match.Groups[2].Value);
    }

    static string BuildCommand(string exe, string url)
    {
        return "\"" + exe + "\" --portal \"" + Portal(url) + "\" \"%1\"";
    }

    static string Extract(string root)
    {
        string folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("client.zip"))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            zip.ExtractToDirectory(folder);
        foreach (var file in new[]{Client, "UPlant.Dymo.Windows.dll", "coreclr.dll", "Register-UPlantDymo.ps1"})
            if (!File.Exists(Path.Combine(folder, file))) throw new IOException("Pacchetto incompleto. Manca " + file);
        return Path.Combine(folder, Client);
    }

    static void Register(string key, string old, string next)
    {
        if (Read(key + "\\" + Command, "") != old)
            throw new InvalidOperationException("La configurazione è cambiata. Riapri il programma.");
        using (var protocol = Registry.CurrentUser.CreateSubKey(key))
        {
            protocol.SetValue("", "URL:UPlant DYMO Bluetooth");
            protocol.SetValue("URL Protocol", "");
            if (old.Length > 0) protocol.SetValue("PreviousCommand", old);
            using (var command = protocol.CreateSubKey(Command)) command.SetValue("", next);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        try
        {
            if (args.Length == 1 && args[0] == "--self-test") return SelfTest();
            if (!Environment.Is64BitOperatingSystem) throw new PlatformNotSupportedException("Serve Windows a 64 bit.");
            string current = Read(Protocol + "\\" + Command, "");
            string previous = Read(Protocol, "PreviousCommand");
            string exe;
            bool update = current.Length > 0;
            string url = update ? Parse(current, out exe) : DefaultPortal;
            using (var form = new Form { Text = Title, ClientSize = new Size(540, 244),
                StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, Font = new Font("Segoe UI", 10), AutoScaleMode = AutoScaleMode.Dpi })
            {
                var heading = new Label { Text = update ? "Aggiorna il client DYMO" : "Installa il client DYMO",
                    Font = new Font("Segoe UI", 16, FontStyle.Bold), AutoSize = true, Left = 20, Top = 16 };
                var field = new TextBox { Left = 24, Top = 92, Width = 492, Text = url };
                var action = new Button { Text = update ? "Aggiorna" : "Installa", Left = 394, Top = 188, Width = 122, Height = 36 };
                var cancel = new Button { Text = "Annulla", Left = 278, Top = 188, Width = 108, Height = 36, DialogResult = DialogResult.Cancel };
                var restore = new Button { Text = "Ripristina versione precedente", Left = 24, Top = 188, Width = 236, Height = 36, Visible = previous.Length > 0 };
                var info = new Label { Text = "Solo per il tuo utente Windows. Il portale deve usare HTTPS.", Left = 22, Top = 130, Width = 500, Height = 46 };
                form.Controls.AddRange(new Control[]{heading, new Label{Text="Indirizzo del portale UPlant", AutoSize=true, Left=22, Top=65}, field, info, action, cancel, restore});
                form.AcceptButton = action;
                form.CancelButton = cancel;
                EventHandler apply = delegate(object sender, EventArgs e)
                {
                    try
                    {
                        string next, destination;
                        if (sender == restore)
                        {
                            string path;
                            destination = Parse(previous, out path);
                            if (!File.Exists(path)) throw new IOException("La copia precedente non è disponibile.");
                            if (MessageBox.Show(form, "Ripristinare la copia collegata a " + destination + "?", Title, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                            next = previous;
                        }
                        else
                        {
                            destination = Portal(field.Text);
                            form.UseWaitCursor = true;
                            info.Text = "Estrazione del client in corso…";
                            info.Refresh();
                            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UPlant", "Dymo");
                            next = BuildCommand(Extract(root), destination);
                        }
                        Register(Protocol, current, next);
                        form.UseWaitCursor = false;
                        MessageBox.Show(form, "Client DYMO configurato per " + destination + "\nOra puoi stampare dal portale.", Title);
                        form.Close();
                    }
                    catch (Exception ex) { form.UseWaitCursor = false; info.Text = "Operazione non completata."; MessageBox.Show(form, ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };
                action.Click += apply;
                restore.Click += apply;
                form.ShowDialog();
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length == 0) MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static int SelfTest()
    {
        string id = Guid.NewGuid().ToString("N");
        string key = @"Software\UPlantDymoTest-" + id;
        string folder = Path.Combine(Path.GetTempPath(), "DymoTest-" + id);
        try
        {
            string path;
            var first = BuildCommand(Extract(folder), DefaultPortal);
            if (Parse(first, out path) != DefaultPortal || !File.Exists(path)) return 2;
            Register(key, "", first);
            var second = BuildCommand(path, "https://localhost:7038/UPlant");
            Register(key, first, second);
            if (Read(key, "PreviousCommand") != first || Parse(Read(key + "\\" + Command, ""), out path) != "https://localhost:7038/UPlant/") return 3;
            Register(key, second, first);
            if (Read(key + "\\" + Command, "") != first) return 4;
            try { Portal("http://localhost/"); return 5; } catch (ArgumentException) { }
            return 0;
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(key, false);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
