using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The drawing half of the minimap (Flax Task 24, sub-slice 61b): a scene-authored panel takes the
/// snapshot from <see cref="Minimap"/> and puts it in the world with pooled clones.
///
/// <b>What a scene must hold</b> (three actors, all authored by hand — this engine cannot build a
/// UI hierarchy from code, so the panel has to be placed in the scene).
/// <c>Assets/Scenes/MinimapTest.scene</c> is the acceptance scene that holds them. Use a 1 m Cube
/// for the panel and the templates, not the 10 m <c>Plane</c> mesh: the panel's side is read from
/// <c>localScale.x</c> as metres, so the mesh itself must be one metre wide:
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
/// <b>What it does:</b> every <see cref="MinimapUpdateSeconds"/> it builds one snapshot and draws it.
/// <b>Only seen ground is drawn</b> (<see cref="Minimap.IsDrawn"/>): never-seen cells are simply not
/// drawn, so the clone pool holds one clone per explored or visible cell, not one per grid square —
/// a 32×32 panel over a dark map draws nothing at all. Each drawn cell is coloured from
/// <see cref="Minimap.TintOf"/>, so marked water is blue and remembered ground is dim. Only a cell
/// whose colour changed writes to its material, because setting a colour copies through the native
/// API. A dot is placed at its unit's point and coloured by <see cref="Minimap.UnitTint"/>: blue for
/// the local player, red for anyone else, and yellow when selected.
///
/// <b>The pool:</b> clones are made once and reused. A clone is handed to a cell when the fog first
/// shows it and handed back when the fog forgets it, so a map that stays explored keeps its clones
/// alive and a cell that goes dark costs nothing. The pool only grows, never shrinks, and never past
/// one clone per grid square.
///
/// <b>Globals it reads</b> (all from <see cref="Minimap"/>): <c>Minimap</c> (0 hides the drawn cells
/// and dots), <c>MinimapGrid</c>, <c>MinimapExtent</c>. <c>MinimapSize</c> is not used by the world
/// panel — the panel's own scale is its size.
/// </summary>
public partial class EventRuntime
{
    public const string MinimapPanelName = Minimap.PanelName;
    public const string MinimapCellTemplateName = Minimap.CellTemplateName;
    public const string MinimapDotTemplateName = Minimap.DotTemplateName;
    public const string MinimapTextActorName = Minimap.TextActorName;

    /// <summary>How often the panel redraws, in seconds — the snapshot walks every cell.</summary>
    public const double MinimapUpdateSeconds = 0.2;

    /// <summary>A cell clone's height above the panel, so it is not z-fighting with it.</summary>
    private const float MinimapCellLift = 0.02f;

    private class MinimapView
    {
        public GameObject Panel;
        public float Side;
        public int Grid;
        public float CellSize;

        /// <summary>The cell template, found once and kept.</summary>
        public GameObject CellTemplate;
        public bool CellTemplateMissing;

        /// <summary>Every cell clone ever made, reused: one per cell the fog has shown so far.</summary>
        public readonly List<GameObject> CellClones = new List<GameObject>();
        public readonly List<Renderer> CellRenderers = new List<Renderer>();
        /// <summary>Each clone's last colour, as a hash, so only changed clones write a material.</summary>
        public readonly List<int> CellTint = new List<int>();
        /// <summary>Clones no cell holds, ready to be handed out again.</summary>
        public readonly Stack<int> FreeCellSlots = new Stack<int>();
        /// <summary>Grid index (row * Grid + column) → the clone that draws it. Only seen cells
        /// have an entry, which is what keeps the pool small.</summary>
        public readonly Dictionary<int, int> SlotOfCell = new Dictionary<int, int>();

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

    /// <summary>How many cell clones exist — one per cell the fog has shown, at most one per square.</summary>
    public int MinimapCellClones => minimapView != null ? minimapView.CellClones.Count : 0;

    /// <summary>How many cell clones are drawing a cell right now.</summary>
    public int MinimapCellsDrawn => minimapView != null ? minimapView.SlotOfCell.Count : 0;

    /// <summary>True when the pointer went down on the panel: the selection and order layers skip
    /// that click, so a map click cannot select or order the ground behind the panel.</summary>
    private bool minimapAtePointer;

    /// <summary>The scene's text label for the cheap mode, and its last written string.</summary>
    private Text minimapTextBox;
    private string minimapLastText;

    /// <summary>True once `MinimapText` was looked for and not found, so the lookup is not repeated.</summary>
    private bool minimapTextMissing;

    /// <summary>True between a press on the panel and the button's release — the held-button pan.</summary>
    private bool minimapPanHeld;

    /// <summary>True once a panel click has moved the camera, and where it asked to look (world m).</summary>
    public bool MinimapHasPanTarget { get; private set; }
    public double MinimapPanTargetX { get; private set; }
    public double MinimapPanTargetZ { get; private set; }

    /// <summary>
    /// The click half (61c): a press on the panel, or a drag that started on it, maps the hit back to
    /// a map point with <see cref="Minimap.PanelClickTarget"/> and moves the camera over that point,
    /// keeping its height and its look direction. Flax's drag-to-pan on the panel is this held-button
    /// pan: hold the button and the view follows the pointer across the map.
    ///
    /// A click that hits the panel, a cell clone or a dot is used up here. Any other click is left
    /// alone, so selecting and ordering work as they did. With no panel in the scene this costs one
    /// name lookup on the press frame and nothing else.
    /// </summary>
    private void TickMinimapInput()
    {
        minimapAtePointer = false;
        bool pressed = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
        bool held = Input.GetMouseButton(0) || Input.GetMouseButton(1);
        if (!pressed && !(minimapPanHeld && held))
        {
            // A release ends the pan; no click is used up.
            if (!held)
                minimapPanHeld = false;
            return;
        }

        Camera cam = PointerCamera();
        if (cam == null)
            return;
        GameObject panel = minimapView != null ? minimapView.Panel : null;
        if (panel == null || !panel.activeSelf)
        {
            if (!pressed)
                return;
            panel = GameObject.Find(MinimapPanelName);
            if (panel == null)
                return;
        }

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (!Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
            return;
        if (hit.collider == null || !Minimap.IsPanelActor(hit.collider.gameObject.name))
            return;

        minimapAtePointer = true;
        minimapPanHeld = held;

        EventVariables globals = sheetsControllerVariables;
        Vector3 centre = panel.transform.position;
        float side = panel.transform.localScale.x;
        if (side <= 0.01f)
            side = (float)(Minimap.ExtentFrom(globals) * 2);
        if (!Minimap.PanelClickTarget(hit.point.x, hit.point.z, centre.x, centre.z, side,
                Minimap.ExtentFrom(globals), out double x, out double z))
            return;
        PanCameraTo(x, z);
    }

    /// <summary>
    /// Moves the camera in XZ so it stands over <paramref name="x"/>, <paramref name="z"/>, keeping
    /// its height and rotation. A manual pan wins over `camera follows`, because the follow would put
    /// the camera straight back, so the follow is cleared here as `camera free` clears it.
    /// </summary>
    private void PanCameraTo(double x, double z)
    {
        Camera cam = Camera.main;
        if (cam == null)
            return;
        MinimapHasPanTarget = true;
        MinimapPanTargetX = x;
        MinimapPanTargetZ = z;
        // A map click takes the camera: every follow, snap and aim is released (60d).
        if (cameraState != null)
            cameraState.Release();
        if (freeCameraArmed)
        {
            // The free camera (60a) owns the transform, so the pan moves its focus instead; the rig
            // puts the camera there on its next tick.
            freePanX = x;
            freePanZ = z;
            ApplyFreeCamera();
            return;
        }
        Vector3 position = cam.transform.position;
        if (Math.Abs(position.x - x) < 0.0001 && Math.Abs(position.z - z) < 0.0001)
            return;
        cam.transform.position = new Vector3((float)x, position.y, (float)z);
    }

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

        if (minimapView.Grid != grid)
        {
            // A new grid changes what a cell index means, so the old assignment cannot be kept. The
            // clones stay in the pool, free to be handed out again, and are resized for the new grid.
            HideAllCellClones();
            minimapView.SlotOfCell.Clear();
            minimapView.Grid = grid;
            ResizeCellClones(side);
        }
        if (Math.Abs(minimapView.Side - side) > 0.0001f)
            ResizeCellClones(side);

        Vector3 center = panel.transform.position;
        MinimapFrame = Minimap.Build(globals, Terrain, Fog, 0, center.x, center.z, side, side,
            CollectMinimapUnits());

        DrawMinimapCells();
        DrawMinimapDots();
        DrawMinimapText();
    }

    /// <summary>
    /// The cheap text mode (61d): a scene-authored `Text` actor called `MinimapText` gets one
    /// character per snapshot cell from <see cref="Minimap.TextGrid"/>, so the map can be read with
    /// no cell or dot clones at all — the mode makes no actors, so it is the cheap one. The string is
    /// written only when it changed, because a write copies it through the native API. `MinimapText 0`
    /// turns the mode off. No text actor is not an error: the panel then draws alone.
    /// </summary>
    private void DrawMinimapText()
    {
        if (!Minimap.TextEnabled(sheetsControllerVariables))
            return;
        if (minimapTextBox == null && !minimapTextMissing)
        {
            GameObject go = GameObject.Find(MinimapTextActorName);
            minimapTextBox = go != null ? go.GetComponent<Text>() : null;
            if (minimapTextBox == null && go != null)
                minimapTextBox = go.GetComponentInChildren<Text>();
            if (minimapTextBox == null)
            {
                minimapTextMissing = true;
                return;
            }
        }
        if (minimapTextBox == null || MinimapFrame == null)
            return;

        string text = Minimap.TextGrid(MinimapFrame);
        if (text == minimapLastText)
            return;
        minimapLastText = text;
        minimapTextBox.text = text;
    }

    /// <summary>Finds the cell template once, and warns once if the scene has none.</summary>
    private bool EnsureCellTemplate()
    {
        if (minimapView.CellTemplate == null && !minimapView.CellTemplateMissing)
        {
            minimapView.CellTemplate = GameObject.Find(MinimapCellTemplateName);
            if (minimapView.CellTemplate == null)
            {
                minimapView.CellTemplateMissing = true;
                if (warnedActions.Add("minimap-cell:" + MinimapCellTemplateName))
                    Debug.Log("EventRuntime: the minimap needs an actor called \"" + MinimapCellTemplateName +
                              "\" — one flat quad it clones per seen cell. Put it in the scene, hidden if you like.");
            }
        }
        return minimapView.CellTemplate != null;
    }

    /// <summary>
    /// Draws the seen cells and nothing else: the fog decides which cells get a clone. A cell that
    /// goes dark gives its clone back to the pool; a seen cell that has none takes a free one, or a
    /// new one, and keeps it. Nothing is written when the colour did not change.
    /// </summary>
    private void DrawMinimapCells()
    {
        MinimapSnapshot frame = MinimapFrame;
        if (frame == null || minimapView == null)
            return;
        if (!EnsureCellTemplate())
            return;

        GameObject panel = minimapView.Panel;
        Vector3 origin = panel.transform.position;
        origin.y += MinimapCellLift;
        float cellSize = minimapView.CellSize;
        Vector3 templateScale = minimapView.CellTemplate.transform.localScale;

        // Give back the clones of cells the fog has forgotten — they are hidden and can be reused.
        if (minimapView.SlotOfCell.Count > 0)
        {
            var forgotten = new List<int>();
            foreach (KeyValuePair<int, int> pair in minimapView.SlotOfCell)
            {
                int column = pair.Key % minimapView.Grid;
                int row = pair.Key / minimapView.Grid;
                if (!Minimap.IsDrawn(frame.CellAt(column, row)))
                    forgotten.Add(pair.Key);
            }
            foreach (int index in forgotten)
            {
                int slot = minimapView.SlotOfCell[index];
                minimapView.SlotOfCell.Remove(index);
                minimapView.FreeCellSlots.Push(slot);
                GameObject clone = minimapView.CellClones[slot];
                if (clone != null)
                    clone.SetActive(false);
            }
        }

        for (int row = 0; row < minimapView.Grid; row++)
        {
            for (int column = 0; column < minimapView.Grid; column++)
            {
                MinimapCell sample = frame.CellAt(column, row);
                if (!Minimap.IsDrawn(sample))
                    continue;

                int index = row * minimapView.Grid + column;
                if (!minimapView.SlotOfCell.TryGetValue(index, out int slot))
                {
                    slot = TakeCellSlot(cellSize, templateScale);
                    minimapView.SlotOfCell[index] = slot;
                    minimapView.CellTint[slot] = int.MinValue;
                }

                GameObject cell = minimapView.CellClones[slot];
                if (cell == null)
                    continue;

                Minimap.CellCenter(column, row, minimapView.Grid,
                    minimapView.Side, origin.x, origin.z, out double x, out double z);
                cell.transform.position = new Vector3((float)x, origin.y, (float)z);
                if (!cell.activeSelf)
                    cell.SetActive(true);

                int tint = Minimap.TintHash(Minimap.TintOf(sample));
                if (tint == minimapView.CellTint[slot])
                    continue;
                minimapView.CellTint[slot] = tint;
                Renderer renderer = minimapView.CellRenderers[slot];
                if (renderer != null)
                    renderer.material.color = Minimap.ToColour(Minimap.TintOf(sample));
            }
        }
    }

    /// <summary>Gives out a clone: a freed one, or a new one if the pool has none left.</summary>
    private int TakeCellSlot(float cellSize, Vector3 templateScale)
    {
        if (minimapView.FreeCellSlots.Count > 0)
            return minimapView.FreeCellSlots.Pop();

        GameObject template = minimapView.CellTemplate;
        bool wasActive = template.activeSelf;
        if (!wasActive)
            template.SetActive(true);

        GameObject clone = Misty.Object.Instantiate(template, template.transform.position,
            template.transform.rotation);
        clone.name = MinimapCellTemplateName + " " + minimapView.CellClones.Count;
        clone.transform.localScale = new Vector3(cellSize, templateScale.y, cellSize);
        Renderer renderer = clone.GetComponent<Renderer>();
        if (renderer != null)
            renderer.enabled = true;

        // The template is the stamp, not a cell: hide it again so only clones show.
        if (!wasActive)
            template.SetActive(false);

        minimapView.CellClones.Add(clone);
        minimapView.CellRenderers.Add(renderer);
        minimapView.CellTint.Add(int.MinValue);
        return minimapView.CellClones.Count - 1;
    }

    /// <summary>Sizes every cell clone to fit a panel of <paramref name="side"/> metres.</summary>
    private void ResizeCellClones(float side)
    {
        minimapView.Side = side;
        if (minimapView.Grid <= 0)
            return;
        float cellSize = side / minimapView.Grid;
        minimapView.CellSize = cellSize;
        Vector3 templateScale = minimapView.CellTemplate != null
            ? minimapView.CellTemplate.transform.localScale
            : Vector3.one;
        for (int i = 0; i < minimapView.CellClones.Count; i++)
        {
            GameObject clone = minimapView.CellClones[i];
            if (clone != null)
                clone.transform.localScale = new Vector3(cellSize, templateScale.y, cellSize);
        }
    }

    /// <summary>Hides every cell clone and gives every one of them back to the pool — a grid change
    /// makes the old assignment meaningless, but the clones themselves are still good, so they go on
    /// the free list rather than being dropped. Nothing is created until the free list runs out.</summary>
    private void HideAllCellClones()
    {
        minimapView.FreeCellSlots.Clear();
        for (int i = 0; i < minimapView.CellClones.Count; i++)
        {
            GameObject clone = minimapView.CellClones[i];
            if (clone != null)
                clone.SetActive(false);
            minimapView.FreeCellSlots.Push(i);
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

        for (int i = 0; i < frame.Units.Count; i++)
        {
            while (minimapView.Dots.Count <= i)
            {
                GameObject clone = Misty.Object.Instantiate(template, template.transform.position,
                    template.transform.rotation);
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

    /// <summary>Shows or hides the drawn cells and dots together — what `Minimap 0` does. The panel
    /// actor is left alone, so turning the panel back on needs no scene reload. A cell clone that
    /// is showing is one the fog has shown, so they all come back with it.</summary>
    private void SetMinimapShown(bool on)
    {
        if (minimapView == null)
            return;
        foreach (int slot in minimapView.SlotOfCell.Values)
        {
            GameObject cell = minimapView.CellClones[slot];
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
