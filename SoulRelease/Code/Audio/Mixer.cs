using System;
using System.Collections.Generic;
using NAudio.Wave;
using NVorbis;

namespace SoulRelease.Audio
{
    /// <summary>A short sound held in memory, as stereo samples.</summary>
    public sealed class Clip
    {
        public readonly float[] Samples; // left, right, left, right ...
        public readonly int Rate;
        public int Frames => Samples.Length / 2;

        public Clip(string path)
        {
            if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                // .wav (generated layers): NAudio reads it as floats
                using var wf = new WaveFileReader(path);
                var w = wf.ToSampleProvider();
                Rate = w.WaveFormat.SampleRate;
                int ch = w.WaveFormat.Channels;
                var list = new List<float>();
                var b = new float[ch * 4096];
                int m;
                while ((m = w.Read(b, 0, b.Length)) > 0)
                    for (int i = 0; i + ch <= m; i += ch) { list.Add(b[i]); list.Add(b[ch > 1 ? i + 1 : i]); }
                Samples = list.ToArray();
                return;
            }
            using var r = new VorbisReader(path);
            Rate = r.SampleRate;
            var all = new List<float>();
            var buf = new float[r.Channels * 4096];
            int n;
            while ((n = r.ReadSamples(buf, 0, buf.Length)) > 0)
                for (int i = 0; i + r.Channels <= n; i += r.Channels) { all.Add(buf[i]); all.Add(buf[r.Channels > 1 ? i + 1 : i]); }
            Samples = all.ToArray();
        }
    }

    /// <summary>
    /// Adds every playing sound and loop together into what the sound card asks for. Runs on the audio
    /// thread; the game thread only calls Play / SetLoop / the volume setters, which take the lock briefly.
    /// </summary>
    public sealed class Mixer : ISampleProvider, IDisposable
    {
        public const int Rate = 48000;
        private const int MaxVoices = 40;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        private sealed class Voice { public Clip Clip; public double At, Step; public float Left, Right; }

        /// <summary>A long track streamed from disk, repeating without a gap.</summary>
        private sealed class Loop : IDisposable
        {
            public readonly string Path;
            public float Gain, Target;       // fades toward Target
            public bool Stopping;
            private readonly VorbisReader reader;
            private readonly float[] buf;
            private int have, pos;           // frames in buf / next frame
            private float l0, r0, l1, r1;
            private double frac = 1.0;
            private readonly double step;

            public Loop(string path)
            {
                Path = path;
                reader = new VorbisReader(path);
                buf = new float[reader.Channels * 4096];
                step = reader.SampleRate / (double)Rate;
            }

            private void Pull()
            {
                if (pos >= have)
                {
                    int n = reader.ReadSamples(buf, 0, buf.Length);
                    if (n <= 0) { reader.SeekTo(0); n = reader.ReadSamples(buf, 0, buf.Length); }
                    have = n / reader.Channels; pos = 0;
                    if (have == 0) { l0 = l1; r0 = r1; return; }
                }
                l0 = l1; r0 = r1;
                l1 = buf[pos * reader.Channels]; r1 = buf[pos * reader.Channels + (reader.Channels > 1 ? 1 : 0)];
                pos++;
            }

            public void Next(out float l, out float r)
            {
                while (frac >= 1.0) { Pull(); frac -= 1.0; }
                float f = (float)frac;
                l = l0 + (l1 - l0) * f; r = r0 + (r1 - r0) * f;
                frac += step;
            }

            public void Dispose() => reader.Dispose();
        }

        private readonly object gate = new();
        private readonly List<Voice> voices = new();
        private readonly Dictionary<string, Loop> current = new(); // one loop per channel (music, ambience)
        private readonly List<Loop> loops = new();
        private float master = 1f, masterNow, limiter = 1f;

        /// <summary>Loudest sample since it was last read (for tests).</summary>
        public float Peak { get { lock (gate) { float p = peak; peak = 0f; return p; } } }
        private float peak;

        public float Master { set { lock (gate) master = value; } }

        /// <summary>pan: -1 left, 0 middle, 1 right.</summary>
        public void Play(Clip clip, float volume, float pitch, float pan)
        {
            if (volume <= 0.001f) return;
            var v = new Voice { Clip = clip, Step = clip.Rate / (double)Rate * pitch, Left = volume * MathF.Min(1f, 1f - pan), Right = volume * MathF.Min(1f, 1f + pan) };
            lock (gate)
            {
                if (voices.Count >= MaxVoices) voices.RemoveAt(0);
                voices.Add(v);
            }
        }

        /// <summary>Crossfades a channel ("music", "ambience") to another file; null fades it out.</summary>
        public void SetLoop(string channel, string path, float volume)
        {
            Loop made = null;
            lock (gate)
            {
                if (current.TryGetValue(channel, out var old) && old != null && old.Path == path) { old.Target = volume; return; }
                if (old == null && path == null) return;
            }
            if (path != null) made = new Loop(path) { Target = volume };
            lock (gate)
            {
                if (current.TryGetValue(channel, out var old) && old != null) { old.Target = 0f; old.Stopping = true; }
                current[channel] = made;
                if (made != null) loops.Add(made);
            }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            lock (gate)
            {
                const float fade = 1f / (Rate * 1.2f); // 1.2 s for a full fade
                for (int i = 0; i + 1 < count; i += 2)
                {
                    float l = 0f, r = 0f;
                    foreach (var p in loops)
                    {
                        p.Gain = p.Gain < p.Target ? MathF.Min(p.Gain + fade, p.Target) : MathF.Max(p.Gain - fade, p.Target);
                        if (p.Gain <= 0f) continue;
                        p.Next(out float ll, out float rr);
                        l += ll * p.Gain; r += rr * p.Gain;
                    }
                    for (int k = voices.Count - 1; k >= 0; k--)
                    {
                        var v = voices[k];
                        int a = (int)v.At;
                        if (a + 1 >= v.Clip.Frames) { voices.RemoveAt(k); continue; }
                        float f = (float)(v.At - a);
                        var s = v.Clip.Samples;
                        l += (s[a * 2] + (s[a * 2 + 2] - s[a * 2]) * f) * v.Left;
                        r += (s[a * 2 + 1] + (s[a * 2 + 3] - s[a * 2 + 1]) * f) * v.Right;
                        v.At += v.Step;
                    }
                    masterNow += (master - masterNow) * 0.0005f; // no clicks when the volume changes
                    l *= masterNow; r *= masterNow;
                    // Soft limiter: dips for a moment instead of crackling when much plays at once
                    float top = MathF.Max(MathF.Abs(l), MathF.Abs(r));
                    if (top * limiter > 0.95f) limiter = 0.95f / top; else limiter += (1f - limiter) * 0.00008f;
                    l *= limiter; r *= limiter;
                    peak = MathF.Max(peak, MathF.Max(MathF.Abs(l), MathF.Abs(r)));
                    buffer[offset + i] = l; buffer[offset + i + 1] = r;
                }
                for (int k = loops.Count - 1; k >= 0; k--)
                    if (loops[k].Stopping && loops[k].Gain <= 0f) { loops[k].Dispose(); loops.RemoveAt(k); }
            }
            return count;
        }

        public void Dispose()
        {
            lock (gate) { foreach (var l in loops) l.Dispose(); loops.Clear(); voices.Clear(); current.Clear(); }
        }
    }
}
