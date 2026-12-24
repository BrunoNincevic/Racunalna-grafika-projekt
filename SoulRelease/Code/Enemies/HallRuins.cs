using System;
using System.Collections.Generic;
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
    /// <summary>
    /// The great hall of the Broken Castle for one run: its two doors, and what the bosses do to it for good.
    ///   - as built: both doors open, two low ledges over the sunken floor, one high ledge a single jump can't reach
    ///   - after Gormaul (GormaulFight.cs): the left door is a heap of stone, only the right one is open
    ///   - after the Hollow Seraph (SeraphFight.cs): the right one too, the floor is level, the low ledges are gone, the
    ///     side walls are loose rubble he can't cling to. The way out is the high ledge and the roof, by double jump
    /// Used on maps whose SeraphRoom has "Keeps".
    /// </summary>
    public sealed class HallRuins
    {
        private const int T = TileMap.TileSize;
        /// <summary>How many tiles high the doorways are.</summary>
        private const int DoorRows = 5;

        public readonly SeraphRoom Room;
        public readonly Wreckage Wreck = new();
        public readonly float Left, Right, Floor;
        private readonly TileMap map;
        private readonly WorldArt art;
        private readonly SpriteAnim closed, ruined, wall, smoke, debris;

        private sealed class Door { public bool Shut, Ruined; public float Gate, Heap = 1f; }
        private readonly Door[] doors = { new(), new() };
        private readonly List<(Vector2 At, int Facing, float Born)> clouds = new();
        private float age;
        private float looseTime;

        public bool Ruined(int side) => doors[side].Ruined;
        public bool WallsLoose { get; private set; }

        public HallRuins(SeraphRoom room, TileMap map, WorldArt art, SpriteLibrary library)
        {
            Room = room; this.map = map; this.art = art;
            Left = room.Room[0] * T; Right = (room.Room[1] + 1) * T; Floor = room.Room[2] * T;
            Wreck.Floor = Floor;
            SpriteAnim Art(string folder, float x, float y, float fps = 0f) => library.LoadSet(new SpriteSetData
            {
                Folder = "hall", Facing = 1, Pivot = new[] { x, y }, Animations = { [folder] = new AnimData { Folder = folder, Fps = fps } },
            }).Get(folder);
            // all drawn for the left door, flipped for the right one
            closed = Art("closed", 24f, 80f); ruined = Art("ruined", 0f, 96f); wall = Art("wall", 0f, 0f); smoke = Art("smoke", 100f, 156f, 11f); debris = Art("debris", 0f, 0f);
            art.PrepareFilled(map, room.Pit, room.StoneLedges); // while the doors still stand open
        }

        /// <summary>A run that starts after one of the bosses, or after both.</summary>
        public void Settle(bool gormaul, bool seraph)
        {
            if (gormaul || seraph) Ruin(0);
            if (!seraph) return;
            Ruin(1);
            for (int x = Room.Pit[0]; x <= Room.Pit[2]; x++)
            for (int y = Room.Pit[1]; y <= Room.Pit[3]; y++) map.Set(x, y, TileKind.Solid);
            map.RaiseMarkers(Room.Pit[0], Room.Pit[2], Room.StatueRow * T, Floor);
            foreach (var b in Room.StoneLedges)
                for (int x = b[0]; x <= b[2]; x++)
                for (int y = b[1]; y <= b[3]; y++) map.Set(x, y, TileKind.Empty);
            art.Break();
            art.Take("angel", Room.StatueX / T);
            art.Take("chandelier", Room.Chandelier);
            foreach (var (image, column, _) in Room.Smashed) while (art.Take(image, column, 0.3f) != null) { }
            LooseWalls();
            LoseGrip();
            looseTime = 99f;
        }

        // ------------------------------------------------------------------ doors

        private float DoorX(int side) => (Room.Walls[side][0] + Room.Walls[side][1] + 1) * T / 2f;

        private void Fill(int side, TileKind kind)
        {
            for (int x = Room.Walls[side][0]; x <= Room.Walls[side][1]; x++)
            for (int y = Room.Room[2] - DoorRows; y < Room.Room[2]; y++) map.Set(x, y, kind);
        }

        /// <summary>The gate comes down. Whoever stands under it is put on one side or the other.</summary>
        public void Shut(int side, IEnumerable<EnemyActor> enemies)
        {
            if (doors[side].Ruined || doors[side].Shut) return;
            doors[side].Shut = true;
            Fill(side, TileKind.Solid);
            MakeRoom(side, enemies);
        }

        private void MakeRoom(int side, IEnumerable<EnemyActor> enemies)
        {
            float x0 = Room.Walls[side][0] * T, x1 = (Room.Walls[side][1] + 1) * T;
            foreach (var e in enemies)
            {
                float half = e.Body.Width / 2f + 1f; var feet = e.Body.Feet;
                if (e.Data.Boss || feet.X + half <= x0 || feet.X - half >= x1 || feet.Y <= Floor - DoorRows * T || feet.Y > Floor + 1f) continue;
                e.Body.Feet = new Vector2(feet.X < (x0 + x1) / 2f ? x0 - half : x1 + half, feet.Y);
            }
        }

        public void Lift(int side)
        {
            if (doors[side].Ruined || !doors[side].Shut) return;
            doors[side].Shut = false;
            Fill(side, TileKind.Empty);
        }

        /// <summary>The doorway caves in: nobody gets through here again.</summary>
        public void CaveIn(int side, IEnumerable<EnemyActor> enemies)
        {
            if (doors[side].Ruined) return;
            Ruin(side);
            doors[side].Heap = 0f;
            MakeRoom(side, enemies);
            for (int i = 0; i < 9; i++) Wreck.Puff(new Vector2(DoorX(side), Floor - i * 11f), 4, 80f, size: 1.5f);
            Wreck.Debris(new Vector2(DoorX(side), Floor - 70f), 24);
        }

        private void Ruin(int side)
        {
            var d = doors[side];
            d.Ruined = true; d.Shut = false; d.Gate = 0f; d.Heap = 1f;
            Fill(side, TileKind.Solid);
        }

        /// <summary>The gate is burst open from outside: its pieces fly into the hall.</summary>
        public void Burst(int side)
        {
            doors[side].Shut = false; doors[side].Gate = 0f;
            float dir = side == 0 ? 1f : -1f;
            clouds.Add((new Vector2(DoorX(side) + dir * 10f, Floor), side == 0 ? 1 : -1, age));
            clouds.Add((new Vector2(DoorX(side) + dir * 90f, Floor), side == 0 ? 1 : -1, age + 0.09f));
            for (int i = 0; i < 26; i++)
                Wreck.Throw(debris.Frames[i % debris.Frames.Length], new Vector2(DoorX(side) + dir * Wreck.Dust.Range(0f, 26f), Floor - Wreck.Dust.Range(8f, 76f)), new Vector2(dir * Wreck.Dust.Range(90f, 460f), Wreck.Dust.Range(-300f, 10f)));
        }

        // ------------------------------------------------------------------ walls

        /// <summary>Her scream shakes the side walls loose. He can still kick off them, until LoseGrip.</summary>
        public void LooseWalls()
        {
            if (WallsLoose) return;
            WallsLoose = true; looseTime = 0f;
            int top = WallTop;
            for (float y = top * T; y < Floor; y += 20f)
                foreach (float x in new[] { Left + 4f, Right - 4f }) { Wreck.Puff(new Vector2(x, y), 3, 50f, 30f); if (Wreck.Dust.Range(0f, 3f) < 1f) Wreck.Debris(new Vector2(x, y), 3); }
        }

        private int WallTop => Room.Holes.Length > 0 ? Room.Holes[0][3] + 1 : 0;

        /// <summary>She is dead: from now on nobody slides down the loose walls or kicks off from them.</summary>
        public void LoseGrip()
        {
            int l = Room.Room[0] - 1, r = Room.Room[1] + 1;
            for (int y = WallTop; y < Room.Room[2]; y++) { map.SetNoGrip(l, y); map.SetNoGrip(r, y); }
        }

        // ------------------------------------------------------------------ every frame

        public void Update(float dt)
        {
            if (dt <= 0f) return;
            looseTime += dt; age += dt;
            clouds.RemoveAll(c => age - c.Born > smoke.Frames.Length / smoke.Fps);
            foreach (var d in doors)
            {
                d.Gate = MathUtil.Clamp(d.Gate + (d.Shut ? dt / 0.16f : -dt / 0.9f), 0f, 1f);
                d.Heap = MathF.Min(1f, d.Heap + dt / 0.22f);
            }
            // now and then a little of the loose wall trickles down
            if (WallsLoose && Wreck.Dust.Range(0f, 1f) < dt * 1.6f)
                Wreck.Dust.Emit(new Vector2(Wreck.Dust.Range(0f, 1f) < 0.5f ? Left + 6f : Right - 6f, Floor - Wreck.Dust.Range(90f, 215f)), new Vector2(0f, 10f), 1f, Wreckage.DustPale, Wreckage.DustDim, 260f, Wreck.Dust.Range(1.4f, 2.8f));
            Wreck.Update(dt);
        }

        public void DrawBack(PixelRenderer r)
        {
            // the loosened walls, shaken out of the stone from the top down
            if (WallsLoose)
            {
                float top = Room.Holes.Length > 0 ? (Room.Holes[0][3] + 1) * T : 0f, end = MathF.Min(Floor - DoorRows * T - 4f, top + looseTime * 420f);
                var strip = wall.Frames[0];
                for (float y = top; y < end; y += strip.Height)
                {
                    var part = new RectangleF(0f, 0f, strip.Width, MathF.Min(strip.Height, end - y));
                    r.DrawChunk(strip, part, new Vector2(Left - 4f, y + part.Height / 2f), 0f, Shade);
                    r.DrawChunk(strip, part, new Vector2(Right + 4f, y + part.Height / 2f), 0f, Shade, flip: true);
                }
            }
            for (int side = 0; side < 2; side++)
            {
                var d = doors[side];
                if (d.Gate > 0f) // slides down out of the wall
                {
                    float show = MathF.Round(DoorRows * T * d.Gate), h = closed.Frames[0].Height;
                    r.DrawChunk(closed.Frames[0], new RectangleF(0f, h - show, closed.Frames[0].Width, show), new Vector2(DoorX(side), Floor - DoorRows * T + show / 2f), 0f, Shade, flip: side == 1);
                }
                if (d.Ruined) // the pile drops into the doorway
                    r.DrawSprite(ruined, 0, new Vector2(side == 0 ? Room.Walls[0][0] * T : (Room.Walls[1][1] + 1) * T, Floor - MathF.Round((1f - d.Heap) * (1f - d.Heap) * 90f)), side == 0 ? 1 : -1, Shade);
            }
            Wreck.DrawChunks(r);
        }

        /// <summary>The props are neutral grey: a little darker and bluer they sit in the hall's own stone.</summary>
        private static readonly Color Shade = new(178, 174, 192);

        public void DrawFront(PixelRenderer r)
        {
            Wreck.DrawDust(r);
            foreach (var c in clouds)
                if (age >= c.Born) r.DrawSprite(smoke, Math.Min(smoke.Frames.Length - 1, (int)((age - c.Born) * smoke.Fps)), c.At, c.Facing, new Color(200, 195, 200));
        }
    }

    /// <summary>
    /// How Gormaul comes into the great hall: it lies empty until the hero walks in. Both gates fall, something beats
    /// against the left one, the picture closes in on the hero while it bursts in smoke and flying stone, and when
    /// it opens up again Gormaul stands there. The doorway caves in behind him, he roars, the fight begins.
    /// </summary>
    public sealed class GormaulFight
    {
        public enum Stage { Waiting, Entering, Fighting, Over }

        private const float Knock1 = 0.95f, Knock2 = 1.9f, Break = 2.9f, CaveIn = 3.7f, Roar = 4.3f, Shout = Roar + 0.18f, Begin = Roar + 1.36f;

        public Stage Current { get; private set; } = Stage.Waiting;
        public readonly EnemyActor Boss;
        private readonly HallRuins hall;
        private readonly PlayerController hero;
        private readonly List<EnemyActor> enemies;
        private float time, ringAge = 99f, fallFrom;
        private bool grounded = true;

        public GormaulFight(EnemyActor boss, HallRuins hall, PlayerController hero, List<EnemyActor> enemies)
        {
            Boss = boss; this.hall = hall; this.hero = hero; this.enemies = enemies;
            boss.Stage(offstage: true);
            boss.Body.Feet = new Vector2((hall.Left + hall.Right) / 2f, hall.Floor); // the mark at the edge of the screen points here
        }

        /// <summary>The view stays on the hall from the moment it is closed.</summary>
        public Vector2? CameraRoom => Current is Stage.Entering or Stage.Fighting ? new Vector2(hall.Left - 48f, hall.Right + 48f - PixelRenderer.Width) : null;

        /// <summary>Silence from the moment the gates fall until he roars. null = as always.</summary>
        public string Music => Current == Stage.Entering && time < Shout ? "" : null;

        /// <summary>How close the picture is on the hero (1 = as always).</summary>
        public float Zoom
        {
            get
            {
                if (Current != Stage.Entering) return 1f;
                float k = MathUtil.Clamp((time - Knock1 - 0.15f) / 0.9f, 0f, 1f) * MathUtil.Clamp((Break + 1.15f - time) / 0.6f, 0f, 1f);
                return 1f + 0.8f * k * k * (3f - 2f * k);
            }
        }

        public void Update(float dt)
        {
            if (dt <= 0f) return;
            float was = time; time += dt; ringAge += dt;
            bool At(float t) => was < t && time >= t;
            var w = hall.Wreck;

            switch (Current)
            {
                case Stage.Waiting:
                    var feet = hero.Body.Feet;
                    if (!hero.Alive || !hero.Body.Grounded || feet.X < hall.Left + 30f || feet.X > hall.Right - 30f || feet.Y > hall.Room.StatueRow * 16f + 1f || feet.Y < hall.Floor - 160f) break;
                    Current = Stage.Entering; time = 0f;
                    for (int side = 0; side < 2; side++)
                    {
                        hall.Shut(side, enemies);
                        for (int i = 0; i < 5; i++) w.Puff(new Vector2((side == 0 ? hall.Left - 24f : hall.Right + 24f) + (i - 2) * 11f, hall.Floor), 3, 60f);
                    }
                    Sound("seraph_slam", hall.Left); ScreenShake.Add(5f);
                    break;

                case Stage.Entering:
                    if (At(Knock1) || At(Knock2))
                    {
                        Sound("gormaul_knock", hall.Left); ScreenShake.Add(time < Knock2 ? 4f : 6f);
                        w.Debris(new Vector2(hall.Left - 4f, hall.Floor - 50f), 14);
                        for (int i = 0; i < 6; i++) w.Puff(new Vector2(hall.Left + w.Dust.Range(-10f, 6f), hall.Floor - i * 15f), 2, 45f);
                        for (int i = 0; i < 16; i++) w.Puff(new Vector2(w.Dust.Range(hall.Left, hall.Right), hall.Floor - 220f), 1, 8f, 170f, 0.7f); // out of the roof
                    }
                    if (At(Break)) BreakIn();
                    if (time > Break && time < Break + 0.55f) Smoke(dt);
                    if (time >= Break)
                    {
                        float k = MathUtil.Clamp((time - Break) / 1.09f, 0f, 1f);
                        Boss.Body.Feet = new Vector2(MathUtil.Lerp(hall.Left - 77f, hall.Left + 46f, 1f - (1f - k) * (1f - k)), hall.Floor);
                        if (time < Roar) Boss.Pose(k < 1f ? "burst" : "idle", k, "attack");
                        else Boss.Pose("roar", MathUtil.Clamp((time - Roar) / (Begin - Roar), 0f, 1f), "attack");
                    }
                    if (At(CaveIn)) { hall.CaveIn(0, enemies); Sound("seraph_collapse", hall.Left); ScreenShake.Add(6f); }
                    Boss.BehindWall = time < CaveIn ? new Vector2(hall.Left, hall.Floor - 80f) : null; // the wall over the doorway hides him
                    if (At(Shout)) { Boss.Announced = true; ringAge = 0f; Sound("gormaul_roar", Boss.Body.Feet.X); ScreenShake.Add(6f); }
                    if (time > Shout && time < Roar + 1.05f) ScreenShake.Add(2.2f);
                    if (time >= Begin) { Current = Stage.Fighting; Boss.Unstage(); fallFrom = Boss.Body.Feet.Y; }
                    break;

                case Stage.Fighting:
                    // he is heavy: every landing shakes the hall
                    if (!Boss.Body.Grounded) { if (grounded) fallFrom = Boss.Body.Feet.Y; fallFrom = MathF.Min(fallFrom, Boss.Body.Feet.Y); }
                    else if (!grounded && Boss.Body.Feet.Y - fallFrom > 14f)
                    {
                        ScreenShake.Add(4f); Sound("gormaul_knock", Boss.Body.Feet.X);
                        for (int i = -3; i <= 3; i++) w.Puff(Boss.Body.Feet + new Vector2(i * 13f, 0f), 2, 70f);
                    }
                    grounded = Boss.Body.Grounded;
                    if (Boss.Alive || (time < 1.4f && !Boss.Remove)) { if (Boss.Alive) time = 0f; break; }
                    Current = Stage.Over;
                    hall.Lift(1); // the other door opens again
                    Sound("seraph_chain", hall.Right);
                    break;
            }
        }

        private void BreakIn()
        {
            hall.Burst(0);
            Boss.Stage(offstage: false);
            Boss.Facing = 1;
            Sound("seraph_collapse", hall.Left); Sound("seraph_slam", hall.Left); Sound("gormaul_knock", hall.Left);
            ScreenShake.Add(9f);
            GameClock.Hitstop(0.09f);
            var w = hall.Wreck;
            for (int i = 0; i < 40; i++) w.Puff(new Vector2(hall.Left + w.Dust.Range(-30f, 40f), hall.Floor - w.Dust.Range(0f, 100f)), 1, 130f, -20f, 2.4f);
            // whoever stands right behind the gate is thrown back, unhurt
            if (hero.Alive && hero.Body.Feet.X < hall.Left + 130f) hero.Body.Velocity = new Vector2(420f, -230f);
        }

        /// <summary>What flies past the hero while the picture is close on him: smoke, dust and stones from the left.</summary>
        private void Smoke(float dt)
        {
            var w = hall.Wreck; var eye = hero.Body.Box.Center;
            float from = MathF.Max(hall.Left - 10f, eye.X - 210f);
            for (int i = 0; i < 5; i++)
                w.Dust.Emit(new Vector2(from + w.Dust.Range(-20f, 60f), eye.Y + w.Dust.Range(-110f, 60f)), new Vector2(w.Dust.Range(380f, 950f), w.Dust.Range(-60f, 30f)), w.Dust.Range(0.6f, 1.25f), new Color(134, 128, 132), new Color(58, 55, 63), -10f, w.Dust.Range(20f, 48f), Look.Puff);
            for (int i = 0; i < 3; i++)
                w.Dust.Emit(new Vector2(from, eye.Y + w.Dust.Range(-90f, 30f)), new Vector2(w.Dust.Range(500f, 1100f), w.Dust.Range(-260f, 20f)), w.Dust.Range(0.5f, 0.9f), new Color(120, 116, 126), new Color(48, 46, 56), 520f, w.Dust.Range(3f, 8f));
        }

        private void Sound(string name, float x) => GameEvents.RaiseBossSound(name, new Vector2(x, hall.Floor));

        /// <summary>His roar bends the picture (after the soul's own lighting has set its values).</summary>
        public void ApplyWave(PixelRenderer r)
        {
            float k = ringAge / 0.9f;
            if (k >= 1f) return;
            r.WaveCenter = Boss.Body.Feet + new Vector2(Boss.Facing * 20f, -Boss.Body.Height);
            r.WaveRadius = 10f + 420f * (1f - (1f - k) * (1f - k));
            r.WaveStrength = 11f * (1f - k) * (1f - k);
        }
    }

    public sealed partial class EnemyActor
    {
        /// <summary>His fight poses him for his entrance: he neither moves, hits nor can be hit.</summary>
        public bool Staged { get; private set; }
        /// <summary>Not there yet at all.</summary>
        public bool Offstage { get; private set; }
        /// <summary>His name and his health bar may be shown.</summary>
        public bool Announced { get; internal set; }

        /// <summary>Stands in the doorway to the left of X: the wall above Y hides what is beyond X.</summary>
        internal Vector2? BehindWall { get; set; }

        internal void Stage(bool offstage) { Staged = true; Offstage = offstage; timer = 0f; }

        internal void Unstage()
        {
            Staged = Offstage = false; BehindWall = null; Announced = true;
            Current = State.Chase; attackCooldown = 0.5f;
        }

        /// <summary>One moment (0..1) of an animation, or of another one if his art has no such.</summary>
        internal void Pose(string anim, float k, string instead)
        {
            var a = sprites.Get(sprites.Has(anim) ? anim : instead);
            Animator.Hold(a, Math.Min(a.Frames.Length - 1, (int)(k * a.Frames.Length)));
        }
    }
}
