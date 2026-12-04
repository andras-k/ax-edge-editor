using System;
using System.Collections.Generic;
using System.Globalization;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// Every program parameter the editor shows, for the list of unsaved changes: grouped like the tabs, named like the
/// controls (in the UI language), and with values read the way the editor shows them – notes, dB, Hz, tone and effect
/// names. Offsets follow <see cref="ProgramData"/> (MIDI Implementation); bytes not listed here show up as "other data".
/// </summary>
public static class ProgramFields
{
    public static IReadOnlyList<ParameterField> Build(Library library, EffectCatalog catalog)
    {
        var list = new List<ParameterField>();
        AddCommon(list);
        for (var p = 1; p <= ProgramData.PartCount; p++)
        {
            var section = Localization.Format(Strings.ChgPart, p);
            AddTone(list, $"Program Tone {p}", section, library);
            AddZone(list, $"Program Zone {p}", section);
        }
        for (var p = 1; p <= ProgramData.PartCount; p++)
            AddMfx(list, $"Program MFX {p}", Localization.Format(Strings.EffPartMfx, p), catalog);
        AddMfx(list, "Program IFX", "IFX", catalog);
        AddChorus(list, catalog);
        AddReverb(list, catalog);
        for (var p = 1; p <= ProgramData.PartCount; p++)
            AddEq(list, $"Program EQ {p}", Localization.Format(Strings.ChgPartEq, p));
        AddArpeggio(list);
        AddVocoder(list);
        AddTone(list, "Program Tone 5", Strings.VocCarrierTitle, library);
        AddMfx(list, AxEdgeLayout.CarrierMfx, Strings.EffCarrierMfx, catalog);
        AddZone(list, "Program Zone 5", Strings.VocCarrierTitle);
        AddEq(list, "Program EQ 5", Strings.ChgCarrierEq);
        return list;
    }

    // ---- value formats ----

    private static string Number(int v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Signed(int v) => v > 0 ? "+" + Number(v) : Number(v);
    private static string OnOff(int v) => v != 0 ? Strings.On : Strings.Off;
    private static string Percent(int v) => $"{v} %";
    private static string Db(int v) => Signed(v) + " dB";
    private static string Pan(int v) => v == 0 ? "C" : v < 0 ? $"L{-v}" : $"R{v}";
    private static string Source(int v) => v == 0 ? "Program" : Strings.NavSystem;
    private static Func<int, string> From(IReadOnlyList<string> options) => v => v >= 0 && v < options.Count ? options[v] : Number(v);

    private static void Value(List<ParameterField> list, string block, int offset, string section, string label, Func<int, string> format, int length = 1) =>
        list.Add(ParameterField.Value(block, offset, section, label, format, length));

    // ---- blocks ----

    private static void AddCommon(List<ParameterField> list)
    {
        const string block = "Program Common";
        var program = Strings.NavProgram;
        list.Add(new(block, 0x00, 16, program, (_, _) => Strings.ChgName, b => $"“{b.GetAscii(0x00, 16).TrimEnd()}”"));
        Value(list, block, 0x10, program, "Level", Number);
        Value(list, block, 0x11, program, Strings.ArpTempo, v => $"{v} BPM", length: 2);
        Value(list, block, 0x13, program, Strings.ChgChorusSource, Source);
        Value(list, block, 0x14, program, Strings.ChgReverbSource, Source);

        var controllers = Strings.TabControllers;
        Value(list, block, 0x26, controllers, Localization.Format(Strings.ChgFunction, Strings.CtrlRibbonPosition), From(ControllerFunctions.RibbonPosition));
        Value(list, block, 0x27, controllers, Localization.Format(Strings.ChgFunction, Strings.CtrlRibbonPressure), From(ControllerFunctions.Continuous));
        Value(list, block, 0x28, controllers, Localization.Format(Strings.ChgSource, "Ribbon"), Source);
        Value(list, block, 0x24, controllers, Localization.Format(Strings.ChgFunction, "Mod bar"), From(ControllerFunctions.Continuous));
        Value(list, block, 0x25, controllers, Localization.Format(Strings.ChgSource, "Mod bar"), Source);
        Value(list, block, 0x29, controllers, Localization.Format(Strings.ChgFunction, "Knob"), From(ControllerFunctions.Continuous));
        Value(list, block, 0x2A, controllers, Localization.Format(Strings.ChgSource, "Knob"), Source);
        Value(list, block, 0x2B, controllers, Localization.Format(Strings.ChgFunction, Strings.CtrlPedal), From(ControllerFunctions.Continuous));
        Value(list, block, 0x2C, controllers, Strings.SysPedalPolarity, From(SystemViewModel.PolarityOptions));
        Value(list, block, 0x2D, controllers, Localization.Format(Strings.ChgSource, Strings.CtrlPedal), Source);
        for (var b = 1; b <= 7; b++)
        {
            var name = Localization.Format(Strings.CtrlButton, b);
            Value(list, block, 0x15 + b - 1, controllers, Localization.Format(Strings.ChgFunction, name), From(ControllerFunctions.Button));
            Value(list, block, 0x1C + b - 1, controllers, Localization.Format(Strings.ChgMode, name), From(SystemControllerModes));
        }
        Value(list, block, 0x23, controllers, Localization.Format(Strings.ChgSource, Strings.ChgButtons), Source);
    }

    private static readonly string[] SystemControllerModes = ["Latch", "Momentary"];
    private static readonly string[] OutputOptions = ["DRY", "IFX"];
    private static readonly string[] ScaleNotes = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    private static void AddTone(List<ParameterField> list, string block, string section, Library library)
    {
        list.Add(new(block, 0x00, 3, section, (_, _) => Strings.ChgTone, b =>
        {
            var tone = new ToneRef(b.Get(0x00), b.Get(0x01), b.Get(0x02));
            var name = library.ToneDisplayName(tone);
            return name == tone.ToString() ? name : $"{tone}  {name}";
        }));
        Value(list, block, 0x03, section, "Level", Number);
        Value(list, block, 0x04, section, "Pan", v => Pan(v - 64));
        Value(list, block, 0x15, section, "Octave", v => Signed(v - 64));
        Value(list, block, 0x05, section, "Coarse", v => Signed(v - 64));
        Value(list, block, 0x06, section, "Fine", v => Signed(v - 64));
        Value(list, block, 0x17, section, "Chorus send", Number);
        Value(list, block, 0x18, section, "Reverb send", Number);
        Value(list, block, 0x19, section, Strings.ChgOutput, From(OutputOptions));
        Value(list, block, 0x1D, section, Strings.EffToneMfx, OnOff);
        Value(list, block, 0x07, section, "Mono / Poly", From(PartViewModel.MonoPolyOptions));
        Value(list, block, 0x08, section, "Legato", From(PartViewModel.OffOnToneOptions));
        Value(list, block, 0x1C, section, "Unison", From(PartViewModel.OffOnToneOptions));
        Value(list, block, 0x09, section, "Bend range", From(PartViewModel.BendRangeOptions));
        Value(list, block, 0x0A, section, "Portamento", From(PartViewModel.OffOnToneOptions));
        Value(list, block, 0x0B, section, Strings.ChgPortamentoTime, v => v == 128 ? "Tone" : Number(v), length: 2);
        Value(list, block, 0x0D, section, "Cutoff", v => Signed(v - 64));
        Value(list, block, 0x0E, section, "Resonance", v => Signed(v - 64));
        Value(list, block, 0x0F, section, "Attack", v => Signed(v - 64));
        Value(list, block, 0x10, section, "Decay", v => Signed(v - 64));
        Value(list, block, 0x11, section, "Release", v => Signed(v - 64));
        for (var n = 0; n < 12; n++)
            Value(list, block, 0x20 + n, section, Localization.Format(Strings.ChgScaleTune, ScaleNotes[n]), v => Signed(v - 64) + " cent");
    }

    private static void AddZone(List<ParameterField> list, string block, string section)
    {
        Value(list, block, 0x00, section, Strings.ChgPartOn, OnOff);
        Value(list, block, 0x02, section, Strings.ChgKeyLow, Notes.Name);
        Value(list, block, 0x03, section, Strings.ChgKeyHigh, Notes.Name);
        Value(list, block, 0x04, section, Strings.ChgKeyFadeLow, Number);
        Value(list, block, 0x05, section, Strings.ChgKeyFadeHigh, Number);
        Value(list, block, 0x06, section, Strings.VelocityFrom, Number);
        Value(list, block, 0x07, section, Strings.VelocityTo, Number);
        Value(list, block, 0x08, section, Strings.ChgVelocityFadeLow, Number);
        Value(list, block, 0x09, section, Strings.ChgVelocityFadeHigh, Number);
        Value(list, block, 0x01, section, Strings.ArpInZone, OnOff);
        var names = ControllersViewModel.RowNames();
        for (var i = 0; i < names.Count; i++)
            Value(list, block, 0x0A + i, section, Localization.Format(Strings.ChgController, names[i]), OnOff);
    }

    private static void AddMfx(List<ParameterField> list, string block, string section, EffectCatalog catalog)
    {
        Value(list, block, 0x01, section, Strings.ChgOnOff, OnOff);
        Value(list, block, 0x00, section, Strings.ChgType, catalog.MfxName);
        Value(list, block, 0x02, section, "Chorus send", Number);
        Value(list, block, 0x03, section, "Reverb send", Number);
        AddParameters(list, block, section, catalog.Mfx, 0x10, MfxBlock.ParameterCount, typeOffset: 0x00);
        for (var n = 1; n <= 4; n++)
        {
            var name = Localization.Format(Strings.EffControlN, n);
            Value(list, block, 0x04 + 2 * (n - 1), section, Localization.Format(Strings.ChgSource, name), From(EffectControlViewModel.SourceOptions));
            Value(list, block, 0x05 + 2 * (n - 1), section, Localization.Format(Strings.ChgSens, name), v => Signed(v - 64));
            Value(list, block, 0x0C + (n - 1), section, Localization.Format(Strings.ChgTarget, name), From(EffectControlViewModel.AssignOptions));
        }
    }

    private static void AddChorus(List<ParameterField> list, EffectCatalog catalog)
    {
        const string block = "Program Chorus";
        Value(list, block, 0x00, "Chorus", Strings.ChgOnOff, OnOff);
        Value(list, block, 0x01, "Chorus", Strings.ChgType, catalog.ChorusName);
        Value(list, block, 0x02, "Chorus", "Level", Number);
        Value(list, block, 0x03, "Chorus", "Reverb send", Number);
        AddParameters(list, block, "Chorus", catalog.Chorus, 0x04, ChorusBlock.ParameterCount, typeOffset: 0x01);
    }

    private static void AddReverb(List<ParameterField> list, EffectCatalog catalog)
    {
        const string block = "Program Reverb";
        Value(list, block, 0x00, "Reverb", Strings.ChgOnOff, OnOff);
        Value(list, block, 0x01, "Reverb", Strings.ChgType, catalog.ReverbName);
        Value(list, block, 0x02, "Reverb", "Level", Number);
        AddParameters(list, block, "Reverb", catalog.Reverb, 0x03, ReverbBlock.ParameterCount, typeOffset: 0x01);
    }

    /// <summary>
    /// Effect parameters (4 nibbles each): named after the effect type, read with each version's own type. Parameters
    /// neither type uses are not listed (the unit resets them with the type).
    /// </summary>
    private static void AddParameters(List<ParameterField> list, string block, string section,
        Dictionary<int, EffectCatalog.TypeInfo> table, int first, int count, int typeOffset)
    {
        for (var n = 1; n <= count; n++)
        {
            var i = n;
            var offset = first + 4 * (n - 1);
            list.Add(new(block, offset, 4, section,
                (before, after) =>
                {
                    int? known = Max(EffectCatalog.KnownParameterCount(table, before.Get(typeOffset)),
                        EffectCatalog.KnownParameterCount(table, after.Get(typeOffset)));
                    return known is { } k && i > k ? null : EffectCatalog.ParameterName(table, after.Get(typeOffset), i);
                },
                b =>
                {
                    var value = b.GetNibbles(offset, 4) - MfxBlock.ParameterOffset;
                    return EffectCatalog.ValueSpecFor(table, b.Get(typeOffset), i)?.Format(value) ?? Number(value);
                }));
        }
    }

    private static int? Max(int? a, int? b) => a is null || b is null ? null : Math.Max(a.Value, b.Value);

    private static void AddEq(List<ParameterField> list, string block, string section)
    {
        Value(list, block, 0x08, section, Strings.ChgOnOff, OnOff);
        Value(list, block, 0x00, section, Strings.EqInput, v => Db(v - 64));
        Value(list, block, 0x01, section, "Low", v => Db(v - 64));
        Value(list, block, 0x04, section, "Low freq", From(PartEqViewModel.FrequencyOptions));
        Value(list, block, 0x02, section, "Mid", v => Db(v - 64));
        Value(list, block, 0x05, section, "Mid freq", From(PartEqViewModel.FrequencyOptions));
        Value(list, block, 0x07, section, "Mid Q", From(PartEqViewModel.QOptions));
        Value(list, block, 0x03, section, "High", v => Db(v - 64));
        Value(list, block, 0x06, section, "High freq", From(PartEqViewModel.FrequencyOptions));
    }

    private static void AddArpeggio(List<ParameterField> list)
    {
        const string block = "Program Arpeggio";
        var section = Strings.ArpTitle;
        string[] motifs = [Strings.ArpMotifUp, Strings.ArpMotifDown, Strings.ArpMotifUpDown, Strings.ArpMotifRandom, Strings.ArpMotifNoteOrder];
        Value(list, block, 0x00, section, Strings.ChgOnOff, OnOff);
        Value(list, block, 0x01, section, Strings.ArpHold, OnOff);
        Value(list, block, 0x02, section, Strings.ArpMotif, From(motifs));
        Value(list, block, 0x08, section, Strings.ArpGrid, From(ArpeggioBlock.GridLabels));
        Value(list, block, 0x05, section, Strings.ArpOctaveRange, v => Signed(Math.Clamp(v - 64, -3, 3)));
        Value(list, block, 0x03, section, Strings.ArpDuration, Percent);
        Value(list, block, 0x06, section, Strings.ArpShuffle, Percent);
        Value(list, block, 0x07, section, Strings.ArpShuffleResolution, From(ArpeggioBlock.ShuffleResolutionLabels));
        Value(list, block, 0x04, section, Strings.ArpVelocity, v => v == 0 ? Strings.ArpVelocityReal : Number(v));
    }

    private static void AddVocoder(List<ParameterField> list)
    {
        const string block = "Program Vocoder";
        var section = Strings.VocTitle;
        string[] envelopes = [Strings.VocEnvSharp, Strings.VocEnvSoft, Strings.VocEnvLong];
        Value(list, block, 0x00, section, Strings.ChgOnOff, OnOff);
        Value(list, block, 0x03, section, Strings.VocEnvelope, v => envelopes[Math.Min(v, 2)]);
        Value(list, block, 0x01, section, Strings.VocLevel, Number);
        Value(list, block, 0x04, section, Strings.VocCarrierLevel, Number);
        Value(list, block, 0x05, section, Strings.VocMicSens, Number);
        Value(list, block, 0x06, section, Strings.VocMicMix, Number);
        Value(list, block, 0x07, section, Strings.VocMicHpf, v => VocoderViewModel.MicHpfOptions[Math.Min(v, 13)]);
    }
}
