using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Pointer drag-and-drop for the 2-D inventory grid (task 68): press on a filled cell, drag a ghost
/// clone of the item's <c>Icon&lt;Name&gt;</c> template under the pointer, release over a
/// destination cell to move the item there, release outside or on the item's own footprint cancels,
/// and Escape cancels. The pure rules live in <see cref="InventoryDrag"/>; this file owns the
/// engine-facing state, the projected slot boxes, the ghost actor and the shared hold/move helpers
/// that the `hold inventory slot` and `move held item to slot` statements use too.
/// </summary>
public partial class EventRuntime
{
    private struct InventorySlotScreen
    {
        public GameObject Owner;
        public Inventory Bag;
        public DragSlotBox Box;
        public double CenterX;
        public double CenterY;
    }

    /// <summary>True on the tick a press on the inventory grid (or a drag) used up the left click:
    /// the selection mouse and the right-click order skip it, like the minimap and aim clicks.</summary>
    private bool inventoryDragAtePointer;
    /// <summary>A press started on a filled cell and the button has not come up yet.</summary>
    private bool inventoryDragHeld;
    /// <summary>The press travelled past <see cref="BoxSelect.DragThreshold"/>: it is a drag.</summary>
    private bool inventoryDragActive;
    private int inventoryDragSlot;
    /// <summary>True when this tick's hit boxes came from the Canvas screen-box layout global,
    /// so the slots are UI Rect Transforms and the world-space ghost cannot follow the pointer.</summary>
    private bool inventoryDragScreenSpace;
    private GameObject inventoryDragOwner;
    private Inventory inventoryDragBag;
    private double inventoryDragPressX;
    private double inventoryDragPressY;
    private double inventoryDragGhostDx;
    private double inventoryDragGhostDy;
    private GameObject inventoryDragGhost;
    /// <summary>Own Escape down-state: the engine's down edge can span more than one poll, so the
    /// cancel is read from a clean transition instead (the same rule as <c>PollKeyEdges</c>).</summary>
    private bool inventoryDragEscapeWasDown;
    /// <summary>Set on the tick a drag ends so the slot's UI Button click (which fires on release,
    /// before or after this tick) is swallowed once.</summary>
    private int inventoryDragClickGuard;

    /// <summary>True while a drag owns the left click, and on its release tick, so a slot's UI
    /// Button listener does not push a second GridSlotClicked for the same gesture.</summary>
    private bool InventoryDragAteClick
    {
        get { return inventoryDragActive || inventoryDragClickGuard > 0; }
    }

    /// <summary>Records one actor as holding a cell (1-based) and mirrors it to `my HeldCell`; a
    /// slot of 0 clears the hold. Shared by the two hold statements and the drag.</summary>
    private void SetHeldCell(GameObject owner, SheetInstance sheet, int slot)
    {
        if (owner != null)
        {
            if (slot > 0)
                heldCells[owner] = slot;
            else
                heldCells.Remove(owner);
        }
        if (sheet != null && sheet.Variables != null)
            sheet.Variables.SetLocal(owner, "HeldCell", ValueBox.OfNumber(slot > 0 ? slot : 0));
    }

    private void ClearHeldCell(GameObject owner, SheetInstance sheet)
    {
        SetHeldCell(owner, sheet, 0);
    }

    /// <summary>Moves the held item to the given slot (1-based), then clears the hold and repaints
    /// the 2-D block. A refused move leaves the item and the hold exactly as they were.</summary>
    private bool MoveHeldItem(GameObject owner, SheetInstance sheet, Inventory bag,
        GridInventory grid, int heldSlot, int moveSlot)
    {
        if (grid == null || !grid.Move(heldSlot - 1, moveSlot - 1))
            return false;
        ClearHeldCell(owner, sheet);
        PaintGrid2D(owner, bag);
        return true;
    }

    /// <summary>
    /// One tick of the inventory drag. Runs before the minimap and selection input, so a press or
    /// drag on the grid is used up before the selection layer can act on the same click. A press
    /// over any active authored slot eats the pointer (so a click on the panel never clears the
    /// selection behind it); a press on a filled cell starts a pending drag, which promotes to a
    /// real drag only after <see cref="BoxSelect.DragThreshold"/> pixels of travel. `heldCells` and
    /// `my HeldCell` are set on promotion, never on the press alone.
    /// </summary>
    private void TickInventoryDrag()
    {
        inventoryDragAtePointer = false;
        if (inventoryDragClickGuard > 0)
            inventoryDragClickGuard--;

        bool escapeNow = Input.GetKey(KeyCode.Escape);
        bool escapePressed = escapeNow && !inventoryDragEscapeWasDown;
        inventoryDragEscapeWasDown = escapeNow;

        Camera cam = PointerCamera();
        if (cam == null)
        {
            if (inventoryDragHeld || inventoryDragActive)
                EndInventoryDrag(false, false);
            return;
        }

        bool down = Input.GetMouseButtonDown(0);
        bool heldButton = Input.GetMouseButton(0);
        bool up = Input.GetMouseButtonUp(0);
        Vector3 mouse = Input.mousePosition;
        double x = mouse.x;
        double y = mouse.y;

        var entries = new List<InventorySlotScreen>();
        var boxes = new List<DragSlotBox>();
        inventoryDragScreenSpace = CollectInventorySlotBoxes(cam, entries, boxes);
        int hitSlot = InventoryDrag.SlotAt(boxes, x, y);
        InventorySlotScreen hit = default;
        if (hitSlot > 0)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Box.Slot == hitSlot && entries[i].Box.Contains(x, y))
                {
                    hit = entries[i];
                    break;
                }
            }
        }

        if (down && !inventoryDragHeld && !inventoryDragActive && hitSlot > 0)
        {
            inventoryDragAtePointer = true;
            GridItem pressed = hit.Bag != null && hit.Bag.GridModel != null
                ? hit.Bag.GridModel.ItemAt(hitSlot - 1) : null;
            if (pressed != null)
            {
                inventoryDragHeld = true;
                inventoryDragActive = false;
                inventoryDragSlot = hitSlot;
                inventoryDragOwner = hit.Owner;
                inventoryDragBag = hit.Bag;
                inventoryDragPressX = x;
                inventoryDragPressY = y;
                InventoryDrag.GhostOffset(x, y, hit.CenterX, hit.CenterY,
                    out inventoryDragGhostDx, out inventoryDragGhostDy);
            }
        }

        if (inventoryDragHeld || inventoryDragActive)
        {
            inventoryDragAtePointer = true;
            bool wasActive = inventoryDragActive;

            // Escape, or the panel closing / the source item leaving mid-drag, cancels.
            if (InventoryDrag.CancelRequested(wasActive, escapePressed) || !InventoryDragSourceValid())
            {
                EndInventoryDrag(wasActive, false);
                return;
            }

            if (inventoryDragHeld && !inventoryDragActive &&
                InventoryDrag.IsDrag(inventoryDragPressX, inventoryDragPressY, x, y))
            {
                GridItem source = inventoryDragBag != null && inventoryDragBag.GridModel != null
                    ? inventoryDragBag.GridModel.ItemAt(inventoryDragSlot - 1) : null;
                if (source == null)
                {
                    EndInventoryDrag(false, false);
                    return;
                }
                inventoryDragActive = true;
                SetHeldCell(inventoryDragOwner, SheetForActor(inventoryDragOwner), inventoryDragSlot);
                ShowInventoryDragGhost(source.Name);
                RaisePush(inventoryDragOwner, new PushSignal
                {
                    Kind = TriggerKind.SlotDragStarted,
                    Grid = InventoryDragBlockName(inventoryDragBag),
                    Slot = inventoryDragSlot,
                });
            }

            if (inventoryDragActive)
            {
                MoveInventoryDragGhost(cam);
                if (up || !heldButton)
                {
                    InventoryDropKind kind = InventoryDropKind.Cancel;
                    GridRefusal refusal = GridRefusal.None;
                    GameObject owner = inventoryDragOwner;
                    Inventory bag = inventoryDragBag;
                    GridInventory grid = bag != null ? bag.GridModel : null;
                    int from = inventoryDragSlot;
                    int target = hitSlot;
                    if (target > 0 && ReferenceEquals(hit.Owner, owner))
                        kind = InventoryDrag.ResolveDrop(grid, from, target, out refusal);
                    if (kind == InventoryDropKind.Move && grid != null && grid.Move(from - 1, target - 1))
                    {
                        // The move landed; EndInventoryDrag clears the hold and repaints below.
                        string block = InventoryDragBlockName(bag);
                        RaisePush(owner, new PushSignal
                        {
                            Kind = TriggerKind.SlotDropped,
                            Grid = block,
                            Slot = from,
                            TargetGrid = block,
                            TargetSlot = target,
                        });
                    }
                    else if (kind == InventoryDropKind.Move || kind == InventoryDropKind.Refused)
                    {
                        kind = InventoryDropKind.Refused;
                        WarnOnce("dragdrop-refused:" + target + ":" + refusal,
                            "a dragged item could not be dropped on slot " + target + " \u2014 " +
                            GridInventory.Describe(refusal) + ". It stays in slot " + from + ".");
                    }
                    EndInventoryDrag(true, true);
                    return;
                }
            }
            else if (up)
            {
                // A press that never reached the drag threshold is a plain click: the slot's
                // Button listener still pushes GridSlotClicked, so nothing else happens here.
                EndInventoryDrag(false, false);
                return;
            }
        }
    }

    /// <summary>Ends the current drag (or pending press). Repaints and clears the held cell only
    /// when the drag changed the item or its hold; <paramref name="swallowClick"/> guards the
    /// release tick's slot click.</summary>
    private void EndInventoryDrag(bool repaint, bool swallowClick)
    {
        GameObject owner = inventoryDragOwner;
        Inventory bag = inventoryDragBag;
        if (repaint && owner != null)
        {
            ClearHeldCell(owner, SheetForActor(owner));
            if (bag != null)
                PaintGrid2D(owner, bag);
        }
        HideInventoryDragGhost();
        if (swallowClick)
            inventoryDragClickGuard = 1;
        inventoryDragHeld = false;
        inventoryDragActive = false;
        inventoryDragSlot = 0;
        inventoryDragOwner = null;
        inventoryDragBag = null;
    }

    /// <summary>False when the drag's owner, grid, source item or source slot actor is gone or
    /// hidden (for example after the panel closed mid-drag).</summary>
    private bool InventoryDragSourceValid()
    {
        if (inventoryDragOwner == null || inventoryDragBag == null ||
            inventoryDragBag.GridModel == null)
            return false;
        if (inventoryDragSlot < 1 || inventoryDragSlot > inventoryDragBag.GridModel.CellCount)
            return false;
        if (inventoryDragBag.GridModel.ItemAt(inventoryDragSlot - 1) == null)
            return false;
        GameObject slotActor = FindSlotActor(InventoryDragBlockName(inventoryDragBag), inventoryDragSlot);
        return slotActor != null && slotActor.activeInHierarchy;
    }

    /// <summary>The authored block name the bag's 2-D grid paints and the drag triggers name.</summary>
    private static string InventoryDragBlockName(Inventory bag)
    {
        return bag != null && !string.IsNullOrEmpty(bag.GridBlockName)
            ? bag.GridBlockName : DefaultInventoryBlock;
    }

    /// <summary>A Canvas screen-box layout global for the 2-D grid (task 68): slot boxes as
    /// `x,y,w,h` in canvas reference pixels from the screen centre, separated by `;`. Optional;
    /// without it the slot actors' world transforms are projected with the camera.</summary>
    public const string InventoryDragScreenRectsVariable = "InventoryGridScreenRects";
    /// <summary>The layout's canvas reference width (default 800): the uniform scale is
    /// <c>pixelWidth / width</c>.</summary>
    public const string InventoryDragScreenWidthVariable = "InventoryGridScreenWidth";
    private const double DefaultInventoryDragScreenWidth = 800;

    /// <summary>Fills the screen boxes for every active slot of every owner with a 2-D grid.
    /// With `InventoryGridScreenRects` set, those Canvas screen boxes are used (slots hidden or
    /// past the grid's cells are skipped) and the method returns true. Without it, a slot's box is
    /// its projected transform centre plus or minus half its local scale along the camera's right
    /// and up axes (the same projection Focus navigation uses); inactive slots, slots behind the
    /// camera and slots past the grid's cell count are skipped, and the method returns false.</summary>
    private bool CollectInventorySlotBoxes(Camera cam, List<InventorySlotScreen> entries,
        List<DragSlotBox> boxes)
    {
        List<DragSlotBox> screenBoxes = null;
        if (Variables != null && Variables.HasGlobal(InventoryDragScreenRectsVariable))
        {
            string rects = Variables.GetGlobal(InventoryDragScreenRectsVariable).AsText();
            double refWidth = DefaultInventoryDragScreenWidth;
            if (Variables.HasGlobal(InventoryDragScreenWidthVariable))
            {
                double written = Variables.GetGlobal(InventoryDragScreenWidthVariable).AsNumber();
                if (written > 0)
                    refWidth = written;
            }
            if (!InventoryDrag.TryParseScreenRects(rects, refWidth, cam.pixelWidth, cam.pixelHeight,
                    out screenBoxes))
                screenBoxes = null;
        }
        bool screenSpace = screenBoxes != null;
        Transform view = cam.transform;
        foreach (KeyValuePair<GameObject, Inventory> pair in inventories)
        {
            GameObject owner = pair.Key;
            Inventory bag = pair.Value;
            if (owner == null || bag == null || bag.GridModel == null)
                continue;
            GridInventory grid = bag.GridModel;
            string block = InventoryDragBlockName(bag);
            int count = Math.Min(grid.CellCount, MaxCells);
            if (screenBoxes != null)
            {
                count = Math.Min(count, screenBoxes.Count);
                for (int slot = 1; slot <= count; slot++)
                {
                    GameObject go = FindSlotActor(block, slot);
                    if (go == null || !go.activeInHierarchy)
                        continue;
                    DragSlotBox parsed = screenBoxes[slot - 1];
                    var screenBox = new DragSlotBox
                    {
                        Slot = slot,
                        MinX = parsed.MinX,
                        MaxX = parsed.MaxX,
                        MinY = parsed.MinY,
                        MaxY = parsed.MaxY,
                    };
                    boxes.Add(screenBox);
                    entries.Add(new InventorySlotScreen
                    {
                        Owner = owner,
                        Bag = bag,
                        Box = screenBox,
                        CenterX = (screenBox.MinX + screenBox.MaxX) * 0.5,
                        CenterY = (screenBox.MinY + screenBox.MaxY) * 0.5,
                    });
                }
                continue;
            }
            for (int slot = 1; slot <= count; slot++)
            {
                GameObject go = FindSlotActor(block, slot);
                if (go == null || !go.activeInHierarchy)
                    continue;
                Vector3 position = go.transform.position;
                Vector3 center = cam.WorldToScreenPoint(position);
                if (center.z <= 0f)
                    continue;
                Vector3 scale = go.transform.localScale;
                Vector3 rightEdge = cam.WorldToScreenPoint(
                    position + view.right * (Math.Abs(scale.x) * 0.5f));
                Vector3 topEdge = cam.WorldToScreenPoint(
                    position + view.up * (Math.Abs(scale.y) * 0.5f));
                double halfWidth = Math.Abs(rightEdge.x - center.x);
                double halfHeight = Math.Abs(topEdge.y - center.y);
                var box = new DragSlotBox
                {
                    Slot = slot,
                    MinX = center.x - halfWidth,
                    MaxX = center.x + halfWidth,
                    MinY = center.y - halfHeight,
                    MaxY = center.y + halfHeight,
                };
                boxes.Add(box);
                entries.Add(new InventorySlotScreen
                {
                    Owner = owner,
                    Bag = bag,
                    Box = box,
                    CenterX = center.x,
                    CenterY = center.y,
                });
            }
        }
        return screenSpace;
    }

    /// <summary>Creates a separate clone of the item's parked `Icon&lt;Name&gt;` template for the
    /// drag. It is not taken from the cell icon pools (`ReconcileIconPool`), so the grid's own
    /// painting cannot hide or reparent it. A missing template warns once and the drag runs with no
    /// picture.</summary>
    private void ShowInventoryDragGhost(string itemName)
    {
        HideInventoryDragGhost();
        // Canvas UI slots are laid out by Rect Transforms: a world-space clone cannot follow the
        // pointer there, and a root-level UI Image has no canvas to draw on. The grid repaint and
        // the event sheet still show the drag.
        if (inventoryDragScreenSpace)
            return;
        string name = itemName ?? "";
        GameObject template = FindActor("Icon" + name) as GameObject;
        if (template == null)
        {
            WarnOnce("dragghost:" + name,
                "no template actor named `Icon" + name + "` for the drag ghost \u2014 the drag " +
                "shows no picture.");
            return;
        }
        GameObject clone = Misty.Object.Instantiate(template, template.transform.position,
            template.transform.rotation);
        if (clone == null)
            return;
        clone.name = "InventoryDragGhost";
        Image image = clone.GetComponent<Image>();
        if (image != null)
            image.enabled = true;
        clone.SetActive(true);
        inventoryDragGhost = clone;
    }

    private void HideInventoryDragGhost()
    {
        if (inventoryDragGhost != null)
        {
            Misty.Object.Destroy(inventoryDragGhost);
            inventoryDragGhost = null;
        }
    }

    /// <summary>Puts the ghost at the pointer, at the cursor plate's overlay depth, keeping the
    /// press point's offset inside the cell.</summary>
    private void MoveInventoryDragGhost(Camera cam)
    {
        if (inventoryDragGhost == null)
            return;
        float depth = OverlayDepthOf(cam);
        double worldPerPixel = SelectionBoxes.WorldPerPixel(depth, cam.fieldOfView, cam.pixelHeight);
        Vector3 mouse = Input.mousePosition;
        Vector3 point = cam.ScreenToWorldPoint(new Vector3(mouse.x, mouse.y, depth));
        Transform view = cam.transform;
        inventoryDragGhost.transform.position = point
            + view.right * (float)(inventoryDragGhostDx * worldPerPixel)
            + view.up * (float)(inventoryDragGhostDy * worldPerPixel);
        inventoryDragGhost.transform.rotation = view.rotation;
    }
}
