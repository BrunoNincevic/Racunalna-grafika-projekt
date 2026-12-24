using System;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Combat;
using SoulRelease.Physics2D;
using SoulRelease.Player;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --ledge-test: the hero's real physics in a small room with one block of stone (or wood). Checks the mantle
        /// (dash, jump, fall, no room above, Down held), the wall jump (art out of the wall, looks away until he comes back)
        /// and that no wall slide starts just above the floor. Writes ledge_test.txt.
        /// </summary>
        private void LedgeTest()
        {
            const float dt = 1f / 60f, wall = 320f, floor = 448f;
            StartRun();
            var log = new StringBuilder();
            int wrong = 0;
            void Say(bool good, string what) { if (!good) wrong++; log.AppendLine($"{(good ? "ok   " : "WRONG")} {what}"); }
            var nobody = Array.Empty<IHittable>();
            string file = Path.Combine(AppContext.BaseDirectory, "ledge_room.txt");

            // 40x30 tiles, floor at y 448; a block from column 20 (x 320), mirrored for the other side; cap = a stone row over it
            TileMap Room(int top, char stuff = '#', int cap = -1, char ground = '#', bool mirror = false)
            {
                File.WriteAllLines(file, Enumerable.Range(0, 30).Select(y => new string(Enumerable.Range(0, 40).Select(i =>
                {
                    int x = mirror ? 39 - i : i;
                    if (x == 0 || x == 39 || y == 29) return '#';
                    if (x >= 20 && x < 30 && (y == cap || y >= top && (stuff == '#' || y == top) && y < 28)) return stuff;
                    return y == 28 ? ground : '.';
                }).ToArray())));
                return TileMap.Load(file);
            }
            TileMap room2 = null;
            int side = 1; // +1: the block is on his right
            float X(float x) => side > 0 ? x : 640f - x;
            void Step(float move, bool jump = false, bool held = false, bool dash = false, bool down = false, bool light = false)
            {
                input.Override(move * side, jump, held, down, light, false, dash, false);
                player.Update(input, room2, nobody, dt);
            }
            void Put(TileMap m, float x, float y, float vy = 0f, float vx = 0f)
            {
                room2 = m;
                player.Heal(99);
                for (int i = 0; i < 60; i++) { player.Body.Feet = new Vector2(X(100f), floor); player.Body.Velocity = Vector2.Zero; Step(0f); }
                player.Body.Feet = new Vector2(X(x), y);
                player.Body.Velocity = new Vector2(vx * side, vy);
                player.Body.Grounded = false;
            }
            float Deep() // how far painted pixels reach into the wall
            {
                var a = player.Animator.Current; int f = player.Animator.Frame; float deep = 0f;
                float shift = a.OffsetOf(f).X * (player.Facing != a.Facing ? -1f : 1f);
                for (int i = 0; i < a.Painted[f].Length; i++)
                    deep = MathF.Max(deep, (a.PaintedPoint(f, i, player.ArtFeet, player.Facing).X + shift - X(wall)) * side);
                return deep;
            }

            foreach (int s in new[] { 1, -1 })
            {
                side = s;
                string at = s > 0 ? "right" : "left";
                var pillar = Room(0, mirror: s < 0);
                TileMap stone = Room(15, mirror: s < 0), wood = Room(15, '=', mirror: s < 0), low = Room(15, cap: 13, mirror: s < 0);
                const float top = 240f;
                var data = player.Data.Mantle;

                // ---- dashing at the ledge with the feet this far under its top
                foreach (var (room, name) in new[] { (stone, "stone"), (wood, "wood") })
                foreach (float below in new[] { -8f, 0f, 1f, 4f, 5f, 8f, 12f, 16f, 20f, 21f, 26f, 27f, 34f })
                {
                    Put(room, 251f, top + below);
                    bool mantled = false, inStone = false; float jump = 0f; var last = player.Body.Feet; int landed = -1;
                    for (int i = 0; i < 40 && landed < 0; i++)
                    {
                        Step(1f, dash: i == 0);
                        mantled |= player.Current == PlayerController.State.Mantle;
                        inStone |= Physics.InStone(player.Body, room);
                        jump = MathF.Max(jump, (player.Body.Feet - last).Length()); last = player.Body.Feet;
                        if (player.Body.Grounded) landed = i;
                    }
                    bool on = MathF.Abs(player.Body.Feet.Y - top) < 1f, should = below <= data.Reach;
                    Say(on == should && mantled == (should && below > data.Pop) && !inStone && jump < 10f,
                        $"{at}, {name}, dash {below} px under the top: {(on ? "on top" : "missed")}{(mantled ? " by mantle" : "")}, biggest step {jump:0.0} px{(inStone ? ", IN STONE" : "")}");
                }
                // ---- without a dash
                foreach (var (what, y, vy) in new[] {
                    ("dropping past the top, pushing towards it", top + 6f, 60f), ("dropping fast", top + 3f, 300f) })
                {
                    Put(stone, 310.9f, y, vy);
                    bool any = false;
                    for (int i = 0; i < 30; i++) { Step(1f, held: true); any |= player.Current == PlayerController.State.Mantle; }
                    Say(!any && player.Body.Feet.Y > top + 1f, $"{at}, {what}: {(player.Body.Feet.Y > top + 1f ? "left alone" : "PULLED UP")}");
                }
                // a real jump at a ledge 96 px up (a full jump is about 88)
                foreach (bool down in new[] { false, true })
                {
                    var high = Room(22, mirror: s < 0);
                    Put(high, 290f, floor - 1f);
                    for (int i = 0; i < 6; i++) Step(0f);
                    int frames = 0; bool inStone = false;
                    for (int i = 0; i < 90; i++)
                    {
                        Step(1f, jump: i == 0, held: true, down: down && i > 0);
                        if (player.Current == PlayerController.State.Mantle) frames++;
                        inStone |= Physics.InStone(player.Body, high);
                        if (frames > 0 && player.Current == PlayerController.State.Normal && player.Body.Grounded) break;
                    }
                    bool up = MathF.Abs(player.Body.Feet.Y - 352f) < 1f;
                    Say(up == !down && !inStone && (down ? frames == 0 : frames > 15), $"{at}, a jump a little too low{(down ? " with Down held" : "")}: {(up ? "on top" : "missed")}, mantle {frames} frames");
                }
                // ---- walking off the top, and turning back at once: no mantle, and the picture never jumps away from the body
                foreach (float turn in new[] { 0f, 1f, -1f })
                {
                    Put(stone, 345f, top - 0.5f);
                    for (int i = 0; i < 20; i++) Step(0f);
                    bool any = false, off = false; float jerk = 0f; var gap = player.ArtFeet - player.Body.Feet;
                    for (int i = 0; i < 70; i++)
                    {
                        Step(off ? turn : -1f);
                        off |= !player.Body.Grounded;
                        any |= player.Current == PlayerController.State.Mantle;
                        var now = player.ArtFeet - player.Body.Feet;
                        jerk = MathF.Max(jerk, (now - gap).Length()); gap = now;
                    }
                    Say(off && !any && jerk <= 4f, $"{at}, walks off, then holds {turn}: {(any ? "MANTLED" : "just falls")}, picture shifts at most {jerk:0.0} px a frame");
                }
                Put(stone, 309f, top + 10f, -300f);
                bool cut = false;
                for (int i = 0; i < 20; i++) { Step(1f, held: true); cut |= player.Current == PlayerController.State.Mantle; }
                Say(!cut, $"{at}, a jump that clears the ledge by itself is left alone");
                Put(low, 251f, top + 8f);
                bool squeezed = false;
                for (int i = 0; i < 40; i++) { Step(1f, dash: i == 0); squeezed |= Physics.InStone(player.Body, low) || player.Current == PlayerController.State.Mantle; }
                Say(!squeezed, $"{at}, a ledge with no room to stand over it: stays outside");

                // ---- straight up under a wooden platform 96 px up: through it, unless he holds Down or lets go
                var over = Room(22, '=', mirror: s < 0);
                foreach (var (what, move, hold, down, should) in new[] {
                    ("jump held", 0f, 90, false, true), ("jump held, moving", 0.4f, 90, false, true), ("Down held", 0f, 90, true, false), ("jump let go at once", 0f, 3, false, false) })
                {
                    Put(over, 390f, floor - 1f);
                    for (int i = 0; i < 6; i++) Step(0f);
                    for (int i = 0; i < 90; i++) Step(move, jump: i == 0, held: i < hold, down: down && i > 0);
                    bool up = MathF.Abs(player.Body.Feet.Y - 352f) < 1f;
                    Say(up == should, $"{at}, straight up under wood, {what}: {(up ? "on top" : "stays below")}");
                }
                // ---- swinging on the way to a ledge a little too high
                {
                    var high = Room(22, mirror: s < 0);
                    Put(high, 290f, floor - 1f);
                    for (int i = 0; i < 6; i++) Step(0f);
                    for (int i = 0; i < 90; i++) Step(1f, jump: i == 0, held: true, light: i == 4);
                    Say(MathF.Abs(player.Body.Feet.Y - 352f) < 1f, $"{at}, an air attack on the way to a ledge: {(player.Body.Feet.Y < 353f ? "on top" : "missed")}");
                }
                // ---- kicks off a wall he isn't sliding down
                foreach (var (what, x, y, vy, first, press, swing, wings, should) in new[] {
                    ("on the way up", 311f, 200f, -250f, 1f, 1f, false, false, true),
                    ("on the way up, no direction", 311f, 200f, -250f, 0f, 0f, false, false, true),
                    ("just let go of it, already moving away", 311f, 200f, 60f, 1f, -1f, false, false, true),
                    ("in the middle of an air attack", 311f, 200f, 0f, 1f, 1f, true, false, true),
                    ("falling 20 px over the floor", 311f, floor - 34f, 10f, 1f, 1f, false, false, true),
                    ("40 px from the wall", 271f, 200f, -100f, 0f, 0f, false, false, false),
                    ("second jump ready, rising along it", 311f, 200f, -250f, 1f, 1f, false, true, false),
                    ("second jump ready, moving away", 311f, 200f, -250f, 0f, -1f, false, true, true) })
                {
                    Put(pillar, x, y, vy);
                    player.DoubleJump = wings;
                    for (int i = 0; i < 8; i++) Step(first, held: true, light: swing && i == 4);
                    if (press == -1f && first == 1f) for (int i = 0; i < 3; i++) Step(press, held: true);
                    bool kicked = false; float vx = 0f;
                    for (int i = 0; i < 6; i++) { Step(press, jump: i == 0, held: true); if (player.KickedOff != 0) { kicked = true; vx = player.Body.Velocity.X * side; } }
                    Say(kicked == should && (!kicked || vx < -150f), $"{at}, jump at a wall, {what}: {(kicked ? "kicks off" : "no kick")}");
                    player.DoubleJump = false;
                }

                // ---- wall jump, still holding into the wall
                Put(pillar, 305f, 150f, 50f);
                for (int i = 0; i < 25; i++) Step(1f);
                Say(player.Current == PlayerController.State.WallSlide, $"{at}, slides high up on the wall");
                float deepest = 0f, back = -1f; int turned = -1, returning = -1;
                for (int i = 0; i < 60; i++)
                {
                    Step(1f, jump: i == 0, held: true);
                    if (player.Current == PlayerController.State.WallSlide) { back = i; break; }
                    deepest = MathF.Max(deepest, Deep());
                    if (returning < 0 && player.Body.Velocity.X * side > 0f) returning = i;
                    if (turned < 0 && player.Facing == side) turned = i;
                }
                Say(deepest <= 2f, $"{at}, wall jump: art at most {deepest:0.0} px in the wall");
                Say(turned >= 0 && turned >= returning - 1, $"{at}, wall jump: moves back from frame {returning}, turns at frame {turned}, on the wall again at {back}");

                // ---- slides near the floor
                foreach (int held in new[] { 1, 3, 6, 10, 30 })
                foreach (float away in new[] { 0f, 30f })
                {
                    Put(pillar, 311f - away, floor - 1f);
                    for (int i = 0; i < 6; i++) Step(0f);
                    float start = -1f, low2 = 999f;
                    for (int i = 0; i < 160; i++)
                    {
                        Step(1f, jump: i == 0, held: i < held);
                        if (player.Current != PlayerController.State.WallSlide) continue;
                        if (start < 0f) start = floor - player.Body.Feet.Y;
                        low2 = MathF.Min(low2, floor - player.Body.Feet.Y);
                    }
                    Say(start < 0f || start >= player.Data.WallSlideMinHeight - 3f && low2 < 3f,
                        $"{at}, jump held {held} frames {away} px from the wall: {(start < 0f ? "no slide" : $"slide from {start:0} px up to {low2:0}")}");
                }
                var acid = Room(0, ground: '~', mirror: s < 0);
                Put(acid, 311f, floor - 30f, 30f);
                bool slid = false;
                for (int i = 0; i < 4; i++) { Step(1f); slid |= player.Current == PlayerController.State.WallSlide; }
                Say(slid, $"{at}, still slides just above acid");
            }
            log.AppendLine(wrong == 0 ? "ALL OK" : $"{wrong} WRONG");
            File.Delete(file);
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "ledge_test.txt"), log.ToString());
        }
    }
}
