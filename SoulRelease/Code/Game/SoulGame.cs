using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using SoulRelease.Presentation;
using SoulRelease.Waves;
using Stride.Core.Mathematics;
using Stride.Games;
using Stride.Graphics;

namespace SoulRelease.Game
{
    /// <summary>
    /// Entry point of the game: loads data and art, runs the update loop and draws everything.
    /// Kept thin on purpose; real logic lives in the Player, Enemies, Combat ... folders.
    /// </summary>
    public sealed class SoulGame : Stride.Engine.Game
    {
        private readonly string[] args;

        private GameInput input;
        private PixelRenderer renderer;
        private SpriteLibrary library;
        private ArenaArt arenaArt;

        private TileMap map;
        private PlayerController player;
        private readonly List<EnemyActor> enemies = new();
        private bool debugDraw;
        private EnemyDataFile enemyFile;
        private PracticeSpawner spawner;
        private int kills;
        private float deathTimer;

        private AutoPlay autoPlay;

        public SoulGame(string[] args)
        {
            this.args = args ?? Array.Empty<string>();
            GraphicsDeviceManager.PreferredBackBufferWidth = 1280;
            GraphicsDeviceManager.PreferredBackBufferHeight = 720;
            GraphicsDeviceManager.PreferredColorSpace = ColorSpace.Gamma; // pixel art colours as painted
            GraphicsDeviceManager.PreferredBackBufferFormat = PixelFormat.R8G8B8A8_UNorm;
            GraphicsDeviceManager.SynchronizeWithVerticalRetrace = true;
        }

        protected override void BeginRun()
        {
            base.BeginRun();

            // Stride's default game settings switch to Linear colour space (sRGB back buffer), which
            // washes out pixel art. Force Gamma + a plain UNorm back buffer here, after the settings load.
            GraphicsDeviceManager.PreferredColorSpace = ColorSpace.Gamma;
            GraphicsDeviceManager.PreferredBackBufferFormat = PixelFormat.R8G8B8A8_UNorm;
            GraphicsDeviceManager.ApplyChanges();
            Window.Title = "Soul Release";
            Window.AllowUserResizing = true;
            IsMouseVisible = true;

            GameData.Init();
            input = new GameInput(Input);
            renderer = new PixelRenderer(GraphicsDevice);
            library = new SpriteLibrary(GraphicsDevice);
            arenaArt = new ArenaArt(GraphicsDevice);

            if (args.Contains("--autoplay")) autoPlay = new AutoPlay(this);
            StartRun();
        }

        /// <summary>(Re)builds the arena, player and enemies from the data files.</summary>
        private void StartRun()
        {
            GameEvents.Clear();
            map = TileMap.Load(GameData.PathOf("levels/arena.txt"));

            var playerData = GameData.Load<PlayerData>("data/player.json");
            var spawn = map.FindMarker('P', new Vector2(map.PixelWidth / 2, map.PixelHeight - 32));
            player = new PlayerController(playerData, library.LoadSet(playerData.Sprites), spawn);

            enemies.Clear();
            enemyFile = GameData.Load<EnemyDataFile>("data/enemies.json");
            foreach (var (id, feet) in map.Markers)
            {
                var data = enemyFile.Enemies.FirstOrDefault(e => e.Marker == id.ToString());
                if (data != null) SpawnEnemy(data, feet);
            }
            spawner = new PracticeSpawner(GameData.Load<PracticeSpawnerData>("data/spawner.json"), map);
            kills = 0;
            deathTimer = 0f;
            ScreenShake.Reset();

            GameEvents.EnemyDied += _ => kills++;
            GameEvents.PlayerHurt += _ => ScreenShake.Add(4f);
            GameEvents.PlayerDied += () => ScreenShake.Add(6f);
            GameEvents.Hit += hit =>
            {
                if (hit.Attacker == player) ScreenShake.Add(hit.Damage >= 3 ? 3f : 1.5f);
            };
        }

        private void SpawnEnemy(EnemyData data, Vector2 feet)
        {
            enemies.Add(new EnemyActor(data, library.LoadSet(data.Sprites), feet));
        }

        protected override void Update(GameTime gameTime)
        {
            base.Update(gameTime);
            input.Update();
            autoPlay?.Apply(input, (float)gameTime.Total.TotalSeconds);

            if (input.QuitPressed) { Exit(); return; }
            if (input.DebugTogglePressed) debugDraw = !debugDraw;
            if (input.RestartPressed) StartRun();
            if (input.FullscreenTogglePressed)
            {
                GraphicsDeviceManager.IsFullScreen = !GraphicsDeviceManager.IsFullScreen;
                GraphicsDeviceManager.ApplyChanges();
            }

            GameClock.Tick((float)gameTime.Elapsed.TotalSeconds);
            float dt = GameClock.Delta;

            ScreenShake.Update(GameClock.RawDelta);

            player.Update(input, map, enemies.Cast<IHittable>(), dt);
            foreach (var e in enemies) e.Update(map, player, dt);
            EnemyActor.Separate(enemies, dt);
            enemies.RemoveAll(e => e.Remove);

            if (player.Alive)
            {
                var spawnAt = spawner.Update(dt, enemies.Count(e => e.Alive), kills, player.Body.Feet);
                var data = enemyFile.Enemies.FirstOrDefault(e => e.Id == spawner.EnemyId);
                if (spawnAt.HasValue && data != null) SpawnEnemy(data, spawnAt.Value);
            }
            else deathTimer += dt;
        }

        protected override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);

            renderer.BeginCanvas(GraphicsContext, new Color(14, 12, 24));
            arenaArt.Draw(renderer, map);
            foreach (var e in enemies) e.Draw(renderer);
            player.Draw(renderer);
            if (debugDraw) DrawDebug();
            DrawHud(gameTime);
            renderer.EndCanvas();

            renderer.Present(GraphicsDevice.Presenter.BackBuffer, null); // no depth buffer: it would hide the 2D quad
            autoPlay?.AfterPresent((float)gameTime.Total.TotalSeconds);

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

        private void DrawHud(GameTime gameTime)
        {
            // Hearts
            for (int i = 0; i < player.Data.MaxHealth; i++)
                DrawHeart(22 + i * 10, 8, i < player.Health);

            string k = $"SLAIN {kills}";
            renderer.Text(k, PixelRenderer.Width - 22 - PixelRenderer.TextWidth(k, 2), 8, new Color(214, 180, 110), 2);

            renderer.Text("A/D MOVE  SPACE JUMP  S+SPACE DROP  J SLASH  I HEAVY  SHIFT DASH  F1 HITBOXES  R RESTART",
                22, PixelRenderer.Height - 7, new Color(110, 100, 100));

            if (!player.Alive && deathTimer > 0.8f)
            {
                byte a = (byte)(Math.Clamp((deathTimer - 0.8f) / 1.2f, 0f, 1f) * 110);
                renderer.FillRect(0, 0, PixelRenderer.Width, PixelRenderer.Height, new Color(0, 0, 0, (int)a));
                if (deathTimer > 1.4f)
                {
                    const string died = "YOU DIED";
                    renderer.Text(died, (PixelRenderer.Width - PixelRenderer.TextWidth(died, 6)) / 2, 130, new Color(150, 30, 30), 6);
                    string sub = $"SLAIN {kills}   -   PRESS R TO RISE AGAIN";
                    renderer.Text(sub, (PixelRenderer.Width - PixelRenderer.TextWidth(sub, 2)) / 2, 180, new Color(200, 180, 150), 2);
                }
            }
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
                renderer.FillRect(e.Body.Feet.X - 1, e.Body.Feet.Y - 1, 3, 3, Color.White);
                renderer.Text($"{e.Data.Name} {Math.Max(0, e.Health)}/{e.Data.MaxHealth} {e.Current}", e.Hurtbox.X - 8, e.Hurtbox.Y - 16, hurtColor);
                if (e.Attack != null)
                    renderer.OutlineRect(e.Attack.HitboxAt(e.Body.Feet, e.Facing), e.Attack.IsActiveOnFrame(e.Animator.Frame) ? hitColor : new Color(110, 40, 40));
            }

            renderer.Text($"{player.Current} {player.Animator.Current?.Name} F{player.Animator.Frame}  " +
                          $"V {player.Body.Velocity.X:0} {player.Body.Velocity.Y:0}  {(player.Body.Grounded ? "GROUND" : "AIR")}",
                22, 12, bodyColor);
        }

        protected override void Destroy()
        {
            renderer?.Dispose();
            library?.Dispose();
            arenaArt?.Dispose();
            base.Destroy();
        }

        // ------------------------------------------------------------------ automated test run

        /// <summary>
        /// Run with --autoplay: a simple bot fights for a while, then stops so the hero dies.
        /// It saves what the window shows (autoplay_*.png next to the exe) and quits.
        /// Used to check a build without anyone at the keyboard.
        /// </summary>
        private sealed class AutoPlay
        {
            private readonly SoulGame game;
            private readonly float[] shots = { 2.5f, 5f, 8f, 11f, 14f };
            private int nextShot;
            private bool deathShot;
            private int frame;

            public AutoPlay(SoulGame game) => this.game = game;

            public void Apply(GameInput input, float t)
            {
                frame++;
                var p = game.player;
                float move = 0f; bool jp = false, jh = false, light = false, heavy = false, dash = false;
                if (t < 15f && p.Alive)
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
                input.Override(move, jp, jh, false, light, heavy, dash);
            }

            public void AfterPresent(float t)
            {
                var bb = game.GraphicsDevice.Presenter.BackBuffer;
                string dir = AppContext.BaseDirectory;
                if (nextShot < shots.Length && t >= shots[nextShot])
                {
                    game.renderer.SaveTexture(bb, System.IO.Path.Combine(dir, $"autoplay_{nextShot}.png"));
                    nextShot++;
                }
                if (!deathShot && game.deathTimer > 3f)
                {
                    game.renderer.SaveTexture(bb, System.IO.Path.Combine(dir, "autoplay_death.png"));
                    deathShot = true;
                }
                if ((deathShot && nextShot >= shots.Length) || t > 60f)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "autoplay_result.txt"),
                        $"time {t:0.0} kills {game.kills} health {game.player.Health} alive {game.player.Alive} enemies {game.enemies.Count}");
                    game.Exit();
                }
            }
        }
    }
}