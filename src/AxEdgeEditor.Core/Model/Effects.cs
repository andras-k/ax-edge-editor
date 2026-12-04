namespace AxEdgeEditor.Core.Model;

/// <summary>
/// [MFX] block (Program MFX 1–5, Program IFX, Tone MFX). 144 bytes:
/// 00 Type (0–90), 01 Switch, 02 Chorus send, 03 Reverb send, 04–0B CtrlSrc/CtrlSens 1–4,
/// 0C–0F CtrlAsgn 1–4, 10… Parameter 1–32 as 4 nibbles each (12768–52768 = −20000…+20000).
/// </summary>
public sealed class MfxBlock(BlockData block)
{
    public const int TypeCount = 91;
    public const int ParameterCount = 32;
    public const int ParameterOffset = 32768;

    public BlockData Block { get; } = block;

    public int Type { get => Block.Get(0x00); set => Block.Set(0x00, value, 0, TypeCount - 1); }
    public bool Switch { get => Block.Get(0x01) != 0; set => Block.Set(0x01, value ? 1 : 0); }
    public int ChorusSend { get => Block.Get(0x02); set => Block.Set(0x02, value); }
    public int ReverbSend { get => Block.Get(0x03); set => Block.Set(0x03, value); }

    /// <summary>Control source 1–4: 0 OFF, 1–31 CC1–31, 32–94 CC33–95, 95 BEND, 96 AFT, 97–100 SYS-CTRL1–4.</summary>
    public int ControlSource(int n) => Block.Get(0x04 + 2 * (n - 1));
    public void SetControlSource(int n, int v) => Block.Set(0x04 + 2 * (n - 1), v, 0, 100);
    /// <summary>−63…+63 (stored 1–127).</summary>
    public int ControlSens(int n) => Block.Get(0x05 + 2 * (n - 1)) - 64;
    public void SetControlSens(int n, int v) => Block.Set(0x05 + 2 * (n - 1), v + 64, 1, 127);
    /// <summary>Which effect parameter control n drives (0 OFF, 1–11 – meaning depends on the MFX type).</summary>
    public int ControlAssign(int n) => Block.Get(0x0C + (n - 1));
    public void SetControlAssign(int n, int v) => Block.Set(0x0C + (n - 1), v, 0, 11);

    public int Parameter(int n) => Block.GetNibbles(0x10 + 4 * (n - 1), 4) - ParameterOffset;
    public void SetParameter(int n, int v) =>
        Block.SetNibbles(0x10 + 4 * (n - 1), 4, v + ParameterOffset, ParameterOffset - 20000, ParameterOffset + 20000);

    /// <summary>A neutral MFX block: THRU, switched on, full sends, controls centred and every parameter 0.</summary>
    public static byte[] InitData()
    {
        var data = new byte[0x10 + 4 * ParameterCount];
        data[0x01] = 1;
        data[0x02] = 127;
        data[0x03] = 127;
        for (var n = 0; n < 4; n++) data[0x05 + 2 * n] = 64;
        for (var n = 0; n < ParameterCount; n++) data[0x10 + 4 * n] = ParameterOffset >> 12;
        return data;
    }
}

/// <summary>[Chorus] block: 00 Switch, 01 Type (0–9), 02 Level, 03 Reverb send, 04… Parameter 1–20 (4 nibbles).</summary>
public sealed class ChorusBlock(BlockData block)
{
    public const int TypeCount = 10;
    public const int ParameterCount = 20;

    public BlockData Block { get; } = block;
    public bool Switch { get => Block.Get(0x00) != 0; set => Block.Set(0x00, value ? 1 : 0); }
    public int Type { get => Block.Get(0x01); set => Block.Set(0x01, value, 0, TypeCount - 1); }
    public int Level { get => Block.Get(0x02); set => Block.Set(0x02, value); }
    public int ReverbSend { get => Block.Get(0x03); set => Block.Set(0x03, value); }
    public int Parameter(int n) => Block.GetNibbles(0x04 + 4 * (n - 1), 4) - MfxBlock.ParameterOffset;
    public void SetParameter(int n, int v) =>
        Block.SetNibbles(0x04 + 4 * (n - 1), 4, v + MfxBlock.ParameterOffset, 12768, 52768);
}

/// <summary>[Reverb] block: 00 Switch, 01 Type (0–7), 02 Level, 03… Parameter 1–20 (4 nibbles).</summary>
public sealed class ReverbBlock(BlockData block)
{
    public const int TypeCount = 8;
    public const int ParameterCount = 20;

    public BlockData Block { get; } = block;
    public bool Switch { get => Block.Get(0x00) != 0; set => Block.Set(0x00, value ? 1 : 0); }
    public int Type { get => Block.Get(0x01); set => Block.Set(0x01, value, 0, TypeCount - 1); }
    public int Level { get => Block.Get(0x02); set => Block.Set(0x02, value); }
    public int Parameter(int n) => Block.GetNibbles(0x03 + 4 * (n - 1), 4) - MfxBlock.ParameterOffset;
    public void SetParameter(int n, int v) =>
        Block.SetNibbles(0x03 + 4 * (n - 1), 4, v + MfxBlock.ParameterOffset, 12768, 52768);
}

/// <summary>[Program EQ] block (one per part): 3-band EQ with input gain.</summary>
public sealed class PartEq(BlockData block) : IEqResponse
{
    /// <summary>Frequency steps of the Low/Mid/High frequency parameters (index 0–29), in Hz.</summary>
    public static readonly int[] Frequencies =
    [
        20, 25, 31, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600,
        2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12600, 16000,
    ];

    /// <summary>Mid Q steps (index 0–5).</summary>
    public static readonly double[] QValues = [0.5, 1.0, 2.0, 4.0, 8.0, 16.0];

    public BlockData Block { get; } = block;

    /// <summary>All gains in dB −24…+24 (stored 40–88).</summary>
    public int InputGain { get => Block.Get(0x00) - 64; set => Block.Set(0x00, value + 64, 40, 88); }
    public int LowGain { get => Block.Get(0x01) - 64; set => Block.Set(0x01, value + 64, 40, 88); }
    public int MidGain { get => Block.Get(0x02) - 64; set => Block.Set(0x02, value + 64, 40, 88); }
    public int HighGain { get => Block.Get(0x03) - 64; set => Block.Set(0x03, value + 64, 40, 88); }
    public int LowFrequency { get => Block.Get(0x04); set => Block.Set(0x04, value, 0, 29); }
    public int MidFrequency { get => Block.Get(0x05); set => Block.Set(0x05, value, 0, 29); }
    public int HighFrequency { get => Block.Get(0x06); set => Block.Set(0x06, value, 0, 29); }
    public int MidQ { get => Block.Get(0x07); set => Block.Set(0x07, value, 0, 5); }
    public bool Switch { get => Block.Get(0x08) != 0; set => Block.Set(0x08, value ? 1 : 0); }

    public double LowHz => Frequencies[Math.Clamp(LowFrequency, 0, 29)];
    public double MidHz => Frequencies[Math.Clamp(MidFrequency, 0, 29)];
    public double HighHz => Frequencies[Math.Clamp(HighFrequency, 0, 29)];
    public double Q => QValues[Math.Clamp(MidQ, 0, 5)];

    /// <summary>
    /// Approximate magnitude response in dB at <paramref name="hz"/> (input gain + low shelf + mid peak + high shelf),
    /// using RBJ cookbook biquads at 44.1 kHz. For drawing only – not the unit's exact DSP.
    /// </summary>
    public double ResponseDb(double hz)
    {
        if (!Switch) return 0;
        const double fs = 44100;
        var db = InputGain
                 + Biquad.ShelfDb(hz, LowHz, LowGain, fs, low: true)
                 + Biquad.PeakDb(hz, MidHz, MidGain, Q, fs)
                 + Biquad.ShelfDb(hz, HighHz, HighGain, fs, low: false);
        return db;
    }
}

internal static class Biquad
{
    public static double PeakDb(double f, double f0, double gainDb, double q, double fs)
    {
        if (gainDb == 0) return 0;
        var a = Math.Pow(10, gainDb / 40);
        var w0 = 2 * Math.PI * f0 / fs;
        var alpha = Math.Sin(w0) / (2 * q);
        return Magnitude(f, fs,
            1 + alpha * a, -2 * Math.Cos(w0), 1 - alpha * a,
            1 + alpha / a, -2 * Math.Cos(w0), 1 - alpha / a);
    }

    public static double ShelfDb(double f, double f0, double gainDb, double fs, bool low)
    {
        if (gainDb == 0) return 0;
        var a = Math.Pow(10, gainDb / 40);
        var w0 = 2 * Math.PI * f0 / fs;
        var cos = Math.Cos(w0);
        var alpha = Math.Sin(w0) / 2 * Math.Sqrt(2); // shelf slope S = 1
        var sq = 2 * Math.Sqrt(a) * alpha;
        return low
            ? Magnitude(f, fs,
                a * ((a + 1) - (a - 1) * cos + sq), 2 * a * ((a - 1) - (a + 1) * cos), a * ((a + 1) - (a - 1) * cos - sq),
                (a + 1) + (a - 1) * cos + sq, -2 * ((a - 1) + (a + 1) * cos), (a + 1) + (a - 1) * cos - sq)
            : Magnitude(f, fs,
                a * ((a + 1) + (a - 1) * cos + sq), -2 * a * ((a - 1) + (a + 1) * cos), a * ((a + 1) + (a - 1) * cos - sq),
                (a + 1) - (a - 1) * cos + sq, 2 * ((a - 1) - (a + 1) * cos), (a + 1) - (a - 1) * cos - sq);
    }

    private static double Magnitude(double f, double fs, double b0, double b1, double b2, double a0, double a1, double a2)
    {
        var w = 2 * Math.PI * f / fs;
        var (c1, s1, c2, s2) = (Math.Cos(w), Math.Sin(w), Math.Cos(2 * w), Math.Sin(2 * w));
        var numRe = b0 + b1 * c1 + b2 * c2;
        var numIm = -(b1 * s1 + b2 * s2);
        var denRe = a0 + a1 * c1 + a2 * c2;
        var denIm = -(a1 * s1 + a2 * s2);
        var mag = Math.Sqrt((numRe * numRe + numIm * numIm) / (denRe * denRe + denIm * denIm));
        return 20 * Math.Log10(mag);
    }
}
