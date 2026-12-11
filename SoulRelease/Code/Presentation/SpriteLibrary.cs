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
        /// <summary>Part of the texture for each frame (sprite sheets); null = the whole texture.</summary>
        public RectangleF[] Sources;
        public float Fps;
        /// <summary>Draw size multiplier (e.g. a bigger boss variant reusing normal art).</summary>
        public float Scale = 1f;
        public Color Tint = Color.White;
        public bool Loop;
        public Vector2 Pivot;
        public int Facing;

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

        public SpriteLibrary(GraphicsDevice device) => this.device = device;

        public Texture LoadTexture(string path)
        {
            if (textures.TryGetValue(path, out var t)) return t;
            using var stream = File.OpenRead(path);
            t = Texture.Load(device, stream);
            textures[path] = t;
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
                a = MathF.Ceiling(a * 3f) / 3f * 0.85f; // three hard bands, to match the pixel art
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
                    var tex = LoadTexture(GameData.PathOf(Path.Combine("sprites", anim.Sheet)));
                    int fw = anim.FrameSize[0], fh = anim.FrameSize[1];
                    int cols = Math.Max(1, tex.Width / fw);
                    int count = anim.Count > 0 ? anim.Count : cols * Math.Max(1, tex.Height / fh);
                    set.Anims[name] = new SpriteAnim
                    {
                        Name = name,
                        Frames = Enumerable.Repeat(tex, count).ToArray(),
                        Sources = Enumerable.Range(0, count).Select(i => new RectangleF(i % cols * fw, i / cols * fh, fw, fh)).ToArray(),
                        Fps = anim.Fps, Loop = anim.Loop,
                        Pivot = new Vector2(pivot[0], pivot[1]),
                        Facing = data.Facing >= 0 ? 1 : -1,
                        Scale = data.Scale, Tint = tint,
                    };
                    continue;
                }

                var dir = Path.Combine(root, anim.Folder);
                var files = Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                if (files.Count == 0) throw new FileNotFoundException($"No frames in {dir}");

                if (anim.HoldFrame is int hold) files = new List<string> { files[Math.Clamp(hold, 0, files.Count - 1)] };
                else if (anim.SkipFirst && files.Count > 1) files.RemoveAt(0);

                set.Anims[name] = new SpriteAnim
                {
                    Name = name,
                    Frames = files.Select(LoadTexture).ToArray(),
                    Fps = anim.Fps,
                    Loop = anim.Loop,
                    Pivot = new Vector2(pivot[0], pivot[1]),
                    Facing = data.Facing >= 0 ? 1 : -1,
                    Scale = data.Scale, Tint = tint,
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
