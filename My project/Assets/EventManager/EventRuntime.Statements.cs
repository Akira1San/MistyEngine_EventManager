using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The event body and its statements (section 63 step 4): `RunEvent` fires one trigger's block, `RunBody` walks the lines and gates them, and `RunStatement` runs one line. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    /// <summary>Writes the drag readbacks on the sheet whose block runs, before the body:
    /// `my DraggedSlot` is the source 1-based cell on both drag edges, and `my DropSlot` is the
    /// destination 1-based cell on a landed drop (task 68).</summary>
    public static void WriteDragReads(EventVariables variables, object actor, PushSignal signal)
    {
        if (variables == null || actor == null || signal == null)
            return;
        if (signal.Kind != TriggerKind.SlotDragStarted && signal.Kind != TriggerKind.SlotDropped)
            return;
        variables.SetLocal(actor, "DraggedSlot", ValueBox.OfNumber(signal.Slot));
        if (signal.Kind == TriggerKind.SlotDropped)
            variables.SetLocal(actor, "DropSlot", ValueBox.OfNumber(signal.TargetSlot));
    }

    private void RunEvent(SheetInstance sheet, int eventIndex, PushSignal signal)
    {
        EventNode ev = sheet.Program.Events[eventIndex];
        if (ev.RequiredState != "" && !string.Equals(ev.RequiredState, sheet.CurrentState, System.StringComparison.OrdinalIgnoreCase))
            return;
        sheet.FiredThisTick[eventIndex] = true;
        // `my ClickedSlot` / `my ClickedRow` are written on the sheet whose block runs, before the
        // body (Flax's BindClickedCell), so the first line can read the clicked cell.
        if (signal != null && sheet.Variables != null && sheet.Actor != null)
        {
            if (signal.Kind == TriggerKind.GridSlotClicked)
            {
                Inventory bag = InventoryOf(sheet.Actor);
                string clicked = "";
                string clickedBase = "";
                bool twoD = bag != null && !string.IsNullOrEmpty(signal.Grid) &&
                            string.Equals(signal.Grid, InventoryBlockName(sheet.Variables),
                                StringComparison.OrdinalIgnoreCase);
                // The bag-click reads (`my ClickedBase` and friends) belong to bag-owned
                // grids only: the 2-D block, or the flat `BagGrid` list. A click on any
                // other grid — the demo's CombineGrid staging cells — still fires its
                // triggers, but must never overwrite the bag selection: it used to stomp
                // ClickedBase with flat slot N's text, so AddButton staged the wrong item.
                bool flatBag = bag != null && !twoD && !string.IsNullOrEmpty(signal.Grid) &&
                               string.Equals(signal.Grid, "BagGrid", StringComparison.OrdinalIgnoreCase);
                if (twoD)
                {
                    GridItem item = bag.GridModel != null ? bag.GridModel.ItemAt(signal.Slot - 1) : null;
                    clicked = item != null
                        ? DisplayNameFor(sheet.Actor, item.Name) + (item.Count > 1 ? " x" + item.Count : "")
                        : "";
                    clickedBase = item != null ? item.Name : "";
                }
                else if (flatBag)
                {
                    clicked = bag.SlotText(signal.Slot);
                    clickedBase = StripStackSuffix(clicked);
                }
                if (twoD || flatBag)
                {
                    sheet.Variables.SetLocal(sheet.Actor, "ClickedSlot", ValueBox.OfText(clicked));
                    sheet.Variables.SetLocal(sheet.Actor, "ClickedBase", ValueBox.OfText(clickedBase));
                    sheet.Variables.SetLocal(sheet.Actor, "ClickedSlotIndex", ValueBox.OfNumber(signal.Slot));
                }
            }
            else if (signal.Kind == TriggerKind.RowClicked)
            {
                List<string> rows = ListOf(signal.List);
                string clicked = signal.Row >= 1 && signal.Row <= rows.Count ? (rows[signal.Row - 1] ?? "") : "";
                sheet.Variables.SetLocal(sheet.Actor, "ClickedRow", ValueBox.OfText(clicked));
            }
            else if (signal.Kind == TriggerKind.SlotDragStarted || signal.Kind == TriggerKind.SlotDropped)
            {
                WriteDragReads(sheet.Variables, sheet.Actor, signal);
            }
        }
        var context = new EventContext
        {
            Me = (signal != null ? signal.MeOverride as GameObject : null) ?? sheet.Actor,
            Other = signal != null ? signal.Other : null,
            Runtime = this,
            Sheet = sheet,
            DamageApplied = signal != null && signal.DamageApplied,
            CarriedDamage = signal != null ? signal.CarriedDamage : 0,
            StateBefore = signal != null ? signal.PreviousName : "",
            // Fresh scratch table per event run (round 2 §9.2); a wait carries this same
            // table on its PendingRun, and the run's end drops it with the context.
            Scratch = new Dictionary<string, ValueBox>(),
        };
        // A message template hands its numbers to the body as `my <slot>` and `my DamageTaken`
        // before the first line reads them (38a).
        TriggerDescriptor descriptor = sheet.Triggers[eventIndex];
        if (signal != null && descriptor.Kind == TriggerKind.MessageArrives && descriptor.MessagePattern)
            BindMessageCaptures(sheet, descriptor, signal);
        if (signal != null && descriptor.Kind == TriggerKind.EventArrives)
            WriteEventFields(sheet.Variables, sheet.Actor, signal.EventFields);
        // Self-test bookkeeping (47): the body that carries an `expect` runs as one case.
        CaseRecord caseRecord = null;
        if (sheet.CasesByEvent != null)
            sheet.CasesByEvent.TryGetValue(eventIndex, out caseRecord);
        CaseRecord previousCase = sheet.CurrentCase;
        if (caseRecord != null)
        {
            if (caseRecord.State == CaseState.Idle)
                caseRecord.StartedAt = Time;
            caseRecord.State = CaseState.Running;
            caseRecord.Entered = true;
        }
        sheet.CurrentCase = caseRecord;
        bool suspended = RunBody(sheet, eventIndex, sheet.Program.Events[eventIndex].Body, 0, true, true, context);
        if (!suspended)
        {
            if (caseRecord != null && caseRecord.State == CaseState.Running)
                SelfTest.Pass(caseRecord);
            sheet.CurrentCase = previousCase;
        }
    }

    /// <summary>
    /// Parses and evaluates one `if` / `unless` / `elif` line (GTA2 language upgrade 3), with the
    /// one-time unsupported-condition warning, so the plain condition branch and the `elif`
    /// branch read and negate their words exactly alike.
    /// </summary>
    private bool EvaluateConditionLine(BodyLineNode line, EventContext context)
    {
        ConditionNode condition = Conditions.Parse(line.Words);
        if (Conditions.HasUnknown(condition) && line.Words.Count > 1)
        {
            // The whole condition, not just its second word: the word that failed is often
            // further in (`me is climbing` fails on "climbing"), and "is" says nothing
            // about what was meant.
            string text = "";
            for (int w = 0; w < line.Words.Count; w++)
                text += (w == 0 ? "" : " ") + line.Words[w].Text;
            if (warnedConditions.Add(text))
                Debug.Log("EventRuntime: condition not supported yet: \"" + text + "\"");
        }
        bool result = Conditions.Evaluate(condition, context);
        if (line.Words.Count > 0 && line.Words[0].Text == "unless")
            result = !result;
        return result;
    }

    private bool RunBody(SheetInstance sheet, int eventIndex, List<BodyLineNode> body, int startIndex, bool gate, bool conditionGate, EventContext context)
    {
        // The first condition line in this body ANDs with the gate inherited from the
        // enclosing branch: a nested `if` at the top of a false branch must not re-open
        // the gate by overwriting it with its own result. Later same-level conditions
        // keep the flat gate behaviour (each resets the gate for the lines below it,
        // which is what the re-open idiom in shipped sheets relies on).
        bool firstCondition = true;
        // `if`/`elif`/`otherwise` chain state for this body level (GTA2 language upgrade 3).
        // `bodyGate` is the gate this body was entered with, so an `elif` or `otherwise` never
        // reopens an enclosing false block. `chainTaken` records that a branch of the current
        // chain already ran: `elif` and a chain's `otherwise` stay shut after it. `chainElif`
        // marks a chain that used `elif`, which is the only case that reads `chainTaken` for
        // `otherwise`; a plain `if`/`otherwise` keeps its old rule byte for byte.
        //
        // A scoped chain (any branch with an indented body) owns only its branches: when the
        // chain ends, `gate` goes back to the gate from before it, so `if ...` / `otherwise ...`
        // followed by more statements at the same level runs those statements. A bodyless
        // condition line is a flat gate and still leaves its gate set for the lines below it.
        // `gateBeforeChain` and `chainScoped` describe the chain in progress.
        //
        // These locals are not carried across a `wait`, and they do not need to be: a `wait`
        // suspends only when its own gate is true, so a wait line at chain level sits after a
        // taken `if`/`elif` (ConditionGate true) or after a taken `otherwise`; then the resumed
        // `otherwise` gets a false gate from `conditionGate`, a second `otherwise` is a load
        // error, and a `wait` between `if` and `elif` is a load error. A wait inside a branch
        // resumes that branch's own body, where no sibling chain lines of the outer level exist.
        bool bodyGate = gate;
        bool chainTaken = false;
        bool chainElif = false;
        bool chainScoped = false;
        bool inChain = false;
        bool gateBeforeChain = gate;
        for (int i = startIndex; i < body.Count; i++)
        {
            BodyLineNode line = body[i];
            if (line.IsElif)
            {
                chainScoped = chainScoped || line.Body != null;
                bool result = bodyGate && !chainTaken && EvaluateConditionLine(line, context);
                gate = result;
                conditionGate = result;
                chainTaken = chainTaken || result;
                chainElif = true;
                inChain = true;
                firstCondition = false;
                if (line.Body != null && RunBody(sheet, eventIndex, line.Body, 0, gate, conditionGate, context))
                    return true;
                continue;
            }
            if (line.IsCondition)
            {
                // A plain `if`/`unless` starts a new chain; close the previous scoped one first.
                if (inChain && chainScoped)
                    gate = gateBeforeChain;
                gateBeforeChain = gate;
                chainScoped = line.Body != null;
                inChain = true;
                bool result = EvaluateConditionLine(line, context);
                conditionGate = result;
                gate = firstCondition ? (gate && result) : result;
                firstCondition = false;
                chainTaken = gate;
                chainElif = false;
                if (line.Body != null && RunBody(sheet, eventIndex, line.Body, 0, gate, conditionGate, context))
                    return true;
                continue;
            }
            if (line.IsOtherwise)
            {
                chainScoped = chainScoped || line.Body != null;
                gate = chainElif || chainScoped
                    ? (bodyGate && !chainTaken && !conditionGate)
                    : !conditionGate;
                inChain = true;
                if (line.Body != null && RunBody(sheet, eventIndex, line.Body, 0, gate, conditionGate, context))
                    return true;
                continue;
            }
            if (inChain)
            {
                if (chainScoped)
                    gate = gateBeforeChain;
                inChain = false;
            }
            if (line.IsRepeat)
            {
                // Task 65.2 loops: gated off by an enclosing `if` they do not run at all;
                // otherwise the loop owns its body until it finishes, suspends, or stops.
                if (!gate)
                    continue;
                if (RunRepeat(sheet, eventIndex, body, i, line, gate, conditionGate, context))
                    return true;
                continue;
            }
            if (!gate)
                continue;
            if (line.Statement != null && RunStatement(sheet, eventIndex, body, line, i, gate, conditionGate, context))
                return true;
        }
        return false;
    }

    private bool RunStatement(SheetInstance sheet, int eventIndex, List<BodyLineNode> body, BodyLineNode line, int lineIndex, bool gate, bool conditionGate, EventContext context)
    {
        StatementNode statement = line.Statement;
        if (statement is AddNode add)
        {
            bool toBag = (add.Target.Owner == "my" && add.Target.Name == "bag") ||
                         (string.IsNullOrEmpty(add.Target.Owner) && add.Target.Name == "my bag");
            if (toBag)
            {
                string thing = add.RandomIconItem ? PickRandomIconItem(context.Me, context.Sheet.Variables) : add.Amount is VariableValue vv ? vv.Name
                    : add.Amount is TextValue tv ? tv.Text : null;
                if (!string.IsNullOrEmpty(thing))
                {
                    Inventory bag = InventoryOf(context.Me);
                    if (bag != null && BagAdd(context.Me, context.Sheet.Variables, thing, true, BagItemFor(context, thing)))
                    {
                        Debug.Log("EventManager: added to bag: " + thing + " (bag now \"" + bag.BagText() + "\")");
                        NotifyBagChanged(context.Me);
                    }
                }
                return false;
            }
            ValueBox current = context.Read(add.Target);
            double amount = context.Evaluate(add.Amount).AsNumber();
            // Per-unit health (Task 18 Part G): `add 5 to Health` heals inside MaxHealth, and
            // `add -10 to Health` is the damage path (armor, then shield, then health).
            if (IsOwnHealthWrite(add.Target))
            {
                // Same rule as `set Health to 0`: a death on the acting actor ends the block.
                if (HealthManager.Add(context.Sheet.Variables, context.Me,
                        EventContext.Normalize(add.Target).Name, amount) &&
                    DestroyBuildingAtDeath(context.Me))
                    return true;
                return false;
            }
            context.Write(add.Target, ValueBox.OfNumber(current.AsNumber() + amount));
            return false;
        }
        if (statement is AddKillNode addKill)
        {
            ExecuteAddKill(context, addKill);
            return false;
        }
        if (statement is BagRemoveNode bagRemove)
        {
            if (TakeBagItem(context.Me, bagRemove.Thing))
                NotifyBagChanged(context.Me);
            return false;
        }
        if (statement is AddInventoryNode addInv)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                GridInventory grid = GridOf(bag, context.Sheet.Variables);
                ItemData.Footprint(context.Sheet.Variables, addInv.Thing, out int fw, out int fh, out int fmax);
                bool placed = addInv.HasPoint
                    ? grid.TryPlace(addInv.Thing, addInv.PointX - 1, addInv.PointY - 1, fw, fh, fmax, out _)
                    : grid.TryAutoPlace(addInv.Thing, fw, fh, fmax, out _);
                if (!placed)
                {
                    string shape = "`add " + addInv.Thing + " to my inventory" +
                                   (addInv.HasPoint ? " at " + addInv.PointX + "," + addInv.PointY : "") + "`";
                    WarnOnce("addinv:" + addInv.Thing + ":" + grid.LastRefusal,
                        shape + " was refused \u2014 " + GridInventory.Describe(grid.LastRefusal) + ".");
                    return false;
                }
                // The cell was chosen here, so the bag add must not auto-place a second time.
                BagAdd(context.Me, context.Sheet.Variables, addInv.Thing, false, BagItemFor(context, addInv.Thing));
                NotifyBagChanged(context.Me);
            }
            return false;
        }
        if (statement is RemoveInventoryNode removeInv)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                GridInventory grid = GridOf(bag, context.Sheet.Variables);
                GridItem item = grid.ItemAt(removeInv.Slot - 1);
                if (item == null)
                {
                    WarnOnce("removeinv-empty:" + removeInv.Slot,
                        "slot " + removeInv.Slot + " of my inventory is empty \u2014 `remove " + removeInv.Thing +
                        " from my inventory slot " + removeInv.Slot + "` changed nothing.");
                    return false;
                }
                if (!string.Equals(item.Name, removeInv.Thing, StringComparison.OrdinalIgnoreCase))
                {
                    WarnOnce("removeinv-wrong:" + removeInv.Slot + ":" + removeInv.Thing,
                        "slot " + removeInv.Slot + " of my inventory holds " + item.Name + ", not " +
                        removeInv.Thing + " \u2014 nothing was removed.");
                    return false;
                }
                grid.RemoveAt(removeInv.Slot - 1);
                // The named cell already lost the item, so the take must not remove another one.
                TakeBagItem(context.Me, removeInv.Thing, false);
                NotifyBagChanged(context.Me);
            }
            return false;
        }
        if (statement is EquipNode equip)
        {
            // `equip <thing>` (Part F): take one carried instance from the bag, swap out whatever
            // occupies its slot (the base's `<Base> Slot` data decides it) and record the worn
            // item in the wearer's `my <Slot>Slot` variable — `my WeaponSlot` for a weapon. An
            // item with no base row keeps the old behaviour: it leaves the bag, no slot written.
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                int index = equip.Index < 0 ? 0 : equip.Index;
                if (bag.CountOf(equip.Thing) <= index)
                {
                    WarnOnce("equip-missing:" + equip.Thing,
                        "`equip " + equip.Thing + "` was refused \u2014 I am not carrying one.");
                    return false;
                }
                TakeBagItem(context.Me, equip.Thing, index, out GameObject taken);
                string slotVariable = SlotOf(context.Sheet.Variables, equip.Thing);
                string displaced = slotVariable.Length == 0 ? ""
                    : DisplaceSlot(context.Sheet.Variables, context.Me, slotVariable, equip.Thing, taken);
                affixes.Apply(context.Sheet.Variables, context.Me, equip.Thing, taken);
                if (slotVariable.Length > 0)
                    SetEquippedSlot(context.Sheet.Variables, context.Me, slotVariable, equip.Thing, taken);
                RaiseEquipEdge(equip.Thing, context.Me, TriggerKind.Equipped);
                NotifyBagChanged(context.Me);
                Debug.Log("EventRuntime: equip " + equip.Thing + " on " + context.Me.name +
                          (displaced.Length > 0 ? " (back to bag: " + displaced + ")" : ""));
            }
            return false;
        }
        if (statement is DropNode drop)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                // `drop` unequips first if worn (Flax): `gets unequipped` runs with the wearer
                // as `me`, the bag copy leaves if there is one, then `gets dropped` runs on the
                // item's own sheet with the item as `me` again.
                bool worn = IsEquipped(context.Sheet.Variables, context.Me, drop.Thing);
                if (worn || bag.Has(drop.Thing))
                {
                    if (worn)
                    {
                        affixes.Remove(context.Sheet.Variables, context.Me, drop.Thing);
                        ClearEquippedSlot(context.Sheet.Variables, context.Me, drop.Thing);
                        RaiseEquipEdge(drop.Thing, context.Me, TriggerKind.Unequipped);
                    }
                    if (bag.Has(drop.Thing))
                        TakeBagItem(context.Me, drop.Thing);
                    NotifyBagChanged(context.Me);
                    RaiseEquipEdge(drop.Thing, null, TriggerKind.Dropped);
                }
            }
            return false;
        }
        if (statement is FillListNode fillList)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
                FillList(context, fillList.Thing, bag);
            return false;
        }
        if (statement is ClearListNode clearList)
        {
            ClearList(context, clearList.Thing);
            return false;
        }
        if (statement is AddListRowNode addRow)
        {
            ValueBox value = context.Evaluate(addRow.Value);
            AddListRow(context, addRow.Thing, value.AsText());
            return false;
        }
        if (statement is SetListRowNode setRow)
        {
            ValueBox value = context.Evaluate(setRow.Value);
            SetListRow(context, setRow.Thing, setRow.Index, value.AsText());
            return false;
        }
        if (statement is RemoveListRowNode removeRow)
        {
            ValueBox value = context.Evaluate(removeRow.Value);
            RemoveListRow(context, removeRow.Thing, value.AsText());
            return false;
        }
        if (statement is ReturnNode returnNode)
        {
            // `return <value>` (GTA2 language upgrade 5): ends the named block. The flag is read
            // by the `run` that called the block; a statement `run` discards the value.
            context.ReturnValue = context.Evaluate(returnNode.Value);
            context.HasReturn = true;
            return true;
        }
        if (statement is RunBlockNode runBlock)
        {
            // `run "<name>" [with ...]` (round 2 §9.4; arguments GTA2 language upgrade 5): execute
            // the named block inline with this run's context, then continue after the `run`.
            // Parameters live in the `set local` scratch table, so `my <param>` reads and writes
            // them and the scratch rides a `wait` inside the block. A wait inside the block
            // suspends on the block's own body like any nested block; the depth cap is what a
            // run cycle hits.
            if (sheet.Program == null ||
                !sheet.Program.NamedBlocks.TryGetValue(runBlock.Name, out NamedBlock block))
            {
                WarnOnce("run-block:" + runBlock.Name,
                    "this sheet has no block named \"" + runBlock.Name + "\" for `run` to jump to — define one with `== " + runBlock.Name + " ==`");
                return false;
            }
            if (!ArityMatches(block, runBlock.Args.Count))
            {
                WarnOnce("run-block-arity:" + runBlock.Name + ":" + runBlock.Args.Count, ArityWarning(block, runBlock.Args.Count));
                return false;
            }
            if (sheet.RunBlockDepth >= MaxRunDepth)
            {
                WarnOnce("run-block-depth",
                    "`run` nested " + MaxRunDepth + " blocks deep — a run cycle? (blocks that run each other need an exit condition)");
                return true;
            }
            List<ValueBox> values = EvaluateRunArgs(runBlock.Args, context);
            List<ScratchSlot> saved = BindParameters(block, values, context);
            int waitingBefore = sheet.Waiting.Count;
            sheet.RunBlockDepth++;
            bool stopped = RunBody(sheet, eventIndex, block.Body, 0, true, true, context);
            sheet.RunBlockDepth--;
            if (sheet.Waiting.Count == waitingBefore)
                RestoreParameters(saved, context);
            if (context.HasReturn)
            {
                // A statement `run` discards the return value and continues after the line.
                context.HasReturn = false;
                context.ReturnValue = default;
                stopped = false;
            }
            return stopped;
        }
        if (statement is FillGridNode fillGrid)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                string block = InventoryBlockName(context.Sheet != null ? context.Sheet.Variables : null);
                string wanted = string.IsNullOrEmpty(fillGrid.Thing) ? "BagGrid" : fillGrid.Thing;
                if (string.Equals(wanted, block, StringComparison.OrdinalIgnoreCase))
                {
                    // One block, one painter (Part C decision): the 2-D block paints itself from
                    // the grid on every bag change, so a flat fill would only be overwritten.
                    WarnOnce("fillgrid-2d:" + block,
                        "`fill grid " + block + " from my bag` was refused \u2014 " + block +
                        " is the 2-D inventory block and paints itself from the grid.");
                    PaintGrid2D(context.Me, bag);
                }
                else
                    FillGrid(context, fillGrid.Thing, bag);
            }
            return false;
        }
        if (statement is ClearGridNode clearGrid)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                string block = InventoryBlockName(context.Sheet != null ? context.Sheet.Variables : null);
                string wanted = string.IsNullOrEmpty(clearGrid.Thing) ? "BagGrid" : clearGrid.Thing;
                if (string.Equals(wanted, block, StringComparison.OrdinalIgnoreCase))
                {
                    WarnOnce("cleargrid-2d:" + block,
                        "`clear grid " + block + "` was refused \u2014 " + block +
                        " is the 2-D inventory block and paints itself from the grid.");
                    PaintGrid2D(context.Me, bag);
                }
                else
                {
                    bag.Grid.Clear();
                    PaintGrid(context, clearGrid.Thing, bag);
                }
            }
            return false;
        }
        if (statement is SetGridSlotNode setSlot)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                string block = InventoryBlockName(context.Sheet != null ? context.Sheet.Variables : null);
                if (string.Equals(setSlot.Thing, block, StringComparison.OrdinalIgnoreCase))
                {
                    WarnOnce("setslot-2d:" + block,
                        "`set slot \u2026 of grid " + block + "` was refused \u2014 " + block +
                        " is the 2-D inventory block and paints itself from the grid.");
                    PaintGrid2D(context.Me, bag);
                    return false;
                }
                if (setSlot.IsEmpty)
                    bag.ClearSlot(setSlot.Index);
                else
                {
                    ValueBox value = context.Evaluate(setSlot.Value);
                    bag.SetSlot(setSlot.Index, value.AsText());
                }
                PaintGrid(context, setSlot.Thing, bag);
            }
            return false;
        }
        if (statement is HoldInventoryNode hold)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                int holdSlot = hold.SlotValue != null
                    ? (int)Math.Round(context.Evaluate(hold.SlotValue).AsNumber())
                    : hold.Slot;
                GridInventory grid = GridOf(bag, context.Sheet.Variables);
                if (grid.ItemAt(holdSlot - 1) == null)
                {
                    WarnOnce("hold-empty:" + holdSlot,
                        "slot " + holdSlot + " of my inventory is empty \u2014 nothing to hold.");
                    return false;
                }
                SetHeldCell(context.Me, context.Sheet, holdSlot);
            }
            return false;
        }
        if (statement is MoveHeldItemNode moveHeld)
        {
            Inventory bag = InventoryOf(context.Me);
            if (bag != null)
            {
                GridInventory grid = GridOf(bag, context.Sheet.Variables);
                int held = heldCells.TryGetValue(context.Me, out int heldSlot) ? heldSlot : 0;
                int moveSlot = moveHeld.SlotValue != null
                    ? (int)Math.Round(context.Evaluate(moveHeld.SlotValue).AsNumber())
                    : moveHeld.Slot;
                if (held < 1)
                {
                    WarnOnce("moveheld-none:" + moveSlot,
                        "`move held item to slot " + moveSlot + "` needs a held item first \u2014 `hold inventory slot 3`.");
                    return false;
                }
                if (!MoveHeldItem(context.Me, context.Sheet, bag, grid, held, moveSlot))
                {
                    WarnOnce("moveheld-refused:" + moveSlot + ":" + grid.LastRefusal,
                        "`move held item to slot " + moveSlot + "` was refused \u2014 " +
                        GridInventory.Describe(grid.LastRefusal) + ". It stays in slot " + held + ".");
                    return false;
                }
            }
            return false;
        }
        if (statement is BuyNode buy)
        {
            ExecuteBuy(context, buy);
            return false;
        }
        if (statement is SellNode sell)
        {
            ExecuteSell(context, sell);
            return false;
        }
        if (statement is CombineNode combine)
        {
            string first = combine.FirstValue != null
                ? context.Evaluate(combine.FirstValue).AsText() : combine.First;
            string second = combine.SecondValue != null
                ? context.Evaluate(combine.SecondValue).AsText() : combine.Second;
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second))
            {
                WarnOnce("combine-empty",
                    "`combine` needs two items \u2014 stage one in each combine cell first.");
                return false;
            }
            DoCombine(context, first, second, combine.HasTarget ? combine.Target : "");
            return false;
        }
        if (statement is TalkNode talk)
        {
            string npc = context.Evaluate(talk.Value).AsText();
            context.Write(new VariableValue { Owner = "my", Name = "talkingTo" }, ValueBox.OfText(npc));
            TalkTo(context, npc);
            return false;
        }
        if (statement is ShowChoiceNode showChoice)
        {
            ShowChoice(context, context.Evaluate(showChoice.Value).AsText());
            return false;
        }
        if (statement is ClearDialogueNode)
        {
            ClearDialogue(context);
            return false;
        }
        if (statement is SetSpeakerNode setSpeaker)
        {
            string value = context.Evaluate(setSpeaker.Value).AsText();
            SetTextOfActor("SpeakerLabel", value);
            context.Write(new VariableValue { Owner = "", Name = "Speaker" }, ValueBox.OfText(value));
            // Recorded so `clear dialogue` clears the speaker only when this sheet wrote it (62j).
            dialogueState.MarkSpeaker(context.Me);
            return false;
        }
        if (statement is PlayVoiceNode playVoice)
        {
            string value = context.Evaluate(playVoice.Value).AsText();
            PlayVoice(context, value);
            return false;
        }
        if (statement is AddBacklogNode addBacklog)
        {
            // Flax `ExecuteAddBacklog` (62j): a blank line never joins the history; a real one
            // appends (capped by `BacklogLimit`) and repaints the scene's backlog rows.
            string text = context.Evaluate(addBacklog.Value).AsText();
            if (!string.IsNullOrWhiteSpace(text))
            {
                backlog.Add(context.Variables, context.Me, text);
                PaintBacklog(context, warnIfMissing: true);
            }
            return false;
        }
        if (statement is SetPortraitNode portrait)
        {
            SetImageOf(portrait.Thing, portrait.Sprite);
            return false;
        }
        if (statement is SetImageBrushNode image)
        {
            SetImageOf(image.Thing, image.Sprite);
            return false;
        }
        // Variables by text name (GTA2 language upgrade 8).
        if (statement is SetVariableNamedNode setVariableNamed)
        {
            string setNamed = context.Evaluate(setVariableNamed.Name).AsText();
            context.WriteVariableByName(setVariableNamed.Owner, setNamed,
                context.Evaluate(setVariableNamed.Value));
            return false;
        }
        if (statement is AddVariableNamedNode addVariableNamed)
        {
            string addNamed = context.Evaluate(addVariableNamed.Name).AsText();
            context.AddVariableByName(addVariableNamed.Owner, addNamed,
                context.Evaluate(addVariableNamed.Amount).AsNumber());
            return false;
        }
        // Keyed tables (GTA2 language upgrade 1).
        if (statement is SetTableKeyNode setTableKey)
        {
            context.WriteTableKey(setTableKey.Target, context.Evaluate(setTableKey.Key),
                context.Evaluate(setTableKey.Value));
            return false;
        }
        if (statement is AddTableKeyNode addTableKey)
        {
            context.AddTableKey(addTableKey.Target, context.Evaluate(addTableKey.Key),
                context.Evaluate(addTableKey.Amount).AsNumber());
            return false;
        }
        if (statement is DeductTableKeyNode deductTableKey)
        {
            context.DeductTableKey(deductTableKey.Target, context.Evaluate(deductTableKey.Key),
                context.Evaluate(deductTableKey.Amount).AsNumber());
            return false;
        }
        if (statement is RemoveTableKeyNode removeTableKey)
        {
            context.RemoveTableKey(removeTableKey.Target, context.Evaluate(removeTableKey.Key));
            return false;
        }
        if (statement is ClearTableNode clearTable)
        {
            context.ClearTable(clearTable.Target);
            return false;
        }
        if (statement is SetNode set)
        {
            ValueBox value = context.Evaluate(set.Value);
            if (set.Op != '\0' && set.Right != null)
            {
                double left = value.AsNumber();
                double right = context.Evaluate(set.Right).AsNumber();
                value = ValueBox.OfNumber(ApplyOp(set.Op, left, right));
            }
            // Per-unit health (Task 18 Part G): `set Health to 200` lands on MaxHealth instead of
            // storing 200, and `set MaxHealth to 30` pulls the current health down with it.
            if (IsOwnHealthWrite(set.Target))
            {
                // `set Health to 0` kills as surely as a `damage` hit, so the building's
                // `is destroyed` push answers either way (62b). The write is on this sheet's own
                // actor, so a death stops the block here: the rest would touch a removed body.
                if (HealthManager.Set(context.Sheet.Variables, context.Me,
                        EventContext.Normalize(set.Target).Name, value.AsNumber()) &&
                    DestroyBuildingAtDeath(context.Me))
                    return true;
                return false;
            }
            context.Write(set.Target, value);
            return false;
        }
        if (statement is AddNode addNode)
        {
            ValueBox current = context.Read(addNode.Target);
            double amount = context.Evaluate(addNode.Amount).AsNumber();
            if (IsOwnHealthWrite(addNode.Target))
            {
                // Same rule as `set Health to 0`: a death on the acting actor ends the block.
                if (HealthManager.Add(context.Sheet.Variables, context.Me,
                        EventContext.Normalize(addNode.Target).Name, amount) &&
                    DestroyBuildingAtDeath(context.Me))
                    return true;
                return false;
            }
            context.Write(addNode.Target, ValueBox.OfNumber(current.AsNumber() + amount));
            return false;
        }
        if (statement is SetStateNode setState)
        {
            string oldState = sheet.CurrentState ?? "";
            bool changed = !string.Equals(oldState, setState.State, StringComparison.OrdinalIgnoreCase);
            // `change state <name>` (optimization task 4): already in that state means nothing
            // happens — no entry re-fire, no `my state time` reset.
            if (setState.OnlyIfDifferent && !changed)
                return false;
            sheet.PreviousState = oldState;
            sheet.CurrentState = setState.State;
            sheet.StateSince = Time;
            sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.StateIs, Name = setState.State });
            if (changed)
            {
                // GTA2 gameplay trigger upgrade: a real change also raises the change edge and
                // the leave edge of the old state; setting the same name only re-fires StateIs
                // and restarts the dwell timer.
                if (!string.IsNullOrEmpty(oldState))
                    sheet.PushQueue.Enqueue(new PushSignal
                    {
                        Kind = TriggerKind.StateLeaves,
                        Name = oldState,
                        PreviousName = oldState,
                    });
                sheet.PushQueue.Enqueue(new PushSignal
                {
                    Kind = TriggerKind.StateChanges,
                    Name = setState.State,
                    PreviousName = oldState,
                });
            }
            return false;
        }
        if (statement is SetTextNode setText)
        {
            ValueBox value = context.Evaluate(setText.Value);
            SetText(context, setText.Target, value.AsText(), setText.Reveal);
            return false;
        }
        if (statement is SetButtonEnabledNode setButton)
        {
            SetButtonEnabled(context, setButton.Thing, setButton.Enabled);
            return false;
        }
        if (statement is SetSliderNode setSlider)
        {
            ValueBox value = context.Evaluate(setSlider.Value);
            SetSlider(context, setSlider.Thing, value.AsNumber());
            return false;
        }
        if (statement is SetProgressNode setProgress)
        {
            ValueBox value = context.Evaluate(setProgress.Value);
            SetProgress(context, setProgress.Thing, value.AsNumber(), setProgress.Reveal);
            return false;
        }
        if (statement is SetControlColorNode setColor)
        {
            SetControlColor(context, setColor.Thing, setColor.Color);
            return false;
        }
        if (statement is TypeTextNode typeText)
        {
            ValueBox value = context.Evaluate(typeText.Value);
            double cps = context.Evaluate(typeText.Speed).AsNumber();
            RunTypeText(context, sheet, typeText.Target, value.AsText(), cps);
            return false;
        }
        if (statement is CursorNode cursor)
        {
            ApplyCursor(cursor);
            return false;
        }
        // Weapon & ammo statements (Task 38b): the parser already builds these nodes, so the
        // runtime only has to act on them.
        if (statement is SetWeaponNode setWeapon)
        {
            ExecuteSetWeapon(context, setWeapon);
            return false;
        }
        if (statement is SetAmmoNode setAmmo)
        {
            string weapon = ResolveWeaponName(context, setAmmo.Weapon, setAmmo.WeaponVariable, "set ammo");
            if (weapon.Length > 0)
                WeaponData.WriteAmmo(context, weapon, context.Evaluate(setAmmo.Value).AsNumber());
            return false;
        }
        if (statement is AddAmmoNode addAmmo)
        {
            string weapon = ResolveWeaponName(context, addAmmo.Weapon, addAmmo.WeaponVariable, "add to ammo");
            if (weapon.Length > 0)
            {
                double held = WeaponData.ReadAmmo(context, weapon);
                WeaponData.WriteAmmo(context, weapon, held + context.Evaluate(addAmmo.Amount).AsNumber());
            }
            return false;
        }
        if (statement is ReloadNode reload)
        {
            ExecuteReload(context, reload);
            return false;
        }
        // Self-test words (47) and the step sound (62a).
        if (statement is PassNode)
        {
            if (sheet.CurrentCase != null)
                SelfTest.Pass(sheet.CurrentCase);
            else if (warnedActions.Add("pass-no-case"))
                Debug.Log("EventRuntime: `pass` ran outside a self-test case — a case starts from a block that contains an `expect`.");
            return false;
        }
        if (statement is ExpectNode expect)
        {
            ConditionNode expected = Conditions.Parse(expect.Words);
            if (!Conditions.Evaluate(expected, context) && sheet.CurrentCase != null)
                SelfTest.Fail(sheet.CurrentCase, "expect failed: " + expect.Text);
            return false;
        }
        if (statement is TimeoutNode timeout)
        {
            SelfTest.TimeoutSeconds = timeout.Seconds;
            return false;
        }
        if (statement is TestNode)
            return false;
        if (statement is PlayStepSoundNode stepSound)
        {
            ExecutePlayStepSound(context, stepSound);
            return false;
        }
        if (statement is SetControlModeNode controlMode)
        {
            if (context.Runtime != null && context.Me != null)
                context.Runtime.SetControl(context.Me, controlMode.Mode);
            return false;
        }
        if (statement is SetControlGroupNode controlGroup)
        {
            ExecuteSetControlGroup(context, controlGroup);
            return false;
        }
        // The three build statements the parser produced and nothing executed before 13.7d.
        if (statement is SetBuildProgressNode buildProgress)
            return ExecuteSetBuildProgress(context, buildProgress);
        if (statement is AddBuildProgressNode addBuildProgress)
            return ExecuteAddBuildProgress(context, addBuildProgress);
        if (statement is SetBuildTimeNode buildTime)
            return ExecuteSetBuildTime(context, buildTime);
        // Mission objectives (task 41): the parser already built these nodes, so the runtime only
        // has to run them through the engine-free Quests rules.
        if (statement is SetObjectiveNode setObjective)
        {
            ExecuteSetObjective(context, setObjective);
            return false;
        }
        if (statement is ObjectiveNode objective)
        {
            ExecuteObjective(context, objective);
            return false;
        }
        // `set game file to "<name>"` (62f GameFile): names the scene-wide global sheet. The
        // parser built this node and nothing ran it.
        if (statement is SetGameFileNode gameFile)
        {
            ExecuteSetGameFile(context, gameFile);
            return false;
        }
        if (statement is SetTooltipNode tooltip)
        {
            // No tooltip/hover API exists in this Misty build, so name the gap instead of the
            // generic "action not supported yet" node warning.
            if (warnedActions.Add("tooltip"))
                Debug.Log("EventRuntime: \"set tooltip of " + tooltip.Thing + "\" is not supported in this Misty build — there is no tooltip or hover API");
            return false;
        }
        if (statement is BuffNode buffWord)
        {
            ExecuteBuff(context, buffWord);
            return false;
        }
        if (statement is RawActionNode raw)
        {
            ActionSpec spec = Actions.Parse(raw.Words);
            if (spec.Verb == ActionVerb.Wait)
            {
                // A value-form `run` must give its value back at once, so `wait` inside it is
                // refused with a warning and the call gives 0 (GTA2 language upgrade 5).
                if (context.ValueRunDepth > 0)
                {
                    context.ValueRunRefused = true;
                    WarnOnce("run-value-wait", RunValueWaitWarning);
                    return false;
                }
                // `wait random <a> to <b> seconds` rolls its range here, at run time (Flax
                // TryReadWaitSeconds), so each execution waits a fresh time in the range.
                double seconds = spec.WaitNode != null
                    ? ValueEvaluator.Evaluate(spec.WaitNode, null).AsNumber()
                    : (spec.HasNumber ? spec.Number : 0);
                sheet.Waiting.Add(new PendingRun
                {
                    EventIndex = eventIndex,
                    LineIndex = lineIndex + 1,
                    Gate = gate,
                    ConditionGate = conditionGate,
                    ResumeAt = Time + seconds,
                    Body = body,
                    Scratch = context.Scratch,
                });
                return true;
            }
            if (spec.Verb == ActionVerb.StopEvent)
            {
                if (context.ValueRunDepth > 0)
                {
                    context.ValueRunRefused = true;
                    WarnOnce("run-value-stop", RunValueStopWarning);
                    return true;
                }
                return true;
            }
            if (spec.Verb == ActionVerb.StopRepeat)
            {
                // `stop repeating`: ask the innermost loop to leave (it reads the flag when
                // this pass unwinds with no wait taken). Outside any loop it is a no-op —
                // the flag is cleared at the next fresh loop entry.
                sheet.RepeatStop = true;
                return sheet.RepeatDepth > 0;
            }
            Execute(context, spec);
            return false;
        }
        if (warnedActions.Add(statement.GetType().Name))
            Debug.Log("EventRuntime: action not supported yet: " + statement.GetType().Name);
        return false;
    }

    /// <summary>Deepest `run` nesting allowed (round 2 §9.4): a run cycle stops here with a warning.</summary>
    private const int MaxRunDepth = 64;

    internal const string RunValueWaitWarning =
        "`wait` inside a value-form `run` is not allowed — the block gives 0; use a statement `run` when the block needs a wait";
    internal const string RunValueStopWarning =
        "`stop this event` inside a value-form `run` is not allowed — the block gives 0; use a statement `run` when the block stops the event";

    /// <summary>One caller scratch entry saved around a parameterized call, so the caller's
    /// `set local` value (or its absence) comes back when the block ends.</summary>
    private struct ScratchSlot
    {
        public string Key;
        public bool Had;
        public ValueBox Value;
    }

    private static bool ArityMatches(NamedBlock block, int count)
    {
        return block.Parameters.Count == count;
    }

    private static string ArityWarning(NamedBlock block, int count)
    {
        string takes = block.Parameters.Count == 0
            ? "takes no values"
            : "takes " + block.Parameters.Count + " value" + (block.Parameters.Count == 1 ? "" : "s") +
              " (" + string.Join(" and ", block.Parameters) + ")";
        return "`run \"" + block.Name + "\"` got " + count + " value" + (count == 1 ? "" : "s") +
               " but the block " + takes;
    }

    private static List<ValueBox> EvaluateRunArgs(List<ValueNode> args, EventContext context)
    {
        var values = new List<ValueBox>();
        if (args == null)
            return values;
        for (int i = 0; i < args.Count; i++)
            values.Add(ValueBox.Copy(context.Evaluate(args[i])));
        return values;
    }

    private static List<ScratchSlot> BindParameters(NamedBlock block, List<ValueBox> values, EventContext context)
    {
        var saved = new List<ScratchSlot>();
        if (block.Parameters.Count == 0)
            return saved;
        if (context.Scratch == null)
            context.Scratch = new Dictionary<string, ValueBox>();
        for (int i = 0; i < block.Parameters.Count; i++)
        {
            string key = EventContext.ScratchKey(block.Parameters[i]);
            if (context.Scratch.TryGetValue(key, out ValueBox old))
                saved.Add(new ScratchSlot { Key = key, Had = true, Value = old });
            else
                saved.Add(new ScratchSlot { Key = key, Had = false, Value = default });
            context.Scratch[key] = i < values.Count ? values[i] : new ValueBox();
        }
        return saved;
    }

    private static void RestoreParameters(List<ScratchSlot> saved, EventContext context)
    {
        if (saved == null || saved.Count == 0 || context.Scratch == null)
            return;
        for (int i = 0; i < saved.Count; i++)
        {
            if (saved[i].Had)
                context.Scratch[saved[i].Key] = saved[i].Value;
            else
                context.Scratch.Remove(saved[i].Key);
        }
    }

    /// <summary>
    /// Runs one value-form <c>run "name" with …</c> (GTA2 language upgrade 5) and returns the
    /// block's <c>return</c> value. A block that falls off its end, is missing, has the wrong
    /// argument count, or hits the depth cap gives number 0. A value call never suspends: `wait`
    /// and `stop this event` inside it are refused with a warning by <see cref="RunStatement"/>.
    /// </summary>
    public ValueBox EvaluateRunBlock(RunValue call, EventContext context)
    {
        if (call == null || context == null || context.Sheet == null)
            return ValueBox.OfNumber(0);
        SheetInstance sheet = context.Sheet;
        if (sheet.Program == null ||
            !sheet.Program.NamedBlocks.TryGetValue(call.Name, out NamedBlock block))
        {
            WarnOnce("run-block:" + call.Name,
                "this sheet has no block named \"" + call.Name + "\" for `run` to jump to — define one with `== " + call.Name + " ==`");
            return ValueBox.OfNumber(0);
        }
        if (!ArityMatches(block, call.Args.Count))
        {
            WarnOnce("run-block-arity:" + call.Name + ":" + call.Args.Count, ArityWarning(block, call.Args.Count));
            return ValueBox.OfNumber(0);
        }
        if (sheet.RunBlockDepth >= MaxRunDepth)
        {
            WarnOnce("run-block-depth",
                "`run` nested " + MaxRunDepth + " blocks deep — a run cycle? (blocks that run each other need an exit condition)");
            return ValueBox.OfNumber(0);
        }
        List<ValueBox> values = EvaluateRunArgs(call.Args, context);
        List<ScratchSlot> saved = BindParameters(block, values, context);
        bool outerHasReturn = context.HasReturn;
        ValueBox outerReturn = context.ReturnValue;
        bool outerRefused = context.ValueRunRefused;
        context.HasReturn = false;
        context.ReturnValue = default;
        context.ValueRunRefused = false;
        context.ValueRunDepth++;
        sheet.RunBlockDepth++;
        RunBody(sheet, 0, block.Body, 0, true, true, context);
        sheet.RunBlockDepth--;
        context.ValueRunDepth--;
        ValueBox result = !context.ValueRunRefused && context.HasReturn && context.ReturnValue != null
            ? context.ReturnValue
            : ValueBox.OfNumber(0);
        context.HasReturn = outerHasReturn;
        context.ReturnValue = outerReturn;
        context.ValueRunRefused = outerRefused;
        RestoreParameters(saved, context);
        return result;
    }
}
