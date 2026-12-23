using System;
using System.IO;
using System.Linq;
using System.Text;
using SoulRelease.Enemies;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Game
{
    public sealed partial class SoulGame
    {
        /// <summary>
        /// --moves --caster-test --map abbey: a Bone Caster and the hero are put on every pair of floors of the map for a few
        /// seconds. It may only cast at a hero it can see from where it stands, and next to him it has to. Writes caster_test.txt.
        /// </summary>
        private void CasterTest()
        {
            const float dt = 1f / 60f;
            StartRun();
            enemies.Clear();
            var data = enemyFile.Enemies.First(e => e.Id == "bone_caster");
            var spots = new NavGraph(map, 0f, 1100f, 50f, data.Body.H, data.Body.W).Segments.Where(s => s.Right - s.Left > 60f).ToList();
            int pairs = 0, blind = 0, casts = 0, near = 0, nearCast = 0; float farthest = 0f; var quiet = new StringBuilder(); string worst = "";
            foreach (var a in spots) foreach (var b in spots)
            {
                bool same = a == b;
                var caster = new EnemyActor(data, library.LoadSet(data.Sprites), new Vector2(same ? a.Left + 12f : (a.Left + a.Right) / 2f, a.FeetY - 1f));
                enemies.Clear(); enemies.Add(caster);
                var hero = new Vector2(same ? MathF.Min(a.Right - 10f, a.Left + 130f) : (b.Left + b.Right) / 2f, b.FeetY);
                bool cast = false; pairs++;
                for (int i = 0; i < 60 * 7; i++)
                {
                    player.Heal(99);
                    player.Body.Feet = hero; player.Body.Velocity = Vector2.Zero;
                    input.Override(0f, false, false, false, false, false, false, false);
                    player.Update(input, map, enemies, dt);
                    var was = caster.Current;
                    caster.Update(enemyContext, dt);
                    if (caster.Current == EnemyActor.State.Attack && was != EnemyActor.State.Attack)
                    {
                        cast = true; casts++;
                        float dist = Vector2.Distance(caster.Body.Feet, player.Body.Feet);
                        bool sees = !map.StoneBetween(caster.Body.Box.Center, player.Body.Box.Center);
                        if (dist > farthest) farthest = dist;
                        if (!sees || dist > 330f) { blind++; worst = $"caster {caster.Body.Feet}, hero {player.Body.Feet}, sees {sees}"; }
                    }
                }
                if (same) { near++; if (cast) nearCast++; else quiet.AppendLine($"  quiet: floor {a.Left:0}-{a.Right:0} at {a.FeetY:0}, caster ended {caster.Body.Feet.X:0},{caster.Body.Feet.Y:0} facing {caster.Facing}, hero {player.Body.Feet.X:0},{player.Body.Feet.Y:0}, stone between {map.StoneBetween(caster.Body.Box.Center, player.Body.Box.Center)}"); }
            }
            enemies.Clear();
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "caster_test.txt"),
                $"{pairs} places, {casts} casts, farthest {farthest:0} px, {blind} at a hero it could not see {worst}\non the same floor as him: casts in {nearCast} of {near}\n{quiet}");
        }
    }
}
