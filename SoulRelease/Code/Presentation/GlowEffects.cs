using System;
using System.Collections.Generic;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// What shines by itself in the dark, drawn in the glow layer (PixelRenderer.BeginGlow):
    /// - golden sparks: a burst when the soul leaves, a trail behind it on the way home, a burst when it is back;
    /// - golden eyes: while the soul is out every enemy's eyes glint, brighter the closer it is to the soul's light.
    /// Eye positions per animation frame are in Content/data/eyes.json (made by tools/find_eyes.ps1).
    /// </summary>
    public sealed class GlowEffects
    {
        private static readonly Color SparkHot = new(255, 236, 170);
        private static readonly Color SparkCool = new(210, 96, 24);
        private static readonly Color EyeGold = new(255, 200, 90);

        /// <summary>Trail sparks per second while the soul flies home.</summary>
        public float TrailRate = 90f;
        /// <summary>Eye brightness far from the light (0..1) and how far (in light radii) the light makes them brighter.</summary>
        public float EyeBase = 0.35f;
        public float EyeReach = 2.2f;

        private readonly Particles sparks = new();
        // sprite folder -> animation folder -> per PNG file: x, y (and x2, y2 for a second eye), in frame pixels as the art faces
        private readonly Dictionary<string, Dictionary<string, float[][]>> eyes;

        private PlayerController player;
        private SoulOrb.State lastSoul;
        private Vector2 lastSoulPos;
        private float trailCarry;

        public GlowEffects()
        {
            try { eyes = GameData.Load<Dictionary<string, Dictionary<string, float[][]>>>("data/eyes.json"); }
            catch (System.IO.FileNotFoundException) { eyes = new(); }
        }

        /// <summary>Gameplay step (GameClock.Delta): emits and moves sparks.</summary>
        public void Update(PlayerController hero, float dt)
        {
            if (hero != player) { player = hero; sparks.Clear(); lastSoul = SoulOrb.State.Held; }
            var soul = hero?.Soul;
            if (soul != null && dt > 0f)
            {
                var pos = soul.Position;
                if (lastSoul == SoulOrb.State.Held && soul.Current == SoulOrb.State.Out) Burst(pos, 10, 70f);
                if (soul.Current == SoulOrb.State.Returning)
                {
                    var vel = (pos - lastSoulPos) / dt;
                    trailCarry += TrailRate * dt;
                    for (; trailCarry >= 1f; trailCarry -= 1f)
                    {
                        // spread along this frame's path so the trail has no gaps at high speed
                        var at = Vector2.Lerp(lastSoulPos, pos, sparks.Range(0f, 1f)) + new Vector2(sparks.Range(-2f, 2f), sparks.Range(-2f, 2f));
                        var v = -vel * 0.12f + new Vector2(sparks.Range(-22f, 22f), sparks.Range(-26f, 8f));
                        sparks.Emit(at, v, sparks.Range(0.35f, 0.75f), SparkHot, SparkCool, 50f, sparks.Range(1f, 2.2f));
                    }
                }
                if (lastSoul == SoulOrb.State.Returning && soul.Current == SoulOrb.State.Held) Burst(pos, 16, 90f);
                lastSoul = soul.Current;
                lastSoulPos = pos;
            }
            sparks.Update(dt);
        }

        /// <summary>A colour as light for the glow layer: scaled by k, alpha 0.</summary>
        private static Color Glow(Color c, float k) => new((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k), (byte)0);

        private void Burst(Vector2 at, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                float a = sparks.Range(0f, MathF.PI * 2f);
                float s = sparks.Range(0.35f, 1f) * speed;
                sparks.Emit(at, new Vector2(MathF.Cos(a), MathF.Sin(a)) * s, sparks.Range(0.3f, 0.6f), SparkHot, SparkCool, 70f, sparks.Range(1.1f, 2f), Look.Streak);
            }
        }

        public void Draw(PixelRenderer r, IEnumerable<EnemyActor> enemies, SoulLighting light)
        {
            sparks.Draw(r);
            if (light.Darkness <= 0.01f) return;
            foreach (var e in enemies) DrawEyes(r, e, light);
        }

        private void DrawEyes(PixelRenderer r, EnemyActor e, SoulLighting light)
        {
            if (!e.Alive || e.Current == EnemyActor.State.Spawning || e.Seen < 0.05f) return;
            var anim = e.Animator.Current;
            var set = e.Data.Sprites;
            if (anim == null || set?.Folder == null || !set.Animations.TryGetValue(anim.Name, out var animData) || animData.Folder == null) return;
            if (!eyes.TryGetValue(set.Folder, out var byAnim) || !byAnim.TryGetValue(animData.Folder, out var files)) return;
            int frame = e.Animator.Frame;
            // Which PNG file this frame is (as SpriteLibrary picks them)
            int file = animData.Frames is { Length: >= 1 } ? animData.Frames[0] + frame
                : animData.HoldFrame ?? (animData.SkipFirst ? frame + 1 : frame);
            if (file < 0 || file >= files.Length || files[file] == null) return;

            // Same placement as PixelRenderer.DrawSprite
            var src = anim.SourceOf(frame);
            float s = anim.Scale;
            bool flip = e.Facing != anim.Facing;
            float left = r.Snap(e.Body.Feet.X - (flip ? src.Width - anim.Pivot.X : anim.Pivot.X) * s);
            float top = r.Snap(e.Body.Feet.Y - anim.PivotYOf(frame) * s);
            float size = MathF.Max(1f, MathF.Round(s));

            var pts = files[file];
            for (int i = 0; i + 1 < pts.Length; i += 2)
            {
                float ex = flip ? src.Width - 1 - pts[i] : pts[i];
                var at = new Vector2(left + MathF.Floor(ex * s), top + MathF.Floor(pts[i + 1] * s));
                if (e.Data.Brain == "wallcrawler")
                {
                    // drawn turned around the spot it clings to (PixelRenderer.DrawRotated)
                    var (hold, angle) = e.Clinging;
                    float dx = (ex + 0.5f - (flip ? src.Width - anim.Pivot.X : anim.Pivot.X)) * s, dy = (pts[i + 1] + 0.5f - anim.Pivot.Y) * s;
                    float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
                    at = new Vector2(MathF.Floor(r.Snap(hold.X) + dx * cos - dy * sin), MathF.Floor(r.Snap(hold.Y) + dx * sin + dy * cos));
                }
                float near = Math.Clamp(1f - Vector2.Distance(at, light.LightPos) / (light.Radius * EyeReach), 0f, 1f);
                if (e.Lured) near = MathF.Max(near, 0.8f); // entranced: staring right into the soul's light
                float k = e.Seen * light.Darkness * (EyeBase + (1f - EyeBase) * near);
                r.FillRect(at.X, at.Y, size, size, Glow(EyeGold, MathF.Min(1f, k * 1.25f)));
                // a faint glint around it (the brightest eyes also catch the bloom)
                var halo = Glow(EyeGold, k * 0.3f);
                r.FillRect(at.X - 1, at.Y, 1, size, halo);
                r.FillRect(at.X + size, at.Y, 1, size, halo);
                r.FillRect(at.X, at.Y - 1, size, 1, halo);
                r.FillRect(at.X, at.Y + size, size, 1, halo);
            }
        }
    }
}
