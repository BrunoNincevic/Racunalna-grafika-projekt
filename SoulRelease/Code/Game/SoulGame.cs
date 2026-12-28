using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Audio;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using SoulRelease.Presentation;
using SoulRelease.Waves;
using SoulRelease.Upgrades;
using Stride.Core.Mathematics;
using Stride.Games;
using Stride.Graphics;
using Stride.Input;

namespace SoulRelease.Game
{
    /// <summary>
    /// Entry point of the game: loads data and art, runs the update loop and draws everything.
    /// Kept thin on purpose; real logic lives in the Player, Enemies, Combat ... folders.
    /// </summary>
    public sealed partial class SoulGame : Stride.Engine.Game
    {
        private readonly string[] args;

        private GameInput input;
        private PixelRenderer renderer;
        private SpriteLibrary library;
        private readonly Dictionary<string, Rig> rigs = new(); // painted bone rigs, loaded once
        private int rigShotFrames;
        private ArenaArt arenaArt;
        private MapFile maps;
        private int mapIndex;
        private bool inMenu;
        private float menuTime;
        private readonly Dictionary<string, ArenaArt> arts = new();
        private readonly Dictionary<string, TileMap> layouts = new();

        private TileMap map;
        private PlayerController player;
        private readonly List<EnemyActor> enemies = new();
        private bool debugDraw;
        private EnemyDataFile enemyFile;
        private WaveDirector waves;
        private ProjectileSystem projectiles;
        private readonly EnemyContext enemyContext = new();
        private Hunt hunt;
        private int startWave = 1;
        private int runFrom = 1;     // the wave this run started at: only runs from the first one count as records
        private static readonly int[] StartWaves = { 1, 5, 10, 15, 20 };
        private BossHud bossHud = new();
        private Texture soulGlow;
        private UpgradeSystem upgrades;
        private List<UpgradeData> offer;
        private int selected;
        private float offerTime;
        private float takeTime = -1f; // seconds since a boon was taken (its window flares up), -1 = still choosing
        private const float TakeTime = 0.6f;
        private BoonScreen boonScreen;
        private int kills;
        private float deathTimer;

        private SoundSystem sound;
        private SoundDirector soundDirector;

        private bool paused;
        private int pauseChoice;
        private static readonly string[] PauseItems = { "RESUME", "RESTART", "MAIN MENU", "MUSIC", "SOUND EFFECTS", "SCREEN SHAKE", "QUIT GAME" };

        private AutoPlay autoPlay;
        private MoveTest moveTest;
        private PadTest padTest;
        private int contactHits; // for the autoplay report

        public SoulGame(string[] args)
        {
            this.args = args ?? Array.Empty<string>();
            GamePadLayouts.AddLayout(new DualSenseLayout()); // PS5 pad: before the engine looks for controllers
            GraphicsDeviceManager.PreferredBackBufferWidth = 1280;
            GraphicsDeviceManager.PreferredBackBufferHeight = 720;
            GraphicsDeviceManager.PreferredColorSpace = ColorSpace.Gamma; // pixel art colours as painted
            GraphicsDeviceManager.PreferredBackBufferFormat = PixelFormat.R8G8B8A8_UNorm;
            GraphicsDeviceManager.SynchronizeWithVerticalRetrace = true;
            if (this.args.Contains("--record")) { GraphicsDeviceManager.PreferredBackBufferWidth = 640; GraphicsDeviceManager.PreferredBackBufferHeight = 360; }
            int f = Array.IndexOf(this.args, "--fps-test");
            if (f < 0) return;
            // as many frames as the computer can make, at the given size
            GraphicsDeviceManager.SynchronizeWithVerticalRetrace = false;
            IsFixedTimeStep = false;
            fpsSize = f + 1 < this.args.Length && this.args[f + 1].Split('x') is { Length: 2 } wh ? new Int2(int.Parse(wh[0]), int.Parse(wh[1])) : new Int2(1280, 720);
            GraphicsDeviceManager.PreferredBackBufferWidth = fpsSize.X;
            GraphicsDeviceManager.PreferredBackBufferHeight = fpsSize.Y;
        }

        private Int2 fpsSize;
        private readonly List<double> frameTimes = new();
        private readonly System.Diagnostics.Stopwatch frameWatch = new();

        /// <summary>--fps-test 1920x1080: no frame limit; after 14 s writes fps_test.txt and quits. Use with --autoplay --god.</summary>
        private void FpsTest(float time)
        {
            if (fpsSize.X == 0) return;
            if (time > 4f) frameTimes.Add(frameWatch.Elapsed.TotalMilliseconds); // the first seconds still load things
            frameWatch.Restart();
            if (time < 14f) return;
            frameTimes.Sort();
            var bb = GraphicsDevice.Presenter.BackBuffer;
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "fps_test.txt"),
                $"{bb.Width}x{bb.Height} on {GraphicsDevice.Adapter.Description}: {1000 / frameTimes.Average():0} fps on average, middle frame {frameTimes[frameTimes.Count / 2]:0.0} ms, slowest 1% over {frameTimes[frameTimes.Count * 99 / 100]:0.0} ms, {frameTimes.Count} frames");
            Exit();
        }

        protected override void BeginRun()
        {
            base.BeginRun();

            // Stride's default game settings switch to Linear colour space (sRGB back buffer), which
            // washes out pixel art. Force Gamma + a plain UNorm back buffer here, after the settings load.
            GraphicsDeviceManager.PreferredColorSpace = ColorSpace.Gamma;
            GraphicsDeviceManager.PreferredBackBufferFormat = PixelFormat.R8G8B8A8_UNorm;
            if (fpsSize.X > 0) { GraphicsDeviceManager.PreferredBackBufferWidth = fpsSize.X; GraphicsDeviceManager.PreferredBackBufferHeight = fpsSize.Y; }
            GraphicsDeviceManager.ApplyChanges();
            Window.Title = "Soul Release";
            Window.AllowUserResizing = true;
            WindowIcon.Set(Window);
            fullscreen = new FullscreenWindow(Window);
            IsMouseVisible = true;
            if (args.Contains("--offscreen")) Window.Position = new Int2(-6000, -6000); // tests that stay out of the way

            GameData.Init();
            input = new GameInput(Input);
            renderer = new PixelRenderer(GraphicsDevice, EffectSystem);
            lighting = new SoulLighting();
            glowFx = new GlowEffects();
            bestRuns = LoadBestRuns();
            shotTimes = ShotTimes(args);
            library = new SpriteLibrary(GraphicsDevice);
            boonScreen = new BoonScreen(GraphicsDevice);
            maps = GameData.Load<MapFile>("data/maps.json");
            sound = new SoundSystem(silent: args.Contains("--offscreen") && !args.Contains("--sound") || args.Contains("--mute"));
            // --map crypt starts straight on that map (skips the menu)
            int mi = Array.IndexOf(args, "--map");
            if (mi >= 0 && mi + 1 < args.Length) mapIndex = Math.Max(0, maps.Maps.FindIndex(m => m.Id == args[mi + 1]));
            bool testRun = new[] { "--autoplay", "--moves", "--rig-shot", "--rig-video", "--wave", "--map", "--check-upgrades", "--grab-window", "--foes" }.Any(args.Contains) || HasTest;
            inMenu = !testRun;

            if (args.Contains("--autoplay")) autoPlay = new AutoPlay(this);
            if (args.Contains("--pad-test")) padTest = new PadTest(this);
            int wi = Array.IndexOf(args, "--wave");
            if (wi >= 0 && wi + 1 < args.Length && int.TryParse(args[wi + 1], out int sw)) startWave = Math.Max(1, sw);
            FindHeroes(testRun);
            RememberTest();
            StartRun();
            if (args.Contains("--moves")) moveTest = new MoveTest(this);

            if (args.Contains("--check-upgrades"))
            {
                var before = $"hp {player.Data.MaxHealth} speed {player.Data.RunSpeed} light {player.Data.Attacks["light"].Damage} soulCd {player.Data.Soul.Cooldown} lure {player.Data.Soul.LureTime}";
                var bad = upgrades.CheckAll(player);
                var after = $"hp {player.Data.MaxHealth} speed {player.Data.RunSpeed} light {player.Data.Attacks["light"].Damage} soulCd {player.Data.Soul.Cooldown} lure {player.Data.Soul.LureTime}";
                System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "upgrade_check.txt"),
                    $"before: {before}\nafter:  {after}\nunknown: {(bad.Count == 0 ? "none" : string.Join(", ", bad))}");
                Exit();
            }
        }

        private FullscreenWindow fullscreen;
        private float fullscreenTest;
        private readonly System.Text.StringBuilder fullscreenLog = new();

        /// <summary>--fullscreen-test: fullscreen and back, then the same from a maximized window; writes fullscreen_test.txt (window sizes) and quits.</summary>
        private void FullscreenTest(float dt)
        {
            if (!args.Contains("--fullscreen-test")) return;
            float was = fullscreenTest; fullscreenTest += MathF.Min(dt, 0.1f);
            for (int i = 1; i <= 6; i++)
            {
                if (was < i && fullscreenTest >= i)
                {
                    if (i is 3 or 6) fullscreen.Maximize(i == 3); else fullscreen.Toggle();
                }
                if (was < i + 0.7f && fullscreenTest >= i + 0.7f)
                {
                    var bb = GraphicsDevice.Presenter.BackBuffer;
                    fullscreenLog.AppendLine($"{new[] { "", "fullscreen", "window again", "maximized", "fullscreen from maximized", "maximized again", "window again" }[i]}: back buffer {bb.Width}x{bb.Height}, window {Window.ClientBounds}, fullscreen {fullscreen.On}");
                    renderer.SaveTexture(bb, System.IO.Path.Combine(AppContext.BaseDirectory, $"fullscreen_{i}.png"));
                }
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "fullscreen_test.txt"), fullscreenLog.ToString());
            if (fullscreenTest > 7f) Exit();
        }

        /// <summary>(Re)builds the arena, player and enemies from the data files.</summary>
        private void StartRun()
        {
            if (runMap != null) SubmitRun(); // the run being left
            runFrom = startWave;
            runCounts = !InTest || args.Contains("--best-file");
            foesPlaced = false;
            bossHud = new BossHud();
            GameEvents.Clear();
            FeelData.Reload(); // feel.json is read again every run, so a restart picks up edits
            ScreenShake.Enabled = ShakeOn;
            var mapData = maps.Maps[mapIndex];
            runMap = mapData.Id;
            bestBefore = bestRuns.For(runMap);
            runTime = 0f;
            map = WorldArtData.LoadMap(mapData);
            arenaArt = ArtFor(mapData);
            arenaArt.World?.Restore();
            ForgetSeraph();

            var playerData = GameData.LoadWithSkin<PlayerData>("data/player.json", heroes[heroIndex].Skin);
            var spawn = map.FindMarker('P', new Vector2(map.PixelWidth / 2, map.PixelHeight - 32));
            player = new PlayerController(playerData, library.LoadSet(playerData.Sprites), spawn,
                playerData.Soul?.Sprites != null ? library.LoadSet(playerData.Soul.Sprites) : null,
                soulGlow ??= library.CreateGlow(192, new Color(255, 196, 96)));
            if (!string.IsNullOrEmpty(playerData.Rig))
            {
                if (!rigs.TryGetValue(playerData.Rig, out var rig))
                    rigs[playerData.Rig] = rig = new Rig(GameData.Load<RigFile>($"data/rigs/{playerData.Rig}.json"), GraphicsDevice);
                player.Rig = new RigPlayer(rig);
            }

            if (player.Soul != null) player.Soul.Room = new Vector2(map.PixelWidth, map.PixelHeight);
            // --at 94,50: start on this tile instead (testing)
            int ai = Array.IndexOf(args, "--at");
            if (flagsOn && ai >= 0 && ai + 1 < args.Length && args[ai + 1].Split(',') is { Length: 2 } place)
                player.Body.Feet = new Vector2(int.Parse(place[0]) * TileMap.TileSize + 8f, int.Parse(place[1]) * TileMap.TileSize);
            acid = map.HasAcid ? new AcidPools(map, arenaArt.World?.Acid) : null;
            camera.Start(map, player);

            enemies.Clear();
            enemyFile = GameData.Load<EnemyDataFile>("data/enemies.json");
            effects.Clear();
            foreach (var (name, art) in enemyFile.Effects) effects[name] = library.LoadSet(art);
            enemyContext.Summoned.Clear();
            foreach (var (id, feet) in map.Markers)
            {
                var data = enemyFile.Enemies.FirstOrDefault(e => e.Marker == id.ToString());
                if (data != null) SpawnEnemy(data, feet);
            }
            projectiles = new ProjectileSystem(GameData.Load<ProjectileDataFile>("data/projectiles.json"), library);
            projectiles.Tremors.Arena = arenaArt.World != null && SeraphRoom.OnMap.TryGetValue(runMap, out var bossRoom) ? bossRoom.Box : null;
            var waveFile = GameData.Load<WaveFileData>("data/waves.json");
            hunt = new Hunt(waveFile.Hunt);
            waves = new WaveDirector(waveFile, map,
                id => enemyFile.Enemies.FirstOrDefault(e => e.Id == id)?.Flying ?? false, mapData.Id);
            waves.CanReach = CanWalkTo;
            waves.IsBoss = id => enemyFile.Enemies.FirstOrDefault(e => e.Id == id)?.Boss ?? false;
            waves.IsHealer = id => enemyFile.Enemies.FirstOrDefault(e => e.Id == id)?.Heal != null;
            waves.CanEscort = id => enemyFile.Enemies.FirstOrDefault(e => e.Id == id) is { Boss: false, Flying: false, Heal: null } e && e.Brain != "wallcrawler";
            waves.IsGhost = id => enemyFile.Enemies.FirstOrDefault(e => e.Id == id)?.ThroughStone ?? false;
            waves.HeroCanReach = (from, to) =>
            {
                var nav = enemyContext.NavFor(player.Data.JumpVelocity, player.Data.Gravity, player.Data.RunSpeed, player.Body.Height, player.Body.Width, hero: true);
                NavGraph.Segment a = nav.SegmentAt(from, false), b = nav.SegmentAt(to, false);
                return a != null && (a == b || nav.NextMove(a, b) != null);
            };
            stranded.Clear();
            var entrance = map.FindMarker('P', player.Body.Feet);
            enemyContext.OnScreen = at => at.X > camera.View.X + 8f && at.X < camera.View.X + PixelRenderer.Width - 8f && at.Y > camera.View.Y + 8f && at.Y < camera.View.Y + PixelRenderer.Height - 8f;
            enemyContext.HeroCanGo = map.Width <= 44 ? null : feet => HeroCanGo(entrance, feet, false, 0f);
            for (int w = 1; w < startWave; w++) waves.SkipWave();
            if (arenaArt.World != null && SeraphRoom.OnMap.TryGetValue(runMap, out var keeps) && keeps.Keeps)
            {
                // the great hall as the bosses of the waves before left it
                hall = new HallRuins(keeps, map, arenaArt.World, library);
                hall.Settle(gormaul: startWave > 5, seraph: startWave > 10);
                if (startWave > 10) player.DoubleJump = true;
            }
            upgrades = new UpgradeSystem(GameData.Load<UpgradeFileData>("data/upgrades.json"));
            waves.UpgradePicks = true;
            // a later start from the menu may come with boons; test runs (--wave, --moves) keep the plain hero
            if (!Flag("--wave") && !args.Contains("--moves"))
                foreach (var id in upgrades.StartBoons(startWave)) if (upgrades.Find(id) is { } gift) upgrades.Apply(gift, player);
            // --boon reaping_step,second_wind: start every run with these boons (testing)
            int bi = Array.IndexOf(args, "--boon");
            if (flagsOn && bi >= 0 && bi + 1 < args.Length)
                foreach (var id in args[bi + 1].Split(',')) if (upgrades.Find(id) is { } boon) upgrades.Apply(boon, player);
            offer = null;
            takeTime = -1f;
            GameClock.Paused = false;
            soundDirector = new SoundDirector(sound, player, waves, mapData.Id);
            enemyContext.Map = map;
            enemyContext.Player = player;
            enemyContext.Projectiles = projectiles;
            enemyContext.Soul = player.Soul;
            enemyContext.Enemies = enemies;
            GameEvents.SoulReleased += () =>
            {
                foreach (var e in enemies) e.Lure(player.Soul.Data);
                ScreenShake.Event("soulRelease");
            };
            kills = 0;
            deathTimer = 0f;
            submittedWave = waves.Wave;
            worldFx.Start(player, playerData.Wings != null ? library.LoadSet(playerData.Wings) : null);
            if (Flag("--double-jump")) player.DoubleJump = true; // testing: as if he had earned it
            ScreenShake.Reset();
            particles.Clear();
            runDustTimer = 0f;

            GameEvents.EnemyDied += _ => kills++;
            GameEvents.PlayerHurt += _ => ScreenShake.Event("playerHurt");
            GameEvents.PlayerDied += () => ScreenShake.Event("playerDied");
            GameEvents.PlayerDied += SubmitRun;
            HookFeelEvents();
        }

        // ------------------------------------------------------------------ game feel (numbers in feel.json)

        private readonly FeelParticles particles = new();
        private float runDustTimer;

        /// <summary>Sparks, dust and shake for hits, kills, jumps, landings and dashes.</summary>
        private void HookFeelEvents()
        {
            var fx = FeelData.Current.Particles;
            GameEvents.Hit += hit =>
            {
                if (hit.Target is EnemyActor enemy)
                {
                    // sparks fly the way the blow travels: up slash up, pogo down, otherwise away from the hero
                    float dir = hit.AttackId switch
                    {
                        "up" => -MathF.PI / 2,
                        "downAir" => MathF.PI / 2,
                        _ => enemy.Body.Feet.X >= player.Body.Feet.X ? 0f : MathF.PI,
                    };
                    particles.Burst(fx.Slash, hit.Point, dir);
                    particles.Burst(fx.SlashStreak, hit.Point, dir + MathF.PI / 2);
                    if (enemy.Alive)
                        ScreenShake.Event(hit.Damage >= FeelData.Current.ScreenShake.HeavyDamage ? "heavyHit" : "hit");
                }
                else if (hit.Target == player) particles.Burst(fx.Hurt, hit.Point, -MathF.PI / 2);
            };
            GameEvents.Blocked += hit =>
            {
                particles.Burst(fx.Block, hit.Point, hit.Point.X >= player.Body.Feet.X ? MathF.PI : 0f);
                ScreenShake.Event("hit");
            };
            GameEvents.EnemyDied += e =>
            {
                if (e is EnemyActor enemy) particles.Burst(fx.Kill, enemy.Hurtbox.Center, -MathF.PI / 2);
                ScreenShake.Event("kill");
            };
            GameEvents.PlayerJumped += () => particles.Burst(fx.JumpDust, player.Body.Feet, -MathF.PI / 2);
            GameEvents.PlayerLanded += () =>
            {
                bool hard = player.LastFallHeight >= player.Data.HardLandingHeight;
                var kind = hard ? fx.HardLandDust : fx.LandDust;
                if (kind == null) return;
                // two puffs rolling out to the sides along the floor
                particles.Burst(kind, player.Body.Feet, 0f, (kind.Count + 1) / 2);
                particles.Burst(kind, player.Body.Feet, MathF.PI, kind.Count / 2);
                if (hard) ScreenShake.Event("hardLanding");
            };
            GameEvents.PlayerDashed += () =>
            {
                if (player.Body.Grounded) particles.Burst(fx.DashDust, player.Body.Feet, player.Facing > 0 ? MathF.PI : 0f);
            };
        }

        /// <summary>Dust kicked up behind the hero's feet while he runs.</summary>
        private void RunDust(float dt)
        {
            var kind = FeelData.Current.Particles.RunDust;
            if (kind == null || dt <= 0f) return;
            bool running = player.Alive && player.Body.Grounded && player.Current == PlayerController.State.Normal
                           && MathF.Abs(player.Body.Velocity.X) >= kind.MinSpeed;
            if (!running) { runDustTimer = 0f; return; }
            runDustTimer -= dt;
            if (runDustTimer > 0f) return;
            runDustTimer = kind.Every;
            float back = player.Body.Velocity.X > 0 ? MathF.PI : 0f;
            particles.Burst(kind, player.Body.Feet + new Vector2(player.Body.Velocity.X > 0 ? -4f : 4f, 0f), back - MathF.Sign(MathF.Cos(back)) * 0.5f);
        }

        /// <summary>Screen shake on or off: the pause screen switch wins, else feel.json.</summary>
        private bool ShakeOn => sound.User.ScreenShake ?? FeelData.Current.ScreenShake.Enabled;

        /// <summary>
        /// Touching a living enemy: some hurt (contactDamage), the rest only stand in his way. Their real
        /// attacks (enemies.json "attack") can hurt more. The hero's dash and post-hit blink keep him safe.
        /// </summary>
        private void ContactDamage()
        {
            var heroBox = player.Hurtbox;
            foreach (var e in enemies) if (e.Solid) player.KeepOut(e.Body.Box, map, GameClock.Delta);
            foreach (var e in enemies)
            {
                if (!e.CanBeHit || e.Data.ContactDamage <= 0 || !e.Touches) continue;
                var box = e.Hurtbox;
                // a little forgiving from above and below; sideways he is stopped right at it, so that is a touch already
                var touch = new Aabb(box.X - 1f, box.Y + 2f, box.W + 2f, MathF.Max(1f, box.H - 4f));
                if (!touch.Intersects(heroBox)) continue;

                float away = MathF.Sign(heroBox.Center.X - box.Center.X);
                if (away == 0f) away = -player.Facing;
                if (!player.CanBeHit) continue;
                var hit = new HitInfo(e, player, "contact", e.Data.ContactDamage, (heroBox.Center + box.Center) * 0.5f);
                player.TakeHit(hit, new Vector2(away * e.Data.ContactKnockback, -e.Data.ContactKnockback * 0.35f));
                GameEvents.RaiseHit(hit);
                contactHits++;
                return; // one hit per frame; the blink protects him from the rest
            }
        }

        private readonly Dictionary<EnemyActor, float> stranded = new(); // seconds it has been where the hero can't go

        private bool HeroCanGo(Vector2 from, Vector2 feet, bool grounded, float halfWidth)
        {
            var nav = enemyContext.NavFor(player.Data.JumpVelocity, player.Data.Gravity, player.Data.RunSpeed, player.Body.Height, player.Body.Width, hero: true);
            NavGraph.Segment a = nav.SegmentAt(from, false), b = nav.SegmentAt(feet, grounded, halfWidth);
            return a == null || b == null || a == b || nav.NextMove(a, b) != null;
        }

        /// <summary>Is it in a place the hero can't get to, neither from here nor from the start? (Ghosts come through the stone, bosses have their rooms.)</summary>
        private bool Stranded(EnemyActor e)
        {
            if (map.Width <= 44 || !e.Alive || e.Data.ThroughStone || e.Data.Boss || !e.Body.Grounded && !e.Body.Flying) return false;
            float half = e.Body.Width * 0.5f;
            return !HeroCanGo(map.FindMarker('P', player.Body.Feet), e.Body.Feet, e.Body.Grounded, half) && !HeroCanGo(player.Body.Feet, e.Body.Feet, e.Body.Grounded, half);
        }

        /// <summary>A wave can only end when everyone is dead: whoever is stuck out of his reach and sight for 4 s comes back somewhere else.</summary>
        private void BringBackStranded(float dt)
        {
            if (dt <= 0f || map.Width <= 44 || (strandedCheck += dt) < 0.5f) return; // twice a second is enough
            dt = strandedCheck;
            strandedCheck = 0f;
            foreach (var e in enemies)
            {
                if (!Stranded(e) || !map.StoneBetween(e.Body.Box.Center, player.Body.Box.Center)) { stranded.Remove(e); continue; }
                float t = stranded[e] = stranded.GetValueOrDefault(e) + dt;
                if (t < 4f) continue;
                stranded.Remove(e);
                broughtBack++;
                e.Relocate(waves.PlaceFor(e.Data.Id, e.Data.Shield != null || e.Data.Ravager != null, player.Body.Feet));
            }
        }
        private int broughtBack;
        private float strandedCheck;

        /// <summary>Is there a way for this enemy from these feet to those (for picking spawn places)?</summary>
        private bool CanWalkTo(string id, Vector2 from, Vector2 to)
        {
            var d = enemyFile.Enemies.FirstOrDefault(e => e.Id == id);
            if (d == null || d.Flying || d.Seraph != null) return true;
            var nav = enemyContext.NavFor(d.NavJump, d.Gravity, d.LeapSpeed > 0f ? d.LeapSpeed : d.MoveSpeed * 1.7f, d.Body.H, d.Body.W);
            var start = nav.SegmentAt(from, true);
            var goal = nav.SegmentAt(to, false);
            return goal == null || start == goal || nav.NextMove(start, goal) != null;
        }

        private void SpawnEnemy(EnemyData data, Vector2 feet, float healthMultiplier = 1f)
        {
            var enemy = new EnemyActor(data, library.LoadSet(data.Sprites), feet, healthMultiplier);
            if (player?.Soul != null && player.Soul.IsLuring) enemy.Lure(player.Soul.Data, player.Soul.LureLeft); // newcomers smell it too
            if (data.Seraph != null)
            {
                if (arenaArt.World == null || !SeraphRoom.OnMap.TryGetValue(runMap, out var room)) return; // no statue of her here
                seraph = new SeraphFight(enemy, room, map, arenaArt.World, player, library, hall, enemies);
            }
            else if (data.Boss && hall != null)
            {
                data.CanJump = true; data.JumpVelocity = 420f; // the hall's floor is sunken: he has to get out of it again
                data.AttackAbove = 105f;                          // and to the low ledges from below
                if (data.Attack.Hitbox is { } box && box.H < 112f) { box.Y -= 112f - box.H; box.H = 112f; }
                if (!hall.Ruined(0)) gormaul = new GormaulFight(enemy, hall, player, enemies); // the first time he comes through the door
            }
            enemy.Effects = effects;
            enemies.Add(enemy);
        }

        private readonly Dictionary<string, SpriteSet> effects = new(); // enemies.json "effects"

        /// <summary>Those a Bone Priest called up this frame climb out of the ground.</summary>
        private void SpawnSummoned()
        {
            foreach (var (id, feet, master) in enemyContext.Summoned)
            {
                var data = enemyFile.Enemies.FirstOrDefault(e => e.Id == id);
                if (data == null) continue;
                SpawnEnemy(data, feet);
                enemies[^1].RiseFromGrave(master, data.Rise != null && effects.TryGetValue(data.Rise, out var art) ? art : null, player.Body.Feet.X < feet.X ? -1 : 1);
            }
            enemyContext.Summoned.Clear();
        }

        private AcidPools acid; // null on a map without any

        private SeraphFight seraph; // the boss of the abbey and the castle, while she is part of this run
        private GormaulFight gormaul; // how the first boss comes into the castle's great hall
        private HallRuins hall; // what they do to it for good; null on other maps

        protected override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            if (args.Contains("--rig-video") || args.Contains("--rig-shot")) return; // pictures of the rig only
            padTest?.Step((float)gameTime.Elapsed.TotalSeconds);
            StepAgainTest((float)gameTime.Elapsed.TotalSeconds);
            input.Update();
            sound.Update((float)gameTime.Elapsed.TotalSeconds, quiet: paused || offer != null);
            autoPlay?.Apply(input, Recording ? recordFrame / 60f : (float)gameTime.Total.TotalSeconds);
            moveTest?.Apply(input, FrameDelta((float)gameTime.Elapsed.TotalSeconds));

            if (input.FullscreenTogglePressed) fullscreen.Toggle();
            FullscreenTest((float)gameTime.Elapsed.TotalSeconds);
            if (inMenu) { UpdateMenu((float)gameTime.Elapsed.TotalSeconds); return; }
            if (input.QuitPressed)
            {
                // Esc quits a test run, and goes back to the map menu once dead. In a fight it pauses (UpdatePause),
                // so one key never throws a run away
                if (autoPlay != null || moveTest != null) { Exit(); return; }
                if (!player.Alive) { ToMapMenu(); return; }
            }
            if (input.RenderStepPressed) renderer.ShowStep = (PixelRenderer.Step)(((int)renderer.ShowStep + 1) % PixelRenderer.StepNames.Length);
            if (UpdatePause()) return;
            if (!player.Alive && deathTimer > 1.4f)
            {
                // Dead: confirm rises again, back goes to the map menu (the keyboard uses R and Esc)
                if (input.PadConfirmPressed) { StartRun(); return; }
                if (input.PadBackPressed) { ToMapMenu(); return; }
            }
            if (input.DebugTogglePressed) debugDraw = !debugDraw;
            if (input.RestartPressed && !player.Alive) StartRun(); // only once dead: R sits next to E (soul). In a fight: pause > RESTART

            UpdateUpgradeChoice((float)gameTime.Elapsed.TotalSeconds);
            if (!inMenu && args.Contains("--boon-test") && offer == null && gameTime.Total.TotalSeconds > 1) { offer = upgrades.RollOffer(); GameClock.Paused = true; }
            GameClock.Tick(FrameDelta((float)gameTime.Elapsed.TotalSeconds));
            float dt = GameClock.Delta;

            ScreenShake.Update(GameClock.RawDelta);
            if (Flag("--god")) player.Heal(99); // testing only

            player.Update(input, map, enemies.Cast<IHittable>(), dt);
            camera.Update(player, dt);
            soundDirector.Ear = camera.View.X + PixelRenderer.Width / 2f;
            arenaArt.Update(player.Body.Box.Center, GameClock.RawDelta); // real time: hitstop must not make it stutter
            foreach (var e in enemies) e.Update(enemyContext, dt);
            SpawnSummoned();
            hunt.Update(enemies, map, waves.Wave, dt);
            EnemyActor.HealNearby(enemies, dt);
            bossHud.Update(enemies, dt);
            if (seraph != null)
            {
                seraph.Update(dt);
                camera.Room = seraph.CameraRoom;
                soundDirector.BossMusic = seraph.Music;
                lighting.Blackout = seraph.Dark * seraph.Dark * (3f - 2f * seraph.Dark);
            }
            if (gormaul != null)
            {
                gormaul.Update(dt);
                if (seraph == null) { camera.Room = gormaul.CameraRoom; soundDirector.BossMusic = gormaul.Music; }
            }
            hall?.Update(dt);
            acid?.Update(dt);
            glowFx.Update(player, dt);
            worldFx.Update(player, enemies, map, dt);
            if (player.Alive) runTime += dt;
            if (waves.Wave != submittedWave) SubmitRun();
            projectiles.Soul = player.Soul is { IsLuring: true } orb ? orb.Position : null;
            projectiles.Update(map, player, player.Body.Box.Center, dt);
            EnemyActor.Separate(enemies, map, dt);
            BringBackStranded(dt);
            enemies.RemoveAll(e => e.Remove);
            ContactDamage();
            RunDust(dt);
            particles.Update(dt);

            if (player.Alive && moveTest == null && !args.Contains("--tour") && !args.Contains("--duel") && !PlaceFoes())
            {
                foreach (var s in waves.Update(dt, enemies.Count(e => e.Alive || e.Data.Seraph != null), player.Body.Feet))
                {
                    var data = enemyFile.Enemies.FirstOrDefault(e => e.Id == s.EnemyId);
                    if (data != null) SpawnEnemy(data, s.Feet, s.HealthMultiplier);
                }
            }
            else deathTimer += dt;
            soundDirector.Update(dt, enemies);
        }

        protected override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);

            renderer.BeginCanvas(GraphicsContext, GraphicsDevice.Presenter.BackBuffer, new Color(14, 12, 24));
            if (args.Contains("--rig-shot") && player.Rig != null) { DrawRigShot(); return; }
            if (args.Contains("--rig-video") && player.Rig != null) { DrawRigVideo(); return; }
            renderer.View = inMenu ? ArtFor(maps.Maps[mapIndex]).MenuView : camera.View;
            if (MapShotView() is { } spot) renderer.View = spot;
            renderer.FogFloor = inMenu ? 336f : map.FogFloor;
            lighting.Update(renderer, inMenu ? null : player, GameClock.RawDelta, inMenu ? ArtFor(maps.Maps[mapIndex]) : arenaArt);
            renderer.Zoom = inMenu || paused || mapShot >= 0 ? 1f : gormaul?.Zoom ?? 1f;
            renderer.ZoomAt = player == null ? Vector2.Zero : player.Body.Box.Center - new Vector2(0f, 8f);
            if (!inMenu) { seraph?.ApplyWave(renderer); gormaul?.ApplyWave(renderer); acid?.CollectLights(renderer); }
            if (inMenu)
            {
                renderer.ShowStep = PixelRenderer.Step.Finished;
                DrawMenu();
                renderer.EndCanvas();
                renderer.Present(GraphicsDevice.Presenter.BackBuffer, null);
                if (args.Contains("--menu-shot") && menuTime > 1f) { renderer.SaveTexture(GraphicsDevice.Presenter.BackBuffer, System.IO.Path.Combine(AppContext.BaseDirectory, $"menu_{mapIndex}.png")); }
                return;
            }
            arenaArt.Draw(renderer, map);
            worldFx.DrawFloor(renderer);
            hall?.DrawBack(renderer);
            seraph?.DrawBack(renderer);
            foreach (var e in enemies) e.Draw(renderer);
            if (player.Rig != null)
            {
                // the painted hero is drawn smooth at window resolution, between the enemies and what comes after
                renderer.FlushCanvas();
                renderer.BeginPainted();
                player.DrawRig(renderer);
                renderer.EndPainted();
            }
            else player.Draw(renderer);
            particles.Draw(renderer);
            projectiles.Draw(renderer);
            player.Soul?.Draw(renderer);
            acid?.Draw(renderer); // over the fighters: whoever falls in sinks into it
            worldFx.DrawWorld(renderer);
            hall?.DrawFront(renderer);
            seraph?.DrawFront(renderer);
            arenaArt.DrawFront(renderer);
            renderer.BeginGlow(); // eyes and sparks: they shine by themselves in the dark
            glowFx.Draw(renderer, enemies, lighting);
            worldFx.DrawGlow(renderer);
            acid?.DrawGlow(renderer);
            seraph?.DrawGlow(renderer);
            if (debugDraw) DrawDebug();
            renderer.BeginHud(); // from here on nothing is darkened by the soul's light
            if (mapShot < 0) { DrawFarEnemies(); DrawHud(gameTime); }
            DrawPause();
            DrawStepName();
            renderer.EndCanvas();

            renderer.Present(GraphicsDevice.Presenter.BackBuffer, null); // no depth buffer: it would hide the 2D quad
            autoPlay?.AfterPresent(Recording ? recordFrame / 60f : (float)gameTime.Total.TotalSeconds);
            RecordAfterPresent();
            SaveMapShot();
            moveTest?.AfterDraw();
            BoonTest((float)gameTime.Elapsed.TotalSeconds);

            SaveShots((float)gameTime.Total.TotalSeconds);
            FpsTest((float)gameTime.Total.TotalSeconds);

            if (args.Contains("--grab-window") && gameTime.Total.TotalSeconds > 2 && !grabbed)
            {
                grabbed = true;
                System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "window_grab.txt"), $"{GraphicsDevice.Presenter.BackBuffer.ViewFormat} {GraphicsDevice.ColorSpace} {GraphicsDevice.Presenter.Description.BackBufferFormat}");
                using var s = System.IO.File.Create(System.IO.Path.Combine(AppContext.BaseDirectory, "window_grab.png"));
                GraphicsDevice.Presenter.BackBuffer.Save(GraphicsContext.CommandList, s, ImageFileType.Png);
                Exit();
            }
        }
        private bool grabbed;

        /// <summary>F2: names the step of making the picture that is being shown.</summary>
        private void DrawStepName()
        {
            string name = PixelRenderer.StepNames[(int)renderer.ShowStep];
            if (name == "") return;
            int w = PixelRenderer.TextWidth(name, 2);
            float x = (PixelRenderer.Width - w) / 2;
            renderer.FillRect(0, 338, PixelRenderer.Width, 22, new Color(8, 7, 12, 255)); // over the line of keys
            renderer.Text(name, x, 344, new Color(236, 214, 160), 2);
        }

        private readonly GameCamera camera = new();

        /// <summary>The last few enemies of a wave, when none is on screen: a small red mark at the edge of the screen shows the way.</summary>
        private void DrawFarEnemies()
        {
            if (offer != null || paused || !player.Alive) return;
            var alive = enemies.Where(e => e.Alive).ToList();
            if (seraph is { Sleeping: false } && seraph.Boss.Alive) return;
            // a boss always shows where he is, on a big map he may rise far away
            if (waves.RemainingToSpawn > 0 || alive.Count > 3) alive = alive.Where(e => e.Data.Boss && e.Data.Seraph == null).ToList();
            foreach (var e in alive)
            {
                var box = e.Hurtbox;
                if (renderer.Sees(box.X, box.Y, box.W, box.H)) continue;
                var to = box.Center - camera.View;
                float x = Math.Clamp(to.X, 14f, PixelRenderer.Width - 14f), y = Math.Clamp(to.Y, 46f, PixelRenderer.Height - (bossHud.Any ? 56f : 22f)); // above a boss bar
                float pulse = 0.65f + 0.35f * MathF.Sin(GameClock.Time * 5f);
                var c = new Color((byte)(200 * pulse), (byte)(50 * pulse), (byte)(46 * pulse), (byte)255);
                float dx = to.X - x, dy = to.Y - y;
                for (int i = 0; i < 5; i++) // a small arrowhead pointing off screen
                    if (MathF.Abs(dx) >= MathF.Abs(dy)) renderer.FillRect(x + MathF.Sign(dx) * i, y - (4 - i), 1, (4 - i) * 2 + 1, c);
                    else renderer.FillRect(x - (4 - i), y + MathF.Sign(dy) * i, (4 - i) * 2 + 1, 1, c);
            }
        }

        private SoulLighting lighting;
        private GlowEffects glowFx;
        private readonly WorldEffects worldFx = new();

        // ------------------------------------------------------------------ best results

        private BestRuns bestRuns;
        private RunResult bestBefore; // the record when this run began
        private string runMap;
        private float runTime;
        private int submittedWave;

        private RunResult ThisRun => new() { Wave = waves.Wave, Slain = kills, Seconds = runTime };

        /// <summary>Runs helped by test flags don't touch the saved records, unless --best-file names another file.</summary>
        private BestRuns LoadBestRuns()
        {
            int i = Array.IndexOf(args, "--best-file");
            if (i >= 0 && i + 1 < args.Length) return new BestRuns(args[i + 1]);
            bool helped = new[] { "--god", "--wave", "--boon", "--boon-test", "--autoplay", "--moves", "--pad-test", "--check-upgrades", "--foes" }.Any(args.Contains);
            return new BestRuns(BestRuns.DefaultPath, saves: !helped || HasTest); // a test somebody plays himself doesn't count either (runCounts), but a fight he begins on the menu does
        }

        /// <summary>On death, on leaving a run, and at each new wave (so closing the window loses little).</summary>
        private void SubmitRun()
        {
            if (runMap != null && runFrom == 1 && runCounts) bestRuns.Submit(runMap, ThisRun);
            submittedWave = waves.Wave;
        }
        private float[] shotTimes;
        private float lastShotTime;

        /// <summary>--shots 2,3.5,6: seconds after start at which to save what the window shows (shot_2.0.png ...).</summary>
        private static float[] ShotTimes(string[] args)
        {
            int i = Array.IndexOf(args, "--shots");
            if (i < 0 || i + 1 >= args.Length) return null;
            return args[i + 1].Split(',').Select(t => float.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }

        private void SaveShots(float time)
        {
            if (shotTimes == null) return;
            foreach (var at in shotTimes)
                if (lastShotTime < at && time >= at)
                    renderer.SaveTexture(GraphicsDevice.Presenter.BackBuffer, System.IO.Path.Combine(AppContext.BaseDirectory, $"shot_{at.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}.png"));
            lastShotTime = time;
        }

        private int mapShot = -1;

        /// <summary>--map-shot: photographs the whole map, screen by screen, into map_[column]_[row].png, then quits.</summary>
        private Vector2? MapShotView()
        {
            if (inMenu || !args.Contains("--map-shot")) return null;
            mapShot++;
            int columns = (int)MathF.Ceiling(map.PixelWidth / PixelRenderer.Width);
            return new Vector2(mapShot % columns * PixelRenderer.Width, mapShot / columns * PixelRenderer.Height);
        }

        private void SaveMapShot()
        {
            if (mapShot < 0) return;
            if (mapShot == 0)
            {
                // and the tiles as the game sees them: # stone, = one-way ledge
                var dump = new System.Text.StringBuilder();
                for (int y = 0; y < map.Height; y++) { for (int x = 0; x < map.Width; x++) dump.Append(map.Get(x, y) switch { TileKind.Solid => '#', TileKind.OneWay => '=', TileKind.Acid => '~', _ => '.' }); dump.AppendLine(); }
                System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "map_tiles.txt"), dump.ToString());
            }
            int columns = (int)MathF.Ceiling(map.PixelWidth / PixelRenderer.Width), rows = (int)MathF.Ceiling(map.PixelHeight / PixelRenderer.Height);
            renderer.SaveTexture(GraphicsDevice.Presenter.BackBuffer, System.IO.Path.Combine(AppContext.BaseDirectory, $"map_{mapShot % columns}_{mapShot / columns}.png"));
            if (mapShot == columns * rows - 1) Exit();
        }

        private float boonTest;
        private int boonPage;

        /// <summary>--boon-test: shows all boons three at a time, steps through them, takes the last, saves boon_<n>_<moment>.png.</summary>
        private void BoonTest(float dt)
        {
            if (!args.Contains("--boon-test") || offer == null) return;
            float was = boonTest; boonTest += dt;
            bool At(float a) => was < a && boonTest >= a;
            void Shot(string name) => renderer.SaveCanvas(System.IO.Path.Combine(AppContext.BaseDirectory, $"boon_{boonPage}_{name}.png"));
            if (boonTest < 0.02f || was == 0f)
            {
                var all = GameData.Load<UpgradeFileData>("data/upgrades.json").Upgrades;
                if (boonPage * 3 >= all.Count) { Exit(); return; }
                offer = Enumerable.Range(0, 3).Select(i => all[(boonPage * 3 + i) % all.Count]).ToList();
                selected = 0; offerTime = 0f; takeTime = -1f; boonScreen.Open();
            }
            if (At(0.16f)) Shot("open");
            if (At(0.8f)) Shot("a");
            if (At(0.85f)) selected = 1; if (At(0.9f)) Shot("between"); if (At(1.4f)) Shot("b");
            if (At(1.45f)) selected = 2; if (At(2f)) Shot("c");
            if (At(2.05f)) takeTime = 0f; if (At(2.3f)) Shot("take");
            if (At(2.5f)) { boonPage++; boonTest = 0f; }
        }

        // ------------------------------------------------------------------ map menu

        private ArenaArt ArtFor(MapData data)
        {
            if (!arts.TryGetValue(data.Id, out var art)) arts[data.Id] = art = new ArenaArt(GraphicsDevice, data, library);
            return art;
        }

        private TileMap LayoutFor(MapData data)
        {
            if (!layouts.TryGetValue(data.Id, out var m)) layouts[data.Id] = m = WorldArtData.LoadMap(data);
            return m;
        }

        /// <summary>Whatever she did to the light, the music and the room ends with the run.</summary>
        private void ForgetSeraph()
        {
            seraph = null; gormaul = null; hall = null;
            lighting.Blackout = 0f;
            if (soundDirector != null) soundDirector.BossMusic = null;
            arenaArt?.World?.Restore();
        }

        private void ToMapMenu()
        {
            SubmitRun();
            ForgetSeraph();
            LeaveTest();
            paused = false; inMenu = true; menuTime = 0f; menuChoice = 0; GameClock.Paused = false;
        }

        /// <summary>Pause screen (Options on the pad, P on the keyboard). True while it is open.</summary>
        /// <summary>Screen shake on or off (A/D in the menus): saved in settings.json.</summary>
        private void ToggleShake()
        {
            sound.User.ScreenShake = !ShakeOn;
            ScreenShake.Enabled = ShakeOn;
            sound.SaveUser();
            sound.Play("ui_move");
        }

        private bool UpdatePause()
        {
            if (!paused)
            {
                // Also pause when the controller being played with disconnects
                bool lost = input.Pad.JustLost && autoPlay == null && moveTest == null;
                if (!player.Alive || !(input.PausePressed || input.QuitPressed || lost)) return false;
                paused = true; pauseChoice = 0; sound.Play("pause");
                return true;
            }
            int n = PauseItems.Length;
            if (input.MenuUpPressed) pauseChoice = (pauseChoice + n - 1) % n;
            if (input.MenuDownPressed) pauseChoice = (pauseChoice + 1) % n;
            if (input.MenuUpPressed || input.MenuDownPressed) sound.Play("ui_move");
            if (input.PausePressed || input.QuitPressed || input.PadBackPressed) { paused = false; sound.Play("ui_back"); return true; }
            bool volumeLine = pauseChoice is 3 or 4;
            if (volumeLine && (input.MenuLeftPressed || input.MenuRightPressed))
            {
                sound.ChangeVolume(musicOne: pauseChoice == 3, input.MenuRightPressed ? 1 : -1);
                sound.Play("ui_move");
            }
            if (pauseChoice == 5 && (input.MenuLeftPressed || input.MenuRightPressed)) ToggleShake();
            if (input.ConfirmPressed && !volumeLine && pauseChoice != 5) // A/D change the switches, Enter doesn't
            {
                sound.Play("ui_pick");
                paused = false;
                if (pauseChoice == 1) StartRun();
                else if (pauseChoice == 2) ToMapMenu();
                else if (pauseChoice == 6) Exit();
            }
            return true;
        }

        /// <summary>
        /// --rig-shot --skin painted_duelist: a picture of the painted rig (big rest pose, the walk cycle, the idle,
        /// and game size) saved as rig_shot.png next to the exe, then the game closes.
        /// </summary>
        private void DrawRigShot()
        {
            renderer.FillRect(0, 0, PixelRenderer.Width, PixelRenderer.Height, new Color(38, 40, 56));
            renderer.FillRect(0, 346, PixelRenderer.Width, 14, new Color(26, 26, 36));
            renderer.FlushCanvas();
            renderer.BeginPainted();
            var rp = player.Rig;
            var white = Color.White;
            rp.Pose("idle", 0f);
            rp.Draw(renderer, new Vector2(95, 346), 1, white, 0.32f);
            if (args.Contains("--joints")) rp.DrawJoints(renderer, new Vector2(95, 346), 1, 0.32f);
            var walk = rp.Rig.Anims.TryGetValue("walk", out var w) ? w.Data.Length : 1f;
            for (int i = 0; i < 8; i++)
            {
                rp.Pose("walk", walk * i / 8f);
                rp.Draw(renderer, new Vector2(225 + i * 52, 172), 1, white, 0.15f);
            }
            var idle = rp.Rig.Anims.TryGetValue("idle", out var id) ? id.Data.Length : 1f;
            for (int i = 0; i < 4; i++)
            {
                rp.Pose("idle", idle * i / 4f);
                rp.Draw(renderer, new Vector2(225 + i * 52, 346), 1, white, 0.15f);
            }
            for (int i = 0; i < 4; i++)
            {
                rp.Pose("walk", walk * i / 4f);
                rp.Draw(renderer, new Vector2(470 + i * 40, 346), -1, white, 0f); // the size it has in the game
            }
            renderer.EndPainted();
            renderer.EndCanvas();
            renderer.Present(GraphicsDevice.Presenter.BackBuffer, null);
            if (++rigShotFrames == 3)
            {
                renderer.SaveCanvas(System.IO.Path.Combine(AppContext.BaseDirectory, "rig_shot.png"));
                Exit();
            }
        }

        private int rigVideoFrame;
        private float rigVideoX = 150f;

        /// <summary>
        /// --rig-video <folder> --skin painted_duelist: records the rig standing, walking across, and stopping,
        /// 30 frames a second at 2.4x game size with the camera following him, as numbered PNGs in that folder,
        /// then <folder>.gif (the video) and <folder>_walk.png (every 2nd frame of the first steps).
        /// </summary>
        private void DrawRigVideo()
        {
            const float dt = 1f / 30f, size = 2.4f;
            float t = rigVideoFrame * dt;
            var rp = player.Rig;
            bool walking = t >= 2.2f && t < 5.0f;
            float speed = walking ? player.Data.RunSpeed : 0f;
            rp.Follow(walking ? "run" : "idle", speed, rigVideoFrame == 0 ? 0f : dt);
            rigVideoX += speed * size * dt;

            renderer.FillRect(0, 0, PixelRenderer.Width, PixelRenderer.Height, new Color(38, 40, 56));
            renderer.FillRect(0, 340, PixelRenderer.Width, 20, new Color(24, 24, 34));
            float scroll = rigVideoX % 48f; // the camera follows him; floor marks show if his feet slide
            for (int i = 0; i < 16; i++) renderer.FillRect(i * 48 - scroll, 340, 2, 20, new Color(52, 52, 70));
            renderer.FlushCanvas();
            renderer.BeginPainted();
            rp.Draw(renderer, new Vector2(320, 340), 1, Color.White, rp.Rig.Data.Scale * size);
            renderer.EndPainted();
            renderer.EndCanvas();
            renderer.Present(GraphicsDevice.Presenter.BackBuffer, null);

            int ai = Array.IndexOf(args, "--rig-video");
            var dir = ai + 1 < args.Length && !args[ai + 1].StartsWith("--") ? args[ai + 1] : System.IO.Path.Combine(AppContext.BaseDirectory, "rig_video");
            System.IO.Directory.CreateDirectory(dir);
            renderer.SaveCanvas(System.IO.Path.Combine(dir, $"frame_{rigVideoFrame:D3}.png"));
            if (++rigVideoFrame >= 210)
            {
                int scale = renderer.BackdropScale;
                GifWriter.FromFrames(dir, dir + ".gif", 30, new Rectangle(150 * scale, 150 * scale, 340 * scale, 210 * scale));
                // the first steps of the walk, every 2nd frame, following the hero
                GifWriter.ContactSheet(dir, dir + "_walk.png", 66, 2, 20, 10, n => new Rectangle(245 * scale, 155 * scale, 150 * scale, 190 * scale));
                Exit();
            }
        }

        private void DrawPause()
        {
            if (!paused) return;
            renderer.FillRect(0, 0, PixelRenderer.Width, PixelRenderer.Height, new Color((byte)0, (byte)0, (byte)0, (byte)175));
            Centered("PAUSED", 34, MenuGold, 5);
            Centered(maps.Maps[mapIndex].Name.ToUpperInvariant(), 68, MenuPale, 2);
            DrawMenuItems(PauseItems.Select((item, i) => i == 3 ? Pick(i == pauseChoice, Volume(item, sound.User.Music)) : i == 4 ? Pick(i == pauseChoice, Volume(item, sound.User.Effects)) : i == 5 ? Pick(i == pauseChoice, $"{item}   {(ShakeOn ? "ON" : "OFF")}") : item).ToArray(), pauseChoice, 94, 22f);
            DrawRecord("THIS RUN", ThisRun.ToString(), 251);
            DrawRecordLine(276);
            var p = input.Pad;
            Centered(input.UsingPad ? $"{p.Label(p.Map.Confirm)} CHOOSE   -   {p.Label(p.Map.Back)} RESUME   -   LEFT/RIGHT VOLUME OR SHAKE" : "W/S CHOOSE   -   ENTER OR SPACE TO PICK   -   A/D VOLUME OR SHAKE   -   P OR ESC RESUME", 318, MenuDim, 1);
        }

        // ------------------------------------------------------------------ shared by the main menu and the pause screen

        private static readonly Color MenuGold = new(214, 180, 110), MenuDim = new(150, 136, 120), MenuPale = new(200, 180, 150);
        private const float MenuStep = 24f;

        private static string Volume(string name, int v) => $"{name}   {(v == 0 ? "OFF" : v * 10 + "%")}";

        /// <summary>A line that left and right change: arrows on both sides while it is the chosen one.</summary>
        private static string Pick(bool chosen, string text) => chosen ? $"< {text} >" : text;

        /// <summary>A column of choices; the chosen one is framed in gold.</summary>
        private void DrawMenuItems(string[] items, int choice, float y, float step = MenuStep)
        {
            for (int i = 0; i < items.Length; i++, y += step)
            {
                bool on = i == choice;
                if (on)
                {
                    float w = PixelRenderer.TextWidth(items[i], 3) + 28, x = MathF.Round((PixelRenderer.Width - w) / 2);
                    float h = step < 21f ? 21f : 25f, top = MathF.Round(y) - (h - 15f) / 2f; // a long list stands closer: the frame keeps off its neighbours
                    renderer.FillRect(x, top, w, h, new Color(40, 30, 20, 200));
                    renderer.OutlineRect(new Aabb(x, top, w, h), MenuGold);
                }
                Centered(items[i], y, on ? MenuGold : MenuDim, 3);
            }
        }

        private void DrawRecord(string title, string text, float y)
        {
            Centered(title, y, MenuDim, 1);
            Centered(text, y + 8, MenuPale, 2);
        }

        /// <summary>Pause screen: the record to beat, or that this run already beats it.</summary>
        private void DrawRecordLine(float y)
        {
            if (bestRuns.Saves && runCounts && runFrom == 1 && ThisRun.Beats(bestBefore)) Centered("NEW BEST", y + 8, new Color(255, 214, 120), 2);
            else if (bestBefore != null) DrawRecord("BEST RUN", bestBefore.ToString(), y);
        }

        private void Centered(string text, float y, Color color, int size) =>
            renderer.Text(text, (PixelRenderer.Width - PixelRenderer.TextWidth(text, size)) / 2, y, color, size);

        private static readonly string[] MenuItems = { "FIGHT", "MAP", "HERO", "MUSIC", "SOUND EFFECTS", "SCREEN SHAKE", "TEST AGAIN", "QUIT GAME" };
        private const int TestItem = 6; // only there if the game was started with test flags (SoulGame.TestRun.cs)
        private int menuChoice;

        // ---- the heroes to choose from, with their idle animation for the menu
        private readonly List<(string Skin, string Name, SpriteAnim Idle)> heroes = new();
        private int heroIndex;

        /// <summary>
        /// Lists the heroes of player.json and picks one: --skin, else the one chosen last time
        /// (settings.json; test runs ignore it), else the skin of player.json.
        /// </summary>
        private void FindHeroes(bool testRun)
        {
            var usual = GameData.LoadWithSkin<PlayerData>("data/player.json");
            int si = Array.IndexOf(args, "--skin");
            string asked = si >= 0 && si + 1 < args.Length ? args[si + 1] : null, saved = testRun ? null : sound.User.Hero;
            string worn = asked ?? (usual.Heroes.Contains(saved) ? saved : usual.Skin);
            foreach (var skin in usual.Heroes.Append(worn).Distinct())
            {
                var data = GameData.LoadWithSkin<PlayerData>("data/player.json", skin);
                data.Sprites.Animations = data.Sprites.Animations.Where(a => a.Key == "idle").ToDictionary(a => a.Key, a => a.Value);
                data.Sprites.Scale *= 2f;
                heroes.Add((skin, (data.Name ?? skin).ToUpperInvariant(), library.LoadSet(data.Sprites).Anims.GetValueOrDefault("idle")));
            }
            heroIndex = heroes.FindIndex(h => h.Skin == worn);
            usualHero = Math.Max(0, heroes.FindIndex(h => h.Skin == (usual.Heroes.Contains(sound.User.Hero) ? sound.User.Hero : usual.Skin)));
        }

        private void ChangeHero(int side)
        {
            heroIndex = (heroIndex + side + heroes.Count) % heroes.Count;
            sound.User.Hero = heroes[heroIndex].Skin;
            sound.SaveUser();
        }

        private void UpdateMenu(float dt)
        {
            menuTime += dt;
            int n = maps.Maps.Count, items = MenuItems.Length;
            sound.SetLoops("menu", maps.Maps[mapIndex].Id);
            if (input.MenuUpPressed) menuChoice = (menuChoice + items - 1) % items;
            if (input.MenuDownPressed) menuChoice = (menuChoice + 1) % items;
            if (menuChoice == TestItem && !HasTest) menuChoice += input.MenuUpPressed ? -1 : 1;
            if (input.MenuUpPressed || input.MenuDownPressed) sound.Play("ui_move");
            int side = input.MenuRightPressed ? 1 : input.MenuLeftPressed ? -1 : 0;
            if (side != 0 && menuChoice is >= 0 and <= 4)
            {
                if (menuChoice == 0) startWave = StartWaves[(Math.Max(0, Array.IndexOf(StartWaves, startWave)) + side + StartWaves.Length) % StartWaves.Length];
                else if (menuChoice == 1) mapIndex = (mapIndex + side + n) % n;
                else if (menuChoice == 2) ChangeHero(side);
                else sound.ChangeVolume(musicOne: menuChoice == 3, side);
                sound.Play("ui_move");
            }
            if (side != 0 && menuChoice == 5) ToggleShake();
            if (input.QuitPressed) { Exit(); return; }
            bool number = input.NumberPressed >= 1 && input.NumberPressed <= n; // 1, 2: straight into that map
            if (number) mapIndex = input.NumberPressed - 1;
            if (number || input.PausePressed || input.ConfirmPressed && menuChoice == 0)
                FightFromMenu();
            else if (input.ConfirmPressed && menuChoice == TestItem) TestAgain();
            else if (input.ConfirmPressed && menuChoice == items - 1) { Exit(); return; }
            // --menu-shot: flip through the maps for screenshots, then quit
            if (args.Contains("--menu-shot") && menuTime > 1.2f)
            {
                if (mapIndex == n - 1) Exit();
                else { mapIndex++; menuTime = 0f; }
            }
        }

        private void DrawMenu()
        {
            var data = maps.Maps[mapIndex];
            // the view sways slowly, which shows off the depth of the background
            ArtFor(data).Update(new Vector2(PixelRenderer.Width * (0.5f + 0.5f * MathF.Sin(menuTime * 0.4f)), PixelRenderer.Height * 0.7f), 1f / 60f);
            ArtFor(data).Draw(renderer, LayoutFor(data)); // the chosen map is the backdrop
            renderer.FillRect(renderer.View.X, renderer.View.Y, PixelRenderer.Width, PixelRenderer.Height, new Color(0, 0, 0, 150));
            renderer.BeginHud(); // the title and the list sit above the map's light and bloom

            Centered("SOUL RELEASE", 28, MenuGold, 6);
            var hero = heroes[heroIndex];
            string Pick(int item, string name) => SoulGame.Pick(menuChoice == item, name);
            var lines = new List<string> { Pick(0, $"{MenuItems[0]} FROM WAVE {startWave}{(startWave > 1 ? " - BOSS" : "")}"), Pick(1, data.Name.ToUpperInvariant()), Pick(2, hero.Name), Pick(3, Volume(MenuItems[3], sound.User.Music)), Pick(4, Volume(MenuItems[4], sound.User.Effects)), Pick(5, $"{MenuItems[5]}   {(ShakeOn ? "ON" : "OFF")}"), MenuItems[TestItem], MenuItems[^1] };
            if (!HasTest) lines.RemoveAt(TestItem);
            DrawMenuItems(lines.ToArray(), !HasTest && menuChoice > TestItem ? menuChoice - 1 : menuChoice, HasTest ? 64 : 72, HasTest ? 19.5f : 21f);
            if (hero.Idle != null) renderer.DrawSprite(hero.Idle, (int)(menuTime * hero.Idle.Fps) % hero.Idle.Frames.Length, new Vector2(84, 236), 1, Color.White); // the chosen hero, twice his size
            if (menuChoice == TestItem) Centered(TestWords(120), 225, MenuPale, 1);
            else Centered((data.Subtitle ?? "").ToUpperInvariant(), 222, MenuDim, 2);

            // the best run on the chosen map
            renderer.FillRect(130, 244, 380, 38, new Color((byte)0, (byte)0, (byte)0, (byte)120));
            renderer.OutlineRect(new Aabb(130, 244, 380, 38), new Color(96, 80, 54));
            Centered("BEST RUN ON THIS MAP", 251, MenuGold, 1);
            Centered(bestRuns.For(data.Id)?.ToString() ?? "NONE YET", 263, MenuPale, 2);

            string hint = input.UsingPad ? $"STICK OR D-PAD CHOOSE   -   LEFT/RIGHT CHANGE   -   {input.Pad.Label(input.Pad.Map.Confirm)} PICK"
                : "W/S CHOOSE   -   A/D CHANGE WAVE, MAP, HERO, VOLUME OR SHAKE   -   ENTER, SPACE OR J TO CONFIRM   -   ESC QUIT";
            Centered(hint, PixelRenderer.Height - 30, MenuDim, 1);
            Centered("MUSIC: NORTH FANTASY MUSIC, TORONE, CONGUSBONGUS (CC BY 4.0, CC0)", PixelRenderer.Height - 16, new Color(105, 95, 88), 1);
        }

        // ------------------------------------------------------------------ upgrade picks

        private void UpdateUpgradeChoice(float rawDt)
        {
            if (offer == null && waves.Current == WaveDirector.Phase.Choosing && player.Alive)
            {
                offer = upgrades.RollOffer();
                selected = offer.Count / 2;
                offerTime = 0f;
                takeTime = -1f;
                boonScreen.Open();
                GameClock.Paused = true;
                if (offer.Count == 0) { offer = null; GameClock.Paused = false; waves.PickDone(); }
                return;
            }
            if (offer == null) return;

            offerTime += rawDt;
            if (takeTime >= 0f)
            {
                takeTime += rawDt;
                if (takeTime < TakeTime) return;
                takeTime = -1f;
                offer = null;
                GameClock.Paused = false;
                waves.PickDone();
                return;
            }
            if (offerTime < 0.4f) return; // ignore button mashing from the fight
            if (input.MenuLeftPressed) selected = (selected + offer.Count - 1) % offer.Count;
            if (input.MenuRightPressed) selected = (selected + 1) % offer.Count;
            if (input.MenuLeftPressed || input.MenuRightPressed) sound.Play("boon_move", 130 + selected * 190, 1f + selected * 0.12f); // each window has its own note
            int pick = -1;
            if (input.NumberPressed > 0 && input.NumberPressed <= offer.Count) pick = input.NumberPressed - 1;
            else if (input.ConfirmPressed) pick = selected;
            if (autoPlay != null && offerTime > 0.8f) pick = selected;
            if (pick < 0) return;

            sound.Play("boon");
            upgrades.Apply(offer[pick], player);
            selected = pick;
            takeTime = 0f;
        }

        private void DrawUpgradeChoice()
        {
            string hint = input.UsingPad ? $"STICK OR D-PAD CHOOSE   -   {input.Pad.Label(input.Pad.Map.Confirm)} TAKE" : "A/D CHOOSE   -   SPACE OR ENTER TAKE   -   OR PRESS 1 2 3";
            boonScreen.Draw(renderer, offer, selected, offerTime, GameClock.RawDelta, takeTime < 0f ? -1f : takeTime / TakeTime, upgrades.Stacks, hint);
            DrawHearts(); // worth seeing when a boon heals
        }

        private void DrawHearts()
        {
            for (int i = 0; i < player.Data.MaxHealth; i++)
                DrawHeart(22 + i * 10, 8, i < player.Health);
        }

        private void DrawHud(GameTime gameTime)
        {
            if (offer != null) { DrawUpgradeChoice(); return; }
            DrawHearts();

            DrawSoulIcon(22, 18);

            string k = $"SLAIN {kills}";
            renderer.Text(k, PixelRenderer.Width - 22 - PixelRenderer.TextWidth(k, 2), 8, new Color(214, 180, 110), 2);

            // the boons of this run (hearts already show in the top left corner)
            boonScreen.DrawOwned(renderer, upgrades.Taken.Where(u => u.Effects.Any(e => e.Stat is not ("heal" or "maxHealth"))).GroupBy(u => u.Id).Select(g => (g.Key, g.Count())));

            var gold = new Color(214, 180, 110);
            string w = waves.Endless ? $"WAVE {waves.Wave}  ENDLESS" : $"WAVE {waves.Wave} / {waves.TotalWaves}";
            renderer.Text(w, (PixelRenderer.Width - PixelRenderer.TextWidth(w, 2)) / 2, 8, gold, 2);

            DrawTestSign();

            // Boss health bars and names
            seraph?.DrawHud(renderer);
            bossHud.Draw(renderer);

            // Wave banners
            string big = null, small = null;
            switch (waves.Current)
            {
                case WaveDirector.Phase.Banner when !args.Contains("--tour") && !args.Contains("--duel") && !args.Contains("--showcase") && !args.Contains("--ledge-show") && !args.Contains("--wing-show"):
                    big = $"WAVE {waves.Wave}";
                    small = waves.Title ?? (waves.IsBossWave ? "SOMETHING OLD IS WAKING" : waves.Endless ? maps.Maps[mapIndex].EndlessLine : maps.Maps[mapIndex].WaveLine);
                    break;
                case WaveDirector.Phase.Cleared:
                    big = waves.ClearedLine;
                    small = "BREATHE";
                    break;
                case WaveDirector.Phase.Victory:
                    big = maps.Maps[mapIndex].VictoryLine;
                    small = $"ALL {waves.TotalWaves} WAVES SURVIVED   -   NOW THE ENDLESS NIGHT";
                    break;
            }
            if (big != null && player.Alive)
            {
                int size = big.Length > 14 ? 3 : 5;
                renderer.Text(big, (PixelRenderer.Width - PixelRenderer.TextWidth(big, size)) / 2, 110, waves.IsBossWave && waves.Current == WaveDirector.Phase.Banner ? new Color(190, 50, 50) : gold, size);
                renderer.Text(small, (PixelRenderer.Width - PixelRenderer.TextWidth(small, 2)) / 2, 150, new Color(170, 150, 140), 2);
            }

            var pad = input.Pad;
            string keys = input.UsingPad
                ? $"STICK MOVE  {pad.Label(pad.Map.Jump)} JUMP  {pad.Label(pad.Map.LightAttack)} SLASH (+UP, +DOWN IN AIR)  {pad.Label(pad.Map.HeavyAttack)} HEAVY  {pad.Label(pad.Map.Dash)} DASH  {pad.Label(pad.Map.Soul)} SOUL  {pad.Label(pad.Map.Pause)} PAUSE"
                : "A/D MOVE  SPACE JUMP  J SLASH (CHAIN)  W+J UP  S+J AIR DOWN  I HEAVY  SHIFT DASH  E SOUL  P OR ESC PAUSE";
            renderer.FillRect(16, PixelRenderer.Height - 10, PixelRenderer.Width - 32, 10, new Color(0, 0, 0, 150)); // readable over the weeds in front
            renderer.Text(keys,
                22, PixelRenderer.Height - 7, new Color(140, 128, 126));

            if (!player.Alive && deathTimer > 0.8f)
            {
                byte a = (byte)(Math.Clamp((deathTimer - 0.8f) / 1.2f, 0f, 1f) * 110);
                renderer.FillRect(0, 0, PixelRenderer.Width, PixelRenderer.Height, new Color((byte)0, (byte)0, (byte)0, a));
                if (deathTimer > 1.4f)
                {
                    const string died = "YOU DIED";
                    renderer.Text(died, (PixelRenderer.Width - PixelRenderer.TextWidth(died, 6)) / 2, 130, new Color(150, 30, 30), 6);
                    var run = ThisRun;
                    Centered(run.ToString(), 178, new Color(200, 180, 150), 2);
                    if (bestRuns.Saves && runCounts && runFrom == 1 && run.Beats(bestBefore)) Centered("NEW BEST", 194, new Color(255, 214, 120), 2);
                    else if (bestBefore != null) Centered($"BEST:   {bestBefore}", 194, new Color(150, 135, 120), 2);
                    string sub = $"{(input.UsingPad ? $"{input.Pad.Label(input.Pad.Map.Confirm)} TO RISE AGAIN   -   {input.Pad.Label(input.Pad.Map.Back)} MENU" : "PRESS R TO RISE AGAIN   -   ESC MENU")}";
                    renderer.Text(sub, (PixelRenderer.Width - PixelRenderer.TextWidth(sub, 2)) / 2, 280, new Color(200, 180, 150), 2);
                    if (upgrades.Taken.Count > 0)
                    {
                        var names = upgrades.Taken.GroupBy(u => u.Name).Select(g => g.Count() > 1 ? $"{g.Key} X{g.Count()}" : g.Key);
                        float ly = 216;
                        foreach (var line in PixelRenderer.Wrap("BOONS: " + string.Join(",  ", names), 70))
                        {
                            renderer.Text(line, (PixelRenderer.Width - PixelRenderer.TextWidth(line)) / 2, ly, new Color(150, 135, 120));
                            ly += 9;
                        }
                    }
                }
            }
        }

        /// <summary>Soul Release readiness: a gold flame that fills up while recharging.</summary>
        private void DrawSoulIcon(float x, float y)
        {
            var soul = player.Soul;
            if (soul == null) return;
            string[] flame = { "...#...", "..##...", "..###..", ".#####.", ".#####.", "#######", ".#####.", "..###.." };
            int filledFrom = (int)MathF.Round(flame.Length * (1f - soul.Charge));
            bool ready = soul.Ready;
            float pulse = ready ? 0.75f + 0.25f * MathF.Sin(GameClock.Time * 5f) : 1f;
            for (int row = 0; row < flame.Length; row++)
            for (int col = 0; col < flame[row].Length; col++)
            {
                if (flame[row][col] != '#') continue;
                var color = row >= filledFrom
                    ? new Color((byte)(240 * pulse), (byte)(190 * pulse), (byte)(90 * pulse))
                    : new Color(50, 42, 40);
                renderer.FillRect(x + col, y + row, 1, 1, color);
            }
            string label = ready ? $"{(input.UsingPad ? input.Pad.Label(input.Pad.Map.Soul) : "E")}  SOUL READY" : soul.Current == SoulOrb.State.Held ? $"{MathF.Ceiling(soul.CooldownLeft)}" : "SOUL AWAY - SAFE, CAN'T ATTACK";
            renderer.Text(label, x + 11, y + 2, ready ? new Color(230, 190, 110) : new Color(130, 115, 100));
        }

        private static readonly string[] Heart = { ".##.##.", "#######", "#######", ".#####.", "..###..", "...#..." };

        private void DrawHeart(float x, float y, bool full)
        {
            var fill = full ? new Color(190, 40, 46) : new Color(46, 34, 40);
            for (int row = 0; row < Heart.Length; row++)
            for (int col = 0; col < Heart[row].Length; col++)
                if (Heart[row][col] == '#') renderer.FillRect(x + col, y + row, 1, 1, fill);
            if (full) renderer.FillRect(x + 1, y + 1, 1, 1, new Color(240, 130, 120));
        }

        private void DrawDebug()
        {
            var bodyColor = new Color(0, 160, 255);
            var hurtColor = new Color(255, 220, 0);
            var hitColor = new Color(255, 40, 40);

            renderer.OutlineRect(player.Body.Box, bodyColor);
            renderer.FillRect(player.Body.Feet.X - 1, player.Body.Feet.Y - 1, 3, 3, Color.White);
            if (player.Attack != null && player.Attack.IsActiveOnFrame(player.Animator.Frame))
                renderer.OutlineRect(player.Attack.HitboxAt(player.Body.Feet, player.Facing), hitColor);
            else if (player.Attack != null)
                renderer.OutlineRect(player.Attack.HitboxAt(player.Body.Feet, player.Facing), new Color(110, 40, 40));

            foreach (var e in enemies)
            {
                renderer.OutlineRect(e.Hurtbox, hurtColor);
                foreach (var limb in e.Limbs) renderer.OutlineRect(limb, hurtColor);
                renderer.FillRect(e.Body.Feet.X - 1, e.Body.Feet.Y - 1, 3, 3, Color.White);
                renderer.Text($"{e.Data.Name} {Math.Max(0, e.Health)}/{e.Data.MaxHealth} {e.Current}", e.Hurtbox.X - 8, e.Hurtbox.Y - 16, hurtColor);
                if (e.Attack?.Data.Hitbox != null)
                    renderer.OutlineRect(e.Attack.HitboxAt(e.Body.Feet, e.Facing), e.Attack.IsActiveOnFrame(e.Animator.Frame) ? hitColor : new Color(110, 40, 40));
            }

            renderer.Text($"{player.Current} {player.Animator.Current?.Name} F{player.Animator.Frame}  " +
                          $"V {player.Body.Velocity.X:0} {player.Body.Velocity.Y:0}  {(player.Body.Grounded ? "GROUND" : "AIR")}",
                camera.View.X + 22, camera.View.Y + 30, bodyColor);
        }

        protected override void Destroy()
        {
            sound?.Dispose();
            boonScreen?.Dispose();
            renderer?.Dispose();
            library?.Dispose();
            foreach (var a in arts.Values) a.Dispose();
            base.Destroy();
        }

        // ------------------------------------------------------------------ automated test run

        /// <summary>
        /// Run with --moves: plays a fixed script of moves (run, stop, turn, jump, combo, up/air/down-air,
        /// wall slide/jump, dash) next to a training dummy, saves a canvas shot the first time each hero
        /// animation shows (moves_&lt;anim&gt;.png + moves_trace.txt with the hero's feet) and quits.
        /// </summary>
        private sealed class MoveTest
        {
            private readonly SoulGame game;
            private readonly HashSet<string> shot = new();
            private readonly System.Text.StringBuilder trace = new();
            private string lastAnim;
            private float animSince;
            private float time;
            private readonly Dictionary<EnemyActor, (float x, int dir, float still, int turns, float last, float quickest, float min, float max)> crowd = new();
            private float outAt;
            private bool spamPress;
            private StoneTest stoneTest;
            private EnemyActor climbBlocker;
            private Vector2 climbSpot;
            private bool dashTest, climbTest, crawlTest, soulTest, dodgeTest, fxTest, spamTest, pushTest;
            private int stoneFrames;
            private string pushWorst = "", pushOut = "never";
            private readonly SortedDictionary<string, int> swings = new(), landed = new();
            private readonly Dictionary<string, float> fxAt = new(); // picture name -> when to take it
            private int dodges, dodgeTries; private string dodgeFrom;
            private readonly Dictionary<EnemyActor, float> reached = new();
            private readonly Dictionary<EnemyActor, (int dir, int flips)> flips = new();
            private float dashStartX, dashCutAt; private int dashFoeHp;
            private bool ghoulTest; private int claws; // --ghoul-test
            private bool soulWasAway; private int awayMinHp = 99, awayGhoulHp = 99, awayAttacks, awayTouches, backAttacks;

            public MoveTest(SoulGame game)
            {
                this.game = game;
                var file = GameData.Load<EnemyDataFile>("data/enemies.json");
                if (game.args.Contains("--stone-test")) { stoneTest = new StoneTest(game); return; }
                if (game.args.Contains("--path-test")) { game.PathTest(); game.Exit(); return; }
                if (game.args.Contains("--acid-test")) { game.AcidTest(); game.Exit(); return; }
                if (game.args.Contains("--reach-test")) { game.ReachTest(); game.Exit(); return; }
                if (game.args.Contains("--lure-test")) { game.LureTest(); game.Exit(); return; }
                if (game.args.Contains("--tricks-test")) { game.TricksTest(); game.Exit(); return; }
                if (game.args.Contains("--husk-test")) { game.HuskTest(); game.Exit(); return; }
                if (game.args.Contains("--group-test")) { game.GroupTest(); game.Exit(); return; }
                if (game.args.Contains("--tough-test")) { game.ToughTest(); game.Exit(); return; }
                if (game.args.Contains("--duel-test")) { game.DuelTest(); game.Exit(); return; }
                if (game.args.Contains("--wits-test")) { game.WitsTest(); game.Exit(); return; }
                if (game.args.Contains("--hunt-test")) { game.HuntTest(); game.Exit(); return; }
                if (game.args.Contains("--foes-test")) { game.FoesTest(); game.Exit(); return; }
                if (game.args.Contains("--caster-test")) { game.CasterTest(); game.Exit(); return; }
                if (game.args.Contains("--double-jump-test")) { game.DoubleJumpTest(); game.Exit(); return; }
                if (game.args.Contains("--jump-test")) { game.JumpTest(); game.Exit(); return; }
                if (game.args.Contains("--ledge-test")) { game.LedgeTest(); game.Exit(); return; }
                if (game.args.Contains("--wave-test")) { game.WaveTest(); game.Exit(); return; }
                if (game.args.Contains("--shield-test")) { game.ShieldTest(); game.Exit(); return; }
                if (game.args.Contains("--seraph-test")) { game.SeraphTest(); game.Exit(); return; }
                if (game.args.Contains("--hall-test")) { game.HallTest(); game.Exit(); return; }
                crawlTest = game.args.Contains("--crawl-test");
                if (crawlTest)
                {
                    // Slugs on the floor and on a high ledge, mites on a ledge and on the ground. Hero waits at the start.
                    var slug = file.Enemies.First(e => e.Id == "grave_crawler");
                    var mite = file.Enemies.First(e => e.Id == "tomb_mite");
                    slug.ContactDamage = 0; mite.ContactDamage = 0; slug.SpawnTime = mite.SpawnTime = 0.05f;
                    if (game.args.Contains("--crowd"))
                    {
                        // Two on one ledge and three on another: they must turn round when they meet, not push each other
                        foreach (float x in new[] { 60f, 150f }) game.SpawnEnemy(slug, new Vector2(x, 128));
                        foreach (float x in new[] { 265f, 315f, 365f }) game.SpawnEnemy(slug, new Vector2(x, 192));
                        return;
                    }
                    game.SpawnEnemy(slug, new Vector2(100, 336));
                    game.SpawnEnemy(slug, new Vector2(90, 128));
                    game.SpawnEnemy(mite, new Vector2(130, 256));
                    game.SpawnEnemy(mite, new Vector2(520, 336));
                    return;
                }
                climbTest = game.args.Contains("--climb-test");
                if (climbTest)
                {
                    // Hero parked up high; ghouls start on the ground and must find their way up
                    int ci = Array.IndexOf(game.args, "--climb-test");
                    var spot = ci + 2 < game.args.Length ? game.args[ci + 1].Split(',') : new[] { "3", "6" };
                    game.player.Body.Feet = climbSpot = new Vector2(int.Parse(spot[0]) * 16 + 8, int.Parse(spot[1]) * 16);
                    int ki = Array.IndexOf(game.args, "--climb-enemy"); // another walker instead of ghouls
                    var ghoul = file.Enemies.First(e => e.Id == (ki >= 0 && ki + 1 < game.args.Length ? game.args[ki + 1] : "ghoul"));
                    ghoul.ContactDamage = 0; ghoul.SpawnTime = 0.05f;
                    int bi = Array.IndexOf(game.args, "--climb-blocker"); // e.g. a Husk Elder already waiting below the hero, in the way
                    if (bi >= 0 && bi + 1 < game.args.Length)
                    {
                        var big = file.Enemies.First(e => e.Id == game.args[bi + 1]); big.ContactDamage = 0; big.SpawnTime = 0.05f;
                        game.SpawnEnemy(big, new Vector2(Math.Clamp(game.player.Body.Feet.X, 90f, 550f), 336));
                        climbBlocker = game.enemies[^1];
                    }
                    foreach (float gx in new[] { 120f, 330f, 560f }) game.SpawnEnemy(ghoul, new Vector2(gx, 336));
                    var nav = game.enemyContext.NavFor(ghoul.JumpVelocity, ghoul.Gravity, ghoul.LeapSpeed > 0f ? ghoul.LeapSpeed : ghoul.MoveSpeed * 1.7f, ghoul.Body.H, ghoul.Body.W);
                    foreach (var s in nav.Segments) { trace.AppendLine($"seg {s.Id} floor {s.Floor} x {s.X0}-{s.X1} oneway {s.OneWay}"); foreach (var l in s.Links) trace.AppendLine($"   {l.Kind} -> seg {l.To.Id} from {l.FromMin:0}-{l.FromMax:0} land {l.LandX:0}"); }
                    trace.AppendLine($"hero seg {nav.SegmentAt(game.player.Body.Feet, false)?.Id} ghoul seg {nav.SegmentAt(new Vector2(120, 336), true)?.Id}");
                    return;
                }
                soulTest = game.args.Contains("--soul-test");
                if (soulTest)
                {
                    // Two ghouls that really hurt. The hero gives up his soul and swings the whole time it is away.
                    var g = file.Enemies.First(e => e.Id == "ghoul"); g.SpawnTime = 0.05f; g.MaxHealth = 99;
                    game.SpawnEnemy(g, game.player.Body.Feet + new Vector2(110, 0)); game.SpawnEnemy(g, game.player.Body.Feet - new Vector2(110, 0));
                    return;
                }
                fxTest = game.args.Contains("--fx-test");
                if (fxTest)
                {
                    // A landing, a light hit, then a heavy one that kills: one picture of each effect.
                    var g = file.Enemies.First(e => e.Id == "ghoul"); g.Brain = "dummy"; g.SpawnTime = 0.05f; g.MaxHealth = 4; g.ContactDamage = 0;
                    game.SpawnEnemy(g, game.player.Body.Feet + new Vector2(40, 0));
                    void Plan(string name, float after) => fxAt.TryAdd(name, time + after);
                    GameEvents.PlayerLanded += () => { if (time > 0.6f) Plan("land", 0.07f); };
                    GameEvents.Hit += _ => Plan("hit", 0.13f);
                    GameEvents.EnemyDied += _ => Plan("death", 0.28f);
                    return;
                }
                dashTest = game.args.Contains("--dash-test");
                dodgeTest = game.args.Contains("--dodge-test");
                pushTest = game.args.Contains("--push-test");
                if (pushTest)
                {
                    // A boss and a crowd, all after a hero who stands in a corner
                    foreach (var id in new[] { "husk_elder", "husk_brute", "husk_brute", "husk_brute", "ghoul", "ghoul", "ghoul", "bone_caster" })
                    {
                        var k = file.Enemies.First(e => e.Id == id); k.SpawnTime = 0.05f; k.ContactDamage = 0;
                        game.SpawnEnemy(k, new Vector2(240 + game.enemies.Count * 12, 336));
                    }
                    return;
                }
                ghoulTest = game.args.Contains("--ghoul-test");
                if (ghoulTest)
                {
                    // The hero stands still: first one Ghoul on the ground, then four that have to climb to him
                    var g = file.Enemies.First(e => e.Id == "ghoul"); g.SpawnTime = 0.05f;
                    game.SpawnEnemy(g, new Vector2(500, 336));
                    GameEvents.EnemyAttackStarted += e => claws++;
                    GameEvents.Hit += hit => { if (hit.Target is PlayerController) { landed[hit.AttackId] = landed.GetValueOrDefault(hit.AttackId) + 1; trace.AppendLine($"{time:0.00} hit by {hit.AttackId}, ghoul {MathF.Abs(((EnemyActor)hit.Attacker).Body.Feet.X - game.player.Body.Feet.X):0} px away"); } };
                    return;
                }
                spamTest = game.args.Contains("--spam-test");
                if (spamTest)
                {
                    GameEvents.PlayerAttackStarted += id => swings[id] = swings.GetValueOrDefault(id) + 1;
                    GameEvents.Hit += hit => { if (hit.Target is EnemyActor) landed[hit.AttackId] = landed.GetValueOrDefault(hit.AttackId) + 1; };
                }
                var dummy = file.Enemies.First(e => e.Id == (dashTest ? "husk_elder" : "ghoul"));
                dummy.Brain = "dummy"; dummy.MaxHealth = 9999; dummy.SpawnTime = 0.05f;
                dummy.ContactDamage = dashTest ? 1 : 0; // the dash test needs it to hurt
                game.SpawnEnemy(dummy, game.player.Body.Feet + new Vector2(dashTest ? 40 : 70, 0));
            }

            public void Apply(GameInput input, float dt)
            {
                if (stoneTest != null) { stoneTest.Apply(input, dt); return; }
                time += dt;
                float t = time;
                bool In(float a, float b) => t >= a && t < b;
                bool At(float a) => t >= a && t - dt < a;
                float move = 0f; bool jp = false, jh = false, down = false, up = false, light = false, dash = false;
                if (ghoulTest)
                {
                    input.Override(0f, false, false, false, false, false, false, false, false);
                    if (At(7f))
                    {
                        game.player.Body.Feet = new Vector2(320, 192); // the middle ledge
                        var g = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.First(e => e.Id == "ghoul"); g.SpawnTime = 0.05f;
                        foreach (float gx in new[] { 120f, 200f, 430f, 540f }) game.SpawnEnemy(g, new Vector2(gx, 336));
                    }
                    foreach (var e in game.enemies) if (t % 0.25f < dt) trace.AppendLine($"{t:0.00} g{game.enemies.IndexOf(e)} {e.Body.Feet.X:0},{e.Body.Feet.Y:0} {e.Current} {e.Animator.Current?.Name} {e.NavDebug}");
                    if (t > 14f)
                    {
                        System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "ghoul_test.txt"), trace + $"claw attacks {claws}, hits: " + string.Join(", ", landed.Select(p => $"{p.Key} {p.Value}")));
                        game.Exit();
                    }
                    return;
                }
                if (pushTest)
                {
                    // Left corner, right corner, then the boss starts inside the left wall and has to get out
                    bool crypt = game.runMap == "crypt"; float left = crypt ? 28 : 76, right = 640 - left;
                    var boss = game.enemies[0];
                    game.player.Heal(99);
                    game.player.Body.Feet = new Vector2(t < 8f ? left : t < 16f ? right : 320f, 336);
                    if (At(16f)) boss.Body.Feet = new Vector2(crypt ? 12 : 28, 336);
                    foreach (var e in game.enemies)
                        if (e.Alive && t > 0.5f && t < 16f && Physics.InStone(e.Body, game.map)) { stoneFrames++; pushWorst = $", last {e.Data.Id} at {e.Body.Feet.X:0},{e.Body.Feet.Y:0}"; }
                    if (t > 16.05f && pushOut == "never" && !Physics.InStone(boss.Body, game.map) && boss.Body.Feet.X > left + 30) pushOut = $"after {t - 16f:0.0} s";
                    input.Override(0f, false, false, false, false, false, false, false, false);
                    if (t < 22f) return;
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, $"push_test_{game.runMap}.txt"),
                        $"{game.runMap}: {(stoneFrames == 0 && pushOut != "never" ? "ok" : "FAIL")}, enemies in stone {stoneFrames} times{pushWorst}; a boss put inside the wall walks out: {pushOut}");
                    game.Exit();
                    return;
                }
                if (spamTest)
                {
                    // Hammers the heavy attack for 6 s, then the light one: every swing must hit the dummy in front
                    var foe = game.enemies[0];
                    foe.Body.Feet = game.player.Body.Feet + new Vector2(game.player.Facing * 24, 0); // knockback would carry it away
                    spamPress = !spamPress;
                    input.Override(0f, false, false, false, spamPress && In(8f, 14f), spamPress && In(1f, 7f), false, false, false);
                    if (t < 15.5f) return;
                    int level = game.upgrades.Stacks("quick_hands");
                    bool all = swings.Count > 0 && swings.All(s => landed.GetValueOrDefault(s.Key) == s.Value);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, $"spam_test_{level}.txt"),
                        $"Quick Hands x{level}: {(all ? "ok" : "FAIL")}, " + string.Join(", ", swings.Select(s => $"{s.Key} {landed.GetValueOrDefault(s.Key)} hits of {s.Value} swings")));
                    game.Exit();
                    return;
                }
                if (dodgeTest)
                {
                    // every 0.85 s: a swing (light, heavy, light in the air), then a dash after 0, 0.05 ... 0.4 s
                    const float each = 0.85f; t = MathF.Max(0f, t - 1f); int n = (int)(t / each), kind = n % 3; float u = t - n * each, wait = 0.03f + n / 3 * 0.06f;
                    bool Now(float a) => u >= a && u - dt < a;
                    bool air = kind == 2; float swing = air ? 0.15f : 0.05f;
                    if (n >= 21)
                    {
                        trace.AppendLine($"{dodges} of {dodgeTries} dashes came out");
                        System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "dodge_test.txt"), trace.ToString());
                        game.Exit(); return;
                    }
                    if (Now(swing + wait)) dodgeFrom = $"{game.player.Current} {game.player.Animator.Current?.Name} frame {game.player.Animator.Frame}{(GameClock.InHitstop ? " (hitstop)" : "")}";
                    if (Now(swing + wait + 0.12f))
                    {
                        bool ok = game.player.Current == PlayerController.State.Dash; dodgeTries++; if (ok) dodges++;
                        trace.AppendLine($"{(ok ? "ok  " : "FAIL")} {wait:0.00} s into: {dodgeFrom}");
                    }
                    input.Override(0f, air && Now(0.02f), air, false, kind != 1 && Now(swing), kind == 1 && Now(swing), Now(swing + wait), false, false);
                    return;
                }
                if (crawlTest && game.args.Contains("--crowd"))
                {
                    // per crawler: seconds spent standing still or pushing, turns, the quickest two turns in a row
                    input.Override(0f, false, false, false, false, false, false, false, false);
                    foreach (var e in game.enemies)
                    {
                        var c = crowd.TryGetValue(e, out var cc) ? cc : (x: e.Body.Feet.X, dir: e.Facing, still: 0f, turns: 0, last: -9f, quickest: 99f, min: 999f, max: 0f);
                        if (t > 1f && MathF.Abs(e.Body.Feet.X - c.x) < 8f * dt) c.still += dt;
                        if (e.Facing != c.dir) { c.turns++; c.quickest = MathF.Min(c.quickest, t - c.last); c.last = t; }
                        c.x = e.Body.Feet.X; c.dir = e.Facing; c.min = MathF.Min(c.min, c.x); c.max = MathF.Max(c.max, c.x);
                        crowd[e] = c;
                    }
                    if (At(4f) || At(8f)) game.renderer.SaveCanvas(System.IO.Path.Combine(AppContext.BaseDirectory, $"crowd_{t:0}.png"));
                    if (t > 25f)
                    {
                        System.IO.File.WriteAllLines(System.IO.Path.Combine(AppContext.BaseDirectory, "crowd_test.txt"), crowd.Select(k => $"y {k.Key.Body.Feet.Y:0} x {k.Value.min:0}-{k.Value.max:0} still {k.Value.still:0.0}s of 24 turns {k.Value.turns} quickest {k.Value.quickest:0.00}s aggro {k.Key.Aggro}"));
                        game.Exit();
                    }
                    return;
                }
                if (crawlTest)
                {
                    input.Override(0f, false, false, false, false, false, false, false, false);
                    if (t % 1f < dt && t < 14f) game.renderer.SaveCanvas(System.IO.Path.Combine(AppContext.BaseDirectory, $"crawl_s{(int)t}.png"));
                    if (At(8f)) game.player.Body.Feet = new Vector2(504, 128); // hop up out of sight
                    if (At(MathF.Floor(t * 2f) / 2f)) foreach (var e in game.enemies) trace.AppendLine($"{t:0.0} {e.Data.Id}{game.enemies.IndexOf(e)} {e.Body.Feet.X:0},{e.Body.Feet.Y:0} aggro {e.Aggro} {e.Current} anim {e.Animator.Current?.Name}");
                    var cdir = AppContext.BaseDirectory;
                    if (At(3f) || At(5.2f) || At(6.4f) || At(13f)) game.renderer.SaveCanvas(System.IO.Path.Combine(cdir, $"crawl_{t:0.0}.png"));
                    if (t > 14f) { System.IO.File.WriteAllText(System.IO.Path.Combine(cdir, "crawl_test.txt"), trace.ToString()); game.Exit(); }
                    return;
                }
                if (climbTest)
                {
                    input.Override(0f, false, false, false, false, false, false, false, false);
                    if (t > 0.3f) { game.player.Body.Feet = climbSpot with { Y = MathF.Round(climbSpot.Y / 16f) * 16f }; game.player.Body.Velocity = Vector2.Zero; game.player.Heal(99); } // bites must not knock him away
                    var hero = game.player.Body.Feet;
                    if (At(MathF.Floor(t * 2f) / 2f) ) foreach (var e in game.enemies) trace.AppendLine($"{t:0.0} g{game.enemies.IndexOf(e)} {e.Body.Feet.X:0},{e.Body.Feet.Y:0} gr {e.Body.Grounded} {e.Current} {e.NavDebug}");
                    foreach (var e in game.enemies)
                    {
                        int d = MathF.Abs(e.Body.Velocity.X) > 20f ? MathF.Sign(e.Body.Velocity.X) : 0;
                        var f = flips.TryGetValue(e, out var ff) ? ff : (0, 0);
                        if (d != 0 && f.Item1 != 0 && d != f.Item1 && !reached.ContainsKey(e) && e.Current == EnemyActor.State.Chase) f.Item2++;
                        if (d != 0) f.Item1 = d;
                        flips[e] = f;
                    }
                    foreach (var e in game.enemies)
                        if (e != climbBlocker && !reached.ContainsKey(e) && MathF.Abs(e.Body.Feet.Y - hero.Y) < 20f && MathF.Abs(e.Body.Feet.X - hero.X) < 70f) reached[e] = t;
                    if (t > 20f || reached.Count == game.enemies.Count(e => e != climbBlocker))
                    {
                        var dir = AppContext.BaseDirectory;
                        game.renderer.SaveCanvas(System.IO.Path.Combine(dir, "climb_test.png"));
                        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "climb_test.txt"),
                            trace.ToString() + $"hero {hero.X:0},{hero.Y:0}\n" + string.Join("\n", game.enemies.Select((e, i) => $"{(e == climbBlocker ? "blocker " + e.Data.Id : "ghoul " + i)} at {e.Body.Feet.X:0},{e.Body.Feet.Y:0} reached {(reached.TryGetValue(e, out var rt) ? rt.ToString("0.0") + "s" : "NO")} turns {(flips.TryGetValue(e, out var fl) ? fl.flips : 0)}")));
                        game.Exit();
                    }
                    return;
                }
                if (soulTest)
                {
                    var h = game.player;
                    bool dashes = game.args.Contains("--boon") && h.SoulAway && t > 2f && t % 0.7f < dt; // with Reaping Step: must not cut either
                    bool jumps = game.args.Contains("--air") && t > 0.9f && t < 1.3f; // lets it go in the middle of a jump
                    input.Override(h.SoulAway && t > 2f ? MathF.Sign(game.enemies[0].Body.Feet.X - h.Body.Feet.X) : 0f, jumps && At(0.95f), jumps, false, t > 1.2f && t % 0.3f < dt, t > 1.2f && t % 0.7f < dt, dashes, At(game.args.Contains("--air") ? 1.1f : 0.15f), false);
                    if (h.SoulAway) awayGhoulHp = game.enemies.Min(e => e.Health);
                    if (h.SoulAway != soulWasAway) { soulWasAway = h.SoulAway; trace.AppendLine($"{t:0.00} soul {(soulWasAway ? "AWAY" : "back")} hp {h.Health} {(h.Body.Grounded ? "on the ground" : "in the air")}, soul {h.Soul.Current}"); }
                    if (h.SoulAway) { awayMinHp = Math.Min(awayMinHp, h.Health); if (h.Current == PlayerController.State.Attack) awayAttacks++; if (game.enemies.Any(e => e.Hurtbox.Intersects(h.Hurtbox))) awayTouches++; }
                    else if (t > 2f && h.Current == PlayerController.State.Attack) backAttacks++;
                    string d = AppContext.BaseDirectory;
                    if (h.Soul.Current == SoulOrb.State.Out && outAt == 0f) outAt = t;
                    foreach (float w in new[] { 0.05f, 0.15f, 0.3f }) if (outAt > 0f && At(outAt + w)) game.renderer.SaveCanvas(System.IO.Path.Combine(d, $"soul_wave_{w * 100:00}.png"));
                    if (At(2.5f))
                    {
                        foreach (var step in Enum.GetValues<PixelRenderer.Step>()) // every step of the same frame (F2)
                        {
                            game.renderer.ShowStep = step;
                            game.renderer.SaveCanvas(System.IO.Path.Combine(d, $"soul_step_{(int)step}.png"));
                        }
                        game.renderer.ShowStep = PixelRenderer.Step.Finished;
                        game.renderer.SaveCanvas(System.IO.Path.Combine(d, "soul_test.png"));
                    }
                    if (At(3f)) game.renderer.ShowStep = PixelRenderer.Step.Light; // with its name on the screen
                    if (At(3.1f)) { game.renderer.SaveCanvas(System.IO.Path.Combine(d, "soul_step_name.png")); game.renderer.ShowStep = PixelRenderer.Step.Finished; }
                    if (t > 9f) { System.IO.File.WriteAllText(System.IO.Path.Combine(d, "soul_test.txt"), trace + $"while away: lowest hp {awayMinHp}, attack frames {awayAttacks}, frames touching a ghoul {awayTouches}, lowest ghoul hp {awayGhoulHp}/99\nafter: attack frames {backAttacks}, hp {h.Health}"); game.Exit(); }
                    return;
                }
                if (fxTest)
                {
                    // then a run, a dash, and one of every kind of enemy hit at once, then killed
                    input.Override(In(6.8f, 7.4f) ? -1f : 0f, At(0.5f), t > 0.5f && t < 0.8f, false, At(2.0f), At(3.0f), At(8.0f), false, false);
                    if (At(0.52f)) fxAt.TryAdd("jump", t + 0.05f);
                    if (At(6.8f)) fxAt.TryAdd("run", t + 0.5f);
                    if (At(8.0f)) fxAt.TryAdd("dash", t + 0.15f);
                    if (At(8.8f))
                    {
                        var kinds = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies;
                        for (int i = 0; i < kinds.Count; i++) { var k = kinds[i]; k.Brain = "dummy"; k.SpawnTime = 0.05f; k.ContactDamage = 0; k.MaxHealth = 99; game.SpawnEnemy(k, new Vector2(110 + i * 72, 336)); }
                    }
                    if (At(9.6f) || At(10.6f))
                        foreach (var e in game.enemies.Where(e => e.CanBeHit).ToList())
                        {
                            var hit = new HitInfo(game.player, e, "test", t > 10f ? 999 : 2, e.Hurtbox.Center);
                            e.TakeHit(hit, default); GameEvents.RaiseHit(hit);
                        }
                    if (At(9.6f)) { fxAt.TryAdd("blood", t + 0.15f); fxAt.TryAdd("stains", t + 0.75f); }
                    if (At(10.6f)) { fxAt.TryAdd("deaths", t + 0.3f); fxAt.TryAdd("crumbling", t + 2.4f); for (int i = 2; i <= 7; i++) fxAt.TryAdd($"vanish{i}", t + i * 0.2f); }
                    if (game.enemies.Any(e => e.Crumbling)) fxAt.TryAdd("crumble", t + 0.25f);
                    if (game.enemies.Any(e => e.Crumbling && e.Data.Boss)) fxAt.TryAdd("elder", t + 0.45f);
                    foreach (var (name, when) in fxAt.ToList())
                        if (t >= when) { fxAt[name] = 999f; game.renderer.SaveCanvas(System.IO.Path.Combine(AppContext.BaseDirectory, $"fx_{name}.png")); }
                    if (At(13.8f))
                    {
                        // a live Wraith: one picture as it gathers light, one in the swoop
                        var w = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.First(e => e.Id == "wraith"); w.SpawnTime = 0.05f; w.AttackCooldown = 0.6f;
                        game.SpawnEnemy(w, game.player.Body.Feet + new Vector2(80, -30));
                    }
                    if (game.enemies.Any(e => e.Attack != null && e.Data.Flying)) fxAt.TryAdd("swoop1", t + 0.18f);
                    if (game.enemies.Any(e => e.Data.Flying && e.Attack != null && e.Attack.IsActiveOnFrame(e.Animator.Frame))) { fxAt.TryAdd("swoop2", t + 0.12f); fxAt.TryAdd("swoop3", t + 0.24f); }
                    if (t > 17.5f) { System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "fx_test.txt"), $"pictures: {string.Join(", ", fxAt.Keys)}; enemies left {game.enemies.Count}; sounds {string.Join(", ", game.sound.Played.Select(k => k.Key + " " + k.Value))}; missing {string.Join(", ", game.sound.Missing)}"); game.Exit(); }
                    return;
                }
                if (dashTest)
                {
                    if (game.args.Contains("--boon"))
                    {
                        // Reaping Step: dashes back and forth through the boss as often as it can; when did it cut?
                        var foe = game.enemies[0];
                        bool go = t > 1f && t % 0.1f < dt;
                        if (foe.Health != dashFoeHp) { trace.AppendLine($"{t:0.00} boss hp {foe.Health}{(dashCutAt > 0f ? $", {t - dashCutAt:0.00} s after the last cut" : "")}"); if (foe.Health < dashFoeHp) dashCutAt = t; dashFoeHp = foe.Health; }
                        input.Override(go ? MathF.Sign(foe.Body.Feet.X - game.player.Body.Feet.X) : 0f, false, false, false, false, false, go, false, false);
                        if (t > 14f)
                        {
                            int level = game.upgrades.Stacks("reaping_step");
                            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, $"dash_test_{level}.txt"), $"level {level}, recharge {game.player.Data.DashCutCooldown:0.00} s\n{trace}");
                            game.Exit();
                        }
                        return;
                    }
                    // stand left of a boss, then dash right through it
                    input.Override(0f, false, false, false, false, false, At(1.0f), false, false);
                    if (At(1.0f)) dashStartX = game.player.Body.Feet.X;
                    if (t > 2.0f)
                    {
                        var boss = game.enemies[0];
                        System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "dash_test.txt"),
                            $"start {dashStartX:0} end {game.player.Body.Feet.X:0} bossX {boss.Body.Feet.X:0} bossBox {boss.Hurtbox.X:0}-{boss.Hurtbox.X + boss.Hurtbox.W:0} health {game.player.Health}/{game.player.Data.MaxHealth}");
                        game.Exit();
                    }
                    return;
                }

                if (game.args.Contains("--ledge-show"))
                {
                    LedgeShow(input, t);
                    return;
                }
                if (game.args.Contains("--wing-show"))
                {
                    // --moves --wing-show --double-jump --record 6 --follow: the double jump standing, running, and with an attack
                    if (At(0.1f)) { game.player.Body.Feet = game.OpenAir(out _); game.player.Body.Velocity = Vector2.Zero; }
                    if (In(2.2f, 3.2f)) move = 1f; if (In(4.0f, 5.0f)) move = -1f;
                    input.Override(move, At(0.6f) || At(0.95f) || At(2.4f) || At(2.75f) || At(4.2f) || At(4.55f), In(0.6f, 0.9f) || In(0.95f, 1.4f) || In(2.4f, 2.7f) || In(2.75f, 3.2f) || In(4.2f, 4.5f) || In(4.55f, 5f), false, At(4.75f), false, false, false);
                    return;
                }
                if (game.args.Contains("--showcase"))
                {
                    // every move once, for comparing skins (--record 15.5 --follow)
                    if (In(0.6f, 1.3f) || In(2.1f, 2.5f)) move = 1f;
                    if (In(2.5f, 2.9f) || In(9.4f, 10.75f) || In(10.75f, 11.7f) || In(12.6f, 13.2f)) move = -1f;
                    if (In(3.15f, 3.2f) || In(8.6f, 8.65f)) move = 1f;
                    bool Slash(float a) => At(a);
                    bool hop = At(5.9f) || At(7.55f) || At(10.75f) || At(11.7f);
                    input.Override(move, hop, In(5.9f, 6.25f) || In(7.55f, 7.95f) || In(10.75f, 11.1f) || In(11.7f, 12.0f), In(7.75f, 7.95f),
                        Slash(3.3f) || Slash(3.55f) || Slash(3.85f) || Slash(6.15f) || Slash(7.85f) || Slash(4.75f), At(8.7f), At(1.3f) || At(2.0f) || At(12.15f), At(13.4f), In(4.75f, 4.85f));
                    if (t > 16f) game.Exit();
                    return;
                }
                if (In(0.6f, 1.2f)) move = 1f;                       // run start, run
                if (In(1.6f, 1.75f)) move = 1f;                      // run again...
                if (In(1.75f, 2.0f)) move = -1f;                     // ...then reverse: turn
                if (At(2.6f)) jp = true; if (In(2.6f, 3.0f)) jh = true; // jump, apex, fall, land
                if (At(3.8f) || At(4.05f) || At(4.3f)) light = true; // 3-hit combo
                if (In(5.3f, 5.4f)) { up = true; light = At(5.3f); } // up-slash
                if (At(6.0f)) jp = true; if (In(6.0f, 6.4f)) jh = true;
                if (At(6.2f)) light = true;                          // air slash
                if (At(7.0f)) jp = true; if (In(7.0f, 7.4f)) jh = true;
                if (In(7.3f, 7.4f)) { down = true; light = At(7.3f); } // down-air
                if (In(8.0f, 12.0f)) move = -1f;                     // run to the left wall...
                if (At(11.0f)) jp = true; if (In(11.0f, 11.35f)) jh = true; // ...jump into it and slide
                if (At(11.85f)) jp = true; if (In(11.85f, 12.1f)) jh = true; // wall jump
                if (At(12.9f)) dash = true;
                if (At(13.3f) || At(13.45f) || At(13.6f)) light = true; // mashed combo
                if (At(14.4f)) { jp = true; } if (In(14.4f, 14.8f)) jh = true;
                input.Override(move, jp, jh, down, light, false, dash, false, up);

                var p = game.player;
                string anim = p.Animator.Current?.Name ?? "?";
                if (anim != lastAnim)
                {
                    trace.AppendLine($"{t:0.00} {anim,-10} state {p.Current} feet {p.Body.Feet.X:0},{p.Body.Feet.Y:0} vel {p.Body.Velocity.X:0},{p.Body.Velocity.Y:0} grounded {p.Body.Grounded} combo {p.ComboStep}");
                    lastAnim = anim; animSince = 0f;
                }
                animSince += dt;
            }

            private Vector2 showLedge; // the left end of a ledge with free air and floor before it
            /// <summary>--moves --ledge-show --record 9.5 --follow: a dash and a jump that just miss a ledge, then walking off it both ways.</summary>
            private void LedgeShow(GameInput input, float t)
            {
                bool At(float a) => t >= a && lastT < a;
                bool In(float a, float b) => t >= a && t < b;
                var map = game.map; var p = game.player;
                const int T = TileMap.TileSize;
                if (showLedge == Vector2.Zero)
                    for (int y = 6; y < map.Height - 3 && showLedge == Vector2.Zero; y++)
                    for (int x = 10; x < map.Width - 10 && showLedge == Vector2.Zero; x++)
                    {
                        bool Free(int ax, int ay) => map.Get(ax, ay) == TileKind.Empty;
                        bool good = map.Get(x, y) is TileKind.OneWay or TileKind.Solid;
                        for (int i = 0; i < 6 && good; i++) good = map.Get(x + i, y) != TileKind.Empty && Free(x + i, y - 1) && Free(x + i, y - 2) && Free(x + i, y - 3) && Free(x + i, y - 4);
                        for (int i = 1; i < 8 && good; i++) for (int j = -4; j < 4 && good; j++) good = Free(x - i, y + j);
                        if (good) showLedge = new Vector2(x * T, y * T);
                    }
                void Air(float dx, float under) { p.Body.Feet = showLedge + new Vector2(dx, under); p.Body.Velocity = Vector2.Zero; p.Body.Grounded = false; }
                float move = 0f;
                t -= 0.3f;
                if (At(0.5f)) Air(-75f, 14f);
                if (At(2.2f)) Air(-75f, 3f);
                if (At(3.8f)) { Air(-40f, 92f); p.Body.Velocity = new Vector2(0f, -1f); }
                if (In(3.8f, 4.5f)) move = 1f;
                if (At(5.4f)) Air(40f, -1f);
                if (In(5.7f, 6.3f)) move = -1f;                    // walks off
                if (At(7f)) Air(40f, -1f);
                if (In(7.3f, 7.62f)) move = -1f;                    // walks off and turns back at once
                if (In(7.62f, 8.3f)) move = 1f;
                input.Override(move, At(3.82f), In(3.82f, 4.4f), false, false, false, At(0.52f) || At(2.22f), false);
                lastT = t;
            }
            private float lastT;

            public void AfterDraw()
            {
                var p = game.player;
                string anim = p.Animator.Current?.Name ?? "?";
                string dir = AppContext.BaseDirectory;
                // Shoot each animation once, a little into it (mid-swing for attacks)
                float wait = p.Animator.Current != null ? MathF.Min(p.Animator.Current.Duration * 0.45f, 0.2f) : 0.1f;
                if (anim == lastAnim && !shot.Contains(anim) && animSince >= wait)
                {
                    shot.Add(anim);
                    game.renderer.SaveCanvas(System.IO.Path.Combine(dir, $"moves_{anim}.png"));
                    trace.AppendLine($"   shot {anim} frame {p.Animator.Frame} feet {p.Body.Feet.X:0},{p.Body.Feet.Y:0} facing {p.Facing}");
                }
                if (time > 15.5f && !climbTest && !dashTest && !crawlTest && !soulTest && !dodgeTest && !fxTest && !spamTest && !pushTest)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "moves_trace.txt"), trace.ToString());
                    game.Exit();
                }
            }
        }

        /// <summary>
        /// Run with --autoplay: a simple bot fights for a while, then stops so the hero dies.
        /// It saves what the window shows (autoplay_*.png next to the exe) and quits.
        /// Used to check a build without anyone at the keyboard.
        /// </summary>
        private sealed class AutoPlay
        {
            private readonly SoulGame game;
            private readonly float[] shots = { 3f, 6f, 9f, 12f, 15f, 20f, 25f, 30f };
            private int nextShot;
            private bool deathShot, boltShot, soulShot, pickShot;
            private int frame;

            public AutoPlay(SoulGame game) => this.game = game;

            public void Apply(GameInput input, float t)
            {
                frame++;
                if (game.args.Contains("--tour")) { Tour(input); return; }
                if (game.args.Contains("--duel")) { Duel(input); return; }
                if (game.args.Contains("--seraph")) { game.SeraphPlay(input); return; }
                if (game.args.Contains("--hall")) { game.HallPlay(input); return; }
                var p = game.player;
                float move = 0f; bool jp = false, jh = false, light = false, heavy = false, dash = false;
                bool god = game.args.Contains("--god");
                if ((t < 15f || god) && p.Alive)
                {
                    var target = game.enemies.Where(e => e.CanBeHit)
                        .OrderBy(e => Vector2.Distance(e.Body.Feet, p.Body.Feet)).FirstOrDefault();
                    if (target != null)
                    {
                        float dx = target.Body.Feet.X - p.Body.Feet.X;
                        float dy = target.Body.Feet.Y - p.Body.Feet.Y;
                        if (MathF.Abs(dx) > 34f) move = MathF.Sign(dx);
                        else if (p.Facing != MathF.Sign(dx)) move = MathF.Sign(dx);
                        if (MathF.Abs(dx) < 46f && MathF.Abs(dy) < 30f) { if (frame % 40 == 0) heavy = true; else if (frame % 8 == 0) light = true; }
                        if (dy < -40f && p.Body.Grounded && frame % 30 == 0) { jp = true; }
                        jh = dy < -40f;
                    }
                }
                bool soulKey = p.Soul != null && p.Soul.Ready && t < 15f &&
                               game.enemies.Count(e => e.CanBeHit && Vector2.Distance(e.Body.Feet, p.Body.Feet) < 120f) >= 2;
                input.Override(move, jp, jh, false, light, heavy, dash, soulKey);
            }

            // the same for the Broken Castle
            private static readonly (float X, float Row)[] CastleStops =
            {
                (18.5f, 28), (33, 24), (50, 24), (61, 21), (72, 24), (84, 20), (92, 20), (110, 16), (118, 20), (127, 24), (136, 20), (136, 28), (127, 32), (123, 36),
                (92.5f, 32), (100, 28), (107.5f, 32), (100, 40), (90, 40), (75, 36), (56, 36), (64, 40), (56.5f, 44), (49, 48), (56.5f, 52), (62, 56), (42, 56), (32.5f, 54), (20, 56),
                (9.5f, 52), (17, 48), (8, 44), (16.5f, 40), (8, 32), (4, 28), (24, 36),
                (62, 56), (84, 56), (87.5f, 53), (100, 51), (112.5f, 53), (124, 56), (129.5f, 52), (136.5f, 48), (129, 44), (137.5f, 40), (136, 36),
            };
            private (float X, float Row)[] Stops => game.runMap == "castle" ? CastleStops : AbbeyStops;

            // --tour: walks the hero over the big map from place to place (tiles: column, row of the floor), to watch the camera
            private static readonly (float X, float Row)[] AbbeyStops =
            {
                (17, 30), (24, 30), (30, 26), (36, 22), (43, 22), (46, 18), (52, 23), (62.5f, 24), (71.5f, 21), (76, 21), (82.7f, 19),
                (87, 23), (93, 23), (98, 27), (103, 27), (106.5f, 23), (116, 22), (109, 18), (116, 22), (106.5f, 23), (101, 27), (96, 31), (76, 33), (62, 37), (66, 41), (76, 44), (94.5f, 44), (96.9f, 40), (91, 37), (86.5f, 35), (91, 37), (94.5f, 44), (76, 44), (62, 44), (40, 42), (26, 41), (62, 44), (66, 41), (62, 37), (58, 33), (16, 30),
            };
            private int stop, still;
            private float dropDir;
            private readonly System.Text.StringBuilder tour = new();
            private void Tour(GameInput input)
            {
                var p = game.player;
                if (stop >= Stops.Length) { input.Override(0f, false, false, false, false, false, false, false); return; }
                var (tx, row) = Stops[stop];
                float dx = tx * 16f - p.Body.Feet.X, dy = row * 16f - p.Body.Feet.Y;
                if (MathF.Abs(dx) < 9f && MathF.Abs(dy) < 3f && p.Body.Grounded)
                {
                    tour.AppendLine($"{frame / 60f:0.0}s stop {stop} ({tx}, {row})"); stop++; still = 0;
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "tour.txt"), tour.ToString());
                    return;
                }
                still++;
                if (still > 900)
                {
                    // 15 s without getting there: note it and carry on from there
                    tour.AppendLine($"{frame / 60f:0.0}s COULD NOT REACH stop {stop} ({tx}, {row}) from ({p.Body.Feet.X / 16f:0.0}, {p.Body.Feet.Y / 16f:0.0})");
                    p.Body.Feet = new Vector2(tx * 16f, row * 16f - 1f); p.Body.Velocity = Vector2.Zero; still = 0;
                    return;
                }
                float move = MathF.Abs(dx) > 5f ? MathF.Sign(dx) : 0f;
                var map = game.map;
                // a solid ledge above: go round its end, jump there, and only steer onto it once the feet are above it
                if (dy < -6f && map.Get((int)tx, (int)row) == TileKind.Solid && map.Get((int)tx, (int)row + 1) == TileKind.Empty)
                {
                    int x0 = (int)tx, x1 = (int)tx;
                    while (x0 > 0 && map.Get(x0 - 1, (int)row) == TileKind.Solid && map.Get(x0 - 1, (int)row - 1) != TileKind.Solid) x0--;
                    while (x1 < map.Width - 1 && map.Get(x1 + 1, (int)row) == TileKind.Solid && map.Get(x1 + 1, (int)row - 1) != TileKind.Solid) x1++;
                    float hx = p.Body.Feet.X / 16f, left = x0 - 1.1f, right = x1 + 2.1f;
                    bool under = hx > x0 - 0.7f && hx < x1 + 1.7f, above = p.Body.Feet.Y < row * 16f - 2f;
                    float side = MathF.Abs(hx - left) < MathF.Abs(hx - right) && map.Get(x0 - 1, (int)row) != TileKind.Solid ? left : right;
                    if (!above)
                    {
                        float m = MathF.Abs(hx - side) > 0.25f ? MathF.Sign(side - hx) : 0f;
                        int fy = TileMap.ToTile(p.Body.Feet.Y + 2f);
                        bool edge = m != 0f && map.Get(TileMap.ToTile(p.Body.Feet.X + m * 10f), fy) == TileKind.Empty; // the floor ends here: jump across
                        bool go = p.Body.Grounded && !under && (MathF.Abs(hx - side) < 0.6f || edge) && still % 3 == 1;
                        if (!p.Body.Grounded && MathF.Abs(hx - side) <= 0.6f) m = 0f;
                        input.Override(m, go, true, false, false, false, false, false);
                        return;
                    }
                }
                // the place is below a solid floor: walk off its nearer end
                int ux = TileMap.ToTile(p.Body.Feet.X), uy = TileMap.ToTile(p.Body.Feet.Y + 2f);
                if (dropDir != 0f && dy > 20f) move = dropDir;
                if (!p.Body.Grounded || dy <= 20f) dropDir = 0f;
                else if (dropDir == 0f && map.Get(ux, uy) == TileKind.Solid)
                {
                    int a = ux, b = ux;
                    while (map.Get(a - 1, uy) == TileKind.Solid && map.Get(a - 1, uy - 1) == TileKind.Empty) a--;
                    while (map.Get(b + 1, uy) == TileKind.Solid && map.Get(b + 1, uy - 1) == TileKind.Empty) b++;
                    if (tx >= a - 0.5f && tx <= b + 1.5f) move = dropDir = tx - a < b + 1 - tx ? -1f : 1f;
                }
                bool climb = dy < -6f,
 jump = p.Body.Grounded && still % 3 == 1 && (climb && MathF.Abs(dx) < 112f || p.Body.WallContact != 0);
                bool drop = dy > 20f && MathF.Abs(dx) < 12f && p.Body.Grounded && still % 20 == 0;
                input.Override(move, jump || drop, !drop, drop, false, false, false, false);
            }

            // --duel: one Shieldbearer against a hero who tries the shield, waits for the swing, strikes back, and now and then pogoes
            private int duelStep, tries, round;
            private EnemyActor rival;
            private readonly System.Text.StringBuilder duel = new();
            private void Duel(GameInput input)
            {
                var p = game.player;
                if (rival == null)
                {
                    var d = GameData.Load<EnemyDataFile>("data/enemies.json").Enemies.First(e => e.Id == "shieldbearer");
                    if (game.map.Width > 60) p.Body.Feet = new Vector2(47 * 16, 33 * 16); // the abbey floor
                    game.SpawnEnemy(d, p.Body.Feet + new Vector2(185, 0));
                    rival = game.enemies[^1];
                    GameEvents.Hit += h => { duel.AppendLine($"{frame / 60f:0.0}s {(h.Target == p ? "HERO hit by" : "shieldbearer hit by")} {h.AttackId}, his health {rival.Health}"); Save(); };
                    GameEvents.Blocked += h => { duel.AppendLine($"{frame / 60f:0.0}s blocked {h.AttackId}"); Save(); tries++; };
                    void Save() => System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "duel.txt"), duel.ToString());
                }
                float dx = rival.Body.Feet.X - p.Body.Feet.X, gap = MathF.Abs(dx), move = 0f;
                int to = MathF.Sign(dx);
                bool light = false, jump = false, down = false, open = !rival.Guarded && rival.Alive;
                duelStep++;
                if (!rival.Alive || frame < 50) { input.Override(0f, false, false, false, false, false, false); return; }
                if (game.args.Contains("--spam"))
                {
                    // mashes the attack button in front of him the whole time
                    input.Override(gap > 36f ? to : (p.Facing != to ? to * 0.3f : 0f), false, false, false, frame % 6 == 0, false, false);
                    return;
                }
                bool swings = rival.Current == EnemyActor.State.Attack, danger = swings && rival.Animator.Frame < 8;
                if (round % 3 == 2 && !swings)
                {
                    // over his head and down on it
                    if (p.Body.Grounded) { move = gap > 62f ? to : 0f; if (gap <= 66f && duelStep > 20) { jump = true; duelStep = 0; } }
                    else { move = gap > 6f ? to : 0f; down = p.Body.Velocity.Y > -60f && gap < 22f; light = down && frame % 6 == 0; if (p.Body.Velocity.Y > 0f && p.Body.Feet.Y > rival.Body.Feet.Y - 20f) round++; }
                    input.Override(move, jump, true, down, light, false, false);
                    return;
                }
                if (danger) { move = gap < 80f ? -to : 0f; if (tries >= 2) { tries = 0; round++; } }
                else if (open) { move = gap > 36f ? to : 0f; light = gap < 48f && frame % 6 == 0 && p.Facing == to; }
                else if (tries < 2) { move = gap > 38f ? to : 0f; light = gap < 46f && frame % 26 == 0 && p.Facing == to; }
                // else: stands and waits for him to come
                if (move == 0f && p.Facing != to) move = to * 0.3f;
                input.Override(move, false, false, false, light, false, false);
            }

            private float soundPeak;
            public void AfterPresent(float t)
            {
                soundPeak = MathF.Max(soundPeak, game.sound.Peak);
                var bb = game.GraphicsDevice.Presenter.BackBuffer;
                string dir = AppContext.BaseDirectory;
                if (nextShot < shots.Length && t >= shots[nextShot])
                {
                    game.renderer.SaveTexture(bb, System.IO.Path.Combine(dir, $"autoplay_{nextShot}.png"));
                    nextShot++;
                }
                if (!soulShot && game.player.Soul != null && game.player.Soul.IsLuring && game.player.Soul.LureLeft < 2.5f)
                {
                    game.renderer.SaveTexture(bb, System.IO.Path.Combine(dir, "autoplay_soul.png"));
                    soulShot = true;
                }
                if (!pickShot && game.offer != null && game.offerTime > 0.5f)
                {
                    game.renderer.SaveTexture(bb, System.IO.Path.Combine(dir, "autoplay_pick.png"));
                    pickShot = true;
                }
                if (!boltShot && game.projectiles.Active.Any(p => p.Age > 0.4f))
                {
                    game.renderer.SaveTexture(bb, System.IO.Path.Combine(dir, "autoplay_bolt.png"));
                    boltShot = true;
                }
                if (!deathShot && game.deathTimer > 3f)
                {
                    game.renderer.SaveTexture(bb, System.IO.Path.Combine(dir, "autoplay_death.png"));
                    deathShot = true;
                }
                bool god = game.args.Contains("--god");
                if (((deathShot || god) && nextShot >= shots.Length && !game.args.Contains("--tour")) || t > 60f && !game.Recording && !game.args.Contains("--tour") || stop >= Stops.Length)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "sound_report.txt"),
                        $"output: {game.sound.Output}\npeak {soundPeak:0.00}\nmissing: {string.Join(", ", game.sound.Missing)}\n" + string.Join("\n", game.sound.Played.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "autoplay_result.txt"),
                        $"time {t:0.0} wave {game.waves.Wave} {game.waves.Current} kills {game.kills} boons {string.Join("+", game.upgrades.Taken.Select(u => u.Id))} maxhp {game.player.Data.MaxHealth} speed {game.player.Data.RunSpeed:0} bolts {game.projectiles.TotalFired} health {game.player.Health} alive {game.player.Alive} contactHits {game.contactHits} enemies {game.enemies.Count}");
                    game.Exit();
                }
            }
        }
    }
}