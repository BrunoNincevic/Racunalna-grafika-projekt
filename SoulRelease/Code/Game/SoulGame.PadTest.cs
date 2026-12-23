using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Player;
using Stride.Input;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --pad-test: plays with a pretend PS5 controller, fed the raw signals the real one sends
        /// (menu, every action, pause), and writes pad_test.txt.
        /// Add --offscreen to keep the window out of the way. Also lists the real controllers it sees.
        /// </summary>
        private sealed class PadTest
        {
            private readonly SoulGame game;
            private readonly FakePad pad;
            private readonly StringBuilder log = new();
            private readonly IEnumerator<float> script;
            private float wait;
            private int failed;

            public PadTest(SoulGame game)
            {
                this.game = game;
                var source = new FakeSource();
                pad = source.Pad = new FakePad(game.Input, new FakeDualSense(source));
                game.Input.Sources.Add(source);
                script = Run().GetEnumerator();
            }

            public void Step(float dt)
            {
                wait -= MathF.Min(dt, 1f / 30f); // a slow frame (saving a picture) must not skip ahead
                if (wait > 0f) return;
                if (script.MoveNext()) { wait = script.Current; return; }
                log.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "pad_test.txt"), log.ToString());
                game.Exit();
            }

            private void Check(string what, bool ok)
            {
                if (!ok) failed++;
                log.AppendLine($"{(ok ? "ok  " : "FAIL")} {what}");
            }

            private void Shot(string name) => game.renderer.SaveTexture(game.GraphicsDevice.Presenter.BackBuffer, Path.Combine(AppContext.BaseDirectory, name));
            private void Set(GamePadButton b, bool down) => pad.Raw.Set(b, down);
            private void Stick(float x, float y) { pad.Raw.Axis(0, x); pad.Raw.Axis(1, -y); } // the pad reports down as positive

            private IEnumerable<float> Run()
            {
                const float Tap = 0.06f, Settle = 1.0f;
                yield return 1f;
                foreach (var g in game.Input.GamePads.Where(g => g != pad)) log.AppendLine($"real controller: {g.Name} {g.ProductId}");
                foreach (var g in game.Input.GameControllers) log.AppendLine($"not understood: {g.Name} {g.ProductId}");

                Set(GamePadButton.PadRight, true); yield return Tap; Set(GamePadButton.PadRight, false); yield return Tap;
                Check("menu: d-pad right on FIGHT picks wave 5, the first boss", game.mapIndex == 0 && game.startWave == 5);
                Shot("pad_wave.png");
                Set(GamePadButton.PadLeft, true); yield return Tap; Set(GamePadButton.PadLeft, false); yield return Tap;
                Check("menu: d-pad left goes back to wave 1", game.startWave == 1);
                Set(GamePadButton.PadDown, true); yield return Tap; Set(GamePadButton.PadDown, false); yield return Tap;
                Check("menu: d-pad down moves to MAP", game.menuChoice == 1);
                Set(GamePadButton.PadRight, true); yield return Tap; Set(GamePadButton.PadRight, false); yield return Tap;
                Check("menu: d-pad right changes the map", game.mapIndex == 1);
                Set(GamePadButton.PadLeft, true); yield return Tap; Set(GamePadButton.PadLeft, false); yield return Tap;
                Check("menu: d-pad left changes it back", game.mapIndex == 0);
                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false); yield return Tap;
                Check("menu: confirm on MAP does nothing", game.mapIndex == 0 && game.inMenu);
                Set(GamePadButton.PadDown, true); yield return Tap; Set(GamePadButton.PadDown, false); yield return Tap;
                Set(GamePadButton.PadRight, true); yield return Tap; Set(GamePadButton.PadRight, false); yield return Tap;
                Check("menu: d-pad right on HERO picks the next hero", game.menuChoice == 2 && game.heroIndex == 1 && game.sound.User.Hero == game.heroes[1].Skin);
                Shot("pad_hero.png");
                Set(GamePadButton.PadLeft, true); yield return Tap; Set(GamePadButton.PadLeft, false); yield return Tap;
                Check("menu: d-pad left picks the first one again", game.heroIndex == 0);
                Shot("pad_hero_0.png");
                Set(GamePadButton.PadUp, true); yield return Tap; Set(GamePadButton.PadUp, false); yield return Tap;
                Stick(0, 1); yield return 0.4f;
                Check("menu: stick up moves once, not every frame", game.menuChoice == 0);
                Stick(0, 0); yield return Tap;
                // up from FIGHT wraps round to QUIT, once more is SCREEN SHAKE
                for (int i = 0; i < 2; i++) { Set(GamePadButton.PadUp, true); yield return Tap; Set(GamePadButton.PadUp, false); yield return Tap; }
                bool shakeWas = game.ShakeOn;
                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false); yield return Tap;
                Check("menu: confirm on SCREEN SHAKE changes nothing", game.menuChoice == 5 && game.ShakeOn == shakeWas && game.inMenu);
                Set(GamePadButton.PadRight, true); yield return Tap; Set(GamePadButton.PadRight, false); yield return Tap;
                Check("menu: left / right switches the screen shake", game.ShakeOn != shakeWas);
                Shot("pad_menu.png");
                Set(GamePadButton.PadLeft, true); yield return Tap; Set(GamePadButton.PadLeft, false); yield return Tap;
                for (int i = 0; i < 2; i++) { Set(GamePadButton.PadDown, true); yield return Tap; Set(GamePadButton.PadDown, false); yield return Tap; }
                Check("menu: back on FIGHT, shake as it was", game.menuChoice == 0 && game.ShakeOn == shakeWas);
                int Light() => game.player.Data.Attacks["light"].Damage; int Heavy() => game.player.Data.Attacks["heavy"].Damage;
                int light = Light(), heavy = Heavy();
                for (int i = 0; i < 2; i++) { Set(GamePadButton.PadRight, true); yield return Tap; Set(GamePadButton.PadRight, false); yield return Tap; }
                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false); yield return 0.3f;
                Check($"wave 10 from the menu: two light boons and a heavy one (light {light} to {Light()}, heavy {heavy} to {Heavy()})",
                    !game.inMenu && game.waves.Wave == 10 && Light() == light + 2 && Heavy() == heavy + 2 && game.upgrades.Taken.Count == 3);
                yield return 1f;
                Shot("pad_wave10.png");
                game.startWave = 1; game.inMenu = true; game.StartRun(); yield return 0.3f;
                Check("wave 1 has none of them", Light() == light && Heavy() == heavy && game.upgrades.Taken.Count == 0);

                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false); yield return 0.3f;
                Check("menu: confirm starts the fight", !game.inMenu);

                var p = game.player;
                float x = p.Body.Feet.X;
                Stick(1, 0); yield return 0.4f;
                Check("stick right runs right", p.Body.Feet.X > x + 20f);
                Stick(0, 0); Set(GamePadButton.PadLeft, true); x = p.Body.Feet.X; yield return 0.4f;
                Check("d-pad left runs left", p.Body.Feet.X < x - 20f);
                Set(GamePadButton.PadLeft, false); yield return 0.3f;

                Set(GamePadButton.A, true); yield return 0.1f;
                Check("A / cross jumps", !p.Body.Grounded && p.Body.Velocity.Y < 0f);
                Stick(0, -1); Set(GamePadButton.X, true); yield return Tap;
                Check("down + X in the air does the down slash", p.Current == PlayerController.State.Attack && p.Attack?.Data.Id.Contains("down", StringComparison.OrdinalIgnoreCase) == true);
                Set(GamePadButton.A, false); Set(GamePadButton.X, false); Stick(0, 0); yield return Settle;

                Set(GamePadButton.X, true); yield return Tap;
                Check("X / square slashes", p.Current == PlayerController.State.Attack);
                Set(GamePadButton.X, false); yield return Settle;
                Stick(0, 1); Set(GamePadButton.X, true); yield return Tap;
                Check("up + X slashes upward", p.Current == PlayerController.State.Attack && p.Attack?.Data.Id.Contains("up", StringComparison.OrdinalIgnoreCase) == true);
                Set(GamePadButton.X, false); Stick(0, 0); yield return Settle;
                Set(GamePadButton.Y, true); yield return Tap;
                Check("Y / triangle does the heavy attack", p.Current == PlayerController.State.Attack && p.Attack?.Data.Id.Contains("heavy", StringComparison.OrdinalIgnoreCase) == true);
                Set(GamePadButton.Y, false); yield return 1.3f;
                Set(GamePadButton.B, true); yield return Tap;
                Check("B / circle dashes", p.Current == PlayerController.State.Dash);
                Set(GamePadButton.B, false); yield return Settle;
                pad.Raw.Axis(4, 1f); yield return Tap;
                Check("right trigger dashes", p.Current == PlayerController.State.Dash);
                pad.Raw.Axis(4, -1f); yield return Settle;
                Shot("pad_hud.png");

                Set(GamePadButton.Start, true); yield return Tap; Set(GamePadButton.Start, false); yield return Tap;
                Check("options pauses", game.paused);
                float t0 = GameClock.Time; yield return 0.3f;
                Check("the fight stands still while paused", GameClock.Time == t0);
                int musicWas = game.sound.User.Music, down = musicWas > 0 ? -1 : 1;
                for (int i = 0; i < 3; i++) { Set(GamePadButton.PadDown, true); yield return Tap; Set(GamePadButton.PadDown, false); yield return Tap; }
                var change = down < 0 ? GamePadButton.PadLeft : GamePadButton.PadRight;
                Set(change, true); yield return Tap; Set(change, false); yield return Tap;
                Check("left / right changes the music volume", game.sound.User.Music == musicWas + down);
                Shot("pad_pause.png");
                game.sound.ChangeVolume(musicOne: true, -down);
                for (int i = 0; i < 2; i++) { Set(GamePadButton.PadDown, true); yield return Tap; Set(GamePadButton.PadDown, false); yield return Tap; }
                shakeWas = game.ShakeOn;
                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false); yield return Tap;
                Check("pause: confirm on SCREEN SHAKE changes nothing and stays paused", game.paused && game.ShakeOn == shakeWas);
                Set(GamePadButton.PadRight, true); yield return Tap; Set(GamePadButton.PadRight, false); yield return Tap;
                Check("pause: left / right switches the screen shake", game.ShakeOn != shakeWas);
                Set(GamePadButton.PadLeft, true); yield return Tap; Set(GamePadButton.PadLeft, false); yield return Tap;
                for (int i = 0; i < 5; i++) { Set(GamePadButton.PadUp, true); yield return Tap; Set(GamePadButton.PadUp, false); yield return Tap; }
                Set(GamePadButton.A, true); yield return Tap;
                Check("confirm on RESUME resumes", !game.paused);
                Check($"resuming does not also jump (state {p.Current}, vy {p.Body.Velocity.Y:0})", p.Body.Grounded || p.Current == PlayerController.State.Hurt); // an enemy may bump him
                Set(GamePadButton.A, false); yield return 0.2f;

                Set(GamePadButton.LeftShoulder, true); yield return Tap;
                Check("L1 releases the soul", p.Current == PlayerController.State.SoulCast);
                Set(GamePadButton.LeftShoulder, false); yield return Settle;

                // the boon screen: move one window to the right, take it
                for (int i = 0; i < 400 && game.offer == null; i++)
                {
                    foreach (var e in game.enemies.ToList()) if (e.CanBeHit) e.TakeHit(new HitInfo(p, e, "test", 999, e.Hurtbox.Center), default);
                    yield return 0.1f;
                }
                Check("boons: offered once the wave is cleared", game.offer?.Count == 3);
                yield return 0.6f;
                Set(GamePadButton.PadRight, true); yield return Tap; Set(GamePadButton.PadRight, false); yield return Tap;
                Check("boons: d-pad right moves to the next window, with a chime", game.selected == 2 && game.sound.Played.ContainsKey("boon_move"));
                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false);
                Check("boons: confirm takes it, with a bell", game.upgrades.Taken.Count == 1 && game.takeTime >= 0f && game.sound.Played.ContainsKey("boon"));
                yield return 0.9f;
                Check("boons: the fight goes on afterwards", game.offer == null && !GameClock.Paused);

                Set(GamePadButton.Start, true); yield return Tap; Set(GamePadButton.Start, false); yield return Tap;
                for (int i = 0; i < 2; i++) { Set(GamePadButton.PadDown, true); yield return Tap; Set(GamePadButton.PadDown, false); yield return Tap; }
                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false); yield return Tap;
                Check("pause > MAIN MENU goes back to the menu", game.inMenu && !game.paused);

                // the keyboard's R: nothing in a fight (it sits next to E), rises again once dead
                var fakeKeys = new InputSourceSimulated(); game.Input.Sources.Add(fakeKeys);
                var keys = fakeKeys.AddKeyboard();
                keys.Priority = 10000; fakeKeys.AddKeyboard(); // only the first keyboard is listened to; adding one more makes the engine sort them again
                keys.SimulateDown(Keys.S); yield return Tap; keys.SimulateUp(Keys.S); yield return Tap;
                Check("the pretend keyboard is heard (S moves down in the menu)", game.menuChoice == 1);
                keys.SimulateDown(Keys.W); yield return Tap; keys.SimulateUp(Keys.W); yield return Tap;
                Set(GamePadButton.A, true); yield return Tap; Set(GamePadButton.A, false); yield return Settle;
                var fighter = game.player;
                keys.SimulateDown(Keys.R); yield return Tap; keys.SimulateUp(Keys.R); yield return Tap;
                Check("R in a fight does not restart", !game.inMenu && game.player == fighter && fighter.Alive);
                keys.SimulateDown(Keys.Escape); yield return Tap; keys.SimulateUp(Keys.Escape); yield return Tap;
                Check("Esc in a fight pauses", game.paused && !game.inMenu && game.player == fighter);
                Shot("pad_pause_keys.png");
                keys.SimulateDown(Keys.Escape); yield return Tap; keys.SimulateUp(Keys.Escape); yield return Tap;
                Check("Esc again resumes the same fight", !game.paused && !game.inMenu && game.player == fighter);
                fighter.TakeHit(new HitInfo(game, fighter, "test", 999, fighter.Body.Feet), default); yield return 2f;
                Check("the hero is dead", !fighter.Alive && game.player == fighter);
                keys.SimulateDown(Keys.R); yield return Tap; keys.SimulateUp(Keys.R); yield return Tap;
                Check("R after dying rises again", game.player != fighter && game.player.Alive);
                fighter = game.player;
                fighter.TakeHit(new HitInfo(game, fighter, "test", 999, fighter.Body.Feet), default); yield return 2f;
                keys.SimulateDown(Keys.Escape); yield return Tap; keys.SimulateUp(Keys.Escape); yield return Tap;
                Check("Esc after dying goes to the menu", game.inMenu);
            }
        }

        private sealed class FakeSource : InputSourceBase
        {
            public FakePad Pad;
            public override void Initialize(InputManager inputManager) => RegisterDevice(Pad);
        }

        /// <summary>Sends what a DualSense sends over USB: button numbers, axes and the d-pad hat.</summary>
        private sealed class FakeDualSense : GameControllerDeviceBase
        {
            private static readonly GamePadButton[] Order =
            {
                GamePadButton.X, GamePadButton.A, GamePadButton.B, GamePadButton.Y, // square, cross, circle, triangle
                GamePadButton.LeftShoulder, GamePadButton.RightShoulder, GamePadButton.None, GamePadButton.None, GamePadButton.Back, GamePadButton.Start,
            };
            public FakeDualSense(IInputSource source)
            {
                Source = source;
                ButtonInfos = Enumerable.Range(0, 15).Select(_ => new GameControllerButtonInfo()).ToList();
                AxisInfos = Enumerable.Range(0, 6).Select(_ => new GameControllerAxisInfo()).ToList();
                DirectionInfos = new List<GameControllerDirectionInfo> { new() };
                InitializeButtonStates();
                Axis(3, -1f); Axis(4, -1f); // triggers at rest
            }
            public override string Name => "Pretend DualSense";
            public override Guid Id { get; } = Guid.NewGuid();
            public override Guid ProductId { get; } = new("0ce6054c-0000-0000-0000-504944564944");
            public override IInputSource Source { get; }
            public override IReadOnlyList<GameControllerButtonInfo> ButtonInfos { get; }
            public override IReadOnlyList<GameControllerAxisInfo> AxisInfos { get; }
            public override IReadOnlyList<GameControllerDirectionInfo> DirectionInfos { get; }
            public void Axis(int index, float value) => HandleAxis(index, value);
            public void Set(GamePadButton b, bool down)
            {
                if (b == GamePadButton.PadDown) HandleDirection(0, down ? Direction.Down : Direction.None);
                else if (b == GamePadButton.PadLeft) HandleDirection(0, down ? Direction.Left : Direction.None);
                else if (b == GamePadButton.PadUp) HandleDirection(0, down ? Direction.Up : Direction.None);
                else if (b == GamePadButton.PadRight) HandleDirection(0, down ? Direction.Right : Direction.None);
                else HandleButton(Array.IndexOf(Order, b), down);
            }
        }

        private sealed class FakePad : GamePadFromLayout
        {
            public readonly FakeDualSense Raw;
            public FakePad(InputManager input, FakeDualSense raw) : base(input, raw, GamePadLayouts.FindLayout(raw.Source, raw)) => Raw = raw;
            public override string Name => Raw.Name;
            public override Guid Id => Raw.Id;
            public override Guid ProductId => Raw.ProductId;
            public override IInputSource Source => Raw.Source;
            public override void SetVibration(float smallLeft, float smallRight, float largeLeft, float largeRight) { }
        }
    }
}
