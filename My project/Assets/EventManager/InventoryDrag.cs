using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// One authored grid slot as a screen box, in pixels with the bottom-left corner as the origin
    /// (the same space as <c>Input.mousePosition</c> and <c>WorldToScreenPoint</c>). The runtime
    /// projects the slot's centre and half its scale along the camera's right and up axes; a
    /// harness fills the box by hand.
    /// </summary>
    public struct DragSlotBox
    {
        /// <summary>The 1-based cell this box belongs to; 0 is ignored.</summary>
        public int Slot;
        public double MinX;
        public double MinY;
        public double MaxX;
        public double MaxY;

        /// <summary>True when the point is inside the box; the edges count as inside.</summary>
        public bool Contains(double x, double y)
        {
            return x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
        }
    }

    /// <summary>What a drag release does with the item (task 68).</summary>
    public enum InventoryDropKind
    {
        /// <summary>Release outside the grid or on the item's own footprint: the item stays put.</summary>
        Cancel,
        /// <summary>The target cell accepts the item: move it there.</summary>
        Move,
        /// <summary>The target cell refuses the item (taken, out of bounds): warn and keep it put.</summary>
        Refused,
    }

    /// <summary>
    /// The engine-free rules of pointer drag-and-drop on the 2-D inventory grid (task 68): slot
    /// hit test, drag-vs-click threshold, own-footprint guard, drop resolution, Escape cancel and
    /// the ghost's grab offset. The runtime projects the slots and drives the mouse; everything
    /// that decides an outcome is plain numbers so the harness checks it without a scene.
    /// </summary>
    public static class InventoryDrag
    {
        /// <summary>True when the pointer moved far enough from the press to be a drag. Uses
        /// <see cref="BoxSelect.DragThreshold"/> so a shaky click stays a click.</summary>
        public static bool IsDrag(double startX, double startY, double x, double y)
        {
            return BoxSelect.IsDrag(startX, startY, x, y, BoxSelect.DragThreshold);
        }

        /// <summary>The 1-based cell whose box contains the point, or 0. The first hit wins; a
        /// box with slot 0 is skipped.</summary>
        public static int SlotAt(IReadOnlyList<DragSlotBox> boxes, double x, double y)
        {
            if (boxes == null)
                return 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Slot > 0 && boxes[i].Contains(x, y))
                    return boxes[i].Slot;
            }
            return 0;
        }

        /// <summary>True when the target cell is covered by the source item's own footprint —
        /// including its top-left. A drop there cancels instead of shifting a multi-cell item.</summary>
        public static bool IsOwnFootprint(GridInventory grid, int fromSlot, int toSlot)
        {
            if (grid == null)
                return false;
            GridItem item = grid.ItemAt(fromSlot - 1);
            if (item == null)
                return false;
            if (toSlot < 1 || toSlot > grid.CellCount)
                return false;
            int x = (toSlot - 1) % grid.Width;
            int y = (toSlot - 1) / grid.Width;
            return x >= item.X && x < item.X + item.Width &&
                   y >= item.Y && y < item.Y + item.Height;
        }

        /// <summary>
        /// What a release on <paramref name="toSlot"/> does to the item at <paramref name="fromSlot"/>.
        /// The move is tried on a copy, so a refused drop never changes the real grid; the grid is
        /// only changed by the caller's <see cref="GridInventory.Move"/> after a <see cref="InventoryDropKind.Move"/>.
        /// A release outside the grid (slot 0 or out of range), an empty source, or the item's own
        /// footprint is a cancel with no warning.
        /// </summary>
        public static InventoryDropKind ResolveDrop(GridInventory grid, int fromSlot, int toSlot,
            out GridRefusal refusal)
        {
            refusal = GridRefusal.None;
            if (grid == null)
                return InventoryDropKind.Cancel;
            if (fromSlot < 1 || fromSlot > grid.CellCount)
                return InventoryDropKind.Cancel;
            if (grid.ItemAt(fromSlot - 1) == null)
                return InventoryDropKind.Cancel;
            if (toSlot < 1 || toSlot > grid.CellCount)
                return InventoryDropKind.Cancel;
            if (IsOwnFootprint(grid, fromSlot, toSlot))
                return InventoryDropKind.Cancel;
            GridInventory trial = grid.Copy();
            if (trial.Move(fromSlot - 1, toSlot - 1))
                return InventoryDropKind.Move;
            refusal = trial.LastRefusal;
            return InventoryDropKind.Refused;
        }

        /// <summary>Escape while dragging is a cancel.</summary>
        public static bool CancelRequested(bool dragging, bool escapePressed)
        {
            return dragging && escapePressed;
        }

        /// <summary>
        /// The ghost's grab offset in pixels: the cell centre minus the press point, so the ghost
        /// keeps the pointer where the item was picked up instead of jumping to its centre. The
        /// runtime turns the offset into camera right/up metres with
        /// <see cref="SelectionBoxes.WorldPerPixel"/>.
        /// </summary>
        public static void GhostOffset(double pressX, double pressY, double cellCenterX,
            double cellCenterY, out double dx, out double dy)
        {
            dx = cellCenterX - pressX;
            dy = cellCenterY - pressY;
        }

        /// <summary>
        /// Parses a Canvas screen-box layout for the 2-D grid (task 68): one box per slot, in order,
        /// written as `x,y,w,h` and separated by `;` (or newlines). `x`/`y` are the slot centre in
        /// canvas reference pixels from the screen centre with Y up (the Rect Transform
        /// `anchored_position`); `w`/`h` are its size. The canvas is assumed to scale uniformly by
        /// width (`pixelWidth / referenceWidth`, the Canvas Scaler's match-width rule), so the
        /// result is in screen pixels from the bottom-left, the same space as
        /// <c>Input.mousePosition</c>. Returns false when the text is empty or any entry is not
        /// four numbers, so a bad layout falls back to the transform projection.
        /// </summary>
        public static bool TryParseScreenRects(string text, double referenceWidth,
            double pixelWidth, double pixelHeight, out List<DragSlotBox> boxes)
        {
            boxes = null;
            if (string.IsNullOrEmpty(text) || referenceWidth <= 0 ||
                pixelWidth <= 0 || pixelHeight <= 0)
                return false;
            string[] entries = text.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            double scale = pixelWidth / referenceWidth;
            double centerX = pixelWidth * 0.5;
            double centerY = pixelHeight * 0.5;
            var parsed = new List<DragSlotBox>();
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i].Trim();
                if (entry.Length == 0)
                    continue;
                string[] parts = entry.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 4)
                    return false;
                double[] values = new double[4];
                for (int k = 0; k < 4; k++)
                {
                    if (!double.TryParse(parts[k], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out values[k]))
                        return false;
                }
                double cx = centerX + values[0] * scale;
                double cy = centerY + values[1] * scale;
                double halfWidth = values[2] * scale * 0.5;
                double halfHeight = values[3] * scale * 0.5;
                parsed.Add(new DragSlotBox
                {
                    Slot = parsed.Count + 1,
                    MinX = cx - halfWidth,
                    MaxX = cx + halfWidth,
                    MinY = cy - halfHeight,
                    MaxY = cy + halfHeight,
                });
            }
            if (parsed.Count == 0)
                return false;
            boxes = parsed;
            return true;
        }
    }
}
