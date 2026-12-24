using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The UI half (section 63 step 5): the UI reads the conditions ask for, dialogue choice buttons, combine and use, and the setters for text, buttons, groups, sliders, progress and colour, plus type-on text and choice keys. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    /// <summary>An Input Field on the named actor, or on one of its children (a field is often a
    /// child of the panel the sheet names). Null when the actor or its field is gone.</summary>
    private InputField FindInputField(string name)
    {
        GameObject go = World.FindActor(name) as GameObject;
        if (go == null)
            return null;
        InputField field = go.GetComponent<InputField>();
        if (field == null)
            field = go.GetComponentInChildren<InputField>();
        return field;
    }

    /// <summary>True when the object is what the scene's Event System has selected — the port's
    /// only focus read (Misty's <see cref="EventSystem.currentSelectedGameObject"/>).</summary>
    private static bool IsUiSelected(GameObject go)
    {
        if (go == null)
            return false;
        EventSystem system = EventSystem.current;
        return system != null && system.currentSelectedGameObject == go;
    }

    /// <summary>The logical focus behind `focus` / `unfocus` (32a-2). The engine's selection
    /// answers for an Input Field, Button or Slider; this model covers every other control and
    /// gives the focus reads one name to compare.</summary>
    internal readonly UiFocus Focus = new UiFocus();

    /// <summary>`focus &lt;thing&gt;` / `unfocus &lt;thing&gt;` (32a-2). A control the engine can select
    /// takes the real selection as well, so typing and keyboard navigation work on it; any other
    /// actor is the logical focus only. Flax's real `Control.Focus()` has no Misty counterpart.</summary>
    internal void SetUiFocus(EventContext context, string thing, bool focused)
    {
        GameObject go = ResolveUiActor(context, thing);
        if (go == null)
        {
            if (warnedActions.Add((focused ? "focus:" : "unfocus:") + thing))
                Debug.Log("EventRuntime: " + (focused ? "focus" : "unfocus") + " \"" + thing +
                          "\" needs a scene actor with that name");
            return;
        }
        FocusActor(go, focused);
    }

    /// <summary>The focus write both `focus` and `navigate` end in, once the actor is known.
    /// A control the engine can select takes the real selection; anything else is the logical
    /// focus only (32a-2).</summary>
    internal void FocusActor(GameObject go, bool focused)
    {
        if (go == null)
            return;
        if (focused)
        {
            // Remember what the engine had selected when the focus was taken. Without it a
            // logical focus on an actor with no selectable control would be dropped on the very
            // next tick by a selection that was already there (see UiFocus.SelectionMoved).
            Focus.Focus(go.name, CurrentSelectionName());
            GameObject control = SelectableOn(go);
            if (control != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(control);
                // The engine now owns the focus; the remembered selection would be stale.
                Focus.SelectionWhenFocused = control.name;
            }
        }
        else
        {
            Focus.Unfocus(go.name);
            // Only clear the engine selection when it belongs to this actor: a sheet unfocusing
            // something else must not take the selection from the control that has it.
            GameObject control = SelectableOn(go);
            if (control != null && IsUiSelected(control) && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }

    /// <summary>The control on the actor (or a child of it) that the engine can select — an
    /// Input Field, Button or Slider — or null when the actor has none.</summary>
    private static GameObject SelectableOn(GameObject go)
    {
        if (go == null)
            return null;
        InputField field = go.GetComponent<InputField>();
        if (field == null)
            field = go.GetComponentInChildren<InputField>();
        if (field != null)
            return field.gameObject;
        Button button = go.GetComponent<Button>();
        if (button == null)
            button = go.GetComponentInChildren<Button>();
        if (button != null)
            return button.gameObject;
        Slider slider = go.GetComponent<Slider>();
        if (slider == null)
            slider = go.GetComponentInChildren<Slider>();
        return slider != null ? slider.gameObject : null;
    }

    /// <summary>The name of what the engine has selected, or empty when nothing is selected.</summary>
    private static string CurrentSelectionName()
    {
        EventSystem system = EventSystem.current;
        GameObject selected = system != null ? system.currentSelectedGameObject : null;
        return selected != null ? selected.name : "";
    }

    /// <summary>True when `thing` holds the focus: the logical name `focus` wrote, or the engine's
    /// selection on the actor or a control under it (32a-2).</summary>
    internal bool UiFocusIs(string thing)
    {
        if (string.IsNullOrEmpty(thing))
            return false;
        if (Focus.IsFocused(thing))
            return true;
        GameObject go = World.FindActor(thing) as GameObject;
        if (go == null)
            return false;
        if (IsUiSelected(go))
            return true;
        GameObject control = SelectableOn(go);
        return control != null && IsUiSelected(control);
    }

    /// <summary>Drops the logical focus when the engine's selection lands on another actor, so a
    /// click on a second control cannot leave two controls focused (32a-2). An empty selection
    /// keeps the logical focus: that is the case the model exists for.</summary>
    private void TickUiFocus()
    {
        if (Focus.Focused.Length == 0)
            return;
        EventSystem system = EventSystem.current;
        GameObject selected = system != null ? system.currentSelectedGameObject : null;
        if (selected == null)
            return;
        GameObject focusedActor = World.FindActor(Focus.Focused) as GameObject;
        if (focusedActor != null && IsSameOrChild(selected, focusedActor))
            return;
        // SelectionMoved ignores a selection that was already there when `focus` ran, so a
        // logical focus on a panel is not undone by an untouched selection elsewhere.
        Focus.SelectionMoved(selected.name);
    }

    private static bool IsSameOrChild(GameObject child, GameObject root)
    {
        if (child == null || root == null)
            return false;
        Transform t = child.transform;
        for (int depth = 0; t != null && depth < 16; depth++)
        {
            if (t.gameObject == root)
                return true;
            t = t.parent;
        }
        return false;
    }

    /// <summary>The one-frame button down state behind `&lt;thing&gt; is pressed` (62c).</summary>
    internal readonly ButtonPressState UiPresses = new ButtonPressState();

    /// <summary>`&lt;thing&gt; is pressed` / `is released` (62c) — the button's down state, read
    /// from the click that raised the matching trigger. Only the frame of the click answers
    /// pressed; the next frame answers released.</summary>
    internal static bool UiButtonPressed(EventContext context, string thing, bool released)
    {
        GameObject go = ResolveUiActor(context, thing);
        Button button = go != null ? go.GetComponent<Button>() : null;
        if (button == null && go != null)
            button = go.GetComponentInChildren<Button>();
        if (button == null)
            return false;
        ButtonPressState state = context.Runtime.UiPresses;
        return released
            ? state.IsReleased(button, Misty.Time.frameCount)
            : state.IsPressed(button, Misty.Time.frameCount);
    }

    /// <summary>`text of &lt;thing&gt; is &lt;value&gt;` (62c) — a Text label's text, else an Input
    /// Field's, on the named actor or a child of it. Null when nothing is there.</summary>
    internal static string TextOf(EventContext context, string thing)
    {
        GameObject go = ResolveUiActor(context, thing);
        if (go == null)
            return null;
        Text label = go.GetComponent<Text>();
        if (label == null)
            label = go.GetComponentInChildren<Text>();
        if (label != null)
            return label.text ?? "";
        InputField field = go.GetComponent<InputField>();
        if (field == null)
            field = go.GetComponentInChildren<InputField>();
        return field != null ? field.text ?? "" : null;
    }

    /// <summary>`progress of &lt;thing&gt; is &lt;value&gt;` (62c) — a filled Image's fill amount.</summary>
    internal static bool ProgressOf(EventContext context, string thing, out double progress)
    {
        progress = 0;
        GameObject go = ResolveUiActor(context, thing);
        Image image = go != null ? go.GetComponent<Image>() : null;
        if (image == null && go != null)
            image = go.GetComponentInChildren<Image>();
        if (image == null)
            return false;
        progress = image.fillAmount;
        return true;
    }

    /// <summary>`slider &lt;thing&gt; is &lt;value&gt;` (62c) — the Slider's own value.</summary>
    internal static bool SliderOf(EventContext context, string thing, out double value)
    {
        value = 0;
        GameObject go = ResolveUiActor(context, thing);
        Slider slider = go != null ? go.GetComponent<Slider>() : null;
        if (slider == null && go != null)
            slider = go.GetComponentInChildren<Slider>();
        if (slider == null)
            return false;
        value = slider.value;
        return true;
    }

    /// <summary>`&lt;thing&gt; is disabled` (62c) — the Button is not interactable. A missing Button
    /// reads as disabled, which is what Flax's world answered and what keeps a card that never
    /// got a Button from acting enabled.</summary>
    internal static bool ButtonDisabled(EventContext context, string thing)
    {
        GameObject go = ResolveUiActor(context, thing);
        Button button = go != null ? go.GetComponent<Button>() : null;
        if (button == null && go != null)
            button = go.GetComponentInChildren<Button>();
        return button == null || !button.interactable;
    }

    /// <summary>`&lt;thing&gt; is focused` (62c) — the thing, or an Input Field on it, holds the UI
    /// selection. Same focus read the `is focused` trigger uses.</summary>
    internal static bool UiFocused(EventContext context, string thing)
    {
        // The logical focus `focus <thing>` wrote wins over nothing: when no sheet ever focused
        // anything, the engine's selection answers exactly as before (32a-2).
        if (context.Runtime != null && context.Runtime.Focus.IsFocused(thing))
            return true;
        GameObject go = ResolveUiActor(context, thing);
        if (go == null)
            return false;
        if (IsUiSelected(go))
            return true;
        InputField field = go.GetComponent<InputField>();
        if (field == null)
            field = go.GetComponentInChildren<InputField>();
        return field != null && IsUiSelected(field.gameObject);
    }

    /// <summary>The actor a UI condition names, or null when there is no scene to ask.</summary>
    private static GameObject ResolveUiActor(EventContext context, string thing)
    {
        if (context == null || context.Runtime == null)
            return null;
        return ResolveActor(context, thing);
    }

    private double PollSliderValue(string name)
    {
        GameObject go = World.FindActor(name) as GameObject;
        if (go == null)
            return double.NaN;
        Slider slider = go.GetComponent<Slider>();
        if (slider == null)
            return double.NaN;
        return slider.value;
    }

    private void ShowChoice(EventContext context, string text)
    {
        ChoiceOption option = choices.Add(context.Me, World, text);
        if (option == null)
        {
            int next = 1;
            ChoiceSet existing = choices.For(context.Me);
            if (existing != null)
                next = existing.Options.Count + 1;
            Debug.Log("EventManager: show choice needs a scene Button named \"" +
                ChoiceManager.SlotName(next) + "\" (or Choice" +
                (char)('A' + Math.Min(next - 1, 25)) + ").");
            return;
        }
        Debug.Log("EventManager: show choice " + option.Index + ": " + text + " (button " + option.Button + ")");
        GameObject go = World.FindActor(option.Button) as GameObject;
        Button button = go != null ? go.GetComponent<Button>() : null;
        if (button != null)
        {
            button.onClick.RemoveAllListeners();
            string captured = option.Button;
            button.onClick.AddListener(delegate { PickChoice(captured); });
            Debug.Log("EventManager: wired onClick for " + option.Button);
        }
        else
        {
            Debug.Log("EventManager: button " + option.Button + " NOT FOUND (need a UI Button with that name)");
        }
        SetTextOfActor(option.Button, option.Label);
        if (go != null)
            go.SetActive(true);
    }

    private void PickChoice(string button)
    {
        Debug.Log("EventManager: PickChoice called for button " + button);
        if (!choices.TryFind(button, out ChoiceOption option, out ChoiceSet set))
        {
            Debug.Log("EventManager: PickChoice found no matching choice for " + button);
            return;
        }
        Debug.Log("EventManager: choice picked: " + option.Index + " -> " + option.Text);
        choices.Remove(set);
        for (int i = 0; i < set.Options.Count; i++)
        {
            GameObject go = World.FindActor(set.Options[i].Button) as GameObject;
            if (go != null)
                go.SetActive(false);
        }
        SheetInstance ownerSheet = null;
        for (int s = 0; s < Sheets.Count; s++)
        {
            if (Sheets[s] != null && Sheets[s].Actor == set.Owner)
            {
                ownerSheet = Sheets[s];
                break;
            }
        }
        if (ownerSheet != null)
            ownerSheet.Variables.SetLocal(set.Owner, ChoiceManager.PickedVariable, ValueBox.OfNumber(option.Index));
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor != set.Owner)
                continue;
            sheet.PushQueue.Enqueue(new PushSignal
            {
                Kind = TriggerKind.MessageArrives,
                Name = ChoiceManager.PickedMessage,
                Other = set.Owner,
            });
        }
    }

    /// <summary>`clear dialogue` (62j, Flax `ExecuteClearDialogue`): dismisses this sheet's
    /// dialogue in one word — the line still being typed goes without answering
    /// `when text finishes`, every label this sheet's dialogue typed into empties, its numbered
    /// choices hide, and the speaker it wrote clears. The backlog is history and is left alone.
    /// Like Flax, this does not raise `DialogueEnds`: only the runner's close does, once, after
    /// the `-> end` cleanup statement runs — a manual clear mid-conversation lets the runner
    /// advance (its line is no longer typing) and close it then.</summary>
    private void ClearDialogue(EventContext context)
    {
        GameObject owner = context.Me;
        // Misty's typing lives per sheet, so dropping this sheet's entries is Flax's
        // Typing.TakeActor: the reveal stops and never answers `when text finishes`.
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor != owner)
                continue;
            sheet.Typing.Clear();
        }
        CutVoice(owner);
        foreach (string label in dialogueState.LabelsFor(owner))
            SetTextOfActor(label, "");
        ChoiceSet set = choices.Take(owner);
        if (set != null)
        {
            for (int i = 0; i < set.Options.Count; i++)
            {
                GameObject go = World.FindActor(set.Options[i].Button) as GameObject;
                if (go != null)
                    go.SetActive(false);
            }
        }
        // Only a sheet that wrote the speaker clears it, so another NPC's line survives.
        if (dialogueState.Spoke(owner))
        {
            context.Write(new VariableValue { Owner = "", Name = "Speaker" }, ValueBox.OfText(""));
            SetTextOfActor("SpeakerLabel", "");
        }
        if (owner != null)
            dialogueState.Forget(owner);
    }

    private void SetTextOfActor(string actorName, string value)
    {
        if (string.IsNullOrEmpty(actorName))
            return;
        GameObject go = World.FindActor(actorName) as GameObject;
        Text label = go != null ? go.GetComponentInChildren<Text>() : null;
        if (label != null)
            label.text = value ?? "";
    }

    /// <summary>
    /// `set image of &lt;thing&gt; to &lt;sprite&gt;` and `set portrait of &lt;thing&gt; to "&lt;sprite&gt;"`
    /// (62g's UI gap): the engine's <c>Image</c> has no sprite, so the art is a hidden child actor
    /// called <c>Sprite_&lt;name&gt;</c> — the same scene-content rule a cursor follows. The line hides
    /// every <c>Sprite_*</c> child of that actor and shows the one it names; an empty name clears the
    /// art. A name with no child behind it warns once, so a typo does not silently show nothing.
    /// </summary>
    private void SetImageOf(string thing, string sprite)
    {
        if (string.IsNullOrEmpty(thing))
            return;
        GameObject target = World.FindActor(thing) as GameObject;
        if (target == null)
        {
            WarnOnce("image-actor:" + thing,
                "`set image of " + thing + "` found no actor with that name, so the art did not change");
            return;
        }

        bool clear = UiSprites.IsClear(sprite);
        int shown = 0;
        Transform parent = target.transform;
        int count = parent.childCount;
        for (int i = 0; i < count; i++)
        {
            Transform child = parent.GetChild(i);
            if (child == null)
                continue;
            GameObject art = child.gameObject;
            if (art == null || !UiSprites.TrySpriteOf(art.name, out string _))
                continue;
            bool on = !clear && UiSprites.Matches(sprite, art.name);
            if (on)
                shown++;
            if (art.activeSelf != on)
                art.SetActive(on);
        }

        if (!clear && shown == 0)
        {
            WarnOnce("image-missing:" + UiSprites.ActorNameFor(sprite),
                "`set image of " + thing + "` needs a child actor called \"" + UiSprites.ActorNameFor(sprite) +
                "\" \u2014 the engine's Image has no sprite, so the art is a scene actor named `Sprite_<name>`");
        }
    }

    private void DoCombine(EventContext context, string first, string second, string target)
    {
        Inventory bag = InventoryOf(context.Me);
        if (bag == null)
            return;
        Debug.Log("EventManager: combine " + first + " + " + second + " (bag \"" + bag.BagText() + "\")");
        if (!RecipeData.TryFind(context.Sheet.Variables, first, second, out RecipeRow recipe))
        {
            WarnOnce("combine-missing:" + first + "+" + second,
                "`combine " + first + " with " + second + "` isn't a recipe \u2014 " +
                RecipeData.DescribeMissing(context.Sheet.Variables, first, second));
            return;
        }
        string output = recipe.Output;
        if (string.IsNullOrEmpty(output))
        {
            WarnOnce("combine-nooutput:" + recipe.Name,
                "`" + recipe.Name + "With` in `RecipeData.events` names no `" + recipe.Name +
                "Output`, so `combine " + first + " with " + second + "` makes nothing.");
            return;
        }
        if (!string.IsNullOrEmpty(target) && !string.Equals(target, output, StringComparison.OrdinalIgnoreCase))
        {
            WarnOnce("combine-target:" + first + "+" + second,
                "`combine " + first + " with " + second + " into " + target + "` doesn't match `RecipeData.events` \u2014 " +
                first + " with " + second + " makes " + output + ". Nothing was combined.");
            return;
        }
        int need = recipe.Count < 1 ? 1 : recipe.Count;
        int made = recipe.OutputCount < 1 ? 1 : recipe.OutputCount;
        int have = bag.CountOf(first);
        int haveSecond = bag.CountOf(second);
        if (have < need || haveSecond < 1)
        {
            WarnOnce("combine-have:" + first + "+" + second,
                "`combine " + first + " with " + second + "` needs " + need + " " + first + " and 1 " + second +
                "; I have " + have + " " + first + " and " + haveSecond + " " + second + ". Nothing was combined.");
            return;
        }
        // Room for every output is answered on a copy of the grid first (Part E via Part B), so a
        // refusal leaves the bag and every cell exactly as they were.
        GridInventory grid = GridOf(bag, context.Sheet.Variables);
        ItemData.Footprint(context.Sheet.Variables, output, out int fw, out int fh, out int fmax);
        GridInventory trial = grid.Copy();
        for (int i = 0; i < need; i++)
            trial.RemoveOne(first);
        trial.RemoveOne(second);
        for (int i = 0; i < made; i++)
        {
            if (trial.TryAutoPlace(output, fw, fh, fmax, out _))
                continue;
            WarnOnce("combine-room:" + first + "+" + second,
                "`combine " + first + " with " + second + "` was refused \u2014 " +
                GridInventory.Describe(trial.LastRefusal) + " for " + output + ". Nothing was combined.");
            return;
        }
        for (int i = 0; i < need; i++)
            TakeBagItem(context.Me, first);
        TakeBagItem(context.Me, second);
        for (int i = 0; i < made; i++)
        {
            grid.TryAutoPlace(output, fw, fh, fmax, out _);
            // The cells were chosen here, so the bag add must not auto-place a second time.
            BagAdd(context.Me, context.Sheet.Variables, output, false);
        }
        NotifyBagChanged(context.Me);
        Debug.Log("EventManager: combined " + first + " + " + second + " -> " + output);
    }

    private void DoUse(EventContext context, ActionSpec spec)
    {
        Inventory bag = InventoryOf(context.Me);
        if (bag == null)
            return;
        if (string.IsNullOrEmpty(spec.To))
        {
            Debug.Log("EventManager: use " + spec.Thing);
            return;
        }
        if (RecipeData.TryFind(context.Sheet.Variables, spec.Thing, spec.To, out _))
        {
            DoCombine(context, spec.Thing, spec.To, "");
            return;
        }
        if (bag.Has(spec.Thing))
        {
            GameObject target = ResolveActor(context, spec.To);
            if (target != null)
            {
                Debug.Log("EventManager: used " + spec.Thing + " on " + spec.To);
                SheetInstance targetSheet = SheetFor(target);
                if (targetSheet != null)
                    targetSheet.PushQueue.Enqueue(new PushSignal
                    {
                        Kind = TriggerKind.MessageArrives,
                        Name = "used " + spec.Thing + " on",
                        Other = target,
                    });
                return;
            }
        }
        if (warnedActions.Add("use:" + spec.Thing + "+" + spec.To))
            Debug.Log("EventManager: use " + spec.Thing + " with/on " + spec.To + " — no recipe, and " + spec.Thing + " not in bag or target not found");
    }

    private void NotifyBagChanged(GameObject actor)
    {
        Inventory bag = InventoryOf(actor);
        if (bag != null)
        {
            bag.FillGrid();
            PaintGrid(null, "BagGrid", bag);
            PaintGrid2D(actor, bag);
            FillList(null, "BagList", bag);
        }
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor != actor)
                continue;
            sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.BagChanges });
        }
    }

    private void SetText(EventContext context, string thing, string text, bool reveal)
    {
        if (string.IsNullOrEmpty(thing))
        {
            if (warnedActions.Add("settext-noname"))
                Debug.Log("EventRuntime: \"set text of\" needs the name of the thing — like \"set text of ScoreLabel to Score\"");
            return;
        }
        GameObject go = ResolveActor(context, thing);
        if (go == null)
        {
            if (warnedActions.Add("settext:" + thing))
                Debug.Log("EventRuntime: \"set text of " + thing + "\" needs an actor with a Text or InputField component (couldn't find one named \"" + thing + "\")");
            return;
        }
        // Flax's SetText handles a TextBox as well as a label, and a Button's label usually lives
        // on a child, so try the actor then its children, and write InputField.text too.
        InputField field = go.GetComponent<InputField>();
        if (field == null)
            field = go.GetComponentInChildren<InputField>();
        if (field != null)
        {
            if (reveal && !go.activeSelf)
                go.SetActive(true);
            field.text = text ?? "";
            return;
        }
        Text label = go.GetComponent<Text>();
        if (label == null)
            label = go.GetComponentInChildren<Text>();
        if (label == null)
        {
            if (warnedActions.Add("settext:" + thing))
                Debug.Log("EventRuntime: \"set text of " + thing + "\" needs an actor with a Text or InputField component (couldn't find one named \"" + thing + "\")");
            return;
        }
        SetTextOnLabel(go, text, reveal);
    }

    private void SetButtonEnabled(EventContext context, string thing, bool enabled)
    {
        if (string.IsNullOrEmpty(thing))
        {
            if (warnedActions.Add("setbutton-noname"))
                Debug.Log("EventRuntime: \"set button\" needs the name of the button — like \"set button RestartButton enabled\"");
            return;
        }
        GameObject go = ResolveActor(context, thing);
        Button button = go != null ? go.GetComponent<Button>() : null;
        if (button == null)
        {
            if (warnedActions.Add("setbutton:" + thing))
                Debug.Log("EventRuntime: \"set button " + thing + " " + (enabled ? "enabled" : "disabled") + "\" needs an actor with a Button component (couldn't find one named \"" + thing + "\")");
            return;
        }
        button.interactable = enabled;
    }

    /// <summary>
    /// `show group &lt;tag&gt;` / `hide group &lt;tag&gt;` (Task 32a-1): activate or deactivate every
    /// actor carrying the tag. Members are seeded from the world the first time and retained
    /// in <see cref="groups"/> across a hide — the engine's tag search is active-only, so a
    /// hidden panel could not be rediscovered. On show, sheets inside the revealed subtree
    /// are registered (an inactive-at-start panel never ran `Awake`); registration dedupes by
    /// actor, so sheets that were already live are skipped. An unknown tag warns once.
    /// Caveat: a panel authored inactive at scene start cannot be discovered at all — author
    /// panels active and hide them with `hide group` on `when scene starts`.
    /// </summary>
    private void SetGroupVisible(string tag, bool on)
    {
        if (string.IsNullOrEmpty(tag))
        {
            if (warnedActions.Add("group-notag"))
                Debug.Log("EventRuntime: \"" + (on ? "show" : "hide") + " group\" needs a tag — like \"show group bag\"");
            return;
        }
        if (!groups.TryGetValue(tag, out List<GameObject> members))
        {
            members = new List<GameObject>();
            groups[tag] = members;
        }
        members.RemoveAll(member => member == null);
        if (members.Count == 0)
        {
            foreach (object found in ActorRefs.TagCandidates(World, tag, null, false))
            {
                GameObject go = found as GameObject;
                if (go != null && !members.Contains(go))
                    members.Add(go);
            }
        }
        if (members.Count == 0)
        {
            if (warnedActions.Add("group:" + tag))
                Debug.Log("EventRuntime: \"" + (on ? "show" : "hide") + " group " + tag +
                          "\" matched no actors — tag the panel's actors first");
            return;
        }
        for (int i = 0; i < members.Count; i++)
        {
            members[i].SetActive(on);
            if (on)
                RegisterRevealedSheets(members[i]);
        }
    }

    /// <summary>Registers every `EventSheet` in a just-revealed subtree (Task 32a-1), the
    /// member itself included. `EventManager.Register` dedupes by actor.</summary>
    private static void RegisterRevealedSheets(GameObject root)
    {
        var stack = new Stack<GameObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            GameObject go = stack.Pop();
            EventSheet sheet = go.GetComponent<EventSheet>();
            if (sheet != null)
                EventManager.Register(sheet);
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                stack.Push(t.GetChild(i).gameObject);
        }
    }

    private void SetSlider(EventContext context, string thing, double value)
    {
        if (string.IsNullOrEmpty(thing))
        {
            if (warnedActions.Add("setslider-noname"))
                Debug.Log("EventRuntime: \"set slider\" needs the name of the slider — like \"set slider HealthBar to 50\"");
            return;
        }
        GameObject go = ResolveActor(context, thing);
        Slider slider = go != null ? go.GetComponent<Slider>() : null;
        if (slider == null)
        {
            if (warnedActions.Add("setslider:" + thing))
                Debug.Log("EventRuntime: \"set slider " + thing + "\" needs an actor with a Slider component (couldn't find one named \"" + thing + "\")");
            return;
        }
        double sliderValue = value <= 1 ? value * 100.0 : value;
        if (sliderValue < 0) sliderValue = 0;
        if (sliderValue > 100) sliderValue = 100;
        slider.minValue = 0;
        slider.maxValue = 100;
        slider.value = (float)sliderValue;
    }

    private void SetProgress(EventContext context, string thing, double value, bool reveal)
    {
        if (string.IsNullOrEmpty(thing))
        {
            if (warnedActions.Add("setprogress-noname"))
                Debug.Log("EventRuntime: \"set progress of\" needs the name of the progress bar — like \"set progress of HealthBar to 0.5\"");
            return;
        }
        GameObject go = ResolveActor(context, thing);
        Image image = go != null ? go.GetComponent<Image>() : null;
        if (image == null)
        {
            if (warnedActions.Add("setprogress:" + thing))
                Debug.Log("EventRuntime: \"set progress of " + thing + "\" needs an actor with an Image component (a filled image) — couldn't find one named \"" + thing + "\"");
            return;
        }
        double progress = value > 1 ? value / 100.0 : value;
        if (progress < 0) progress = 0;
        if (progress > 1) progress = 1;
        if (reveal && !go.activeSelf)
            go.SetActive(true);
        image.fillAmount = (float)progress;
    }

    private void SetControlColor(EventContext context, string thing, string color)
    {
        if (string.IsNullOrEmpty(thing) || string.IsNullOrEmpty(color))
        {
            if (warnedActions.Add("setcolor-noname"))
                Debug.Log("EventRuntime: \"set color of\" needs a thing and a color — like \"set color of HeartIcon to \\\"1 0 0\\\"\"");
            return;
        }
        Color parsed;
        if (!TryParseColor(color, out parsed))
        {
            if (warnedActions.Add("setcolor-parse:" + color))
                Debug.Log("EventRuntime: couldn't parse \"" + color + "\" as a color — use \"r g b\" or \"r g b a\" with 0-1 floats");
            return;
        }
        GameObject go = ResolveActor(context, thing);
        Image image = go != null ? go.GetComponent<Image>() : null;
        if (image == null && go != null)
            image = go.GetComponentInChildren<Image>();
        if (image != null)
        {
            image.color = parsed;
            return;
        }
        Text text = go != null ? go.GetComponent<Text>() : null;
        if (text == null && go != null)
            text = go.GetComponentInChildren<Text>();
        if (text != null)
        {
            text.color = parsed;
            return;
        }
        if (warnedActions.Add("setcolor:" + thing))
            Debug.Log("EventRuntime: \"set color of " + thing + "\" needs an actor with an Image or Text component (couldn't find one named \"" + thing + "\")");
    }

    private void RunTypeText(EventContext context, SheetInstance sheet, string target, string text, double cps)
    {
        if (string.IsNullOrEmpty(target))
        {
            if (warnedActions.Add("typetext-noname"))
                Debug.Log("EventRuntime: \"type text\" needs a label — like \"type text \\\"hi\\\" into DialogLabel speed 30\"");
            return;
        }
        GameObject go = ResolveActor(context, target);
        Text label = go != null ? go.GetComponent<Text>() : null;
        if (label == null && go != null)
            label = go.GetComponentInChildren<Text>();
        if (label == null)
        {
            if (warnedActions.Add("typetext:" + target))
                Debug.Log("EventRuntime: \"type text into " + target + "\" needs an actor with a Text component");
            return;
        }
        // Remembered so `clear dialogue` can empty every label this sheet's dialogue wrote (62j).
        dialogueState.RememberLabel(context.Me, target);
        string full = text ?? "";
        if (cps <= 0)
        {
            label.text = full;
            sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.TextFinishes, Name = target });
            return;
        }
        label.text = "";
        sheet.Typing.Add(new TypingState
        {
            FullText = full,
            TargetName = target,
            Target = label,
            CharsPerSecond = cps,
            LastUpdate = Time,
        });
    }

    private void TickTyping(SheetInstance sheet)
    {
        for (int i = sheet.Typing.Count - 1; i >= 0; i--)
        {
            TypingState t = sheet.Typing[i];
            if (t.Target == null)
            {
                sheet.Typing.RemoveAt(i);
                continue;
            }
            double delta = Time - t.LastUpdate;
            t.LastUpdate = Time;
            if (delta > 0)
                t.Accumulator += delta * t.CharsPerSecond;
            int target = (int)t.Accumulator;
            if (target > t.Revealed)
            {
                if (target > t.FullText.Length)
                    target = t.FullText.Length;
                t.Revealed = target;
                t.Target.text = t.FullText.Substring(0, t.Revealed);
            }
            if (t.Revealed >= t.FullText.Length)
            {
                sheet.Typing.RemoveAt(i);
                sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.TextFinishes, Name = t.TargetName });
            }
        }
    }

    private void PollChoiceKeys()
    {
        for (int i = 1; i <= 9; i++)
        {
            KeyCode key = (KeyCode)((int)KeyCode.Alpha0 + i);
            if (!Input.GetKeyDown(key))
                continue;
            Debug.Log("EventManager: number key " + i + " pressed");
            for (int s = 0; s < Sheets.Count; s++)
            {
                SheetInstance sheet = Sheets[s];
                if (sheet == null || sheet.Actor == null)
                    continue;
                ChoiceSet set = choices.For(sheet.Actor);
                if (set == null)
                    continue;
                int drawn = 0;
                for (int o = 0; o < set.Options.Count; o++)
                {
                    drawn++;
                    if (drawn == i)
                    {
                        Debug.Log("EventManager: keyboard pick " + i + " -> " + set.Options[o].Button);
                        PickChoice(set.Options[o].Button);
                        return;
                    }
                }
            }
        }
    }
}
