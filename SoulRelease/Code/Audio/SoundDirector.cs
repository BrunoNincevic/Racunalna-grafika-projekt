using System;
using System.Collections.Generic;
using SoulRelease.Combat;
using SoulRelease.Enemies;
using SoulRelease.Game;
using SoulRelease.Player;
using SoulRelease.Waves;

namespace SoulRelease.Audio
{
    /// <summary>
    /// Turns what happens in a run into sound names. It only listens (GameEvents) and watches the hero,
    /// the soul and the waves, so gameplay code knows nothing about sound.
    /// </summary>
    public sealed class SoundDirector
    {
        private readonly SoundSystem sound;
        private readonly PlayerController player;
        private readonly WaveDirector waves;
        private readonly string mapId;
        private SoulOrb.State soulWas = SoulOrb.State.Held;
        private bool castWas;
        private WaveDirector.Phase? phaseWas;
        private int waveWas;
        private float stride;
        private readonly HashSet<EnemyActor> vanished = new(); // corpses already heard falling to dust

        /// <summary>Call once per run, after GameEvents.Clear().</summary>
        public SoundDirector(SoundSystem sound, PlayerController player, WaveDirector waves, string mapId)
        {
            this.sound = sound; this.player = player; this.waves = waves; this.mapId = mapId;
            GameEvents.PlayerAttackStarted += id => Hero(sound.Data.Sounds.ContainsKey("slash_" + id) ? "slash_" + id : "slash");
            GameEvents.PlayerJumped += () => Hero("jump");
            GameEvents.PlayerAirJumped += () => Hero("air_jump");
            GameEvents.PlayerLanded += () => { Hero("land"); stride = 0f; };
            GameEvents.PlayerDashed += () => Hero("dash");
            GameEvents.PlayerHurt += _ => Hero("hurt");
            GameEvents.PlayerDied += () => { Hero("hurt"); Hero("defeat"); };
            GameEvents.Hit += OnHit;
            GameEvents.Blocked += hit => At(hit.Damage >= 2 ? "block_heavy" : "block", hit.Point.X);
            GameEvents.EnemyDied += e => Enemy(e, s => s.Death);
            GameEvents.EnemyAttackStarted += e => Enemy(e, s => s.Attack);
            GameEvents.EnemySpotted += e => Enemy(e, s => s.Spot);
            GameEvents.AcidTouched += (_, at) => At("acid", at.X);
            GameEvents.BossSound += (name, at) => At(name, at.X);
            GameEvents.ProjectileFired += at => At("bolt_fire", at.X);
            GameEvents.ProjectileLanded += at => At("bolt_hit", at.X);
        }

        /// <summary>A boss with its own music sets this: a name from sounds.json "music", "" for silence, null = the usual.</summary>
        public string BossMusic { get; set; }

        /// <summary>Middle of the screen in the world: sounds left of it play on the left, far ones are fainter.</summary>
        public float Ear { get; set; } = Presentation.PixelRenderer.Width / 2f;

        private void At(string name, float x, float pitch = 1f)
        {
            const float half = Presentation.PixelRenderer.Width / 2f;
            float off = x - Ear, beyond = MathF.Max(0f, MathF.Abs(off) - half);
            float volume = 1f - beyond / 420f;
            if (volume > 0.05f) sound.Play(name, half + off, pitch, MathF.Min(1f, volume));
        }

        private void Hero(string name) => At(name, player.Body.Feet.X);

        private void Enemy(object who, Func<EnemySoundData, string> pick)
        {
            if (who is EnemyActor e && sound.Data.Enemies.TryGetValue(e.Data.Id, out var s)) At(pick(s), e.Body.Feet.X, s.Pitch);
        }

        private void OnHit(HitInfo hit)
        {
            if (hit.Target is not EnemyActor e) return; // the hero being hit has its own event
            // the killing blow gets its own heavier sound; heavy blows (damage 2+) the deeper one
            At(!e.Alive && sound.Data.Sounds.ContainsKey("hit_kill") ? "hit_kill" : hit.Damage >= 2 ? "hit_heavy" : "hit", hit.Point.X);
            if (e.Alive) Enemy(e, s => s.Hurt);
        }

        public void Update(float dt, IReadOnlyList<EnemyActor> enemies)
        {
            foreach (var e in enemies)
                if ((e.Crumbling || e.Dissolved > 0f) && vanished.Add(e) && sound.Data.Enemies.TryGetValue(e.Data.Id, out var s)) At(s.Vanish, e.Body.Feet.X); // at its own speed, to last as long as the dust

            // Footsteps: one per stride while really running on the ground
            float speed = MathF.Abs(player.Body.Velocity.X);
            if (player.Current == PlayerController.State.Normal && player.Body.Grounded && speed > 60f)
            {
                stride += speed * dt;
                if (stride > 46f) { stride = 0f; Hero("footstep"); }
            }
            else stride = MathF.Min(stride + dt * 60f, 30f);

            // The soul
            bool cast = player.Current == PlayerController.State.SoulCast;
            if (cast && !castWas) Hero("soul_cast");
            castWas = cast;
            if (player.Soul is { } soul)
            {
                if (soul.Current != soulWas)
                {
                    if (soul.Current == SoulOrb.State.Out) At("soul_release", soul.Position.X);
                    if (soul.Current == SoulOrb.State.Held) Hero("soul_return");
                    soulWas = soul.Current;
                }
            }

            // Waves
            if (waves.Current != phaseWas || waves.Wave != waveWas)
            {
                if (waves.Current == WaveDirector.Phase.Banner) sound.Play(waves.IsBossWave ? "boss_start" : "wave_start");
                if (waves.Current is WaveDirector.Phase.Cleared or WaveDirector.Phase.Victory) sound.Play("wave_clear");
                phaseWas = waves.Current; waveWas = waves.Wave;
            }
            bool fightingBoss = waves.IsBossWave && waves.Current is WaveDirector.Phase.Banner or WaveDirector.Phase.Fighting && waves.IsBossWave;
            sound.SetLoops(!player.Alive ? null : BossMusic != null ? BossMusic : fightingBoss ? "boss" : mapId, mapId);
        }
    }
}
