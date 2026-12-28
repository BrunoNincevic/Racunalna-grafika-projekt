using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Presentation;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    /// <summary>
    /// Runs somebody plays himself with test flags (--god --map graveyard --foes wraith --boon reaping_step). The flags hold for that
    /// run and its restarts. A fight begun on the main menu is an ordinary one that counts; TEST AGAIN there brings the test back.
    /// </summary>
    public sealed partial class SoulGame
    {
        private static readonly string[] TestFlags = { "--god", "--wave", "--boon", "--foes", "--at", "--double-jump" };
        private static readonly string[] Automatic = { "--autoplay", "--moves", "--pad-test", "--boon-test", "--rig-shot", "--rig-video", "--check-upgrades", "--grab-window", "--menu-shot", "--map-shot", "--fullscreen-test", "--fps-test" };

        /// <summary>Started with test flags, by somebody who plays himself.</summary>
        private bool HasTest => TestFlags.Any(args.Contains) && !Automatic.Any(args.Contains);

        private bool flagsOn = true; // do the test flags hold for this run?
        private bool runCounts;      // may this run become a record?
        private int testMap, testWave, testHero, usualHero;

        /// <summary>Is this test flag set, and does it hold for the run being played?</summary>
        private bool Flag(string name) => flagsOn && args.Contains(name);

        private bool InTest => HasTest && flagsOn;

        private void RememberTest() { testMap = mapIndex; testWave = startWave; testHero = heroIndex; }

        /// <summary>Back on the main menu after a test: everything as if there had been no flags.</summary>
        private void LeaveTest()
        {
            if (!InTest) return;
            flagsOn = false;
            mapIndex = 0; startWave = 1; heroIndex = usualHero;
        }

        private void FightFromMenu()
        {
            if (HasTest) flagsOn = false;
            inMenu = false;
            sound.Play("ui_pick");
            StartRun();
        }

        private void TestAgain()
        {
            flagsOn = true;
            mapIndex = testMap; startWave = testWave; heroIndex = testHero;
            inMenu = false;
            sound.Play("ui_pick");
            StartRun();
        }

        /// <summary>The flags in words: GOD   MAP GRAVEYARD   FOES WRAITH.</summary>
        private string TestWords(int most)
        {
            var parts = new List<string>();
            for (int i = 0; i < args.Length; i++)
                if (TestFlags.Contains(args[i]) || args[i] is "--map" or "--skin")
                    parts.Add(args[i][2..] + (i + 1 < args.Length && !args[i + 1].StartsWith("--") ? " " + args[i + 1].Replace(",", ", ") : ""));
            string words = string.Join("   ", parts).Replace('_', ' ').Replace("double-jump", "double jump").ToUpperInvariant();
            return words.Length > most ? words[..(most - 3)].TrimEnd() + "..." : words;
        }

        /// <summary>A small box under the wave: this run is a test and doesn't count.</summary>
        private void DrawTestSign()
        {
            if (!InTest || paused) return;
            const string sign = "TEST";
            float w = PixelRenderer.TextWidth(sign, 2) + 12, x = MathF.Round((PixelRenderer.Width - w) / 2);
            renderer.FillRect(x, 22, w, 16, new Color(40, 30, 20, 200));
            renderer.OutlineRect(new Physics2D.Aabb(x, 22, w, 16), MenuGold);
            Centered(sign, 25, MenuGold, 2);
            Centered(TestWords(74), 42, MenuPale, 1);
        }

        private IEnumerator<float> againTest;
        private float againWait;

        /// <summary>
        /// --again-test --god --map crypt --foes wraith --boon reaping_step --wave 5: from the test to the menu, an ordinary fight, and back
        /// to the same test (again_test.txt, again_*.png).
        /// </summary>
        private void StepAgainTest(float dt)
        {
            if (!args.Contains("--again-test")) return;
            againTest ??= AgainTest().GetEnumerator();
            if ((againWait -= MathF.Min(dt, 1f / 30f)) > 0f) return;
            if (againTest.MoveNext()) againWait = againTest.Current; else Exit();
        }

        private IEnumerable<float> AgainTest()
        {
            var log = new StringBuilder(); int wrong = 0;
            void Say(bool ok, string what) { if (!ok) wrong++; log.AppendLine($"{(ok ? "ok   " : "WRONG")} {what}"); }
            void Shot(string name) => renderer.SaveTexture(GraphicsDevice.Presenter.BackBuffer, Path.Combine(AppContext.BaseDirectory, $"again_{name}.png"));
            string map0 = maps.Maps[testMap].Id, foes = args[Array.IndexOf(args, "--foes") + 1];
            int cut() => player.Data.Attacks["dash"].Damage;
            bool Tested() => InTest && !runCounts && runMap == map0 && startWave == testWave && cut() > 0 && enemies.Count(e => e.Data.Id == foes) == 1;
            bool GodHeals() { player.TakeHit(new HitInfo(this, player, "test", 1, player.Body.Feet), Vector2.Zero); return true; }
            yield return 1.5f;
            Say(!inMenu && Tested(), "the test starts right away, with its map, wave, foe and boon");
            GodHeals(); yield return 0.2f;
            Say(player.Health == player.Data.MaxHealth, "god mode holds"); Shot("hud");
            StartRun(); yield return 1.5f;
            Say(Tested(), "RESTART: the same test again, foe included");
            paused = true;
            foreach (var (row, name) in new[] { (3, "music"), (4, "effects"), (5, "shake") }) { pauseChoice = row; yield return 0.1f; Shot("pause_" + name); }
            paused = false;
            ToMapMenu(); yield return 0.3f;
            Say(inMenu && mapIndex == 0 && startWave == 1 && heroIndex == usualHero, "main menu: first map, wave 1, the usual hero"); Shot("menu");
            foreach (var (row, name) in new[] { (3, "music"), (4, "effects"), (5, "shake"), (6, "test") }) { menuChoice = row; yield return 0.1f; Shot("menu_" + name); }
            FightFromMenu(); yield return 1.5f;
            Say(!InTest && runCounts && mapIndex == 0 && waves.Wave == 1 && cut() == 0 && upgrades.Taken.Count == 0 && enemies.All(e => e.Data.Id != foes), "FIGHT: an ordinary run that counts, without foe, boon and wave of the test");
            yield return 2f; GodHeals(); yield return 0.2f;
            Say(player.Health < player.Data.MaxHealth, "without god mode"); Shot("fight");
            StartRun(); yield return 0.5f;
            Say(!InTest && runCounts, "RESTART there stays ordinary");
            ToMapMenu(); mapIndex = 1; yield return 0.2f;
            TestAgain(); yield return 1.5f;
            Say(Tested(), "TEST AGAIN: the same test as at the start");
            log.AppendLine($"wrong: {wrong}");
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "again_test.txt"), log.ToString());
        }
    }
}
