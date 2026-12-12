using System.Collections.Generic;

namespace Game
{
    /// <summary>One flat rectangle of fog to draw: a run of one row of cells in one state.</summary>
    public struct FogRect
    {
        public double CenterX;
        public double CenterZ;
        public double Width;
        public double Depth;
        public FogState State;
    }

    /// <summary>
    /// The decisions behind drawing fog (13.7e's missing half, Task 62g). Flax swapped draw passes and
    /// blended fog in the renderer; Misty's only switch is <c>Renderer.enabled</c>, so the port draws
    /// the fog as flat quads over the ground instead: dark for a cell nobody has seen, dimmer for one
    /// seen before, nothing at all while a cell is in live vision.
    ///
    /// <b>Rows, not cells:</b> one quad per cell would be thousands of clones on a real map. A row of
    /// neighbouring cells in the same state is one long quad, so the dark outside is a handful and the
    /// dim ring is another handful. Typical maps answer tens of rectangles, not thousands.
    ///
    /// <b>The seen box:</b> the grid is sparse, so the drawn area is the smallest rectangle that holds
    /// every cell the local player knows. A cell inside it the grid never touched is unexplored, which
    /// is what makes the fog read as ground nobody has seen rather than as holes. The cost is capped:
    /// rows stop after <see cref="DefaultMaxRects"/> rectangles, so a huge map loses its far fog rather
    /// than its frame time.
    ///
    /// Engine-free, so the harness checks the rectangles without a scene.
    /// </summary>
    public static class FogDraw
    {
        /// <summary>The authored flat quad the fog clones from.</summary>
        public const string CellName = "FogCell";

        /// <summary>How many fog rectangles one frame may draw.</summary>
        public const int DefaultMaxRects = 600;

        /// <summary>How high above the ground the fog quads sit, in metres.</summary>
        public const double DefaultHeight = 0.02;

        /// <summary>
        /// The fog rectangles for <paramref name="player"/> this frame, in row order, filling
        /// <paramref name="into"/> (which is cleared first, so a tick allocates nothing).
        /// </summary>
        public static void Rows(FogOfWarManager grid, int player, int maxRects, List<FogRect> into)
        {
            if (into == null)
                return;
            into.Clear();
            if (grid == null || !grid.Enabled || maxRects <= 0)
                return;
            if (!grid.TryBounds(player, out int minX, out int maxX, out int minZ, out int maxZ))
                return;

            double size = grid.CellSize <= 0 ? FogOfWarManager.DefaultCellSize : grid.CellSize;
            for (int z = minZ; z <= maxZ; z++)
            {
                int runStart = 0;
                FogState runState = FogState.Visible;
                bool running = false;
                for (int x = minX; x <= maxX; x++)
                {
                    grid.TryState(player, x, z, out FogState state);
                    bool drawn = state != FogState.Visible;
                    if (running && drawn && state == runState)
                        continue;
                    if (running)
                    {
                        into.Add(MakeRect(runStart, x - 1, z, runState, size));
                        if (into.Count >= maxRects)
                            return;
                        running = false;
                    }
                    if (drawn)
                    {
                        runStart = x;
                        runState = state;
                        running = true;
                    }
                }
                if (running)
                {
                    into.Add(MakeRect(runStart, maxX, z, runState, size));
                    if (into.Count >= maxRects)
                        return;
                }
            }
        }

        /// <summary>One run of cells from <paramref name="startX"/> to <paramref name="endX"/> in row
        /// <paramref name="cellZ"/>.</summary>
        private static FogRect MakeRect(int startX, int endX, int cellZ, FogState state, double size)
        {
            int cells = endX - startX + 1;
            return new FogRect
            {
                CenterX = (startX + cells * 0.5) * size,
                CenterZ = (cellZ + 0.5) * size,
                Width = cells * size,
                Depth = size,
                State = state,
            };
        }
    }
}
