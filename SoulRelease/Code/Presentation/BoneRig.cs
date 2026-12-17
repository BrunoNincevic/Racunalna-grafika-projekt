using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoulRelease.Data;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    // =============================================================================================
    // A small 2D cut-out ("paper doll") rig: painted parts hang on bones, bones hang on each other,
    // and animations turn and move the bones with keyframes. Everything lives in
    // Content/data/rigs/<name>.json, so poses and timing can be tuned without touching code.
    //
    // Units: rig pixels = pixels of the source art. "scale" turns them into canvas pixels.
    // Angles: degrees, clockwise on screen (y points down). The rig is authored facing right.
    // =============================================================================================

    public sealed class RigFile
    {
        /// <summary>Folder under Content/sprites with the part images (one PNG per part).</summary>
        public string Images { get; set; }
        /// <summary>Canvas pixels per rig pixel.</summary>
        public float Scale { get; set; } = 0.07f;
        /// <summary>Seconds to blend from one animation into the next.</summary>
        public float Blend { get; set; } = 0.12f;
        public List<RigBoneData> Bones { get; set; } = new();
        /// <summary>Back to front.</summary>
        public List<RigPartData> Parts { get; set; } = new();
        public Dictionary<string, RigAnimData> Animations { get; set; } = new();
        /// <summary>Game animation name (idle, run, jump...) to rig animation. Unlisted names play "idle".</summary>
        public Dictionary<string, string> Use { get; set; } = new();
    }

    public sealed class RigBoneData
    {
        public string Name { get; set; }
        public string Parent { get; set; }
        /// <summary>Where the bone sits in its parent's space, at rest.</summary>
        public float X { get; set; }
        public float Y { get; set; }
        public float Rot { get; set; }
    }

    public sealed class RigPartData
    {
        public string Image { get; set; }
        public string Bone { get; set; }
        /// <summary>The point of the image (pixels from its top-left) that sits on the bone.</summary>
        public float[] Pivot { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Rot { get; set; }
        public float Scale { get; set; } = 1f;
        /// <summary>Extra stretch along the image height (e.g. longer legs hidden under the coat).</summary>
        public float Sy { get; set; } = 1f;
        public bool FlipX { get; set; }
    }

    public sealed class RigAnimData
    {
        /// <summary>Seconds for one cycle.</summary>
        public float Length { get; set; } = 1f;
        public bool Loop { get; set; } = true;
        /// <summary>
        /// For moving animations: the run speed (canvas px/s) at which it plays at normal speed. Slower movement
        /// plays it slower, so the feet don't slide as much. 0 = always normal speed.
        /// </summary>
        public float SpeedRef { get; set; }
        /// <summary>Bone name to its tracks.</summary>
        public Dictionary<string, RigTrackData> Bones { get; set; } = new();
    }

    /// <summary>
    /// Keys per channel: [[at, value], ...] where at is 0..1 through the cycle. Values add to the rest pose
    /// (sx/sy multiply). Keys are joined by smooth curves; a looping animation wraps around.
    /// "phase" shifts this bone's timing (0.5 = half a cycle later): handy for the second leg.
    /// </summary>
    public sealed class RigTrackData
    {
        public float Phase { get; set; }
        public float[][] Rot { get; set; }
        public float[][] X { get; set; }
        public float[][] Y { get; set; }
        public float[][] Sx { get; set; }
        public float[][] Sy { get; set; }
    }

    /// <summary>A part image, plus half-size copies of it for drawing small without shimmer.</summary>
    public sealed class RigImage
    {
        public Texture[] Levels;
        public int Width, Height;
    }

    /// <summary>The loaded rig (shared): bones, parts, images, animations.</summary>
    public sealed class Rig : IDisposable
    {
        public readonly RigFile Data;
        public readonly string[] BoneNames;
        public readonly int[] Parent;       // -1 = root
        public readonly RigPartData[] Parts;
        public readonly int[] PartBone;
        public readonly RigImage[] Images;
        public readonly Dictionary<string, RigAnim> Anims = new();

        public Rig(RigFile data, GraphicsDevice device)
        {
            Data = data;
            BoneNames = data.Bones.Select(b => b.Name).ToArray();
            Parent = data.Bones.Select(b => b.Parent == null ? -1 : IndexOf(b.Parent, b.Name)).ToArray();
            for (int i = 0; i < Parent.Length; i++)
                if (Parent[i] >= i) throw new InvalidDataException($"rig: bone '{BoneNames[i]}' must come after its parent");
            Parts = data.Parts.ToArray();
            PartBone = Parts.Select(p => IndexOf(p.Bone, p.Image)).ToArray();

            var folder = GameData.PathOf(Path.Combine("sprites", data.Images ?? ""));
            var cache = new Dictionary<string, RigImage>();
            Images = Parts.Select(p => cache.TryGetValue(p.Image, out var img) ? img
                : cache[p.Image] = LoadImage(device, Path.Combine(folder, p.Image + ".png"))).ToArray();

            foreach (var (name, a) in data.Animations) Anims[name] = new RigAnim(name, a, this);
        }

        public int IndexOf(string bone, string user)
        {
            int i = Array.IndexOf(BoneNames, bone);
            if (i < 0) throw new InvalidDataException($"rig: unknown bone '{bone}' (used by {user})");
            return i;
        }

        /// <summary>
        /// Loads a PNG with premultiplied alpha, plus smaller copies (each half the size of the one before),
        /// so a big painting can be drawn small and still look clean.
        /// </summary>
        private static RigImage LoadImage(GraphicsDevice device, string path)
        {
            using var stream = File.OpenRead(path);
            using var image = Image.Load(stream);
            var buf = image.PixelBuffer[0];
            var px = buf.GetPixels<Color>();
            bool bgra = buf.Format is PixelFormat.B8G8R8A8_UNorm or PixelFormat.B8G8R8A8_UNorm_SRgb;
            int w = buf.Width, h = buf.Height;
            var levels = new List<Texture>();
            var rgba = new Vector4[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float a = c.A / 255f;
                float r = (bgra ? c.B : c.R) / 255f, b = (bgra ? c.R : c.B) / 255f;
                rgba[i] = new Vector4(r * a, c.G / 255f * a, b * a, a);
            }
            while (true)
            {
                var data = new Color[w * h];
                for (int i = 0; i < data.Length; i++) data[i] = new Color(rgba[i]);
                levels.Add(Texture.New2D(device, w, h, PixelFormat.R8G8B8A8_UNorm, data));
                if (w <= 8 || h <= 8 || levels.Count >= 6) break;
                // box filter down to half size (premultiplied, so edges don't get dark fringes)
                int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
                var next = new Vector4[nw * nh];
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int x0 = x * 2, y0 = y * 2, x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
                    next[y * nw + x] = (rgba[y0 * w + x0] + rgba[y0 * w + x1] + rgba[y1 * w + x0] + rgba[y1 * w + x1]) * 0.25f;
                }
                rgba = next; w = nw; h = nh;
            }
            return new RigImage { Levels = levels.ToArray(), Width = buf.Width, Height = buf.Height };
        }

        public void Dispose()
        {
            foreach (var img in Images.Distinct())
                foreach (var t in img.Levels) t.Dispose();
        }
    }

    /// <summary>A bone's offset from rest at one moment.</summary>
    public struct BonePose
    {
        public float X, Y, Rot, Sx, Sy;
        public static readonly BonePose Rest = new() { Sx = 1f, Sy = 1f };

        public static BonePose Lerp(in BonePose a, in BonePose b, float t) => new()
        {
            X = a.X + (b.X - a.X) * t, Y = a.Y + (b.Y - a.Y) * t, Rot = a.Rot + (b.Rot - a.Rot) * t,
            Sx = a.Sx + (b.Sx - a.Sx) * t, Sy = a.Sy + (b.Sy - a.Sy) * t,
        };
    }

    public sealed class RigAnim
    {
        public readonly string Name;
        public readonly RigAnimData Data;
        private readonly (int bone, RigTrackData track)[] tracks;

        public RigAnim(string name, RigAnimData data, Rig rig)
        {
            Name = name;
            Data = data;
            tracks = data.Bones.Select(kv => (rig.IndexOf(kv.Key, $"animation {name}"), kv.Value)).ToArray();
        }

        /// <summary>Fills pose (one entry per bone) for a time in seconds.</summary>
        public void Sample(float time, BonePose[] pose)
        {
            for (int i = 0; i < pose.Length; i++) pose[i] = BonePose.Rest;
            float u = Data.Loop ? Wrap(time / Data.Length) : Math.Clamp(time / Data.Length, 0f, 1f);
            foreach (var (bone, tr) in tracks)
            {
                float t = Data.Loop ? Wrap(u + tr.Phase) : u;
                ref var p = ref pose[bone];
                p.Rot = Curve(tr.Rot, t, 0f);
                p.X = Curve(tr.X, t, 0f);
                p.Y = Curve(tr.Y, t, 0f);
                p.Sx = Curve(tr.Sx, t, 1f);
                p.Sy = Curve(tr.Sy, t, 1f);
            }
        }

        private static float Wrap(float u) => u - MathF.Floor(u);

        /// <summary>Catmull-Rom through the keys: smooth, no stops at each key. Wraps around when looping.</summary>
        private float Curve(float[][] keys, float t, float none)
        {
            if (keys == null || keys.Length == 0) return none;
            int n = keys.Length;
            if (n == 1) return keys[0][1];
            bool loop = Data.Loop;
            // find the key span [k, k+1] holding t
            int k = n - 1;
            for (int i = 0; i < n - 1; i++) if (t < keys[i + 1][0]) { k = i; break; }
            float t0, t1, v1, v2;
            float v0, v3;
            if (t < keys[0][0] || k == n - 1)
            {
                if (!loop) return t < keys[0][0] ? keys[0][1] : keys[n - 1][1];
                // wrapping span: last key -> first key (+1)
                t0 = keys[n - 1][0]; t1 = keys[0][0] + 1f;
                if (t < keys[0][0]) t += 1f;
                v1 = keys[n - 1][1]; v2 = keys[0][1];
                v0 = keys[Math.Max(0, n - 2)][1]; v3 = keys[Math.Min(1, n - 1)][1];
            }
            else
            {
                t0 = keys[k][0]; t1 = keys[k + 1][0];
                v1 = keys[k][1]; v2 = keys[k + 1][1];
                v0 = k > 0 ? keys[k - 1][1] : loop ? keys[n - 1][1] : v1;
                v3 = k + 2 < n ? keys[k + 2][1] : loop ? keys[(k + 2) % n][1] : v2;
            }
            float s = t1 > t0 ? Math.Clamp((t - t0) / (t1 - t0), 0f, 1f) : 0f;
            float s2 = s * s, s3 = s2 * s;
            return 0.5f * (2f * v1 + (-v0 + v2) * s + (2f * v0 - 5f * v1 + 4f * v2 - v3) * s2 + (-v0 + 3f * v1 - 3f * v2 + v3) * s3);
        }
    }

    /// <summary>One character's copy of a rig: which animation plays, the blend between them, and drawing.</summary>
    public sealed class RigPlayer
    {
        public readonly Rig Rig;
        public RigAnim Current { get; private set; }
        public float Time { get; private set; }
        private RigAnim previous;
        private float previousTime, blend = 1f;
        private readonly BonePose[] pose, poseFrom;
        private readonly Vector2[] worldPos;
        private readonly float[] worldRot;

        public RigPlayer(Rig rig)
        {
            Rig = rig;
            int n = rig.BoneNames.Length;
            pose = new BonePose[n];
            poseFrom = new BonePose[n];
            worldPos = new Vector2[n];
            worldRot = new float[n];
            Play("idle");
        }

        /// <summary>Picks the rig animation for a game animation name (see "use" in the rig file).</summary>
        public void Follow(string gameAnim, float speedX, float dt)
        {
            string name = gameAnim != null && Rig.Data.Use.TryGetValue(gameAnim, out var mapped) ? mapped : "idle";
            Play(name);
            float rate = 1f;
            if (Current != null && Current.Data.SpeedRef > 0f) rate = Math.Clamp(speedX / Current.Data.SpeedRef, 0.45f, 1.3f);
            Update(dt * rate, dt);
        }

        public void Play(string name)
        {
            if (!Rig.Anims.TryGetValue(name, out var anim)) Rig.Anims.TryGetValue("idle", out anim);
            if (anim == null || anim == Current) return;
            previous = Current;
            previousTime = Time;
            blend = previous == null ? 1f : 0f;
            Current = anim;
            Time = 0f;
        }

        public void Update(float animDt, float realDt)
        {
            Time += animDt;
            previousTime += realDt;
            if (blend < 1f) blend = MathF.Min(1f, blend + realDt / MathF.Max(0.001f, Rig.Data.Blend));
        }

        /// <summary>Sets an animation and time directly (test pictures).</summary>
        public void Pose(string name, float time)
        {
            Current = Rig.Anims.TryGetValue(name, out var a) ? a : Current;
            Time = time;
            blend = 1f;
        }

        /// <summary>Draws the character with its feet at <paramref name="feet"/> (canvas pixels, may be fractional).</summary>
        public void Draw(PixelRenderer r, Vector2 feet, int facing, Color tint, float scale = 0f)
        {
            if (scale <= 0f) scale = Rig.Data.Scale;
            Current?.Sample(Time, pose);
            if (blend < 1f && previous != null)
            {
                previous.Sample(previousTime, poseFrom);
                float t = blend * blend * (3f - 2f * blend);
                for (int i = 0; i < pose.Length; i++) pose[i] = BonePose.Lerp(poseFrom[i], pose[i], t);
            }

            var bones = Rig.Data.Bones;
            for (int i = 0; i < bones.Count; i++)
            {
                var b = bones[i];
                var local = new Vector2(b.X + pose[i].X, b.Y + pose[i].Y);
                float rot = MathUtil.DegreesToRadians(b.Rot + pose[i].Rot);
                int p = Rig.Parent[i];
                if (p < 0) { worldPos[i] = local; worldRot[i] = rot; }
                else { worldPos[i] = worldPos[p] + Rotate(local, worldRot[p]); worldRot[i] = worldRot[p] + rot; }
            }

            float f = facing < 0 ? -1f : 1f;
            float screenScale = scale * r.BackdropScale;
            for (int i = 0; i < Rig.Parts.Length; i++)
            {
                var part = Rig.Parts[i];
                int bi = Rig.PartBone[i];
                var img = Rig.Images[i];
                float s = scale * part.Scale;
                var bp = pose[bi];
                var at = worldPos[bi] + Rotate(new Vector2(part.X, part.Y), worldRot[bi]);
                float angle = worldRot[bi] + MathUtil.DegreesToRadians(part.Rot);

                // the copy whose pixels are closest to (but not smaller than) screen pixels
                int level = 0;
                float texel = screenScale * part.Scale * MathF.Max(bp.Sx, bp.Sy);
                while (level + 1 < img.Levels.Length && texel * (1 << (level + 1)) <= 1f) level++;
                var tex = img.Levels[level];
                float k = (float)tex.Width / img.Width;

                bool flip = part.FlipX ^ (f < 0f);
                var pivot = new Vector2(part.Pivot?[0] ?? img.Width / 2f, part.Pivot?[1] ?? img.Height / 2f);
                if (flip) pivot.X = img.Width - pivot.X;
                var pos = new Vector2(feet.X + f * at.X * scale, feet.Y + at.Y * scale);
                r.DrawPart(tex, pos, pivot * k, new Vector2(s * bp.Sx / k, s * part.Sy * bp.Sy / k), f * angle, flip, tint);
            }
        }

        /// <summary>Small dots on every bone joint of the last Draw (for checking the rig).</summary>
        public void DrawJoints(PixelRenderer r, Vector2 feet, int facing, float scale)
        {
            float f = facing < 0 ? -1f : 1f;
            foreach (var p in worldPos)
                r.DrawPart(r.White, new Vector2(feet.X + f * p.X * scale - 1f, feet.Y + p.Y * scale - 1f), Vector2.Zero, new Vector2(2f), 0f, false, new Color(80, 255, 120));
        }

        private static Vector2 Rotate(Vector2 v, float a)
        {
            float c = MathF.Cos(a), s = MathF.Sin(a);
            return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
        }
    }
}
