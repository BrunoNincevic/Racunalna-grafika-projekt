using System;
using System.Collections.Generic;
using System.IO;
using SoulRelease.Data;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Presentation
{
    // ---------------------------------------------------------------- data (Content/levels/*_art.json)

    public sealed class WorldArtData
    {
        public float[] FogColor { get; set; } = { 0.4f, 0.44f, 0.58f };
        public string Rock { get; set; }
        public string Masonry { get; set; }
        public float[] StoneTint { get; set; } = { 1f, 1f, 1f };
        /// <summary>Props you stand on are solid: no jumping up through them, you go round (false = one-way ledges).</summary>
        public bool SolidLedges { get; set; }
        /// <summary>Props you can't stand on are only scenery: this much darker, and this far sunk into the fog, so the parts you stand on stand out.</summary>
        public float SceneryShade { get; set; } = 1f;
        public float SceneryHaze { get; set; }
        /// <summary>Which part of the map the menu shows (top left corner, tiles).</summary>
        public float[] MenuView { get; set; } = { 0f, 0f };
        /// <summary>How the acid ("~" in the level) looks (left out = the usual green).</summary>
        public AcidLookData Acid { get; set; }
        public List<ZoneData> Zones { get; set; } = new();
        public List<BackWallData> Walls { get; set; } = new();
        public List<BackdropData> Backdrops { get; set; } = new();
        public Dictionary<string, PropImageData> Images { get; set; } = new();
        public List<PropData> Props { get; set; } = new();

        public sealed class ZoneData { public string Kind { get; set; } public int[] Box { get; set; } }
        public sealed class BackWallData
        {
            public int[] Box { get; set; }
            public string Image { get; set; }
            public float Shade { get; set; } = 0.3f;
            public float[] Ragged { get; set; } = { 0f, 0f, 0f };
            /// <summary>The picture stands on the lower edge of the box instead of hanging from its top.</summary>
            public bool Bottom { get; set; }
        }
        public sealed class BackdropData
        {
            public string Image { get; set; }
            public float Factor { get; set; }
            public float FactorY { get; set; }
            public float Bottom { get; set; } = 360f;
            public float[] Tint { get; set; } = { 1f, 1f, 1f };
            public float Saturation { get; set; } = 1f;
            public int[] Fill { get; set; }
        }
        public sealed class PropImageData
        {
            public string File { get; set; }
            public float Line { get; set; }
            /// <summary>Where you can stand: from x, to x, pixels under the line (left out = on it).</summary>
            public int[][] Walk { get; set; } = Array.Empty<int[]>();
            /// <summary>Only this many rows of the picture are used (0 = all).</summary>
            public int Crop { get; set; }
            public float[] Tint { get; set; } = { 1f, 1f, 1f };
            public float Saturation { get; set; } = 1f;
            public float[][] Lights { get; set; } = Array.Empty<float[]>();
        }
        public sealed class PropData
        {
            public string Image { get; set; }
            public float X { get; set; }
            public float Y { get; set; }
            public bool Flip { get; set; }
            /// <summary>Drawn behind the ground instead of in front of it.</summary>
            public bool Behind { get; set; }
            /// <summary>Cut off at this column (tiles).</summary>
            public float? To { get; set; }
            /// <summary>... or before this one.</summary>
            public float? From { get; set; }
            /// <summary>Repeated downwards over this many tiles (a long chain, a tall pier).</summary>
            public float Down { get; set; }
            /// <summary>Only to look at: you can't stand on it, even if its picture has a "walk".</summary>
            public bool NoWalk { get; set; }
        }

        /// <summary>A map's tiles: its text file, plus the places you can stand on its props.</summary>
        public static TileMap LoadMap(MapData map)
        {
            var tiles = TileMap.Load(GameData.PathOf(map.Level));
            if (map.World == null) return tiles;
            var art = GameData.Load<WorldArtData>(map.World);
            foreach (var p in art.Props)
            {
                if (!art.Images.TryGetValue(p.Image, out var image)) throw new InvalidDataException($"{map.World}: no image \"{p.Image}\"");
                if (p.NoWalk) continue;
                foreach (var walk in image.Walk)
                {
                    float left = p.X * TileMap.TileSize, a = walk[0], b = walk[1], under = walk.Length > 2 ? walk[2] : 0f;
                    if (p.Flip) { float w = WidthOf(image); (a, b) = (w - b, w - a); }
                    if (p.From is { } from) a = MathF.Max(a, (from - p.X) * TileMap.TileSize);
                    if (p.To is { } to) b = MathF.Min(b, (to - p.X) * TileMap.TileSize);
                    if (b - a < 8f) continue;
                    tiles.AddLedge((int)MathF.Round((left + a) / TileMap.TileSize), (int)MathF.Round((left + b) / TileMap.TileSize) - 1, (int)MathF.Round(p.Y + under / TileMap.TileSize), art.SolidLedges);
                }
            }
            return tiles;
        }

        private static int WidthOf(PropImageData image)
        {
            using var stream = File.OpenRead(GameData.PathOf(image.File));
            using var picture = Image.Load(stream);
            return picture.Description.Width;
        }
    }

    // ---------------------------------------------------------------- runtime

    /// <summary>
    /// A big scrolling map. The ground is painted once, pixel by pixel, from the level's tiles: a stone texture that
    /// sinks into darkness away from the open air, with worn edges, a lit top and dead grass, so it reads as one mass
    /// of rock instead of repeated tiles. Everything else is pictures: walls behind the fight, props (some of which
    /// you can stand on) and far layers that pass slower than the ground.
    /// </summary>
    public sealed class WorldArt : IDisposable
    {
        private const int T = TileMap.TileSize;
        private readonly WorldArtData data;
        private readonly GraphicsDevice device;
        private readonly ParallaxBackground sky;
        private readonly List<Texture> owned = new();
        private readonly int w, h; // world size in pixels
        private Texture ground, back;

        private sealed class Backdrop { public WorldArtData.BackdropData Data; public Texture Tex; public Color Fill; }
        private sealed class Prop { public string Name; public bool Gone; public Texture Tex; public Vector2 At; public bool Flip, Behind; public float Cut, Width, Tall; public float[][] Lights; }
        private readonly List<Backdrop> backdrops = new();
        private readonly List<Prop> props = new();
        private float time;

        public Vector3 FogColor => new(data.FogColor[0], data.FogColor[1], data.FogColor[2]);
        public AcidLookData Acid => data.Acid;
        public Vector2 MenuView => new(data.MenuView[0] * T, data.MenuView[1] * T);

        public WorldArt(GraphicsDevice device, WorldArtData data, TileMap map)
        {
            this.device = device;
            this.data = data;
            w = (int)map.PixelWidth; h = (int)map.PixelHeight;
            sky = new ParallaxBackground(device, "sky");
            foreach (var b in data.Backdrops)
            {
                var pic = Load(b.Image); pic.Grade(b.Tint, b.Saturation);
                backdrops.Add(new Backdrop { Data = b, Tex = Upload(pic), Fill = b.Fill == null ? Color.Transparent : new Color((byte)b.Fill[0], (byte)b.Fill[1], (byte)b.Fill[2]) });
            }
            var textures = new Dictionary<string, (Texture Tex, int W)>();
            foreach (var p in data.Props)
            {
                var image = data.Images[p.Image];
                bool scenery = p.NoWalk || image.Walk.Length == 0;
                string key = scenery ? p.Image + "~scenery" : p.Image;
                if (!textures.TryGetValue(key, out var t))
                {
                    var pic = Load(image.File); pic.Grade(image.Tint, image.Saturation, keepFlames: image.Lights.Length > 0);
                    if (scenery) pic.Sink(data.SceneryShade, data.SceneryHaze, FogColor, keepFlames: image.Lights.Length > 0);
                    if (image.Crop > 0) pic.H = Math.Min(pic.H, image.Crop);
                    textures[key] = t = (Upload(pic), pic.W);
                }
                float cut = p.From is { } from ? MathF.Max(0f, (from - p.X) * T) : 0f;
                int rows = image.Crop > 0 ? Math.Min(image.Crop, t.Tex.Height) : t.Tex.Height;
                for (int part = 0; part == 0 || part * rows < p.Down * T; part++) props.Add(new Prop
                {
                    Name = p.Image, Tex = t.Tex, At = new Vector2(p.X * T, p.Y * T - image.Line + part * rows), Flip = p.Flip, Behind = p.Behind, Lights = image.Lights,
                    Tall = p.Down > 0f ? MathF.Min(rows, p.Down * T - part * rows) : rows, Cut = cut, Width = (p.To is { } to ? MathF.Min(t.W, (to - p.X) * T) : t.W) - cut,
                });
            }
            Paint(map);
        }

        public void Update(float dt) { time += dt; sky.Update(new Vector2(PixelRenderer.Width / 2f, 0f), dt); }

        // ------------------------------------------------------------------ drawing

        public void Draw(PixelRenderer r)
        {
            sky.Draw(r, front: false);
            r.BeginBackdrop();
            float low = MathF.Max(0f, h - PixelRenderer.Height);
            foreach (var b in backdrops)
            {
                int bw = b.Tex.Width, bh = b.Tex.Height;
                float y = b.Data.Bottom - bh + (low - r.View.Y) * b.Data.FactorY, x = -r.View.X * b.Data.Factor;
                for (int i = 0; x + i * bw < PixelRenderer.Width; i++)
                    if (x + (i + 1) * bw > 0f) r.DrawSmooth(b.Tex, x + i * bw, y, Color.White, flip: i % 2 == 1); // every second one mirrored: no seams
                if (b.Fill.A > 0 && y + bh < PixelRenderer.Height) r.FillSmooth(0, y + bh - 1f, PixelRenderer.Width, PixelRenderer.Height - y - bh + 1f, b.Fill);
            }
            r.EndBackdrop();

            Screenful(r, back);
            foreach (var p in props) if (p.Behind) DrawProp(r, p);
            Screenful(r, groundNow ?? ground);
            DrawPatch(r);
            foreach (var p in props) if (!p.Behind) DrawProp(r, p);
        }

        private static void DrawProp(PixelRenderer r, Prop p)
        {
            if (p.Gone || !r.Sees(p.At.X + p.Cut, p.At.Y, p.Width, p.Tall)) return;
            var part = new RectangleF(p.Flip ? p.Tex.Width - p.Cut - p.Width : p.Cut, 0f, p.Width, p.Tall);
            r.DrawPiece(p.Tex, part, p.At.X + p.Cut, p.At.Y, Color.White, p.Flip);
        }

        /// <summary>The part of a picture as big as the world that is on screen.</summary>
        private void Screenful(PixelRenderer r, Texture tex)
        {
            int x = Math.Clamp((int)MathF.Floor(r.View.X), 0, w), y = Math.Clamp((int)MathF.Floor(r.View.Y), 0, h);
            r.DrawPiece(tex, new RectangleF(x, y, Math.Min(PixelRenderer.Width + 1, w - x), Math.Min(PixelRenderer.Height + 1, h - y)), x, y, Color.White);
        }

        public void CollectLights(PixelRenderer r)
        {
            sky.CollectLights(r.SceneLights);
            foreach (var p in props)
                foreach (var l in p.Gone ? Array.Empty<float[]>() : p.Lights)
                {
                    var at = p.At + new Vector2(p.Flip ? p.Tex.Width - l[0] : l[0], l[1]);
                    if (!r.Sees(at.X - l[2], at.Y - l[2], l[2] * 2f, l[2] * 2f)) continue;
                    float k = 1f - l[6] * (0.5f + 0.5f * MathF.Sin(time * 9.1f + at.X) * MathF.Sin(time * 13.7f + at.X * 0.3f));
                    r.SceneLights.Add(new SceneLight(at - r.View, l[2], new Vector3(l[3], l[4], l[5]) * k, always: true));
                }
        }

        // ------------------------------------------------------------------ breaking it up during a run

        /// <summary>A prop taken off the map: its picture and where it stood, to let it fall or fly apart.</summary>
        public sealed record Piece(Texture Tex, Vector2 At, bool Flip);

        private Texture patch;
        private Vector2 patchAt;
        private float patchRise = -1f; // from this height (world pixels) down: the floor on its way up
        private int[] risingBox;
        private sealed class Repaint { public Picture Filled, Broken; public Picture[] Parts; public Vector2[] PartsAt; }
        private System.Threading.Tasks.Task<Repaint> painting;
        private Texture groundNow, broken; // the whole ground with stone knocked out of it

        /// <summary>A new run: everything stands again.</summary>
        public void Restore()
        {
            foreach (var p in props) p.Gone = false;
            patch = groundNow = null;
            patchRise = -1f;
        }

        /// <summary>Takes the prop with this picture nearest to a column (tiles) off the map, if there is one that near (tiles).</summary>
        public Piece Take(string image, float column, float within = 1000f)
        {
            Prop best = null;
            foreach (var p in props)
                if (p.Name == image && !p.Gone && (best == null || MathF.Abs(p.At.X - column * T) < MathF.Abs(best.At.X - column * T))) best = p;
            if (best == null || MathF.Abs(best.At.X - column * T) > within * T) return null;
            best.Gone = true;
            return new Piece(best.Tex, best.At, best.Flip);
        }

        /// <summary>
        /// Starts painting how the ground looks with these tiles [left, top, right, bottom] filled with stone, and with
        /// the boxes in "breaks" knocked out after that. It takes a while, so it runs beside the game; ShowFilled and
        /// Break put it in place.
        /// </summary>
        public void PrepareFilled(TileMap map, int[] box, int[][] breaks = null)
        {
            if (painting != null) return;
            risingBox = box;
            var solid = new bool[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int tx = x / T, ty = y / T;
                solid[y * w + x] = map.Get(tx, ty) == TileKind.Solid || tx >= box[0] && tx <= box[2] && ty >= box[1] && ty <= box[3];
            }
            var kinds = Kinds(map);
            // a little wider than the hole: the stone round it is lit differently once it is closed
            int x0 = (box[0] - 4) * T, y0 = box[1] * T, x1 = (box[2] + 5) * T, y1 = Math.Min(h, (box[3] + 5) * T); // and deeper: the old floor is inside the stone now
            patchAt = new Vector2(x0, y0);
            painting = System.Threading.Tasks.Task.Run(() =>
            {
                var px = PaintGround(solid, kinds);
                var part = new Picture { W = x1 - x0, H = y1 - y0, Px = new Color[(x1 - x0) * (y1 - y0)] };
                for (int y = 0; y < part.H; y++) Array.Copy(px, (y0 + y) * w + x0, part.Px, y * part.W, part.W);
                var result = new Repaint { Filled = part };
                if (breaks == null || breaks.Length == 0) return result;
                result.Parts = new Picture[breaks.Length]; result.PartsAt = new Vector2[breaks.Length];
                for (int i = 0; i < breaks.Length; i++)
                {
                    var b = breaks[i];
                    int left = b[0] * T, top = b[1] * T;
                    var cut = new Picture { W = (b[2] + 1) * T - left, H = (b[3] + 1) * T - top };
                    cut.Px = new Color[cut.W * cut.H];
                    for (int y = 0; y < cut.H; y++)
                    {
                        Array.Copy(px, (top + y) * w + left, cut.Px, y * cut.W, cut.W);
                        Array.Clear(solid, (top + y) * w + left, cut.W);
                    }
                    result.Parts[i] = cut; result.PartsAt[i] = new Vector2(left, top);
                }
                result.Broken = new Picture { W = w, H = h, Px = PaintGround(solid, kinds) };
                return result;
            });
        }

        /// <summary>The filled hole. from: only as high as this (world pixels), its stone still on the way up.</summary>
        public void ShowFilled(float from = -1f)
        {
            if (painting == null) return;
            filled ??= Upload(painting.Result.Filled);
            patch = filled;
            patchRise = from;
        }
        private Texture filled;

        /// <summary>Knocks the prepared "breaks" out of the ground: their pictures, to let them fly apart.</summary>
        public List<Piece> Break()
        {
            var pieces = new List<Piece>();
            if (painting?.Result.Broken == null) return pieces;
            groundNow = broken ??= Upload(painting.Result.Broken);
            patch = null; // the filled hole is in it too
            partArt ??= Array.ConvertAll(painting.Result.Parts, Upload);
            for (int i = 0; i < partArt.Length; i++) pieces.Add(new Piece(partArt[i], painting.Result.PartsAt[i], false));
            return pieces;
        }
        private Texture[] partArt;

        private void DrawPatch(PixelRenderer r)
        {
            if (patch == null) return;
            if (patchRise < 0f) { r.DrawPiece(patch, new RectangleF(0, 0, patch.Width, patch.Height), patchAt.X, patchAt.Y, Color.White); return; }
            // the stone of the hole itself, pushed up from below
            float left = risingBox[0] * T, wide = (risingBox[2] - risingBox[0] + 1) * T, tall = patchAt.Y + patch.Height - patchRise;
            if (tall > 0f) r.DrawPiece(patch, new RectangleF(left - patchAt.X, 0, wide, tall), left, patchRise, Color.White);
        }

        // ------------------------------------------------------------------ pictures

        private sealed class Picture
        {
            public int W, H; public Color[] Px;

            /// <summary>Repeats without a seam: every second copy is mirrored.</summary>
            public Color At(int x, int y) => Px[Fold(y, H) * W + Fold(x, W)];
            private static int Fold(int v, int n) { v %= 2 * n; if (v < 0) v += 2 * n; return v < n ? v : 2 * n - 1 - v; }

            /// <summary>Pulls a picture towards the game's cold, dark colours.</summary>
            /// <summary>Darker and into the fog: for scenery behind the play.</summary>
            public void Sink(float shade, float haze, Vector3 fog, bool keepFlames)
            {
                for (int i = 0; i < Px.Length; i++)
                {
                    var c = Px[i];
                    if (c.A == 0 || keepFlames && c.R > 200 && c.R - c.B > 70) continue;
                    float F(float v, float f) => v * shade * (1f - haze) + f * 110f * haze;
                    Px[i] = new Color(Byte(F(c.R, fog.X)), Byte(F(c.G, fog.Y)), Byte(F(c.B, fog.Z)), c.A);
                }
            }

            public void Grade(float[] tint, float saturation, bool keepFlames = false)
            {
                for (int i = 0; i < Px.Length; i++)
                {
                    var c = Px[i];
                    if (c.A == 0) { Px[i] = Color.Transparent; continue; }
                    if (keepFlames && c.R > 200 && c.R - c.B > 70) continue;
                    float grey = c.R * 0.3f + c.G * 0.59f + c.B * 0.11f;
                    Px[i] = new Color(Byte((grey + (c.R - grey) * saturation) * tint[0]), Byte((grey + (c.G - grey) * saturation) * tint[1]), Byte((grey + (c.B - grey) * saturation) * tint[2]), c.A);
                }
            }
        }

        private static byte Byte(float v) => (byte)Math.Clamp(v, 0f, 255f);

        private static Picture Load(string relative)
        {
            using var stream = File.OpenRead(GameData.PathOf(relative));
            using var image = Image.Load(stream);
            var buffer = image.PixelBuffer[0];
            var px = buffer.GetPixels<Color>();
            if (buffer.Format is PixelFormat.B8G8R8A8_UNorm or PixelFormat.B8G8R8A8_UNorm_SRgb)
                for (int i = 0; i < px.Length; i++) px[i] = new Color(px[i].B, px[i].G, px[i].R, px[i].A);
            return new Picture { W = buffer.Width, H = buffer.Height, Px = px };
        }

        private Texture Upload(Picture p)
        {
            var px = new Color[p.W * p.H];
            for (int i = 0; i < px.Length; i++) { var c = p.Px[i]; px[i] = new Color((byte)(c.R * c.A / 255), (byte)(c.G * c.A / 255), (byte)(c.B * c.A / 255), c.A); }
            var tex = Texture.New2D(device, p.W, p.H, PixelFormat.R8G8B8A8_UNorm, px);
            owned.Add(tex);
            return tex;
        }

        // ------------------------------------------------------------------ painting the ground

        private static float Hash(int x, int y)
        {
            uint n = (uint)(x * 374761393 + y * 668265263);
            n = (n ^ (n >> 13)) * 1274126177;
            return (n ^ (n >> 16)) / (float)uint.MaxValue;
        }

        /// <summary>Smooth random hills, 0..1.</summary>
        private static float Noise(float x, float y)
        {
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            return MathUtil.Lerp(MathUtil.Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx), MathUtil.Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx), fy);
        }

        /// <summary>For every pixel, how far it is to the nearest one where <paramref name="from"/> is true (up to about 90).</summary>
        private float[] Distance(Func<int, bool> from)
        {
            const float far = 90f, diag = 1.41f;
            var d = new float[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = from(i) ? 0f : far;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x; float v = d[i];
                if (x > 0) v = MathF.Min(v, d[i - 1] + 1f);
                if (y > 0) { v = MathF.Min(v, d[i - w] + 1f); if (x > 0) v = MathF.Min(v, d[i - w - 1] + diag); if (x < w - 1) v = MathF.Min(v, d[i - w + 1] + diag); }
                d[i] = v;
            }
            for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x; float v = d[i];
                if (x < w - 1) v = MathF.Min(v, d[i + 1] + 1f);
                if (y < h - 1) { v = MathF.Min(v, d[i + w] + 1f); if (x > 0) v = MathF.Min(v, d[i + w - 1] + diag); if (x < w - 1) v = MathF.Min(v, d[i + w + 1] + diag); }
                d[i] = v;
            }
            return d;
        }

        private static Color Mix(Color c, float k, Color to, float t) =>
            new(Byte(MathUtil.Lerp(c.R * k, to.R, t)), Byte(MathUtil.Lerp(c.G * k, to.G, t)), Byte(MathUtil.Lerp(c.B * k, to.B, t)), (byte)255);

        private static readonly Color Deep = new(11, 9, 16);

        private void Paint(TileMap map)
        {
            var solid = new bool[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) solid[y * w + x] = map.Get(x / T, y / T) == TileKind.Solid;
            var kinds = Kinds(map);

            var px = PaintGround(solid, kinds);
            Grass(px, solid, kinds, map);
            ground = Upload(new Picture { W = w, H = h, Px = px });
            back = Upload(new Picture { W = w, H = h, Px = PaintWalls(solid) });
        }

        private char[,] Kinds(TileMap map)
        {
            var kinds = new char[map.Width, map.Height];
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                foreach (var z in data.Zones)
                    if (x >= z.Box[0] && x < z.Box[2] && y >= z.Box[1] && y < z.Box[3]) kinds[x, y] = z.Kind[0]; // m(asonry), c(ave), h(idden: a prop is drawn there instead)
            return kinds;
        }

        private Color[] PaintGround(bool[] solid, char[,] kinds)
        {
            var inside = Distance(i => !solid[i]); // how deep in the stone
            var rock = Load(data.Rock); rock.Grade(data.StoneTint, 0.45f);
            var bricks = Load(data.Masonry); bricks.Grade(data.StoneTint, 0.45f);
            var px = new Color[w * h];
            for (int x = 0; x < w; x++)
            {
                int top = 0; // where the stone above this pixel begins
                for (int y = 0; y < h; y++)
                {
                    int i = y * w + x;
                    char kind = kinds[x / T, y / T];
                    if (!solid[i]) { top = y + 1; continue; }
                    if (kind == 'h') continue;
                    int below = y - top; // pixels under the surface
                    float d = inside[i];
                    // worn edges at the sides and underneath; the walking surface stays true
                    float worn = kind == 'm' ? (Noise(x * 0.21f, y * 0.21f) > 0.72f ? 2f : 0f) : Noise(x * 0.13f, y * 0.13f) * 5f;
                    if (d <= worn && (top == 0 || below > 5) && x > 1 && x < w - 2) continue;

                    // light dies away inside the stone, in steps with a rough edge so it stays pixel art
                    float depth = d - worn + (Hash(x, y) - 0.5f) * 5f + (Noise(x * 0.05f, y * 0.05f) - 0.5f) * 16f;
                    float t = MathF.Floor(Math.Clamp((depth - 3f) / 38f, 0f, 1f) * 9f) / 9f;
                    float k = 0.62f - 0.12f * t;
                    if (d - worn < 2f && below > 5) k *= 0.62f; // dark outline
                    var c = Mix((kind == 'm' ? bricks : rock).At(x, y), k, Deep, t);
                    px[i] = top > 0 ? Surface(x, y, below, top, kind, c) : c;
                }
            }
            return px;
        }

        /// <summary>The first few pixels under the open air: slabs on built stone, bare lit rock in caves, dead grass outside.</summary>
        private static Color Surface(int x, int y, int below, int top, char kind, Color stone)
        {
            if (kind == 'm')
            {
                if (below >= 6) return stone;
                int slab = x / 23 * 23 + (int)(Hash(x / 23, top) * 7f);
                if (below == 0) return new Color(134, 128, 148);
                if (below == 5 || x == slab) return new Color(26, 23, 33);
                return Mix(new Color(84, 79, 97), 0.86f + Hash(x / 3, y) * 0.24f - below * 0.05f, Deep, 0f);
            }
            if (kind == 'c')
            {
                if (below >= 2 + Noise(x * 0.2f, 3f) * 3f) return stone;
                return below == 0 ? new Color(98, 96, 112) : Mix(new Color(66, 64, 78), 0.8f + Hash(x, y) * 0.3f, Deep, 0f);
            }
            float turf = 3f + Noise(x * 0.17f, 7f) * 6f + (Hash(x, 5) > 0.7f ? 3f : 0f);
            if (below >= turf) return stone;
            return below == 0 ? new Color(118, 124, 116) : Mix(Hash(x, y / 2) > 0.5f ? new Color(62, 70, 64) : new Color(48, 54, 54), 1.05f - below * 0.05f, Deep, 0f);
        }

        /// <summary>Blades of dead grass standing on the open ground.</summary>
        private void Grass(Color[] px, bool[] solid, char[,] kinds, TileMap map)
        {
            for (int x = 1; x < w - 1; x++)
            for (int ty = 1; ty < map.Height; ty++)
            {
                int tx = x / T;
                if (map.Get(tx, ty) != TileKind.Solid || map.Get(tx, ty - 1) == TileKind.Solid || kinds[tx, ty] != 0) continue;
                float lush = Noise(x * 0.06f, ty);
                if (Hash(x, ty + 40) < 0.52f || lush < 0.35f) continue;
                int tall = 2 + (int)(Hash(x, ty) * 6f * lush);
                float lean = (Hash(x, 9) - 0.5f) * 0.9f;
                for (int u = 1; u <= tall; u++)
                {
                    int bx = Math.Clamp(x + (int)(lean * u), 0, w - 1), by = ty * T - u;
                    if (by >= 0 && !solid[by * w + bx]) px[by * w + bx] = u == tall ? new Color(104, 112, 104) : new Color(56, 62, 60);
                }
            }
        }

        /// <summary>The walls behind the fight.</summary>
        private Color[] PaintWalls(bool[] solid)
        {
            var outside = Distance(i => solid[i]); // how far from the ground
            var wall = new Color[w * h];
            foreach (var b in data.Walls)
            {
                var pic = Load(b.Image);
                int x0 = b.Box[0] * T, y0 = b.Box[1] * T, x1 = Math.Min(w, b.Box[2] * T), y1 = Math.Min(h, b.Box[3] * T);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    // a ruined edge: stones are missing block by block
                    int bx = x / 14, by = y / 9;
                    float bite = Hash(bx + by % 2 * 57, by), edge = b.Ragged[0] * (0.25f + Noise(bx * 0.31f, 2f) * 1.5f) * (0.7f + bite * 0.5f);
                    if (y - y0 < edge || x - x0 < b.Ragged[1] * bite || x1 - x < b.Ragged[2] * bite) continue;
                    var c = b.Bottom ? pic.At(x - x0, pic.H - (y1 - y)) : pic.At(x - x0, y - y0);
                    float near = Math.Clamp(outside[y * w + x] / 26f, 0f, 1f); // darker next to the ground, as if it stood in front
                    float k = b.Shade * (0.55f + 0.45f * near);
                    if (edge > 0f && y - y0 < edge + 2f) k *= 1.5f; // the broken edge catches the moon
                    wall[y * w + x] = new Color(Byte(c.R * k * data.StoneTint[0]), Byte(c.G * k * data.StoneTint[1]), Byte(c.B * k), (byte)255);
                }
            }
            return wall;
        }

        public void Dispose()
        {
            foreach (var t in owned) t.Dispose();
            owned.Clear();
            sky.Dispose();
        }
    }
}
