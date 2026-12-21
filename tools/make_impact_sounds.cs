// Makes the generated impact layers in Content/audio/sfx (run: dotnet run tools/make_impact_sounds.cs).
// impact_1..3: the punch under every sword hit. impact_kill: the killing blow. hero_hurt_1..2: the hero being hit.
// They are layered on top of the recorded hit/hurt sounds (sounds.json "with"), not played alone.
using System;
using System.IO;

var outDir = Path.Combine(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? ".", "..", "Content", "audio", "sfx");
const int Rate = 48000;

Write("impact_1.wav", Impact(seed: 1, f0: 190, f1: 58, body: 0.085, crack: 0.035, bright: 0.55));
Write("impact_2.wav", Impact(seed: 2, f0: 170, f1: 52, body: 0.095, crack: 0.04, bright: 0.5));
Write("impact_3.wav", Impact(seed: 3, f0: 210, f1: 64, body: 0.08, crack: 0.03, bright: 0.6));
Write("impact_kill.wav", Impact(seed: 4, f0: 150, f1: 38, body: 0.22, crack: 0.09, bright: 0.45, extraLow: true));
Write("hero_hurt_1.wav", Hurt(seed: 5, sting0: 620, sting1: 300));
Write("hero_hurt_2.wav", Hurt(seed: 6, sting0: 560, sting1: 270));

Write("block_1.wav", Block(seed: 7, tone: 410));
Write("block_2.wav", Block(seed: 8, tone: 365));

// A blade on a stone shield: a hard knock, a short dull ring of tones that don't fit together, grit
float[] Block(int seed, double tone)
{
    var rng = new Random(seed);
    var s = new float[(int)(0.32 * Rate)];
    double[] ratio = { 1, 2.32, 3.91, 5.43 }, loud = { 0.55, 0.4, 0.25, 0.12 }, dies = { 0.07, 0.05, 0.035, 0.02 };
    double lp = 0;
    for (int i = 0; i < s.Length; i++)
    {
        double t = (double)i / Rate, v = 0;
        for (int k = 0; k < 4; k++) v += Math.Sin(2 * Math.PI * tone * ratio[k] * t) * loud[k] * Math.Exp(-t / dies[k]);
        double n = rng.NextDouble() * 2 - 1;
        lp += (n - lp) * 0.45;
        v += lp * (0.9 * Math.Exp(-t / 0.012) + 0.16 * Math.Exp(-t / 0.08));
        s[i] = (float)Math.Tanh(v * 1.3 * Math.Min(1, t / 0.0008));
    }
    return s;
}

float[] Impact(int seed, double f0, double f1, double body, double crack, double bright, bool extraLow = false)
{
    var rng = new Random(seed);
    double len = body * 2.2 + 0.02;
    var s = new float[(int)(len * Rate)];
    double phase = 0, phase2 = 0, lp = 0, lp2 = 0;
    for (int i = 0; i < s.Length; i++)
    {
        double t = (double)i / Rate;
        // body: a sine whose pitch falls fast (the "thump")
        double f = f1 + (f0 - f1) * Math.Exp(-t / (body * 0.35));
        phase += 2 * Math.PI * f / Rate;
        double thump = Math.Sin(phase) * Math.Exp(-t / body) * Math.Min(1, t / 0.0015);
        // sub layer for the killing blow
        double sub = 0;
        if (extraLow) { phase2 += 2 * Math.PI * (f1 * 0.75) / Rate; sub = Math.Sin(phase2) * Math.Exp(-t / (body * 1.2)) * 0.5 * Math.Min(1, t / 0.004); }
        // crack: filtered noise burst (the "thwack" of the blade biting)
        double n = rng.NextDouble() * 2 - 1;
        lp += (n - lp) * bright;             // low-pass
        lp2 += (lp - lp2) * 0.08;            // remove the lowest part -> band
        double crackSig = (lp - lp2) * Math.Exp(-t / crack) * 1.4;
        // click: the first 3 ms, bright
        double click = t < 0.003 ? n * (1 - t / 0.003) * 0.6 : 0;
        s[i] = (float)Math.Tanh((thump * 1.1 + sub + crackSig + click) * 1.6);
    }
    return Normalize(s, 0.89f);
}

float[] Hurt(int seed, double sting0, double sting1)
{
    var rng = new Random(seed);
    double len = 0.42;
    var s = new float[(int)(len * Rate)];
    double ph = 0, ph2 = 0, lp = 0;
    for (int i = 0; i < s.Length; i++)
    {
        double t = (double)i / Rate;
        // heavy thud into the body
        double f = 45 + 80 * Math.Exp(-t / 0.05);
        ph += 2 * Math.PI * f / Rate;
        double thud = Math.Sin(ph) * Math.Exp(-t / 0.13) * Math.Min(1, t / 0.002);
        // crunch: rough low noise
        double n = rng.NextDouble() * 2 - 1;
        lp += (n - lp) * 0.25;
        double crunch = lp * Math.Exp(-t / 0.06) * 1.2;
        // sting: a short falling tone, soft-edged square, so getting hit reads clearly
        double sf = sting1 + (sting0 - sting1) * Math.Exp(-t / 0.08);
        ph2 += 2 * Math.PI * sf / Rate;
        double sq = Math.Tanh(Math.Sin(ph2) * 3) * 0.28;
        double stingEnv = t < 0.01 ? t / 0.01 : Math.Exp(-(t - 0.01) / 0.11);
        s[i] = (float)Math.Tanh((thud * 1.2 + crunch + sq * stingEnv) * 1.5);
    }
    return Normalize(s, 0.85f);
}

float[] Normalize(float[] s, float peak)
{
    float max = 0; foreach (var v in s) max = Math.Max(max, Math.Abs(v));
    // short fade at the end so nothing clicks
    int fade = Math.Min(s.Length, Rate / 100);
    for (int i = 0; i < fade; i++) s[s.Length - 1 - i] *= (float)i / fade;
    if (max > 0) for (int i = 0; i < s.Length; i++) s[i] *= peak / max;
    return s;
}

void Write(string name, float[] s)
{
    var path = Path.GetFullPath(Path.Combine(outDir, name));
    using var w = new BinaryWriter(File.Create(path));
    int bytes = s.Length * 2;
    w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
    w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
    w.Write("data"u8); w.Write(bytes);
    foreach (var v in s) w.Write((short)Math.Clamp(v * 32767f, -32768f, 32767f));
    Console.WriteLine($"{path} {s.Length / (double)Rate:0.00}s");
}
