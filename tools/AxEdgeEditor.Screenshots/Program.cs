using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.App.Views;

// Renders the editor's screens headlessly (virtual AX-Edge over a backup) and saves PNGs.
// Usage: AxEdgeEditor.Screenshots <output folder> [backup folder]   (AXEDGE_LANG=en|cs, default en)

var outDir = args.Length > 0 ? args[0] : "screenshots";
var backup = args.Length > 1 ? args[1] : null;
Directory.CreateDirectory(outDir);

AppBuilder.Configure<AxEdgeEditor.App.App>()
    .UseSkia()
    .WithInterFont()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

// We are the UI thread: pump the dispatcher ourselves until a task finishes.
void Pump(Task task, int seconds = 60)
{
    var deadline = DateTime.UtcNow.AddSeconds(seconds);
    while (!task.IsCompleted && DateTime.UtcNow < deadline)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(10);
    }
    if (!task.IsCompleted) throw new TimeoutException("UI task did not finish.");
    task.GetAwaiter().GetResult();
}

Environment.SetEnvironmentVariable("AXEDGE_NO_UPDATE_CHECK", "1"); // no network from the tool; the update UI is simulated below
Environment.SetEnvironmentVariable("AXEDGE_CACHE", Path.Combine(Path.GetTempPath(), "axedge-screenshots-cache-" + Guid.NewGuid().ToString("N") + ".json"));
Environment.SetEnvironmentVariable("AXEDGE_WAVES", Path.Combine(Path.GetTempPath(), "axedge-screenshots-waves-" + Guid.NewGuid().ToString("N") + ".json"));
Environment.SetEnvironmentVariable("AXEDGE_EXPANSION_TONES", Path.Combine(Path.GetTempPath(), "axedge-screenshots-exp-tones-" + Guid.NewGuid().ToString("N") + ".json"));
Environment.SetEnvironmentVariable("AXEDGE_LIBRARIES", Path.Combine(Path.GetTempPath(), "axedge-screenshots-libraries-" + Guid.NewGuid().ToString("N")));
var lang = Environment.GetEnvironmentVariable("AXEDGE_LANG") is "cs" ? "cs" : "en";
Localization.Apply(lang);
var vm = new MainViewModel();
var window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
window.Show();
// virtual unit only, unless the Bluetooth end-to-end test was asked for explicitly
var btTest = Environment.GetEnvironmentVariable("AXEDGE_TEST_BT") == "1";
Pump(vm.InitializeAsync(backup, virtualOnly: !btTest));
if (!btTest && vm.CurrentConnection?.IsVirtual != true)
{
    Console.Error.WriteLine($"refusing to continue: not on the virtual unit ({vm.ConnectionLabel})");
    return;
}
if (vm.Message is not null) Console.WriteLine("Message: " + vm.Message);
vm.ConfirmUnsaved = null; // headless: switching programs discards edits without a dialog, as before

T Pump2<T>(Task<T> task)
{
    Pump(task);
    return task.Result;
}

void Shot(string name)
{
    for (var i = 0; i < 5; i++)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }
    var frame = window.CaptureRenderedFrame();
    var path = Path.Combine(outDir, name + ".png");
    frame?.Save(path);
    Console.WriteLine(frame is null ? $"{name}: no frame" : $"saved {Path.GetFullPath(path)}");
}

if (btTest)
{
    // End-to-end over Bluetooth through the real view-model: find devices, connect, reload program 1.
    Pump(vm.RefreshDevicesCommand.ExecuteAsync(null));
    foreach (var c in vm.Connections) Console.WriteLine($"option: {c.Kind} {c.Name}");
    var bt = vm.Connections.FirstOrDefault(c => c.Kind == "Bluetooth");
    if (bt is null) { Console.WriteLine("no Bluetooth option"); return; }
    var sw = System.Diagnostics.Stopwatch.StartNew();
    Pump(vm.ConnectCommand.ExecuteAsync(bt), 90);
    Console.WriteLine($"connected in {sw.ElapsedMilliseconds} ms: {vm.ConnectionLabel}; message: {vm.Message}");
    Console.WriteLine($"program: {vm.Editor?.NumberLabel} {vm.Editor?.Name}, part1 tone {vm.Editor?.Parts[0].ToneName}");
    Shot("10-bluetooth-connected");
    window.Close();
    Dispatcher.UIThread.RunJobs();
    return;
}

// tone editor (own window per tone): sections of the Detail mode, MFX, a live edit on the virtual unit, saving
void ToneShots()
{
    vm.NavigateCommand.Execute("library");
    var library = (LibraryViewModel)vm.CurrentPage!;
    library.ShowTabCommand.Execute("tones");
    var tones = library.Tones;
    tones.SelectedTone = tones.Tones.FirstOrDefault(t => t.UsedIn.Count > 0) ?? tones.Tones[0];
    Shot("41-library-tone-edit-button");
    var number = tones.SelectedTone!.Number;
    tones.EditToneCommand.Execute(null);
    var deadline = DateTime.UtcNow.AddSeconds(30);
    ToneEditorWindow? editor = null;
    while (editor is null && DateTime.UtcNow < deadline)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(10);
        editor = window.OwnedWindows.OfType<ToneEditorWindow>().FirstOrDefault();
    }
    if (editor is null) { Console.WriteLine("tone editor: no window"); return; }
    editor.Width = 1280;
    editor.Height = 820;
    var te = (ToneEditorViewModel)editor.DataContext!;
    void ToneShot(string name)
    {
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var path = Path.Combine(outDir, name + ".png");
        editor.CaptureRenderedFrame()?.Save(path);
        Console.WriteLine($"saved {Path.GetFullPath(path)}");
    }
    // Visual mode (opens by default): graphs of partial 1, then a drag of the amp envelope's T1 point on partial 2
    te.IsVisual = true;
    ToneShot("42a-tone-visual");
    te.VisualPartial = 2;
    ToneShot("42b-tone-visual-partial2");
    var graphs = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.EnvelopeGraphControl>().ToList();
    var ampGraph = graphs.FirstOrDefault(g => g.Shape == AxEdgeEditor.Core.Model.EnvelopeShape.Amp);
    if (ampGraph is not null)
    {
        var t1 = AxEdgeEditor.Core.Model.EnvelopeShape.Amp.Times[0];
        var before = t1.Get(te.Tone, 2);
        ampGraph.Drag(1, new Point(14 + (ampGraph.Bounds.Width - 28) * AxEdgeEditor.Core.Model.EnvelopeShape.SlotWidth * 0.6, 40));
        Console.WriteLine($"visual: {graphs.Count} graphs, amp T1 of partial 2 {before} -> {t1.Get(te.Tone, 2)}, dirty {te.IsDirty}");
        Avalonia.Controls.ControlExtensions.BringIntoView(ampGraph);
        ToneShot("42c-tone-visual-dragged");
        te.RevertCommand.Execute(null);
    }
    else Console.WriteLine($"visual: amp graph not found ({graphs.Count} graphs)");
    // filter curve: drag the cutoff point (cutoff sideways, resonance up)
    var filterCurve = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.FilterCurveControl>().FirstOrDefault(c => c.IsEffectivelyVisible);
    if (filterCurve is not null)
    {
        filterCurve.DragTo(new Point(filterCurve.Bounds.Width * 0.45, 40));
        Console.WriteLine($"visual: filter of partial 2 cutoff {AxEdgeEditor.Core.Model.FilterResponse.Cutoff.Get(te.Tone, 2)}, resonance {AxEdgeEditor.Core.Model.FilterResponse.Resonance.Get(te.Tone, 2)}");
        Avalonia.Controls.ControlExtensions.BringIntoView(filterCurve);
        ToneShot("42d-tone-visual-filter");
        te.RevertCommand.Execute(null);
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var eqCurve = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.EqCurveControl>().FirstOrDefault(c => c.IsEffectivelyVisible);
        eqCurve?.GetVisualAncestors().OfType<Avalonia.Controls.ScrollViewer>().FirstOrDefault()?.ScrollToEnd();
        ToneShot("42e-tone-visual-eq");
    }
    // LFO 1 of partial 2: a sine fading in after a delay, then the STEP waveform with a few steps and curves
    {
        var lfo = AxEdgeEditor.Core.Model.LfoShape.Lfo1;
        void ShowLfo(string name)
        {
            for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
            var graph = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.LfoGraphControl>()
                .FirstOrDefault(c => c.IsEffectivelyVisible && c.Lfo == lfo);
            var scroll = graph?.GetVisualAncestors().OfType<Avalonia.Controls.ScrollViewer>().FirstOrDefault();
            if (graph is null || scroll?.Content is not Visual content) { Console.WriteLine("visual: LFO graph not found"); return; }
            var top = graph.TranslatePoint(new Point(0, 0), content)?.Y ?? 0;
            scroll.Offset = new Vector(0, Math.Max(0, top - 50));
            ToneShot(name);
        }
        lfo.Waveform.Set(te.Tone, 0, 2);
        lfo.TempoSync.Set(te.Tone, 0, 2);
        lfo.Rate.Set(te.Tone, 620, 2);
        lfo.FadeMode.Set(te.Tone, 0, 2);
        var lfoGraph = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.LfoGraphControl>().FirstOrDefault(c => c.IsEffectivelyVisible && c.Lfo == lfo);
        if (lfoGraph is not null)
        {
            var w = lfoGraph.Bounds.Width - 28;
            lfoGraph.DragTo(1, new Point(14 + w * AxEdgeEditor.Core.Model.LfoShape.SlotWidth * 0.5, 0));
            lfoGraph.DragTo(2, new Point(14 + w * AxEdgeEditor.Core.Model.LfoShape.SlotWidth * 1.3, 0));
        }
        Console.WriteLine($"visual: LFO 1 delay {lfo.Delay.Get(te.Tone, 2)}, fade {lfo.FadeTime.Get(te.Tone, 2)}");
        ShowLfo("42f-tone-visual-lfo");
        lfo.Waveform.Set(te.Tone, 10, 2);
        lfo.SetStepCount(te.Tone, 2, 8);
        int[] values = [72, 36, -24, 0, 60, -60, 48, 12];
        int[] curves = [1, 7, 33, 0, 34, 20, 9, 36];
        for (var i = 0; i < values.Length; i++)
        {
            lfo.SetStepValue(te.Tone, 2, i, values[i]);
            lfo.SetCurve(te.Tone, 2, i, curves[i]);
        }
        lfo.Rate.Set(te.Tone, 250, 2);
        ShowLfo("42g-tone-visual-step-lfo");
        // click the number of step 3: the curve picker opens
        var steps = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.StepLfoControl>().FirstOrDefault(c => c.IsEffectivelyVisible && c.Lfo == lfo);
        if (steps?.TranslatePoint(new Point(14 + (steps.Bounds.Width - 28) / 16 * 2.5, steps.Bounds.Height - 10), editor) is { } at)
        {
            editor.MouseDown(at, Avalonia.Input.MouseButton.Left);
            editor.MouseUp(at, Avalonia.Input.MouseButton.Left);
            ToneShot("42h-tone-visual-step-curves");
            editor.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Escape, null);
        }
        te.RevertCommand.Execute(null);
    }
    // OSC of partial 2: a VA square with PWM, then a SuperSAW
    {
        var osc = AxEdgeEditor.Core.Model.OscillatorShape.Type;
        osc.Set(te.Tone, AxEdgeEditor.Core.Model.OscillatorShape.Va, 2);
        AxEdgeEditor.Core.Model.OscillatorShape.VaWave.Set(te.Tone, 1, 2);
        AxEdgeEditor.Core.Model.OscillatorShape.PwmDepth.Set(te.Tone, 64 + 20, 2);
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var shape = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.OscShapeControl>().FirstOrDefault(c => c.IsEffectivelyVisible);
        shape?.DragTo(new Point(14 + (shape.Bounds.Width - 28) / 2 * 0.3, 60));
        Console.WriteLine($"visual: OSC of partial 2 pulse width {AxEdgeEditor.Core.Model.OscillatorShape.PulseWidth.Get(te.Tone, 2)}");
        if (shape?.GetVisualAncestors().OfType<Avalonia.Controls.ScrollViewer>().FirstOrDefault() is { Content: Visual oscContent } oscScroll)
            oscScroll.Offset = new Vector(0, Math.Max(0, (shape.TranslatePoint(new Point(0, 0), oscContent)?.Y ?? 0) - 50));
        ToneShot("42i-tone-visual-osc-va");
        osc.Set(te.Tone, AxEdgeEditor.Core.Model.OscillatorShape.SuperSaw, 2);
        AxEdgeEditor.Core.Model.OscillatorShape.Detune.Set(te.Tone, 90, 2);
        ToneShot("42j-tone-visual-osc-supersaw");
        te.RevertCommand.Execute(null);
    }
    // STRUCTURE and RANGE: partials 1+2 as RING, 3+4 as XMOD, a split keyboard and a velocity layer
    {
        AxEdgeEditor.Core.Model.ToneStructure.Pair12.Set(te.Tone, AxEdgeEditor.Core.Model.ToneStructure.Ring);
        AxEdgeEditor.Core.Model.ToneStructure.Pair34.Set(te.Tone, AxEdgeEditor.Core.Model.ToneStructure.XMod);
        AxEdgeEditor.Core.Model.ToneStructure.Switches[2].Set(te.Tone, 1);
        var key = AxEdgeEditor.Core.Model.PartialRange.Key;
        var vel = AxEdgeEditor.Core.Model.PartialRange.Velocity;
        key.Upper.Set(te.Tone, 59, 1);
        key.FadeUpper.Set(te.Tone, 6, 1);
        key.Lower.Set(te.Tone, 54, 3);
        key.FadeLower.Set(te.Tone, 6, 3);
        vel.Lower.Set(te.Tone, 90, 3);
        vel.FadeLower.Set(te.Tone, 20, 3);
        te.ShowStructureCommand.Execute(null);
        te.VisualPartial = 3;
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var structure = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.StructureControl>().FirstOrDefault(c => c.IsEffectivelyVisible);
        structure?.GetVisualAncestors().OfType<Avalonia.Controls.ScrollViewer>().FirstOrDefault()?.ScrollToHome();
        ToneShot("42k-tone-visual-structure");
        // clicking a partial's row opens its tab
        structure?.Click(structure.RowPoint(4));
        Console.WriteLine($"visual: structure opens partial {te.VisualPartial}, structure tab {te.IsStructure}");
        // ROUTING below: partials 1 and 3 through the MFX, partial 2 dry with its own sends
        te.ShowStructureCommand.Execute(null);
        var tone42 = te.Tone;
        AxEdgeEditor.Core.Model.ToneRouting.MfxSwitch.Set(tone42, 1);
        foreach (var n in new[] { 1, 2, 3 }) if (AxEdgeEditor.Core.Model.ToneRouting.ToMfx(tone42, n) != (n != 2)) AxEdgeEditor.Core.Model.ToneRouting.ToggleAssign(tone42, n);
        AxEdgeEditor.Core.Model.ToneRouting.ChorusSend.Set(tone42, 40, 2);
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        var routing = editor.GetVisualDescendants().OfType<AxEdgeEditor.App.Controls.RoutingControl>().FirstOrDefault(c => c.IsEffectivelyVisible);
        routing?.DragTo(2, AxEdgeEditor.App.Controls.RoutingControl.Bar.Reverb, routing.BarX(2, AxEdgeEditor.App.Controls.RoutingControl.Bar.Reverb, 90));
        routing?.GetVisualAncestors().OfType<Avalonia.Controls.ScrollViewer>().FirstOrDefault()?.ScrollToEnd();
        Console.WriteLine($"visual: routing P1 MFX {AxEdgeEditor.Core.Model.ToneRouting.ToMfx(tone42, 1)}, P2 reverb {AxEdgeEditor.Core.Model.ToneRouting.ReverbSend.Get(tone42, 2)}");
        ToneShot("42l-tone-visual-routing");
        te.RevertCommand.Execute(null);
        te.SelectPartialCommand.Execute(2);
    }
    te.IsVisual = false;
    ToneShot("42-tone-common");
    foreach (var (key, name) in new[] { ("OSC", "43-tone-osc"), ("FILTER", "44-tone-filter"), ("STEP LFO", "45-tone-step-lfo"),
                                        ("MATRIX CONTROL", "46-tone-matrix"), ("MFX", "47-tone-mfx"), ("AX-EDGE", "48-tone-ax-edge") })
    {
        te.SelectedSection = te.Sections.First(s => s.Key == key);
        ToneShot(name);
    }

    // wave browser for WAVE L of partial 1 (names of the virtual unit's made-up sample list)
    te.SelectedSection = te.Sections.First(s => s.Key == "OSC");
    Pump(Task.Delay(300));
    var waveCell = te.Rows.First(r => r.Parameter == WaveFields.Left).Cells[0];
    te.ShowWaveBrowser = async b =>
    {
        var w = new WaveBrowserWindow(b) { Width = 1000, Height = 640 };
        w.Show(editor);
        for (var i = 0; i < 300 && (b.IsReading || b.Banks.Count == 0); i++) await Task.Delay(10);
        ShotWindow(w, "43a-wave-browser");
        b.SelectedBank = b.Banks.First(x => x.Label == "INT-B");
        b.SelectedCategory = b.Categories.First(c => c.Category == AxEdgeEditor.Core.Model.WaveCategories.Piano);
        b.SelectedWave = b.Waves.First();
        ShotWindow(w, "43b-wave-browser-category");
        var pick = b.Result;
        w.Close();
        return pick;
    };
    Pump(waveCell.PickWaveCommand.ExecuteAsync(null));
    Console.WriteLine($"wave browser: P1 wave {WaveFields.Of(te.Tone, 1, false)}, R {WaveFields.Right.Get(te.Tone, 1)}, shown '{waveCell.WaveName}'");
    ToneShot("43c-tone-wave-picked");
    te.RevertCommand.Execute(null);

    // import from ZENOLOGY: a made-up bank built from this tone under other names and categories
    {
        var zen = AxEdgeEditor.Core.Tests.ZenologyFiles.Bank([.. new[] { ("Glass Pad", "Synth Pad/Strings"), ("Warm Strings", "Ensemble Strings"),
            ("Saw Lead", "Synth Lead"), ("Sub Bass", "Synth Bass"), ("INITIAL TONE", "No assign"), ("Bell Keys", "Bell") }.Select(x =>
        {
            var r = AxEdgeEditor.Core.Tests.ZenologyFiles.Named(AxEdgeEditor.Core.Files.ZenologyToneCodec.Encode(te.Tone), x.Item1);
            var category = Enumerable.Range(0, 50).FirstOrDefault(c => AxEdgeEditor.Core.Model.ToneCategories.Name(c) == x.Item2);
            AxEdgeEditor.Core.Tests.ZenologyFiles.Set(r, "Tone Common", "Category", category);
            return r;
        })]);
        var zenPath = Path.Combine(Path.GetTempPath(), "My sounds.bin");
        File.WriteAllBytes(zenPath, zen);
        te.ShowZenologyPicker = async picker =>
        {
            var w = new ZenologyPickerWindow(picker) { Width = 720, Height = 520 };
            w.Show(editor);
            picker.SelectedTone = picker.Tones.First(t => t.Name == "Saw Lead");
            ShotWindow(w, "43d-zenology-picker");
            var pick = picker.Result;
            w.Close();
            await Task.Yield();
            return pick;
        };
        Pump(te.ImportZenologyAsync(zenPath));
        File.Delete(zenPath);
        Console.WriteLine($"zenology: imported '{te.Name}', dirty {te.IsDirty}, status '{te.Status}'");
        ToneShot("43e-tone-zenology-imported");
        te.RevertCommand.Execute(null);
    }

    // partials: copy partial 1 over partial 3 (one undo step), then the window at its minimum width
    te.IsVisual = true;
    te.VisualPartial = 1;
    te.PreparePartialTools();
    te.PartialTarget = 3;
    te.CopyPartialCommand.Execute(null);
    te.VisualPartial = 3;
    Console.WriteLine($"partials: {te.Status} can undo {te.CanUndo}");
    ToneShot("43f-tone-partial-copied");
    te.UndoCommand.Execute(null);
    Console.WriteLine($"partials: after undo '{te.Status}', dirty {te.IsDirty}, can redo {te.CanRedo}");
    editor.Width = editor.MinWidth;
    ToneShot("43g-tone-min-width");
    editor.Width = 1280;
    // Tools…: import, copy / swap partials, save a copy into another slot (asked, not written)
    var toolsButton = editor.GetVisualDescendants().OfType<Avalonia.Controls.Button>().First(b => b.Name == "ToolsButton");
    te.ToneNameOf = n => vm.Library is { } lib && n <= lib.Tones.Count ? lib.Tones[n - 1].Name : null;
    toolsButton.Flyout?.ShowAt(toolsButton);
    te.CopyTarget = 12;
    te.SaveCopyCommand.Execute(null);
    Console.WriteLine($"save copy: {te.SaveCopyLabel}, confirming {te.IsConfirmingCopy}: {te.SaveCopyConfirm}");
    ToneShot("43h-tone-tools");
    te.CancelSaveCopyCommand.Execute(null);
    toolsButton.Flyout?.Hide();
    te.RevertCommand.Execute(null);
    // INITIALIZE: partial 2 back to the initial values, then the whole tone (both undoable, nothing written)
    te.IsVisual = true;
    te.VisualPartial = 2;
    te.PreparePartialTools();
    te.InitPartialCommand.Execute(null);
    Console.WriteLine($"init: {te.Status} dirty {te.IsDirty}");
    ToneShot("43k-tone-partial-initialized");
    te.RevertCommand.Execute(null);
    te.InitToneCommand.Execute(null);
    te.VisualPartial = 1;
    Console.WriteLine($"init: {te.Status} name '{te.Tone.Name.Trim()}'");
    ToneShot("43l-tone-initialized");
    te.RevertCommand.Execute(null);

    // live edit: cutoff of partial 1 goes to Temporary Tone 1, the user tone stays as it was until Save
    var cutoff = AxEdgeEditor.Core.Model.ToneParameters.All.Single(p => p.Section == "FILTER" && p.Label == "CUTOFF");
    te.IsAuditioning = true;
    Pump(Task.Delay(400));
    te.SelectedSection = te.Sections.First(s => s.Key == "FILTER");
    var newCutoff = cutoff.Get(te.Tone, 1) == 600 ? 601 : 600;
    te.Rows.First(r => r.Parameter == cutoff).Cells[0].Text = newCutoff.ToString();
    Pump(Task.Delay(400));
    var heard = cutoff.Get(vm.Session!.ReadTemporaryTone(1), 1);
    var stored = cutoff.Get(vm.Session.ReadTone(number, fromUnit: true), 1);
    Console.WriteLine($"tone editor: T{number:000} '{te.Name}', dirty {te.IsDirty}, temporary tone cutoff {heard} (set {newCutoff}), stored {stored}; status '{te.Status}'");
    ToneShot("49-tone-edited-live");

    te.Name = "Edited " + te.Name;
    Pump(te.SaveCommand.ExecuteAsync(null));
    var after = vm.Session.ReadTone(number, fromUnit: true);
    Console.WriteLine($"tone editor: saved → stored cutoff {cutoff.Get(after, 1)}, name '{after.Name.Trim()}', library '{vm.Library!.Tones[number - 1].Name.Trim()}', dirty {te.IsDirty}; status '{te.Status}'");
    te.IsAuditioning = false;
    Pump(Task.Delay(300));
    Console.WriteLine($"tone editor: part 1 plays {vm.Session.ReadTemporaryProgram().Parts[0].Tone} after playing stopped");
    editor.Close();
    Dispatcher.UIThread.RunJobs();
}

if (Environment.GetEnvironmentVariable("AXEDGE_SHOTS") == "tone")
{
    ToneShots();
    window.Close();
    Dispatcher.UIThread.RunJobs();
    return;
}

Shot("01-program-parts");

vm.Editor!.SelectedPart = vm.Editor.Parts[1];
Shot("02-program-part2");

// part 4 plays a preset: its name and category on the tone button, then the tone browser on that preset
vm.Editor.SelectedPart = vm.Editor.Parts[3];
Shot("13-part-tone-button");
void ShotWindow(Avalonia.Controls.Window w, string name)
{
    for (var i = 0; i < 5; i++)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }
    var frame = w.CaptureRenderedFrame();
    var path = Path.Combine(outDir, name + ".png");
    frame?.Save(path);
    Console.WriteLine(frame is null ? $"{name}: no frame" : $"saved {Path.GetFullPath(path)}");
}
var browserVm = vm.Editor.Parts[3].CreateToneBrowser();
var browser = new ToneBrowserWindow(browserVm);
_ = browser.ShowDialog<AxEdgeEditor.Core.Model.ToneRef?>(window);
Pump(Task.Delay(300));
ShotWindow(browser, "41-tone-browser-preset");
// user tones, one category, a search
browserVm.SelectedLibrary = browserVm.Libraries[0];
browserVm.SelectedCategory = browserVm.Categories.FirstOrDefault(c => c.Count > 0 && c.Category is not null and not 0) ?? browserVm.Categories[0];
Pump(Task.Delay(100));
ShotWindow(browser, "42-tone-browser-user-category");
browserVm.SelectedCategory = browserVm.Categories[0];
browserVm.Search = "lead";
browserVm.SelectedTone = browserVm.Tones.FirstOrDefault();
Pump(Task.Delay(100));
ShotWindow(browser, "43-tone-browser-search");
// the tones of an installed expansion (the virtual unit's made-up Demo Expansion)
if (browserVm.Libraries.FirstOrDefault(l => l.Kind == AxEdgeEditor.Core.Model.ToneLibraryKind.Expansion) is { } expansion)
{
    var search = browserVm.Search;
    browserVm.Search = "";
    browserVm.SelectedLibrary = expansion;
    browserVm.SelectedCategory = browserVm.Categories[0];
    browserVm.SelectedTone = browserVm.Tones.ElementAtOrDefault(1);
    Pump(Task.Delay(100));
    ShotWindow(browser, "43i-tone-browser-expansion");
    var expansionPick = browserVm.SelectedTone?.Ref;
    browserVm.SelectedLibrary = browserVm.Libraries[0];
    browserVm.Search = search;
    browserVm.SelectedTone = browserVm.Tones.FirstOrDefault();
    if (expansionPick is { } exp)
    {
        var part = vm.Editor.Parts[1];
        var previousTone = part.Tone;
        var selected = vm.Editor.SelectedPart;
        part.Tone = exp;
        vm.Editor.SelectedPart = part;
        Pump(Task.Delay(100));
        Shot("43j-part-expansion-tone");
        part.Tone = previousTone;
        vm.Editor.SelectedPart = selected;
    }
}
else Console.WriteLine("tone browser: no expansion library (expansion tones not read yet)");
// "Use tone": the pick goes through the part's setter (one undo step, live edit)
var before = vm.Editor.Parts[3].Part.Tone;
if (browserVm.SelectedTone is { } pick)
{
    browser.Close(pick.Ref);
    Pump(Task.Delay(100));
    vm.Editor.Parts[3].Tone = pick.Ref;
}
else browser.Close(null);
Console.WriteLine($"tone browser: part 4 {before} -> {vm.Editor.Parts[3].Part.Tone}, can undo {vm.Editor.CanUndo}");
Shot("44-part-tone-picked");
// "Edit tone" under the part's tone opens that user tone in its own editor window
if (vm.Editor.Parts[3].ShowEditTone)
{
    vm.Editor.Parts[3].EditToneCommand.Execute(null);
    ToneEditorWindow? partTone = null;
    for (var i = 0; i < 3000 && partTone is null; i++)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(10);
        partTone = window.OwnedWindows.OfType<ToneEditorWindow>().FirstOrDefault();
    }
    Console.WriteLine($"edit tone from part: {(partTone?.DataContext as ToneEditorViewModel)?.NumberLabel ?? "no window"} for {vm.Editor.Parts[3].Part.Tone}");
    partTone?.Close();
    Dispatcher.UIThread.RunJobs();
}
vm.Editor.UndoCommand.Execute(null);
Console.WriteLine($"after undo: part 4 {vm.Editor.Parts[3].Part.Tone}");
vm.Editor.SelectedPart = vm.Editor.Parts[1];

vm.Editor.ShowTabCommand.Execute("controllers");
Shot("03-program-controllers");

vm.Editor.ShowTabCommand.Execute("effects");
Shot("06-program-effects");

vm.Editor.Effects.Selected = vm.Editor.Effects.CarrierMfx;
Shot("06b-program-effects-carrier");

vm.Editor.Effects.Selected = vm.Editor.Effects.Reverb;
Shot("07-program-effects-reverb");

vm.Editor.ShowTabCommand.Execute("eq");
vm.Editor.Eq.Parts[0].LowGain = 6;
vm.Editor.Eq.Parts[0].MidGain = -5;
vm.Editor.Eq.Parts[0].MidQ = 2;
Shot("08-program-eq");

vm.Editor.ShowTabCommand.Execute("arp");
var arp = vm.Editor.Arpeggio;
arp.Switch = false;
Shot("22-program-arpeggio-off");
arp.Switch = true;
arp.Motif = 2;           // up & down
arp.Grid = 3;            // 1/16
arp.OctaveRange = 1;
arp.Duration = 70;
arp.ShuffleRate = 62;
arp.VelocityReal = false;
arp.VelocityValue = 96;
vm.Editor.Parts[0].ArpeggioSwitch = true;
vm.Editor.Tempo = 128;   // the top bar and the tab show the same tempo
Console.WriteLine($"arp: tab tempo {arp.Tempo}, block [{string.Join(",", vm.Editor.Program.Arpeggio.Block.Data)}], parts on {arp.PartsOn}, notes {arp.PreviewNotes.Count}");
Shot("23-program-arpeggio");
vm.Editor.ShowTabCommand.Execute("vocoder");
var voc = vm.Editor.Vocoder;
Shot("24-program-vocoder-as-loaded");
voc.Switch = true;
voc.Envelope = 1;
voc.Level = 110;
voc.CarrierLevel = 100;
voc.MicSens = 90;
voc.MicMixLevel = 20;
voc.MicHpf = 7;
vm.Editor.Carrier.IsOn = true;
vm.Editor.Carrier.SetKeyRange(36, 72);
Console.WriteLine($"vocoder: inspector is carrier {vm.Editor.InspectorPart == vm.Editor.Carrier}, block [{string.Join(",", vm.Editor.Program.Vocoder.Block.Data)}], carrier '{vm.Editor.Carrier.ToneName}' {vm.Editor.Carrier.RangeLabel}, warning '{voc.Warning}'");
Shot("25-program-vocoder");
vm.Editor.ShowTabCommand.Execute("eq");
Console.WriteLine($"vocoder: back on EQ the inspector is part {vm.Editor.InspectorPart?.Number}");

// opening a program: shown from the library at once, checked against the unit, refreshed when it changed there
var slot5 = vm.Library!.Programs[4];
var realName5 = slot5.Name;
slot5.Data.Name = "Cached old name";
var openTask = vm.OpenProgramAsync(5);
var verifyingShown = vm.Editor?.Number == 5 && vm.Editor.IsVerifying && vm.Editor.Name == "Cached old name";
Pump(openTask);
Console.WriteLine($"open: shown from cache while verifying {verifyingShown}, after check '{vm.Editor?.Name}' (unit '{realName5}'), editable {vm.Editor?.IsEditable}, message '{vm.Message}'");
vm.Message = null;
Pump(vm.OpenProgramAsync(1));

// update check: the real GitHub answer once, then a simulated newer release for the dialog and the sidebar
using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) })
{
    var latest = Pump2(AxEdgeEditor.Core.Updates.ReleaseCheck.FetchLatestAsync(http));
    Console.WriteLine($"update: GitHub latest {latest?.Tag ?? "none"} -> {latest?.Url}");
}
vm.ShowUpdate(new AxEdgeEditor.Core.Updates.ReleaseInfo(new Version(9, 9, 0), "v9.9.0", AxEdgeEditor.Core.Updates.ReleaseCheck.ReleasesPage));
for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
var updateDialog = window.OwnedWindows.OfType<UpdateDialog>().FirstOrDefault();
updateDialog?.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "38-update-dialog.png"));
updateDialog?.Close();
Console.WriteLine($"update: dialog shown {updateDialog is not null}, sidebar '{vm.UpdateLabel}' visible {vm.HasUpdate}");
Shot("39-update-sidebar");

// unsaved changes: Stay keeps the program, Discard drops the edits, Save writes them first
var answer = UnsavedChoice.Stay;
var asked = 0;
vm.ConfirmUnsaved = _ => { asked++; return Task.FromResult(answer); };
vm.Editor!.Parts[0].Level = 77;
Pump(vm.OpenProgramAsync(2));
var stayed = vm.Editor.Number == 1 && vm.Editor.IsDirty;
answer = UnsavedChoice.Discard;
Pump(vm.OpenProgramAsync(2));
var discarded = vm.Editor.Number == 2;
vm.Editor.Parts[0].Level = 66;
answer = UnsavedChoice.Save;
Pump(vm.OpenProgramAsync(3));
var savedLevel = vm.Session!.ReadProgram(2).Parts[0].Level;
Console.WriteLine($"unsaved: asked {asked}x, stay kept P001 {stayed}, discard opened P002 {discarded}, save wrote P002 level {savedLevel} and opened P{vm.Editor.Number:000}");
vm.ConfirmUnsaved = null;
var dialog = new UnsavedChangesDialog(new UnsavedPrompt(Localization.Format(AxEdgeEditor.App.Resources.Strings.UnsavedProgram, "P012", "Radioactive", 3), true));
dialog.Show(window);
for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
dialog.CaptureRenderedFrame()?.Save(Path.Combine(outDir, "33-unsaved-dialog.png"));
dialog.Close();
// undo / redo: one quick action = one step; undo back to the loaded state clears "unsaved"
Pump(vm.OpenProgramAsync(4));
var level4 = vm.Editor!.Parts[0].Level;
vm.Editor.Parts[0].Level = 12;
Thread.Sleep(1100);
vm.Editor.Parts[1].SetKeyRange(40, 52);
var stepsAfterEdits = vm.Editor.History.UndoCount;
Shot("34-undo-available");
vm.UndoCommand.Execute(null);
var afterOneUndo = (vm.Editor.Parts[1].KeyLow, vm.Editor.Parts[0].Level);
vm.UndoCommand.Execute(null);
var cleanAfterUndo = !vm.Editor.IsDirty && vm.Editor.Parts[0].Level == level4;
vm.RedoCommand.Execute(null);
Console.WriteLine($"undo: steps {stepsAfterEdits}, after 1 undo key low {afterOneUndo.Item1} level {afterOneUndo.Item2}, clean after 2 undos {cleanAfterUndo}, redo level {vm.Editor.Parts[0].Level}, can redo {vm.Editor.CanRedo}");
vm.Editor.RevertCommand.Execute(null);
// keyboard shortcuts, pressed for real on the window
var commandKey = OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;
void Press(Avalonia.Input.Key key, Avalonia.Input.RawInputModifiers mods = Avalonia.Input.RawInputModifiers.None)
{
    window.KeyPress(key, mods, Avalonia.Input.PhysicalKey.None, null);
    window.KeyRelease(key, mods, Avalonia.Input.PhysicalKey.None, null);
    for (var i = 0; i < 100 && vm.IsBusy; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(10); }
    Dispatcher.UIThread.RunJobs();
}
Pump(vm.OpenProgramAsync(6));
window.Focus();
Press(Avalonia.Input.Key.PageDown);
var afterPgDn = vm.Editor!.Number;
Press(Avalonia.Input.Key.PageUp);
var afterPgUp = vm.Editor!.Number;
Press(Avalonia.Input.Key.D2, commandKey);
var pageAfterCtrl2 = vm.Page;
Press(Avalonia.Input.Key.D1, commandKey);
vm.Editor.Parts[0].Level = 55;
Press(Avalonia.Input.Key.S, commandKey);
Pump(Task.Run(async () => { for (var i = 0; i < 200 && vm.Editor.IsDirty; i++) await Task.Delay(20); }));
Console.WriteLine($"keys: PgDn P{afterPgDn:000}, PgUp P{afterPgUp:000}, cmd+2 page '{pageAfterCtrl2}', cmd+1 page '{vm.Page}', cmd+S saved {!vm.Editor.IsDirty} (unit level {vm.Session!.ReadProgram(6).Parts[0].Level})");
Pump(vm.OpenProgramAsync(1));
// played notes: the virtual unit "plays" a chord; the zones show which parts sound
if (vm.Session?.VirtualUnit is { } unit)
{
    vm.Editor!.ShowTabCommand.Execute("parts");
    unit.Play(48, 100);
    unit.Play(64, 40);
    unit.Play(72, 110);
    Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"played: {string.Join(", ", vm.Editor.PlayedNotes.OrderBy(n => n.Key).Select(n => $"{n.Key}/{n.Value}"))}, version {vm.Editor.PlayedVersion}");
    Shot("35-played-notes");
    foreach (var n in new[] { 48, 64, 72 }) unit.Play(n, 0);
    Dispatcher.UIThread.RunJobs();
    Console.WriteLine($"played after release: {vm.Editor.PlayedNotes.Count}");
}
// copy from another program: MFX + EQ of part 2 of P012 into part 1, the arpeggio of P003
Pump(vm.OpenProgramAsync(8));
var copy = vm.Editor!.CopyFrom;
vm.Editor.IsCopyOpen = true;
copy.Source = copy.Sources.First(o => o.Number == 12);
copy.FromPart = 1; copy.ToPart = 0; copy.Mfx = true; copy.Eq = true; copy.Arpeggio = false;
Shot("36-copy-from-panel");
Pump(copy.CopyCommand.ExecuteAsync(null));
var p12 = vm.Session!.ReadProgram(12);
var mfxSame = p12.Block("Program MFX 2").Data.AsSpan().SequenceEqual(vm.Editor.Program.Block("Program MFX 1").Data);
var eqSame = p12.Block("Program EQ 2").Data.AsSpan().SequenceEqual(vm.Editor.Program.Block("Program EQ 1").Data);
Console.WriteLine($"copy: MFX 2 of P012 -> MFX 1 {mfxSame}, EQ {eqSame}, dirty {vm.Editor.IsDirty} ({vm.Editor.ChangeCount} values), status '{copy.Status}'");
Shot("37-copy-from-done");
vm.Editor.RevertCommand.Execute(null);
Pump(vm.OpenProgramAsync(1));

vm.NavigateCommand.Execute("system");
var sys = (SystemViewModel)vm.CurrentPage!;
Pump(Task.Run(async () => { while (!sys.IsLoaded && sys.Status is null) await Task.Delay(20); }));
Console.WriteLine($"system: loaded {sys.IsLoaded}, status '{sys.Status}', tune {sys.MasterTuneLabel}, tempo {sys.Tempo}");
Shot("26-system-general");
sys.MasterTune = 25;
sys.VelocityCurve = 2;
sys.NoiseSuppressorSwitch = true;
sys.ShowTabCommand.Execute("controllers");
sys.Controllers[5].Function = 112; // button 1: ARP SW
Shot("27-system-controllers");
sys.ShowTabCommand.Execute("midi");
Shot("28-system-midi");
sys.ShowTabCommand.Execute("eq");
sys.EqSwitch = true;
sys.EqBands[0].Gain = 4;
sys.EqBands[2].Gain = -6;
sys.EqBands[4].Gain = 3;
Shot("29-system-master-eq");
sys.ShowTabCommand.Execute("comp");
Shot("30-system-master-comp");
sys.ShowTabCommand.Execute("effects");
Shot("31-system-effects");
sys.ShowTabCommand.Execute("general");
sys.SaveCommand.Execute(null);
Shot("32-system-confirm");
Pump(sys.ConfirmSaveCommand.ExecuteAsync(null));
var unitSystem = vm.Session!.ReadSystem();
Console.WriteLine($"system: after write status '{sys.Status}', dirty {sys.IsDirty}, unit tune {unitSystem.Common.MasterTune}, curve {unitSystem.Control.VelocityCurve}, button 1 {unitSystem.Control.ButtonFunction(1)}, eq {unitSystem.MasterEq.Switch}");

vm.NavigateCommand.Execute("library");
Shot("04-library");

var connectionButton = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(window, "ConnectionButton")!;
connectionButton.Flyout!.ShowAt(connectionButton);
Pump(Task.Delay(300));
Shot("09-connection-menu");
connectionButton.Flyout.Hide();

vm.NavigateCommand.Execute("program");
vm.Editor.ShowTabCommand.Execute("parts");
vm.Editor.Parts[1].SetKeyRange(36, 62);
vm.Editor.Parts[0].Level = 90;
Shot("05-program-edited");

// A/B: live edit on, Ctrl+B plays the saved version (editing paused), Ctrl+B again back to the edits
vm.Editor.LiveEdit = true;
Pump(Task.Delay(300));
vm.CompareShortcutCommand.Execute(null);
Pump(Task.Delay(300));
var abSaved = vm.Editor.IsPlayingSaved && !vm.Editor.IsEditable;
Shot("40-program-ab");
vm.CompareShortcutCommand.Execute(null);
Pump(Task.Delay(300));
Console.WriteLine($"a/b: saved version playing {abSaved}, back to edits {!vm.Editor.IsPlayingSaved && vm.Editor.IsEditable}, still dirty {vm.Editor.IsDirty}");
vm.Editor.LiveEdit = false;

Pump(vm.Editor.SaveCommand.ExecuteAsync(null));
Console.WriteLine($"save status: {vm.Editor.Status}; dirty after save: {vm.Editor.IsDirty}");
Shot("11-program-saved");

// backups: list, pick a program, ask for the restore confirmation (not confirmed)
vm.NavigateCommand.Execute("backups");
var backups = (BackupsViewModel)vm.CurrentPage!;
backups.SelectedEntry = backups.Entries.Skip(4).FirstOrDefault();
backups.TargetSlot = 7;
backups.RestoreCommand.Execute(null);
Shot("14-backups");
// the backup's user tones: same restore bar, slots T001–T256 (asked, not confirmed)
backups.ShowTonesCommand.Execute(null);
backups.SelectedEntry = backups.Entries.Skip(2).FirstOrDefault();
backups.TargetSlot = 9;
backups.RestoreCommand.Execute(null);
Console.WriteLine($"backups: tones tab {backups.TonesTab}, {backups.RestoreLabel}, confirming {backups.IsConfirming}");
Shot("14b-backups-tones");
backups.CancelRestoreCommand.Execute(null);
backups.ShowProgramsCommand.Execute(null);

// background library refresh: make one name in the library stale, the refresh must bring back the unit's name
var staleSlot = vm.Library!.Programs[2];
var realName = staleSlot.Name;
staleSlot.Data.Name = "Stale name";
vm.ProgramList[2].Name = "Stale name";
var syncTime = System.Diagnostics.Stopwatch.StartNew();
Pump(vm.RefreshLibraryFromUnitAsync(), 300);
var cached = AxEdgeEditor.App.Services.LibraryCache.Load();
Console.WriteLine($"cache: {cached?.Programs.Count} programs, P003 '{cached?.Programs[2].Name}', P001 parts on {cached?.Programs[0].Data.Parts.Count(p => p.KeyboardSwitch)}, tones {cached?.Tones.Count(t => t.Name.Length > 0)}");
Console.WriteLine($"sync: {vm.StatusBar.Text}; P003 '{vm.ProgramList[2].Name}' (unit '{realName}') in {syncTime.Elapsed.TotalSeconds:0.0} s; cache {File.Exists(Environment.GetEnvironmentVariable("AXEDGE_CACHE"))}");

// library: the unit next to a PC library (kept in a temporary folder), drag and drop through the view-model
vm.NavigateCommand.Execute("library");
var lib = ((LibraryViewModel)vm.CurrentPage!).Programs;
Shot("15-library-empty-side");
lib.NewLibraryCommand.Execute(null);
foreach (var slot in new[] { 1, 9, 11, 15 })
    Pump(lib.Drop(DragList.Device, slot, DragList.Side, lib.SideRows.Count + 1, DropMode.End, copy: false));
lib.SideName = "Koncert Lucerna 2026";
Pump(lib.Drop(DragList.Side, 3, DragList.Device, 316, DropMode.Before, copy: false)); // insert, shifting down to the end
lib.SelectedDevice = lib.DeviceRows[315];
Pump(lib.Drop(DragList.Device, 5, DragList.Device, 2, DropMode.Before, copy: false)); // move within the unit
lib.Preview(DragList.Side, 2, DragList.Device, 4, DropMode.Onto, copy: false); // a drag in progress: replace P004
Shot("16-library-two-panes");
lib.ClearIndicators();
Pump(lib.ApplyCommand.ExecuteAsync(null));
Shot("17-library-confirm");
var p7Planned = lib.DeviceRows[315].Name;
Pump(lib.ConfirmApplyCommand.ExecuteAsync(null), 180);
Console.WriteLine($"library: {vm.StatusBar.Text}; P316 now '{vm.ProgramList[315].Name}' (planned '{p7Planned}'); PC library has {lib.SideRows.Count}");
var tonesTab = (LibraryViewModel)vm.CurrentPage!;
tonesTab.ShowTabCommand.Execute("tones");
tonesTab.Tones.SelectedTone = tonesTab.Tones.Tones.FirstOrDefault(t => t.UsedIn.Count > 1) ?? tonesTab.Tones.Tones[0];
Shot("19-library-tones");
vm.NavigateCommand.Execute("program");

// status bar: an operation with known progress, then the history of finished ones
var busy = vm.StatusBar.Begin(Localization.Format(AxEdgeEditor.App.Resources.Strings.StLoadingProgram, "P012"));
busy.Report(14, 25);
Pump(Task.Delay(100));
Shot("20-status-busy");
busy.Complete("done");
Pump(Task.Delay(100));
var historyButton = window.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
    .FirstOrDefault(b => b.Content as string == AxEdgeEditor.App.Resources.Strings.StHistory);
historyButton?.Flyout?.ShowAt(historyButton);
Pump(Task.Delay(300));
Shot("21-status-history");
historyButton?.Flyout?.Hide();

// switch the language at runtime: same view-model, rebuilt window, unsaved edits kept
vm.Editor.Parts[0].Level = 80;
vm.Language = Localization.Languages.First(l => l.Code != lang);
var old = window;
window = new MainWindow { DataContext = vm, Width = 1440, Height = 900 };
window.Show();
old.CloseKeepingViewModel();
Console.WriteLine($"language {Localization.Current}: dirty {vm.Editor.IsDirty}, label {vm.Editor.DirtyLabel}, connection {vm.ConnectionLabel}");
Shot("12-language-switched");

window.Close();
Dispatcher.UIThread.RunJobs();
