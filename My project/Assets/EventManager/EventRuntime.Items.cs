using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Inventory and trade verbs (section 63 step 5): the cursor art, inventory reads, bag room and add/take, equip slots and their edges, vendor stock, and buy/sell. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    private void ApplyCursor(CursorNode node)
    {
        switch (node.Op)
        {
            case CursorOp.Set:
                sheetCursor = string.IsNullOrWhiteSpace(node.Name) ? "" : node.Name.Trim();
                cursorHidden = false;
                Cursor.visible = true;
                SyncCursorGlobal();
                break;
            case CursorOp.Push:
                if (!string.IsNullOrWhiteSpace(node.Name))
                    cursorStack.Add(node.Name.Trim());
                SyncCursorGlobal();
                break;
            case CursorOp.Pop:
                if (cursorStack.Count > 0)
                    cursorStack.RemoveAt(cursorStack.Count - 1);
                SyncCursorGlobal();
                break;
            case CursorOp.Hide:
                cursorHidden = true;
                Cursor.visible = false;
                SyncCursorGlobal();
                break;
            case CursorOp.Show:
                cursorHidden = false;
                Cursor.visible = true;
                SyncCursorGlobal();
                break;
            case CursorOp.Lock:
                SetCursorLock(true);
                break;
            case CursorOp.Unlock:
                SetCursorLock(false);
                break;
            case CursorOp.Toggle:
                SetCursorLock(!cursorLocked);
                break;
        }
    }

    /// <summary>
    /// The one place `lock cursor`, `unlock cursor` and `toggle cursor lock` change the pointer.
    /// The state is kept here instead of read back from the engine: the engine's
    /// <c>Cursor.lockState</c> getter answered with the old value, so a `toggle` after an unlock
    /// asked for "unlocked" again and one Tab press was all a scene ever got.
    /// </summary>
    private void SetCursorLock(bool locked)
    {
        cursorLocked = locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        if (locked)
        {
            cursorHidden = false;
            Cursor.visible = true;
        }
        SyncCursorGlobal();
    }

    /// <summary>
    /// The cursor in effect right now: the top of the stack, else the last `set cursor`, else
    /// `default`; `hide cursor` answers `hidden` (62f, Flax's <c>CursorState.For</c>). The drawing
    /// half reads this same answer, so the name a sheet resolved and the art on screen cannot
    /// disagree.
    /// </summary>
    private string ResolvedCursorName()
    {
        if (cursorHidden)
            return Game.CursorArt.HiddenName;
        return cursorStack.Count > 0
            ? cursorStack[cursorStack.Count - 1]
            : string.IsNullOrEmpty(sheetCursor) ? "default" : sheetCursor;
    }

    private void SyncCursorGlobal()
    {
        string resolved = ResolvedCursorName();
        knownCursors.Add(resolved);
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Variables == null)
                continue;
            sheet.Variables.SetGlobal(Game.EventRuntime.CursorGlobal, ValueBox.OfText(resolved));
        }
    }

    public Inventory InventoryOf(GameObject actor)
    {
        if (actor == null)
            return null;
        if (!inventories.TryGetValue(actor, out Inventory inventory))
        {
            inventory = new Inventory();
            inventories[actor] = inventory;
        }
        return inventory;
    }

    /// <summary>A fresh inventory's size, from these two globals (Task 59d; Task_FPS Phase 6
    /// Part B); the defaults are the 8x5 block Part C authors.</summary>
    public const string InventoryWidthVariable = "InventoryWidth";
    public const string InventoryHeightVariable = "InventoryHeight";
    public const int DefaultInventoryWidth = 8;
    public const int DefaultInventoryHeight = 5;

    /// <summary>The global naming the authored 2-D block (Task 59d): Flax defaults it to
    /// `InventoryGrid` rather than `BagGrid`, so the flat stack list and the 2-D grid are two
    /// blocks with one owner each and never overwrite each other.</summary>
    public const string InventoryBlockVariable = "InventoryGrid";
    public const string DefaultInventoryBlock = "InventoryGrid";

    /// <summary>The authored 2-D block's name: the `InventoryGrid` global, or the default.
    /// Read live (no read-before-set warning) — a project that never renames the block must
    /// not warn for it.</summary>
    public static string InventoryBlockName(EventVariables variables)
    {
        if (variables != null && variables.HasGlobal(InventoryBlockVariable))
        {
            string name = variables.GetGlobal(InventoryBlockVariable).AsText();
            if (!string.IsNullOrEmpty(name))
                return name;
        }
        return DefaultInventoryBlock;
    }

    /// <summary>
    /// This actor's footprint grid, created on first use at `InventoryWidth` x
    /// `InventoryHeight` (8x5 when the project sets neither — read only when the globals
    /// exist, so an unset size never warns). The size and block name are read once, when the
    /// grid is made, so a word that changes the globals later cannot reshape a grid items are
    /// already sitting in. Deviation from Flax: the port creates the grid on the first bag
    /// write for any actor (Flax only auto-places for grid painters/players); an 8x5 array is
    /// invisible and the demo's actors have no separate player registry here.
    /// </summary>
    public GridInventory GridOf(Inventory bag, EventVariables variables)
    {
        if (bag == null)
            return null;
        if (bag.GridModel == null)
        {
            int width = variables != null && variables.HasGlobal(InventoryWidthVariable)
                ? (int)Math.Round(variables.GetGlobal(InventoryWidthVariable).AsNumber()) : 0;
            int height = variables != null && variables.HasGlobal(InventoryHeightVariable)
                ? (int)Math.Round(variables.GetGlobal(InventoryHeightVariable).AsNumber()) : 0;
            bag.GridModel = new GridInventory(
                width > 0 ? width : DefaultInventoryWidth,
                height > 0 ? height : DefaultInventoryHeight);
            bag.GridBlockName = InventoryBlockName(variables);
        }
        return bag.GridModel;
    }

    internal void WarnOnce(string key, string message)
    {
        if (!warnedActions.Add(key))
            return;
        if (CapturedWarnings != null)
            CapturedWarnings.Add("EventManager: " + message);
        else
            Debug.Log("EventManager: " + message);
    }

    /// <summary>The name `add random icon item to my bag` draws: the ItemData bases with an
    /// `Icon<base>` template actor live in this scene, shuffled, first one that fits the
    /// owner's grid on a trial placement — so a random add lands on a drawable item and a
    /// near-full bag still finds e.g. a stacking potion. Null (warned once) when no base has
    /// a template, or when none of them fit — the caller then adds nothing.</summary>
    private string PickRandomIconItem(GameObject owner, EventVariables variables)
    {
        var pool = new List<string>();
        foreach (string name in ItemData.AllNames())
        {
            if (FindActor("Icon" + name) != null)
                pool.Add(name);
        }
        if (pool.Count == 0)
        {
            WarnOnce("random-icon-empty",
                "`add random icon item to my bag` found no item bases with an `Icon<base>` template actor in this scene — nothing was added. Park templates named `IconSword`, `IconRing`, … under an active container.");
            return null;
        }
        // Shuffle (Fisher-Yates on the shared Rng), then take the first that fits.
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = (int)(Rng.NextDouble() * (i + 1));
            if (j > i)
                j = i;
            string swap = pool[i];
            pool[i] = pool[j];
            pool[j] = swap;
        }
        Inventory bag = InventoryOf(owner);
        if (bag == null)
            return pool[0];
        GridInventory grid = GridOf(bag, variables);
        if (grid == null)
            return pool[0];
        foreach (string name in pool)
        {
            ItemData.Footprint(variables, name, out int fw, out int fh, out int fmax);
            if (grid.Copy().TryAutoPlace(name, fw, fh, fmax, out _))
                return name;
        }
        WarnOnce("random-icon-full",
            "`add random icon item to my bag` was refused — no icon item fits in my inventory right now. Nothing was added.");
        return null;
    }

    /// <summary>Whether one more <paramref name="thing"/> would fit the owner's grid — the
    /// question `my bag has room for <thing>` answers. Trial-placed on a copy, so footprints
    /// and stacking (`MaxStack`) count exactly as a real add would.</summary>
    public bool BagHasRoom(GameObject owner, EventVariables variables, string thing)
    {
        Inventory bag = InventoryOf(owner);
        if (bag == null || string.IsNullOrEmpty(thing))
            return false;
        GridInventory grid = GridOf(bag, variables);
        if (grid == null)
            return false;
        ItemData.Footprint(variables, thing, out int fw, out int fh, out int fmax);
        return grid.Copy().TryAutoPlace(thing, fw, fh, fmax, out _);
    }

    /// <summary>Whether anything at all could still enter the bag — the question the
    /// thing-less `my bag has room` answers: a carried stack below its `MaxStack`, or a
    /// free cell for a 1x1 (probe-placed on a copy, discarded).</summary>
    public bool BagHasRoomAny(GameObject owner, EventVariables variables)
    {
        Inventory bag = InventoryOf(owner);
        if (bag == null)
            return false;
        GridInventory grid = GridOf(bag, variables);
        if (grid == null)
            return false;
        foreach (GridItem item in grid.Items)
        {
            if (item.Count < item.MaxStack)
                return true;
        }
        return grid.Copy().TryAutoPlace("room probe", 1, 1, 1, out _);
    }

    /// <summary>
    /// The bag/grid seam, add half (Task 59d, Flax's Part B decision): `add … to my bag` counts
    /// the item and auto-places it in one write, so the grid the player sees can never drift
    /// from the bag. <paramref name="placeInGrid"/> is false only for callers that placed the
    /// item themselves (`add … to my inventory`, `buy`, `combine`), so an item lands in one
    /// set of cells, not two. When <paramref name="refuseWhenFull"/> (the scripted-add
    /// default), the placement is trial-run on a copy first and a full grid refuses the whole
    /// add — nothing enters the bag, so mashing an add key on a full bag changes nothing. Two
    /// callers pass false: load restore and equip-displace, where a saved or just-unequipped
    /// item is carried even with no cell (warned once) rather than lost. Also rebuilds the
    /// flat stack view. Returns true when the item entered the bag.
    /// </summary>
    private bool BagAdd(GameObject owner, EventVariables variables, string thing, bool placeInGrid = true, GameObject itemActor = null, bool refuseWhenFull = true)
    {
        Inventory bag = InventoryOf(owner);
        if (bag == null || string.IsNullOrEmpty(thing))
            return false;
        GridInventory grid = null;
        ItemData.Footprint(variables, thing, out int fw, out int fh, out int fmax);
        if (placeInGrid)
        {
            grid = GridOf(bag, variables);
            if (refuseWhenFull && grid != null)
            {
                GridInventory trial = grid.Copy();
                if (!trial.TryAutoPlace(thing, fw, fh, fmax, out _))
                {
                    WarnOnce("place-refused:" + thing + ":" + trial.LastRefusal,
                        "`add " + thing + " to my bag` was refused — " +
                        GridInventory.Describe(trial.LastRefusal) + ". Nothing was added.");
                    return false;
                }
            }
        }
        bag.Add(thing);
        TrackBagItem(owner, thing, itemActor);
        if (placeInGrid)
        {
            if (grid == null)
                grid = GridOf(bag, variables);
            if (grid != null && !grid.TryAutoPlace(thing, fw, fh, fmax, out _))
                WarnOnce("place:" + thing,
                    "`add " + thing + " to my bag` carried it, but it has no cell in my inventory — " +
                    GridInventory.Describe(grid.LastRefusal) + ". It appears when a cell frees up.");
        }
        bag.FillGrid();
        return true;
    }

    /// <summary>
    /// The take half of the seam: one instance leaves the bag and its grid cell together.
    /// <paramref name="syncGrid"/> is false only for `remove … from my inventory slot &lt;n&gt;`,
    /// whose caller already took the item off the named cell.
    /// </summary>
    private bool TakeBagItem(GameObject owner, string thing, bool syncGrid = true)
    {
        return TakeBagItem(owner, thing, 0, out _, syncGrid);
    }

    /// <summary>
    /// Takes the index-th (0-based) <paramref name="thing"/> out of the bag (count and carried
    /// instance), reporting which actor it came from — `equip Ring 2` asks for index 1, so two
    /// rings are told apart. A count above the tracked actors (name-only adds) still decrements,
    /// with no actor at that place to report beyond the scene actor of that name.
    /// </summary>
    private bool TakeBagItem(GameObject owner, string thing, int index, out GameObject item, bool syncGrid = true)
    {
        item = null;
        Inventory bag = InventoryOf(owner);
        if (bag == null || !bag.Remove(thing))
            return false;
        if (index < 0)
            index = 0;
        if (owner != null && bagItems.TryGetValue(owner, out Dictionary<string, List<GameObject>> byName) &&
            byName.TryGetValue(thing, out List<GameObject> carried) && carried.Count > 0 &&
            index < carried.Count)
        {
            item = carried[index];
            carried.RemoveAt(index);
            if (carried.Count == 0)
                byName.Remove(thing);
        }
        if (item == null)
            item = World.FindActor(thing) as GameObject;
        if (syncGrid && bag.GridModel != null)
            bag.GridModel.RemoveOne(thing);
        bag.FillGrid();
        return true;
    }

    /// <summary>
    /// `my bag items` (Task 37 F11): each carried instance by the name the player knows it by —
    /// a rolled ring shows its roll's display name (`Fiery Ring`) instead of the stack name —
    /// repeats collapsed to `x2` in bag order, while `my bag` keeps `Ring x2`. Instances beyond
    /// the tracked actors (name-only adds) read as the bag name.
    /// </summary>
    public string BagItemsText(GameObject owner, Inventory bag)
    {
        if (bag == null)
            return "";
        var displays = new List<string>();
        foreach (string thing in bag.Names())
        {
            int count = bag.CountOf(thing);
            List<GameObject> actors = null;
            if (owner != null && bagItems.TryGetValue(owner, out Dictionary<string, List<GameObject>> byName))
                byName.TryGetValue(thing, out actors);
            for (int i = 0; i < count; i++)
                displays.Add(actors != null && i < actors.Count
                    ? affixes.DisplayName(thing, actors[i]) : thing);
        }
        var parts = new List<string>();
        for (int i = 0; i < displays.Count;)
        {
            int j = i + 1;
            while (j < displays.Count && displays[j] == displays[i])
                j++;
            int run = j - i;
            parts.Add(run > 1 ? displays[i] + " x" + run : displays[i]);
            i = j;
        }
        return string.Join(", ", parts);
    }

    /// <summary>The base name inside a stack readout (`Sword x2` → `Sword`); unchanged when the
    /// suffix is not a count.</summary>
    private static string StripStackSuffix(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        int cut = text.LastIndexOf(" x", StringComparison.OrdinalIgnoreCase);
        if (cut < 0 || !int.TryParse(text.Substring(cut + 2), out _))
            return text;
        return text.Substring(0, cut).Trim();
    }

    /// <summary>The player-facing name of one carried instance of a bag name: its roll's display
    /// name when tracked, else the bag name. (First tracked instance wins when several share a
    /// bag name — v1 resolution for cell labels.)</summary>
    private string DisplayNameFor(GameObject owner, string bagName)
    {
        if (owner != null && bagItems.TryGetValue(owner, out Dictionary<string, List<GameObject>> byName) &&
            byName.TryGetValue(bagName, out List<GameObject> carried) && carried.Count > 0)
            return affixes.DisplayName(bagName, carried[0]);
        return bagName;
    }

    /// <summary>The base name of a carried rolled instance by its display name, or null — so
    /// `description of Fiery Ring` resolves through the instance to the Ring row.</summary>
    internal string RolledBaseFor(GameObject owner, string displayName)
    {
        if (owner == null || string.IsNullOrEmpty(displayName) ||
            !bagItems.TryGetValue(owner, out Dictionary<string, List<GameObject>> byName))
            return null;
        foreach (List<GameObject> carried in byName.Values)
        {
            foreach (GameObject actor in carried)
            {
                ItemRoll roll = affixes.RollFor(actor);
                if (roll != null && string.Equals(roll.DisplayName, displayName, StringComparison.OrdinalIgnoreCase))
                    return roll.Base;
            }
        }
        return null;
    }

    private void TrackBagItem(GameObject owner, string thing, GameObject itemActor)
    {
        if (owner == null || itemActor == null || string.IsNullOrEmpty(thing))
            return;
        if (!bagItems.TryGetValue(owner, out Dictionary<string, List<GameObject>> byName))
        {
            byName = new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
            bagItems[owner] = byName;
        }
        if (!byName.TryGetValue(thing, out List<GameObject> carried))
        {
            carried = new List<GameObject>();
            byName[thing] = carried;
        }
        carried.Add(itemActor);
    }

    /// <summary>The actor a bag name refers to right now: `me`/`other` resolve through the
    /// context, anything else is the scene actor of that name — or a stamped rolled actor whose
    /// base matches, when the plain name resolves to the template instead of the clone.</summary>
    private GameObject BagItemFor(EventContext context, string thing)
    {
        if (context == null || string.IsNullOrEmpty(thing))
            return null;
        GameObject found = ResolveActor(context, thing);
        if (found != null && affixes.HasRoll(found))
            return found;
        for (int s = 0; s < Sheets.Count; s++)
        {
            GameObject actor = Sheets[s].Actor;
            ItemRoll roll = affixes.RollFor(actor);
            if (roll != null && string.Equals(roll.Base, thing, StringComparison.OrdinalIgnoreCase))
                return actor;
        }
        return found;
    }

    /// <summary>The slot an item goes in, as the wearer variable that holds it — `my RingSlot`
    /// for a ring (Part F). "" for an item with no `ItemData.events` base, which keeps a
    /// hand-authored item's pre-F9 behaviour.</summary>
    public string SlotOf(EventVariables variables, string thing)
    {
        return EquipSlots.VariableFor(variables, thing);
    }

    /// <summary>
    /// What <paramref name="wearer"/> has in that slot right now, or "". The recorded slot is
    /// checked first, then the variable a `my &lt;Slot&gt;Slot` write (or a restored save) left
    /// behind. An unworn slot reads empty with no read-before-set warning (the Part F fix).
    /// </summary>
    public string EquippedInSlot(EventVariables variables, GameObject wearer, string slotVariable)
    {
        if (string.IsNullOrEmpty(slotVariable) || wearer == null)
            return "";
        if (slotItems.TryGetValue(wearer, out Dictionary<string, WornSlot> map) &&
            map.TryGetValue(slotVariable, out WornSlot held) && !string.IsNullOrEmpty(held.Name))
            return held.Name;
        return variables != null && variables.HasLocal(wearer, slotVariable)
            ? variables.GetLocal(wearer, slotVariable).AsText()
            : "";
    }

    /// <summary>Records what the wearer now wears in a slot and writes `my &lt;Slot&gt;Slot`.</summary>
    public void SetEquippedSlot(EventVariables variables, GameObject wearer, string slotVariable, string thing, GameObject actor = null)
    {
        if (string.IsNullOrEmpty(slotVariable) || wearer == null)
            return;
        if (!slotItems.TryGetValue(wearer, out Dictionary<string, WornSlot> map))
        {
            map = new Dictionary<string, WornSlot>(StringComparer.OrdinalIgnoreCase);
            slotItems[wearer] = map;
        }
        map[slotVariable] = new WornSlot { Name = thing, Actor = actor };
        if (variables != null)
            variables.SetLocal(wearer, slotVariable, ValueBox.OfText(thing));
    }

    /// <summary>
    /// Clears a slot variable that still holds <paramref name="thing"/> — `drop` calls it, so a
    /// ring taken off leaves `my RingSlot` empty. A slot already holding another item is left
    /// alone. (Bag takes do not call this: removing a bag copy must not unwear the worn one.)
    /// </summary>
    public void ClearEquippedSlot(EventVariables variables, GameObject wearer, string thing)
    {
        string slotVariable = SlotOf(variables, thing);
        if (slotVariable.Length == 0 || wearer == null)
            return;
        if (!string.Equals(EquippedInSlot(variables, wearer, slotVariable), thing,
                StringComparison.OrdinalIgnoreCase))
            return;
        if (slotItems.TryGetValue(wearer, out Dictionary<string, WornSlot> map))
            map.Remove(slotVariable);
        if (variables != null)
            variables.SetLocal(wearer, slotVariable, ValueBox.OfText(""));
    }

    /// <summary>
    /// Takes whatever is in a slot off before the new item goes on: the item returns to the bag
    /// (auto-placed). Returns the displaced item's name, or "" when the slot was free or already
    /// held this very instance. The displaced instance's recorded stats are taken back first (affix
    /// slice), then the instance itself returns to the bag under its own actor. A same-named but
    /// different instance still displaces (identity decides, now that instances are tracked);
    /// name-only records keep the old indistinguishable shortcut.
    /// </summary>
    private string DisplaceSlot(EventVariables variables, GameObject wearer, string slotVariable, string incoming, GameObject incomingActor = null)
    {
        string previous = EquippedInSlot(variables, wearer, slotVariable);
        if (previous.Length == 0)
            return "";
        GameObject previousActor = null;
        if (slotItems.TryGetValue(wearer, out Dictionary<string, WornSlot> map) &&
            map.TryGetValue(slotVariable, out WornSlot worn))
            previousActor = worn.Actor;
        bool sameInstance = previousActor != null && incomingActor != null &&
                            ReferenceEquals(previousActor, incomingActor);
        if (sameInstance ||
            (previousActor == null && incomingActor == null &&
             string.Equals(previous, incoming, StringComparison.OrdinalIgnoreCase)))
            return "";
        if (slotItems.TryGetValue(wearer, out Dictionary<string, WornSlot> map2))
            map2.Remove(slotVariable);
        affixes.Remove(variables, wearer, previous);
        if (variables != null)
            variables.SetLocal(wearer, slotVariable, ValueBox.OfText(""));
        // refuseWhenFull false: a swapped-out item is carried even with no cell — never lost mid-swap.
        BagAdd(wearer, variables, previous, true, previousActor, false);
        RaiseEquipEdge(previous, wearer, TriggerKind.Unequipped);
        return previous;
    }

    /// <summary>True while <paramref name="wearer"/> wears <paramref name="thing"/> in its slot.</summary>
    private bool IsEquipped(EventVariables variables, GameObject wearer, string thing)
    {
        string slotVariable = SlotOf(variables, thing);
        return slotVariable.Length > 0 &&
               string.Equals(EquippedInSlot(variables, wearer, slotVariable), thing,
                   StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Queues an item-sheet edge (F9 remainder) on every sheet using this item's
    /// source — the sheets whose `when me gets equipped` (or unequipped/dropped) block is the
    /// item's own behaviour. `wearerOverride` becomes `me` in that body; null keeps the item
    /// sheet's own actor (dropped).</summary>
    private void RaiseEquipEdge(string thing, GameObject wearerOverride, TriggerKind kind)
    {
        int queued = 0;
        var sources = new List<string>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance target = Sheets[s];
            if (!Alive(target) || target.PushQueue == null)
                continue;
            sources.Add(target.Source + (target.Program == null ? " (no program)" : ""));
            if (!string.Equals(target.Source, thing, StringComparison.OrdinalIgnoreCase))
                continue;
            // Spawned clones carry the template's sheet too, but they are instances, not the
            // item's behaviour: only the hand-authored/template sheet (no roll of its own)
            // receives the edge, once. Without this every clone since the first spawn would
            // re-run the item sheet's stat pushes.
            if (affixes.HasRoll(target.Actor))
                continue;
            target.PushQueue.Enqueue(new PushSignal
            {
                Kind = kind,
                Name = thing,
                MeOverride = wearerOverride,
            });
            queued++;
        }
        Debug.Log("EventManager: equip edge " + kind + " for \"" + thing + "\" queued on " + queued +
                  " sheet(s) [sources: " + string.Join(", ", sources) + "]");
    }

    /// <summary>The money pool's name (Part D): `my Credits` unless the project sets the
    /// `CurrencyName` global, so a game about gold or caps renames it once. Read without a
    /// read-before-set warning, like the grid's size and block name.</summary>
    public const string CurrencyVariable = "CurrencyName";
    public const string DefaultCurrency = "Credits";

    public static string CurrencyNameOf(EventVariables variables)
    {
        if (variables != null && variables.HasGlobal(CurrencyVariable))
        {
            string currency = variables.GetGlobal(CurrencyVariable).AsText();
            if (!string.IsNullOrEmpty(currency))
                return currency;
        }
        return DefaultCurrency;
    }

    /// <summary>This actor's money in the acting sheet's store, 0 when the pool was never
    /// written — a fresh player is broke, not missing a variable, so no warning fires.</summary>
    private static double MoneyOf(EventVariables variables, GameObject actor)
    {
        if (variables == null || actor == null)
            return 0;
        string currency = CurrencyNameOf(variables);
        return variables.HasLocal(actor, currency)
            ? variables.GetLocal(actor, currency).AsNumber() : 0;
    }

    private static void SetMoney(EventVariables variables, GameObject actor, double amount)
    {
        if (variables == null || actor == null)
            return;
        variables.SetLocal(actor, CurrencyNameOf(variables),
            ValueBox.OfNumber(amount < 0 ? 0 : amount));
    }

    /// <summary>
    /// How many of an item the vendor still has: its `Stock` row, -1 for unlimited. The shelf
    /// is remembered per runtime, so one purchase stays bought — until `VendorData.events`
    /// loads again, which drops every remembered shelf back to the file's numbers.
    /// </summary>
    private int VendorStock(EventVariables variables, string item)
    {
        SyncVendorStock();
        if (string.IsNullOrEmpty(item))
            return -1;
        if (vendorStock.TryGetValue(item, out int known))
            return known;
        bool hasRow = VendorData.TryGet(variables, item, out VendorRow row);
        int stock = hasRow ? row.Stock : -1;
        vendorStock[hasRow ? row.Name : item] = stock;
        return stock;
    }

    /// <summary>Drops the remembered shelves when `VendorData.events` was reloaded, so the
    /// numbers come from the file again instead of from the last shopping trip.</summary>
    private void SyncVendorStock()
    {
        if (vendorStockVersion == VendorData.Version)
            return;
        vendorStock.Clear();
        vendorStockVersion = VendorData.Version;
    }

    /// <summary>
    /// The price a vendor row or an item base names (Part D): the row's `Buy` / `Sell`, then
    /// the base's `Value`. False when neither exists, so the word can say what to write
    /// instead of silently trading for nothing.
    /// </summary>
    private static bool TryDataPrice(EventVariables variables, string item, bool buying, out double price)
    {
        price = 0;
        if (VendorData.TryGet(variables, item, out VendorRow row))
        {
            double named = buying ? row.Buy : row.Sell;
            if (named > 0)
            {
                price = named;
                return true;
            }
        }
        if (ItemData.TryGet(variables, item, out ItemBase basis) && basis.Value > 0)
        {
            price = basis.Value;
            return true;
        }
        return false;
    }

    private static string DescribeMoney(double amount)
    {
        double rounded = Math.Round(amount);
        return Math.Abs(amount - rounded) < 0.0001
            ? ((long)rounded).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : amount.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>`buy Sword` (Part D): the line's `for`, else the vendor row's `Buy`, else the
    /// base's `Value`; money comes from `my Credits` and the item goes in with auto-place.
    /// Every refusal — no price, empty stock, too little money, no room — happens before
    /// anything changes, so a refused purchase costs nothing.</summary>
    private void ExecuteBuy(EventContext context, BuyNode node)
    {
        string item = node.Thing;
        double price;
        if (node.HasPrice)
            price = node.Price;
        else if (!TryDataPrice(context.Sheet.Variables, item, true, out price))
        {
            WarnOnce("buy-noprice:" + item,
                "`buy " + item + "` has no price \u2014 set `" + item + "Buy` in `VendorData.events`, give the base a `" +
                item + "Value`, or write `buy " + item + " for 120 credits`.");
            return;
        }
        int stock = VendorStock(context.Sheet.Variables, item);
        if (stock == 0)
        {
            WarnOnce("buy-stock:" + item, "`buy " + item + "` was refused \u2014 the vendor has none left.");
            return;
        }
        string currency = CurrencyNameOf(context.Sheet.Variables);
        double money = MoneyOf(context.Sheet.Variables, context.Me);
        if (money < price)
        {
            WarnOnce("buy-poor:" + item,
                "`buy " + item + "` costs " + DescribeMoney(price) + " " + currency + " and I have " +
                DescribeMoney(money) + " \u2014 nothing was bought.");
            return;
        }
        Inventory bag = InventoryOf(context.Me);
        if (bag == null)
            return;
        GridInventory grid = GridOf(bag, context.Sheet.Variables);
        ItemData.Footprint(context.Sheet.Variables, item, out int fw, out int fh, out int fmax);
        if (!grid.TryAutoPlace(item, fw, fh, fmax, out _))
        {
            WarnOnce("buy-room:" + item,
                "`buy " + item + "` was refused \u2014 " + GridInventory.Describe(grid.LastRefusal) + ". Nothing was paid.");
            return;
        }
        // The cell was chosen here, so the bag add must not auto-place a second time.
        BagAdd(context.Me, context.Sheet.Variables, item, false, BagItemFor(context, item));
        SetMoney(context.Sheet.Variables, context.Me, money - price);
        if (stock > 0)
        {
            string key = VendorData.TryGet(context.Sheet.Variables, item, out VendorRow bought)
                ? bought.Name : item;
            vendorStock[key] = stock - 1;
        }
        NotifyBagChanged(context.Me);
    }

    /// <summary>`sell Sword` (Part D): one carried item leaves bag and cell together and the
    /// price is paid into `my Credits`. The price is the line's `for`, else the vendor row's
    /// `Sell`, else the base's `Value`; nothing carried means nothing paid.</summary>
    private void ExecuteSell(EventContext context, SellNode node)
    {
        string item = node.Thing;
        double price;
        if (node.HasPrice)
            price = node.Price;
        else if (!TryDataPrice(context.Sheet.Variables, item, false, out price))
        {
            WarnOnce("sell-noprice:" + item,
                "`sell " + item + "` has no price \u2014 set `" + item + "Sell` in `VendorData.events`, give the base a `" +
                item + "Value`, or write `sell " + item + " for 55 credits`.");
            return;
        }
        Inventory bag = InventoryOf(context.Me);
        if (bag == null || !bag.Has(item))
        {
            WarnOnce("sell-none:" + item, "`sell " + item + "` was refused \u2014 I am not carrying one.");
            return;
        }
        // One take removes the bag stack and its grid cell together.
        TakeBagItem(context.Me, item);
        SetMoney(context.Sheet.Variables, context.Me, MoneyOf(context.Sheet.Variables, context.Me) + price);
        NotifyBagChanged(context.Me);
    }

    // The old cursor-art tick lived here: it put each `Cursor_<Name>` actor at the pointer's
    // screen pixels as world coordinates, so the art sat in the scene's own plane rather than in
    // front of the camera, and it drew one actor per cursor name it had ever seen. The port now
    // draws the resolved cursor in `EventRuntime.CursorArt.cs` (62f), with frames, a hotspot and
    // the camera projection.
}
