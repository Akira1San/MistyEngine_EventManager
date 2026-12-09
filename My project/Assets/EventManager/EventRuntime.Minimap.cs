using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The drawing half of the minimap (Flax Task 24, sub-slice 61b): a scene-authored panel takes the
/// snapshot from <see cref="Minimap"/> and puts it in the world with pooled clones.
///
/// <b>What a scene must hold</b> (three actors, all authored by hand — this engine cannot build a
/// UI hierarchy from code, so the panel has to be placed in the scene):
/// <list type="bullet">
/// <item><c>Minimap</c> — the panel: a flat quad lying in the world, facing up. Its
/// <c>localScale.x</c> is the panel's side in metres, so scaling the quad scales the map. Its
/// <c>position</c> is the world point the panel is centred on — the panel shows the map around
/// itself, so put it over the area of interest.</item>
/// <item><c>MinimapCell</c> — one flat quad, 1 m by 1 m, that every ground cell is a clone of. It
/// is hidden in the scene; the clones are what you see.</item>
/// <item><c>MinimapDot</c> — a small flat quad (or a disc) for one unit. Also hidden.</item>
/// </list>
///
/// <b>What it does:</b> every <see cref="UpdateSeconds"/> it builds one snapshot and draws it. A cell
/// clone is coloured from <see cref="Minimap.TintOf"/>, so marked water is blue, remembered ground is
/// dim and never-seen ground stays dark. Only cells whose colour changed are written to the material,
/// because setting a colour copies through the native API. A dot is placed at its unit's point and
/// coloured by <see cref="Minimap.UnitTint"/>: blue for the local player, red for anyone else, and
/// brighter when selected. Clones are made once and reused; a grid that shrinks hides the extras.
///
/// <b>Globals it reads</b> (all from <see cref="Minimap"/>): <c>Minimap</c> (0 hides the drawn
/// cells and dots),
/// <c>MinimapGrid</c>, <c>MinimapExtent</c>. <c>MinimapSize</c> is not used by the world panel — the
/// panel's own scale is its size.
/// </summary>
public partial class EventRuntime
{
    public const string MinimapPanelName = "Minimap";
    public const string MinimapCellTemplateName = "MinimapCell";
    public const string MinimapDotTemplateName = "MinimapDot";

    /// <summary>How often the panel redraws, in seconds — the snapshot walks every cell.</summary>
    public const double MinimapUpdateSeconds = 0.2;

    /// <summary>A cell clone's height above the panel, so it is not z-fighting with it.</summary>
    private const float MinimapCellLift = 0.02f;

    private class MinimapView
    {
        public GameObject Panel;
        public float Side;
        public int Columns;
        public float CellSize;
        public GameObject[] Cells = new GameObject[0];
        public Renderer[] CellRenderers = new Renderer[0];
        /// <summary>Each cell's last colour, as a hash, so only changed cells write a material.</summary>
        public int[] CellTint = new int[0];
        public readonly List<GameObject> Dots = new List<GameObject>();
        public readonly List<Renderer> DotRenderers = new List<Renderer>();
        /// <summary>The dot template, found once and kept — it is the same actor every update.</summary>
        public GameObject DotTemplate;
        /// <summary>True once a dot template was looked for and not found, so the warning is not
        /// repeated and the lookup is not redone each update.</summary>
        public bool DotTemplateMissing;
    }

    private MinimapView minimapView;
    private double minimapSinceUpdate = MinimapUpdateSeconds;

    /// <summary>True when a panel is drawn this frame — what a test or a HUD asks.</summary>
    public bool MinimapShown => minimapView != null && minimapView.Panel != null &&
                                minimapView.Panel.activeSelf;

    /// <summary>The last frame's snapshot, or null before the first one. Read-only for tests.</summary>
    public MinimapSnapshot MinimapFrame { get; private set; }

    /// <summary>
    /// The minimap tick. Runs after the fog tick, so cells answer the vision grid this frame. Cheap
    /// when the scene has no panel: one name lookup every <see cref="MinimapUpdateSeconds"/>.
    /// </summary>
    private void TickMinimap(double delta)
    {
        minimapSinceUpdate += delta;
        if (minimapSinceUpdate < MinimapUpdateSeconds)
            return;
        minimapSinceUpdate = 0;

        EventVariables globals = sheetsControllerVariables;
        GameObject panel = GameObject.Find(MinimapPanelName);
        if (panel == null || !Minimap.Enabled(globals))
        {
            // `Minimap 0` hides the drawn cells and dots; the panel actor itself is the author's.
            if (minimapView != null)
                SetMinimapShown(false);
            MinimapFrame = null;
            return;
        }

        if (minimapView == null || minimapView.Panel != panel)
            minimapView = new MinimapView { Panel = panel };

        float side = panel.transform.localScale.x;
        if (side <= 0.01f)
            side = (float)(Minimap.ExtentFrom(globals) * 2);
        int grid = Minimap.GridFrom(globals);

        if (minimapView.Cells.Length != grid * grid || Math.Abs(minimapView.Side - side) > 0.0001f)
            BuildMinimapCells(grid, side);

        Vector3 center = panel.transform.position;
        MinimapFrame = Minimap.Build(globals, Terrain, Fog, 0, center.x, center.z, side, side,
            CollectMinimapUnits());

        DrawMinimapCells();
        DrawMinimapDots();
    }

    /// <summary>Makes (or remakes) one cell clone per grid square, sized to fit the panel.</summary>
    private void BuildMinimapCells(int grid, float side)
    {
        GameObject template = GameObject.Find(MinimapCellTemplateName);
        if (template == null)
        {
            if (warnedActions.Add("minimap-cell:" + MinimapCellTemplateName))
                Debug.Log("EventRuntime: the minimap needs an actor called \"" + MinimapCellTemplateName +
                          "\" — one flat quad it clones per cell. Put it in the scene, hidden if you like.");
            minimapView.Cells = new GameObject[0];
            minimapView.CellRenderers = new Renderer[0];
            minimapView.CellTint = new int[0];
            return;
        }

        if (!template.activeSelf)
            template.SetActive(true);

        foreach (GameObject old in minimapView.Cells)
        {
            if (old != null)
                old.SetActive(false);
        }

        Vector3 templateScale = template.transform.localScale;
        float cellSize = side / grid;
        minimapView.Cells = new GameObject[grid * grid];
        minimapView.CellRenderers = new Renderer[grid * grid];
        minimapView.CellTint = new int[grid * grid];
        minimapView.Columns = grid;
        minimapView.Side = side;
        minimapView.CellSize = cellSize;

        for (int i = 0; i < minimapView.Cells.Length; i++)
        {
            GameObject clone = Misty.Object.Instantiate(template, template.transform.position, template.transform.rotation);
            clone.name = MinimapCellTemplateName + " " + i;
            clone.transform.localScale = new Vector3(cellSize, templateScale.y, cellSize);
            Renderer renderer = clone.GetComponent<Renderer>();
            if (renderer != null)
                renderer.enabled = true;
            minimapView.Cells[i] = clone;
            minimapView.CellRenderers[i] = renderer;
            minimapView.CellTint[i] = int.MinValue;
        }

        // The template itself is the stamp, not a cell: hide it so only the clones show.
        template.SetActive(false);
    }

    /// <summary>Colours every cell from its snapshot entry, writing only the changed ones.</summary>
    private void DrawMinimapCells()
    {
        MinimapSnapshot frame = MinimapFrame;
        if (frame == null || minimapView == null)
            return;

        if (minimapView.Cells.Length == 0)
            return;
        GameObject panel = minimapView.Panel;
        Vector3 origin = panel.transform.position;
        origin.y += MinimapCellLift;

        int columns = Math.Min(frame.Columns, minimapView.Columns);
        int rows = Math.Min(frame.Rows, columns);
        for (int row = 0; row < minimapView.Columns; row++)
        {
            for (int column = 0; column < minimapView.Columns; column++)
            {
                int index = row * minimapView.Columns + column;
                GameObject cell = minimapView.Cells[index];
                if (cell == null)
                    continue;

                if (column >= columns || row >= rows)
                {
                    cell.SetActive(false);
                    continue;
                }

                Minimap.CellCenter(column, row, minimapView.Columns,
                    minimapView.Side, origin.x, origin.z, out double x, out double z);
                cell.transform.position = new Vector3((float)x, origin.y, (float)z);
                if (!cell.activeSelf)
                    cell.SetActive(true);

                MinimapCell sample = frame.CellAt(column, row);
                int tint = Minimap.TintHash(Minimap.TintOf(sample));
                if (tint == minimapView.CellTint[index])
                    continue;
                minimapView.CellTint[index] = tint;
                Renderer renderer = minimapView.CellRenderers[index];
                if (renderer != null)
                    renderer.material.color = Minimap.ToColour(Minimap.TintOf(sample));
            }
        }
    }

    /// <summary>Places one dot per unit the local player can see, and hides the spare clones.</summary>
    private void DrawMinimapDots()
    {
        MinimapSnapshot frame = MinimapFrame;
        if (frame == null || minimapView == null)
            return;

        if (minimapView.DotTemplate == null && !minimapView.DotTemplateMissing)
        {
            minimapView.DotTemplate = GameObject.Find(MinimapDotTemplateName);
            if (minimapView.DotTemplate == null)
            {
                minimapView.DotTemplateMissing = true;
                if (warnedActions.Add("minimap-dot:" + MinimapDotTemplateName))
                    Debug.Log("EventRuntime: the minimap needs an actor called \"" + MinimapDotTemplateName +
                              "\" to mark units — one small quad it clones per unit.");
            }
        }
        GameObject template = minimapView.DotTemplate;
        if (template == null)
            return;

        if (!template.activeSelf)
            template.SetActive(true);

        Vector3 origin = minimapView.Panel.transform.position;
        origin.y += MinimapCellLift * 2f;
        float dotSize = minimapView.CellSize * 0.6f;
        Vector3 templateScale = template.transform.localScale;
        if (!template.activeSelf)
            template.SetActive(true);

        for (int i = 0; i < frame.Units.Count; i++)
        {
            while (minimapView.Dots.Count <= i)
            {
                GameObject clone = Misty.Object.Instantiate(template, template.transform.position, template.transform.rotation);
                clone.name = MinimapDotTemplateName + " " + minimapView.Dots.Count;
                clone.transform.localScale = new Vector3(dotSize, templateScale.y, dotSize);
                Renderer renderer = clone.GetComponent<Renderer>();
                if (renderer != null)
                    renderer.enabled = true;
                minimapView.Dots.Add(clone);
                minimapView.DotRenderers.Add(renderer);
            }

            // The same origin and scale the cells use: the panel is centred on the snapshot's centre
            // (its own position) and is `side` metres wide, while the snapshot samples `2 * extent`
            // metres — those two only match when the panel's scale equals twice the extent, so the
            // unit point is mapped onto the panel rather than dropped in at its raw world point.
            MinimapUnit unit = frame.Units[i];
            Minimap.WorldToPanel(unit.X, unit.Z, frame.CenterX, frame.CenterZ,
                minimapView.Side, frame.Extent, out double dotPanelX, out double dotPanelY);
            GameObject dot = minimapView.Dots[i];
            dot.transform.position = new Vector3(
                (float)(origin.x - minimapView.Side * 0.5 + dotPanelX), origin.y,
                (float)(origin.z + minimapView.Side * 0.5 - dotPanelY));
            if (unit.Selected)
                dot.transform.localScale = new Vector3(dotSize * 1.6f, templateScale.y, dotSize * 1.6f);
            else if (Math.Abs(dot.transform.localScale.x - dotSize) > 0.0001f)
                dot.transform.localScale = new Vector3(dotSize, templateScale.y, dotSize);
            if (!dot.activeSelf)
                dot.SetActive(true);

            Renderer dotRenderer = minimapView.DotRenderers[i];
            if (dotRenderer != null)
                dotRenderer.material.color = Minimap.ToColour(Minimap.UnitTint(unit.Player, unit.Selected));
        }

        for (int i = frame.Units.Count; i < minimapView.Dots.Count; i++)
        {
            if (minimapView.Dots[i] != null)
                minimapView.Dots[i].SetActive(false);
        }
    }

    /// <summary>The dots one frame shows: every actor whose sheet gave it a player slot or a vision
    /// radius, so enemies the fog has hidden are left out and the local force is drawn.</summary>
    private List<MinimapUnit> CollectMinimapUnits()
    {
        var units = new List<MinimapUnit>();
        IReadOnlyList<object> actors = World.Actors();
        for (int i = 0; i < actors.Count; i++)
        {
            object actor = actors[i];
            if (!(actor is GameObject go) || go == null)
                continue;
            if (go.name == MinimapPanelName || go.name.StartsWith(MinimapCellTemplateName) ||
                go.name.StartsWith(MinimapDotTemplateName))
                continue;
            if (!Fog.TryGetActor(actor, out FogActor _) || !Fog.IsVisibleTo(0, actor))
                continue;
            units.Add(new MinimapUnit(go.transform.position.x, go.transform.position.z,
                Fog.PlayerOf(actor), Selection.IsSelected(actor)));
        }
        return units;
    }

    /// <summary>Shows or hides the cells and dots together — what `Minimap 0` does. The panel actor
    /// is left alone, so turning the panel back on needs no scene reload.</summary>
    private void SetMinimapShown(bool on)
    {
        if (minimapView == null)
            return;
        foreach (GameObject cell in minimapView.Cells)
        {
            if (cell != null)
                cell.SetActive(on);
        }
        foreach (GameObject dot in minimapView.Dots)
        {
            if (dot != null)
                dot.SetActive(on);
        }
    }
}
