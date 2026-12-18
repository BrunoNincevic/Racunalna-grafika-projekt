using System;
using System.Collections.Generic;
using SoulRelease.Enemies;
using SoulRelease.Game;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Presentation
{
    /// <summary>
    /// Particles that answer what happens in the fight (it only listens to GameEvents, never changes the game):
    /// - sparks when a blow lands on an enemy (glow layer), drops of blood when the hero is hit;
    /// - dust when the hero lands;
    /// - enemies burst into ash when they die, and the corpse crumbles away while it fades.
    /// Dust, blood and ash are drawn in the world, so the soul's darkness covers them too.
    /// </summary>
    public sealed class WorldEffects
    {
        private static readonly Color SparkHot = new(255, 246, 214), SparkCool = new(220, 110, 40);
        private static readonly Color Blood = new(176, 30, 36), BloodDark = new(84, 14, 26);
        private static readonly Color Dust = new(138, 128, 122), DustDark = new(72, 66, 70);
        private static readonly Color Ash = new(172, 164, 156), AshDark = new(54, 48, 58);

        /// <summary>Flakes of ash per second from a crumbling corpse.</summary>
        public float AshRate = 110f;

        private readonly Particles sparks = new(), solid = new();
        private float ashCarry;

        /// <summary>Call once per run, after GameEvents.Clear().</summary>
        public void Start(PlayerController hero)
        {
            sparks.Clear();
            solid.Clear();
            GameEvents.Hit += hit =>
            {
                if (hit.Target is EnemyActor e) HitSparks(hit.Point, Away(hero.Body.Feet.X, e.Body.Feet.X, hero.Facing), hit.Damage);
                else if (hit.Target == hero) Bleed(hero.Body.Box.Center, -hero.Facing); // he was turned towards the blow
            };
            GameEvents.PlayerLanded += () => Land(hero.Body.Feet);
            GameEvents.EnemyDied += who => { if (who is EnemyActor e) BurstIntoAsh(e, Away(hero.Body.Feet.X, e.Body.Feet.X, hero.Facing)); };
        }

        private static float Away(float from, float to, int facing) => MathF.Abs(to - from) < 2f ? facing : MathF.Sign(to - from);

        /// <summary>Gameplay step (GameClock.Delta), so hitstop freezes the sparks with everything else.</summary>
        public void Update(IReadOnlyList<EnemyActor> enemies, float dt)
        {
            if (dt <= 0f) return;
            int crumbling = 0;
            foreach (var e in enemies) if (e.Crumbling) crumbling++;
            ashCarry = crumbling == 0 ? 0f : ashCarry + AshRate * dt;
            for (; ashCarry >= 1f; ashCarry -= 1f)
                foreach (var e in enemies)
                {
                    if (!e.Crumbling) continue;
                    // the corpse lies on the ground, a bit wider than the body that stood there
                    float half = e.Body.Box.W * 0.9f;
                    var at = e.Body.Feet + new Vector2(solid.Range(-half, half), -solid.Range(0f, 14f));
                    solid.Emit(at, new Vector2(solid.Range(-10f, 10f), solid.Range(-46f, -14f)), solid.Range(0.4f, 0.9f), Ash, AshDark, -12f);
                }
            sparks.Update(dt);
            solid.Update(dt);
        }

        private void HitSparks(Vector2 at, float dir, int damage)
        {
            int count = Math.Min(8 + damage * 4, 28);
            for (int i = 0; i < count; i++)
            {
                float a = sparks.Range(-0.95f, 0.75f), s = sparks.Range(60f, 190f + damage * 15f); // a fan, away from the blade
                sparks.Emit(at, new Vector2(MathF.Cos(a) * dir, MathF.Sin(a)) * s, sparks.Range(0.14f, 0.36f), SparkHot, SparkCool, 260f, i % 4 == 0 ? 2 : 1);
            }
        }

        private void Bleed(Vector2 at, float dir)
        {
            for (int i = 0; i < 12; i++)
                solid.Emit(at, new Vector2(dir * solid.Range(10f, 110f), solid.Range(-120f, 10f)), solid.Range(0.3f, 0.6f), Blood, BloodDark, 420f, i % 3 == 0 ? 2 : 1);
        }

        private void Land(Vector2 feet)
        {
            for (int i = 0; i < 20; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                solid.Emit(feet + new Vector2(side * solid.Range(2f, 9f), -2f), new Vector2(side * solid.Range(15f, 85f), solid.Range(-48f, -5f)), solid.Range(0.25f, 0.55f), Dust, DustDark, 0f, i % 3 == 0 ? 2 : 1);
            }
        }

        private void BurstIntoAsh(EnemyActor e, float dir)
        {
            var box = e.Hurtbox;
            int count = Math.Clamp((int)(box.W * box.H / 28f), 14, 90); // bigger enemies, more ash
            for (int i = 0; i < count; i++)
            {
                var at = new Vector2(box.X + solid.Range(0f, box.W), box.Y + solid.Range(0f, box.H));
                solid.Emit(at, new Vector2(dir * solid.Range(-15f, 85f), solid.Range(-70f, 15f)), solid.Range(0.35f, 0.9f), Ash, AshDark, 90f, i % 4 == 0 ? 2 : 1);
            }
        }

        /// <summary>Dust, blood and ash: in the world layer, over the fighters.</summary>
        public void DrawWorld(PixelRenderer r) => solid.Draw(r, shines: false);

        /// <summary>Sparks: in the glow layer.</summary>
        public void DrawGlow(PixelRenderer r) => sparks.Draw(r);
    }
}
