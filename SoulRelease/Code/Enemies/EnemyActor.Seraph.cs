using System;
using System.Collections.Generic;
using SoulRelease.Data;
using SoulRelease.Physics2D;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// The Hollow Seraph's own moves. Each one shows itself first, can be dodged, and leaves her open afterwards:
    ///   Rake    claws dragged back, then swept low      jump it or dash through    claws stuck in the floor
    ///   Slam    wings up, then down, a wave each way    dash out, jump the wave    head on the floor
    ///   Rain    stone feathers all over the room        stand between them         she stands still the whole time
    ///   Devour  runs at him on all fours, biting        dash through, or pogo      runs into the wall
    ///   Hands   arms into the floor, hands under him    keep moving, jump the last arms stuck in the floor
    ///   Lights  dark, up to the ceiling, drops on him   move when the eyes open    down on her hands
    /// Numbers are in enemies.json ("seraph"); what she throws and breaks is in SeraphFight.cs.
    /// </summary>
    public sealed partial class EnemyActor
    {
        public enum SeraphMove { None, Rake, Slam, Rain, Devour, Hands, Lights, Scream }
        private enum Posture { Tall, Low, Running }

        internal SeraphFight Fight;
        /// <summary>0 = still the statue's grey, 1 = her own colours.</summary>
        internal float StoneTint;

        public SeraphMove Act { get; private set; }
        /// <summary>She can't do anything right now: the moment to hit her.</summary>
        public bool Open { get; private set; }
        /// <summary>In the dark, above him: where her eyes are and how far they are open.</summary>
        public (Vector2 At, float Open)? EyesAbove { get; private set; }
        /// <summary>For tests: does this move next, and nothing else.</summary>
        public SeraphMove? Forced;

        private bool hidden;     // up in the dark: nothing to hit
        private Posture posture;
        private float moveTime, rest = 0.5f, lightsTimer, strideTime;
        private bool halfDone;
        private SeraphMove lastMove, moveBefore;
        private float dropX, scrapeX, stunFrom;
        private int volley;
        private float touchGrace; // just getting up: whoever stood there to hit her gets a moment to leave

        private Aabb SeraphBox => Aabb.FromFeet(Body.Feet, posture switch
        {
            Posture.Low => new RectData { X = -48f, Y = -98f, W = 124f, H = 98f },
            Posture.Running => new RectData { X = -46f, Y = -100f, W = 128f, H = 100f },
            _ => new RectData { X = -34f, Y = -150f, W = 78f, H = 150f },
        }, Facing);

        private static readonly RectData[] ArmOut = { new() { X = 40f, Y = -90f, W = 60f, H = 38f } };
        private static readonly RectData[] ArmDown = { new() { X = 40f, Y = -62f, W = 60f, H = 62f }, new() { X = 100f, Y = -34f, W = 34f, H = 34f } };

        /// <summary>Her arm while she rakes, held out before it and stuck in the floor after it, can be struck like the rest of her.</summary>
        public IReadOnlyList<Aabb> Limbs => Act != SeraphMove.Rake || Data.Seraph == null ? Array.Empty<Aabb>()
            : Array.ConvertAll(moveTime < Data.Seraph.RakeTell ? ArmOut : ArmDown, r => Aabb.FromFeet(Body.Feet, r, Facing));

        /// <summary>Only walking into her while she is on her feet pushes him away, not coming close to strike back.</summary>
        public bool Touches => veil < 0.4f && (Data.Seraph == null || Act == SeraphMove.None && Current == State.Chase && touchGrace <= 0f);

        /// <summary>
        /// The hero can't walk through it, only dash. Not while it can't be seen, and not while it rushes past him (or a Wraith swoops): it would carry him along.
        /// </summary>
        public bool Solid => CanBeHit && veil <= 0f && !hidden && !(Data.Veil != null && Current == State.Attack) && (Data.Seraph == null ? MathF.Abs(Body.Velocity.X) < 210f : posture != Posture.Running);

        internal void Hold(string anim, int frame) => Animator.Hold(sprites.Get(anim), frame);

        internal void Rouse() { Current = State.Chase; rest = 0.35f; StoneTint = 1f; }

        private bool Hurting => Health <= MaxHealth * Data.Seraph.ChandelierAt;

        private void Begin(SeraphMove m, Target target)
        {
            moveBefore = lastMove; lastMove = Act = m;
            moveTime = 0f; volley = 0; Open = false;
            if (m is not (SeraphMove.Lights or SeraphMove.Scream)) FaceTo(target.Feet.X);
        }

        private void EndMove()
        {
            Act = SeraphMove.None; Open = false; posture = Posture.Tall; touchGrace = 0.7f;
            var r = Data.Seraph.Rest;
            rest = (r[0] + (r[1] - r[0]) * (float)Random.Shared.NextDouble()) * (Hurting ? Data.Seraph.RestWhenHurt : 1f);
        }

        private void FaceTo(float x) { if (MathF.Abs(x - Body.Feet.X) > 4f) Facing = x < Body.Feet.X ? -1 : 1; }

        private void UpdateSeraph(Target target, float dt)
        {
            if (Fight == null || Current == State.Spawning) return; // the fight poses her until she is awake
            var d = Data.Seraph;
            float was = moveTime; moveTime += dt; lightsTimer -= dt; touchGrace -= dt;
            bool At(float t) => was < t && moveTime >= t;
            float t = moveTime;

            switch (Act)
            {
                case SeraphMove.None: Stalk(target, dt); break;

                case SeraphMove.Rake:
                {
                    if (At(0.01f)) Fight.Sound("seraph_snarl", Body.Feet.X);
                    float s = t - d.RakeTell;
                    if (s < 0f) { Hold("rake", s > -0.09f ? 7 : 1 + (int)(t / d.RakeTell * 6f)); break; }
                    if (At(d.RakeTell)) Fight.Sound("seraph_swing", Body.Feet.X);
                    if (s < 0.18f)
                    {
                        Hold("rake", s < 0.08f ? 8 : 9);
                        Fight.Strike(Aabb.FromFeet(Body.Feet, new RectData { X = -40f, Y = -36f, W = 172f, H = 36f }, Facing), "seraph_rake", 1, Body.Feet.X);
                        break;
                    }
                    if (At(d.RakeTell + 0.18f)) { Fight.Debris(Body.Feet + new Vector2(Facing * 95f, -4f), 12); ScreenShake.Add(3f); }
                    Stuck();
                    Hold("rake", 10 + (int)(t * 7f) % 3);
                    if (s > 0.18f + d.RakeOpen) EndMove();
                    break;
                }

                case SeraphMove.Slam:
                {
                    if (At(0.01f)) Fight.Sound("seraph_snarl", Body.Feet.X);
                    float s = t - d.SlamTell;
                    if (s < 0f) { Hold("slam", s > -0.1f ? 12 : Math.Min(11, 1 + (int)(t / (d.SlamTell - 0.1f) * 11f))); break; }
                    if (At(d.SlamTell))
                    {
                        Fight.Shockwaves(Body.Feet.X);
                        Fight.Sound("seraph_slam", Body.Feet.X);
                        for (int i = -5; i <= 5; i++) Fight.Puff(Body.Feet + new Vector2(i * 18f, 0f), 2, 70f);
                        ScreenShake.Add(6f);
                    }
                    if (s < 0.12f) Fight.Strike(new Aabb(Body.Feet.X - 104f, Body.Feet.Y - 96f, 208f, 96f), "seraph_slam", 1, Body.Feet.X, 260f);
                    Stuck();
                    Hold("slam", s < 0.12f ? 13 : 14 + (int)(t * 5f) % 3);
                    if (s > 0.12f + d.SlamOpen) EndMove();
                    break;
                }

                case SeraphMove.Rain:
                {
                    if (At(0.05f)) Fight.Sound("seraph_snarl", Body.Feet.X);
                    if (At(d.RainTell * 0.6f)) Fight.Sound("seraph_scream", Body.Feet.X);
                    Hold("scream", t < d.RainTell ? 1 + (int)(t / d.RainTell * 5f) : 6 + (int)(t * 9f) % 6);
                    Open = true; // rooted to the spot with her head back
                    if (volley < d.RainVolleys && t >= d.RainTell + volley * d.RainEvery) { volley++; Fight.DropFeathers(); ScreenShake.Add(1.5f); }
                    if (t > d.RainTell + (d.RainVolleys - 1) * d.RainEvery + d.FeatherWarning + 0.7f) EndMove();
                    break;
                }

                case SeraphMove.Devour:
                {
                    if (At(0.01f)) Fight.Sound("seraph_snarl", Body.Feet.X);
                    if (stunFrom > 0f)
                    {
                        // into the wall
                        float s = t - stunFrom;
                        Stuck();
                        Hold("stun", s < 0.25f ? 2 + (int)(s / 0.25f * 3f) : 5 + (int)(s * 6f) % 8);
                        if (s > d.DevourOpen) { stunFrom = 0f; EndMove(); }
                        break;
                    }
                    if (t < d.DevourTell)
                    {
                        FaceTo(t < d.DevourTell * 0.6f ? target.Feet.X : Body.Feet.X);
                        posture = Posture.Running;
                        Hold("charge", t < d.DevourTell * 0.8f ? 1 + (int)(t / d.DevourTell * 3f) : 3);
                        if (Random.Shared.NextDouble() < 0.4) Fight.Puff(Body.Feet - new Vector2(Facing * 50f, 0f), 1, 40f);
                        break;
                    }
                    if (At(d.DevourTell)) Fight.Sound("seraph_scream", Body.Feet.X);
                    Hold("charge", 4 + (int)((t - d.DevourTell) * 20f) % 13);
                    Body.Feet.X += Facing * d.DevourSpeed * dt;
                    if (Random.Shared.NextDouble() < 0.7) Fight.Puff(Body.Feet - new Vector2(Facing * 40f, 0f), 1, 40f);
                    Fight.Strike(Aabb.FromFeet(Body.Feet, new RectData { X = -30f, Y = -56f, W = 118f, H = 56f }, Facing), "seraph_devour", d.DevourDamage, Body.Feet.X, 280f);
                    float wall = Facing < 0 ? Fight.Left + 84f : Fight.Right - 84f;
                    if ((wall - Body.Feet.X) * Facing <= 0f)
                    {
                        Body.Feet.X = wall;
                        stunFrom = t;
                        Fight.Sound("seraph_slam", wall);
                        Fight.Debris(new Vector2(wall + Facing * 80f, Body.Feet.Y - 60f), 22);
                        for (int i = 0; i < 6; i++) Fight.Puff(new Vector2(wall + Facing * 78f, Body.Feet.Y - i * 18f), 2, 50f);
                        ScreenShake.Add(6f);
                    }
                    break;
                }

                case SeraphMove.Hands:
                {
                    if (At(0.01f)) Fight.Sound("seraph_snarl", Body.Feet.X);
                    if (At(d.HandsTell * 0.7f)) { Fight.Sound("seraph_burst", Body.Feet.X); ScreenShake.Add(3f); Fight.Debris(Body.Feet + new Vector2(Facing * 40f, -4f), 8); }
                    Hold("hands", t < d.HandsTell * 0.7f ? (t < 0.15f ? 0 : 1) : 2 + (int)(t * 8f) % 11);
                    if (t > d.HandsTell * 0.7f) Stuck();
                    if (volley < 3 && t >= d.HandsTell + volley * d.HandsEvery) { volley++; Fight.SendHands(last: volley == 3); }
                    if (t > d.HandsTell + 3f * d.HandsEvery + d.HandsOpen) EndMove();
                    break;
                }

                case SeraphMove.Lights: UpdateLights(target, d, t, At); break;

                case SeraphMove.Scream:
                    // half her health: she screams the chandelier down
                    Open = true;
                    Hold("scream", Math.Min(12, 1 + (int)(t * 10f)));
                    if (At(0.35f)) { Fight.Scream(Body.Feet.X); Fight.DropChandelier(); }
                    if (t > 2.0f) EndMove();
                    break;
            }
            Body.Feet.Y = hidden ? Body.Feet.Y : Fight.Floor;
            Body.Feet.X = Math.Clamp(Body.Feet.X, Fight.Left + 40f, Fight.Right - 40f);
        }

        private void Stuck() { Open = true; posture = Posture.Low; }

        /// <summary>Between two moves: turns to him, comes closer, then picks the next.</summary>
        private void Stalk(Target target, float dt)
        {
            posture = Posture.Tall;
            rest -= dt;
            if (!target.Valid) { Animator.Play(sprites.Get("idle")); Animator.Update(dt); return; }
            FaceTo(target.Feet.X);
            float gap = MathF.Abs(target.Feet.X - Body.Feet.X);
            bool walks = gap > 74f;
            if (walks)
            {
                Body.Feet.X += Facing * Data.Seraph.WalkSpeed * (Hurting ? 1.25f : 1f) * dt;
                strideTime += dt;
                if (strideTime > 0.62f) { strideTime = 0f; Fight.Sound("seraph_step", Body.Feet.X); ScreenShake.Add(1.2f); Fight.Puff(Body.Feet, 2, 26f); }
            }
            Animator.Play(sprites.Get(walks ? "walk" : "idle"));
            Animator.Update(dt);
            if (rest > 0f) return;

            if (Forced is { } f) { if (f != SeraphMove.None) Begin(f, target); return; }
            if (!halfDone && Hurting) { halfDone = true; Begin(SeraphMove.Scream, target); return; }
            if (Health <= MaxHealth * Data.Seraph.LightsOutAt && lightsTimer <= 0f) { lightsTimer = Data.Seraph.LightsOutEvery; Begin(SeraphMove.Lights, target); return; }
            Begin(Pick(gap, Fight.InReach(target.Feet.Y)), target);
        }

        private SeraphMove Pick(float gap, bool low)
        {
            // up on something: only the feathers get there
            if (!low && lastMove != SeraphMove.Rain) return SeraphMove.Rain;
            bool near = gap < 135f;
            Span<(SeraphMove Move, int Weight)> choice = stackalloc (SeraphMove, int)[]
            {
                (SeraphMove.Rake, near ? 3 : 0), (SeraphMove.Slam, near ? 3 : 0),
                (SeraphMove.Devour, near ? 2 : 5), (SeraphMove.Hands, near ? 2 : 3), (SeraphMove.Rain, near ? 1 : 3),
            };
            int sum = 0;
            for (int i = 0; i < choice.Length; i++)
            {
                if (choice[i].Move == lastMove) choice[i].Weight = 0;                      // never twice in a row
                else if (choice[i].Move == moveBefore) choice[i].Weight = (choice[i].Weight + 1) / 2;
                sum += choice[i].Weight;
            }
            int pick = Random.Shared.Next(sum);
            foreach (var (move, weight) in choice) if ((pick -= weight) < 0) return move;
            return SeraphMove.Hands;
        }

        private void UpdateLights(Target target, SeraphData d, float t, Func<float, bool> at)
        {
            const float crouch = 0.7f, gone = 0.95f, fall = 0.2f;
            float eyes = gone + d.LightsScrape, drop = eyes + d.LightsEyes, land = drop + fall;
            EyesAbove = null;
            if (at(0.02f)) { Fight.WantsDark = true; Fight.Sound("seraph_scream", Body.Feet.X); }
            if (t < gone)
            {
                Hold("leap", t < crouch ? Math.Min(3, (int)(t / crouch * 4f)) : 4 + (int)((t - crouch) / (gone - crouch) * 5f));
                if (at(crouch)) { ScreenShake.Add(4f); Fight.Puff(Body.Feet, 8, 80f); scrapeX = Body.Feet.X; }
                return;
            }
            if (t < drop)
            {
                hidden = true;
                Body.Feet.Y = Fight.Floor - 420f;
                if (t < eyes)
                {
                    // you only hear her, going to and fro overhead, and the dust she scrapes loose
                    for (int i = 0; i < 4; i++) if (at(gone + 0.1f + i * d.LightsScrape / 4f))
                    {
                        scrapeX = Math.Clamp(target.Feet.X + (i % 2 == 0 ? 150f : -150f) * (1f - i * 0.25f), Fight.Left + 30f, Fight.Right - 30f);
                        Fight.Sound("seraph_scrape", scrapeX);
                        for (int k = 0; k < 5; k++) Fight.Puff(new Vector2(scrapeX + k * 6f, Fight.Floor - MathF.Min(225f, Fight.Room.Ceiling)), 2, 12f, 150f);
                    }
                    Body.Feet.X = scrapeX;
                    return;
                }
                if (at(eyes)) { dropX = Math.Clamp(target.Feet.X, Fight.Left + 60f, Fight.Right - 60f); Fight.Sound("seraph_eyes", dropX); }
                Body.Feet.X = dropX;
                EyesAbove = (new Vector2(dropX, Fight.Floor - 190f), (t - eyes) / d.LightsEyes);
                return;
            }
            if (t < land)
            {
                float k = (t - drop) / fall;
                Body.Feet = new Vector2(dropX, Fight.Floor - 300f * (1f - k * k));
                Hold("stun", 3);
                return;
            }
            if (at(land))
            {
                hidden = false;
                FaceTo(target.Feet.X);
                Body.Feet = new Vector2(dropX, Fight.Floor);
                Fight.WantsDark = false;
                Fight.Shockwaves(dropX);
                Fight.Sound("seraph_slam", dropX);
                Fight.Debris(Body.Feet, 24);
                for (int i = -4; i <= 4; i++) Fight.Puff(Body.Feet + new Vector2(i * 16f, 0f), 3, 80f);
                ScreenShake.Add(6f);
            }
            float s = t - land;
            if (s < 0.1f) Fight.Strike(new Aabb(dropX - 58f, Fight.Floor - 90f, 116f, 90f), "seraph_drop", d.DropDamage, dropX, 280f);
            Stuck();
            Hold("stun", s < 0.15f ? 4 : 5 + (int)(s * 6f) % 8);
            if (s > d.LightsOpen) EndMove();
        }

        private void DrawSeraph(PixelRenderer r)
        {
            if (Fight == null || Fight.Sleeping || hidden && Act == SeraphMove.Lights && Body.Feet.Y < Fight.Floor - 310f) return; // still a statue, or up in the dark
            // the statue is painted darker than she is: it warms up as the stone cracks
            float k = StoneTint;
            var tint = new Color((byte)MathUtil.Lerp(117, 255, k), (byte)MathUtil.Lerp(115, 255, k), (byte)MathUtil.Lerp(143, 255, k));
            float shiver = Current == State.Spawning && Animator.Frame is > 0 and < 20 && Animator.Current?.Name == "wake" ? MathF.Sin(Animator.Frame * 9f + bobTime) : 0f;
            r.DrawSprite(Animator, Body.Feet + new Vector2(shiver, 0f), Facing, tint, FlashAmount * 0.32f); // all of her in white would blind him
        }
    }
}
