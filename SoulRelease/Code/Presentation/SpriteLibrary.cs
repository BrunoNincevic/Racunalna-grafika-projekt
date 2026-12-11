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
        public float Fps;
        public bool Loop;
        public Vector2 Pivot;
        public int Facing;

        public float Duration => Frames.Length / Fps;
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

        public SpriteSet LoadSet(SpriteSetData data)
        {
            var set = new SpriteSet();
            var root = GameData.PathOf(Path.Combine("sprites", data.Folder));
            foreach (var (name, anim) in data.Animations)
            {
                var dir = Path.Combine(root, anim.Folder);
                var files = Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                if (files.Count == 0) throw new FileNotFoundException($"No frames in {dir}");

                if (anim.HoldFrame is int hold) files = new List<string> { files[Math.Clamp(hold, 0, files.Count - 1)] };
                else if (anim.SkipFirst && files.Count > 1) files.RemoveAt(0);

                var pivot = anim.Pivot ?? data.Pivot;
                set.Anims[name] = new SpriteAnim
                {
                    Name = name,
                    Frames = files.Select(LoadTexture).ToArray(),
                    Fps = anim.Fps,
                    Loop = anim.Loop,
                    Pivot = new Vector2(pivot[0], pivot[1]),
                    Facing = data.Facing >= 0 ? 1 : -1,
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
