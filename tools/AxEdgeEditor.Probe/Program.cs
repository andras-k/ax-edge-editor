using System.Text;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Protocol;
using AxEdgeEditor.Midi;

// AX-Edge read-only probe. Never writes to the instrument: every outgoing message passes
// through ReadOnlyTransport, which only allows Identity Request and RQ1 (data request).

Console.OutputEncoding = Encoding.UTF8;

var argList = args.ToList();
string? Option(string name)
{
    var i = argList.IndexOf(name);
    if (i < 0 || i + 1 >= argList.Count) return null;
    var value = argList[i + 1];
    argList.RemoveRange(i, 2);
    return value;
}

var inName = Option("--in");
var outName = Option("--out");
var devId = Option("--dev");
var outFile = Option("--file");
var outDir = Option("--dir");
var programRange = Option("--programs");
var toneRange = Option("--tones");
var noSystem = argList.Remove("--no-system");
var command = argList.FirstOrDefault() ?? "help";
var rest = argList.Skip(1).ToArray();

if (command is "help" or "-h" or "--help")
{
    Console.WriteLine("""
        AX-Edge probe (READ-ONLY)

          ports                         list MIDI ports (USB / WinMM)
          devices                       list MIDI devices incl. Bluetooth LE MIDI
          identity                      Identity Request -> model/firmware
          current                       name of the currently selected program (Temporary Program) + Setup
          programs [from] [to]          user program names (default 1-320)
          tones [from] [to]             user tone names + category (default 1-256)
          read <address> <size>         raw RQ1, e.g.  read "10 00 00 00" 37   (hex)
          dump [--file out.syx.txt]     read all user program commons into a hex text file
          watch [--once]                poll the edit buffer (arpeggio, vocoder, carrier) and the system area,
                                        print every changed byte decoded by the editor's model
          notes [--wait 30]             print the notes / controllers the unit sends while you play
          check [program] [tone]        read every block of one program + one tone, report each block
          backup [--dir folder] [--programs 1-320] [--tones 1-256] [--no-system]
                                        full backup: .syx per program/tone + manifest.json

        Options: --device <name>  pick a device from 'devices'   --bt  prefer the Bluetooth connection
                 --in <port>  --out <port>  (explicit USB/WinMM ports)
                 --dev <hex>   device ID (default 10 = 17 on the unit)
        """);
    return 0;
}

if (command == "ports")
{
    Console.WriteLine("Inputs:");
    foreach (var n in DryWetMidiTransport.InputNames()) Console.WriteLine($"  {n}");
    Console.WriteLine("Outputs:");
    foreach (var n in DryWetMidiTransport.OutputNames()) Console.WriteLine($"  {n}");
    return 0;
}

if (command == "gatt")
{
    // Dump every GATT service/characteristic straight from the device (uncached) and hold the link 20 s.
    var adapter = await Windows.Devices.Bluetooth.BluetoothAdapter.GetDefaultAsync();
    Console.WriteLine($"default adapter: {adapter?.BluetoothAddress:X12} LE={adapter?.IsLowEnergySupported}");
    var found = await BleGattMidiTransport.ScanAsync(TimeSpan.FromSeconds(5));
    if (found.Count == 0) { Console.WriteLine("AX-Edge not advertising."); return 2; }
    using var dev = await Windows.Devices.Bluetooth.BluetoothLEDevice.FromBluetoothAddressAsync(found[0].Address);
    var t = System.Diagnostics.Stopwatch.StartNew();
    dev.ConnectionStatusChanged += (d, _) => Console.WriteLine($"  [{t.ElapsedMilliseconds,5} ms] link {d.ConnectionStatus}");
    Console.WriteLine($"device {dev.Name} paired={dev.DeviceInformation.Pairing.IsPaired} protection={dev.DeviceInformation.Pairing.ProtectionLevel} status={dev.ConnectionStatus}");
    using var session = await Windows.Devices.Bluetooth.GenericAttributeProfile.GattSession.FromDeviceIdAsync(dev.BluetoothDeviceId);
    session.MaintainConnection = true;
    session.SessionStatusChanged += (_, e) => Console.WriteLine($"  [{t.ElapsedMilliseconds,5} ms] session {e.Status} {e.Error}");
    var svcs = await dev.GetGattServicesAsync(Windows.Devices.Bluetooth.BluetoothCacheMode.Uncached);
    Console.WriteLine($"services ({svcs.Status}, {t.ElapsedMilliseconds} ms):");
    foreach (var s in svcs.Services)
    {
        var cs = await s.GetCharacteristicsAsync(Windows.Devices.Bluetooth.BluetoothCacheMode.Uncached);
        Console.WriteLine($"  {s.Uuid}  ({cs.Status})");
        foreach (var c in cs.Characteristics) Console.WriteLine($"      {c.Uuid}  {c.CharacteristicProperties}");
    }
    Console.WriteLine($"session={session.SessionStatus} mtu={session.MaxPduSize} link={dev.ConnectionStatus}; holding 20 s – watch the AX-Edge display");
    await Task.Delay(20000);
    return 0;
}

if (command == "preset-tones")
{
    // preset-tones [from] [to] [--file <json>] – preset names via the Temporary Program (part 1); nothing is stored
    var file = Option("--file") ?? "preset-tones.json";
    var a2 = argList.Skip(1).ToArray();
    var from = a2.Length > 0 ? int.Parse(a2[0]) : 1;
    var to = a2.Length > 1 ? int.Parse(a2[1]) : AxEdgeSession.PresetToneCount;
    var all = await MidiDevices.FindAllAsync();
    var dev = all.FirstOrDefault(d => d.LooksLikeAxEdge && d.Kind == MidiConnectionKind.Usb)
              ?? all.FirstOrDefault(d => d.LooksLikeAxEdge);
    if (dev is null) { Console.Error.WriteLine("AX-Edge not found (USB or Bluetooth)."); return 2; }
    Console.WriteLine($"device: {dev.Name} ({dev.Kind})");
    using var presetSession = new AxEdgeSession(await Task.Run(() => dev.OpenAsync()), writesEnabled: true);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var tones = await Task.Run(() => presetSession.ReadPresetTones(from, to,
        new Progress<BackupProgress>(p => { if (p.Done % 50 == 0 || p.Done <= 10) Console.WriteLine($"  {p.Done}/{p.Total} {p.Item}"); })));
    Console.WriteLine($"{tones.Count} presets in {sw.Elapsed.TotalSeconds:0.0} s");
    foreach (var t in tones.Take(12)) Console.WriteLine($"  P{t.Number:0000} {t.Name} (cat {t.Category})");
    File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(
        tones.Select(t => new { n = t.Number, name = t.Name, cat = t.Category }),
        new System.Text.Json.JsonSerializerOptions { WriteIndented = false }));
    Console.WriteLine($"saved {Path.GetFullPath(file)}");
    return 0;
}

if (command == "rename-program")
{
    // rename-program <n> <new name> [--dry-run]   – the FIRST write test: only the 16 name bytes
    var dry = argList.Remove("--dry-run");
    var args2 = argList.Skip(1).ToArray();
    if (args2.Length < 1 || !int.TryParse(args2[0], out var num) || num is < 1 or > 320)
    {
        Console.Error.WriteLine("usage: rename-program <1-320> <new name> [--dry-run]");
        return 1;
    }
    var newName = args2.Length > 1 ? string.Join(' ', args2.Skip(1)) : "";
    var t0 = System.Diagnostics.Stopwatch.StartNew();
    void Log(string s) => Console.WriteLine($"  [{t0.ElapsedMilliseconds,5} ms] {s}");

    // USB if present, otherwise Bluetooth (pairs on the open link)
    var all = await MidiDevices.FindAllAsync();
    var dev = all.FirstOrDefault(d => d.LooksLikeAxEdge && d.Kind == MidiConnectionKind.Usb)
              ?? all.FirstOrDefault(d => d.LooksLikeAxEdge);
    if (dev is null) { Console.Error.WriteLine("AX-Edge not found (USB or Bluetooth)."); return 2; }
    Log($"device: {dev.Name} ({dev.Kind})");
    var renameTransport = await Task.Run(() => dev.OpenAsync());

    using var session = new AxEdgeSession(renameTransport, writesEnabled: !dry);
    var before = await Task.Run(() => session.ReadProgram(num));
    Log($"P{num:000} now: '{before.Name}'");

    // safety copy of the whole slot before touching it
    Directory.CreateDirectory("backups");
    var safety = Path.Combine("backups", $"before-rename-P{num:000}-{DateTime.Now:yyyyMMdd-HHmmss}.syx");
    SysExFile.Write(safety, before.ToMessages(AxEdgeMap.UserProgram(num)));
    Log($"saved slot copy: {Path.GetFullPath(safety)}");

    if (dry || newName.Length == 0)
    {
        Log("dry run – nothing written");
        return 0;
    }
    await Task.Run(() => session.RenameProgram(num, newName));
    Log($"wrote name '{newName}'");
    await Task.Delay(500);
    var after = await Task.Run(() => session.ReadProgram(num));
    Log($"P{num:000} read back: '{after.Name}'");

    // only the name may differ
    var changed = before.Blocks.Sum(b =>
    {
        var a = after.Block(b.Def.Name).Data;
        return Enumerable.Range(0, a.Length).Count(i => a[i] != b.Data[i]);
    });
    Log($"bytes changed in the whole program: {changed} (name is 16 bytes)");
    return 0;
}

if (command == "pairconnect")
{
    // Pair on the open link and use it immediately (the AX-Edge must NOT be paired in Windows before).
    var found = await BleGattMidiTransport.ScanAsync(TimeSpan.FromSeconds(5));
    if (found.Count == 0) { Console.WriteLine("AX-Edge not advertising."); return 2; }
    var t0 = System.Diagnostics.Stopwatch.StartNew();
    void Log(string s) => Console.WriteLine($"  [{t0.ElapsedMilliseconds,5} ms] {s}");
    using var ble = await BleGattMidiTransport.OpenWithPairingAsync(found[0].Address, found[0].Name, Log);
    Log($"MIDI ready: {BleGattMidiTransport.Diagnostics}");
    var rawCount = 0;
    ble.RawPacket += p =>
    {
        // notes are noise here; show only packets that carry SysEx (F0/F7)
        Interlocked.Increment(ref rawCount);
        if (Array.IndexOf(p, (byte)0xF0) >= 0 || Array.IndexOf(p, (byte)0xF7) >= 0) Log($"<- BLE {Convert.ToHexString(p)}");
    };
    ble.ConnectionChanged += s => Log($"link: {s}");
    var writes = 0;
    ble.WriteTimed += ms => { if (Interlocked.Increment(ref writes) <= 6 || ms > 200) Log($"write took {ms} ms"); };

    var sysexIn = 0;
    ble.SysExReceived += m => { Interlocked.Increment(ref sysexIn); Log($"<- SysEx {Convert.ToHexString(m)}"); };
    if (argList.Contains("--spam"))
    {
        var idReq = RolandSysEx.BuildIdentityRequest();
        var rq = RolandSysEx.BuildRq1(AxEdgeMap.Setup, AxEdgeMap.SetupSize);
        for (var k = 0; k < 10; k++)
        {
            await ble.SendSysExAsync(k % 2 == 0 ? idReq : rq);
            Log(k % 2 == 0 ? "-> identity" : "-> RQ1 setup");
            await Task.Delay(1000);
        }
        Log($"sysex replies {sysexIn}");
        return 0;
    }

    using var r = new AxEdgeReader(ble) { Timeout = TimeSpan.FromSeconds(20) };
    try
    {
        // like the app: blocking reads run on a thread-pool thread, never on the thread that set up WinRT
        var id = await Task.Run(() => r.RequestIdentity());
        Log(id is null ? "Identity: no reply" : $"Identity: {id}");
        Log($"Temporary program: '{await Task.Run(() => r.ReadTemporaryProgramName())}'");
        var sw2 = System.Diagnostics.Stopwatch.StartNew();
        var blocks = await Task.Run(() => r.ReadBlocks(AxEdgeMap.UserProgram(1), AxEdgeLayout.Program));
        Log($"P001 all {blocks.Count} blocks: '{AxEdgeMap.DecodeName(blocks[0].Data)}' in {sw2.ElapsedMilliseconds} ms");
    }
    catch (Exception ex) when (ex is TimeoutException or IOException)
    {
        Log($"!! {ex.Message}"); // keep running so the link stays up and the display can be checked
    }
    var hold = int.TryParse(Option("--wait"), out var hw) ? hw : 10;
    Log($"holding the link {hold} s – watch the AX-Edge display");
    await Task.Delay(hold * 1000);
    Log($"raw packets {rawCount}");
    return 0;
}

if (command == "unpair")
{
    var pairedDevs = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(
        Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true));
    foreach (var d in pairedDevs.Where(d => d.Name.Contains("AX-Edge", StringComparison.OrdinalIgnoreCase)))
    {
        var r = await d.Pairing.UnpairAsync();
        Console.WriteLine($"unpair {d.Id}: {r.Status}");
    }
    return 0;
}

if (command == "pair")
{
    var found = await BleGattMidiTransport.ScanAsync(TimeSpan.FromSeconds(5));
    if (found.Count == 0) { Console.WriteLine("AX-Edge not advertising."); return 2; }
    Console.WriteLine($"pairing {found[0].Name} {found[0].Address:X12} ...");
    Console.WriteLine($"result: {await BleGattMidiTransport.PairAsync(found[0].Address)}");
    return 0;
}

if (command == "scan")
{
    // every BLE advertisement for N seconds: is the AX-Edge advertising at all?
    var secs = int.TryParse(Option("--wait"), out var sc) ? sc : 10;
    var seen = new Dictionary<ulong, (string Name, bool Midi, short Rssi)>();
    var watcher = new Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher
    {
        ScanningMode = Windows.Devices.Bluetooth.Advertisement.BluetoothLEScanningMode.Active,
    };
    watcher.Received += (_, e) =>
    {
        lock (seen)
        {
            var name = e.Advertisement.LocalName;
            var midi = e.Advertisement.ServiceUuids.Contains(BleGattMidiTransport.MidiService);
            if (seen.TryGetValue(e.BluetoothAddress, out var old))
                seen[e.BluetoothAddress] = (old.Name.Length > 0 ? old.Name : name, old.Midi || midi, e.RawSignalStrengthInDBm);
            else
                seen[e.BluetoothAddress] = (name, midi, e.RawSignalStrengthInDBm);
        }
    };
    watcher.Stopped += (_, e) => Console.WriteLine($"watcher stopped: {e.Error}");
    watcher.Start();
    Console.WriteLine($"scanning {secs} s, watcher status {watcher.Status}");
    await Task.Delay(secs * 1000);
    watcher.Stop();
    lock (seen)
    {
        Console.WriteLine($"{seen.Count} devices advertising:");
        foreach (var (addr, v) in seen.OrderByDescending(s => s.Value.Midi).ThenBy(s => s.Value.Name))
            Console.WriteLine($"  {addr:X12}  rssi {v.Rssi,4}  {(v.Midi ? "MIDI " : "     ")} {v.Name}");
    }
    return 0;
}

if (command == "ble")
{
    // Direct BLE-MIDI over GATT: connect, listen, then Identity + a few reads (read-only).
    var paired = await BleGattMidiTransport.FindPairedAsync();
    Console.WriteLine($"paired BLE devices named AX-Edge: {paired.Count}");
    foreach (var p in paired) Console.WriteLine($"  {p.Name}  {p.Id}");
    Console.WriteLine("scanning 5 s for BLE MIDI advertisements...");
    var scanned = await BleGattMidiTransport.ScanAsync(TimeSpan.FromSeconds(5));
    foreach (var s in scanned) Console.WriteLine($"  advertised: {s.Name}  {s.Address:X12}");

    var sw = System.Diagnostics.Stopwatch.StartNew();
    BleGattMidiTransport? opened = null;
    foreach (var s in scanned)
    {
        try
        {
            opened = await BleGattMidiTransport.OpenByAddressAsync(s.Address, s.Name);
            Console.WriteLine($"opened via scan {s.Address:X12}");
            break;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            Console.WriteLine($"  {s.Address:X12}: {ex.Message}");
        }
    }
    foreach (var p in opened is null ? paired : [])
    {
        try
        {
            opened = await BleGattMidiTransport.OpenAsync(p.Id, p.Name);
            Console.WriteLine($"opened via {p.Id}");
            break;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            Console.WriteLine($"  {p.Id}: {ex.Message}");
        }
    }
    Console.WriteLine($"shared open: {BleGattMidiTransport.LastOpenStatus}");
    Console.WriteLine($"diag: {BleGattMidiTransport.Diagnostics}");
    if (opened is null) return 3;
    using var ble = opened;
    Console.WriteLine($"GATT MIDI connected in {sw.ElapsedMilliseconds} ms");
    var other = 0;
    var raw = 0;
    ble.ForceWriteWithResponse = argList.Contains("--with-response");
    var t0 = System.Diagnostics.Stopwatch.StartNew();
    ble.ConnectionChanged += s => Console.WriteLine($"  [{t0.ElapsedMilliseconds,5} ms] link: {s}");
    var sysexIn = 0;
    ble.SysExReceived += m => { Interlocked.Increment(ref sysexIn); Console.WriteLine($"  [{t0.ElapsedMilliseconds,5} ms] <- SysEx {Convert.ToHexString(m)}"); };
    if (argList.Contains("--spam"))
    {
        // Identity Request every 500 ms for 8 s, logging time of each send and anything received.
        var idReq = RolandSysEx.BuildIdentityRequest();
        for (var k = 0; k < 16; k++)
        {
            try
            {
                await ble.SendSysExAsync(idReq);
                Console.WriteLine($"  [{t0.ElapsedMilliseconds,5} ms] -> identity request");
            }
            catch (IOException ex)
            {
                Console.WriteLine($"  [{t0.ElapsedMilliseconds,5} ms] !! {ex.Message}");
            }
            await Task.Delay(500);
        }
        Console.WriteLine($"raw packets {raw}, sysex {sysexIn}, other {other}");
        return 0;
    }
    if (argList.Contains("--watch"))
    {
        Console.WriteLine("watching the link for 40 s, sending nothing...");
        await Task.Delay(40000);
        Console.WriteLine($"raw packets {raw}, sysex {sysexIn}, other {other}");
        return 0;
    }
    ble.OtherMessage += s => { if (Interlocked.Increment(ref other) <= 10) Console.WriteLine($"  <- status {s:X2}"); };
    ble.RawPacket += p => { if (Interlocked.Increment(ref raw) <= 30) Console.WriteLine($"  <- BLE {Convert.ToHexString(p)}"); };
    var waitBle = int.TryParse(Option("--wait"), out var wb) ? wb : 2;
    await Task.Delay(waitBle * 1000);
    Console.WriteLine($"non-SysEx messages in {waitBle} s: {other}");

    using var bleReader = new AxEdgeReader(ble) { Timeout = TimeSpan.FromSeconds(3) };
    sw.Restart();
    var bleId = bleReader.RequestIdentity();
    Console.WriteLine(bleId is null ? "Identity: no reply" : $"Identity: {bleId} ({sw.ElapsedMilliseconds} ms)");
    try
    {
        sw.Restart();
        Console.WriteLine($"Temporary program: '{bleReader.ReadTemporaryProgramName()}' ({sw.ElapsedMilliseconds} ms)");
        sw.Restart();
        var blocks = bleReader.ReadBlocks(AxEdgeMap.UserProgram(1), AxEdgeLayout.Program);
        Console.WriteLine($"P001 all {blocks.Count} blocks: '{AxEdgeMap.DecodeName(blocks[0].Data)}' in {sw.ElapsedMilliseconds} ms");
    }
    catch (TimeoutException ex)
    {
        Console.WriteLine(ex.Message);
    }
    return 0;
}

if (command == "sniff")
{
    // Raw WinRT diagnostics: list every MIDI port, then listen on the AX-Edge input(s) and print what arrives.
    var ins = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Midi.MidiInPort.GetDeviceSelector());
    var outs = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Midi.MidiOutPort.GetDeviceSelector());
    Console.WriteLine("WinRT inputs:");
    foreach (var d in ins) Console.WriteLine($"  {d.Name}\n      {d.Id}");
    Console.WriteLine("WinRT outputs:");
    foreach (var d in outs) Console.WriteLine($"  {d.Name}\n      {d.Id}");

    var inDev = ins.FirstOrDefault(d => d.Name.Contains("AX-Edge", StringComparison.OrdinalIgnoreCase));
    var outDev = outs.FirstOrDefault(d => d.Name.Contains("AX-Edge", StringComparison.OrdinalIgnoreCase));
    if (inDev is null) { Console.WriteLine("No AX-Edge input."); return 2; }

    using var port = await Windows.Devices.Midi.MidiInPort.FromIdAsync(inDev.Id);
    Console.WriteLine(port is null ? "!! MidiInPort.FromIdAsync returned null" : $"opened input '{inDev.Name}'");
    var count = 0;
    if (port is not null)
        port.MessageReceived += (_, e) =>
        {
            Windows.Security.Cryptography.CryptographicBuffer.CopyToByteArray(e.Message.RawData, out var b);
            if (Interlocked.Increment(ref count) <= 40)
                Console.WriteLine($"  <- {e.Message.Type,-22} {Convert.ToHexString(b ?? [])}");
        };

    var wait = int.TryParse(Option("--wait"), out var w) ? w : 3;
    Console.WriteLine($"listening {wait} s – play some keys / move the mod bar now...");
    await Task.Delay(wait * 1000);
    Console.WriteLine($"received {count} messages so far");

    if (outDev is not null)
    {
        var outPort = await Windows.Devices.Midi.MidiOutPort.FromIdAsync(outDev.Id);
        Console.WriteLine(outPort is null ? "!! MidiOutPort.FromIdAsync returned null" : $"opened output '{outDev.Name}'");
        if (outPort is not null)
        {
            byte[] idReq = RolandSysEx.BuildIdentityRequest();
            outPort.SendMessage(new Windows.Devices.Midi.MidiSystemExclusiveMessage(
                Windows.Security.Cryptography.CryptographicBuffer.CreateFromByteArray(idReq)));
            Console.WriteLine($"  -> identity request {Convert.ToHexString(idReq)}");
            var rq1 = RolandSysEx.BuildRq1(AxEdgeMap.Setup, AxEdgeMap.SetupSize);
            outPort.SendMessage(new Windows.Devices.Midi.MidiSystemExclusiveMessage(
                Windows.Security.Cryptography.CryptographicBuffer.CreateFromByteArray(rq1)));
            Console.WriteLine($"  -> RQ1 setup {Convert.ToHexString(rq1)}");
            await Task.Delay(3000);
            outPort.Dispose();
        }
    }
    Console.WriteLine($"received {count} messages total");
    return 0;
}

var devices = await MidiDevices.FindAllAsync();
if (command == "devices")
{
    if (devices.Count == 0) Console.WriteLine("No MIDI devices.");
    foreach (var d in devices)
        Console.WriteLine($"  {(d.Kind == MidiConnectionKind.Bluetooth ? "Bluetooth" : "USB      ")}  {d.Name}{(d.LooksLikeAxEdge ? "   <- AX-Edge" : "")}");
    return 0;
}

IMidiTransport transport;
if (inName is not null && outName is not null)
{
    transport = new DryWetMidiTransport(inName, outName);
}
else
{
    // --device <part of name>, or --bt to prefer Bluetooth; default: first AX-Edge device (USB first)
    var wanted = Option("--device");
    var preferBt = argList.Remove("--bt");
    rest = argList.Skip(1).ToArray();
    var candidates = devices.Where(d => wanted is null ? d.LooksLikeAxEdge : d.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase));
    var device = (preferBt ? candidates.OrderByDescending(d => d.Kind == MidiConnectionKind.Bluetooth) : candidates).FirstOrDefault();
    if (device is null)
    {
        Console.Error.WriteLine("AX-Edge not found. Run 'devices' and pass --device <name> (or --in/--out).");
        return 2;
    }
    transport = await Task.Run(() => device.OpenAsync()); // like the app: WinRT BLE set up off the main thread
    Console.WriteLine($"Device: {device.Name} ({device.Kind})");
}

using var reader = new AxEdgeReader(transport);
if (devId is not null) reader.DeviceId = Convert.ToByte(devId, 16);
reader.Warning += w => Console.Error.WriteLine($"  ! {w}");
Console.WriteLine($"Port: {transport.Name}, device ID {reader.DeviceId:X2}, read-only");

    void Watch(bool once)
    {
    var programBlocks = new[] { "Program Common", "Program Arpeggio", "Program Vocoder", "Program Tone 5", "Program Zone 5", "Program EQ 5" };
    Dictionary<string, byte[]> last = [];
    while (true)
    {
        var stamp = DateTime.Now.ToString("HH:mm:ss");
        var current = new Dictionary<string, byte[]>();
        foreach (var def in AxEdgeLayout.Program.Where(d => programBlocks.Contains(d.Name)))
            current["Temp " + def.Name] = reader.Read(AxEdgeMap.TemporaryProgram + def.Offset, def.Size);
        foreach (var def in AxEdgeLayout.System)
            current[def.Name] = reader.Read(AxEdgeMap.System + def.Offset, def.Size);

        foreach (var (name, data) in current)
        {
            if (last.TryGetValue(name, out var before))
            {
                for (var i = 0; i < data.Length; i++)
                    if (before[i] != data[i])
                        Console.WriteLine($"{stamp}  CHANGE {name} 00 {i:X2}: {before[i]} -> {data[i]}");
            }
            else Console.WriteLine($"{stamp}  {name,-22} {string.Join(" ", data.Select(b => b.ToString("X2")))}");
        }
        if (last.Count == 0 || current.Any(kv => !kv.Value.AsSpan().SequenceEqual(last[kv.Key])))
            PrintDecoded(current, stamp);
        Console.Out.Flush();
        last = current;
        if (once) break;
        Thread.Sleep(500);
    }
    }

int Arg(int index, int fallback) => rest.Length > index ? int.Parse(rest[index]) : fallback;

try
{
    switch (command)
    {
        case "identity":
        {
            var id = reader.RequestIdentity();
            Console.WriteLine(id is null
                ? "No Identity Reply (timeout)."
                : $"{id}  -> {(id.IsAxEdge ? "AX-Edge detected" : "not an AX-Edge?")}");
            // AX-Edge answers with dev=7F (broadcast) regardless of its real device ID, so only hint on a concrete ID.
            if (id is not null && id.DeviceId != 0x7F && id.DeviceId != reader.DeviceId)
                Console.WriteLine($"Note: unit uses device ID {id.DeviceId:X2}; pass --dev {id.DeviceId:X2}");
            break;
        }
        case "program-speed":
        {
            // Read-only: opening a program in the editor – all blocks one by one (today) vs pipelined.
            await Task.Run(() =>
            {
                using var session = new AxEdgeSession(transport, writesEnabled: false);
                var numbers = new[] { 1, 2, 3, 50, 100, 160, 200, 250, 300, 320 };
                double seqTotal = 0, pipeTotal = 0;
                foreach (var n in numbers)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var seq = session.ReadProgram(n);
                    var seqMs = sw.Elapsed.TotalMilliseconds;
                    sw.Restart();
                    var blocks = session.ReadPipelined(AxEdgeLayout.Program.Select(d => (AxEdgeMap.UserProgram(n) + d.Offset, d.Size)).ToList());
                    var pipeMs = sw.Elapsed.TotalMilliseconds;
                    var same = AxEdgeLayout.Program.Select((d, i) => seq.Block(d.Name).Data.AsSpan().SequenceEqual(blocks[i])).All(x => x);
                    seqTotal += seqMs; pipeTotal += pipeMs;
                    Console.WriteLine($"P{n:000} {seq.Name,-16}  one by one {seqMs,6:0} ms   pipelined {pipeMs,6:0} ms   {(same ? "same data" : "DIFFERENT DATA")}");
                }
                Console.WriteLine($"average: one by one {seqTotal / numbers.Length:0} ms, pipelined {pipeTotal / numbers.Length:0} ms ({100 - 100 * pipeTotal / seqTotal:0} % faster)");
            });
            break;
        }
        case "library":
        {
            // Read-only: the app's first-load reads (names, tone names, part bytes of every program), timed.
            await Task.Run(() =>
            {
                using var session = new AxEdgeSession(transport, writesEnabled: false);
                var common = AxEdgeLayout.Program.Single(d => d.Name == "Program Common");
                var total = System.Diagnostics.Stopwatch.StartNew();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var names = session.ReadPipelined(Enumerable.Range(1, AxEdgeMap.UserProgramCount)
                    .Select(n => (AxEdgeMap.UserProgram(n), common.Size)).ToList());
                Console.WriteLine($"1) {names.Length} program names   {sw.Elapsed.TotalSeconds,5:0.0} s   e.g. P001 '{AxEdgeMap.DecodeName(names[0])}', P320 '{AxEdgeMap.DecodeName(names[^1])}'");
                sw.Restart();
                var tones = session.ReadToneInfos(Enumerable.Range(1, AxEdgeMap.UserToneCount).ToList());
                Console.WriteLine($"2) {tones.Count} tone names      {sw.Elapsed.TotalSeconds,5:0.0} s   e.g. T001 '{tones[0].Name}'");
                sw.Restart();
                var parts = session.ReadPipelined(Enumerable.Range(1, AxEdgeMap.UserProgramCount).SelectMany(AxEdgeEditor.Core.Model.LibrarySummary.PartRequests).ToList());
                Console.WriteLine($"3) {parts.Length} part reads     {sw.Elapsed.TotalSeconds,5:0.0} s");
                Console.WriteLine($"   total {total.Elapsed.TotalSeconds:0.0} s");

                // spot check against reading whole blocks the old way
                foreach (var n in new[] { 1, 160, 320 })
                {
                    var whole = session.ReadProgram(n);
                    var mine = parts.Skip((n - 1) * AxEdgeEditor.Core.Model.LibrarySummary.PartBytes.Count).Take(AxEdgeEditor.Core.Model.LibrarySummary.PartBytes.Count).ToList();
                    var nameOk = whole.Name == AxEdgeMap.DecodeName(names[n - 1]);
                    Console.WriteLine($"   P{n:000} check: name {(nameOk ? "OK" : "DIFFERS")}, parts {(AxEdgeEditor.Core.Model.LibrarySummary.Differs(whole, mine) ? "DIFFER" : "OK")} ({string.Join(", ", whole.AllParts.Select(p => p.Tone))})");
                }
            });
            break;
        }
        case "speed":
            // Read-only: compares ways of reading what the library needs on first load (RQ1 only).
            await Task.Run(() => SpeedTest(transport, reader, int.TryParse(Option("--count"), out var sc) ? sc : 20));
            break;
        case "watch":
        {
            // Read-only: polls the edit buffer (Temporary Program) and the system area and prints every change,
            // decoded with the editor's own model – to check the editor's mapping against the unit's display.
            var once = argList.Contains("--once");
            // like the app: blocking reads on a thread-pool thread, never on the thread that set up WinRT
            await Task.Run(() => Watch(once));
            break;
        }
        case "notes":
        {
            // Read-only: prints the channel messages the unit sends while you play (note on/off, controllers).
            if (transport is not IMidiNoteSource source) { Console.WriteLine("This connection doesn't report notes."); break; }
            var seconds = int.TryParse(Option("--wait"), out var ws) ? ws : 30;
            source.ChannelMessage += m => Console.WriteLine(
                $"{DateTime.Now:HH:mm:ss.fff}  ch{m.Channel,-2} {(m.IsNoteOn ? "note on " : m.IsNoteOff ? "note off" : $"{m.Kind:X2}      ")}  {m.Data1,3} {m.Data2,3}" +
                (m.IsNoteOn || m.IsNoteOff ? $"  ({AxEdgeEditor.Core.Model.Notes.Name(m.Data1)})" : ""));
            Console.WriteLine($"listening {seconds} s – play the keyboard now");
            await Task.Delay(seconds * 1000);
            break;
        }
        case "current":
        {
            Console.WriteLine($"Temporary Program name: '{reader.ReadTemporaryProgramName()}'");
            var setup = reader.ReadSetup();
            Console.WriteLine($"Setup: Bank MSB={setup[0]} LSB={setup[1]} PC={setup[2] + 1}");
            break;
        }
        case "programs":
            for (var n = Arg(0, 1); n <= Arg(1, AxEdgeMap.UserProgramCount); n++)
            {
                var slot = reader.ReadUserProgramName(n);
                Console.WriteLine($"P{slot.Number:000}  {slot.Name}");
            }
            break;
        case "tones":
            for (var n = Arg(0, 1); n <= Arg(1, AxEdgeMap.UserToneCount); n++)
            {
                var slot = reader.ReadUserToneName(n);
                Console.WriteLine($"T{slot.Number:0000}  {slot.Name,-16}  cat={slot.Category}");
            }
            break;
        case "read":
        {
            if (rest.Length < 2) { Console.Error.WriteLine("usage: read <address> <size-hex>"); return 1; }
            var address = RolandAddress.Parse(rest[0]);
            var size = new RolandAddress(Convert.ToInt32(rest[1], 16));
            var data = reader.Read(address, size);
            for (var i = 0; i < data.Length; i += 16)
            {
                var chunk = data.AsSpan(i, Math.Min(16, data.Length - i));
                var ascii = new string(chunk.ToArray().Select(b => b is >= 32 and < 127 ? (char)b : '.').ToArray());
                Console.WriteLine($"{address + i}  {Convert.ToHexString(chunk),-32}  {ascii}");
            }
            break;
        }
        case "dump":
        {
            var path = outFile ?? $"ax-edge-programs-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
            using var w = new StreamWriter(path);
            for (var n = 1; n <= AxEdgeMap.UserProgramCount; n++)
            {
                var addr = AxEdgeMap.UserProgram(n);
                var data = reader.Read(addr, AxEdgeMap.ProgramCommonSize);
                w.WriteLine($"P{n:000} {addr} {Convert.ToHexString(data)}  {AxEdgeMap.DecodeName(data)}");
                Console.Write($"\r{n}/{AxEdgeMap.UserProgramCount}");
            }
            Console.WriteLine($"\nSaved {Path.GetFullPath(path)}");
            break;
        }
        case "check":
        {
            var p = Arg(0, 1);
            var t = Arg(1, 1);
            var ok = CheckLayout($"User Program {p}", AxEdgeMap.UserProgram(p), AxEdgeLayout.Program);
            ok &= CheckLayout($"User Tone {t}", AxEdgeMap.UserTone(t), AxEdgeLayout.Tone);
            ok &= CheckLayout("System", AxEdgeMap.System, AxEdgeLayout.System);

            // The PDF lists Program MFX (04) at 00 37 00; the layout uses 00 36 00. Show what the unit says to both.
            Console.WriteLine();
            foreach (var mid in new byte[] { 0x36, 0x37 })
            {
                var addr = AxEdgeMap.UserProgram(p) + RolandAddress.FromBytes(0, 0, mid, 0);
                try
                {
                    var d = reader.Read(addr, RolandAddress.Parse("00 00 01 10"));
                    Console.WriteLine($"MFX 4 probe @ {addr}: reply, first bytes {Convert.ToHexString(d.AsSpan(0, 8))}");
                }
                catch (TimeoutException) { Console.WriteLine($"MFX 4 probe @ {addr}: no reply"); }
            }
            return ok ? 0 : 3;
        }
        case "backup":
        {
            var folder = outDir ?? Path.Combine("backups", $"AX-Edge {DateTime.Now:yyyy-MM-dd HHmmss}");
            var programs = ParseRange(programRange, 1, AxEdgeMap.UserProgramCount);
            var tones = ParseRange(toneRange, 1, AxEdgeMap.UserToneCount);
            var writer = new BackupWriter(reader);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            writer.Progress += pr =>
                Console.Write($"\r{pr.Phase,-8} {pr.Done,3}/{pr.Total,-3}  {pr.Item,-28}  {sw.Elapsed:mm\\:ss}");
            var manifest = await Task.Run(() => writer.Run(folder, programs, tones, includeSystem: !noSystem)); // off the WinRT thread, like the app
            Console.WriteLine();
            Console.WriteLine($"Done in {sw.Elapsed:mm\\:ss}: {manifest.Programs.Count} programs, {manifest.Tones.Count} tones -> {Path.GetFullPath(folder)}");
            if (manifest.Errors.Count > 0)
            {
                Console.WriteLine($"{manifest.Errors.Count} block(s) failed:");
                foreach (var e in manifest.Errors.Take(20)) Console.WriteLine($"  {e}");
            }
            return manifest.Errors.Count == 0 ? 0 : 3;
        }
        default:
            Console.Error.WriteLine($"Unknown command '{command}'. Run without arguments for help.");
            return 1;
    }
}
catch (Exception ex) when (ex is TimeoutException or IOException)
{
    Console.Error.WriteLine();
    Console.Error.WriteLine(ex.Message);
    return 3;
}
return 0;

bool CheckLayout(string title, RolandAddress baseAddress, IReadOnlyList<BlockDef> layout)
{
    Console.WriteLine($"\n{title} @ {baseAddress}");
    var allOk = true;
    foreach (var def in layout)
    {
        var addr = baseAddress + def.Offset;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var data = reader.Read(addr, def.Size);
            var preview = Convert.ToHexString(data.AsSpan(0, Math.Min(12, data.Length)));
            Console.WriteLine($"  OK   {def.Name,-22} {addr}  {def.Length,3} B  {sw.ElapsedMilliseconds,4} ms  {preview}");
        }
        catch (TimeoutException)
        {
            allOk = false;
            Console.WriteLine($"  FAIL {def.Name,-22} {addr}  {def.Length,3} B  no reply");
        }
    }
    return allOk;
}

static IEnumerable<int> ParseRange(string? text, int min, int max)
{
    if (string.IsNullOrWhiteSpace(text)) return Enumerable.Range(min, max - min + 1);
    var result = new SortedSet<int>();
    foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        var bounds = part.Split('-');
        var from = int.Parse(bounds[0]);
        var to = bounds.Length > 1 ? int.Parse(bounds[1]) : from;
        for (var i = Math.Max(min, from); i <= Math.Min(max, to); i++) result.Add(i);
    }
    return result;
}

static void PrintDecoded(Dictionary<string, byte[]> blocks, string stamp)
{
    AxEdgeEditor.Core.Model.BlockData B(string layoutName, string key, IReadOnlyList<BlockDef> layout) =>
        new AxEdgeEditor.Core.Model.BlockData(layout.Single(d => d.Name == layoutName), blocks[key]);
    var common = new AxEdgeEditor.Core.Model.ProgramCommon(B("Program Common", "Temp Program Common", AxEdgeLayout.Program));
    var arp = new AxEdgeEditor.Core.Model.ArpeggioBlock(B("Program Arpeggio", "Temp Program Arpeggio", AxEdgeLayout.Program));
    var voc = new AxEdgeEditor.Core.Model.VocoderBlock(B("Program Vocoder", "Temp Program Vocoder", AxEdgeLayout.Program));
    var carrier = new AxEdgeEditor.Core.Model.ProgramPart(5, B("Program Tone 5", "Temp Program Tone 5", AxEdgeLayout.Program), B("Program Zone 5", "Temp Program Zone 5", AxEdgeLayout.Program));
    var sys = new AxEdgeEditor.Core.Model.SystemData(AxEdgeLayout.System.Select(d => new AxEdgeEditor.Core.Model.BlockData(d, blocks[d.Name])));
    Console.WriteLine($"{stamp}  == '{common.Name.Trim()}' tempo {common.Tempo}");
    Console.WriteLine($"          ARP  sw {arp.Switch} hold {arp.Hold} motif {AxEdgeEditor.Core.Model.ArpeggioBlock.MotifLabels[Math.Min(arp.Motif, 4)]} grid {AxEdgeEditor.Core.Model.ArpeggioBlock.GridLabels[Math.Min(arp.Grid, 5)]} dur {arp.Duration} vel {(arp.Velocity == 0 ? "REAL" : arp.Velocity)} oct {arp.OctaveRange} shuffle {arp.ShuffleRate} reso {(arp.ShuffleResolution == 0 ? "16TH" : "8TH")}");
    Console.WriteLine($"          VOC  sw {voc.Switch} level {voc.Level} reserved02 {voc.Block.Get(0x02)} env {AxEdgeEditor.Core.Model.VocoderBlock.EnvelopeLabels[voc.Envelope]} carrier {voc.CarrierLevel} sens {voc.MicSens} mix {voc.MicMixLevel} hpf {voc.MicHpf}");
    Console.WriteLine($"          CRR  tone {carrier.Tone} kbd {carrier.KeyboardSwitch} arp {carrier.ArpeggioSwitch} range {carrier.KeyLow}-{carrier.KeyHigh} level {carrier.Level} pan {carrier.Pan} oct {carrier.OctaveShift}");
    var c = sys.Common; var k = sys.Control;
    Console.WriteLine($"          SYS  tune {c.MasterTune / 10.0:+0.0;-0.0;0} cent shift {c.MasterKeyShift} scale {c.ScaleTuneSwitch} tempo {c.Tempo} src {(c.TempoSource == 0 ? "PRG" : "SYS")} pcCh {c.ProgramControlChannel + 1} basic {c.BasicChannel + 1} remote {c.RemoteKeyboard} ctrlSel {c.ControlSourceSelect} rxPC {c.ReceiveProgramChange} rxBS {c.ReceiveBankSelect} NS {c.NoiseSuppressorSwitch}/{c.NoiseSuppressorThreshold}/{c.NoiseSuppressorRelease}");
    Console.WriteLine($"          CTRL vel {(k.KeyboardVelocity == 0 ? "REAL" : k.KeyboardVelocity)} curve {k.VelocityCurve} offset {k.VelocityCurveOffset} txPC {k.TransmitProgramChange} txBS {k.TransmitBankSelect} buttons {string.Join(",", Enumerable.Range(1, 7).Select(b => $"{k.ButtonFunction(b)}/{(k.ButtonMode(b) == 0 ? "L" : "M")}"))} mod {k.ModBarFunction} ribPos {k.RibbonPositionFunction} ribPrs {k.RibbonPressureFunction} knob {k.KnobFunction} pedal {k.PedalFunction} pol {k.PedalPolarity}");
    var eq = sys.MasterEq; var comp = sys.MasterComp;
    Console.WriteLine($"          MEQ  sw {eq.Switch} in {eq.InputGain} gains {string.Join(",", Enumerable.Range(0, 5).Select(eq.Gain))} freqs {string.Join(",", Enumerable.Range(0, 5).Select(b => AxEdgeEditor.Core.Model.PartEq.Frequencies[eq.Frequency(b)]))} q {eq.MidQ(1)},{eq.MidQ(2)},{eq.MidQ(3)}");
    Console.WriteLine($"          MCMP sw {comp.Switch} split {AxEdgeEditor.Core.Model.MasterComp.SplitFrequencies[comp.SplitLow]}/{AxEdgeEditor.Core.Model.MasterComp.SplitFrequencies[comp.SplitHigh]} " +
        string.Join(" | ", Enumerable.Range(0, 3).Select(b => { var x = comp.Band(b); return $"thr {x.Threshold} ratio {AxEdgeEditor.Core.Model.MasterComp.RatioLabels[x.Ratio]} att {x.Attack} rel {x.Release} knee {x.Knee} gain {x.GainHalfDb / 2.0:0.0}"; })));
}

static void SpeedTest(IMidiTransport transport, AxEdgeReader reader, int count)
{
    var send = new ReadOnlyTransport(transport); // can only send RQ1 / identity
    var inbox = new System.Collections.Concurrent.BlockingCollection<(long Ms, byte[] Msg)>();
    var clock = System.Diagnostics.Stopwatch.StartNew();
    transport.SysExReceived += m => inbox.Add((clock.ElapsedMilliseconds, m));
    void Drain() { while (inbox.TryTake(out _)) { } }

    // Collects DT1 replies until `want` bytes arrived or nothing came for `quietMs`.
    List<(long Ms, RolandAddress Address, int Length)> Collect(int want, int quietMs)
    {
        var got = new List<(long, RolandAddress, int)>();
        var bytes = 0;
        while (bytes < want && inbox.TryTake(out var item, quietMs))
        {
            if (!RolandSysEx.TryParseDt1(item.Msg, out var dt1, out _)) continue;
            got.Add((item.Ms, dt1!.Address, dt1.Data.Length));
            bytes += dt1.Data.Length;
        }
        return got;
    }

    void Report(string name, long ms, int requests, int ok)
        => Console.WriteLine($"{name,-58} {ms,6} ms  {(double)ms / Math.Max(requests, 1),6:0} ms/req  ok {ok}/{requests}");

    var nameSize = new RolandAddress(AxEdgeMap.NameLength);

    // A: what the app does today for the name pass – one RQ1 of Program Common (0x37 B), wait, next
    var t = clock.ElapsedMilliseconds;
    var okA = 0;
    for (var n = 1; n <= count; n++) { try { reader.Read(AxEdgeMap.UserProgram(n), AxEdgeMap.ProgramCommonSize); okA++; } catch (TimeoutException) { } }
    Report($"A  sequential, whole Common (0x37 B) x{count}", clock.ElapsedMilliseconds - t, count, okA);

    // B: only the 16-byte name
    t = clock.ElapsedMilliseconds;
    var okB = 0;
    for (var n = 1; n <= count; n++) { try { reader.Read(AxEdgeMap.UserProgram(n), nameSize); okB++; } catch (TimeoutException) { } }
    Report($"B  sequential, name only (16 B) x{count}", clock.ElapsedMilliseconds - t, count, okB);

    // C: pipelined – all name requests sent back to back, then collect
    foreach (var batch in new[] { 4, count })
    {
        Drain();
        t = clock.ElapsedMilliseconds;
        var okC = 0;
        for (var start = 1; start <= count; start += batch)
        {
            var end = Math.Min(count, start + batch - 1);
            for (var n = start; n <= end; n++) send.SendSysEx(RolandSysEx.BuildRq1(AxEdgeMap.UserProgram(n), nameSize, reader.DeviceId));
            var replies = Collect((end - start + 1) * AxEdgeMap.NameLength, 1500);
            okC += replies.Select(r => r.Address).Distinct().Count();
        }
        Report($"C  pipelined names, {batch} requests in flight x{count}", clock.ElapsedMilliseconds - t, count, okC);
    }

    // D/E/F: one RQ1 spanning several blocks – does the unit answer with every block in the range?
    void Span(string name, RolandAddress start, RolandAddress size, int expectBlocks)
    {
        Drain();
        var t0 = clock.ElapsedMilliseconds;
        send.SendSysEx(RolandSysEx.BuildRq1(start, size, reader.DeviceId));
        var replies = Collect(int.MaxValue, 1500);
        var took = replies.Count > 0 ? replies[^1].Ms - t0 : 0;
        Console.WriteLine($"{name,-58} {took,6} ms  {replies.Count} DT1, {replies.Sum(r => r.Length)} B (expected {expectBlocks} blocks)");
        foreach (var g in replies.GroupBy(r => r.Address.Value & ~0x7F).Take(30))
            Console.WriteLine($"      {g.First().Address}  {g.Sum(r => r.Length)} B in {g.Count()} DT1");
    }

    var p1 = AxEdgeMap.UserProgram(1);
    var tone = AxEdgeLayout.Program.Single(d => d.Name == "Program Tone 1");
    var tone5 = AxEdgeLayout.Program.Single(d => d.Name == "Program Tone 5");
    var vocoder = AxEdgeLayout.Program.Single(d => d.Name == "Program Vocoder");
    Span("D  one RQ1: Tone 1..5 of P001", p1 + tone.Offset, RolandAddress.FromBytes(0, 0, 4, 0) + tone5.Size, 5);
    Span("E  one RQ1: whole P001 (00 00 00 .. Vocoder)", p1, vocoder.Offset + vocoder.Size, AxEdgeLayout.Program.Count);
    Span("F  one RQ1: names of P001 + P002 (spans two programs)", p1, RolandAddress.FromBytes(0, 1, 0, 0x10), 2);

    // H: names of many programs pipelined in windows – does anything get lost when more is in flight?
    foreach (var window in new[] { 8, 32, 64 })
    {
        Drain();
        var total = Math.Min(160, AxEdgeMap.UserProgramCount);
        t = clock.ElapsedMilliseconds;
        var seen = new HashSet<int>();
        for (var start = 1; start <= total; start += window)
        {
            var end = Math.Min(total, start + window - 1);
            for (var n = start; n <= end; n++) send.SendSysEx(RolandSysEx.BuildRq1(AxEdgeMap.UserProgram(n), nameSize, reader.DeviceId));
            foreach (var r in Collect((end - start + 1) * AxEdgeMap.NameLength, 1500)) seen.Add(r.Address.Value);
        }
        Report($"H  names P001-P{total:000}, windows of {window}", clock.ElapsedMilliseconds - t, total, seen.Count);
    }

    // I: the library summary (Common, Tone 1-5, Zone 1-4) of 20 programs, sequential vs pipelined
    var summary = AxEdgeLayout.Program.Where(d => AxEdgeLayout.ProgramSummaryBlocks.Contains(d.Name)).ToList();
    t = clock.ElapsedMilliseconds;
    for (var n = 1; n <= count; n++) foreach (var d in summary) reader.Read(AxEdgeMap.UserProgram(n) + d.Offset, d.Size);
    Report($"I  summary ({summary.Count} blocks) x{count} programs, sequential", clock.ElapsedMilliseconds - t, count * summary.Count, count * summary.Count);
    Drain();
    t = clock.ElapsedMilliseconds;
    var summaryBytes = summary.Sum(d => d.Length);
    var okI = 0;
    for (var start = 1; start <= count; start += 4)
    {
        var end = Math.Min(count, start + 3);
        for (var n = start; n <= end; n++)
            foreach (var d in summary) send.SendSysEx(RolandSysEx.BuildRq1(AxEdgeMap.UserProgram(n) + d.Offset, d.Size, reader.DeviceId));
        okI += Collect((end - start + 1) * summaryBytes, 1500).Count;
    }
    Report($"I  summary x{count} programs, pipelined 4 programs at a time", clock.ElapsedMilliseconds - t, count * summary.Count, okI);

        // J: only the bytes the library list needs – name (16 B), each tone's bank/PC (3 B), each zone's on/off (1 B)
    var tiny = new List<(RolandAddress Offset, int Size)> { (new RolandAddress(0), AxEdgeMap.NameLength) };
    tiny.AddRange(AxEdgeLayout.Program.Where(d => d.Name.StartsWith("Program Tone ")).Select(d => (d.Offset, 3)));
    tiny.AddRange(AxEdgeLayout.Program.Where(d => d.Name.StartsWith("Program Zone ") && d.Name != "Program Zone 5").Select(d => (d.Offset, 1)));
    var tinyBytes = tiny.Sum(x => x.Size);
    foreach (var programsAtOnce in new[] { 4, 8 })
    {
        Drain();
        t = clock.ElapsedMilliseconds;
        var okJ = 0;
        var mismatch = 0;
        for (var start = 1; start <= count; start += programsAtOnce)
        {
            var end = Math.Min(count, start + programsAtOnce - 1);
            for (var n = start; n <= end; n++)
                foreach (var (off, size) in tiny) send.SendSysEx(RolandSysEx.BuildRq1(AxEdgeMap.UserProgram(n) + off, new RolandAddress(size), reader.DeviceId));
            var replies = Collect((end - start + 1) * tinyBytes, 1500);
            okJ += replies.Count;
            mismatch += replies.Count(r => tiny.All(x => x.Size != r.Length));
        }
        Report($"J  library bytes only ({tiny.Count} tiny RQ1) x{count}, {programsAtOnce} programs at once", clock.ElapsedMilliseconds - t, count * tiny.Count, okJ);
        if (mismatch > 0) Console.WriteLine($"      {mismatch} replies had an unexpected length");
    }

        // baseline for E: all blocks one by one, as the app reads a program today
    t = clock.ElapsedMilliseconds;
    reader.ReadBlocks(p1, AxEdgeLayout.Program);
    Report($"G  sequential, whole P001 block by block ({AxEdgeLayout.Program.Count} RQ1)", clock.ElapsedMilliseconds - t, AxEdgeLayout.Program.Count, AxEdgeLayout.Program.Count);
}
