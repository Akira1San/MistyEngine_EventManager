using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// Why a placement or a removal was refused (Task_FPS Phase 6 Part B). A refusal is answered
    /// to the caller and turned into one warning, never thrown: a full bag is ordinary gameplay,
    /// not a broken sheet.
    /// </summary>
    public enum GridRefusal
    {
        None,
        /// <summary>The footprint starts outside the grid or runs off its edge.</summary>
        OutOfBounds,
        /// <summary>Another item already covers one of the cells.</summary>
        CellTaken,
        /// <summary>No run of free cells is big enough anywhere.</summary>
        Full,
        /// <summary>The addressed cell holds nothing.</summary>
        Empty,
        /// <summary>Nothing of that name is in the grid.</summary>
        NoSuchItem,
    }

    /// <summary>
    /// One item in a 2-D inventory grid: the cell its top-left corner sits on, the footprint it
    /// covers, and the stack it carries. <see cref="Width"/> / <see cref="Height"/> come from
    /// `ItemData.events` (`&lt;Base&gt; Width` / `&lt;Base&gt; Height`) and <see cref="MaxStack"/>
    /// from `&lt;Base&gt; MaxStack`, so a sword can be 1x2 and a potion can stack twenty deep.
    /// </summary>
    public class GridItem
    {
        public string Name = "";
        /// <summary>The column of the item's left edge, 0-based.</summary>
        public int X;
        /// <summary>The row of the item's top edge, 0-based.</summary>
        public int Y;
        public int Width = 1;
        public int Height = 1;
        public int Count = 1;
        public int MaxStack = 1;

        /// <summary>True while the stack may take one more of the same item.</summary>
        public bool CanStack => Count < MaxStack;
    }

    /// <summary>
    /// The occupancy map behind the inventory grid (Task_FPS Phase 6 Part B; ported verbatim
    /// from Flax `Runtime/GridInventory.cs` for Task 59d). Pure: an array of cells, the items
    /// that own them, and nothing from the engine — so every rule below is testable without a
    /// scene.
    ///
    /// The bag is still the store; this is where the items the bag counts sit on a 2-D grid.
    /// Cells are addressed 0-based here and 1-based in the words (`at 2,3`, `slot 5`), which
    /// subtract one before they reach this class. A multi-cell item owns every cell it covers,
    /// so a 2x2 crate blocks four placements and is removed as one piece.
    /// </summary>
    public class GridInventory
    {
        private readonly GridItem[,] cells;
        private readonly List<GridItem> items = new List<GridItem>();

        public GridInventory(int width, int height)
        {
            Width = width < 1 ? 1 : width;
            Height = height < 1 ? 1 : height;
            cells = new GridItem[Width, Height];
        }

        public int Width { get; }
        public int Height { get; }
        public int CellCount => Width * Height;
        /// <summary>Every item, in placement order — what a painter walks.</summary>
        public IReadOnlyList<GridItem> Items => items;
        /// <summary>Why the last placement or removal failed, for the word's one warning.</summary>
        public GridRefusal LastRefusal { get; private set; }

        /// <summary>The reason as the second half of a sentence: `… was refused — it did not fit`.</summary>
        public static string Describe(GridRefusal refusal)
        {
            switch (refusal)
            {
                case GridRefusal.OutOfBounds: return "that cell is outside the grid";
                case GridRefusal.CellTaken: return "another item already covers that cell";
                case GridRefusal.Full: return "there is no room left";
                case GridRefusal.Empty: return "that cell is empty";
                case GridRefusal.NoSuchItem: return "nothing of that name is in the grid";
                default: return "it did not fit";
            }
        }

        public GridItem ItemAt(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height)
                return null;
            return cells[x, y];
        }

        /// <summary>
        /// The item covering one cell (0-based, row-major) or null — what `slot &lt;n&gt;`
        /// addresses. Any cell of a multi-cell item answers that item.
        /// </summary>
        public GridItem ItemAt(int cellIndex)
        {
            if (cellIndex < 0 || cellIndex >= CellCount)
                return null;
            return cells[cellIndex % Width, cellIndex / Width];
        }

        /// <summary>How many of that item the grid holds, every stack added together.</summary>
        public int CountOf(string name)
        {
            int total = 0;
            foreach (GridItem item in items)
                if (SameName(item.Name, name))
                    total += item.Count;
            return total;
        }

        /// <summary>
        /// Places one item at a cell; the footprint must be inside the grid and every cell it
        /// covers free. Landing on a stack of the same name that still has room adds to that
        /// stack instead, so `at 1,1` twice is one stack of two rather than a refusal.
        /// </summary>
        public bool TryPlace(string name, int x, int y, int width, int height, int maxStack,
            out GridItem placed)
        {
            placed = null;
            if (width < 1 || height < 1)
            {
                LastRefusal = GridRefusal.OutOfBounds;
                return false;
            }
            if (x < 0 || y < 0 || x + width > Width || y + height > Height)
            {
                LastRefusal = GridRefusal.OutOfBounds;
                return false;
            }
            GridItem under = ItemAt(x, y);
            if (under != null)
            {
                if (SameName(under.Name, name) && under.CanStack &&
                    under.Width == width && under.Height == height)
                {
                    under.Count++;
                    LastRefusal = GridRefusal.None;
                    placed = under;
                    return true;
                }
                LastRefusal = GridRefusal.CellTaken;
                return false;
            }
            if (!Fits(x, y, width, height))
            {
                LastRefusal = GridRefusal.CellTaken;
                return false;
            }
            var item = new GridItem
            {
                Name = name ?? "",
                X = x,
                Y = y,
                Width = width,
                Height = height,
                MaxStack = maxStack < 1 ? 1 : maxStack,
            };
            Occupy(item);
            LastRefusal = GridRefusal.None;
            placed = item;
            return true;
        }

        /// <summary>
        /// Places one item in the first free cells, row by row, after trying every stack of the
        /// same name that still has room. That order is what makes re-deriving a grid from the
        /// bag reproducible: the bag's order in, the same cells out.
        /// </summary>
        public bool TryAutoPlace(string name, int width, int height, int maxStack, out GridItem placed)
        {
            placed = null;
            if (width < 1 || height < 1)
            {
                LastRefusal = GridRefusal.OutOfBounds;
                return false;
            }
            foreach (GridItem item in items)
            {
                if (!SameName(item.Name, name) || !item.CanStack)
                    continue;
                item.Count++;
                LastRefusal = GridRefusal.None;
                placed = item;
                return true;
            }
            for (int y = 0; y + height <= Height; y++)
            {
                for (int x = 0; x + width <= Width; x++)
                {
                    if (!Fits(x, y, width, height))
                        continue;
                    if (TryPlace(name, x, y, width, height, maxStack, out placed))
                        return true;
                }
            }
            LastRefusal = GridRefusal.Full;
            return false;
        }

        /// <summary>
        /// Takes one item off the cell: a stack of two becomes one, and the last one frees exactly
        /// the cells it covered. Returns the item it came from, or null when the cell is empty.
        /// </summary>
        public GridItem RemoveAt(int cellIndex)
        {
            GridItem item = ItemAt(cellIndex);
            if (item == null)
            {
                LastRefusal = GridRefusal.Empty;
                return null;
            }
            if (item.Count > 1)
                item.Count--;
            else
                Free(item);
            LastRefusal = GridRefusal.None;
            return item;
        }

        /// <summary>Removes one of the first stack of that name, wherever it sits.</summary>
        public bool RemoveOne(string name)
        {
            foreach (GridItem item in items)
            {
                if (!SameName(item.Name, name))
                    continue;
                if (item.Count > 1)
                    item.Count--;
                else
                    Free(item);
                LastRefusal = GridRefusal.None;
                return true;
            }
            LastRefusal = GridRefusal.NoSuchItem;
            return false;
        }

        /// <summary>
        /// A deep copy of the grid and every item on it, for a word that has to answer "would this
        /// fit?" before it touches anything (Task_FPS Phase 6 Part E's `combine` checks the result
        /// on a copy, so a refusal leaves the real grid untouched instead of restoring items to
        /// cells they may no longer fit in).
        /// </summary>
        public GridInventory Copy()
        {
            var copy = new GridInventory(Width, Height);
            foreach (GridItem item in items)
            {
                copy.Occupy(new GridItem
                {
                    Name = item.Name,
                    X = item.X,
                    Y = item.Y,
                    Width = item.Width,
                    Height = item.Height,
                    Count = item.Count,
                    MaxStack = item.MaxStack,
                });
            }
            copy.LastRefusal = LastRefusal;
            return copy;
        }

        /// <summary>
        /// Moves the item under <paramref name="fromCell"/> so its top-left lands on
        /// <paramref name="toCell"/> (Task_FPS Phase 6 Part C: click an item, click a cell). A
        /// same-named stack with room at the target takes the stack instead, so two potions do not
        /// become two cells; any other item already there is a refusal and the item stays exactly
        /// where it was, cells included. The bag is untouched: a move changes cells, not counts.
        /// </summary>
        public bool Move(int fromCell, int toCell)
        {
            GridItem item = ItemAt(fromCell);
            if (item == null)
            {
                LastRefusal = GridRefusal.Empty;
                return false;
            }
            if (toCell < 0 || toCell >= CellCount)
            {
                LastRefusal = GridRefusal.OutOfBounds;
                return false;
            }
            int x = toCell % Width;
            int y = toCell / Width;
            if (x == item.X && y == item.Y)
            {
                LastRefusal = GridRefusal.None;
                return true;
            }
            GridItem under = ItemAt(x, y);
            if (under != null && !ReferenceEquals(under, item))
            {
                if (!SameName(under.Name, item.Name) || under.Width != item.Width ||
                    under.Height != item.Height || under.Count + item.Count > under.MaxStack)
                {
                    LastRefusal = GridRefusal.CellTaken;
                    return false;
                }
                under.Count += item.Count;
                Free(item);
                LastRefusal = GridRefusal.None;
                return true;
            }
            int count = item.Count;
            Free(item);
            if (!TryPlace(item.Name, x, y, item.Width, item.Height, item.MaxStack, out GridItem placed))
            {
                // Put it back exactly where it was, so a refused move cannot lose an item.
                GridRefusal why = LastRefusal;
                item.Count = count;
                Occupy(item);
                LastRefusal = why;
                return false;
            }
            placed.Count = count;
            return true;
        }

        /// <summary>Empties every cell, for a new game or a test.</summary>
        public void Clear()
        {
            Array.Clear(cells, 0, cells.Length);
            items.Clear();
            LastRefusal = GridRefusal.None;
        }

        private bool Fits(int x, int y, int width, int height)
        {
            for (int cx = x; cx < x + width; cx++)
                for (int cy = y; cy < y + height; cy++)
                    if (cells[cx, cy] != null)
                        return false;
            return true;
        }

        private void Occupy(GridItem item)
        {
            for (int x = item.X; x < item.X + item.Width; x++)
                for (int y = item.Y; y < item.Y + item.Height; y++)
                    cells[x, y] = item;
            items.Add(item);
        }

        private void Free(GridItem item)
        {
            for (int x = item.X; x < item.X + item.Width; x++)
                for (int y = item.Y; y < item.Y + item.Height; y++)
                    if (ReferenceEquals(cells[x, y], item))
                        cells[x, y] = null;
            items.Remove(item);
        }

        private static bool SameName(string a, string b)
            => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
    }
}
