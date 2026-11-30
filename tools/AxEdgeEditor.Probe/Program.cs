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

          ports                         list MIDI ports
          identity                      Identity Request -> model/firmware
          current                       name of the currently selected program (Temporary Program) + Setup
          programs [from] [to]          user program names (default 1-320)
          tones [from] [to]             user tone names + category (default 1-256)
          read <address> <size>         raw RQ1, e.g.  read "10 00 00 00" 37   (hex)
          dump [--file out.syx.txt]     read all user program commons into a hex text file
          check [program] [tone]        read every block of one program + one tone, report each block
          backup [--dir folder] [--programs 1-320] [--tones 1-256] [--no-system]
                                        full backup: .syx per program/tone + manifest.json

        Options: --in <port>  --out <port>  (default: first port containing "AX-Edge")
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

inName ??= DryWetMidiTransport.InputNames().FirstOrDefault(n => n.Contains("AX-Edge", StringComparison.OrdinalIgnoreCase));
outName ??= DryWetMidiTransport.OutputNames().FirstOrDefault(n => n.Contains("AX-Edge", StringComparison.OrdinalIgnoreCase));
if (inName is null || outName is null)
{
    Console.Error.WriteLine("AX-Edge MIDI port not found. Run 'ports' and pass --in/--out.");
    return 2;
}

using var reader = new AxEdgeReader(new DryWetMidiTransport(inName, outName));
if (devId is not null) reader.DeviceId = Convert.ToByte(devId, 16);
reader.Warning += w => Console.Error.WriteLine($"  ! {w}");
Console.WriteLine($"Port: in='{inName}' out='{outName}', device ID {reader.DeviceId:X2}, read-only");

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
            var manifest = writer.Run(folder, programs, tones, includeSystem: !noSystem);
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

