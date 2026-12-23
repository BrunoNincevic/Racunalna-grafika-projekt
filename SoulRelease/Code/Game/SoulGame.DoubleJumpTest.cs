using System;
using System.IO;
using System.Text;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>The floor with the most free air above it (7 tiles wide), for showing and measuring high jumps.</summary>
        private Vector2 OpenAir(out int tiles)
        {
            var best = Vector2.Zero; tiles = 0;
            for (int y = 4; y < map.Height - 1; y++)
            for (int x = 6; x < map.Width - 6; x++)
            {
                bool floor = true;
                for (int i = -3; i <= 3 && floor; i++) floor = map.Get(x + i, y) is TileKind.Solid or TileKind.OneWay && map.Get(x + i, y - 1) == TileKind.Empty;
                if (!floor) continue;
                int free = 0;
                for (bool clear = true; clear && y - free - 1 >= 0; free += clear ? 1 : 0)
                    for (int i = -3; i <= 3 && clear; i++) clear = map.Get(x + i, y - free - 1) == TileKind.Empty;
                if (free > tiles) { tiles = free; best = new Vector2(x * TileMap.TileSize + 8f, y * TileMap.TileSize); }
            }
            return best;
        }

        /// <summary>--moves --double-jump-test --map castle: how high both jumps reach, and when the second one may and may not happen. Writes double_jump_test.txt.</summary>
        private void DoubleJumpTest()
        {
            const float dt = 1f / 60f;
            StartRun();
            enemies.Clear();
            var spot = OpenAir(out int tiles);
            var log = new StringBuilder($"free air: {tiles} tiles at {spot.X:0},{spot.Y:0}\r\n");
            int wrong = 0, beats = 0;
            GameEvents.PlayerAirJumped += () => beats++;
            void Check(string what, bool ok, string found) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}: {found}"); }
            void Step(float move, bool jump, bool held, bool dash = false) { input.Override(move, jump, held, false, false, false, dash, false); player.Update(input, map, enemies, dt); }
            void Stand() { player.Heal(99); player.Body.Feet = spot; player.Body.Velocity = Vector2.Zero; for (int i = 0; i < 60; i++) Step(0f, false, false); beats = 0; }
            // jumps, presses again on these frames, and says how high his feet came
            float Fly(params int[] again)
            {
                Stand();
                float top = 0f;
                for (int i = 0; i < 160; i++) { Step(0f, i == 0 || Array.IndexOf(again, i) >= 0, Array.IndexOf(again, i + 1) < 0); top = MathF.Max(top, spot.Y - player.Body.Feet.Y); if (i > 5 && player.Body.Grounded) break; }
                return top;
            }

            Check("a new run starts without it", !player.DoubleJump || args.Contains("--double-jump"), player.DoubleJump.ToString());
            player.DoubleJump = false;
            float one = Fly();
            float none = Fly(20);
            Check("not earned: a second press does nothing", beats == 0 && MathF.Abs(none - one) < 1f, $"{none:0.0} px, one jump {one:0.0} px");
            player.DoubleJump = true;
            float two = 0f; int bestAt = 0;
            var easy = new StringBuilder();
            for (int f = 6; f < 45; f++) { float h = Fly(f); if (h > two) { two = h; bestAt = f; } if (f % 6 == 0) easy.Append($" frame {f}: {h:0}"); }
            Check("both jumps", two > 160f && two < 175f, $"{two:0.0} px at best (second press on frame {bestAt}); by press:{easy}");
            Fly(20, 30, 40);
            Check("only one in the air", beats == 1, $"{beats} wing beats for three presses");
            Fly(20);
            for (int i = 0; i < 30; i++) Step(0f, i == 0 || i == 15, i != 14);
            Check("landing gives it back", beats == 2, $"{beats} beats in two jumps");
            Stand();
            player.Body.Feet = spot - new Vector2(0f, 90f); player.Body.Grounded = false; // in the air without having jumped
            for (int i = 0; i < 12; i++) Step(0f, false, false);
            Step(0f, true, true);
            Check("after walking off an edge he has one", beats == 1 && player.Body.Velocity.Y < -300f, $"{beats} beats, speed {player.Body.Velocity.Y:0}");
            Stand();
            player.Body.Feet = spot - new Vector2(0f, 60f); player.Body.Velocity = new Vector2(0f, 330f); player.Body.Grounded = false;
            while (spot.Y - player.Body.Feet.Y > 12f) Step(0f, false, false);
            Step(0f, true, true); for (int i = 0; i < 8; i++) Step(0f, false, true);
            Check("a press just above the floor is a normal jump", beats == 0 && player.Body.Velocity.Y < -200f, $"{beats} beats, speed {player.Body.Velocity.Y:0}");
            Stand();
            Step(0f, true, true); for (int i = 0; i < 15; i++) Step(1f, false, true);
            Step(1f, false, true, true); for (int i = 0; i < 20; i++) Step(1f, false, true);
            Step(1f, true, true);
            Check("still there after an air dash", beats == 1, $"{beats} beats");
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "double_jump_test.txt"), log.ToString());
        }
    }
}
