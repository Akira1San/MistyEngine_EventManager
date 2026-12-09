using System;
using System.Collections.Generic;
using Game;

/// <summary>One sampled square of the minimap.</summary>
public struct MinimapCell
{
    /// <summary>What the fog shows there for the local player.</summary>
    public FogState Fog;
    /// <summary>True when the ground is not plain land — water or open air, as the
    /// <see cref="TerrainMap"/> marks it. This is what the panel tints blue.</summary>
    public bool Water;
}

/// <summary>One unit dot: where it stands and who owns it.</summary>
public struct MinimapUnit
{
    public double X;
    public double Z;
    /// <summary>Player number (0 = local, 1 = enemy), as <c>my Player</c> declares it.</summary>
    public int Player;
    public bool Selected;

    public MinimapUnit(double x, double z, int player, bool selected)
    {
        X = x;
        Z = z;
        Player = player;
        Selected = selected;
    }
}

/// <summary>A colour as plain numbers, so the tint rule can be tested without an engine.</summary>
public struct MinimapColour
{
    public float R;
    public float G;
    public float B;

    public MinimapColour(float r, float g, float b)
    {
        R = r;
        G = g;
        B = b;
    }
}

/// <summary>Everything one minimap frame needs to draw, in plain data.</summary>
public class MinimapSnapshot
{
    public int Columns;
    public int Rows;
    /// <summary>World point at the middle of the panel.</summary>
    public double CenterX;
    public double CenterZ;
    /// <summary>World half-size the panel covers, in metres.</summary>
    public double Extent;
    /// <summary>Panel side in the units the view rect and dots are expressed in.</summary>
    public double PanelSize;
    /// <summary>Row-major, top row first.</summary>
    public MinimapCell[] Cells = new MinimapCell[0];
    public readonly List<MinimapUnit> Units = new List<MinimapUnit>();
    /// <summary>The main camera's footprint on the panel, in panel units.</summary>
    public double ViewX;
    public double ViewY;
    public double ViewWidth;
    public double ViewHeight;

    public MinimapCell CellAt(int column, int row)
    {
        if (column < 0 || row < 0 || column >= Columns || row >= Rows)
            return new MinimapCell();
        return Cells[row * Columns + column];
    }
}

/// <summary>
/// RTS minimap model (Flax Task 24, sub-slice 61a, ported from <c>Runtime/Minimap.cs</c>): the
/// panel/world mapping, the per-frame snapshot of terrain, fog and units, and the drag rectangle.
/// No engine types live here, so the harness drives it; the view (61b) draws the snapshot with
/// scene-authored template actors, and the click half (61c) maps a pointer hit back to a world
/// point with <see cref="PanelToWorld"/>.
///
/// The map is drawn from data rather than from a second camera: the fog grid and the
/// <see cref="TerrainMap"/> already know what a player may see and where the water is, so sampling
/// them keeps the panel honest — unexplored stays dark, marked water is blue.
///
/// <b>Units:</b> Flax is centimetre-based and its default extent was 2000 cm; this port uses metres,
/// so <see cref="DefaultExtent"/> is <b>20 m</b>. The panel size (pixels) and the grid (cells per
/// side) are counts, not lengths, so they are unchanged.
///
/// Globals: <c>Minimap</c> (0 turns the panel off), <c>MinimapExtent</c> (world half-size in metres,
/// default 20), <c>MinimapSize</c> (panel side, default 220) and <c>MinimapGrid</c> (cells per side,
/// default 32).
/// </summary>
public static class Minimap
{
    public const string EnabledVariable = "Minimap";
    public const string ExtentVariable = "MinimapExtent";
    public const string SizeVariable = "MinimapSize";
    public const string GridVariable = "MinimapGrid";

    /// <summary>The scene actors the view and the click look for (61b/61c): the panel itself, the
    /// cell template it clones and the dot template it clones.</summary>
    public const string PanelName = "Minimap";
    public const string CellTemplateName = "MinimapCell";
    public const string DotTemplateName = "MinimapDot";
    /// <summary>The scene actor the cheap text mode (61d) writes its character grid into.</summary>
    public const string TextActorName = "MinimapText";

    /// <summary>World half-size the panel covers by default, in metres (Flax's 2000 cm).</summary>
    public const double DefaultExtent = 20;

    public const double DefaultSize = 220;
    public const int DefaultGrid = 32;
    public const int MinGrid = 4;
    public const int MaxGrid = 96;

    /// <summary>True unless a sheet turned the minimap off.</summary>
    public static bool Enabled(EventVariables variables)
    {
        if (variables == null || !variables.HasGlobal(EnabledVariable))
            return true;
        return variables.GetGlobal(EnabledVariable).AsNumber() != 0;
    }

    /// <summary>Half the world width the panel covers, in metres.</summary>
    public static double ExtentFrom(EventVariables variables)
    {
        if (variables == null || !variables.HasGlobal(ExtentVariable))
            return DefaultExtent;
        double extent = variables.GetGlobal(ExtentVariable).AsNumber();
        return extent > 0 ? extent : DefaultExtent;
    }

    /// <summary>The panel's side, in pixels.</summary>
    public static double SizeFrom(EventVariables variables)
    {
        if (variables == null || !variables.HasGlobal(SizeVariable))
            return DefaultSize;
        double size = variables.GetGlobal(SizeVariable).AsNumber();
        return size > 0 ? size : DefaultSize;
    }

    public const string TextVariable = "MinimapText";

    /// <summary>How many cells per side the panel samples.</summary>
    public static int GridFrom(EventVariables variables)
    {
        if (variables == null || !variables.HasGlobal(GridVariable))
            return DefaultGrid;
        double grid = Math.Round(variables.GetGlobal(GridVariable).AsNumber());
        if (grid < MinGrid)
            return MinGrid;
        if (grid > MaxGrid)
            return MaxGrid;
        return (int)grid;
    }

    /// <summary>World point → panel pixel. Panel Y grows downward, world +Z runs up it.</summary>
    public static void WorldToPanel(double worldX, double worldZ, double centerX, double centerZ,
        double panelSize, double extent, out double panelX, out double panelY)
    {
        double scale = Scale(panelSize, extent);
        panelX = panelSize * 0.5 + (worldX - centerX) * scale;
        panelY = panelSize * 0.5 - (worldZ - centerZ) * scale;
    }

    /// <summary>Panel pixel → world point (the inverse of <see cref="WorldToPanel"/>).</summary>
    public static void PanelToWorld(double panelX, double panelY, double centerX, double centerZ,
        double panelSize, double extent, out double worldX, out double worldZ)
    {
        double scale = Scale(panelSize, extent);
        worldX = centerX + (panelX - panelSize * 0.5) / scale;
        worldZ = centerZ - (panelY - panelSize * 0.5) / scale;
    }

    /// <summary>True when a panel point is inside the panel's square.</summary>
    public static bool InPanel(double panelX, double panelY, double panelSize)
        => panelX >= 0 && panelY >= 0 && panelX <= panelSize && panelY <= panelSize;

    /// <summary>
    /// A raycast hit on the world panel → the map point it shows. The panel's side is
    /// <paramref name="side"/> metres on screen while the map covers <c>2 * extent</c> metres, so the
    /// hit is scaled by that ratio about the panel's centre. The mapping assumes the panel lies flat
    /// and faces up with no rotation, which is how the view lays its cells out.
    /// </summary>
    public static void PanelPointToWorld(double hitX, double hitZ, double centerX, double centerZ,
        double side, double extent, out double x, out double z)
    {
        double span = extent > 0 ? extent : DefaultExtent;
        double width = side > 0 ? side : span * 2;
        double scale = span * 2 / width;
        x = centerX + (hitX - centerX) * scale;
        z = centerZ + (hitZ - centerZ) * scale;
    }

    /// <summary>
    /// The pan target for a click on the panel: the map point under the hit, kept inside the map
    /// square, so a slightly-off hit cannot ask for a point the map does not cover. False when the
    /// hit was outside the panel, which means it was not a panel click at all.
    /// </summary>
    public static bool PanelClickTarget(double hitX, double hitZ, double centerX, double centerZ,
        double side, double extent, out double x, out double z)
    {
        double span = extent > 0 ? extent : DefaultExtent;
        double width = side > 0 ? side : span * 2;
        bool inside = Math.Abs(hitX - centerX) <= width * 0.5 + 0.0001 &&
                      Math.Abs(hitZ - centerZ) <= width * 0.5 + 0.0001;
        PanelPointToWorld(hitX, hitZ, centerX, centerZ, side, span, out x, out z);
        x = Math.Max(centerX - span, Math.Min(centerX + span, x));
        z = Math.Max(centerZ - span, Math.Min(centerZ + span, z));
        return inside;
    }

    /// <summary>
    /// True for the panel and the clones the view makes of its templates. A click on any of them
    /// belongs to the map: it must not select, and it must not order the ground behind the panel.
    /// </summary>
    public static bool IsPanelActor(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;
        return name == PanelName ||
               name.StartsWith(CellTemplateName, StringComparison.Ordinal) ||
               name.StartsWith(DotTemplateName, StringComparison.Ordinal);
    }

    /// <summary>
    /// The world rectangle a drag on the panel covers. Either corner may come first, and a drag
    /// that wandered outside the panel is clipped back to what the panel shows.
    /// </summary>
    public static void DragRect(double fromX, double fromY, double toX, double toY,
        double centerX, double centerZ, double panelSize, double extent,
        out double minX, out double minZ, out double maxX, out double maxZ)
    {
        PanelToWorld(ClampPanel(fromX, panelSize), ClampPanel(fromY, panelSize),
            centerX, centerZ, panelSize, extent, out double ax, out double az);
        PanelToWorld(ClampPanel(toX, panelSize), ClampPanel(toY, panelSize),
            centerX, centerZ, panelSize, extent, out double bx, out double bz);
        minX = Math.Min(ax, bx);
        maxX = Math.Max(ax, bx);
        minZ = Math.Min(az, bz);
        maxZ = Math.Max(az, bz);
    }

    /// <summary>True when a world point is inside a world rectangle.</summary>
    public static bool InRect(double minX, double minZ, double maxX, double maxZ,
        double x, double z)
        => x >= minX && x <= maxX && z >= minZ && z <= maxZ;

    /// <summary>
    /// The colour one cell draws: never-seen ground is solid fog whatever is under it; a seen water
    /// cell is blue, dimmer where it is only remembered; land is green, dimmer where remembered.
    /// This is Flax's <c>ColourOf</c> from <c>Bridge/MinimapView.cs:160</c>, as numbers the view can
    /// hand to <c>renderer.material.color</c>.
    /// </summary>
    public static MinimapColour TintOf(MinimapCell cell)
    {
        if (cell.Fog == FogState.Unexplored)
            return new MinimapColour(0.03f, 0.03f, 0.04f); // never seen: solid fog
        if (cell.Water)
        {
            return cell.Fog == FogState.Visible
                ? new MinimapColour(0.12f, 0.3f, 0.55f)
                : new MinimapColour(0.09f, 0.19f, 0.32f);
        }
        return cell.Fog == FogState.Visible
            ? new MinimapColour(0.28f, 0.45f, 0.29f)
            : new MinimapColour(0.2f, 0.3f, 0.21f); // remembered terrain, dimmed
    }

    /// <summary>
    /// True when a cell is worth drawing. Never-seen ground is not drawn at all: the dark already
    /// says nothing is known there, so a clone for it would cost an actor and a material for no
    /// information. This is the rule that keeps the view's clone pool small.
    /// </summary>
    public static bool IsDrawn(MinimapCell cell) => cell.Fog != FogState.Unexplored;

    /// <summary>How many cells of a snapshot are drawn — one clone each, and no more.</summary>
    public static int DrawnCount(MinimapSnapshot snapshot)
    {
        if (snapshot == null || snapshot.Cells == null)
            return 0;
        int drawn = 0;
        for (int i = 0; i < snapshot.Cells.Length; i++)
        {
            if (IsDrawn(snapshot.Cells[i]))
                drawn++;
        }
        return drawn;
    }

    /// <summary>True unless a sheet turned the text mode off (`MinimapText 0`).</summary>
    public static bool TextEnabled(EventVariables variables)
    {
        if (variables == null || !variables.HasGlobal(TextVariable))
            return true;
        return variables.GetGlobal(TextVariable).AsNumber() != 0;
    }

    /// <summary>
    /// The cheap text mode (61d): one character per snapshot cell, rows joined by newlines — `.` for
    /// ground never seen, `#` for seen land, `~` for seen water, and a letter for a unit that stands
    /// in the cell: `@` for the local player, `x` for anyone else, `*` when the unit is selected. A
    /// unit wins over the ground under it, and a later unit in the same cell wins over an earlier one.
    /// No actors are made, so a scene can show the map with one `Text` and nothing else.
    /// </summary>
    public static string TextGrid(MinimapSnapshot snapshot)
    {
        if (snapshot == null || snapshot.Columns <= 0 || snapshot.Rows <= 0)
            return "";

        int columns = snapshot.Columns;
        int rows = snapshot.Rows;
        var chars = new char[columns * rows];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                MinimapCell cell = snapshot.CellAt(column, row);
                chars[row * columns + column] =
                    cell.Fog == FogState.Unexplored ? '.' : cell.Water ? '~' : '#';
            }
        }

        for (int i = 0; i < snapshot.Units.Count; i++)
        {
            MinimapUnit unit = snapshot.Units[i];
            WorldToPanel(unit.X, unit.Z, snapshot.CenterX, snapshot.CenterZ, columns,
                snapshot.Extent, out double panelX, out double panelY);
            int column = (int)Math.Floor(panelX);
            int row = (int)Math.Floor(panelY);
            if (column < 0 || row < 0 || column >= columns || row >= rows)
                continue;
            chars[row * columns + column] = unit.Selected ? '*' : unit.Player == 0 ? '@' : 'x';
        }

        var text = new System.Text.StringBuilder(columns * rows + rows);
        for (int row = 0; row < rows; row++)
        {
            if (row > 0)
                text.Append('\n');
            text.Append(chars, row * columns, columns);
        }
        return text.ToString();
    }

    /// <summary>
    /// The world point at the middle of one panel cell, for a view that lays cells flat on the
    /// ground: column 0 is the panel's west edge and row 0 its north edge, so row 0 is at +Z.
    /// </summary>
    public static void CellCenter(int column, int row, int columns, double side,
        double centerX, double centerZ, out double worldX, out double worldZ)
    {
        int grid = columns > 0 ? columns : DefaultGrid;
        double cell = (side > 0 ? side : DefaultExtent * 2) / grid;
        worldX = centerX - side * 0.5 + (column + 0.5) * cell;
        worldZ = centerZ + side * 0.5 - (row + 0.5) * cell;
    }

    /// <summary>The dot colour: blue for the local player (0), red for anyone else, white when
    /// selected — Flax's unit colours from <c>Bridge/MinimapView.cs:75</c>.</summary>
    public static MinimapColour UnitTint(int player, bool selected)
    {
        if (selected)
            return new MinimapColour(1f, 0.9f, 0.3f);
        return player == 0
            ? new MinimapColour(0.35f, 0.75f, 1f)
            : new MinimapColour(1f, 0.4f, 0.35f);
    }

    /// <summary>An engine colour, for a view that sets <c>renderer.material.color</c>.</summary>
    public static Misty.Color ToColour(MinimapColour colour)
        => new Misty.Color(colour.R, colour.G, colour.B, 1f);

    /// <summary>A number that changes when the colour changes, so a view can skip unchanged cells.</summary>
    public static int TintHash(MinimapColour colour)
        => (int)System.Math.Round(colour.R * 255) |
           ((int)System.Math.Round(colour.G * 255) << 8) |
           ((int)System.Math.Round(colour.B * 255) << 16);

    /// <summary>
    /// One minimap frame: terrain and fog sampled per cell, the units still visible to the local
    /// player, and where the main camera is looking. <paramref name="terrain"/> is what makes a
    /// marked water cell read as water; without one every cell is land and nothing tints blue.
    /// </summary>
    public static MinimapSnapshot Build(EventVariables variables, TerrainMap terrain,
        FogOfWarManager fog, int player, double focusX, double focusZ,
        double viewWorldWidth, double viewWorldDepth, IReadOnlyList<MinimapUnit> units)
    {
        double extent = ExtentFrom(variables);
        double size = SizeFrom(variables);
        int grid = GridFrom(variables);
        var snapshot = new MinimapSnapshot
        {
            Columns = grid,
            Rows = grid,
            CenterX = focusX,
            CenterZ = focusZ,
            Extent = extent,
            PanelSize = size,
            Cells = new MinimapCell[grid * grid],
        };

        double cellPixels = size / grid;
        for (int row = 0; row < grid; row++)
        {
            for (int column = 0; column < grid; column++)
            {
                PanelToWorld((column + 0.5) * cellPixels, (row + 0.5) * cellPixels,
                    focusX, focusZ, size, extent, out double x, out double z);
                snapshot.Cells[row * grid + column] = new MinimapCell
                {
                    Fog = fog == null ? FogState.Visible : fog.StateAt(player, x, z),
                    Water = terrain != null && terrain.KindAt(x, z) != UnitTypes.Ground.Land,
                };
            }
        }

        if (units != null)
        {
            foreach (MinimapUnit unit in units)
            {
                if (Math.Abs(unit.X - focusX) > extent || Math.Abs(unit.Z - focusZ) > extent)
                    continue;
                snapshot.Units.Add(unit);
            }
        }

        double scale = Scale(size, extent);
        snapshot.ViewWidth = Math.Max(0, viewWorldWidth) * scale;
        snapshot.ViewHeight = Math.Max(0, viewWorldDepth) * scale;
        snapshot.ViewX = size * 0.5 - snapshot.ViewWidth * 0.5;
        snapshot.ViewY = size * 0.5 - snapshot.ViewHeight * 0.5;
        return snapshot;
    }

    private static double Scale(double panelSize, double extent)
    {
        double span = extent > 0 ? extent * 2 : DefaultExtent * 2;
        return (panelSize > 0 ? panelSize : DefaultSize) / span;
    }

    private static double ClampPanel(double value, double panelSize)
    {
        if (value < 0)
            return 0;
        if (value > panelSize)
            return panelSize;
        return value;
    }
}
