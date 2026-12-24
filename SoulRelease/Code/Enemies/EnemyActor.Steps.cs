using System;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// Low steps of stone (enemies.json "stepUp", px): walked up and down without a jump, like stairs. Anything higher is a wall.
    /// The body goes up or down at once; the picture follows it as if there were a slope.
    /// </summary>
    public sealed partial class EnemyActor
    {
        private float artLift; // how far under (+) or over (-) its feet it is drawn, on a step

        /// <summary>Where its feet are drawn.</summary>
        public Vector2 ArtFeet => new(Body.Feet.X, Body.Feet.Y + artLift);

        /// <summary>The stone in this column is a step it can walk up, with room for it above.</summary>
        private bool StepAt(TileMap map, int tx, out float top)
        {
            top = 0f;
            if (Data.StepUp <= 0f || !Body.Grounded) return false;
            int row = TileMap.ToTile(Body.Feet.Y - 1f);
            if (map.Get(tx, row) != TileKind.Solid) return false;
            while (map.Get(tx, row - 1) == TileKind.Solid) { row--; if (Body.Feet.Y - row * TileMap.TileSize > Data.StepUp) return false; }
            top = row * TileMap.TileSize;
            if (Body.Feet.Y - top > Data.StepUp + 0.5f) return false;
            for (int y = TileMap.ToTile(top - Body.Height + 1f); y < row; y++) if (map.Get(tx, y) == TileKind.Solid) return false;
            return true;
        }

        /// <summary>The floor goes on in this column, only a step lower.</summary>
        private bool StepDownAt(TileMap map, int tx)
        {
            if (Data.StepUp <= 0f) return false;
            int row = TileMap.ToTile(Body.Feet.Y + 1f);
            for (int down = 0; down * TileMap.TileSize <= Data.StepUp; down++)
            {
                var kind = map.Get(tx, row + down);
                if (kind == TileKind.Acid) return false;
                if (kind is TileKind.Solid or TileKind.OneWay) return true;
            }
            return false;
        }

        /// <summary>Moves it with the stone of the map, up and down steps.</summary>
        private void MoveOnSteps(TileMap map, float dt)
        {
            bool walks = Data.StepUp > 0f && Alive && Body.Grounded && Body.DropThroughTimer <= 0f && Body.Velocity.Y >= 0f;
            if (walks && Body.Velocity.X != 0f)
            {
                float go = Body.Velocity.X * dt, front = Body.Feet.X + go + MathF.Sign(go) * Body.Width * 0.5f;
                if (StepAt(map, TileMap.ToTile(front), out float top) && !Physics.InStone(Body, map, new Vector2(0f, top - Body.Feet.Y)) && !Physics.InStone(Body, map, new Vector2(go, top - Body.Feet.Y)))
                {
                    artLift += Body.Feet.Y - top;
                    Body.Feet.Y = top;
                }
            }
            float stood = Body.Feet.Y;
            Physics.Move(Body, map, dt);
            if (walks && !Body.Grounded && Body.Velocity.Y >= 0f)
            {
                // past the edge: down onto the next step, if that is all there is
                float half = Body.Width * 0.5f - 0.1f;
                int row = TileMap.ToTile(stood + 1f);
                for (int r = row; r * TileMap.TileSize - stood <= Data.StepUp + 0.5f; r++)
                {
                    bool floor = false;
                    for (int tx = TileMap.ToTile(Body.Feet.X - half); tx <= TileMap.ToTile(Body.Feet.X + half); tx++) floor |= map.Get(tx, r) is TileKind.Solid or TileKind.OneWay;
                    if (!floor) continue;
                    Body.Feet.Y = r * TileMap.TileSize;
                    Body.Velocity.Y = 0f;
                    Body.Grounded = true;
                    artLift += stood - Body.Feet.Y;
                    break;
                }
            }
            if (Data.StepUp <= 0f) return;
            // the slope: as high as the floor is on average under its body while it walks; standing, right on the floor
            float speed = MathF.Abs(Body.Velocity.X), slope = 0f;
            if (Alive && Body.Grounded && speed > 5f)
            {
                float from = Body.Feet.X - Body.Width * 0.5f;
                int n = (int)Body.Width;
                for (int i = 0; i < n; i++) slope += (TopNear(map, TileMap.ToTile(from + i + 0.5f)) - Body.Feet.Y) / n;
            }
            artLift = MathUtil.Clamp(artLift + Math.Clamp(slope - artLift, -MathF.Max(130f, speed * 1.5f) * dt, MathF.Max(130f, speed * 1.5f) * dt), -Data.StepUp * 2f, Data.StepUp * 2f); // two: on a stair it may stand over both
        }

        private float TopNear(TileMap map, int tx)
        {
            int row = TileMap.ToTile(Body.Feet.Y + 1f), reach = (int)(Data.StepUp / TileMap.TileSize);
            if (StepAt(map, tx, out float top)) return top;
            for (int r = row; r <= row + reach; r++) if (map.Get(tx, r) is TileKind.Solid or TileKind.OneWay) return map.Get(tx, r - 1) == TileKind.Solid ? Body.Feet.Y : r * TileMap.TileSize;
            return Body.Feet.Y; // a real edge
        }
    }
}
