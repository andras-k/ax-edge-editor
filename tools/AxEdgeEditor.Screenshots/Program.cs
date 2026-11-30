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

Shot("01-program-parts");

vm.Editor!.SelectedPart = vm.Editor.Parts[1];
Shot("02-program-part2");

// part 4 plays a preset: its name, category and the preset tone picker
vm.Editor.SelectedPart = vm.Editor.Parts[3];
var toneCombos = window.GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>()
    .Where(c => c.ItemsSource == vm.Editor.Parts[3].FilteredToneOptions).ToList();
Dispatcher.UIThread.RunJobs();
toneCombos = window.GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>()
    .Where(c => c.ItemsSource is IEnumerable<ToneOption>).ToList();
if (toneCombos.FirstOrDefault() is { } toneCombo) toneCombo.IsDropDownOpen = true;
Pump(Task.Delay(300));
Shot("13-part-preset-picker");
if (toneCombos.FirstOrDefault() is { } open) open.IsDropDownOpen = false;
vm.Editor.SelectedPart = vm.Editor.Parts[1];

vm.Editor.ShowTabCommand.Execute("controllers");
Shot("03-program-controllers");

vm.Editor.ShowTabCommand.Execute("effects");
Shot("06-program-effects");

vm.Editor.Effects.Selected = vm.Editor.Effects.Reverb;
Shot("07-program-effects-reverb");

vm.Editor.ShowTabCommand.Execute("eq");
vm.Editor.Eq.Parts[0].LowGain = 6;
vm.Editor.Eq.Parts[0].MidGain = -5;
vm.Editor.Eq.Parts[0].MidQ = 2;
Shot("08-program-eq");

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

// library: rearrange on the virtual unit (memory only)
vm.NavigateCommand.Execute("library");
var lib = (LibraryViewModel)vm.CurrentPage!;
lib.StartArrangingCommand.Execute(null);
lib.SelectedProgram = lib.Programs[4];
lib.TargetSlot = 2;
lib.MoveToCommand.Execute(null);
lib.SelectedProgram = lib.Programs[9];
lib.TargetSlot = 12;
lib.SwapWithCommand.Execute(null);
lib.ApplyCommand.Execute(null);
Shot("15-library-arrange");
var p2Before = lib.Programs[1].Name;
Pump(lib.ConfirmApplyCommand.ExecuteAsync(null));
Console.WriteLine($"arrange: {lib.ArrangeStatus}; P002 now '{vm.ProgramList[1].Name}' (planned '{p2Before}')");
Shot("16-library-arranged");
vm.NavigateCommand.Execute("program");

// status bar: an operation with known progress, then the history of finished ones
var busy = vm.StatusBar.Begin(Localization.Format(AxEdgeEditor.App.Resources.Strings.StLoadingProgram, "P012"));
busy.Report(14, 25);
Pump(Task.Delay(100));
Shot("17-status-busy");
busy.Complete("done");
Pump(Task.Delay(100));
var historyButton = window.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
    .FirstOrDefault(b => b.Content as string == AxEdgeEditor.App.Resources.Strings.StHistory);
historyButton?.Flyout?.ShowAt(historyButton);
Pump(Task.Delay(300));
Shot("18-status-history");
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
