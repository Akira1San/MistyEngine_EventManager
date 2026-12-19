using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The event body and its statements (section 63 step 4): `RunEvent` fires one trigger's block, `RunBody` walks the lines and gates them, and `RunStatement` runs one line. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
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
        }
        var context = new EventContext
        {
            Me = (signal != null ? signal.MeOverride as GameObject : null) ?? sheet.Actor,
            Other = signal != null ? signal.Other : null,
            Runtime = this,
            Sheet = sheet,
            DamageApplied = signal != null && signal.DamageApplied,
            CarriedDamage = signal != null ? signal.CarriedDamage : 0,
            // Fresh scratch table per event run (round 2 §9.2); a wait carries this same
            // table on its PendingRun, and the run's end drops it with the context.
            Scratch = new Dictionary<string, ValueBox>(),
        };
        // A message template hands its numbers to the body as `my <slot>` and `my DamageTaken`
        // before the first line reads them (38a).
        TriggerDescriptor descriptor = sheet.Triggers[eventIndex];
        if (signal != null && descriptor.Kind == TriggerKind.MessageArrives && descriptor.MessagePattern)
            BindMessageCaptures(sheet, descriptor, signal);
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
        if (condition.Kind == ConditionKind.Unknown && line.Words.Count > 1)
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
        // These locals are not carried across a `wait`, and they do not need to be: a `wait`
        // suspends only when its own gate is true, so a wait line at chain level sits after a
        // taken `if`/`elif` (ConditionGate true) or after a taken `otherwise`; then the resumed
        // `otherwise` gets `!conditionGate` = false, a second `otherwise` is a load error, and
        // a `wait` between `if` and `elif` is a load error. A wait inside a branch resumes that
        // branch's own body, where no sibling chain lines of the outer level exist.
        bool bodyGate = gate;
        bool chainTaken = false;
        bool chainElif = false;
        for (int i = startIndex; i < body.Count; i++)
        {
            BodyLineNode line = body[i];
            if (line.IsElif)
            {
                bool result = bodyGate && !chainTaken && EvaluateConditionLine(line, context);
                gate = result;
                conditionGate = result;
                chainTaken = chainTaken || result;
                chainElif = true;
                firstCondition = false;
                if (line.Body != null && RunBody(sheet, eventIndex, line.Body, 0, gate, conditionGate, context))
                    return true;
                continue;
            }
            if (line.IsCondition)
            {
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
                gate = chainElif ? (bodyGate && !chainTaken) : !conditionGate;
                if (line.Body != null && RunBody(sheet, eventIndex, line.Body, 0, gate, conditionGate, context))
                    return true;
                continue;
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
            double amount = ValueEvaluator.Evaluate(add.Amount, context.Resolve).AsNumber();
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
            // occupies its slot (the base's `<Base>Slot` data decides it) and record the worn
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
            ValueBox value = ValueEvaluator.Evaluate(addRow.Value, context.Resolve);
            AddListRow(context, addRow.Thing, value.AsText());
            return false;
        }
        if (statement is SetListRowNode setRow)
        {
            ValueBox value = ValueEvaluator.Evaluate(setRow.Value, context.Resolve);
            SetListRow(context, setRow.Thing, setRow.Index, value.AsText());
            return false;
        }
        if (statement is RemoveListRowNode removeRow)
        {
            ValueBox value = ValueEvaluator.Evaluate(removeRow.Value, context.Resolve);
            RemoveListRow(context, removeRow.Thing, value.AsText());
            return false;
        }
        if (statement is RunBlockNode runBlock)
        {
            // `run "<name>"` (round 2 §9.4): execute the named block inline with this run's
            // context, then continue after the `run`. A wait inside the block suspends on the
            // block's own body like any nested block; the depth cap is what a run cycle hits.
            const int maxRunDepth = 64;
            if (sheet.Program == null ||
                !sheet.Program.NamedBlocks.TryGetValue(runBlock.Name, out List<BodyLineNode> target))
            {
                WarnOnce("run-block:" + runBlock.Name,
                    "this sheet has no block named \"" + runBlock.Name + "\" for `run` to jump to — define one with `== " + runBlock.Name + " ==`");
                return false;
            }
            if (sheet.RunBlockDepth >= maxRunDepth)
            {
                WarnOnce("run-block-depth",
                    "`run` nested " + maxRunDepth + " blocks deep — a run cycle? (blocks that run each other need an exit condition)");
                return true;
            }
            sheet.RunBlockDepth++;
            bool stopped = RunBody(sheet, eventIndex, target, 0, true, true, context);
            sheet.RunBlockDepth--;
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
                    ValueBox value = ValueEvaluator.Evaluate(setSlot.Value, context.Resolve);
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
                    ? (int)Math.Round(ValueEvaluator.Evaluate(hold.SlotValue, context.Resolve).AsNumber())
                    : hold.Slot;
                GridInventory grid = GridOf(bag, context.Sheet.Variables);
                if (grid.ItemAt(holdSlot - 1) == null)
                {
                    WarnOnce("hold-empty:" + holdSlot,
                        "slot " + holdSlot + " of my inventory is empty \u2014 nothing to hold.");
                    return false;
                }
                heldCells[context.Me] = holdSlot;
                if (context.Sheet != null && context.Sheet.Variables != null)
                    context.Sheet.Variables.SetLocal(context.Me, "HeldCell", ValueBox.OfNumber(holdSlot));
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
                    ? (int)Math.Round(ValueEvaluator.Evaluate(moveHeld.SlotValue, context.Resolve).AsNumber())
                    : moveHeld.Slot;
                if (held < 1)
                {
                    WarnOnce("moveheld-none:" + moveSlot,
                        "`move held item to slot " + moveSlot + "` needs a held item first \u2014 `hold inventory slot 3`.");
                    return false;
                }
                if (!grid.Move(held - 1, moveSlot - 1))
                {
                    WarnOnce("moveheld-refused:" + moveSlot + ":" + grid.LastRefusal,
                        "`move held item to slot " + moveSlot + "` was refused \u2014 " +
                        GridInventory.Describe(grid.LastRefusal) + ". It stays in slot " + held + ".");
                    return false;
                }
                heldCells.Remove(context.Me);
                if (context.Sheet != null && context.Sheet.Variables != null)
                    context.Sheet.Variables.SetLocal(context.Me, "HeldCell", ValueBox.OfNumber(0));
                PaintGrid2D(context.Me, bag);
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
                ? ValueEvaluator.Evaluate(combine.FirstValue, context.Resolve).AsText() : combine.First;
            string second = combine.SecondValue != null
                ? ValueEvaluator.Evaluate(combine.SecondValue, context.Resolve).AsText() : combine.Second;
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
            string npc = ValueEvaluator.Evaluate(talk.Value, context.Resolve).AsText();
            context.Write(new VariableValue { Owner = "my", Name = "talkingTo" }, ValueBox.OfText(npc));
            TalkTo(context, npc);
            return false;
        }
        if (statement is ShowChoiceNode showChoice)
        {
            ShowChoice(context, ValueEvaluator.Evaluate(showChoice.Value, context.Resolve).AsText());
            return false;
        }
        if (statement is ClearDialogueNode)
        {
            ClearDialogue(context);
            return false;
        }
        if (statement is SetSpeakerNode setSpeaker)
        {
            string value = ValueEvaluator.Evaluate(setSpeaker.Value, context.Resolve).AsText();
            SetTextOfActor("SpeakerLabel", value);
            context.Write(new VariableValue { Owner = "", Name = "Speaker" }, ValueBox.OfText(value));
            // Recorded so `clear dialogue` clears the speaker only when this sheet wrote it (62j).
            dialogueState.MarkSpeaker(context.Me);
            return false;
        }
        if (statement is PlayVoiceNode playVoice)
        {
            string value = ValueEvaluator.Evaluate(playVoice.Value, context.Resolve).AsText();
            PlayVoice(context, value);
            return false;
        }
        if (statement is AddBacklogNode addBacklog)
        {
            // Flax `ExecuteAddBacklog` (62j): a blank line never joins the history; a real one
            // appends (capped by `BacklogLimit`) and repaints the scene's backlog rows.
            string text = ValueEvaluator.Evaluate(addBacklog.Value, context.Resolve).AsText();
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
        if (statement is SetNode set)
        {
            ValueBox value = ValueEvaluator.Evaluate(set.Value, context.Resolve);
            if (set.Op != '\0' && set.Right != null)
            {
                double left = value.AsNumber();
                double right = ValueEvaluator.Evaluate(set.Right, context.Resolve).AsNumber();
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
            double amount = ValueEvaluator.Evaluate(addNode.Amount, context.Resolve).AsNumber();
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
            sheet.CurrentState = setState.State;
            sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.StateIs, Name = setState.State });
            return false;
        }
        if (statement is SetTextNode setText)
        {
            ValueBox value = ValueEvaluator.Evaluate(setText.Value, context.Resolve);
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
            ValueBox value = ValueEvaluator.Evaluate(setSlider.Value, context.Resolve);
            SetSlider(context, setSlider.Thing, value.AsNumber());
            return false;
        }
        if (statement is SetProgressNode setProgress)
        {
            ValueBox value = ValueEvaluator.Evaluate(setProgress.Value, context.Resolve);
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
            ValueBox value = ValueEvaluator.Evaluate(typeText.Value, context.Resolve);
            double cps = ValueEvaluator.Evaluate(typeText.Speed, context.Resolve).AsNumber();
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
                WeaponData.WriteAmmo(context, weapon, ValueEvaluator.Evaluate(setAmmo.Value, context.Resolve).AsNumber());
            return false;
        }
        if (statement is AddAmmoNode addAmmo)
        {
            string weapon = ResolveWeaponName(context, addAmmo.Weapon, addAmmo.WeaponVariable, "add to ammo");
            if (weapon.Length > 0)
            {
                double held = WeaponData.ReadAmmo(context, weapon);
                WeaponData.WriteAmmo(context, weapon, held + ValueEvaluator.Evaluate(addAmmo.Amount, context.Resolve).AsNumber());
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
                return true;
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
}
