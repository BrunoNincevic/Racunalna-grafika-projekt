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
    /// - dust under anyone who runs, jumps or lands, wisps and blue flakes around the floating Wraith;
    /// - blue light gathers in the Wraith before it swoops, and trails behind it while it does;
    /// - a red trail behind a dash that cuts (Reaping Step), and a gold one when his soul drives it (skin "soulDash");
    /// - enemies burst into ash when they die, and the corpse crumbles away while it fades: flakes come off
    ///   the painted pixels of its art, so they fit its shape and there are more of them the bigger it looks;
    /// - whoever really bleeds leaves stains on the floor, which dry up quickly (BloodSplatter).
    /// Dust, blood and ash are drawn in the world, so the soul's darkness covers them too.
    /// </summary>
    public sealed class WorldEffects
    {
        private static readonly Color SparkHot = new(255, 246, 214), SparkCool = new(220, 110, 40);
        private static readonly Color Blood = new(176, 30, 36), BloodDark = new(84, 14, 26);
        private static readonly Color Dust = new(178, 166, 156), DustDark = new(86, 78, 82), WallDust = new(214, 204, 192);
        private static readonly Color CutHot = new(255, 92, 70), CutCool = new(120, 10, 24);
        private static readonly Color SoulHot = new(255, 240, 170), SoulGold = new(255, 176, 40), SoulCool = new(130, 56, 8);
        private static readonly Color Ash = new(172, 164, 156), AshDark = new(54, 48, 58);

        /// <summary>Flakes of ash per second from a crumbling corpse the size of a ghoul.</summary>
        public float AshRate = 110f;

        private readonly Particles sparks = new() { Max = 900 }, solid = new() { Max = 2400 };
        private readonly BloodSplatter blood = new();
        private readonly Dictionary<Body2D, Steps> steps = new(); // everyone who moves, as they were last frame
        private sealed class Steps { public Vector2 Feet; public float Carry, WallCarry, FallSpeed; public int Wall; public bool Grounded; }

        /// <summary>What an enemy is made of: what a hit knocks out of it and what it falls apart into.</summary>
        private readonly struct Stuff
        {
            public readonly Color Wet, WetDark, Dry, DryDark;
            public readonly bool Ghostly; // light instead of matter: floats and shines
            public readonly float Amount; // how much flies out on a hit (1 = a ghoul)
            public readonly bool Bleeds;  // drops that stain the floor
            public readonly bool Bones;   // little bones fly out too (BoneDebris)
            public Stuff(Color wet, Color wetDark, Color dry, Color dryDark, bool ghostly = false, float amount = 1f, bool bleeds = true, bool bones = false)
            { Wet = wet; WetDark = wetDark; Dry = dry; DryDark = dryDark; Ghostly = ghostly; Amount = amount; Bleeds = bleeds; Bones = bones; }
        }

        private static readonly Stuff Flesh = new(Blood, BloodDark, Ash, AshDark);
        private static readonly Stuff DeadFlesh = new(new(158, 12, 24), new(84, 6, 18), Ash, AshDark, amount: 2.5f);
        private static readonly Stuff Bone = new(new(250, 244, 222), new(168, 156, 132), new(222, 214, 190), new(104, 96, 84), bleeds: false, bones: true);
        private static readonly Stuff Beetle = new(new(150, 92, 168), new(58, 34, 70), new(112, 84, 124), new(44, 32, 52));
        private static readonly Stuff Spirit = new(new(120, 205, 255), new(24, 84, 190), new(92, 176, 255), new(20, 60, 150), ghostly: true, amount: 0.6f, bleeds: false); // the blue of its death art

        private static Stuff StuffOf(EnemyActor e) => e.Data.Id switch
        {
            "wraith" => Spirit,
            "bone_caster" or "spitting_skull" or "bone_priest" => Bone,
            "tomb_mite" => Beetle,
            "husk_brute" or "husk_elder" or "husk_elder_chained" or "hollow_seraph" => DeadFlesh,
            _ => Flesh,
        };

        /// <summary>
        /// How big a dead enemy is next to a ghoul, by the painted area of its corpse
        /// (Tomb Mite 0.15, Bone Caster 0.6, Grave Crawler 1.3, Husk Brute 2.2, Husk Elder 5).
        /// </summary>
        private static float Mass(EnemyActor e)
        {
            var death = e.Animator.Current;
            return death?.Painted == null ? 1f : Math.Clamp(death.AreaOf(death.Frames.Length - 1) / 580f, 0.15f, 6f);
        }

        /// <summary>A random spot on the enemy as it is drawn right now.</summary>
        private Vector2 SpotOn(EnemyActor e)
        {
            var anim = e.Animator.Current;
            int count = anim?.Painted == null ? 0 : anim.Painted[e.Animator.Frame].Length;
            if (count > 0) return anim.PaintedPoint(e.Animator.Frame, solid.Random.Next(count), e.Body.Feet, e.Facing);
            var box = e.Body.Box;
            return new Vector2(box.X + solid.Range(0f, box.W), box.Y + solid.Range(0f, box.H));
        }

        private readonly BoneDebris bones = new();
        private readonly HashSet<EnemyActor> collapsed = new(); // skeletons whose corpse already came apart

        /// <summary>Call once per run, after GameEvents.Clear().</summary>
        public void Start(PlayerController hero, SpriteSet wings = null)
        {
            wingBeat = wings?.Get("beat");
            wingHero = hero;
            wingTime = -1f;
            GameEvents.PlayerAirJumped += SpreadWings;
            sparks.Clear();
            solid.Clear();
            steps.Clear();
            bones.Clear();
            blood.Clear();
            collapsed.Clear();
            ghosts.Clear();
            soulDashing = false;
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
            floors = map;
            if (dt <= 0f) return;
            if (hero.Alive) HeroSteps(hero);
            if (wingTime >= 0f && wingBeat != null && (wingTime += dt) >= wingBeat.Duration) wingTime = -1f;
            foreach (var e in enemies)
                if (e.Alive && e.Current != EnemyActor.State.Spawning) EnemySteps(e);
            foreach (var e in enemies) // the heap of a dead skeleton falls apart as it starts to fade
                if (e.Crumbling && StuffOf(e).Bones && collapsed.Add(e))
                    bones.Burst(e.Body.Feet - new Vector2(0f, 8f), new Vector2(e.Body.Width * 0.9f, 4f), 0f, 14, 0.7f);
            bones.Update(map, dt, at => Dry(at, new Vector2(solid.Range(-12f, 12f), solid.Range(-36f, -8f)), solid.Range(0.4f, 0.9f), Bone, -12f, solid.Range(1f, 2f)));
            foreach (var e in enemies)
            {
                var stuff = StuffOf(e);
                if (e.Dissolved > 0f)
                {
                    // a spirit melts from the hem up: blue flakes
                    for (int n = Chance(190f * dt); n > 0; n--)
                        Dry(SpotOn(e), new Vector2(solid.Range(-22f, 22f), solid.Range(-40f, -6f)), solid.Range(0.4f, 0.9f), stuff, 0f, solid.Range(1f, 2f));
                }
                else if (e.Crumbling)
                {
                    float mass = Mass(e);
                    for (int n = Chance(AshRate * mass * dt); n > 0; n--)
                        Dry(SpotOn(e), new Vector2(solid.Range(-14f, 14f), solid.Range(-50f, -14f)), solid.Range(0.4f, 1f), stuff, -12f, FlakeSize(mass));
                }
            }
            for (int i = ghosts.Count - 1; i >= 0; i--) if ((ghosts[i] = ghosts[i] with { Age = ghosts[i].Age + dt }).Age >= GhostLife) ghosts.RemoveAt(i);
            blood.Update(map, dt);
            sparks.Update(dt);
            solid.Update(dt);
        }

        /// <summary>A rate turned into a whole number for this frame (1.3 = one, and sometimes two).</summary>
        private int Chance(float amount) => (int)(amount + solid.Range(0f, 1f));

        private float FlakeSize(float mass) => solid.Range(1f, 1.9f + 0.3f * mass);

        private void HitSparks(Vector2 at, float dir, int damage, in Stuff stuff)
        {
            bool ghostly = stuff.Ghostly;
            int count = (int)(Math.Min(8 + damage * 4, 28) / MathF.Max(1f, stuff.Amount) * (ghostly ? 0.5f : 1f)); // where much flies out, the sparks must not hide it
            for (int i = 0; i < count; i++)
            {
                float a = sparks.Range(-0.95f, 0.75f), s = sparks.Range(60f, 190f + damage * 15f); // a fan, away from the blade
                sparks.Emit(at, new Vector2(MathF.Cos(a) * dir, MathF.Sin(a)) * s, sparks.Range(0.14f, 0.36f), ghostly ? Spirit.Wet : SparkHot, ghostly ? Spirit.WetDark : SparkCool, 260f, sparks.Range(0.9f, 1.7f), Look.Streak);
            }
        }

        private void Bleed(Vector2 at, float dir, in Stuff stuff, int count)
        {
            for (int i = 0; i < count; i++)
            {
                // mostly away from the blow; some sprays back, where the body doesn't hide it
                float side = i % 3 == 2 ? -0.8f : 1f;
                var from = at + new Vector2(solid.Range(-3f, 3f), solid.Range(-4f, 4f)); // not one solid blot
                var vel = new Vector2(dir * side * solid.Range(15f, 130f), solid.Range(-140f, 10f));
                if (stuff.Bleeds) blood.Add(from, vel, i % 5 == 0 ? solid.Range(2f, 2.8f) : solid.Range(0.9f, 1.8f), stuff.Wet, stuff.WetDark);
                else (stuff.Ghostly ? sparks : solid).Emit(from, vel, solid.Range(0.35f, 0.75f), stuff.Wet, stuff.WetDark, stuff.Ghostly ? -20f : 420f, solid.Range(1f, 2f));
            }
        }

        /// <summary>One flake of a dead enemy. A spirit's flakes shine.</summary>
        private void Dry(Vector2 at, Vector2 vel, float life, in Stuff stuff, float gravity, float size) =>
            (stuff.Ghostly ? sparks : solid).Emit(at, vel, life, stuff.Dry, stuff.DryDark, stuff.Ghostly ? -30f : gravity, size);

        private void FallApart(EnemyActor e, float dir)
        {
            var box = e.Hurtbox;
            var stuff = StuffOf(e);
            if (stuff.Bones) bones.Burst(box.Center, new Vector2(box.W * 0.4f, box.H * 0.35f), dir, 12, 1f);
            float mass = Mass(e);
            int count = (int)(stuff.Ghostly ? 48f : 45f * MathF.Max(0.2f, mass)); // bigger enemies, more and bigger flakes
            for (int i = 0; i < count; i++)
            {
                Dry(SpotOn(e), new Vector2(dir * solid.Range(-15f, 85f), solid.Range(-70f, 15f)), solid.Range(0.35f, 0.9f), stuff, 90f, stuff.Ghostly ? solid.Range(1f, 2f) : FlakeSize(mass));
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
                solid.Emit(body.Feet + new Vector2(back * solid.Range(0f, body.Width * 0.4f), -solid.Range(1f, 3f)), new Vector2(back * solid.Range(0f, kick), solid.Range(-42f, -8f)), solid.Range(0.3f, 0.6f), Dust, DustDark, 20f, solid.Range(2.5f, 5.5f), Look.Puff);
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
                    solid.Emit(WallPoint(body, s.Wall), new Vector2(-s.Wall * solid.Range(8f, 55f), solid.Range(-70f, -10f)), solid.Range(0.35f, 0.75f), WallDust, DustDark, 40f, solid.Range(2.5f, 5.5f), Look.Puff);
            }
            else if (hero.Current != PlayerController.State.WallSlide && (s.Wall != 0 || hero.KickedOff != 0))
            {
                if (hero.KickedOff != 0) s.Wall = hero.KickedOff;
                // kicked off the wall: a puff where his feet were
                if (body.Velocity.Y < -100f)
                    for (int i = 0; i < 34; i++)
                        solid.Emit(WallPoint(body, s.Wall) - moved, new Vector2(-s.Wall * solid.Range(5f, 75f), solid.Range(-50f, 50f)), solid.Range(0.35f, 0.75f), WallDust, DustDark, 0f, solid.Range(3f, 6.5f), Look.Puff);
                s.Wall = 0;
                s.WallCarry = 0f;
            }
            if (hero.Data.SoulDash) SoulDash(hero, moved);
            Wings(hero, moved);
            if (hero.DashCuts)
            {
                // the blade's red trail, along the whole way he came this frame
                for (int i = 0; i < 9; i++)
                {
                    var at = body.Feet - moved * sparks.Range(0f, 1f) + new Vector2(0f, -22f + sparks.Range(-1f, 1f) * sparks.Range(0f, 14f));
                    sparks.Emit(at, new Vector2(-hero.Facing * sparks.Range(0f, 30f), sparks.Range(-8f, 8f)), sparks.Range(0.12f, 0.34f), CutHot, CutCool, 0f, sparks.Range(1f, 2.2f), Look.Streak);
                }
            }
        }

        // ---- the soul dash
        private const float GhostLife = 0.26f, GhostGap = 26f; // after-images: seconds they last, pixels between them
        private readonly record struct Ghost(SpriteAnim Anim, int Frame, Vector2 Feet, int Facing, float Age);
        private readonly List<Ghost> ghosts = new();
        private bool soulDashing;
        private float ghostCarry;

        /// <summary>His soul throws him forward: a burst from the chest, gold off his whole body, after-images, and at the end it rushes back in.</summary>
        private void SoulDash(PlayerController hero, Vector2 moved)
        {
            var body = hero.Body;
            bool now = hero.Current == PlayerController.State.Dash;
            var chest = body.Feet + new Vector2(0f, -body.Height * 0.62f);
            float back = -hero.Facing;
            if (now && !soulDashing)
            {
                ghostCarry = GhostGap;
                for (int i = 0; i < 30; i++)
                {
                    float a = sparks.Range(-1.1f, 1.1f), v = sparks.Range(50f, 230f);
                    sparks.Emit(chest, new Vector2(MathF.Cos(a) * back, MathF.Sin(a)) * v, sparks.Range(0.18f, 0.42f), SoulHot, SoulCool, 0f, sparks.Range(1.2f, 2.4f), Look.Streak);
                }
            }
            if (now)
            {
                var anim = hero.Animator.Current;
                int frame = hero.Animator.Frame, painted = anim?.Painted == null ? 0 : anim.Painted[frame].Length;
                var shift = anim?.OffsetOf(frame) ?? Vector2.Zero;
                var artFeet = hero.ArtFeet + new Vector2(anim != null && hero.Facing != anim.Facing ? -shift.X : shift.X, shift.Y);
                for (int i = 0; i < 13; i++)
                {
                    var at = painted > 0 ? anim.PaintedPoint(frame, sparks.Random.Next(painted), artFeet, hero.Facing) : chest;
                    bool ember = i % 4 == 0; // a few float up and glow on for longer
                    sparks.Emit(at - moved * sparks.Range(0f, 1f), new Vector2(back * sparks.Range(5f, ember ? 35f : 90f), ember ? sparks.Range(-45f, -10f) : sparks.Range(-14f, 14f)),
                        ember ? sparks.Range(0.4f, 0.75f) : sparks.Range(0.16f, 0.4f), i % 3 == 0 ? SoulHot : SoulGold, SoulCool, 0f, sparks.Range(1f, 2f), ember ? Look.Speck : Look.Streak);
                }
                ghostCarry += moved.Length();
                if (ghostCarry >= GhostGap && anim != null) { ghostCarry = 0f; ghosts.Add(new Ghost(anim, frame, hero.ArtFeet, hero.Facing, 0f)); }
            }
            else if (soulDashing && hero.Current != PlayerController.State.Hurt)
                for (int i = 0; i < 16; i++)
                {
                    float life = sparks.Range(0.12f, 0.24f);
                    var from = new Vector2(back * sparks.Range(14f, 42f), sparks.Range(-18f, 18f));
                    sparks.Emit(chest + from, -from / life * 1.25f + body.Velocity * 0.7f, life, SoulGold, SoulHot, 0f, sparks.Range(1f, 1.9f), Look.Streak);
                }
            soulDashing = now;
        }

        // ---- the wings of the second jump
        private SpriteAnim wingBeat;
        private PlayerController wingHero;
        private float wingTime = -1f; // seconds into the beat, -1 = no wings
        private int WingFrame => Math.Clamp((int)(wingTime * wingBeat.Fps), 0, wingBeat.Frames.Length - 1);
        private Vector2 WingRoot => wingHero.ArtFeet + new Vector2(wingHero.Data.WingsAt[0] * wingHero.Facing, wingHero.Data.WingsAt[1]);

        /// <summary>They burst out of his back, beat down once and fall apart into embers. Light rushes down where he stood in the air.</summary>
        private void SpreadWings()
        {
            wingTime = wingBeat != null ? 0f : -1f;
            var feet = wingHero.Body.Feet;
            for (int i = 0; i < 26; i++)
            {
                float a = sparks.Range(0.15f, MathF.PI - 0.15f), v = sparks.Range(40f, 190f); // a fan, downwards
                sparks.Emit(feet + new Vector2(sparks.Range(-9f, 9f), sparks.Range(-16f, -2f)), new Vector2(MathF.Cos(a) * 1.3f, MathF.Sin(a)) * v, sparks.Range(0.18f, 0.42f), SoulHot, SoulCool, 0f, sparks.Range(1.1f, 2.2f), Look.Streak);
            }
        }

        private void Wings(PlayerController hero, Vector2 moved)
        {
            if (wingTime < 0f || wingBeat?.Painted == null) return;
            // whatever else he starts to do up there, the wings are gone at once: only embers are left
            bool cut = hero.Body.Grounded || hero.Current is not (PlayerController.State.Normal or PlayerController.State.Attack);
            int frame = WingFrame, painted = wingBeat.Painted[frame].Length;
            if (painted > 0)
                for (int i = cut ? 30 : 5; i > 0; i--)
                {
                    var at = wingBeat.PaintedPoint(frame, sparks.Random.Next(painted), WingRoot, hero.Facing);
                    sparks.Emit(at - moved * sparks.Range(0f, 1f), new Vector2(sparks.Range(-18f, 18f), sparks.Range(-8f, 40f)), sparks.Range(0.25f, 0.7f), i % 3 == 0 ? SoulHot : SoulGold, SoulCool, 20f, sparks.Range(0.9f, 1.8f));
                }
            if (cut) wingTime = -1f;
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
            else if (body.Flying && e.Seen < 0.4f) return; // unseen: nothing gives it away
            else if (body.Flying && !StuffOf(e).Ghostly) return; // a solid flier: nothing trails behind it
            else if (body.Flying)
            {
                // wisps drift off the hem of its cloak
                s.Carry += moved.Length() + 0.25f;
                var stuff = StuffOf(e);
                for (; s.Carry >= 2.6f; s.Carry -= 2.6f)
                {
                    sparks.Emit(body.Feet - moved * sparks.Range(0f, 1f) + new Vector2(sparks.Range(-8f, 8f), sparks.Range(-12f, 0f)), new Vector2(sparks.Range(-6f, 6f), sparks.Range(-4f, 16f)), sparks.Range(0.35f, 0.8f), stuff.WetDark, new Color(6, 16, 40), 0f, sparks.Range(3f, 6f), Look.Puff);
                    if (sparks.Range(0f, 1f) < 0.55f) // and flakes of light come off the rest of it
                        Dry(SpotOn(e), new Vector2(sparks.Range(-12f, 12f), sparks.Range(-6f, 16f)), sparks.Range(0.4f, 0.9f), stuff, 0f, sparks.Range(0.9f, 1.8f));
                }
                if (e.Attack != null) SwoopLight(e, stuff, moved);
            }
            else
            {
                if (e.SlamAt is { } slam)
                {
                    // a blow that reaches out over the edge of a platform: the dust comes off the edge, not out of the air
                    for (float dir = MathF.Sign(body.Feet.X - slam.X); !OnFloor(slam) && (body.Feet.X - slam.X) * dir > 4f;) slam.X += dir * 4f;
                    Land(slam, 40f, 420f);
                }
                GroundDust(body, s, moved, body.Width > 25f ? 2.5f : 4f); // the big and the crawling ones stir up more
                // torn off at the waist: it leaves drops behind
                if (e.Data.Id == "grave_crawler" && body.Grounded && MathF.Abs(moved.X) > solid.Range(0f, 12f))
                    blood.Add(body.Feet + new Vector2(-e.Facing * solid.Range(8f, 16f), -3f), new Vector2(0f, solid.Range(-12f, 0f)), solid.Range(0.8f, 1.4f), Flesh.Wet, Flesh.WetDark);
            }
        }

        /// <summary>The warning before a spirit's swoop: light rushes into it. Then it leaves a bright trail.</summary>
        private void SwoopLight(EnemyActor e, in Stuff stuff, Vector2 moved)
        {
            var chest = e.Body.Box.Center;
            if (e.Animator.Frame < e.Attack.Data.ActiveFrames[0])
                for (int i = 0; i < 3; i++)
                {
                    float a = sparks.Range(0f, MathF.PI * 2f), far = sparks.Range(20f, 36f), life = sparks.Range(0.16f, 0.26f);
                    var ray = new Vector2(MathF.Cos(a), MathF.Sin(a));
                    sparks.Emit(chest + ray * far, ray * (-far / life), life, stuff.Dry, stuff.Wet, 0f, sparks.Range(1.1f, 1.9f), Look.Streak);
                }
            else if (e.Attack.IsActiveOnFrame(e.Animator.Frame))
                for (int i = 0; i < 5; i++)
                    sparks.Emit(SpotOn(e) - moved * sparks.Range(0f, 1f), e.Body.Velocity * sparks.Range(-0.12f, 0.3f), sparks.Range(0.25f, 0.55f), stuff.Wet, stuff.WetDark, 0f, sparks.Range(1.2f, 2.4f), Look.Streak);
        }

        private TileMap floors;
        /// <summary>Is there floor right under this spot? Dust comes off nothing else.</summary>
        private bool OnFloor(Vector2 at) => floors == null || floors.Get(TileMap.ToTile(at.X), TileMap.ToTile(at.Y + 3f)) is TileKind.Solid or TileKind.OneWay;

        private void Land(Vector2 feet, float width, float speed)
        {
            int count = (int)((8f + MathF.Min(speed, 420f) / 28f) * Math.Clamp(width / 22f, 0.8f, 1.8f)); // heavier and from higher: more
            float force = 0.5f + MathF.Min(speed, 420f) / 840f;
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var at = feet + new Vector2(side * solid.Range(2f, width * 0.45f), -2f);
                if (OnFloor(at)) solid.Emit(at, new Vector2(side * solid.Range(15f, 85f), solid.Range(-48f, -5f)) * force, solid.Range(0.25f, 0.55f), Dust, DustDark, 0f, solid.Range(3f, 6.5f), Look.Puff);
            }
        }

        private void TakeOff(Vector2 feet, float width, float dir)
        {
            for (int i = 0; i < 14; i++)
            {
                var at = feet + new Vector2(solid.Range(-0.4f, 0.4f) * width, -2f);
                if (OnFloor(at)) solid.Emit(at, new Vector2(solid.Range(-36f, 36f) - dir * 25f, solid.Range(-40f, -4f)), solid.Range(0.2f, 0.45f), Dust, DustDark, 0f, solid.Range(3f, 6.5f), Look.Puff);
            }
        }

        /// <summary>Blood on the floor: in the world layer, under the fighters.</summary>
        public void DrawFloor(PixelRenderer r)
        {
            blood.DrawStains(r);
            if (wingTime >= 0f && wingBeat != null) r.DrawSprite(wingBeat, WingFrame, WingRoot, wingHero.Facing, Color.White);
            foreach (var g in ghosts)
            {
                float left = 1f - g.Age / GhostLife, k = left * left * 0.6f;
                r.DrawSilhouette(g.Anim, g.Frame, g.Feet, g.Facing, new Color((byte)(SoulGold.R * k), (byte)(SoulGold.G * k), (byte)(SoulGold.B * k), (byte)0));
            }
        }

        /// <summary>Dust, blood and ash: in the world layer, over the fighters.</summary>
        public void DrawWorld(PixelRenderer r) { solid.Draw(r, shines: false); blood.DrawDrops(r); bones.Draw(r); }

        /// <summary>Sparks: in the glow layer.</summary>
        public void DrawGlow(PixelRenderer r) => sparks.Draw(r);
    }
}
