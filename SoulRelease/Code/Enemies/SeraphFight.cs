using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;
using Stride.Graphics;

namespace SoulRelease.Enemies
{
    /// <summary>One place where she sleeps: the room she closes and what she breaks in it (tiles; the numbers fit the Fallen Abbey).</summary>
    public sealed class SeraphRoom
    {
        /// <summary>First and last open column of the nave, and the row of its floor.</summary>
        public int[] Room { get; set; } = { 47, 80, 33 };
        /// <summary>Where the statue's feet stand (world pixels).</summary>
        public float StatueX { get; set; } = 1176f;
        /// <summary>Row of the floor the statue kneels on, if that is lower than the room's: the floor lifts her up when she wakes.</summary>
        public int StatueRow { get; set; }
        /// <summary>How far the ceiling is above the floor (pixels).</summary>
        public float Ceiling { get; set; } = 330f;
        /// <summary>[left, top, right, bottom] tiles that fill with rubble.</summary>
        public int[] Pit { get; set; } = { 60, 33, 66, 37 };
        /// <summary>First and last column of the two walls with the doors in them.</summary>
        public int[][] Walls { get; set; } = { new[] { 45, 46 }, new[] { 81, 82 } };
        /// <summary>Other ways out that close with the doors: [left, top, right, bottom].</summary>
        public int[][] Holes { get; set; } = Array.Empty<int[]>();
        /// <summary>Platforms her scream breaks: [first column, last column, row] if they belong to a prop ...</summary>
        public int[][] ScaffoldLedges { get; set; } = { new[] { 48, 57, 23 }, new[] { 48, 57, 29 } };
        /// <summary>... or [left, top, right, bottom] if they are stone of the level itself.</summary>
        public int[][] StoneLedges { get; set; } = Array.Empty<int[]>();
        /// <summary>Props that fly apart with them: picture, column, size of the pieces (pixels).</summary>
        public (string Image, float Column, int Size)[] Smashed { get; set; } = { ("scaffold", 47f, 24), ("candles", 67.2f, 12) };
        /// <summary>The chandelier that falls at half her health: its column, the chains over it (picture, column), its platform [first column, last column, row].</summary>
        public float Chandelier { get; set; } = 57.8f;
        public (string Image, float Column)[] ChandelierChains { get; set; } = Array.Empty<(string, float)>();
        public int[][] ChandelierLedges { get; set; } = { new[] { 58, 66, 24 } };

        /// <summary>The bosses change this room for good (HallRuins): the doors stay blocked, its walls can't be clung to any
        /// more, and whoever beats her gets her wings, the double jump, to leave by the roof.</summary>
        public bool Keeps { get; set; }

        /// <summary>The whole room in world pixels, from the ceiling down to the lowest floor.</summary>
        public Physics2D.Aabb Box
        {
            get
            {
                const float T = Physics2D.TileMap.TileSize;
                float floor = Room[2] * T, bottom = MathF.Max(floor, StatueRow * T);
                return new(Room[0] * T, floor - Ceiling, (Room[1] + 1 - Room[0]) * T, bottom - floor + Ceiling);
            }
        }

        /// <summary>Her rooms by map id.</summary>
        public static readonly Dictionary<string, SeraphRoom> OnMap = new()
        {
            ["abbey"] = new SeraphRoom(),
            // the great hall: she kneels on the sunken floor by the chandelier, and the floor comes up with her
            ["castle"] = new SeraphRoom
            {
                Keeps = true,
                Room = new[] { 83, 116, 36 }, StatueX = 1600f, StatueRow = 40, Ceiling = 222f,
                Pit = new[] { 88, 36, 111, 39 },
                Walls = new[] { new[] { 80, 82 }, new[] { 117, 119 } }, Holes = new[] { new[] { 97, 20, 102, 21 } },
                ScaffoldLedges = Array.Empty<int[]>(),
                StoneLedges = new[] { new[] { 92, 34, 94, 34 }, new[] { 105, 34, 107, 34 } },
                Smashed = new[] { ("chain", 92.3f, 9), ("chain", 107.2f, 9) },
                Chandelier = 92.6f, ChandelierLedges = Array.Empty<int[]>(),
            },
        };
    }

    /// <summary>enemies.json "seraph": the numbers of her moves (seconds, pixels).</summary>
    public sealed class SeraphData
    {
        public float WalkSpeed { get; set; } = 62f;
        /// <summary>Seconds between two moves [least, most], and how much of that is left in the second half.</summary>
        public float[] Rest { get; set; } = { 0.7f, 1.2f };
        public float RestWhenHurt { get; set; } = 0.65f;
        /// <summary>Part of her health at which the chandelier comes down, and at which she puts the lights out.</summary>
        public float ChandelierAt { get; set; } = 0.5f;
        public float LightsOutAt { get; set; } = 0.34f;
        public float LightsOutEvery { get; set; } = 14f;

        /// <summary>Per move: how long you see it coming, and how long she is open afterwards.</summary>
        public float RakeTell { get; set; } = 0.7f;
        public float RakeOpen { get; set; } = 1.3f;
        public float SlamTell { get; set; } = 0.8f;
        public float SlamOpen { get; set; } = 1.7f;
        public float WaveSpeed { get; set; } = 230f;
        public float WaveHeight { get; set; } = 22f;
        public float RainTell { get; set; } = 0.6f;
        public int RainVolleys { get; set; } = 3;
        public float RainEvery { get; set; } = 1.05f;
        /// <summary>Seconds the dust shows where a feather will land, and the pixels from one feather to the next.</summary>
        public float FeatherWarning { get; set; } = 0.7f;
        public float FeatherGap { get; set; } = 76f;
        public float DevourTell { get; set; } = 0.75f;
        public float DevourSpeed { get; set; } = 400f;
        public float DevourOpen { get; set; } = 1.5f;
        public int DevourDamage { get; set; } = 2;
        public float HandsTell { get; set; } = 0.6f;
        public float HandsEvery { get; set; } = 0.8f;
        /// <summary>The crack stops following him this long before the hands come up.</summary>
        public float HandsLock { get; set; } = 0.45f;
        public float HandsOpen { get; set; } = 1.4f;
        public float LightsScrape { get; set; } = 1.5f;
        /// <summary>Her eyes are open above him this long before she drops.</summary>
        public float LightsEyes { get; set; } = 0.7f;
        public float LightsOpen { get; set; } = 1.4f;
        public int DropDamage { get; set; } = 2;
    }

    /// <summary>
    /// The Hollow Seraph's fight, apart from her own moves (those are in EnemyActor.Seraph.cs): the statue that wakes,
    /// the room that closes and breaks, everything she throws at the hero, the dark, her title and her health bar.
    /// The game makes one of these when she joins a wave.
    /// </summary>
    public sealed class SeraphFight
    {
        public enum Stage { Sleeping, Waking, Fighting, Dying, Over }

        private const int T = TileMap.TileSize;
        private static readonly Color Cyan = new(70, 230, 220), DustPale = Wreckage.DustPale, DustDim = Wreckage.DustDim;

        public Stage Current { get; private set; } = Stage.Sleeping;
        public readonly SeraphData Data;
        public readonly SeraphRoom Room;
        public readonly EnemyActor Boss;
        public readonly float Left, Right, Floor;
        /// <summary>0..1: how dark she has made it.</summary>
        public float Dark { get; private set; }
        public bool WantsDark;

        private readonly TileMap map;
        private readonly WorldArt art;
        private readonly PlayerController hero;
        private readonly SpriteAnim handArt, featherArt, rubbleArt;
        private readonly Wreckage wreck = new();
        private readonly Particles dust, glow = new() { Max = 400 };
        private readonly List<(int X, int Y, TileKind Kind)> opened = new(); // the walls as they were
        private float time;      // since this stage began
        private float titleTime = 99f, barFill, barLag = 1f;
        private bool chandelierDown;

        private sealed class Wave { public float X, Dir, Age; }
        private sealed class Feather { public float X, Delay, Y, Stuck = -1f; public int Frame; }
        private sealed class Hand { public float X, Age, Lock, Rise; public bool Follows, Burst; public float Offset; public int Frame; public float Height; }
        private sealed class Fall { public WorldArt.Piece Piece; public float Y, Speed, Wait; }
        private readonly List<Wave> waves = new();
        private readonly List<Feather> feathers = new();
        private readonly List<Hand> hands = new();
        private Fall falling;

        private readonly HallRuins hall; // null: the room is as it was once she is dead
        private readonly IEnumerable<EnemyActor> enemies;

        public SeraphFight(EnemyActor boss, SeraphRoom room, TileMap map, WorldArt art, PlayerController hero, SpriteLibrary library, HallRuins hall = null, IEnumerable<EnemyActor> enemies = null)
        {
            this.hall = hall; this.enemies = enemies ?? Array.Empty<EnemyActor>();
            Boss = boss; this.map = map; this.art = art; this.hero = hero;
            Data = boss.Data.Seraph;
            Room = room;
            Left = Room.Room[0] * T; Right = (Room.Room[1] + 1) * T; Floor = Room.Room[2] * T;
            surface = MathF.Max(Floor, Room.StatueRow * T);
            dust = wreck.Dust; wreck.Floor = Floor;
            var props = library.LoadSet(new SpriteSetData
            {
                Folder = boss.Data.Sprites.Folder, Facing = 1, Pivot = new[] { 32f, 57f },
                Animations =
                {
                    ["hand"] = new AnimData { Folder = "hand" },
                    ["feather"] = new AnimData { Folder = "feather", Pivot = new[] { 16f, 60f } },
                    ["rubble"] = new AnimData { Folder = "rubble", Pivot = new[] { 40f, 124f } },
                },
            });
            handArt = props.Get("hand"); featherArt = props.Get("feather"); rubbleArt = props.Get("rubble");
            boss.Body.Feet = new Vector2(Room.StatueX, surface);
            boss.Facing = -1;
            boss.Fight = this;
            art.PrepareFilled(map, Room.Pit, Room.StoneLedges); // ready long before he gets there
        }

        private float surface; // where the floor under her is now

        /// <summary>The view stays on the nave from the moment it is closed until she is dead.</summary>
        public Vector2? CameraRoom => Current is Stage.Waking or Stage.Fighting or Stage.Dying
            ? new Vector2(Left - 48f, Right + 48f - PixelRenderer.Width) : null;

        /// <summary>Silence until she screams, then her own music; it stops when she falls.</summary>
        public string Music => Current == Stage.Fighting || Current == Stage.Waking && time > ScreamAt ? "seraph" : Current == Stage.Over ? null : "";

        public float ChandelierX => Room.Chandelier * T + 70f;
        public bool Sleeping => Current == Stage.Sleeping;
        public bool InReach(float y) => y > Floor - 90f;
        public PlayerController Hero => hero;

        // ------------------------------------------------------------------ the course of the fight

        private const float ScreamAt = 3.5f, WakeEnd = 5.3f;

        private void Enter(Stage s) { Current = s; time = 0f; }

        public void Update(float dt)
        {
            if (dt <= 0f) return;
            float was = time; time += dt;
            bool At(float t) => was < t && time >= t;

            switch (Current)
            {
                case Stage.Sleeping:
                    var feet = hero.Body.Feet;
                    if (hero.Alive && hero.Body.Grounded && feet.X > Left + 24f && feet.X < Right - 24f && feet.Y <= surface + 1f && feet.Y > Floor - MathF.Min(260f, Room.Ceiling)) { Enter(Stage.Waking); Close(); }
                    break;

                case Stage.Waking:
                    Wake(At);
                    if (time >= WakeEnd) { Enter(Stage.Fighting); Boss.Rouse(); }
                    break;

                case Stage.Fighting:
                    if (!Boss.Alive) { Enter(Stage.Dying); Fell(); }
                    else if (!hero.Alive) WantsDark = false;
                    break;

                case Stage.Dying:
                    if (hall != null && At(1.1f)) { hero.DoubleJump = true; giftTime = 0f; Sound("seraph_eyes", hero.Body.Feet.X); }
                    if (hall != null && time > 0.5f && time < 1.5f) Gift();
                    if (time % 0.16f < dt) Debris(new Vector2(Boss.Body.Feet.X + dust.Range(-60f, 60f), Floor - dust.Range(10f, 110f)), 2);
                    if (time > 3.2f) { Enter(Stage.Over); Open(); }
                    break;
            }

            titleTime += dt; giftTime += dt;
            if (Current == Stage.Fighting || Current == Stage.Waking && time > ScreamAt) barFill = MathF.Min(1f, barFill + dt / 1.1f);
            float health = MathF.Max(0f, Boss.Health) / Boss.MaxHealth;
            barLag = MathF.Max(health, barLag - dt * (barLag - health > 0.001f ? 0.22f : 0f));
            Dark = MathUtil.Clamp(Dark + (WantsDark ? dt / 0.7f : -dt / 0.4f), 0f, 1f);

            UpdateHazards(dt);
            wreck.Update(dt);
            glow.Update(dt);
        }

        /// <summary>He is inside: both doors come down, the hole in the floor fills up.</summary>
        private void Close()
        {
            void Shut(int left, int top, int right, int bottom)
            {
                for (int x = left; x <= right; x++)
                for (int y = top; y <= bottom; y++)
                    if (map.Get(x, y) != TileKind.Solid) { opened.Add((x, y, map.Get(x, y))); map.Set(x, y, TileKind.Solid); }
            }
            if (hall != null) for (int side = 0; side < 2; side++) hall.CaveIn(side, enemies);
            else foreach (var wall in Room.Walls) Shut(wall[0], 0, wall[1], Room.Room[2] - 1);
            foreach (var hole in Room.Holes) Shut(hole[0], hole[1], hole[2], hole[3]);
            if (surface <= Floor) // else it comes up bit by bit: Heave
            {
                for (int x = Room.Pit[0]; x <= Room.Pit[2]; x++)
                for (int y = Room.Pit[1]; y <= Room.Pit[3]; y++) map.Set(x, y, TileKind.Solid);
                art.ShowFilled();
                for (int x = Room.Pit[0]; x <= Room.Pit[2]; x++) Puff(new Vector2(x * T + 8f, Floor), 5, 60f);
            }
            foreach (float x in new[] { Left - 8f, Right + 8f }) for (int i = 0; i < 5; i++) Puff(new Vector2(x, Floor - i * 16f), 4, 50f);
            Sound("seraph_collapse", (Left + Right) / 2f);
            ScreenShake.Add(6f);
        }

        /// <summary>The sunken floor jolts up one row, with her and whoever stands on it.</summary>
        private void Heave()
        {
            int row = (int)(surface / T) - 1;
            for (int x = Room.Pit[0]; x <= Room.Pit[2]; x++) map.Set(x, row, TileKind.Solid);
            map.RaiseMarkers(Room.Pit[0], Room.Pit[2], surface, row * T);
            surface = row * T;
            Boss.Body.Feet.Y = surface;
            float x0 = Room.Pit[0] * T, x1 = (Room.Pit[2] + 1) * T;
            if (hero.Body.Feet.Y > surface && hero.Body.Feet.X > x0 - 10f && hero.Body.Feet.X < x1 + 10f)
            {
                hero.Body.Feet.Y = surface;
                hero.Body.Velocity.Y = MathF.Min(0f, hero.Body.Velocity.Y);
            }
            art.ShowFilled(surface > Floor ? surface : -1f);
            for (float x = x0 + 8f; x < x1; x += T) { Puff(new Vector2(x, surface), 2, 40f); if (dust.Range(0f, 1f) < 0.4f) Debris(new Vector2(x, surface - 4f), 2); }
            ScreenShake.Add(5f);
            Sound(surface > Floor ? "seraph_burst" : "seraph_slam", Room.StatueX);
        }

        private void Wake(Func<float, bool> at)
        {
            if (at(0.05f)) art.Take("angel", Room.StatueX / T);
            if (surface > Floor && time > 0.1f + ((Room.StatueRow - surface / T) * 0.2f)) Heave();
            // the stone holds its breath, cracks, splits, and what was inside stands up
            int frame = time < 0.9f ? 0 : time < 2.5f ? 1 + (int)((time - 0.9f) / 1.6f * 14f) : time < ScreamAt ? 15 + (int)((time - 2.5f) / (ScreamAt - 2.5f) * 10f) : 24;
            if (time < ScreamAt) Boss.Hold("wake", Math.Min(frame, 24));
            else Boss.Hold("scream", Math.Min(12, 1 + (int)((time - ScreamAt) * 11f)));
            Boss.StoneTint = MathUtil.Clamp((time - 1.2f) / 1.6f, 0f, 1f);

            if (at(0.5f)) Sound("seraph_crack", Room.StatueX);
            if (time > 0.4f && time < 2.7f && dust.Range(0f, 1f) < 0.35f)
                Puff(new Vector2(Room.StatueX + dust.Range(-70f, 70f), Floor - dust.Range(20f, 150f)), 1, 14f, 90f);
            if (at(0.9f) || at(1.5f) || at(2.1f)) { ScreenShake.Add(3f); Debris(new Vector2(Room.StatueX, Floor - 80f), 6); }
            if (at(2.75f))
            {
                ScreenShake.Add(5f); Sound("seraph_slam", Room.StatueX);
                Debris(new Vector2(Room.StatueX, Floor - 70f), 26);
                Shine(new Vector2(Room.StatueX, Floor - 80f), 30, 190f);
            }
            if (at(ScreamAt)) { Sound("seraph_scream", Room.StatueX); ScreenShake.Add(6f); titleTime = 0f; Ring(); }
            if (time > ScreamAt && time < ScreamAt + 1.1f) ScreenShake.Add(2.5f);
            if (at(ScreamAt + 0.25f))
            {
                // the scream reaches the scaffold
                foreach (var l in Room.ScaffoldLedges) map.ClearLedge(l[0], l[1], l[2]);
                foreach (var b in Room.StoneLedges)
                    for (int x = b[0]; x <= b[2]; x++)
                    for (int y = b[1]; y <= b[3]; y++) map.Set(x, y, TileKind.Empty);
                if (Room.StoneLedges.Length > 0) foreach (var p in art.Break()) Shatter(p, new Vector2(0f, -70f), 16);
                foreach (var (image, column, size) in Room.Smashed)
                    while (art.Take(image, column, 0.3f) is { } p) Shatter(p, new Vector2(-55f, -100f), size);
                hall?.LooseWalls();
                Sound("seraph_collapse", Left + 80f);
                ScreenShake.Add(6f);
            }
        }

        /// <summary>The wave of a scream: bends the picture like the soul leaving does.</summary>
        private void Ring() => ringAge = 0f;
        private float ringAge = 99f;

        /// <summary>Half her health is gone: the chains let go.</summary>
        public void DropChandelier()
        {
            if (chandelierDown) return;
            chandelierDown = true;
            if (art.Take("chandelier", Room.Chandelier) is not { } c) return;
            foreach (var l in Room.ChandelierLedges) for (int x = l[0]; x <= l[1]; x++) map.Set(x, l[2], TileKind.Empty);
            foreach (var (image, column) in Room.ChandelierChains)
                while (art.Take(image, column, 1f) is { } p) Shatter(p, Vector2.Zero, 9);
            falling = new Fall { Piece = c, Y = c.At.Y, Wait = 1.2f };
            Sound("seraph_chain", c.At.X + 72f);
        }

        private void Fell()
        {
            WantsDark = false;
            hall?.LoseGrip(); // not before: during the fight he kicks off the broken walls to get over her charge
            waves.Clear(); feathers.Clear(); hands.Clear();
            Sound("seraph_death", Boss.Body.Feet.X);
            ScreenShake.Add(6f);
            Shine(Boss.Body.Feet - new Vector2(0f, 80f), 50, 230f);
            Debris(Boss.Body.Feet - new Vector2(0f, 80f), 24);
        }

        /// <summary>What was hers goes over to him: light from her wings to his back.</summary>
        private void Gift()
        {
            var from = Boss.Body.Feet + new Vector2(glow.Range(-70f, 70f), -glow.Range(20f, 110f));
            var to = hero.Body.Box.Center;
            for (int i = 0; i < 2; i++) glow.Emit(from, (to - from) * glow.Range(2.4f, 3.4f), glow.Range(0.5f, 0.8f), new Color(210, 255, 248), new Color(20, 140, 150), 0f, glow.Range(1.4f, 2.8f), Look.Streak);
            if (time > 1.05f) Shine(to, 3, 90f);
        }
        private float giftTime = 99f;

        /// <summary>She is gone: the doors give way (in a room she changed for good, only the roof opens again). The floor stays closed and what she broke stays broken.</summary>
        private void Open()
        {
            foreach (var (x, y, kind) in opened) map.Set(x, y, kind);
            opened.Clear();
            for (int side = 0; side < 2 && hall == null; side++)
            {
                var at = RubbleAt(side);
                Shatter(new WorldArt.Piece(rubbleArt.Frames[0], at - rubbleArt.Pivot, side == 1), new Vector2(side == 0 ? -50f : 50f, -60f), 20);
            }
            Sound("seraph_collapse", hero.Body.Feet.X);
            ScreenShake.Add(4f);
        }

        // ------------------------------------------------------------------ what hurts

        /// <summary>Hits the hero if he is in this box and can be hit.</summary>
        public bool Strike(in Aabb box, string id, int damage, float from, float knockback = 220f)
        {
            if (!hero.CanBeHit || !box.Intersects(hero.Hurtbox)) return false;
            float dir = hero.Body.Feet.X < from ? -1f : 1f;
            var hit = new HitInfo(Boss, hero, id, damage, (box.Center + hero.Hurtbox.Center) * 0.5f);
            hero.TakeHit(hit, new Vector2(dir * knockback, -knockback * 0.45f));
            GameEvents.RaiseHit(hit);
            GameClock.Hitstop(0.08f);
            return true;
        }

        public void Shockwaves(float x)
        {
            waves.Add(new Wave { X = x - 30f, Dir = -1f });
            waves.Add(new Wave { X = x + 30f, Dir = 1f });
        }

        /// <summary>For tests: where the hands are that still follow someone.</summary>
        public IEnumerable<float> Aimed => hands.Where(h => h.Follows).Select(h => h.X);

        /// <summary>What her feathers and hands go for: the soul while it draws her, otherwise the hero.</summary>
        private float PreyX => Boss.Lured ? hero.Soul.Position.X : hero.Body.Feet.X;

        /// <summary>One volley: feathers all across the room, one of them where he (or his soul) is now.</summary>
        public void DropFeathers()
        {
            float gap = Data.FeatherGap, first = Left + 10f + (MathUtil.Clamp(PreyX, Left + 10f, Right) - Left - 10f) % gap;
            for (float x = first; x < Right - 6f; x += gap)
                feathers.Add(new Feather { X = x, Delay = Data.FeatherWarning + dust.Range(0f, 0.12f), Y = Overhead(x), Frame = dust.Random.Next(featherArt.Frames.Length) });
        }

        /// <summary>Where something falling onto this spot comes from: the ceiling, or the ledge over it.</summary>
        private float Overhead(float x)
        {
            for (int y = (int)(Floor / T) - 2; y > (Floor - Room.Ceiling) / T; y--) if (map.Get((int)(x / T), y) == TileKind.Solid) return (y + 1) * T + 48f;
            return Floor - Room.Ceiling;
        }

        /// <summary>Hands from below. last: a whole row, to be jumped.</summary>
        public void SendHands(bool last)
        {
            float x = PreyX;
            for (int i = last ? -2 : 0; i <= (last ? 2 : 0); i++)
                hands.Add(new Hand { X = x, Offset = i * 46f, Follows = true, Lock = Data.HandsEvery - Data.HandsLock, Rise = Data.HandsEvery, Frame = dust.Random.Next(handArt.Frames.Length), Height = 34f });
        }

        private void UpdateHazards(float dt)
        {
            ringAge += dt;
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                var w = waves[i];
                w.Age += dt;
                w.X += w.Dir * Data.WaveSpeed * dt;
                if (w.X < Left || w.X > Right) { Puff(new Vector2(w.X, Floor), 6, 60f); waves.RemoveAt(i); continue; }
                if (dust.Range(0f, 1f) < 0.8f) dust.Emit(new Vector2(w.X, Floor - 2f), new Vector2(-w.Dir * dust.Range(5f, 40f), -dust.Range(20f, 80f)), dust.Range(0.25f, 0.5f), DustPale, DustDim, 60f, dust.Range(4f, 9f), Look.Puff);
                Strike(new Aabb(w.X - 9f, Floor - Data.WaveHeight, 18f, Data.WaveHeight), "seraph_wave", 1, w.X - w.Dir * 20f);
            }

            for (int i = feathers.Count - 1; i >= 0; i--)
            {
                var f = feathers[i];
                if (f.Stuck >= 0f)
                {
                    f.Stuck += dt;
                    if (f.Stuck > 0.45f) { Debris(new Vector2(f.X, Floor - 20f), 4); feathers.RemoveAt(i); }
                    continue;
                }
                f.Delay -= dt;
                if (f.Delay > 0f)
                {
                    if (dust.Range(0f, 1f) < 0.35f) dust.Emit(new Vector2(f.X + dust.Range(-5f, 5f), Floor - dust.Range(90f, 240f)), new Vector2(0f, dust.Range(20f, 60f)), 0.6f, DustPale, DustDim, 160f, dust.Range(1f, 2.4f));
                    continue;
                }
                f.Y += 900f * dt;
                if (f.Y >= Floor) { f.Y = Floor + 3f; f.Stuck = 0f; Puff(new Vector2(f.X, Floor), 4, 45f); Sound("seraph_feather", f.X); }
                Strike(new Aabb(f.X - 6f, MathF.Min(f.Y, Floor) - 48f, 12f, 48f), "seraph_feather", 1, f.X);
            }

            bool burst = false;
            for (int i = hands.Count - 1; i >= 0; i--)
            {
                var h = hands[i];
                h.Age += dt;
                if (h.Follows)
                {
                    h.X = MathUtil.Clamp(PreyX + (Boss.Lured ? 0f : hero.Body.Velocity.X * 0.1f), Left + 12f, Right - 12f);
                    if (h.Age >= h.Lock) h.Follows = false;
                }
                float x = h.X + h.Offset;
                if (h.Age < h.Rise) { if (dust.Range(0f, 1f) < 0.4f) Puff(new Vector2(x + dust.Range(-14f, 14f), Floor), 1, 18f); continue; }
                if (!h.Burst) { h.Burst = burst = true; Debris(new Vector2(x, Floor - 6f), 5); }
                if (h.Age > h.Rise + 0.62f) { hands.RemoveAt(i); continue; }
                if (h.Age > h.Rise + 0.04f && h.Age < h.Rise + 0.24f && x > Left && x < Right) Strike(new Aabb(x - 13f, Floor - h.Height, 26f, h.Height), "seraph_hands", 1, x);
            }
            if (burst) { Sound("seraph_burst", hero.Body.Feet.X); ScreenShake.Add(3f); }

            if (falling is { } c)
            {
                float mid = c.Piece.At.X + c.Piece.Tex.Width / 2f, half = 66f;
                c.Wait -= dt;
                if (c.Wait > 0f) { if (dust.Range(0f, 1f) < 0.5f) Puff(new Vector2(mid + dust.Range(-half, half), c.Y + 60f), 1, 10f, 120f); }
                else
                {
                    c.Speed += 1500f * dt; c.Y += c.Speed * dt;
                    float bottom = c.Y + c.Piece.Tex.Height;
                    if (c.Speed > 100f) Strike(new Aabb(mid - half, bottom - 60f, half * 2f, 60f), "chandelier", 1, mid);
                    if (bottom >= Floor)
                    {
                        falling = null;
                        Shatter(c.Piece with { At = new Vector2(c.Piece.At.X, Floor - c.Piece.Tex.Height) }, new Vector2(0f, -170f), 20);
                        for (int i = 0; i < 9; i++) Puff(new Vector2(mid + (i - 4) * 16f, Floor), 5, 80f);
                        for (int i = 0; i < 26; i++) glow.Emit(new Vector2(mid + glow.Range(-half, half), Floor - 8f), new Vector2(glow.Range(-120f, 120f), -glow.Range(40f, 240f)), glow.Range(0.4f, 0.9f), new Color(255, 190, 90), new Color(160, 40, 10), 420f, glow.Range(1f, 2.2f), Look.Streak);
                        Sound("seraph_collapse", mid); Sound("seraph_slam", mid);
                        ScreenShake.Add(6f);
                    }
                }
            }

        }

        // ------------------------------------------------------------------ for tests

        /// <summary>Is anything about to hit this spot on the floor?</summary>
        public bool Threat(float x) => feathers.Exists(f => f.Stuck < 0f && MathF.Abs(f.X - x) < 22f) || hands.Count > 0 || WaveNear(x, 60f);
        public bool WaveNear(float x, float reach) => waves.Exists(w => MathF.Abs(w.X - x) < reach && (x - w.X) * w.Dir > 0f);
        /// <summary>The nearest spot between the feathers now coming down.</summary>
        public float Gap(float x)
        {
            for (float off = 0f; off < 60f; off += 2f)
                foreach (float s in new[] { x - off, x + off })
                    if (s > Left + 10f && s < Right - 10f && !feathers.Exists(f => f.Stuck < 0f && MathF.Abs(f.X - s) < 24f)) return s;
            return x;
        }

        // ------------------------------------------------------------------ bits and pieces

        public void Sound(string name, float x) => GameEvents.RaiseBossSound(name, new Vector2(x, Floor));

        public void Puff(Vector2 at, int count, float speed, float gravity = -12f) => wreck.Puff(at, count, speed, gravity);
        public void Debris(Vector2 at, int count) => wreck.Debris(at, count);

        public void Shine(Vector2 at, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                float a = glow.Range(0f, MathF.PI * 2f), s = glow.Range(0.2f, 1f) * speed;
                glow.Emit(at, new Vector2(MathF.Cos(a), MathF.Sin(a)) * s, glow.Range(0.35f, 0.9f), new Color(190, 255, 245), new Color(10, 110, 120), 30f, glow.Range(1f, 2.4f), Look.Streak);
            }
        }

        private void Shatter(WorldArt.Piece p, Vector2 push, int size) => wreck.Shatter(p, push, size);

        private Vector2 RubbleAt(int side) => new(side == 0 ? Left - 18f : Right + 18f, Floor);

        // ------------------------------------------------------------------ drawing

        /// <summary>Behind her and the hero: the blocked doors, cracks in the floor, things lying about.</summary>
        public void DrawBack(PixelRenderer r)
        {
            if (hall == null && Current is (Stage.Waking or Stage.Fighting or Stage.Dying))
                for (int side = 0; side < 2; side++)
                {
                    float drop = Current == Stage.Waking ? MathF.Max(0f, 1f - time / 0.22f) : 0f;
                    r.DrawSprite(rubbleArt, 0, RubbleAt(side) - new Vector2(0f, drop * drop * 130f), side == 0 ? 1 : -1, new Color(205, 200, 215));
                }
            wreck.DrawChunks(r);
            if (falling is { } c)
            {
                float shiver = c.Wait > 0f ? MathF.Sin(time * 60f) * 1.4f : 0f;
                r.DrawPiece(c.Piece.Tex, new RectangleF(0, 0, c.Piece.Tex.Width, c.Piece.Tex.Height), c.Piece.At.X + shiver, c.Y, Color.White, c.Piece.Flip);
            }
        }

        /// <summary>In front of the hero: feathers, hands, waves and dust.</summary>
        public void DrawFront(PixelRenderer r)
        {
            foreach (var f in feathers)
                if (f.Delay <= 0f) r.DrawSprite(featherArt, f.Frame, new Vector2(f.X, f.Y), 1, Color.White);

            foreach (var h in hands)
            {
                float up = h.Age - h.Rise;
                if (up < 0f) continue;
                // shoots up out of the floor, sinks back into it
                float k = up < 0.07f ? up / 0.07f : up > 0.42f ? MathF.Max(0f, 1f - (up - 0.42f) / 0.2f) : 1f;
                var tex = handArt.Frames[h.Frame];
                float show = MathF.Round(57f * k), x = h.X + h.Offset;
                r.DrawPiece(tex, new RectangleF(0, 0, 64, show + (k >= 1f ? 7f : 0f)), x - 32f, Floor - show, Color.White);
            }

            foreach (var w in waves)
                for (int i = -5; i <= 5; i++)
                {
                    // a crest of broken floor
                    float k = MathF.Cos(i / 6f * MathF.PI / 2f) * MathF.Min(1f, w.Age * 9f), tall = Data.WaveHeight * k * 1.35f * (0.72f + 0.28f * MathF.Sin(w.X * 0.4f + i * 2.1f));
                    float x = w.X + i * 3f - w.Dir * MathF.Abs(i);
                    r.FillRect(x, Floor - tall, 3, tall, i % 2 == 0 ? new Color(92, 90, 104) : new Color(66, 64, 76));
                    r.FillRect(x, Floor - tall, 3, 3, new Color(176, 214, 214));
                }
            wreck.DrawDust(r);
        }

        /// <summary>What shines: warnings on the floor, her eyes in the dark.</summary>
        public void DrawGlow(PixelRenderer r)
        {
            foreach (var f in feathers)
                if (f.Delay > 0f)
                {
                    float k = 0.25f + 0.5f * (1f - f.Delay / Data.FeatherWarning);
                    r.FillRect(f.X - 7f, Floor - 1f, 14, 2, Light(Cyan, k));
                    r.FillRect(f.X - 1f, Floor - 26f, 2, 26, Light(Cyan, k * 0.22f));
                }

            foreach (var h in hands)
            {
                if (h.Age > h.Rise + 0.3f) continue;
                float k = h.Follows ? 0.45f : 0.75f + 0.25f * MathF.Sin(h.Age * 40f), x = h.X + h.Offset, wide = h.Follows ? 10f : 16f;
                for (int i = -4; i <= 4; i++) r.FillRect(x + i * wide / 4f, Floor + (i * 7 % 3), 3, h.Follows ? 1 : 2, Light(Cyan, k * (1f - MathF.Abs(i) * 0.13f)));
                if (!h.Follows) r.FillRect(x - 10f, Floor - 5f, 20, 5, Light(Cyan, 0.16f));
            }
            foreach (var w in waves)
                for (int i = 0; i < 4; i++) r.FillRect(w.X - 20f + i * 3f, Floor - 6f - i * 7f, 40f - i * 6f, 7, Light(Cyan, 0.3f - i * 0.055f)); // light out of the broken floor

            if (falling is { Wait: > 0f } c)
                r.FillRect(c.Piece.At.X + c.Piece.Tex.Width / 2f - 66f, Floor - 1f, 132, 2, Light(new Color(255, 170, 70), 0.45f + 0.25f * MathF.Sin(time * 26f)));

            if (Boss.EyesAbove is { } eyes) Eyes(r, eyes.At, eyes.Open);
            glow.Draw(r);
        }

        private static Color Light(Color c, float k) { k = MathUtil.Clamp(k, 0f, 1f); return new((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k), (byte)0); }

        /// <summary>A whole hood full of eyes, opening one after another.</summary>
        private void Eyes(PixelRenderer r, Vector2 at, float open)
        {
            ReadOnlySpan<float> spots = stackalloc float[] { -9, 0, 1f, 9, 0, 1f, -18, -9, 0.6f, 18, -8, 0.6f, -4, -14, 0.5f, 6, -17, 0.45f, -25, 3, 0.4f, 26, 4, 0.4f };
            for (int i = 0; i + 2 < spots.Length; i += 3)
            {
                float k = MathUtil.Clamp(open * 2.4f - i / 3 * 0.2f, 0f, 1f), size = spots[i + 2];
                if (k <= 0f) continue;
                float w = MathF.Round(10f * size), tall = MathF.Max(1f, MathF.Round(5f * size * k));
                var p = at + new Vector2(spots[i] * 1.35f, spots[i + 1] * 1.35f);
                r.FillRect(p.X - w / 2f, p.Y - tall / 2f, w, tall, Light(new Color(150, 255, 245), k));
                r.FillRect(p.X - w / 2f - 1f, p.Y - 0.5f, w + 2f, 1, Light(Cyan, k * 0.6f));
            }
            r.FillRect(at.X - 34f, Floor - 1f, 68, 2, Light(Cyan, 0.5f * open)); // where she will land
        }

        /// <summary>The scream bends the picture (after the soul's own lighting has set its values).</summary>
        public void ApplyWave(PixelRenderer r)
        {
            float k = ringAge / 0.9f;
            if (k >= 1f) return;
            r.WaveCenter = Boss.Body.Feet + new Vector2(Boss.Facing * 40f, -130f);
            r.WaveRadius = 10f + 420f * (1f - (1f - k) * (1f - k));
            r.WaveStrength = 13f * (1f - k) * (1f - k);
        }

        /// <summary>Call when she screams outside of her entrance.</summary>
        public void Scream(float x)
        {
            Ring();
            Sound("seraph_scream", x);
            ScreenShake.Add(5f);
        }

        public void DrawHud(PixelRenderer r)
        {
            DrawBar(r);
            BossHud.DrawTitle(r, "THE HOLLOW SERAPH", "SHE KNELT UNTIL NOTHING WAS LEFT INSIDE", titleTime); // once, when she screams
            if (giftTime < 9f) BossHud.DrawTitle(r, "HER WINGS ARE YOURS", "JUMP AGAIN IN THE AIR", giftTime);
        }

        private void DrawBar(PixelRenderer r)
        {
            if (barFill <= 0f || Current == Stage.Over) return;
            float a = Current == Stage.Dying ? MathUtil.Clamp(2.2f - time, 0f, 1f) : MathF.Min(1f, barFill * 3f);
            BossHud.DrawBar(r, Boss.Data.Name, MathF.Max(0f, Boss.Health) / Boss.MaxHealth, barLag, barFill, a);
        }
    }
}
