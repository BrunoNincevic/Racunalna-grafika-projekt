using System;
using System.Collections.Generic;
using SoulRelease.Enemies;
using SoulRelease.Game;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Particles that answer what happens in the fight (it only listens to GameEvents, never changes the game):
    /// - sparks when a blow lands on an enemy (glow layer), and what flies out of whoever was hit (see StuffOf);
    /// - dust under anyone who runs, jumps or lands, wisps behind the floating Wraith;
    /// - a red trail behind a dash that cuts (Reaping Step);
    /// - enemies burst into ash when they die, and the corpse crumbles away while it fades.
    /// Dust, blood and ash are drawn in the world, so the soul's darkness covers them too.
    /// </summary>
    public sealed class WorldEffects
    {
        private static readonly Color SparkHot = new(255, 246, 214), SparkCool = new(220, 110, 40);
        private static readonly Color Blood = new(176, 30, 36), BloodDark = new(84, 14, 26);
        private static readonly Color Dust = new(178, 166, 156), DustDark = new(86, 78, 82), WallDust = new(214, 204, 192);
        private static readonly Color CutHot = new(255, 92, 70), CutCool = new(120, 10, 24);
        private static readonly Color Ash = new(172, 164, 156), AshDark = new(54, 48, 58);

        /// <summary>Flakes of ash per second from a crumbling corpse.</summary>
        public float AshRate = 110f;

        private readonly Particles sparks = new() { Max = 900 }, solid = new() { Max = 900 };
        private readonly Dictionary<Body2D, Steps> steps = new(); // everyone who moves, as they were last frame
        private sealed class Steps { public Vector2 Feet; public float Carry, WallCarry, FallSpeed; public int Wall; public bool Grounded; }

        /// <summary>What an enemy is made of: what a hit knocks out of it and what it falls apart into.</summary>
        private readonly struct Stuff
        {
            public readonly Color Wet, WetDark, Dry, DryDark;
            public readonly bool Ghostly; // light instead of matter: floats and shines
            public readonly float Amount; // how much flies out on a hit (1 = a ghoul)
            public readonly bool Fine;    // a spray of mostly single pixels
            public readonly bool Bones;   // little bones fly out too (BoneDebris)
            public Stuff(Color wet, Color wetDark, Color dry, Color dryDark, bool ghostly = false, float amount = 1f, bool fine = false, bool bones = false)
            { Wet = wet; WetDark = wetDark; Dry = dry; DryDark = dryDark; Ghostly = ghostly; Amount = amount; Fine = fine; Bones = bones; }
        }

        private static readonly Stuff Flesh = new(Blood, BloodDark, Ash, AshDark);
        private static readonly Stuff DeadFlesh = new(new(158, 12, 24), new(84, 6, 18), Ash, AshDark, amount: 2.5f, fine: true);
        private static readonly Stuff Bone = new(new(250, 244, 222), new(168, 156, 132), new(222, 214, 190), new(104, 96, 84), fine: true, bones: true);
        private static readonly Stuff Beetle = new(new(150, 92, 168), new(58, 34, 70), new(112, 84, 124), new(44, 32, 52));
        private static readonly Stuff Spirit = new(new(120, 205, 255), new(24, 84, 190), new(92, 176, 255), new(20, 60, 150), ghostly: true); // the blue of its death art

        private static Stuff StuffOf(EnemyActor e) => e.Data.Id switch
        {
            "wraith" => Spirit,
            "bone_caster" => Bone,
            "tomb_mite" => Beetle,
            "husk_brute" or "husk_elder" => DeadFlesh,
            _ => Flesh,
        };
        private float ashCarry;
        private readonly BoneDebris bones = new();
        private readonly HashSet<EnemyActor> collapsed = new(); // skeletons whose corpse already came apart

        /// <summary>Call once per run, after GameEvents.Clear().</summary>
        public void Start(PlayerController hero)
        {
            sparks.Clear();
            solid.Clear();
            steps.Clear();
            bones.Clear();
            collapsed.Clear();
            GameEvents.Hit += hit =>
            {
                if (hit.Target is EnemyActor e)
                {
                    float away = Away(hero.Body.Feet.X, e.Body.Feet.X, hero.Facing);
                    var stuff = StuffOf(e);
                    HitSparks(hit.Point, away, hit.Damage, stuff);
                    Bleed(hit.Point, away, stuff, (int)(Math.Min(10 + hit.Damage * 4, 26) * stuff.Amount));
                    if (stuff.Bones) bones.Burst(hit.Point, new Vector2(3f, 6f), away, 4, 0.8f);
                }
                else if (hit.Target == hero) Bleed(hero.Body.Box.Center, -hero.Facing, Flesh, 12); // he was turned towards the blow
            };
            GameEvents.EnemyDied += who => { if (who is EnemyActor e) { steps.Remove(e.Body); FallApart(e, Away(hero.Body.Feet.X, e.Body.Feet.X, hero.Facing)); } };
        }

        private static float Away(float from, float to, int facing) => MathF.Abs(to - from) < 2f ? facing : MathF.Sign(to - from);

        /// <summary>Gameplay step (GameClock.Delta), so hitstop freezes the sparks with everything else.</summary>
        public void Update(PlayerController hero, IReadOnlyList<EnemyActor> enemies, TileMap map, float dt)
        {
            if (dt <= 0f) return;
            if (hero.Alive) HeroSteps(hero);
            foreach (var e in enemies)
                if (e.Alive && e.Current != EnemyActor.State.Spawning) EnemySteps(e);
            foreach (var e in enemies) // the heap of a dead skeleton falls apart as it starts to fade
                if (e.Crumbling && StuffOf(e).Bones && collapsed.Add(e))
                    bones.Burst(e.Body.Feet - new Vector2(0f, 8f), new Vector2(e.Body.Width * 0.9f, 4f), 0f, 14, 0.7f);
            bones.Update(map, dt);
            int crumbling = 0;
            foreach (var e in enemies) if (e.Crumbling || e.Dissolved > 0f) crumbling++;
            ashCarry = crumbling == 0 ? 0f : ashCarry + AshRate * dt;
            for (; ashCarry >= 1f; ashCarry -= 1f)
                foreach (var e in enemies)
                {
                    if (e.Dissolved > 0f)
                    {
                        // a spirit melts from the hem up: blue flakes wherever it is already coming apart
                        for (int i = 0; i < 2; i++)
                            Dry(e.Body.Feet + new Vector2(solid.Range(-13f, 13f), -6f - solid.Range(0f, 38f) * e.Dissolved), new Vector2(solid.Range(-22f, 22f), solid.Range(-40f, -6f)), solid.Range(0.4f, 0.9f), StuffOf(e), 0f, i + 1);
                        continue;
                    }
                    if (!e.Crumbling) continue;
                    // the corpse lies on the ground, a bit wider than the body that stood there
                    float half = e.Body.Box.W * 0.9f;
                    var at = e.Body.Feet + new Vector2(solid.Range(-half, half), -solid.Range(0f, 14f));
                    Dry(at, new Vector2(solid.Range(-10f, 10f), solid.Range(-46f, -14f)), solid.Range(0.4f, 0.9f), StuffOf(e), -12f);
                }
            sparks.Update(dt);
            solid.Update(dt);
        }

        private void HitSparks(Vector2 at, float dir, int damage, in Stuff stuff)
        {
            bool ghostly = stuff.Ghostly;
            int count = (int)(Math.Min(8 + damage * 4, 28) / stuff.Amount); // where much flies out, the sparks must not hide it
            for (int i = 0; i < count; i++)
            {
                float a = sparks.Range(-0.95f, 0.75f), s = sparks.Range(60f, 190f + damage * 15f); // a fan, away from the blade
                sparks.Emit(at, new Vector2(MathF.Cos(a) * dir, MathF.Sin(a)) * s, sparks.Range(0.14f, 0.36f), ghostly ? Spirit.Wet : SparkHot, ghostly ? Spirit.WetDark : SparkCool, 260f, i % 4 == 0 ? 2 : 1);
            }
        }

        private void Bleed(Vector2 at, float dir, in Stuff stuff, int count)
        {
            var layer = stuff.Ghostly ? sparks : solid;
            for (int i = 0; i < count; i++)
            {
                // mostly away from the blow; some sprays back, where the body doesn't hide it
                float side = i % 3 == 2 ? -0.8f : 1f;
                int size = i % (stuff.Fine ? 7 : 3) == 0 ? 2 : 1;
                var from = stuff.Fine ? at + new Vector2(solid.Range(-4f, 4f), solid.Range(-5f, 5f)) : at; // not one solid blot
                layer.Emit(from, new Vector2(dir * side * solid.Range(15f, 130f), solid.Range(-140f, 10f)), solid.Range(0.35f, 0.75f), stuff.Wet, stuff.WetDark, stuff.Ghostly ? -20f : 420f, size);
            }
        }

        /// <summary>One flake of a dead enemy. A spirit's flakes shine.</summary>
        private void Dry(Vector2 at, Vector2 vel, float life, in Stuff stuff, float gravity, int size = 1) =>
            (stuff.Ghostly ? sparks : solid).Emit(at, vel, life, stuff.Dry, stuff.DryDark, stuff.Ghostly ? -30f : gravity, size);

        private void FallApart(EnemyActor e, float dir)
        {
            var box = e.Hurtbox;
            var stuff = StuffOf(e);
            if (stuff.Bones) bones.Burst(box.Center, new Vector2(box.W * 0.4f, box.H * 0.35f), dir, 12, 1f);
            int count = Math.Clamp((int)(box.W * box.H / 28f), 14, 90); // bigger enemies, more ash
            for (int i = 0; i < count; i++)
            {
                var at = new Vector2(box.X + solid.Range(0f, box.W), box.Y + solid.Range(0f, box.H));
                Dry(at, new Vector2(dir * solid.Range(-15f, 85f), solid.Range(-70f, 15f)), solid.Range(0.35f, 0.9f), stuff, 90f, i % 4 == 0 ? 2 : 1);
            }
        }

        // ------------------------------------------------------------------ movement

        /// <summary>Remembers where this body was and how far it has come since the last frame.</summary>
        private Steps Follow(Body2D body, out Vector2 moved)
        {
            if (!steps.TryGetValue(body, out var s)) steps[body] = s = new Steps { Feet = body.Feet, Grounded = body.Grounded };
            moved = body.Feet - s.Feet;
            s.Feet = body.Feet;
            return s;
        }

        /// <summary>Dust for a jump, a landing and every few pixels of running. gap = pixels run per speck of dust.</summary>
        private void GroundDust(Body2D body, Steps s, Vector2 moved, float gap)
        {
            if (body.Grounded && !s.Grounded && s.FallSpeed > 90f) Land(body.Feet, body.Width, s.FallSpeed);
            else if (!body.Grounded && s.Grounded && body.Velocity.Y < -100f) TakeOff(body.Feet, body.Width, MathF.Sign(body.Velocity.X));
            s.Grounded = body.Grounded;
            s.FallSpeed = body.Velocity.Y;
            if (!body.Grounded || MathF.Abs(body.Velocity.X) < 15f) { s.Carry = 0f; return; }
            s.Carry += MathF.Abs(moved.X);
            float back = -MathF.Sign(body.Velocity.X), kick = MathF.Min(MathF.Abs(body.Velocity.X) * 0.3f, 60f);
            for (; s.Carry >= gap; s.Carry -= gap)
                solid.Emit(body.Feet + new Vector2(back * solid.Range(0f, body.Width * 0.4f), -solid.Range(1f, 3f)), new Vector2(back * solid.Range(0f, kick), solid.Range(-42f, -8f)), solid.Range(0.3f, 0.6f), Dust, DustDark, 20f, solid.Range(0f, 1f) < 0.5f ? 2 : 1);
        }

        private void HeroSteps(PlayerController hero)
        {
            var body = hero.Body;
            var s = Follow(body, out var moved);
            GroundDust(body, s, moved, hero.Current == PlayerController.State.Dash ? 2.5f : 3.5f);
            if (hero.Current == PlayerController.State.WallSlide && body.WallContact != 0)
            {
                // scraping down the wall
                s.Wall = body.WallContact;
                s.WallCarry += MathF.Abs(moved.Y);
                for (; s.WallCarry >= 0.8f; s.WallCarry -= 0.8f)
                    solid.Emit(WallPoint(body, s.Wall), new Vector2(-s.Wall * solid.Range(8f, 55f), solid.Range(-70f, -10f)), solid.Range(0.35f, 0.75f), WallDust, DustDark, 40f, solid.Range(0f, 1f) < 0.5f ? 2 : 1);
            }
            else if (hero.Current != PlayerController.State.WallSlide && s.Wall != 0)
            {
                // kicked off the wall: a puff where his feet were
                if (body.Velocity.Y < -100f)
                    for (int i = 0; i < 34; i++)
                        solid.Emit(WallPoint(body, s.Wall) - moved, new Vector2(-s.Wall * solid.Range(5f, 75f), solid.Range(-50f, 50f)), solid.Range(0.35f, 0.75f), WallDust, DustDark, 0f, i % 2 + 1);
                s.Wall = 0;
                s.WallCarry = 0f;
            }
            if (hero.DashCuts)
            {
                // the blade's red trail, along the whole way he came this frame
                for (int i = 0; i < 9; i++)
                {
                    var at = body.Feet - moved * sparks.Range(0f, 1f) + new Vector2(0f, -22f + sparks.Range(-1f, 1f) * sparks.Range(0f, 14f));
                    sparks.Emit(at, new Vector2(-hero.Facing * sparks.Range(0f, 30f), sparks.Range(-8f, 8f)), sparks.Range(0.12f, 0.34f), CutHot, CutCool, 0f, i % 3 == 0 ? 2 : 1);
                }
            }
        }

        /// <summary>Somewhere along his side that touches the wall, from the feet to the hip.</summary>
        private Vector2 WallPoint(Body2D body, int wall) => body.Feet + new Vector2(wall * (body.Width * 0.5f - 1f), -solid.Range(0f, 18f));

        private void EnemySteps(EnemyActor e)
        {
            var body = e.Body;
            var s = Follow(body, out var moved);
            if (e.Data.Brain == "wallcrawler")
            {
                // crumbs of stone fall from under its legs
                s.Carry += moved.Length();
                for (; s.Carry >= 7f; s.Carry -= 7f)
                    solid.Emit(body.Box.Center + new Vector2(solid.Range(-5f, 5f), solid.Range(-5f, 5f)), new Vector2(solid.Range(-8f, 8f), solid.Range(-10f, 5f)), solid.Range(0.3f, 0.55f), Dust, DustDark, 160f);
            }
            else if (body.Flying)
            {
                // wisps drift off the hem of its cloak
                s.Carry += moved.Length() + 0.25f;
                var stuff = StuffOf(e);
                for (; s.Carry >= 4f; s.Carry -= 4f)
                    sparks.Emit(body.Feet - moved * sparks.Range(0f, 1f) + new Vector2(sparks.Range(-8f, 8f), sparks.Range(-12f, 0f)), new Vector2(sparks.Range(-6f, 6f), sparks.Range(-4f, 16f)), sparks.Range(0.35f, 0.8f), stuff.WetDark, new Color(6, 16, 40), 0f, sparks.Range(0f, 1f) < 0.25f ? 2 : 1);
            }
            else
            {
                GroundDust(body, s, moved, body.Width > 25f ? 2.5f : 4f); // the big and the crawling ones stir up more
                // torn off at the waist: it leaves drops behind
                if (e.Data.Id == "grave_crawler" && body.Grounded && MathF.Abs(moved.X) > solid.Range(0f, 12f))
                    solid.Emit(body.Feet + new Vector2(-e.Facing * solid.Range(8f, 16f), -2f), new Vector2(0f, solid.Range(-12f, 0f)), solid.Range(0.6f, 1.1f), Flesh.Wet, Flesh.WetDark, 30f);
            }
        }

        private void Land(Vector2 feet, float width, float speed)
        {
            int count = (int)((8f + MathF.Min(speed, 420f) / 28f) * Math.Clamp(width / 22f, 0.8f, 1.8f)); // heavier and from higher: more
            float force = 0.5f + MathF.Min(speed, 420f) / 840f;
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                solid.Emit(feet + new Vector2(side * solid.Range(2f, width * 0.45f), -2f), new Vector2(side * solid.Range(15f, 85f), solid.Range(-48f, -5f)) * force, solid.Range(0.25f, 0.55f), Dust, DustDark, 0f, i % 3 == 0 ? 2 : 1);
            }
        }

        private void TakeOff(Vector2 feet, float width, float dir)
        {
            for (int i = 0; i < 14; i++)
                solid.Emit(feet + new Vector2(solid.Range(-0.4f, 0.4f) * width, -2f), new Vector2(solid.Range(-36f, 36f) - dir * 25f, solid.Range(-40f, -4f)), solid.Range(0.2f, 0.45f), Dust, DustDark, 0f, i % 3 == 0 ? 2 : 1);
        }

        /// <summary>Dust, blood and ash: in the world layer, over the fighters.</summary>
        public void DrawWorld(PixelRenderer r) { solid.Draw(r, shines: false); bones.Draw(r); }

        /// <summary>Sparks: in the glow layer.</summary>
        public void DrawGlow(PixelRenderer r) => sparks.Draw(r);
    }
}
