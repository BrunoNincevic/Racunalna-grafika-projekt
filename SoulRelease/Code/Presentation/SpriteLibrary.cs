using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoulRelease.Data;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    /// <summary>One animation: its frames plus how to play and anchor them.</summary>
    public sealed class SpriteAnim
    {
        public string Name;
        public Texture[] Frames;
        /// <summary>White copies of Frames (same shape), for the hit flash. Entries may be null.</summary>
        public Texture[] Whites;
        /// <summary>Part of the texture for each frame (sprite sheets); null = the whole texture.</summary>
        public RectangleF[] Sources;
        public float Fps;
        /// <summary>Draw size multiplier (e.g. a bigger boss variant reusing normal art).</summary>
        public float Scale = 1f;
        public Color Tint = Color.White;
        public bool Loop;
        public Vector2 Pivot;
        /// <summary>Optional per-frame feet height (alignFeet): art drawn mid-air in its frame stays on the body.</summary>
        public float[] FramePivotY;
        /// <summary>Drawing offset in pixels (x as if facing the art direction).</summary>
        public Vector2 Offset;
        /// <summary>Optional extra offset per frame, for art that drifts inside its frames.</summary>
        public Vector2[] Offsets;
        public Vector2 OffsetOf(int frame) => Offsets == null ? Offset : Offset + Offsets[Math.Min(frame, Offsets.Length - 1)];
        public int Facing;

        /// <summary>The painted (not see-through) pixels of each frame; null for sprite sheets.</summary>
        public (short X, short Y)[][] Painted;

        /// <summary>How much is painted in a frame, in canvas pixels: how big the thing really looks.</summary>
        public float AreaOf(int frame) => Painted == null ? 0f : Painted[frame].Length * Scale * Scale;

        /// <summary>Where painted pixel number i of a frame is in the world, for art drawn with these feet and facing.</summary>
        public Vector2 PaintedPoint(int frame, int i, Vector2 feet, int facing)
        {
            var (x, y) = Painted[frame][i];
            float dx = (x + 0.5f - Pivot.X) * (facing != Facing ? -1f : 1f);
            return feet + new Vector2(dx, y + 0.5f - PivotYOf(frame)) * Scale;
        }

        private (float Front, float Back)[] reach;
        /// <summary>How far a frame is painted in front of and behind the feet, in world pixels, offsets included.</summary>
        public (float Front, float Back) ReachOf(int frame)
        {
            if (Painted == null) return (0f, 0f);
            reach ??= Enumerable.Range(0, Painted.Length).Select(f =>
            {
                if (Painted[f].Length == 0) return (0f, 0f);
                float shift = OffsetOf(f).X - Pivot.X;
                return ((Painted[f].Max(p => p.X) + 1 + shift) * Scale, -(Painted[f].Min(p => p.X) + shift) * Scale);
            }).ToArray();
            return reach[frame];
        }

        public float PivotYOf(int frame) => FramePivotY != null ? FramePivotY[frame] : Pivot.Y;

        public float Duration => Frames.Length / Fps;

        public RectangleF SourceOf(int frame) =>
            Sources != null ? Sources[frame] : new RectangleF(0, 0, Frames[frame].Width, Frames[frame].Height);
    }

    /// <summary>All animations of one character, by logical name.</summary>
    public sealed class SpriteSet
    {
        public readonly Dictionary<string, SpriteAnim> Anims = new();

        public SpriteAnim Get(string name)
        {
            if (Anims.TryGetValue(name, out var a)) return a;
            if (Anims.TryGetValue("idle", out a)) return a; // missing art falls back to idle
            return Anims.Values.First();
        }

        public bool Has(string name) => Anims.ContainsKey(name);
    }

    /// <summary>Loads PNG frame folders into textures. Each file is only loaded once.</summary>
    public sealed class SpriteLibrary : IDisposable
    {
        private readonly GraphicsDevice device;
        private readonly Dictionary<string, Texture> textures = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Lowest non-transparent row of each loaded image (for alignFeet).</summary>
        private readonly Dictionary<string, int> bottoms = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>White silhouette of each loaded texture (hit flash).</summary>
        private readonly Dictionary<Texture, Texture> whites = new();

        /// <summary>The all-white copy of a texture loaded here (null if it has none).</summary>
        public Texture WhiteOf(Texture t) => t != null && whites.TryGetValue(t, out var w) ? w : null;

        private readonly Dictionary<string, (short X, short Y)[]> painted = new(StringComparer.OrdinalIgnoreCase);

        public SpriteLibrary(GraphicsDevice device) => this.device = device;

        public Texture LoadTexture(string path)
        {
            if (textures.TryGetValue(path, out var t)) return t;
            using var stream = File.OpenRead(path);
            using var image = Image.Load(stream);
            // The sprite batch blends premultiplied alpha. Many PNGs store colour under fully
            // transparent pixels (often white), which would then show as boxes, so premultiply here.
            var pb = image.PixelBuffer[0];
            if (pb.Format is PixelFormat.R8G8B8A8_UNorm or PixelFormat.B8G8R8A8_UNorm
                or PixelFormat.R8G8B8A8_UNorm_SRgb or PixelFormat.B8G8R8A8_UNorm_SRgb)
            {
                for (int m = 0; m < image.PixelBuffer.Count; m++)
                {
                    var buf = image.PixelBuffer[m];
                    var px = buf.GetPixels<Color>();
                    for (int i = 0; i < px.Length; i++)
                    {
                        var c = px[i];
                        if (c.A == 255) continue;
                        px[i] = new Color((byte)(c.R * c.A / 255), (byte)(c.G * c.A / 255), (byte)(c.B * c.A / 255), c.A);
                    }
                    buf.SetPixels(px);
                    if (m == 0)
                    {
                        int bottom = -1;
                        for (int i = px.Length - 1; i >= 0; i--) if (px[i].A > 60) { bottom = i / buf.Width; break; }
                        bottoms[path] = bottom;
                        var points = new List<(short, short)>();
                        for (int i = 0; i < px.Length; i++) if (px[i].A > 60) points.Add(((short)(i % buf.Width), (short)(i / buf.Width)));
                        painted[path] = points.ToArray();
                    }
                }
            }
            Color[] silhouette = null;
            if (pb.Format is PixelFormat.R8G8B8A8_UNorm or PixelFormat.B8G8R8A8_UNorm
                or PixelFormat.R8G8B8A8_UNorm_SRgb or PixelFormat.B8G8R8A8_UNorm_SRgb)
            {
                // premultiplied white with the same alpha: (a, a, a, a)
                silhouette = pb.GetPixels<Color>();
                for (int i = 0; i < silhouette.Length; i++) { byte a = silhouette[i].A; silhouette[i] = new Color(a, a, a, a); }
            }
            t = Texture.New(device, image);
            textures[path] = t;
            if (silhouette != null)
            {
                var w = Texture.New2D(device, pb.Width, pb.Height, PixelFormat.R8G8B8A8_UNorm, silhouette);
                whites[t] = w;
                textures[path + "#white"] = w;
            }
            return t;
        }

        /// <summary>A soft round additive glow, for halos and light effects.</summary>
        public Texture CreateGlow(int size, Color color)
        {
            var px = new Color[size * size];
            float r = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = MathF.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r)) / r;
                float a = MathF.Max(0f, 1f - d);
                a = a * a * (3f - 2f * a) * 0.85f;
                // alpha 0 with colour = additive light under premultiplied blending
                px[y * size + x] = new Color((byte)(color.R * a), (byte)(color.G * a), (byte)(color.B * a), (byte)0);
            }
            var tex = Texture.New2D(device, size, size, PixelFormat.R8G8B8A8_UNorm, px);
            textures[$"glow:{size}:{color}"] = tex;
            return tex;
        }

        public SpriteSet LoadSet(SpriteSetData data)
        {
            var set = new SpriteSet();
            var root = GameData.PathOf(Path.Combine("sprites", data.Folder ?? ""));
            foreach (var (name, anim) in data.Animations)
            {
                var pivot = anim.Pivot ?? data.Pivot;
                var tint = data.Tint != null ? new Color((byte)data.Tint[0], (byte)data.Tint[1], (byte)data.Tint[2]) : Color.White;

                if (!string.IsNullOrEmpty(anim.Sheet))
                {
                    // One PNG holding a grid of equal frames
                    // Path is relative to the set's folder if the file is there, else to Content/sprites.
                    var sheetPath = GameData.PathOf(Path.Combine("sprites", anim.Sheet));
                    if (!string.IsNullOrEmpty(data.Folder))
                    {
                        var inSet = Path.Combine(root, anim.Sheet);
                        if (File.Exists(inSet)) sheetPath = inSet;
                    }
                    var tex = LoadTexture(sheetPath);
                    int fw = anim.FrameSize[0], fh = anim.FrameSize[1];
                    int cols = Math.Max(1, tex.Width / fw);
                    int count = anim.Count > 0 ? anim.Count : cols * Math.Max(1, tex.Height / fh);
                    var indices = Enumerable.Range(0, count).ToList();
                    if (anim.Frames is { Length: >= 1 })
                    {
                        int first = Math.Clamp(anim.Frames[0], 0, count - 1);
                        int last = Math.Clamp(anim.Frames.Length > 1 ? anim.Frames[1] : first, first, count - 1);
                        indices = Enumerable.Range(first, last - first + 1).ToList();
                    }
                    else if (anim.HoldFrame is int held) indices = new List<int> { Math.Clamp(held, 0, count - 1) };
                    else if (anim.SkipFirst && count > 1) indices.RemoveAt(0);
                    set.Anims[name] = new SpriteAnim
                    {
                        Name = name,
                        Frames = Enumerable.Repeat(tex, indices.Count).ToArray(),
                        Whites = Enumerable.Repeat(WhiteOf(tex), indices.Count).ToArray(),
                        Sources = indices.Select(i => new RectangleF(i % cols * fw, i / cols * fh, fw, fh)).ToArray(),
                        Fps = anim.Fps, Loop = anim.Loop,
                        Pivot = new Vector2(pivot[0], pivot[1]),
                        Facing = data.Facing >= 0 ? 1 : -1,
                        Scale = data.Scale, Tint = tint, Offset = anim.Offset is { Length: >= 2 } ? new Vector2(anim.Offset[0], anim.Offset[1]) : Vector2.Zero,
                    };
                    continue;
                }

                var dir = Path.Combine(root, anim.Folder);
                var files = Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                if (files.Count == 0) throw new FileNotFoundException($"No frames in {dir}");

                if (anim.Frames is { Length: >= 1 })
                {
                    int first = Math.Clamp(anim.Frames[0], 0, files.Count - 1);
                    int last = Math.Clamp(anim.Frames.Length > 1 ? anim.Frames[1] : first, 0, files.Count - 1);
                    bool backwards = last < first; // "frames": [4, 1] plays them in reverse
                    files = files.GetRange(Math.Min(first, last), Math.Abs(last - first) + 1);
                    if (backwards) files.Reverse();
                }
                else if (anim.HoldFrame is int hold) files = new List<string> { files[Math.Clamp(hold, 0, files.Count - 1)] };
                else if (anim.SkipFirst && files.Count > 1) files.RemoveAt(0);

                var frames = files.Select(LoadTexture).ToArray();
                set.Anims[name] = new SpriteAnim
                {
                    Name = name,
                    Frames = frames,
                    Whites = frames.Select(WhiteOf).ToArray(),
                    Painted = files.All(painted.ContainsKey) ? files.Select(f => painted[f]).ToArray() : null,
                    FramePivotY = anim.AlignFeet
                        ? files.Select(f => bottoms.TryGetValue(f, out var b) && b >= 0 ? b + 1f : pivot[1]).ToArray()
                        : null,
                    Offsets = anim.Offsets is { Length: > 0 } ? anim.Offsets.Select(o => new Vector2(o[0], o[1])).ToArray() : null,
                    Fps = anim.Fps,
                    Loop = anim.Loop,
                    Pivot = new Vector2(pivot[0], pivot[1]),
                    Facing = data.Facing >= 0 ? 1 : -1,
                    Scale = data.Scale, Tint = tint, Offset = anim.Offset is { Length: >= 2 } ? new Vector2(anim.Offset[0], anim.Offset[1]) : Vector2.Zero,
                };
            }
            return set;
        }

        public void Dispose()
        {
            foreach (var t in textures.Values) t.Dispose();
            textures.Clear();
        }
    }

    /// <summary>Plays one animation at a time and tracks the current frame.</summary>
    public sealed class Animator
    {
        public SpriteAnim Current { get; private set; }
        public float Time { get; private set; }
        public int Frame { get; private set; }
        public bool Finished { get; private set; }

        /// <summary>0..1 through a one-shot animation.</summary>
        public float Progress => Current == null ? 0f : Math.Clamp(Time / Current.Duration, 0f, 1f);

        public void Play(SpriteAnim anim, bool restart = false)
        {
            if (anim == Current && !restart) return;
            Current = anim;
            Time = 0f;
            Frame = 0;
            Finished = false;
        }

        /// <summary>Holds one exact frame: for big moves that are timed by the move itself, not by frames per second.</summary>
        public void Hold(SpriteAnim anim, int frame)
        {
            Current = anim;
            Frame = Math.Clamp(frame, 0, anim.Frames.Length - 1);
            Time = Frame / anim.Fps;
            Finished = false;
        }

        public void Update(float dt)
        {
            if (Current == null) return;
            Time += dt;
            int f = (int)(Time * Current.Fps);
            if (Current.Loop) Frame = f % Current.Frames.Length;
            else
            {
                Frame = Math.Min(f, Current.Frames.Length - 1);
                Finished = f >= Current.Frames.Length;
            }
        }

        public Texture Texture => Current?.Frames[Frame];
    }
}
