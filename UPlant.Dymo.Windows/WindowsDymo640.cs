using System.Collections.Concurrent;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace UPlant.Dymo.Windows;

internal static class WindowsDymo640
{
    private static readonly Guid ServiceId = new("be3dd650-2b3e-42f1-99c1-f0f749dd0678");
    private static readonly Guid RequestId = new("be3dd651-2b3e-42f1-99c1-f0f749dd0678");
    private static readonly Guid ReplyId = new("be3dd652-2b3e-42f1-99c1-f0f749dd0678");
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(15);

    public static async Task CheckAdapterAsync()
    {
        var adapter = await BluetoothAdapter.GetDefaultAsync().AsTask().WaitAsync(OperationTimeout);
        if (adapter is null || !adapter.IsLowEnergySupported)
        {
            throw new IOException("Windows non rileva un adattatore Bluetooth LE.");
        }
    }

    public static async Task<Printer[]> ScanAsync()
    {
        var found = new ConcurrentDictionary<ulong, Printer>();
        var finished = new TaskCompletionSource<BluetoothError>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.AdvertisementFilter.Advertisement.ServiceUuids.Add(ServiceId);
        watcher.Received += (_, args) =>
        {
            var name = args.Advertisement.LocalName;
            if (string.IsNullOrWhiteSpace(name)) name = "DYMO 640CB";
            found.AddOrUpdate(args.BluetoothAddress, new Printer(args.BluetoothAddress, args.BluetoothAddressType, name),
                (_, existing) => name == "DYMO 640CB" ? existing : existing with { Name = name });
        };
        watcher.Stopped += (_, args) => finished.TrySetResult(args.Error);
        watcher.Start();
        try
        {
            if (await Task.WhenAny(Task.Delay(TimeSpan.FromSeconds(7)), finished.Task) == finished.Task)
            {
                throw new IOException($"Scansione Bluetooth interrotta da Windows ({await finished.Task}).");
            }
            return found.Values.OrderBy(printer => printer.Address).ToArray();
        }
        finally
        {
            watcher.Stop();
        }
    }

    public static async Task PrintAsync(Printer target, byte[][] packets, Action onSend, Action<string> progress, int copies = 1)
    {
        using var device = await BluetoothLEDevice.FromBluetoothAddressAsync(target.Address, target.AddressType)
            .AsTask().WaitAsync(OperationTimeout) ?? throw new IOException("Windows non riesce ad aprire la stampante Bluetooth.");
        var services = await device.GetGattServicesForUuidAsync(ServiceId, BluetoothCacheMode.Uncached)
            .AsTask().WaitAsync(OperationTimeout);
        RequireSuccess(services.Status, "Apertura servizio DYMO");
        using var service = services.Services.SingleOrDefault() ?? throw new IOException("Servizio DYMO assente.");
        var request = await GetCharacteristicAsync(service, RequestId);
        var reply = await GetCharacteristicAsync(service, ReplyId);
        progress($"Collegata via Bluetooth LE. MTU: {service.Session.MaxPduSize} byte.");

        var initial = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectingResult = 0;
        reply.ValueChanged += Received;
        try
        {
            var notify = await reply.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask().WaitAsync(OperationTimeout);
            RequireSuccess(notify, "Attivazione delle risposte DYMO");
            await WriteAsync(request, [0x1B, 0x41, 0x00], "Richiesta stato");
            await Task.WhenAny(initial.Task, Task.Delay(2500));

            for (var index = 0; index < packets.Length; index++)
            {
                if (index == packets.Length - 1) Volatile.Write(ref expectingResult, 1);
                onSend();
                await WriteAsync(request, packets[index], $"Invio blocco {index + 1}/{packets.Length}");
            }

            progress("Dati inviati. Attendo la conferma dalla stampante…");
            var status = await result.Task.WaitAsync(TimeSpan.FromSeconds(20 + 15 * (copies - 1)));
            if (status is not (0 or 3))
            {
                throw new IOException(status switch
                {
                    6 => "La batteria è troppo scarica per stampare.",
                    7 => "La stampante non rileva il nastro.",
                    8 => "Il coperchio della stampante è aperto.",
                    9 => "La taglierina è bloccata.",
                    _ => $"La stampante ha rifiutato il lavoro (stato {status})."
                });
            }
            progress(status == 3 ? "Stampa confermata. Batteria quasi scarica." : "Stampa confermata dalla DYMO.");
        }
        finally
        {
            reply.ValueChanged -= Received;
        }

        void Received(GattCharacteristic _, GattValueChangedEventArgs args)
        {
            if (args.CharacteristicValue.Length < 3) return;
            using var reader = DataReader.FromBuffer(args.CharacteristicValue);
            reader.ReadUInt16();
            var status = reader.ReadByte();
            if (Volatile.Read(ref expectingResult) == 0) initial.TrySetResult(true);
            else if (status is 0 or >= 2 and <= 9) result.TrySetResult(status);
        }
    }

    private static async Task<GattCharacteristic> GetCharacteristicAsync(GattDeviceService service, Guid id)
    {
        var result = await service.GetCharacteristicsForUuidAsync(id, BluetoothCacheMode.Uncached)
            .AsTask().WaitAsync(OperationTimeout);
        RequireSuccess(result.Status, "Ricerca della caratteristica DYMO");
        return result.Characteristics.SingleOrDefault() ?? throw new IOException($"Caratteristica DYMO assente ({id}).");
    }

    private static async Task WriteAsync(GattCharacteristic request, byte[] bytes, string operation)
    {
        using var writer = new DataWriter();
        writer.WriteBytes(bytes);
        var result = await request.WriteValueWithResultAsync(writer.DetachBuffer(), GattWriteOption.WriteWithResponse)
            .AsTask().WaitAsync(OperationTimeout);
        RequireSuccess(result.Status, $"{operation}, {bytes.Length} byte", result.ProtocolError);
    }

    private static void RequireSuccess(GattCommunicationStatus status, string operation, byte? protocolError = null)
    {
        if (status != GattCommunicationStatus.Success)
        {
            throw new IOException($"{operation}: {status}" + (protocolError is { } code ? $" (ATT 0x{code:X2})." : "."));
        }
    }

    internal sealed record Printer(ulong Address, BluetoothAddressType AddressType, string Name);
}
