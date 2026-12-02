namespace AxEdgeEditor.Core.Model;

/// <summary>
/// A partial's oscillator as a picture of two cycles, for VA, SuperSAW and Noise (PCM waves are recordings, so there is
/// nothing to draw from the tone). VA follows VA WAVEFORM, PULSE WIDTH (64 = 50 %; Roland: it deforms every waveform,
/// not only SQR) and INVERT; PWM DEPTH shows as the range LFO 2 moves the width through. SuperSAW draws its detuned
/// saws. RAMP is a rising saw, JUNO a saw ("modulated sawtooth"); TRI2, TRI3 and SIN2 are undocumented variations and
/// are drawn as TRI and SIN.
/// </summary>
public static class OscillatorShape
{
    private static ToneParameter P(string label) => ToneParameters.All.Single(p => p.Section == "OSC" && p.Label == label);

    public static readonly ToneParameter Type = P("OSC TYPE");          // PCM, VA, PCM-Sync, SuperSAW, Noise
    public static readonly ToneParameter VaWave = P("VA WAVEFORM");     // SAW, SQR, TRI, SIN, RAMP, JUNO, TRI2, TRI3, SIN2
    public static readonly ToneParameter Invert = P("VA INVERT SW");
    public static readonly ToneParameter PulseWidth = P("PULSE WIDTH");
    public static readonly ToneParameter PwmDepth = P("PWM DEPTH");
    public static readonly ToneParameter Detune = P("SUPER SAW DETUNE");

    public const int Va = 1, SuperSaw = 3, Noise = 4;

    /// <summary>The oscillator can be drawn (VA, SuperSAW, Noise).</summary>
    public static bool HasShape(ToneData tone, int partial) => Type.Get(tone, partial) is Va or SuperSaw or Noise;

    public static string Name(ToneData tone, int partial) => Type.Get(tone, partial) switch
    {
        Va => VaWave.Format(VaWave.Get(tone, partial)) + (Invert.Get(tone, partial) != 0 ? " (INV)" : ""),
        var t => Type.Format(t),
    };

    /// <summary>Duty cycle for PULSE WIDTH 0–127 (64 = 0.5), kept a little away from 0 and 1.</summary>
    public static double Duty(int pulseWidth) => Math.Clamp(pulseWidth / 128.0, 0.03, 0.97);

    /// <summary>The PULSE WIDTH values PWM DEPTH swings between (LFO 2 at its extremes).</summary>
    public static (int Low, int High) PwmRange(ToneData tone, int partial)
    {
        var pw = PulseWidth.Get(tone, partial);
        var depth = Math.Abs(PwmDepth.Get(tone, partial) - PwmDepth.Center);
        return (Math.Clamp(pw - depth, 0, 127), Math.Clamp(pw + depth, 0, 127));
    }

    /// <summary>The VA waveform at <paramref name="phase"/> (cycles) with pulse width <paramref name="pulseWidth"/>, −1…+1.</summary>
    public static double VaAt(ToneData tone, int partial, double phase, int? pulseWidth = null)
    {
        var p = phase - Math.Floor(phase);
        // pulse width: the first half of the cycle takes "duty" of the time
        var d = Duty(pulseWidth ?? PulseWidth.Get(tone, partial));
        var q = p < d ? p / d * 0.5 : 0.5 + (p - d) / (1 - d) * 0.5;
        var v = VaWave.Get(tone, partial) switch
        {
            1 => q < 0.5 ? 1 : -1,                                          // SQR
            2 or 6 or 7 => q < 0.25 ? 4 * q : q < 0.75 ? 2 - 4 * q : 4 * q - 4, // TRI, TRI2, TRI3
            3 or 8 => Math.Sin(2 * Math.PI * q),                            // SIN, SIN2
            4 => 2 * q - 1,                                                 // RAMP
            _ => 1 - 2 * q,                                                 // SAW, JUNO
        };
        return Invert.Get(tone, partial) != 0 ? -v : v;
    }

    /// <summary>Number of saws a SuperSAW stacks.</summary>
    public const int SuperSawVoices = 7;

    /// <summary>
    /// One saw of a SuperSAW at <paramref name="phase"/> (cycles of the middle saw): <paramref name="voice"/> 0–6, the
    /// outer ones detuned further, up to ±6 % at DETUNE 127, each starting at its own phase.
    /// </summary>
    public static double SuperSawAt(ToneData tone, int partial, int voice, double phase)
    {
        var spread = (voice - SuperSawVoices / 2) / (double)(SuperSawVoices / 2); // −1 … +1
        var ratio = 1 + spread * 0.06 * Detune.Get(tone, partial) / 127.0;
        var p = phase * ratio + voice * 0.37;
        return 1 - 2 * (p - Math.Floor(p));
    }

    /// <summary>All saws of a SuperSAW mixed, −1…+1.</summary>
    public static double SuperSawMix(ToneData tone, int partial, double phase)
    {
        var sum = 0.0;
        for (var v = 0; v < SuperSawVoices; v++) sum += SuperSawAt(tone, partial, v, phase);
        return sum / Math.Sqrt(SuperSawVoices) / 1.6;
    }

    /// <summary>White noise: the same random values every time, so the picture doesn't flicker.</summary>
    public static double NoiseAt(double phase)
    {
        var n = (int)Math.Floor(phase * 90);
        var h = (uint)(n * 374761393 + 668265263);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) / (double)uint.MaxValue * 2 - 1) * 0.9;
    }
}
