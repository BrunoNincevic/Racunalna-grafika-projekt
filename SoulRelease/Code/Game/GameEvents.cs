using System;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public readonly struct HitInfo
    {
        public readonly object Attacker;
        public readonly object Target;
        public readonly string AttackId;
        public readonly int Damage;
        public readonly Vector2 Point;

        public HitInfo(object attacker, object target, string attackId, int damage, Vector2 point)
        {
            Attacker = attacker; Target = target; AttackId = attackId; Damage = damage; Point = point;
        }
    }

    /// <summary>
    /// Static event hub so systems (player, enemies, waves, HUD, sound) don't need references to each other.
    /// Shared file: tell your teammate before you add or change an event.
    /// </summary>
    public static class GameEvents
    {
        public static event Action<HitInfo> Hit;
        public static event Action<HitInfo> Blocked;     // caught on a shield: no damage
        public static event Action<string> PlayerAttackStarted;
        public static event Action PlayerJumped;
        /// <summary>The second jump, in the air (PlayerJumped is not raised for it).</summary>
        public static event Action PlayerAirJumped;
        public static event Action PlayerLanded;
        public static event Action PlayerDashed;
        public static event Action<int> PlayerHurt;      // health left
        public static event Action PlayerDied;
        public static event Action<object> EnemyDied;    // the EnemyActor
        public static event Action SoulReleased;
        public static event Action<object> EnemyAttackStarted; // the EnemyActor
        public static event Action<object> EnemySpotted;       // it noticed the hero
        public static event Action<Vector2> ProjectileFired;
        public static event Action<Vector2> ProjectileLanded;

        public static event Action<object, Vector2> AcidTouched; // who fell in (the hero or an EnemyActor), and where

        public static event Action<string, Vector2> BossSound; // a sound name from sounds.json, and where

        public static void RaiseAcidTouched(object who, Vector2 at) => AcidTouched?.Invoke(who, at);
        public static void RaiseBossSound(string name, Vector2 at) => BossSound?.Invoke(name, at);
        public static void RaiseHit(in HitInfo hit) => Hit?.Invoke(hit);
        public static void RaiseBlocked(in HitInfo hit) => Blocked?.Invoke(hit);
        public static void RaisePlayerAttackStarted(string attackId) => PlayerAttackStarted?.Invoke(attackId);
        public static void RaisePlayerJumped() => PlayerJumped?.Invoke();
        public static void RaisePlayerAirJumped() => PlayerAirJumped?.Invoke();
        public static void RaisePlayerLanded() => PlayerLanded?.Invoke();
        public static void RaisePlayerDashed() => PlayerDashed?.Invoke();
        public static void RaisePlayerHurt(int healthLeft) => PlayerHurt?.Invoke(healthLeft);
        public static void RaisePlayerDied() => PlayerDied?.Invoke();
        public static void RaiseEnemyDied(object enemy) => EnemyDied?.Invoke(enemy);
        public static void RaiseSoulReleased() => SoulReleased?.Invoke();
        public static void RaiseEnemyAttackStarted(object enemy) => EnemyAttackStarted?.Invoke(enemy);
        public static void RaiseEnemySpotted(object enemy) => EnemySpotted?.Invoke(enemy);
        public static void RaiseProjectileFired(Vector2 at) => ProjectileFired?.Invoke(at);
        public static void RaiseProjectileLanded(Vector2 at) => ProjectileLanded?.Invoke(at);

        /// <summary>Drops every listener, for restarting a run.</summary>
        public static void Clear()
        {
            BossSound = null;
            AcidTouched = null;
            Hit = null;
            Blocked = null;
            PlayerAttackStarted = null;
            PlayerJumped = null;
            PlayerAirJumped = null;
            PlayerLanded = null;
            PlayerDashed = null;
            PlayerHurt = null;
            PlayerDied = null;
            EnemyDied = null;
            SoulReleased = null;
            EnemyAttackStarted = null;
            EnemySpotted = null;
            ProjectileFired = null;
            ProjectileLanded = null;
        }
    }
}
