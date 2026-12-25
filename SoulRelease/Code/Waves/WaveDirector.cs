using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Waves
{
    // ---------------------------------------------------------------- data (Content/data/waves.json)

    public sealed class SpawnGroupData
    {
        public string Enemy { get; set; }
        public int Count { get; set; } = 1;
        /// <summary>Seconds after the wave starts before the first of this group appears.</summary>
        public float Delay { get; set; }
        /// <summary>Seconds between members of this group.</summary>
        public float Interval { get; set; } = 1.5f;
        /// <summary>Spawn marker letter; empty = "F" for fliers, "S" for walkers.</summary>
        public string At { get; set; }
    }

    public sealed class WaveData
    {
        public bool Boss { get; set; }
        /// <summary>Most enemies alive at once; the rest wait their turn.</summary>
        public int MaxAlive { get; set; } = 6;
        public List<SpawnGroupData> Spawns { get; set; } = new();
        /// <summary>The line under "WAVE n" (empty = the usual one).</summary>
        public string Title { get; set; }
        /// <summary>By map id: another line there, with the same enemies.</summary>
        public Dictionary<string, string> TitleOn { get; set; }
        /// <summary>What stands there once it is won (empty = WAVE CLEARED).</summary>
        public string Cleared { get; set; }
        /// <summary>By map id: a different wave with this number on that map.</summary>
        public Dictionary<string, WaveData> OnMap { get; set; }
    }

    public sealed class EndlessData
    {
        /// <summary>After the last wave, cycle through the last this-many waves...</summary>
        public int RepeatLast { get; set; } = 5;
        /// <summary>...with this much more health and enemies per extra wave (0.1 = +10%).</summary>
        public float HealthPerWave { get; set; } = 0.1f;
        public float CountPerWave { get; set; } = 0.15f;
    }

    public sealed class WaveFileData
    {
        public float BannerTime { get; set; } = 2.2f;
        public float BreakTime { get; set; } = 3f;
        public List<WaveData> Waves { get; set; } = new();
        public EndlessData Endless { get; set; } = new();
        /// <summary>Who comes along with a Censer Nun when the wave has nobody else left.</summary>
        public string Escort { get; set; } = "ghoul";
        /// <summary>When the ones who haven't seen the hero come looking for him (none = never).</summary>
        public Enemies.HuntData Hunt { get; set; } = new();
    }

    // ---------------------------------------------------------------- runtime

    /// <summary>
    /// Runs the waves: announces a wave, spawns its groups on schedule, waits until every enemy is dead,
    /// takes a short break (upgrade picks go here in milestone 5), then starts the next.
    /// After the last wave it continues forever with tougher repeats (endless mode).
    /// The director only decides WHAT spawns WHERE and WHEN; the game creates the enemies.
    /// </summary>
    public sealed class WaveDirector
    {
        public enum Phase { Banner, Fighting, Cleared, Choosing, AfterPick, Victory }

        /// <summary>When true, a cleared wave stops in Phase.Choosing until PickDone() is called.</summary>
        public bool UpgradePicks { get; set; }
        private bool pickDone;

        /// <summary>Can the hero get from the first spot to the second? Nobody appears where he can't go (closed rooms), except ghosts.</summary>
        public Func<Vector2, Vector2, bool> HeroCanReach { get; set; }
        /// <summary>The Censer Nun, who has nothing to do alone, and those who can come with her.</summary>
        public Func<string, bool> IsHealer { get; set; }
        public Func<string, bool> CanEscort { get; set; }
        /// <summary>Does this enemy go through stone? Then it gets to the hero from anywhere.</summary>
        public Func<string, bool> IsGhost { get; set; }

        /// <summary>The game calls this once the player picked an upgrade.</summary>
        public void PickDone()
        {
            pickDone = true;
            Enter(Phase.AfterPick);
        }

        public readonly struct SpawnRequest
        {
            public readonly string EnemyId; public readonly Vector2 Feet; public readonly float HealthMultiplier;
            public SpawnRequest(string id, Vector2 feet, float hp) { EnemyId = id; Feet = feet; HealthMultiplier = hp; }
        }

        private sealed class Pending { public string Enemy; public float Time; public string At; }

        private readonly WaveFileData data;
        private readonly TileMap map;
        private readonly Func<string, bool> isFlier;
        private readonly Random rng = new();
        private readonly List<Pending> pending = new();

        public Phase Current { get; private set; } = Phase.Banner;
        /// <summary>1-based wave number.</summary>
        public int Wave { get; private set; } = 1;
        public bool IsBossWave { get; private set; }
        public bool Endless => Wave > data.Waves.Count;
        public int TotalWaves => data.Waves.Count;
        public float PhaseTime { get; private set; }
        public int RemainingToSpawn => pending.Count;

        private WaveData currentWave;
        private float healthMultiplier = 1f;
        private float fightTime;

        private readonly string mapId;
        public string Title => mapId != null && currentWave.TitleOn != null && currentWave.TitleOn.TryGetValue(mapId, out var here) ? here : currentWave.Title;
        public string ClearedLine => currentWave.Cleared ?? "WAVE CLEARED";
        /// <summary>Is this enemy part of the wave now running?</summary>
        public bool Has(string enemyId) => currentWave.Spawns.Any(s => s.Enemy == enemyId);

        /// <summary>Can this enemy walk from there to the hero? Off-screen places from which it can are used first (null = don't ask).</summary>
        public Func<string, Vector2, Vector2, bool> CanReach { get; set; }
        /// <summary>Bosses rise at the map's "E" markers, if it has any: only there is room for them.</summary>
        public Func<string, bool> IsBoss { get; set; }

        public WaveDirector(WaveFileData data, TileMap map, Func<string, bool> isFlier, string mapId = null)
        {
            this.mapId = mapId;
            this.data = data;
            this.map = map;
            this.isFlier = isFlier;
            PrepareWave();
        }

        /// <summary>Jumps straight to the next wave (testing: --wave N).</summary>
        public void SkipWave()
        {
            Wave++;
            PrepareWave();
            Enter(Phase.Banner);
        }

        /// <summary>Advances the director. alive = enemies still alive. Returns spawns to create this frame.</summary>
        public List<SpawnRequest> Update(float dt, int alive, Vector2 playerFeet)
        {
            var spawns = new List<SpawnRequest>();
            if (dt <= 0f) return spawns;
            PhaseTime += dt;

            switch (Current)
            {
                case Phase.Banner:
                    if (PhaseTime >= data.BannerTime) Enter(Phase.Fighting);
                    break;

                case Phase.Fighting:
                    fightTime += dt;
                    int room = currentWave.MaxAlive - alive;
                    foreach (var p in pending.Where(p => p.Time <= fightTime).Take(Math.Max(0, room)).ToList())
                    {
                        if (!pending.Remove(p)) continue; // has come already, with a nun
                        var spot = PickPoint(p, playerFeet);
                        spawns.Add(new SpawnRequest(p.Enemy, spot, healthMultiplier));
                        if (IsHealer?.Invoke(p.Enemy) != true) continue;
                        // never alone: the next walker of the wave comes with her, or an extra one if they have all been here
                        var friend = pending.FirstOrDefault(f => CanEscort?.Invoke(f.Enemy) == true);
                        if (friend != null) pending.Remove(friend);
                        spawns.Add(new SpawnRequest(friend?.Enemy ?? data.Escort, Beside(spot), healthMultiplier));
                    }
                    if (pending.Count == 0 && alive == 0 && spawns.Count == 0) Enter(Phase.Cleared);
                    break;

                case Phase.Cleared:
                    if (UpgradePicks && !pickDone)
                    {
                        if (PhaseTime >= 1.2f) Enter(Phase.Choosing);
                        break;
                    }
                    goto case Phase.AfterPick;

                case Phase.Choosing:
                    break; // waiting for PickDone()

                case Phase.AfterPick:
                    if (PhaseTime >= (UpgradePicks ? 1.0f : data.BreakTime))
                    {
                        bool finishedCampaign = Wave == data.Waves.Count;
                        Wave++;
                        PrepareWave();
                        Enter(finishedCampaign ? Phase.Victory : Phase.Banner);
                    }
                    break;

                case Phase.Victory:
                    if (PhaseTime >= data.BannerTime * 2f) Enter(Phase.Banner);
                    break;
            }
            return spawns;
        }

        private void Enter(Phase phase)
        {
            Current = phase;
            PhaseTime = 0f;
            if (phase == Phase.Fighting) fightTime = 0f;
        }

        private void PrepareWave()
        {
            int count = data.Waves.Count;
            float countMultiplier = 1f;
            if (Wave <= count)
            {
                currentWave = data.Waves[Wave - 1];
                healthMultiplier = 1f;
            }
            else
            {
                int extra = Wave - count;
                int repeat = Math.Clamp(data.Endless.RepeatLast, 1, count);
                currentWave = data.Waves[count - repeat + (extra - 1) % repeat];
                healthMultiplier = 1f + data.Endless.HealthPerWave * extra;
                countMultiplier = 1f + data.Endless.CountPerWave * extra;
            }

            if (mapId != null && currentWave.OnMap != null && currentWave.OnMap.TryGetValue(mapId, out var here)) currentWave = here;
            IsBossWave = currentWave.Boss;
            pickDone = false;
            pending.Clear();
            foreach (var g in currentWave.Spawns)
            {
                int n = Math.Max(1, (int)MathF.Round(g.Count * (g.Count > 1 ? countMultiplier : 1f)));
                for (int i = 0; i < n; i++)
                    pending.Add(new Pending { Enemy = g.Enemy, Time = g.Delay + i * g.Interval, At = g.At });
            }
            pending.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        /// <summary>A step to the side of that place, if there is floor and room.</summary>
        private Vector2 Beside(Vector2 feet)
        {
            int row = TileMap.ToTile(feet.Y + 1f);
            foreach (float off in new[] { 40f, -40f, 24f, -24f })
            {
                int from = TileMap.ToTile(MathF.Min(feet.X, feet.X + off) - 14f), to = TileMap.ToTile(MathF.Max(feet.X, feet.X + off) + 14f);
                bool free = true;
                for (int x = from; x <= to && free; x++)
                {
                    free = map.Get(x, row) is TileKind.Solid or TileKind.OneWay;
                    for (int up = 1; up <= 4 && free; up++) free = map.Get(x, row - up) is TileKind.Empty or TileKind.OneWay;
                }
                if (free) return feet + new Vector2(off, 0f);
            }
            return feet;
        }

        /// <summary>A place for someone who has to come back into the fight.</summary>
        public Vector2 PlaceFor(string enemy, bool wideFloor, Vector2 playerFeet) => PickPoint(new Pending { Enemy = enemy, At = wideFloor ? "ground" : null }, playerFeet);

        private Vector2 PickPoint(Pending p, Vector2 playerFeet)
        {
            if (string.IsNullOrEmpty(p.At) && IsBoss?.Invoke(p.Enemy) == true && map.Markers.Any(m => m.Id == 'E'))
            {
                var rooms = map.Markers.Where(m => m.Id == 'E').Select(m => m.Feet).ToList();
                var away = rooms.Where(pt => Vector2.Distance(pt, playerFeet) > 140f).ToList();
                return away.Count > 0 ? away[rng.Next(away.Count)] : rooms.OrderByDescending(pt => Vector2.Distance(pt, playerFeet)).First();
            }
            if (p.At == "ledge")
            {
                // On top of a random one-way ledge tile (Tomb Mites live on ledges)
                var tops = new List<Vector2>();
                for (int y = 1; y < map.Height; y++)
                for (int x = 1; x < map.Width - 1; x++)
                    if (map.Get(x, y) == TileKind.OneWay && map.Get(x, y - 1) == TileKind.Empty && map.Get(x - 1, y) == TileKind.OneWay && map.Get(x + 1, y) == TileKind.OneWay)
                        tops.Add(new Vector2(x * TileMap.TileSize + 8, y * TileMap.TileSize));
                var farTops = tops.Where(pt => Vector2.Distance(pt, playerFeet) > 120f).ToList();
                if (Close(farTops, playerFeet) is { } top) return top;
                if (farTops.Count > 0) return farTops[rng.Next(farTops.Count)];
                if (tops.Count > 0) return tops[rng.Next(tops.Count)];
            }
            if (p.At == "ground")
            {
                // On a wide floor of solid stone, where nobody can hit it from below (Shieldbearers and other big walkers)
                var floors = Reachable(map.Markers.Where(m => m.Id == 'S' && StoneRun(m.Feet) >= 8).Select(m => m.Feet).ToList(), playerFeet);
                var farFloors = floors.Where(pt => Vector2.Distance(pt, playerFeet) > 140f).ToList();
                if (farFloors.Count > 0) floors = farFloors;
                if (floors.Count > 0) return Close(floors, playerFeet, p.Enemy) ?? floors[rng.Next(floors.Count)];
            }
            char marker = p.At == "ground" ? 'S' : !string.IsNullOrEmpty(p.At) ? p.At[0] : isFlier(p.Enemy) ? 'F' : 'S';
            var points = map.Markers.Where(m => m.Id == marker).Select(m => m.Feet).ToList();
            // a map's art can put a solid ledge over a marker: fliers don't start inside it
            if (marker == 'F') points.RemoveAll(pt => map.Get(TileMap.ToTile(pt.X), TileMap.ToTile(pt.Y - 1f)) == TileKind.Solid || map.Get(TileMap.ToTile(pt.X), TileMap.ToTile(pt.Y - 20f)) == TileKind.Solid);
            if (points.Count == 0) points = map.Markers.Where(m => m.Id == 'S').Select(m => m.Feet).ToList();
            if (points.Count == 0) return new Vector2(map.PixelWidth / 2, TileMap.TileSize * 3);
            if (IsGhost?.Invoke(p.Enemy) != true) points = Reachable(points, playerFeet); // also fliers that stone stops (Spitting Skull)

            // Never spawn right on top of the player
            var far = points.Where(pt => Vector2.Distance(pt, playerFeet) > 140f).ToList();
            if (far.Count > 0) points = far;
            return Close(points, playerFeet, p.Enemy) ?? points[rng.Next(points.Count)];
        }

        /// <summary>The spots the hero can get to, from where he is or from where the map starts (all of them if that finds none).</summary>
        private List<Vector2> Reachable(List<Vector2> points, Vector2 hero)
        {
            if (HeroCanReach == null || map.Width <= 44) return points;
            var start = map.Markers.Where(m => m.Id == 'P').Select(m => m.Feet).DefaultIfEmpty(hero).First();
            var good = points.Where(p => HeroCanReach(hero, p) || HeroCanReach(start, p)).ToList();
            return good.Count > 0 ? good : points;
        }

        /// <summary>How many tiles of stone floor in a row lie under this spot, with room to walk on them.</summary>
        private int StoneRun(Vector2 feet)
        {
            int x = TileMap.ToTile(feet.X), y = TileMap.ToTile(feet.Y + 1f), n = 0;
            bool Walkable(int c) => map.Get(c, y) == TileKind.Solid && map.Get(c, y - 1) != TileKind.Solid;
            for (int c = x; Walkable(c); c--) n++;
            for (int c = x + 1; Walkable(c); c++) n++;
            return n;
        }

        /// <summary>
        /// On a map bigger than the screen: one of the few nearest places the hero can't see, so a wave comes to him
        /// instead of waiting at the other end. null on a one-screen map.
        /// </summary>
        private Vector2? Close(List<Vector2> points, Vector2 hero, string enemy = null)
        {
            if (map.Width <= 44) return null;
            float Far(Vector2 p) => MathF.Abs(p.X - hero.X) + 1.6f * MathF.Abs(p.Y - hero.Y);
            var hidden = points.Where(p => MathF.Abs(p.X - hero.X) > 330f || MathF.Abs(p.Y - hero.Y) > 230f).OrderBy(Far).ToList();
            // from the near ones it should also be able to get to him; if there are none, it wanders until he comes
            if (CanReach != null && enemy != null && !isFlier(enemy))
            {
                var open = hidden.Where(p => Far(p) < 1300f && CanReach(enemy, p, hero)).ToList();
                if (open.Count > 0) hidden = open;
            }
            hidden = hidden.Take(4).ToList();
            return hidden.Count == 0 ? null : hidden[rng.Next(hidden.Count)];
        }
    }
}
