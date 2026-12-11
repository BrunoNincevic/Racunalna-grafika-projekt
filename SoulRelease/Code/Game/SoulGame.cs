using System;
using System.Collections.Generic;
using System.Linq;
using SoulRelease.Combat;
using SoulRelease.Data;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using SoulRelease.Presentation;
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
            var enemyFile = GameData.Load<EnemyDataFile>("data/enemies.json");
            foreach (var (id, feet) in map.Markers)
            {
                var data = enemyFile.Enemies.FirstOrDefault(e => e.Marker == id.ToString());
                if (data != null) enemies.Add(new EnemyActor(data, library.LoadSet(data.Sprites), feet));
            }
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

            player.Update(input, map, enemies.Cast<IHittable>(), dt);
            foreach (var e in enemies) e.Update(map, player.Body.Feet, dt);
        }

        protected override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);

            renderer.BeginCanvas(GraphicsContext, new Color(14, 12, 24));
            arenaArt.Draw(renderer, map);
            foreach (var e in enemies) e.Draw(renderer);
            player.Draw(renderer);
            if (debugDraw || autoPlay != null) DrawDebug();
            DrawHud(gameTime);
            renderer.EndCanvas();

            autoPlay?.AfterDraw(renderer, (float)gameTime.Total.TotalSeconds);
            renderer.Present(GraphicsDevice.Presenter.BackBuffer, null); // no depth buffer: it would hide the 2D quad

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
            renderer.Text("A/D MOVE  SPACE JUMP  S+SPACE DROP  J SLASH  I HEAVY  L DASH  F1 HITBOXES  R RESTART  F11 FULLSCREEN",
                22, 4, new Color(150, 140, 130));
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
                renderer.Text($"{e.Data.Name} {Math.Max(0, e.Health)}/{e.Data.MaxHealth}", e.Hurtbox.X - 8, e.Hurtbox.Y - 10, hurtColor);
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
        /// Run with --autoplay to play a short scripted sequence, save screenshots to the exe folder
        /// (autoplay_*.png) and quit. Used to check a build without anyone at the keyboard.
        /// </summary>
        private sealed class AutoPlay
        {
            private readonly SoulGame game;
            private readonly float[] shots = { 0.8f, 1.9f, 2.55f, 3.35f, 4.6f, 5.6f };
            private int nextShot;

            public AutoPlay(SoulGame game) => this.game = game;

            public void Apply(GameInput input, float t)
            {
                // time window -> actions
                float move = 0f; bool jp = false, jh = false, down = false, light = false, heavy = false, dash = false;
                if (t > 0.5f && t < 1.6f) move = 1f;                           // run right to the ghoul
                if (t > 1.6f && t < 1.635f) light = true;                       // slash
                if (t > 1.9f && t < 1.935f) light = true;                       // combo slash
                if (t > 2.3f && t < 2.335f) heavy = true;                       // heavy
                if (t > 3.0f && t < 3.6f) move = -1f;                          // turn and run left
                if (t > 3.1f && t < 3.135f) jp = true;
                if (t > 3.1f && t < 3.5f) jh = true;                           // full jump
                if (t > 3.6f && t < 3.635f) dash = true;                        // dash
                if (t > 4.2f && t < 4.9f) move = -1f;
                input.Override(move, jp, jh, down, light, heavy, dash);
            }

            public void AfterDraw(PixelRenderer r, float t)
            {
                if (nextShot < shots.Length && t >= shots[nextShot])
                {
                    r.SaveCanvas(System.IO.Path.Combine(AppContext.BaseDirectory, $"autoplay_{nextShot}.png"));
                    nextShot++;
                }
                if (nextShot >= shots.Length) game.Exit();
            }
        }
    }
}
