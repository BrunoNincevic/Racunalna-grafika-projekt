// Makes the sizzle of the acid in Content/audio/sfx (run: dotnet run tools/make_acid_sounds.cs).
// acid_1..2: someone falls in. A soft wet plop, then hissing noise full of tiny crackles that dies away.
using System;
using System.IO;

var outDir = Path.Combine(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? ".", "..", "Content", "audio", "sfx");
const int Rate = 48000;

Write("acid_1.wav", Sizzle(seed: 21, length: 1.0, plop: 170));
Write("acid_2.wav", Sizzle(seed: 22, length: 1.15, plop: 145));

float[] Sizzle(int seed, double length, double plop)
{
    var rng = new Random(seed);
    var s = new float[(int)(length * Rate)];
    double phase = 0, low = 0, low2 = 0, crackle = 0, slow = 0.6, goal = 0.6;
    for (int i = 0; i < s.Length; i++)
    {
        double t = (double)i / Rate, n = rng.NextDouble() * 2 - 1;
        // the plop: a short tone that rises, like a bubble
        phase += 2 * Math.PI * (plop + 260 * Math.Min(1, t / 0.09)) / Rate;
        double wet = Math.Sin(phase) * Math.Exp(-t / 0.04) * Math.Min(1, t / 0.004) * 0.7;
        // the hiss: noise without its lowest and sharpest parts, swelling and sinking unevenly
        low += (n - low) * 0.5; low2 += (low - low2) * 0.16;
        if (i % 1400 == 0) goal = 0.35 + rng.NextDouble() * 0.65;
        slow += (goal - slow) * 0.0012;
        double hiss = (low - low2) * slow * Math.Min(1, t / 0.05) * Math.Exp(-t / (length * 0.36));
        // crackles: single specks, fewer and fewer
        if (rng.NextDouble() < 0.0016 * Math.Exp(-t / (length * 0.4))) crackle = 0.5 + rng.NextDouble() * 0.5;
        crackle *= 0.985;
        s[i] = (float)Math.Tanh(wet + hiss * 1.1 + crackle * n * 0.55 * Math.Exp(-t / (length * 0.5)));
    }
    float max = 0; foreach (var v in s) max = Math.Max(max, Math.Abs(v));
    int fade = Rate / 12;
    for (int i = 0; i < s.Length; i++) s[i] *= 0.8f / max * Math.Min(1f, (s.Length - 1 - i) / (float)fade);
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
