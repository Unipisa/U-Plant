using System.Collections.Concurrent;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.OS;
using Java.Util;
using Application = Android.App.Application;

namespace UPlant.Mobile;

internal static class Dymo640Bluetooth
{
    private static readonly UUID ServiceId = UUID.FromString("be3dd650-2b3e-42f1-99c1-f0f749dd0678")!;
    private static readonly UUID RequestId = UUID.FromString("be3dd651-2b3e-42f1-99c1-f0f749dd0678")!;
    private static readonly UUID ReplyId = UUID.FromString("be3dd652-2b3e-42f1-99c1-f0f749dd0678")!;
    private static readonly UUID ClientConfigurationId = UUID.FromString("00002902-0000-1000-8000-00805f9b34fb")!;
    private static readonly SemaphoreSlim PrintGate = new(1, 1);

    public static async Task<string> PrintIndividualAsync(IndividualLabel label, Action<string> progress)
    {
        if (!await PrintGate.WaitAsync(0))
        {
            return "PrintInProgress";
        }
        try
        {
            var packets = Dymo640IndividualLabel.CreatePackets(label);
            return packets == null ? "PrintLabelUnavailable" : await SendAsync(packets, progress);
        }
        finally
        {
            PrintGate.Release();
        }
    }

    private static async Task<string> SendAsync(byte[][] packets, Action<string> progress)
    {
        var permission = OperatingSystem.IsAndroidVersionAtLeast(31)
            ? await Permissions.RequestAsync<Permissions.Bluetooth>()
            : await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        if (permission != PermissionStatus.Granted)
        {
            return "PrintPermissionDenied";
        }

        using var manager = Application.Context.GetSystemService(Android.Content.Context.BluetoothService) as BluetoothManager;
        var adapter = manager?.Adapter;
        if (adapter is null || !adapter.IsEnabled || adapter.BluetoothLeScanner is not { } scanner)
        {
            return "PrintBluetoothOff";
        }

        progress("PrintSearching");
        using var scan = new PrinterScan();
        using var filterBuilder = new ScanFilter.Builder();
        using var uuid = new ParcelUuid(ServiceId);
        using var filter = filterBuilder.SetServiceUuid(uuid)!.Build()!;
        using var settingsBuilder = new ScanSettings.Builder();
        using var settings = settingsBuilder.SetScanMode(Android.Bluetooth.LE.ScanMode.LowLatency)!.Build()!;
        scanner.StartScan([filter], settings, scan);
        try
        {
            var delay = Task.Delay(TimeSpan.FromSeconds(5));
            if (await Task.WhenAny(delay, scan.Failed.Task) == scan.Failed.Task)
            {
                return "PrintScanError";
            }
        }
        finally
        {
            scanner.StopScan(scan);
        }

        var devices = scan.Devices.Values.ToArray();
        if (devices.Length == 0)
        {
            return "PrintNotFound";
        }
        if (devices.Length > 1)
        {
            return "PrintMultiplePrinters";
        }

        progress("PrintConnecting");
        using var link = new PrinterLink();
        using var gatt = devices[0].ConnectGatt(Application.Context, false, link, BluetoothTransports.Le);
        if (gatt is null)
        {
            return "PrintConnectionError";
        }

        var sending = false;
        try
        {
            await link.WaitAsync(link.Connected.Task, TimeSpan.FromSeconds(12));
            await link.RunAsync(gatt.DiscoverServices);
            var service = gatt.GetService(ServiceId);
            var request = service?.GetCharacteristic(RequestId);
            var reply = service?.GetCharacteristic(ReplyId);
            var configuration = reply?.GetDescriptor(ClientConfigurationId);
            if (request is null || reply is null || configuration is null)
            {
                return "PrintConnectionError";
            }

            // Android can send a long write with response when an entire 640CB packet exceeds the negotiated MTU.
            await link.RunAsync(() => gatt.RequestMtu(517));
            await link.RunAsync(() => gatt.SetCharacteristicNotification(reply, true) &&
                WriteDescriptor(gatt, configuration, [0x01, 0x00]));
            await link.RunAsync(() => WriteCharacteristic(gatt, request, [0x1B, 0x41, 0x00]));
            await Task.WhenAny(link.InitialReply.Task, Task.Delay(2500));

            progress("PrintSending");
            for (var i = 0; i < packets.Length; i++)
            {
                var packet = packets[i];
                sending = true;
                if (i == packets.Length - 1)
                {
                    link.ExpectPrintReply();
                }
                await link.RunAsync(() => WriteCharacteristic(gatt, request, packet));
            }

            progress("PrintWaiting");
            var status = await link.WaitAsync(link.PrintReply.Task, TimeSpan.FromSeconds(20));
            return status switch
            {
                0 => "PrintComplete",
                3 => "PrintCompleteBatteryLow",
                6 => "PrintBatteryLow",
                7 => "PrintNoTape",
                8 => "PrintCoverOpen",
                9 => "PrintCutterJam",
                _ => "PrintRejected"
            };
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or Java.Lang.IllegalStateException or Java.Lang.SecurityException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return sending ? "PrintUnconfirmed" : "PrintConnectionError";
        }
        finally
        {
            gatt.Close();
        }
    }

    private static bool WriteCharacteristic(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return gatt.WriteCharacteristic(characteristic, value, (int)GattWriteType.Default) == 0;
        }

#pragma warning disable CS0618 // Android 12 and earlier require the mutable characteristic API.
        characteristic.WriteType = GattWriteType.Default;
        return characteristic.SetValue(value) && gatt.WriteCharacteristic(characteristic);
#pragma warning restore CS0618
    }

    private static bool WriteDescriptor(BluetoothGatt gatt, BluetoothGattDescriptor descriptor, byte[] value)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return gatt.WriteDescriptor(descriptor, value) == 0;
        }

#pragma warning disable CS0618
        return descriptor.SetValue(value) && gatt.WriteDescriptor(descriptor);
#pragma warning restore CS0618
    }

    private sealed class PrinterScan : ScanCallback
    {
        public readonly ConcurrentDictionary<string, BluetoothDevice> Devices = new();
        public readonly TaskCompletionSource<ScanFailure> Failed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void OnScanResult(ScanCallbackType callbackType, ScanResult? result)
        {
            if (result?.Device is { Address: { } address } device)
            {
                Devices.TryAdd(address, device);
            }
        }

        public override void OnScanFailed(ScanFailure errorCode) => Failed.TrySetResult(errorCode);
    }

    private sealed class PrinterLink : BluetoothGattCallback
    {
        public readonly TaskCompletionSource<bool> Connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<bool> InitialReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<byte> PrintReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource<GattStatus>? _operation;
        private volatile bool _expectPrintReply;

        public void ExpectPrintReply() => _expectPrintReply = true;

        public async Task<T> WaitAsync<T>(Task<T> reply, TimeSpan timeout)
        {
            await Task.WhenAny(reply, _disconnected.Task).WaitAsync(timeout);
            if (!reply.IsCompleted)
            {
                throw new IOException("The DYMO disconnected.");
            }
            return await reply;
        }

        public async Task RunAsync(Func<bool> start)
        {
            var operation = new TaskCompletionSource<GattStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _operation, operation);
            try
            {
                if (!start())
                {
                    throw new IOException("Android could not start the BLE operation.");
                }
                var status = await WaitAsync(operation.Task, TimeSpan.FromSeconds(8));
                if (status != GattStatus.Success)
                {
                    throw new IOException($"BLE operation failed with status {status}.");
                }
            }
            finally
            {
                Volatile.Write(ref _operation, null);
            }
        }

        public override void OnConnectionStateChange(BluetoothGatt? gatt, GattStatus status, ProfileState newState)
        {
            if (status == GattStatus.Success && newState == ProfileState.Connected)
            {
                Connected.TrySetResult(true);
            }
            else if (status != GattStatus.Success || newState == ProfileState.Disconnected)
            {
                _disconnected.TrySetResult(true);
            }
        }

        public override void OnServicesDiscovered(BluetoothGatt? gatt, GattStatus status) => Complete(status);
        public override void OnMtuChanged(BluetoothGatt? gatt, int mtu, GattStatus status) => Complete(status);
        public override void OnDescriptorWrite(BluetoothGatt? gatt, BluetoothGattDescriptor? descriptor, GattStatus status) => Complete(status);
        public override void OnCharacteristicWrite(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic, GattStatus status) => Complete(status);

        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value) =>
            HandleReply(characteristic, value);

        public override void OnCharacteristicChanged(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                HandleReply(characteristic, characteristic?.GetValue());
            }
        }

        private void Complete(GattStatus status) => Volatile.Read(ref _operation)?.TrySetResult(status);

        private void HandleReply(BluetoothGattCharacteristic? characteristic, byte[]? value)
        {
            if (characteristic?.Uuid?.Equals(ReplyId) != true || value is not { Length: >= 3 })
            {
                return;
            }
            if (!_expectPrintReply)
            {
                InitialReply.TrySetResult(true);
            }
            else if (value[2] is 0 or >= 2 and <= 9)
            {
                PrintReply.TrySetResult(value[2]);
            }
        }
    }
}
