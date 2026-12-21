using System;
using SoulRelease.Data;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Player
{
    public sealed class SoulData
    {
        /// <summary>Hero animation played while giving up the soul, and the frame on which the orb leaves.</summary>
        public string CastAnim { get; set; } = "soul";
        public int ReleaseFrame { get; set; } = 5;
        /// <summary>Where the orb appears, relative to the feet (facing right).</summary>
        public float[] SpawnOffset { get; set; } = { 4, -64 };
        /// <summary>Initial push of the orb (x forward, y negative = up), slowed by Drag.</summary>
        public float[] LaunchVelocity { get; set; } = { 140, -40 };
        public float Drag { get; set; } = 3f;
        /// <summary>Seconds enemies chase the orb (bosses lose interest sooner).</summary>
        public float LureTime { get; set; } = 4f;
        public float BossLureTime { get; set; } = 1.5f;
        /// <summary>Speed the orb flies home at once the lure ends.</summary>
        public float ReturnSpeed { get; set; } = 260f;
        /// <summary>Seconds from the soul's return until it can be used again: always a stretch without its protection.</summary>
        public float Cooldown { get; set; } = 8f;
        /// <summary>While the soul is away (from the start of the cast until it is back) the hero can't be hurt...</summary>
        public bool ProtectsHero { get; set; } = true;
        /// <summary>... and can't attack.</summary>
        public bool BlocksAttacks { get; set; } = true;
        /// <summary>Seconds he stays safe after the soul is back.</summary>
        public float ReturnGrace { get; set; } = 0.5f;
        public SpriteSetData Sprites { get; set; }
    }

    /// <summary>
    /// The hero's soul as a separate object. Held (inside the hero) -> Out (luring enemies) -> Returning -> Held.
    /// Enemies ask IsLuring / Position to decide whether to chase it instead of the hero.
    /// </summary>
    public sealed class SoulOrb
    {
        public enum State { Held, Out, Returning }

        public readonly SoulData Data;
        private readonly SpriteSet sprites;

        public State Current { get; private set; } = State.Held;
        public Vector2 Position { get; private set; }
        public float CooldownLeft { get; private set; }
        /// <summary>Size of the map in pixels: it never flies out of it.</summary>
        public Vector2 Room { get; set; } = new(PixelRenderer.Width, PixelRenderer.Height);
        public float LureLeft { get; private set; }
        public bool IsLuring => Current == State.Out && LureLeft > 0f;
        public bool Ready => Current == State.Held && CooldownLeft <= 0f;
        /// <summary>0 = just used, 1 = ready.</summary>
        public float Charge => Data.Cooldown <= 0f ? 1f : 1f - Math.Clamp(CooldownLeft / Data.Cooldown, 0f, 1f);

        private Vector2 velocity;
        private float age;

        private readonly Stride.Graphics.Texture glow;

        public SoulOrb(SoulData data, SpriteSet sprites, Stride.Graphics.Texture glow)
        {
            Data = data;
            this.sprites = sprites;
            this.glow = glow;
        }

        public void Release(Vector2 from, int facing)
        {
            Current = State.Out;
            Position = from;
            velocity = new Vector2(facing * Data.LaunchVelocity[0], Data.LaunchVelocity[1]);
            LureLeft = Data.LureTime;
            CooldownLeft = Data.Cooldown;
            age = 0f;
        }

        public void Update(Vector2 heroChest, float dt)
        {
            if (dt <= 0f) return;
            age += dt;
            if (Current == State.Held) CooldownLeft = MathF.Max(0f, CooldownLeft - dt); // recharges only once it is home

            switch (Current)
            {
                case State.Out:
                    LureLeft -= dt;
                    velocity *= MathF.Exp(-Data.Drag * dt);
                    velocity.Y += MathF.Sin(age * 3f) * 20f * dt; // gentle bob
                    Position += velocity * dt;
                    Position = new Vector2(Math.Clamp(Position.X, 24f, Room.X - 24f), Math.Clamp(Position.Y, 24f, Room.Y - 36f));
                    if (LureLeft <= 0f) Current = State.Returning;
                    break;

                case State.Returning:
                    var to = heroChest - Position;
                    float dist = to.Length();
                    float step = Data.ReturnSpeed * dt;
                    if (dist <= step + 2f) { Current = State.Held; Position = heroChest; }
                    else { to /= dist; velocity = to * Data.ReturnSpeed; Position += velocity * dt; }
                    break;
            }
        }

        public void Draw(PixelRenderer r)
        {
            if (Current == State.Held) return;
            var anim = sprites.Get("fly");
            int frame = (int)(age * anim.Fps) % anim.Frames.Length;
            // The wisp art flies right; rise upward while hovering, point along the path when moving fast.
            float angle = velocity.Length() > 60f ? MathF.Atan2(velocity.Y, velocity.X) : -MathF.PI / 2;

            // Warm golden halo, brighter and pulsing while it still lures
            float pulse = IsLuring ? 0.8f + 0.2f * MathF.Sin(age * 8f) : 0.55f;
            byte a = (byte)(255 * pulse);
            if (glow != null)
            {
                const float s = 48f; // how wide the halo is
                r.DrawStretched(glow, Position.X - s / 2, Position.Y - s / 2, s, s, new Color(a, a, a, a));
                r.DrawStretched(glow, Position.X - s / 4, Position.Y - s / 4, s / 2, s / 2, new Color(a, a, a, a));
            }
            r.DrawRotated(anim, frame, Position, angle, Color.White);
        }
    }
}
