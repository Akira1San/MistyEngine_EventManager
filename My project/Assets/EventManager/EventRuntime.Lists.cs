using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// List and grid painting (section 63 step 5): list rows, the 1-D and 2-D grids, the icon pools, and the row/slot lookups the painters use. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    private void FillList(EventContext context, string listName, Inventory bag)
    {
        List<string> rows = ListOf(listName);
        rows.Clear();
        rows.AddRange(bag.Names());
        PaintList(context, listName, rows);
    }

    private void ClearList(EventContext context, string listName)
    {
        List<string> rows = ListOf(listName);
        rows.Clear();
        PaintList(context, listName, rows);
    }

    private void AddListRow(EventContext context, string listName, string value)
    {
        List<string> rows = ListOf(listName);
        rows.Add(value ?? "");
        PaintList(context, listName, rows);
    }

    private void SetListRow(EventContext context, string listName, int oneBasedIndex, string value)
    {
        List<string> rows = ListOf(listName);
        int index = oneBasedIndex - 1;
        while (rows.Count <= index)
            rows.Add("");
        rows[index] = value ?? "";
        PaintList(context, listName, rows);
    }

    /// <summary>`remove &lt;value&gt; from list &lt;thing&gt;` (round 2 §9.5): the first row holding
    /// that value (case-insensitive, like names elsewhere) comes out and the list repaints;
    /// absent is a silent no-op.</summary>
    private void RemoveListRow(EventContext context, string listName, string value)
    {
        List<string> rows = ListOf(listName);
        for (int i = 0; i < rows.Count; i++)
        {
            if (string.Equals(rows[i], value ?? "", StringComparison.OrdinalIgnoreCase))
            {
                rows.RemoveAt(i);
                break;
            }
        }
        PaintList(context, listName, rows);
    }

    /// <summary>One row's text for `row &lt;n&gt; of list &lt;thing&gt;` reads (round 2 §9.5):
    /// 1-based, empty outside the list. Never creates the list — a read is not a write.</summary>
    public string ListRowText(string listName, int oneBasedIndex)
    {
        if (string.IsNullOrEmpty(listName))
            listName = "List";
        if (oneBasedIndex < 1 || !lists.TryGetValue(listName, out List<string> rows))
            return "";
        int index = oneBasedIndex - 1;
        return index < rows.Count ? (rows[index] ?? "") : "";
    }

    /// <summary>Parses a carried row-read name (`row 2 of list BagList`, the shape the value
    /// readers build) into its 1-based row and list name. False for anything else, so an
    /// ordinary variable that happens to start with `row` still reads as itself.</summary>
    internal static bool TryParseListRowName(string name, out int oneBasedIndex, out string listName)
    {
        oneBasedIndex = 0;
        listName = "";
        if (string.IsNullOrEmpty(name) || !name.StartsWith("row ", StringComparison.OrdinalIgnoreCase))
            return false;
        string rest = name.Substring(4).TrimStart();
        int space = rest.IndexOf(' ');
        if (space < 0 || !int.TryParse(rest.Substring(0, space), out int number) || number < 1)
            return false;
        string tail = rest.Substring(space).TrimStart();
        const string marker = "of list ";
        if (!tail.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
            return false;
        listName = tail.Substring(marker.Length).Trim();
        if (listName.Length == 0)
            return false;
        oneBasedIndex = number;
        return true;
    }

    private List<string> ListOf(string listName)
    {
        if (string.IsNullOrEmpty(listName))
            listName = "List";
        if (!lists.TryGetValue(listName, out List<string> rows))
        {
            rows = new List<string>();
            lists[listName] = rows;
        }
        return rows;
    }

    /// <summary>`add to backlog` painting (62j, Flax `FlaxActions.SetBacklog`): the newest lines
    /// fill the scene's authored `BacklogRow1..n` labels through the list painter, anchored the
    /// Flax way — the newest line in the last row. Unfilled rows blank rather than hide (Misty
    /// finds rows by name among active actors only, so a hidden row would vanish from the next
    /// repaint). No rows at all warns once, and only when a line was actually added (a repaint
    /// at scene start, before any panel loads, is not a mistake). The context is unused by the
    /// list painter; the scene-start repaint passes null.</summary>
    private void PaintBacklog(EventContext context, bool warnIfMissing)
    {
        int authored = 0;
        while (FindRowActor("Backlog", authored + 1) != null)
            authored++;
        if (authored == 0)
        {
            if (warnIfMissing)
                WarnOnce("backlog-rows",
                    "I couldn't find the backlog. Create one actor per visible line, named \u201CBacklogRow1\u201D, \u201CBacklogRow2\u201D, \u2026 (under a \u201CBacklogList\u201D panel if the list is long).");
            return;
        }
        List<BacklogLine> recent = backlog.Recent(authored);
        var rows = new List<string>(recent.Count);
        foreach (BacklogLine line in recent)
            rows.Add(line.Text);
        PaintList(context, "Backlog", rows);
    }

    private void PaintList(EventContext context, string listName, List<string> rows)
    {
        if (string.IsNullOrEmpty(listName))
            listName = "List";
        // Paint every authored row and blank the ones the list no longer fills: `clear list` (or a
        // shorter refill) must not leave the old labels behind.
        for (int i = 0; i < MaxCells; i++)
        {
            GameObject go = FindRowActor(listName, i + 1);
            if (go == null)
                continue;
            Text label = go.GetComponentInChildren<Text>();
            if (label != null)
                label.text = i < rows.Count ? (rows[i] ?? "") : "";
        }
    }

    private void FillGrid(EventContext context, string gridName, Inventory bag)
    {
        bag.FillGrid();
        PaintGrid(context, gridName, bag);
    }

    private void PaintGrid(EventContext context, string gridName, Inventory bag)
    {
        if (string.IsNullOrEmpty(gridName))
            gridName = "BagGrid";
        for (int slot = 0; slot < MaxCells; slot++)
        {
            GameObject go = FindSlotActor(gridName, slot + 1);
            if (go == null)
                continue;
            Text label = go.GetComponentInChildren<Text>();
            if (label != null)
                label.text = bag.SlotText(slot + 1);
        }
    }

    /// <summary>Paints the 2-D inventory block (Task 59d, dimming Task 59c-Part C, icons Task
    /// 59e): the item's name (with its stack count) on its top-left cell, covered cells blank, their
    /// slot image dimmed grey and carrying a dimmed copy of the item's icon — the item reads as one
    /// thing spanning its footprint — every
    /// other cell back to normal. Item icons are parked templates named `Icon&lt;ItemName&gt;` (source
    /// image set in the editor; the C# `Image` API has no texture setter): a small pool clones
    /// each template once and the painter moves the live instance into the item's top-left cell
    /// on every repaint, hiding it when the item leaves — one authored template per item type,
    /// no per-cell copies. A block with no authored slots is skipped. The flat `fill grid`
    /// painter above is the older one-cell-per-stack list and is untouched — two blocks, one
    /// owner each.</summary>
    private static readonly Color CoveredCellColor = new Color(0.45f, 0.45f, 0.45f, 1f);
    private static readonly Color NormalCellColor = new Color(1f, 1f, 1f, 1f);

    private void PaintGrid2D(GameObject owner, Inventory bag)
    {
        if (bag == null || bag.GridModel == null)
            return;
        string block = string.IsNullOrEmpty(bag.GridBlockName) ? DefaultInventoryBlock : bag.GridBlockName;
        if (FindSlotActor(block, 1) == null)
            return;
        GridInventory grid = bag.GridModel;
        var needed = new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
        var neededCovered = new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
        for (int slot = 1; slot <= grid.CellCount; slot++)
        {
            GameObject go = FindSlotActor(block, slot);
            if (go == null)
                continue;
            GridItem item = grid.ItemAt(slot - 1);
            bool topLeft = item != null && item.Y * grid.Width + item.X == slot - 1;
            Text label = go.GetComponentInChildren<Text>();
            if (label != null)
                label.text = topLeft
                    ? DisplayNameFor(owner, item.Name) + (item.Count > 1 ? " x" + item.Count : "")
                    : "";
            Image image = go.GetComponent<Image>();
            if (image != null)
                image.color = item != null && !topLeft ? CoveredCellColor : NormalCellColor;
            if (topLeft)
            {
                if (!needed.TryGetValue(item.Name, out List<GameObject> cells))
                {
                    cells = new List<GameObject>();
                    needed[item.Name] = cells;
                }
                cells.Add(go);
            }
            else if (item != null)
            {
                if (!neededCovered.TryGetValue(item.Name, out List<GameObject> coveredCells))
                {
                    coveredCells = new List<GameObject>();
                    neededCovered[item.Name] = coveredCells;
                }
                coveredCells.Add(go);
            }
        }
        // The demo combine panel's staging cells (`CombineGridSlot1/2`, holding the sheet's
        // `CombineFirst`/`CombineSecond` names on the bag owner) join the same icon reconcile
        // as bag anchors, so a staged item shows its picture beside its label. Absent cells or
        // empty vars are skipped; a missing template keeps the text-only look.
        if (owner != null)
        {
            for (int i = 1; i <= 2; i++)
            {
                string varName = i == 1 ? "CombineFirst" : "CombineSecond";
                string staged = Variables.HasLocal(owner, varName)
                    ? Variables.GetLocal(owner, varName).AsText() : "";
                if (string.IsNullOrEmpty(staged))
                    continue;
                GameObject cell = FindSlotActor("CombineGrid", i);
                if (cell == null)
                    continue;
                if (!needed.TryGetValue(staged, out List<GameObject> stagedCells))
                {
                    stagedCells = new List<GameObject>();
                    needed[staged] = stagedCells;
                }
                stagedCells.Add(cell);
            }
        }
        ReconcileIcons(needed, neededCovered);
    }

    /// <summary>
    /// Moves the live icon pools onto the cells that need pictures this repaint: each top-left
    /// item gets its type's next live icon parented into its cell (identity by occurrence), each
    /// covered cell gets a dimmed clone from the covered pool, and icons whose item left the
    /// grid hide. Templates are cloned once from a parked actor named
    /// `Icon&lt;ItemName&gt;` (active GameObject, Image disabled in the editor so the park is
    /// invisible but findable); a missing template warns once and the cell stays text-only.
    /// </summary>
    private void ReconcileIcons(Dictionary<string, List<GameObject>> needed,
                                Dictionary<string, List<GameObject>> neededCovered)
    {
        ReconcileIconPool(liveIcons, needed, false);
        ReconcileIconPool(liveCoveredIcons, neededCovered, true);
    }

    private void ReconcileIconPool(Dictionary<string, List<GameObject>> poolByName,
                                   Dictionary<string, List<GameObject>> needed, bool covered)
    {
        foreach (KeyValuePair<string, List<GameObject>> pair in poolByName)
        {
            int want = needed.TryGetValue(pair.Key, out List<GameObject> cells) ? cells.Count : 0;
            for (int i = want; i < pair.Value.Count; i++)
                if (pair.Value[i] != null)
                    pair.Value[i].SetActive(false);
        }
        foreach (KeyValuePair<string, List<GameObject>> pair in needed)
        {
            for (int i = 0; i < pair.Value.Count; i++)
            {
                GameObject icon = EnsureLiveIcon(poolByName, pair.Key, i, covered);
                if (icon == null)
                    continue;
                icon.transform.SetParent(pair.Value[i].transform, false);
                if (covered)
                {
                    Image image = icon.GetComponent<Image>();
                    if (image != null)
                        image.color = CoveredCellColor;
                }
                icon.SetActive(true);
            }
        }
    }

    private GameObject EnsureLiveIcon(Dictionary<string, List<GameObject>> poolByName, string bagName, int index, bool covered)
    {
        if (!poolByName.TryGetValue(bagName, out List<GameObject> pool))
        {
            pool = new List<GameObject>();
            poolByName[bagName] = pool;
        }
        if (index < pool.Count && pool[index] != null)
            return pool[index];
        GameObject template = FindActor("Icon" + bagName) as GameObject;
        if (template == null)
        {
            WarnOnce("icontemplate:" + bagName,
                "no template actor named `Icon" + bagName + "` for item icons \u2014 cells show text only " +
                "(park one under an active container with its Image source set and Image disabled).");
            return null;
        }
        GameObject clone = Misty.Object.Instantiate(template, template.transform.position,
            template.transform.rotation);
        if (clone == null)
            return null;
        clone.name = "Icon" + bagName + (covered ? " (covered)" : " (live)");
        Image image = clone.GetComponent<Image>();
        if (image != null)
            image.enabled = true;
        pool.Add(clone);
        return clone;
    }

    /// <summary>How many authored rows/slots a runtime list or grid paints (the same cap the grid
    /// has always used).</summary>
    private const int MaxCells = 64;

    /// <summary>The actor for row `oneBased` of `listName`: Flax's `&lt;List&gt;Row&lt;n&gt;`, then
    /// the port's legacy `&lt;List&gt;&lt;n&gt;`, then a `Row&lt;n&gt;` child of an actor named
    /// `&lt;List&gt;`.</summary>
    private GameObject FindRowActor(string listName, int oneBased)
    {
        GameObject go = World.FindActor(listName + "Row" + oneBased) as GameObject;
        if (go == null)
            go = World.FindActor(listName + oneBased) as GameObject;
        if (go == null)
            go = FindChildActor(listName, "Row" + oneBased);
        return go;
    }

    /// <summary>The actor for slot `oneBased` of `gridName`: `&lt;Grid&gt;Slot&lt;n&gt;`, then the
    /// port's legacy `&lt;Grid&gt;&lt;n&gt;`, then a `Slot&lt;n&gt;` child of an actor named
    /// `&lt;Grid&gt;`.</summary>
    private GameObject FindSlotActor(string gridName, int oneBased)
    {
        GameObject go = World.FindActor(gridName + "Slot" + oneBased) as GameObject;
        if (go == null)
            go = World.FindActor(gridName + oneBased) as GameObject;
        if (go == null)
            go = FindChildActor(gridName, "Slot" + oneBased);
        return go;
    }

    /// <summary>A direct child of the actor named `container` with this name, or null.</summary>
    private GameObject FindChildActor(string container, string childName)
    {
        GameObject parent = World.FindActor(container) as GameObject;
        if (parent == null)
            return null;
        Transform child = parent.transform.Find(childName);
        return child != null ? child.gameObject : null;
    }
}
