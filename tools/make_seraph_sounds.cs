#:package OggVorbisEncoder@1.2.2
// Makes the Hollow Seraph's music (audio/music/seraph.ogg) and voice (audio/sfx/seraph_*.wav).
// Run: dotnet run tools/make_seraph_sounds.cs   Everything is computed here, nothing is sampled.
// The music loops: its echo runs over the end into the beginning.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OggVorbisEncoder;

var content = Path.Combine(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? ".", "..", "Content", "audio");
const int Rate = 48000;
const double Tau = Math.PI * 2;

Music();
Sfx();

// ====================================================================== music
// 132 beats a minute, D minor, 32 bars: A drums and low strings / B the organ's theme / C the choir answers / D everything
void Music()
{
    const double beat = 60.0 / 132, bar = beat * 4;
    int n = (int)Math.Round(bar * 32 * Rate);
    var dry = new float[2][] { new float[n], new float[n] };
    var wet = new float[2][] { new float[n], new float[n] };

    double F(double note) => 440 * Math.Pow(2, (note - 69) / 12); // MIDI note number to Hz
    void Put(double[] s, double at, double gain, double pan, double send)
    {
        int from = (int)(at * Rate);
        double l = gain * Math.Min(1, 1 - pan), r = gain * Math.Min(1, 1 + pan);
        for (int i = 0; i < s.Length; i++)
        {
            int k = (from + i) % n;
            dry[0][k] += (float)(s[i] * l); dry[1][k] += (float)(s[i] * r);
            wet[0][k] += (float)(s[i] * l * send); wet[1][k] += (float)(s[i] * r * send);
        }
    }

    // --- instruments
    double[] Organ(double note, double len, bool pedal = false)
    {
        var s = new double[(int)((len + 0.12) * Rate)];
        double f = F(note);
        (double Ratio, double Loud)[] pipes = pedal
            ? new[] { (0.5, 0.5), (1.0, 1.0), (2.0, 0.45), (3.0, 0.2), (4.0, 0.15) }
            : new[] { (0.5, 0.35), (1.0, 1.0), (2.0, 0.6), (3.0, 0.38), (4.0, 0.3), (5.04, 0.14), (6.0, 0.16), (8.0, 0.12) };
        foreach (var (ratio, loud) in pipes)
            foreach (double tune in new[] { 0.9965, 1.004 }) // two old pipes that don't quite agree
            {
                double w = Tau * f * ratio * tune / Rate, p = ratio * 1.7 + tune * 40;
                if (f * ratio > 9000) continue;
                for (int i = 0; i < s.Length; i++) s[i] += Math.Sin(p + w * i) * loud * 0.5;
            }
        var rng = new Random((int)note);
        double air = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            air += ((rng.NextDouble() * 2 - 1) - air) * 0.2;
            s[i] = (s[i] + air * 0.25 * Math.Exp(-t / 0.05)) * Math.Min(1, t / 0.022) * Math.Clamp((len + 0.1 - t) / 0.1, 0, 1);
        }
        return s;
    }

    double[] Choir(double note, double len, int seed)
    {
        // many voices on one note, singing "aah" that closes to "ooh"
        var rng = new Random(seed);
        var raw = new double[(int)((len + 0.5) * Rate)];
        for (int v = 0; v < 7; v++)
        {
            double f = F(note) * Math.Pow(2, (rng.NextDouble() - 0.5) * 0.022), p = rng.NextDouble(), vib = 4.6 + rng.NextDouble() * 1.4, vp = rng.NextDouble() * Tau, late = rng.NextDouble() * 0.09;
            for (int i = 0; i < raw.Length; i++)
            {
                double t = (double)i / Rate;
                p += f * (1 + 0.007 * Math.Min(1, t / 0.6) * Math.Sin(Tau * vib * t + vp)) / Rate;
                p -= Math.Floor(p);
                raw[i] += (2 * p - 1 + (rng.NextDouble() - 0.5) * 0.25) * Math.Clamp((t - late) / 0.3, 0, 1);
            }
        }
        var o = new double[raw.Length];
        foreach (var (hz, q, loud) in new[] { (640.0, 7.0, 1.0), (1090.0, 9.0, 0.6), (2650.0, 11.0, 0.24), (330.0, 4.0, 0.45) })
        {
            var b = Band(raw, hz, q);
            for (int i = 0; i < o.Length; i++) o[i] += b[i] * loud;
        }
        for (int i = 0; i < o.Length; i++) { double t = (double)i / Rate; o[i] *= 0.5 * Math.Clamp((len + 0.45 - t) / 0.5, 0, 1); }
        return o;
    }

    double[] Strings(double note, double len, int seed)
    {
        // low bows digging in: bright at the start of each stroke
        var rng = new Random(seed);
        var s = new double[(int)((len + 0.08) * Rate)];
        double f = F(note), p1 = 0, p2 = 0.3, p3 = 0.7, lp = 0, lp2 = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            p1 = (p1 + f / Rate) % 1; p2 = (p2 + f * 1.006 / Rate) % 1; p3 = (p3 + f * 0.4985 / Rate) % 1;
            double x = (p1 + p2 + p3 * 0.8) * 2 - 2.8 + (rng.NextDouble() - 0.5) * 0.7;
            double cut = 0.035 + 0.16 * Math.Exp(-t / 0.06);
            lp += (x - lp) * cut; lp2 += (lp - lp2) * cut;
            s[i] = Math.Tanh(lp2 * 1.6) * Math.Min(1, t / 0.008) * Math.Exp(-t / (len * 1.3)) * Math.Clamp((len + 0.07 - t) / 0.07, 0, 1);
        }
        return s;
    }

    double[] Taiko(double f0, double f1, double dies, int seed)
    {
        var rng = new Random(seed);
        var s = new double[(int)(dies * 5 * Rate)];
        double p = 0, lp = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate;
            p += Tau * (f1 + (f0 - f1) * Math.Exp(-t / 0.035)) / Rate;
            lp += ((rng.NextDouble() * 2 - 1) - lp) * 0.22;
            s[i] = Math.Tanh((Math.Sin(p) * Math.Exp(-t / dies) * 1.3 + lp * 1.1 * Math.Exp(-t / 0.03)) * 1.5) * Math.Min(1, t / 0.0015);
        }
        return s;
    }

    double[] Clank(int seed)
    {
        // chains thrown on stone
        var rng = new Random(seed);
        var s = new double[(int)(0.3 * Rate)];
        double[] f = { 1730, 2410, 3290, 4170, 5230 };
        double hp = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = (double)i / Rate, x = 0, no = rng.NextDouble() * 2 - 1;
            for (int k = 0; k < 5; k++) x += Math.Sin(Tau * f[k] * (1 + seed * 0.013) * t + k) * Math.Exp(-t / (0.09 - k * 0.012));
            hp += (no - hp) * 0.4;
            s[i] = (x * 0.22 + (no - hp) * Math.Exp(-t / 0.04)) * 0.5;
        }
        return s;
    }

    double[] Bell(double note)
    {
        var s = new double[(int)(4.5 * Rate)];
        double f = F(note);
        (double R, double L, double D)[] parts = { (0.5, 0.5, 2.4), (1, 0.8, 1.7), (1.19, 0.5, 1.3), (1.5, 0.35, 1.0), (2.0, 0.55, 0.9), (2.74, 0.3, 0.5), (3.76, 0.2, 0.3), (5.1, 0.12, 0.18) };
        foreach (var (ratio, loud, dies) in parts)
            for (int i = 0; i < s.Length; i++) { double t = (double)i / Rate; s[i] += Math.Sin(Tau * f * ratio * t) * loud * Math.Exp(-t / dies) * Math.Min(1, t / 0.002); }
        return s;
    }

    // --- the piece. One chord per bar; Eb over D is what makes it sound damned
    int[][] chords =
    {
        new[] { 50, 53, 57 }, new[] { 50, 53, 57 }, new[] { 46, 50, 53 }, new[] { 46, 50, 53 },
        new[] { 51, 55, 58 }, new[] { 43, 50, 58 }, new[] { 45, 49, 52 }, new[] { 45, 49, 55 },
    };
    int[] roots = { 38, 38, 34, 34, 39, 31, 33, 33 };
    // the theme: (note, beats), 8 bars
    (int, double)[] theme =
    {
        (74, 3), (73, 1), (74, 1.5), (77, 1.5), (76, 1), (74, 3), (70, 1), (69, 4),
        (75, 3), (74, 1), (70, 2), (67, 2), (69, 1.5), (70, 0.5), (69, 1), (67, 1), (69, 2), (73, 2),
    };
    (int, double)[] answer =
    {
        (81, 2), (82, 1), (81, 1), (77, 2), (74, 2), (77, 3), (76, 0.5), (74, 0.5), (74, 4),
        (82, 2), (79, 2), (77, 1), (75, 1), (74, 1), (70, 1), (73, 3), (74, 1), (76, 2), (73, 2),
    };
    double[] deep = Taiko(120, 42, 0.34, 1), low = Taiko(150, 62, 0.2, 2), high = Taiko(230, 105, 0.11, 3), kick = Taiko(105, 36, 0.5, 4);
    double[][] clanks = { Clank(1), Clank(2), Clank(3) };
    var luck = new Random(9);

    for (int b = 0; b < 32; b++)
    {
        int part = b / 8, c = b % 8;
        double at = b * bar;
        // low strings: a gallop on the root that never stops
        int root = roots[c];
        for (int e = 0; e < 8; e++)
        {
            double when = at + e * beat / 2;
            int note = root + (e == 3 ? 1 : e == 6 ? 12 : e == 7 ? 10 : 0);
            Put(Strings(note, beat * 0.42, b * 8 + e), when, e % 4 == 0 ? 0.34 : 0.25, -0.15, 0.12);
            if (e % 2 == 1) Put(Strings(note, beat * 0.2, b * 8 + e + 99), when + beat / 4, 0.2, 0.15, 0.12);
            if (part >= 2) Put(Strings(root + 12, beat * 0.4, b * 8 + e + 300), when, 0.17, 0.3, 0.2);
        }
        // drums
        double[] hits = { 0, 1.5, 2, 3.5 };
        foreach (double h in hits) Put(h == 0 ? kick : deep, at + h * beat, (h == 0 ? 0.5 : 0.36) * (part == 0 ? 0.8 : 1), 0, 0.14);
        foreach (double h in new[] { 0.75, 1.0, 2.75, 3.0 }) Put(low, at + h * beat, 0.34 + luck.NextDouble() * 0.08, h < 2 ? -0.4 : 0.4, 0.2);
        if (part >= 1) for (int e = 0; e < 8; e++) if (e % 2 == 1) Put(high, at + e * beat / 2, 0.2 + luck.NextDouble() * 0.06, 0.5, 0.2);
        if (part != 0 || c >= 4) { Put(clanks[b % 3], at + beat, 0.17, 0.35, 0.3); Put(clanks[(b + 1) % 3], at + 3 * beat, 0.2, -0.35, 0.3); }
        if (c == 7) for (int e = 0; e < 12; e++) Put(e % 3 == 0 ? low : high, at + 2 * beat + e * beat / 6, 0.22 + e * 0.035, (e % 4 - 1.5) * 0.3, 0.25); // roll into the next part
        // pedal and chords of the organ
        if (c % 2 == 0 || roots[c] != roots[c - 1]) Put(Organ(root, bar * (c % 2 == 0 && c < 4 ? 2 : 1) - 0.05, pedal: true), at, 0.13, 0, 0.3);
        if (part >= 1)
            foreach (int note in chords[c])
            {
                if (part == 1) Put(Organ(note, bar - 0.04), at, 0.1, (note - 50) * 0.03, 0.5);
                else for (int e = 0; e < 2; e++) Put(Organ(note + (part == 3 ? 12 : 0), beat * (e == 0 ? 1.4 : 2.3)), at + e * 1.5 * beat, 0.11, (note - 50) * 0.03, 0.5);
            }
        // choir
        if (part == 0 && c >= 4) Put(Choir(chords[c][0] + 12, bar - 0.1, b), at, 0.13, 0, 0.9);
        if (part >= 2)
            for (int k = 0; k < 3; k++) Put(Choir(chords[c][k] + 12, bar - 0.15, b * 3 + k), at, 0.17, (k - 1) * 0.55, 0.9);
        if (part == 1) Put(Choir(chords[c][0] + 12, bar - 0.1, b), at, 0.11, 0.3, 0.9);
        if (c is 0 or 4) Put(Bell(c == 0 ? 50 : 51), at, part == 0 ? 0.17 : 0.13, 0.2, 0.7);
    }
    void Play((int Note, double Beats)[] line, int fromBar, Action<int, double, double> how)
    {
        double at = fromBar * bar;
        foreach (var (note, beats) in line) { how(note, at, beats * beat); at += beats * beat; }
    }
    Play(theme, 8, (note, at, len) => { Put(Organ(note, len - 0.03), at, 0.3, -0.1, 0.55); Put(Organ(note - 12, len - 0.03), at, 0.17, 0.1, 0.5); });
    Play(theme, 16, (note, at, len) => { Put(Organ(note - 12, len - 0.03), at, 0.2, -0.2, 0.5); Put(Choir(note, len, note), at, 0.34, 0, 0.9); });
    Play(answer, 24, (note, at, len) => { Put(Organ(note, len - 0.03), at, 0.27, 0.15, 0.55); Put(Choir(note, len, note + 7), at, 0.36, 0, 0.9); });
    Play(theme, 24, (note, at, len) => Put(Organ(note - 12, len - 0.03), at, 0.17, -0.25, 0.5));

    // a cathedral around it, wrapped so the loop has no seam
    var hall = Hall(wet, 2.9, 0.33, wrap: true);
    var mix = new float[2][] { new float[n], new float[n] };
    double top = 0;
    for (int ch = 0; ch < 2; ch++) for (int i = 0; i < n; i++) top = Math.Max(top, Math.Abs(dry[ch][i] + hall[ch][i]));
    double drive = 1.3 / top;
    for (int ch = 0; ch < 2; ch++) for (int i = 0; i < n; i++) mix[ch][i] = (float)(Math.Tanh((dry[ch][i] + hall[ch][i]) * drive) * 0.86);
    Report("seraph.ogg", mix);
    Console.WriteLine($"   {n} samples, step over the seam {Math.Abs(mix[0][^1] - mix[0][0]):0.0000}");
    // the encoder drops the last 1024 samples: give it the first ones again to lose
    WriteOgg(Path.Combine(content, "music", "seraph.ogg"), mix.Select(c => c.Concat(c.Take(1024)).ToArray()).ToArray());
}

// ====================================================================== her voice and what she breaks
void Sfx()
{
    Save("seraph_scream", 2.6, 2.4, 0.4, (s, rng) =>
    {
        Voice(s, rng, 0, 2.3, t => 92 - 26 * t / 2.3, 0.75, new[] { 520.0, 980, 2300 }, rough: 0.8, gain: 1.0);           // the roar
        Voice(s, rng, 0.05, 2.1, t => 640 + 420 * Math.Sin(Math.Min(1, t / 0.5) * Math.PI / 2) - 260 * Math.Max(0, t - 1.0), 0.5, new[] { 1150.0, 2100, 3400 }, rough: 0.55, gain: 0.75); // the woman in it
        Voice(s, rng, 0.12, 1.9, t => 905 + 330 * Math.Sin(Math.Min(1, t / 0.6) * Math.PI / 2) - 300 * Math.Max(0, t - 0.9), 0.5, new[] { 1300.0, 2600, 3900 }, rough: 0.6, gain: 0.4);
    });
    Save("seraph_snarl", 0.75, 1.1, 0.22, (s, rng) =>
    {
        Voice(s, rng, 0, 0.6, t => 74 + 40 * Math.Sin(t / 0.6 * Math.PI), 0.9, new[] { 430.0, 1150, 2500 }, rough: 1.0, gain: 1.0);
        Hiss(s, rng, 0, 0.55, 1900, 2.2, 0.35, t => Math.Sin(t * Math.PI));
    });
    Save("seraph_death", 3.4, 3.4, 0.6, (s, rng) =>
    {
        Voice(s, rng, 0, 3.0, t => 720 - 190 * t + 14 * Math.Sin(t * 30), 0.25, new[] { 900.0, 1600, 3000 }, rough: 0.3, gain: 0.8);
        Voice(s, rng, 0.1, 3.0, t => 541 - 150 * t, 0.25, new[] { 750.0, 1350, 2800 }, rough: 0.3, gain: 0.6);
        Voice(s, rng, 0, 1.6, t => 88 - 30 * t, 0.9, new[] { 480.0, 950, 2200 }, rough: 0.9, gain: 0.8);
        for (int i = 0; i < 26; i++) Knock(s, rng, 0.6 + rng.NextDouble() * 2.4, 180 + rng.NextDouble() * 900, 0.02, 0.22);
    });
    Save("seraph_slam", 1.5, 1.6, 0.25, (s, rng) =>
    {
        Boom(s, rng, 0, 130, 30, 0.42, 1.3); Knock(s, rng, 0.004, 320, 0.05, 1.0);
        for (int i = 0; i < 34; i++) { double t = Math.Pow(rng.NextDouble(), 1.8); Knock(s, rng, 0.05 + t * 1.2, 250 + rng.NextDouble() * 1600, 0.012, 0.35 * (1 - t)); }
    });
    Save("seraph_crack", 3.0, 1.8, 0.3, (s, rng) =>
    {
        for (int i = 0; i < 9; i++) { double at = 0.1 + i * 0.27 + rng.NextDouble() * 0.12, loud = 0.4 + i * 0.07; Knock(s, rng, at, 700 + rng.NextDouble() * 900, 0.018, loud); Knock(s, rng, at + 0.013, 240, 0.04, loud * 0.8); }
        for (int i = 0; i < 120; i++) Knock(s, rng, rng.NextDouble() * 2.8, 900 + rng.NextDouble() * 3500, 0.004, 0.07 + rng.NextDouble() * 0.12);
        Hiss(s, rng, 0, 2.9, 160, 1.2, 0.8, t => t * t); // the floor humming
    });
    Save("seraph_collapse", 2.6, 1.9, 0.28, (s, rng) =>
    {
        Boom(s, rng, 0.02, 95, 34, 0.35, 0.9); Boom(s, rng, 0.33, 80, 30, 0.4, 0.9); Boom(s, rng, 0.6, 110, 40, 0.25, 0.5);
        for (int i = 0; i < 130; i++) { double t = Math.Pow(rng.NextDouble(), 1.5); Knock(s, rng, t * 2.3, 180 + rng.NextDouble() * (i % 3 == 0 ? 500 : 2200), 0.01 + rng.NextDouble() * 0.03, 0.5 * (1 - t) + 0.04); }
        Hiss(s, rng, 0, 2.2, 900, 0.7, 0.45, t => Math.Exp(-t * 3.5));
    });
    Save("seraph_chain", 1.45, 1.4, 0.25, (s, rng) =>
    {
        double at = 0; // strains faster and faster, then the crack of it letting go
        for (int i = 0; at < 1.1; i++) { at += Math.Max(0.02, 0.13 - i * 0.006); Ring(s, at, 1450 + rng.NextDouble() * 1900, 0.05, 0.25 + at * 0.2); }
        Hiss(s, rng, 0, 1.15, 620, 14, 1.4, t => t); 
        Knock(s, rng, 1.17, 900, 0.03, 1.0); Ring(s, 1.17, 2300, 0.14, 0.8); Ring(s, 1.18, 3170, 0.1, 0.6);
    });
    Save("seraph_scrape", 0.7, 2.6, 0.55, (s, rng) =>
    {
        for (int claw = 0; claw < 4; claw++)
        {
            double hz = 1700 + claw * 520;
            for (int i = 0; i < 34; i++) Knock(s, rng, 0.02 + claw * 0.012 + i * 0.0155 + rng.NextDouble() * 0.004, hz + i * 14, 0.006, 0.3 * Math.Sin((i + 1) / 35.0 * Math.PI));
        }
        Hiss(s, rng, 0, 0.6, 2900, 3, 0.4, t => Math.Sin(t * Math.PI));
    });
    Save("seraph_burst", 0.6, 0.9, 0.15, (s, rng) =>
    {
        Boom(s, rng, 0, 170, 55, 0.09, 1.0);
        for (int i = 0; i < 30; i++) { double t = rng.NextDouble(); Knock(s, rng, t * t * 0.4, 300 + rng.NextDouble() * 1500, 0.01, 0.5 * (1 - t)); }
    });
    Save("seraph_feather", 0.35, 1.0, 0.2, (s, rng) => { Knock(s, rng, 0, 1500, 0.014, 1.0); Knock(s, rng, 0.002, 420, 0.03, 0.9); Ring(s, 0.001, 2750, 0.05, 0.4); });
    Save("seraph_swing", 0.5, 0.8, 0.12, (s, rng) => { Hiss(s, rng, 0, 0.32, 520, 1.6, 1.6, t => Math.Pow(Math.Sin(t * Math.PI), 2)); Hiss(s, rng, 0.05, 0.28, 1700, 2.2, 0.8, t => Math.Pow(Math.Sin(t * Math.PI), 2)); });
    Save("seraph_step", 0.35, 0.9, 0.16, (s, rng) => { Boom(s, rng, 0, 95, 42, 0.07, 1.0); Knock(s, rng, 0.003, 260, 0.03, 0.5); });
    Save("seraph_eyes", 0.9, 2.2, 0.5, (s, rng) =>
    {
        // a held breath and a high wrong note: look up
        foreach (double f in new[] { 1244.5, 1318.5, 1864.7 })
            for (int i = 0; i < 0.8 * Rate; i++) { double t = (double)i / Rate; s[i] += Math.Sin(Tau * f * t) * 0.3 * Math.Min(1, t / 0.12) * Math.Exp(-t * 2.4); }
        Hiss(s, rng, 0, 0.6, 1200, 2, 0.7, t => t * (1 - t) * 4);
    });
}

// ====================================================================== building blocks

void Voice(double[] s, Random rng, double from, double len, Func<double, double> hz, double noise, double[] formants, double rough, double gain)
{
    var raw = new double[(int)(len * Rate)];
    double p = 0, sub = 0, jit = 0, slow = 0;
    for (int i = 0; i < raw.Length; i++)
    {
        double t = (double)i / Rate;
        jit += ((rng.NextDouble() * 2 - 1) - jit) * 0.012; slow += ((rng.NextDouble() * 2 - 1) - slow) * 0.0006;
        double f = Math.Max(25, hz(t)) * (1 + jit * 0.9 * rough + slow * 4 * rough);
        p += f / Rate; sub += f / 2 / Rate;
        double saw = 2 * (p - Math.Floor(p)) - 1, half = 2 * (sub - Math.Floor(sub)) - 1; // throat and false throat
        double gurgle = 1 - rough * 0.55 * (0.5 + 0.5 * Math.Sin(Tau * (31 + 9 * slow * 20) * t));
        raw[i] = (saw + half * rough * 0.8 + (rng.NextDouble() * 2 - 1) * noise) * gurgle * Math.Min(1, t / 0.05) * Math.Pow(Math.Clamp((len - t) / (len * 0.55), 0, 1), 1.3);
    }
    int at = (int)(from * Rate);
    for (int k = 0; k < formants.Length; k++)
    {
        var b = Band(raw, formants[k], 4.5);
        for (int i = 0; i < b.Length && at + i < s.Length; i++) s[at + i] += Math.Tanh(b[i] * 3.2) * gain * (k == 0 ? 0.8 : k == 1 ? 0.55 : 0.32);
    }
}

void Hiss(double[] s, Random rng, double from, double len, double hz, double q, double gain, Func<double, double> shape)
{
    var raw = new double[(int)(len * Rate)];
    for (int i = 0; i < raw.Length; i++) raw[i] = rng.NextDouble() * 2 - 1;
    var b = Band(raw, hz, q);
    int at = (int)(from * Rate);
    for (int i = 0; i < b.Length && at + i < s.Length; i++) s[at + i] += b[i] * gain * shape((double)i / b.Length);
}

void Knock(double[] s, Random rng, double from, double hz, double dies, double gain)
{
    int at = (int)(from * Rate), n = (int)(dies * 7 * Rate);
    double lp = 0, a = Math.Min(0.9, hz / 4000), ph = rng.NextDouble() * Tau;
    for (int i = 0; i < n && at + i < s.Length; i++)
    {
        double t = (double)i / Rate;
        lp += ((rng.NextDouble() * 2 - 1) - lp) * a;
        s[at + i] += (lp * 1.3 + Math.Sin(ph + Tau * hz * t) * 0.35) * gain * Math.Exp(-t / dies) * Math.Min(1, t / 0.0006);
    }
}

void Ring(double[] s, double from, double hz, double dies, double gain)
{
    int at = (int)(from * Rate), n = (int)(dies * 6 * Rate);
    for (int i = 0; i < n && at + i < s.Length; i++) { double t = (double)i / Rate; s[at + i] += (Math.Sin(Tau * hz * t) + 0.6 * Math.Sin(Tau * hz * 1.53 * t)) * gain * 0.5 * Math.Exp(-t / dies); }
}

void Boom(double[] s, Random rng, double from, double f0, double f1, double dies, double gain)
{
    int at = (int)(from * Rate), n = (int)(dies * 5 * Rate);
    double p = 0, lp = 0;
    for (int i = 0; i < n && at + i < s.Length; i++)
    {
        double t = (double)i / Rate;
        p += Tau * (f1 + (f0 - f1) * Math.Exp(-t / 0.05)) / Rate;
        lp += ((rng.NextDouble() * 2 - 1) - lp) * 0.08;
        s[at + i] += Math.Tanh((Math.Sin(p) + lp * 1.5) * 1.6) * gain * Math.Exp(-t / dies) * Math.Min(1, t / 0.002);
    }
}

double[] Band(double[] x, double hz, double q)
{
    double w = Tau * hz / Rate, alpha = Math.Sin(w) / (2 * q), a0 = 1 + alpha, b0 = alpha / a0, a1 = -2 * Math.Cos(w) / a0, a2 = (1 - alpha) / a0;
    var y = new double[x.Length];
    double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
    for (int i = 0; i < x.Length; i++) { double v = b0 * (x[i] - x2) - a1 * y1 - a2 * y2; x2 = x1; x1 = x[i]; y2 = y1; y1 = v; y[i] = v; }
    return y;
}

// Eight combs and three allpasses per side. wrap: run it twice over the loop, so the tail of the end lies under the start.
float[][] Hall(float[][] input, double seconds, double level, bool wrap)
{
    int[] combs = { 1687, 1601, 2053, 2251, 1423, 1901, 2399, 2609 }, passes = { 347, 113, 557 };
    var result = new float[2][];
    for (int ch = 0; ch < 2; ch++)
    {
        int n = input[ch].Length;
        var sum = new double[n];
        foreach (int c0 in combs)
        {
            int size = c0 + ch * 37;
            var buf = new double[size]; double low = 0, fb = Math.Pow(10, -3.0 * size / Rate / seconds);
            int k = 0;
            for (int pass = 0; pass < (wrap ? 2 : 1); pass++)
                for (int i = 0; i < n; i++)
                {
                    double o = buf[k]; low += (o - low) * 0.42;
                    buf[k] = input[ch][i] + low * fb; k = (k + 1) % size;
                    if (pass == (wrap ? 1 : 0)) sum[i] += o;
                }
        }
        foreach (int p0 in passes)
        {
            int size = p0 + ch * 11; var buf = new double[size]; int k = 0;
            var copy = (double[])sum.Clone();
            for (int pass = 0; pass < (wrap ? 2 : 1); pass++)
                for (int i = 0; i < n; i++) { double b = buf[k], v = copy[i] + b * 0.6; buf[k] = v; sum[i] = b - v * 0.6; k = (k + 1) % size; }
        }
        result[ch] = sum.Select(v => (float)(v * level * 0.3)).ToArray();
    }
    return result;
}

void Save(string name, double len, double hall, double level, Action<double[], Random> paint)
{
    var s = new double[(int)((len + hall * 0.6) * Rate)];
    paint(s, new Random(name.Sum(c => c) * 31));
    var one = s.Select(v => (float)v).ToArray();
    var w = Hall(new[] { one, one }, hall, level, wrap: false);
    double top = 0;
    for (int i = 0; i < s.Length; i++) for (int ch = 0; ch < 2; ch++) top = Math.Max(top, Math.Abs(one[i] + w[ch][i]));
    var outp = new float[2][] { new float[s.Length], new float[s.Length] };
    for (int ch = 0; ch < 2; ch++)
        for (int i = 0; i < s.Length; i++) outp[ch][i] = (float)((one[i] + w[ch][i]) / top * 0.89 * Math.Min(1, (s.Length - i) / (0.08 * Rate)));
    Report(name, outp);
    using var f = new BinaryWriter(File.Create(Path.Combine(content, "sfx", name + ".wav")));
    int bytes = s.Length * 4;
    f.Write("RIFF"u8); f.Write(36 + bytes); f.Write("WAVEfmt "u8); f.Write(16); f.Write((short)1); f.Write((short)2); f.Write(Rate); f.Write(Rate * 4); f.Write((short)4); f.Write((short)16); f.Write("data"u8); f.Write(bytes);
    for (int i = 0; i < s.Length; i++) for (int ch = 0; ch < 2; ch++) f.Write((short)(outp[ch][i] * 32767));
}

void Report(string name, float[][] s)
{
    double sq = 0, top = 0; foreach (var c in s) foreach (float v in c) { sq += v * v; top = Math.Max(top, Math.Abs(v)); }
    Console.WriteLine($"{name,-18} {s[0].Length / (double)Rate:0.00} s  peak {top:0.00}  loudness {20 * Math.Log10(Math.Sqrt(sq / s[0].Length / 2)):0.0} dB");
}

void WriteOgg(string path, float[][] s)
{
    var info = VorbisInfo.InitVariableBitRate(2, Rate, 0.45f);
    var stream = new OggStream(1);
    var comments = new Comments(); comments.AddTag("TITLE", "Hollow Seraph");
    stream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
    stream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(comments));
    stream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));
    using var file = File.Create(path);
    void Flush(bool force) { while (stream.PageOut(out OggPage page, force)) { file.Write(page.Header, 0, page.Header.Length); file.Write(page.Body, 0, page.Body.Length); } }
    Flush(true);
    var state = ProcessingState.Create(info);
    int n = s[0].Length;
    for (int at = 0; at <= n; at += 1024)
    {
        if (at + 1024 > n)
        {
            int left = n - at;
            if (left > 0) state.WriteData(new[] { s[0].AsSpan(at, left).ToArray(), s[1].AsSpan(at, left).ToArray() }, left);
            state.WriteEndOfStream();
        }
        else state.WriteData(new[] { s[0].AsSpan(at, 1024).ToArray(), s[1].AsSpan(at, 1024).ToArray() }, 1024);
        while (!stream.Finished && state.PacketOut(out OggPacket packet)) { stream.PacketIn(packet); Flush(false); }
    }
    Flush(true);
}
