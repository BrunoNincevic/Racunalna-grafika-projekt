using System;
using SoulRelease.Physics2D;
using Stride.Core.Mathematics;

namespace SoulRelease.Enemies
{
    /// <summary>
    /// Low steps of stone (enemies.json "stepUp", px): walked up and down without a jump, like stairs. Anything higher is a wall.
    /// The body goes up or down as its front or back passes the edge; it is drawn on whichever step its middle is over.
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

        /// <summary>The floor goes on as far as this column, with nothing but low steps on the way.</summary>
        private bool StepDownAt(TileMap map, int tx) => Data.StepUp > 0f && FloorAlong(map, tx) != null;

        /// <summary>The row of the floor in that column, walking there from under its middle over low steps; null = there is an edge or a wall.</summary>
        private int? FloorAlong(TileMap map, int tx)
        {
            int most = (int)(Data.StepUp / TileMap.TileSize), x = TileMap.ToTile(Body.Feet.X), dir = tx < x ? -1 : 1;
            int row = TileMap.ToTile(ArtFeet.Y + TileMap.TileSize * 0.5f);
            for (;; x += dir)
            {
                int? found = null;
                for (int r = row - most; r <= row + most && found == null; r++)
                    if ((map.Get(x, r) is TileKind.Solid or TileKind.OneWay) && (map.Get(x, r - 1) is TileKind.Empty or TileKind.OneWay)) found = r;
                if (found is not { } next) return null;
                row = next;
                if (x == tx) return row;
            }
        }

        /// <summary>A step begins right there: no place to shuffle about.</summary>
        private bool StepBeside(TileMap map, int dir) => Data.StepUp > 0f && Body.Grounded
            && FloorAlong(map, TileMap.ToTile(Body.Feet.X)) is { } here && FloorAlong(map, TileMap.ToTile(Body.Feet.X + dir * (Body.Width * 0.5f + 8f))) is { } there && here != there;

        /// <summary>More than one step between it, as it stands there, and him: it walks up or down first, then strikes.</summary>
        private bool TooSteep(Vector2 feet) => artLift != 0f && MathF.Abs(feet.Y - ArtFeet.Y) > 20f;

        /// <summary>Moves it with the stone of the map, up and down steps.</summary>
        private void MoveOnSteps(TileMap map, float dt)
        {
            bool walks = Data.StepUp > 0f && Alive && Body.Grounded && Body.DropThroughTimer <= 0f && Body.Velocity.Y >= 0f;
            if (walks && Current == State.Chase && Body.Velocity.X != 0f) // the lunge of a blow doesn't carry it up
            {
                float go = Body.Velocity.X * dt, front = Body.Feet.X + go + MathF.Sign(go) * Body.Width * 0.5f;
                if (StepAt(map, TileMap.ToTile(front), out float top) && !Physics.InStone(Body, map, new Vector2(0f, top - Body.Feet.Y)) && !Physics.InStone(Body, map, new Vector2(go, top - Body.Feet.Y)))
                {
                    Body.Feet.Y = top;
                }
            }
            // a blow is struck from the step it stands on: its lunge doesn't carry it onto another
            if (walks && Current == State.Attack && Body.Velocity.X != 0f
                && FloorAlong(map, TileMap.ToTile(Body.Feet.X)) is { } on && FloorAlong(map, TileMap.ToTile(Body.Feet.X + Body.Velocity.X * dt + MathF.Sign(Body.Velocity.X) * StepRamp)) is { } next && on != next)
                Body.Velocity.X = 0f;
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
                    break;
                }
            }
            if (Data.StepUp <= 0f) return;
            // only where it stands counts, not how fast it goes: so it never sinks or rises on the spot
            float height = 0f;
            if (Alive && Body.Grounded)
                for (float x = -StepRamp + 0.125f; x < StepRamp; x += 0.25f) height += (TopNear(map, TileMap.ToTile(Body.Feet.X + x)) - Body.Feet.Y) / (8f * StepRamp);
            artLift = height;
        }

        private const int StepRamp = 5; // px on either side of the edge over which the picture goes from one step to the next

        private float TopNear(TileMap map, int tx)
        {
            int row = TileMap.ToTile(Body.Feet.Y + 1f), reach = (int)(Data.StepUp / TileMap.TileSize);
            if (StepAt(map, tx, out float top)) return top;
            for (int r = row; r <= row + reach; r++) if (map.Get(tx, r) is TileKind.Solid or TileKind.OneWay) return map.Get(tx, r - 1) == TileKind.Solid ? Body.Feet.Y : r * TileMap.TileSize;
            // a stair: two steps down, with one in between right beside it
            foreach (int side in new[] { -1, 1 })
                for (int r = row + 1; r <= row + reach; r++)
                    if (Top(tx + side, r)) for (int low = r + 1; low <= r + reach; low++) if (Top(tx, low)) return low * TileMap.TileSize;
            return Body.Feet.Y; // a real edge

            bool Top(int x, int r) => (map.Get(x, r) is TileKind.Solid or TileKind.OneWay) && map.Get(x, r - 1) != TileKind.Solid;
        }
    }
}
