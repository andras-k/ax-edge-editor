#if WINDOWS
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Security.Cryptography;

namespace AxEdgeEditor.Midi;

/// <summary>
/// Bluetooth LE MIDI spoken directly over GATT (MIDI service 03B80E5A-…, characteristic 7772E5DB-…),
/// the same way macOS/iOS do it. Used instead of Windows' own BLE MIDI driver, which on some builds
/// keeps the link "connected" without ever opening the MIDI session (the AX-Edge then shows no connection).
/// </summary>
public sealed class BleGattMidiTransport : IMidiTransport, IMidiNoteSource
{
    public static readonly Guid MidiService = Guid.Parse("03B80E5A-EDE8-4B33-A751-6CE34EC4C700");
    public static readonly Guid MidiCharacteristic = Guid.Parse("7772E5DB-3868-4112-A1A9-F2669D106BF3");

    /// <summary>Result of the shared-mode service open (diagnostics).</summary>
    public static string? LastOpenStatus { get; private set; }

    /// <summary>Characteristic/link details of the last connection (diagnostics).</summary>
    public static string? Diagnostics { get; private set; }

    /// <summary>
    /// Pairs the device from the app with encryption ("Just Works"), which the AX-Edge requires before it
    /// exchanges MIDI data. Returns the pairing status text.
    /// </summary>
    public static async Task<string> PairAsync(ulong address)
    {
        using var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                           ?? throw new IOException("Bluetooth device not found.");
        var info = device.DeviceInformation;
        if (info.Pairing.IsPaired) return "AlreadyPaired";
        var custom = info.Pairing.Custom;
        custom.PairingRequested += (_, e) => e.Accept();
        var result = await custom.PairAsync(DevicePairingKinds.ConfirmOnly, DevicePairingProtectionLevel.Encryption);
        return result.Status.ToString();
    }

    private readonly BluetoothLEDevice _device;
    private readonly GattSession? _session;
    private readonly GattCharacteristic _characteristic;
    private readonly BleMidiCodec.Decoder _decoder = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly int _maxPacket;
    private readonly GattWriteOption _writeOption;

    public string Name { get; }
    public event Action<byte[]>? SysExReceived;

    /// <summary>Status bytes of non-SysEx messages that arrived (notes, active sensing…) – for diagnostics.</summary>
    public event Action<byte>? OtherMessage;
    public event Action<MidiChannelMessage>? ChannelMessage;

    private BleGattMidiTransport(BluetoothLEDevice device, GattSession? session, GattCharacteristic characteristic, string name)
    {
        _device = device;
        _session = session;
        _characteristic = characteristic;
        Name = name;
        // ATT payload = MTU - 3; Windows reports the negotiated MTU as MaxPduSize (23 when not negotiated)
        _maxPacket = Math.Max((session?.MaxPduSize ?? 23) - 3, 20);
        _writeOption = characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse)
            ? GattWriteOption.WriteWithoutResponse
            : GattWriteOption.WriteWithResponse;

        ConnectionChanged += s => Log.Info("BLE", $"link: {s}");
        _device.ConnectionStatusChanged += (d, _) => ConnectionChanged?.Invoke(d.ConnectionStatus.ToString());
        if (_session is not null)
        {
            _session.SessionStatusChanged += (_, e) => ConnectionChanged?.Invoke($"session {e.Status} ({e.Error})");
            _session.MaxPduSizeChanged += (s, _) => ConnectionChanged?.Invoke($"mtu {s.MaxPduSize}");
        }
        _decoder.SysEx += m => Log.Info("BLE", $"<- {Log.Hex(m)}");
        _decoder.SysEx += m => SysExReceived?.Invoke(m);
        _decoder.OtherMessage += s => OtherMessage?.Invoke(s);
        _decoder.ChannelMessage += m => ChannelMessage?.Invoke(m);
        _characteristic.ValueChanged += (_, e) =>
        {
            CryptographicBuffer.CopyToByteArray(e.CharacteristicValue, out var bytes);
            if (bytes is not { Length: > 0 }) return;
            RawPacket?.Invoke(bytes);
            lock (_decoder) _decoder.Feed(bytes);
        };
    }

    /// <summary>Every BLE packet as received (diagnostics).</summary>
    public event Action<byte[]>? RawPacket;

    /// <summary>Link / GATT session changes (diagnostics).</summary>
    public event Action<string>? ConnectionChanged;

    /// <summary>Duration of each BLE packet write in ms (diagnostics).</summary>
    public event Action<long>? WriteTimed;

    /// <summary>Use Write-with-response even when the device allows Write-without-response.</summary>
    public bool ForceWriteWithResponse { get; set; }

    private int _disposed;

    /// <summary>Paired Bluetooth LE devices whose name looks like an AX-Edge (or any name containing <paramref name="nameFilter"/>).</summary>
    public static async Task<IReadOnlyList<(string Id, string Name)>> FindPairedAsync(string nameFilter = "AX-Edge")
    {
        var found = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true));
        return found
            .Where(d => d.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
            .Select(d => (d.Id, d.Name))
            .ToList();
    }

    /// <summary>Bluetooth addresses of AX-Edge devices paired in Windows (one per device, whatever the adapter).</summary>
    public static async Task<IReadOnlyList<(ulong Address, string Name)>> FindPairedAddressesAsync(string nameFilter = "AX-Edge")
    {
        var result = new Dictionary<ulong, string>();
        foreach (var (id, name) in await FindPairedAsync(nameFilter))
        {
            try
            {
                using var d = await BluetoothLEDevice.FromIdAsync(id);
                if (d is not null) result.TryAdd(d.BluetoothAddress, name);
            }
            catch (Exception)
            {
                // entry of an inactive adapter
            }
        }
        return result.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    /// <summary>
    /// Scans BLE advertisements for devices offering the MIDI service or named like <paramref name="nameFilter"/>.
    /// Works for devices that are NOT paired in Windows (pairing hands the MIDI service to Windows' own driver).
    /// </summary>
    public static async Task<IReadOnlyList<(ulong Address, string Name)>> ScanAsync(TimeSpan duration, string nameFilter = "AX-Edge")
    {
        var found = new Dictionary<ulong, string>();
        var watcher = new Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher
        {
            ScanningMode = Windows.Devices.Bluetooth.Advertisement.BluetoothLEScanningMode.Active,
        };
        watcher.Received += (_, e) =>
        {
            var name = e.Advertisement.LocalName ?? "";
            var isMidi = e.Advertisement.ServiceUuids.Contains(MidiService);
            if (!isMidi && !name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase)) return;
            lock (found)
                if (!found.TryGetValue(e.BluetoothAddress, out var known) || known.Length == 0)
                    found[e.BluetoothAddress] = name;
        };
        watcher.Start();
        await Task.Delay(duration);
        watcher.Stop();
        lock (found)
            return found.Select(kv => (kv.Key, kv.Value.Length > 0 ? kv.Value : "BLE MIDI")).ToList();
    }

    public static async Task<BleGattMidiTransport> OpenByAddressAsync(ulong address, string name)
    {
        var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                     ?? throw new IOException($"Bluetooth device \"{name}\" not found (is it on and in range?).");
        return await OpenDeviceAsync(device, name);
    }

    public static async Task<BleGattMidiTransport> OpenAsync(string deviceId, string name)
    {
        var device = await BluetoothLEDevice.FromIdAsync(deviceId)
                     ?? throw new IOException($"Could not open Bluetooth device \"{name}\" (is it paired and on?).");
        return await OpenDeviceAsync(device, name);
    }

    /// <summary>
    /// What macOS/iOS do: connect, keep the link, pair ON THAT SAME CONNECTION (encryption the AX-Edge requires),
    /// then subscribe to MIDI right away. The AX-Edge only starts its MIDI session on the connection where pairing
    /// happened; if Windows pairs and then drops the idle link, a later reconnect is encrypted but stays "offline".
    /// The device must not be paired in Windows beforehand.
    /// </summary>
    public static async Task<BleGattMidiTransport> OpenWithPairingAsync(ulong address, string name, Action<string>? log = null, bool rePair = true,
        Action<ConnectStep>? step = null)
    {
        var userLog = log;
        log = s => { userLog?.Invoke(s); Log.Info("BLE", s); };
        var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                     ?? throw new IOException($"Bluetooth device \"{name}\" not found (is it on and in range?).");

        // A connection that re-uses an old bond is encrypted, but the AX-Edge never starts MIDI on it.
        // So drop any existing Windows pairing and pair again on the new connection.
        if (rePair && device.DeviceInformation.Pairing.IsPaired)
        {
            step?.Invoke(ConnectStep.RemovingOldPairing);
            var unpair = await device.DeviceInformation.Pairing.UnpairAsync();
            log?.Invoke($"removed old pairing: {unpair.Status}");
            device.Dispose();
            await Task.Delay(1500);
            device = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                     ?? throw new IOException($"Bluetooth device \"{name}\" not found (is it on and in range?).");
        }
        step?.Invoke(ConnectStep.Connecting);
        var session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId);
        session.MaintainConnection = true; // keep the link so Windows can't drop it after pairing

        // first GATT request brings the link up
        var services = await device.GetGattServicesForUuidAsync(MidiService, BluetoothCacheMode.Uncached);
        log?.Invoke($"link up: {device.ConnectionStatus}, services {services.Status}");

        var pairing = device.DeviceInformation.Pairing;
        if (!pairing.IsPaired)
        {
            step?.Invoke(ConnectStep.Pairing);
            pairing.Custom.PairingRequested += (_, e) => e.Accept();
            var result = await pairing.Custom.PairAsync(DevicePairingKinds.ConfirmOnly, DevicePairingProtectionLevel.Encryption);
            log?.Invoke($"pairing on the open link: {result.Status}, link {device.ConnectionStatus}");
            if (result.Status is not (DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired))
                throw new IOException($"Pairing with \"{name}\" failed ({result.Status}).");
        }
        else
        {
            log?.Invoke("already paired in Windows – reusing the bond");
        }

        // Pairing makes Windows (re)install the device nodes of the GATT services; GATT objects obtained before
        // that go stale (writes hang inside Windows and never reach the air). Keep the link via the first session,
        // wait for the install to settle, then fetch everything again on a fresh device object.
        step?.Invoke(ConnectStep.OpeningMidi);
        await Task.Delay(2500);
        var fresh = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                    ?? throw new IOException($"\"{name}\" not found after pairing.");
        log?.Invoke($"re-opened after pairing: link {fresh.ConnectionStatus}");
        var transport = await OpenDeviceAsync(fresh, name);
        Log.Info("BLE", $"connected to {name} {address:X12}: {Diagnostics}");
        transport._keepAlive = (device, session);
        return transport;
    }

    /// <summary>Objects from before pairing that hold the link open; disposed with the transport.</summary>
    private (BluetoothLEDevice Device, GattSession Session)? _keepAlive;

    private static async Task<BleGattMidiTransport> OpenDeviceAsync(BluetoothLEDevice device, string name, GattSession? session = null)
    {
        if (session is null)
        {
            try
            {
                session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId);
                session.MaintainConnection = true;
            }
            catch (Exception)
            {
                // optional – only used for the MTU and to keep the link up
            }
        }

        var services = await device.GetGattServicesForUuidAsync(MidiService, BluetoothCacheMode.Uncached);
        if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
            throw new IOException($"\"{name}\" does not offer the Bluetooth MIDI service (status {services.Status}). Is the unit on and not connected to another device?");

        var service = services.Services[0];
        try
        {
            // When Windows has its own BLE MIDI driver on the paired device, ask for shared access explicitly.
            await service.RequestAccessAsync();
            // Shared only: Windows' own BLE MIDI driver may hold the session; taking the service exclusively
            // knocks it off and the AX-Edge then shows Bluetooth as disconnected.
            var open = await service.OpenAsync(GattSharingMode.SharedReadAndWrite);
            LastOpenStatus = $"shared {open}";
        }
        catch (Exception ex)
        {
            LastOpenStatus = ex.Message;
        }

        var chars = await service.GetCharacteristicsForUuidAsync(MidiCharacteristic, BluetoothCacheMode.Uncached);
        if (chars.Status == GattCommunicationStatus.AccessDenied)
            throw new IOException($"Windows holds the MIDI service of \"{name}\" for its own driver (the device is paired in Windows). " +
                                  "Remove the AX-Edge in Settings → Bluetooth & devices and connect again – the editor finds it by itself.");
        if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0)
            throw new IOException($"The MIDI characteristic on \"{name}\" is not available (status {chars.Status}).");
        var characteristic = chars.Characteristics[0];

        var transport = new BleGattMidiTransport(device, session, characteristic, name);
        var notify = await characteristic.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(
            GattClientCharacteristicConfigurationDescriptorValue.Notify);
        if (notify.Status != GattCommunicationStatus.Success)
        {
            transport.Dispose();
            throw new IOException($"Subscribing to MIDI notifications on \"{name}\" failed (status {notify.Status}).");
        }
        try
        {
            var cccd = await characteristic.ReadClientCharacteristicConfigurationDescriptorAsync();
            Diagnostics = $"props={characteristic.CharacteristicProperties}, cccd={cccd.ClientCharacteristicConfigurationDescriptor} ({cccd.Status}), " +
                          $"link={device.ConnectionStatus}, mtu={session?.MaxPduSize}, protection={characteristic.ProtectionLevel}";
        }
        catch (Exception ex)
        {
            Diagnostics = ex.Message;
        }

        // BLE-MIDI spec: the central reads the characteristic once after connecting (empty reply);
        // some peripherals only start the MIDI session after that.
        try
        {
            var read = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached);
            var readHex = "";
            if (read.Value is { Length: > 0 } v)
            {
                CryptographicBuffer.CopyToByteArray(v, out var rb);
                readHex = Convert.ToHexString(rb);
            }
            Diagnostics += $", read={read.Status}{(read.ProtocolError is { } pe ? $" att=0x{pe:X2}" : "")} [{readHex}]";
            // Never write CCCD = None here: the subscription is shared with Windows' driver,
            // and switching notifications off makes the AX-Edge drop its MIDI session.
        }
        catch (Exception ex)
        {
            Diagnostics += $", read failed: {ex.Message}";
        }
        return transport;
    }

    /// <summary>
    /// Synchronous send for <see cref="AxEdgeReader"/>. The WinRT GATT calls run on a thread-pool thread:
    /// started on the caller's thread they only went out once that thread stopped blocking (replies came ~20 s late).
    /// </summary>
    public void SendSysEx(byte[] message) => Task.Run(() => SendSysExAsync(message)).GetAwaiter().GetResult();

    private int _pendingWrites;
    private long _sentMessages;

    /// <summary>Write-Without-Response operations Windows has not reported as finished yet.</summary>
    public int PendingWrites => Volatile.Read(ref _pendingWrites);

    public async Task SendSysExAsync(byte[] message)
    {
        var stamp = (ushort)(Environment.TickCount64 & 0x1FFF);
        var packets = BleMidiCodec.EncodeSysEx(message, _maxPacket, stamp);
        var n = Interlocked.Increment(ref _sentMessages);
        Log.Info("BLE", $"-> #{n} {Log.Hex(message)} in {packets.Count} packet(s), pending before {PendingWrites}");
        await _writeLock.WaitAsync();
        try
        {
            foreach (var p in packets)
            {
                var option = ForceWriteWithResponse ? GattWriteOption.WriteWithResponse : _writeOption;
                var started = Environment.TickCount64;
                var write = _characteristic.WriteValueWithResultAsync(CryptographicBuffer.CreateFromByteArray(p), option).AsTask();
                if (option == GattWriteOption.WriteWithoutResponse)
                {
                    // Windows sends Write-Without-Response packets right away but on some setups never completes
                    // the operation (seen on the AX-Edge after pairing). Don't wait for it: give it a moment, move on.
                    Interlocked.Increment(ref _pendingWrites);
                    var msgNo = n;
                    _ = write.ContinueWith(t =>
                    {
                        Interlocked.Decrement(ref _pendingWrites);
                        if (t.IsFaulted) Log.Error("BLE", $"write #{msgNo} faulted", t.Exception?.GetBaseException());
                        else if (t.Result.Status != GattCommunicationStatus.Success)
                            Log.Warn("BLE", $"write #{msgNo} finished with {t.Result.Status} att={t.Result.ProtocolError}");
                        else
                            Log.Info("BLE", $"write #{msgNo} completed after {Environment.TickCount64 - started} ms");
                    }, TaskScheduler.Default);
                    await Task.WhenAny(write, Task.Delay(15));
                    WriteTimed?.Invoke(Environment.TickCount64 - started);
                    if (PendingWrites > 0 && PendingWrites % 25 == 0)
                        Log.Warn("BLE", $"{PendingWrites} writes still pending in Windows");
                    continue;
                }
                if (await Task.WhenAny(write, Task.Delay(15000)) != write)
                    throw new IOException("A Bluetooth write did not finish within 15 s (the connection probably dropped).");
                var result = await write;
                WriteTimed?.Invoke(Environment.TickCount64 - started);
                if (result.Status != GattCommunicationStatus.Success)
                    throw new IOException(result.ProtocolError is { } pe
                        ? $"Bluetooth write failed (ATT error 0x{pe:X2}{(pe is 0x05 or 0x0F ? " – the device requires an encrypted/paired connection" : "")})."
                        : $"Bluetooth write failed (status {result.Status}).");
            }
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try
        {
            // Deliberately NOT unsubscribing (CCCD = None): that would end the AX-Edge's MIDI session
            // for every client, Windows' own driver included.
            _characteristic.Service.Dispose();
        }
        catch (Exception)
        {
            // already disconnected
        }
        _session?.Dispose();
        _device.Dispose();
        if (_keepAlive is { } k)
        {
            k.Session.Dispose();
            k.Device.Dispose();
        }
        _writeLock.Dispose();
    }
}
#endif
