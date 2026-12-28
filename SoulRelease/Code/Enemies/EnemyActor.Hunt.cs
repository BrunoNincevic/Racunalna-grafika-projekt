using System;
using System.Collections.Generic;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>waves.json "hunt": enemies that have not seen the hero for a while come looking for him, a few at a time.</summary>
    public sealed class HuntData
    {
        /// <summary>Seconds without seeing him before one has had enough [least, most]: everyone has a patience of his own.</summary>
        public float[] Patience { get; set; } = { 6f, 10f };
        /// <summary>Seconds between two that set out, so they don't all come at once.</summary>
        public float Gap { get; set; } = 1.5f;
        /// <summary>Has not found him after this long: stays where it is and waits again.</summary>
        public float GiveUp { get; set; } = 15f;
        /// <summary>From which wave on, how many may be after him for another one to set out, and how many of them may shoot.</summary>
        public List<HuntStep> Limits { get; set; } = new();
        /// <summary>Whoever is near one that sees him or is struck hears it and needn't wait (none = nobody hears anything).</summary>
        public AlarmData Alarm { get; set; }
    }

    public sealed class AlarmData
    {
        /// <summary>How far away it is heard (px), not through stone.</summary>
        public float Radius { get; set; } = 280f;
        /// <summary>Seconds before one who heard it moves [least, most], and between two of those.</summary>
        public float[] Delay { get; set; } = { 0.3f, 0.8f };
        public float Gap { get; set; } = 0.5f;
        /// <summary>So many more than the limit may be after him when it is an alarm that brings them.</summary>
        public int Extra { get; set; } = 2;
    }

    public sealed class HuntStep
    {
        public int Wave { get; set; } = 1;
        public int After { get; set; }
        public int Shooters { get; set; } = 1;
    }

    /// <summary>
    /// Sends the ones who are waiting somewhere out of his sight after him: first those who heard an alarm, then the longest wait. The limit only counts for
    /// setting out: whoever sees him comes anyway.
    /// </summary>
    public sealed class Hunt
    {
        private readonly HuntData data;
        private float rest;

        public Hunt(HuntData data) { this.data = data; }

        public void Update(IReadOnlyList<EnemyActor> enemies, TileMap map, int wave, float dt)
        {
            rest -= dt;
            HuntStep step = null;
            foreach (var s in data.Limits) if (s.Wave <= wave && (step == null || s.Wave > step.Wave)) step = s;
            if (step == null) return;
            if (data.Alarm != null)
                foreach (var e in enemies)
                    if (e.TakeCall()) foreach (var other in enemies) if (other != e) other.Hear(e.Body.Box.Center, map, data.Alarm);
            int after = 0, shooters = 0;
            EnemyActor next = null;
            foreach (var e in enemies)
            {
                e.Wait(data, dt);
                if (e.After) { after++; if (e.Shoots) shooters++; }
            }
            if (after >= step.After + (data.Alarm?.Extra ?? 0)) return;
            foreach (var e in enemies)
            {
                if (e.Impatience <= 0f || e.Shoots && shooters >= step.Shooters) continue;
                if (!e.Heard && after >= step.After) continue;
                if (rest > (e.Heard ? data.Gap - data.Alarm.Gap : 0f)) continue; // those who heard him follow each other closer
                if (next == null || e.Heard && !next.Heard || e.Heard == next.Heard && e.Impatience > next.Impatience) next = e;
            }
            if (next == null) return;
            next.SetOut();
            rest = data.Gap;
        }
    }

    public sealed partial class EnemyActor
    {
        private float unseen, patience = -1f, huntTime;
        private bool calls;

        /// <summary>Heard one of the others: it doesn't wait until its patience runs out.</summary>
        public bool Heard { get; private set; }

        /// <summary>Has it just seen the hero, or been struck by him? (once)</summary>
        internal bool TakeCall() { bool now = calls; calls = false; return now; }

        internal void Hear(Vector2 from, TileMap map, AlarmData alarm)
        {
            if (!Hunts || Heard || Aggro || Current != State.Chase || Vector2.Distance(from, Body.Box.Center) > alarm.Radius || !InView(map, from)) return;
            Heard = true;
            patience = unseen + alarm.Delay[0] + (float)Random.Shared.NextDouble() * (alarm.Delay[1] - alarm.Delay[0]);
        }


        /// <summary>Looking for the hero without having seen him.</summary>
        public bool Hunting { get; private set; }
        /// <summary>Alive and after the hero.</summary>
        public bool After => Alive && KnowsHero;
        public bool Shoots => Data.Brain is "caster" or "spitter";
        /// <summary>Seconds it has waited longer than it cares to; 0 or less = not yet.</summary>
        public float Impatience => patience < 0f ? -1f : unseen - patience;

        /// <summary>Nun and priest stay behind the others: those don't go looking.</summary>
        private bool Hunts => (Data.NeedsSight || Data.Brain == "crawler") && Data.Brain is not ("healer" or "summoner");

        /// <summary>Counts how long it has been without him.</summary>
        internal void Wait(HuntData hunt, float dt)
        {
            if (Hunting && (huntTime += dt) > hunt.GiveUp * (Data.Brain == "crawler" ? 2f : 1f)) // they are slow
            {
                Hunting = Aggro = false;
                navMove = null; lostMark = 0.9f; patrolDir = Facing; wanderTimer = 0.8f;
            }
            if (!Hunts || Aggro || Current != State.Chase) { if (!Hunts || Aggro || !Alive) { unseen = 0f; patience = -1f; Heard = false; } return; }
            if (patience < 0f) patience = hunt.Patience[0] + (float)Random.Shared.NextDouble() * (hunt.Patience[1] - hunt.Patience[0]);
            unseen += dt;
        }

        /// <summary>Has had enough of waiting: it goes to where the hero is until it sees him.</summary>
        internal void SetOut()
        {
            Aggro = Hunting = true;
            huntTime = 0f; unseen = 0f; patience = -1f;
            spotMark = 0.7f;
            Game.GameEvents.RaiseEnemySpotted(this);
        }
    }
}
