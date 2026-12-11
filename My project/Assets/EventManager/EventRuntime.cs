using System;
using System.Collections.Generic;
using System.Globalization;
using Game;
using Misty;

public class EventContext
{
    public GameObject Me;
    public object Other;
    public EventRuntime Runtime;
    public SheetInstance Sheet;

    /// <summary>
    /// True while this event answers a <c>"damage"</c> message the <c>damage</c> verb sent
    /// (<see cref="PushSignal.DamageApplied"/>). <c>other's damage</c> then reads
    /// <see cref="CarriedDamage"/> instead of the attacker's variable: 0 when the victim's health
    /// already took the hit, or the number itself when the victim has no health stat.
    /// </summary>
    public bool DamageApplied;

    /// <summary>What a verb-sent <c>"damage"</c> message carries (see
    /// <see cref="PushSignal.CarriedDamage"/>).</summary>
    public double CarriedDamage;

    /// <summary>This sheet's variable store — the per-actor locals the order helpers read, so
    /// `OrderManager.AttackRangeOf(context)` can ask `my attack range` the way Flax did.</summary>
    public EventVariables Variables { get { return Sheet != null ? Sheet.Variables : null; } }

    /// <summary>
    /// The owner a variable really has. The parser hands a `set`/`add`/`deduct` target through as
    /// one flat name (<c>my hp</c>, <c>other's damage</c>) while a condition splits it into owner +
    /// name, so the two spellings used to address *different* variables — `set my hp to 3` wrote a
    /// global literally called "my hp" that `my hp is lower than 20` never saw. Peeling the prefix
    /// here is what makes the write and the read the same variable.
    /// </summary>
    public static VariableValue Normalize(VariableValue variable)
    {
        if (variable == null || !string.IsNullOrEmpty(variable.Owner) || string.IsNullOrEmpty(variable.Name))
            return variable;
        string name = variable.Name;
        // `my bag` is its own computed read (`ReadMy` handles the inventory), not a local called
        // "bag", so it is left alone.
        if (name.StartsWith("my ", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(name, "my bag", StringComparison.OrdinalIgnoreCase))
            return new VariableValue
            {
                Line = variable.Line,
                Owner = "my",
                Name = name.Substring(3),
                Negated = variable.Negated,
            };
        if (name.StartsWith("other's ", StringComparison.OrdinalIgnoreCase))
            return new VariableValue
            {
                Line = variable.Line,
                Owner = "other",
                Name = name.Substring(8),
                Negated = variable.Negated,
            };
        if (name.StartsWith("global ", StringComparison.OrdinalIgnoreCase))
            return new VariableValue
            {
                Line = variable.Line,
                Name = name.Substring(7),
                Negated = variable.Negated,
            };
        return variable;
    }

    public ValueBox Read(VariableValue variable)
    {
        variable = Normalize(variable);
        ValueBox box;
        if (variable.Owner == "my" || variable.Owner == "me")
            box = ReadMy(variable.Name);
        else if (variable.Owner == "other")
        {
            // `other's damage` on a victim's sheet reads the *other actor's* store — the port keeps
            // one EventVariables per sheet, so a bullet's stamped number lives on the bullet's
            // sheet, not the sheet that is running (Task 38g). The acting sheet's own store is
            // tried first, which is what a `set other's hp` write lands in.
            box = new ValueBox();
            // A message the `damage` verb sent carries its own number (38a): 0 when the victim's
            // health already took the hit, so `add -other's damage to my hp` cannot take it twice;
            // the hit itself when the victim has no health stat, so the message is the only way it
            // can land.
            if (DamageApplied && string.Equals(variable.Name, "damage", System.StringComparison.OrdinalIgnoreCase))
                return ValueBox.OfNumber(CarriedDamage);
            if (Sheet.Variables.HasLocal(Other, variable.Name))
                box = Sheet.Variables.GetLocal(Other, variable.Name);
            else
            {
                SheetInstance otherSheet = Runtime != null ? Runtime.SheetForActor(Other as GameObject) : null;
                if (otherSheet != null && otherSheet.Variables.HasLocal(Other, variable.Name))
                    box = otherSheet.Variables.GetLocal(Other, variable.Name);
            }
        }
        else if (string.IsNullOrEmpty(variable.Owner) && variable.Name == "my bag")
            box = ReadMy("bag");
        else if (string.IsNullOrEmpty(variable.Owner) && variable.Name != null &&
                 variable.Name.StartsWith("description of ", StringComparison.OrdinalIgnoreCase))
        {
            // `description of <thing>` (Task 59b): the base's Description from ItemData.events.
            // A `my <var>` operand reads that variable's text first (inspect on click); a bare
            // operand is the item name itself. No base row, or no Description, reads empty.
            string operand = variable.Name.Substring("description of ".Length).Trim();
            string itemName = operand.StartsWith("my ", StringComparison.OrdinalIgnoreCase)
                ? ReadMy(operand.Substring(3).Trim()).AsText()
                : operand;
            string description = "";
            if (Sheet != null)
            {
                // A clicked grid cell reads `Sword x2` for a stack (`my ClickedSlot`), which
                // names no base — fall back to the base name once (Task 59c inspect-on-click).
                string lookup = itemName;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (ItemData.TryGet(Sheet.Variables, lookup, out ItemBase basis))
                    {
                        description = basis.Description ?? "";
                        break;
                    }
                    int cut = lookup.LastIndexOf(" x", StringComparison.OrdinalIgnoreCase);
                    if (cut < 0 || attempt == 1 ||
                        !int.TryParse(lookup.Substring(cut + 2), out _))
                        break;
                    lookup = lookup.Substring(0, cut).Trim();
                }
                if (description.Length == 0)
                {
                    // A rolled display name (`Fiery Ring`) names no base row — resolve it
                    // through the carried instance to its base's description.
                    string rolledBase = Runtime != null ? Runtime.RolledBaseFor(Me, itemName) : null;
                    if (rolledBase != null && ItemData.TryGet(Sheet.Variables, rolledBase, out ItemBase rolledBasis))
                        description = rolledBasis.Description ?? "";
                }
            }
            box = ValueBox.OfText(description);
        }
        else if (ResourceManager.TryReadAt(Sheet.Variables, variable.Name, out ValueBox resource))
            // A declared resource (`Minerals`, `Supply Used`, …) is an ordinary global that reads
            // 0 before it is ever set, and every spelling reaches the one canonical name (13.7b).
            box = resource;
        else
            box = Sheet.Variables.GetGlobal(variable.Name);
        if (variable.Negated)
            box = ValueBox.OfNumber(-box.AsNumber());
        return box;
    }

    public ValueBox Resolve(VariableValue variable)
    {
        return Read(variable);
    }

    public ValueBox ReadMy(string name)
    {
        // `my selected unit` / `building` / `kind` / `count` — the selection as a readable value
        // (13.7a part C), so a HUD line shows it without a condition of its own. The names are the
        // runtime's, so a sheet that wants its own `selected kind` local should pick another word.
        const string selectedPrefix = "selected ";
        if (Runtime != null && name != null &&
            name.StartsWith(selectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string what = name.Substring(selectedPrefix.Length).Trim().ToLowerInvariant();
            IReadOnlyList<object> picked = Runtime.Selection.Selected;
            if (what == "count")
                return ValueBox.OfNumber(picked.Count);
            object actor;
            if (what == "unit")
                actor = SelectionInfo.FirstUnit(picked, Runtime.IsBuildingActor);
            else if (what == "building")
                actor = SelectionInfo.FirstBuilding(picked, Runtime.IsBuildingActor);
            else if (what == "kind")
                actor = picked.Count > 0 ? picked[0] : null;
            else
                return ValueBox.OfText("");
            if (actor == null)
                return ValueBox.OfText("");
            return ValueBox.OfText(what == "kind"
                ? Runtime.KindOfActor(actor)
                : Runtime.World.NameOf(actor));
        }
        if (name == "bag")
        {
            Inventory bag = Runtime.InventoryOf(Me);
            return ValueBox.OfText(bag != null ? bag.BagText() : "");
        }
        if (name == "bag items")
        {
            Inventory bag = Runtime.InventoryOf(Me);
            return ValueBox.OfText(bag != null ? Runtime.BagItemsText(Me, bag) : "");
        }
        const string bagPrefix = "bag count of ";
        if (name.StartsWith(bagPrefix, System.StringComparison.Ordinal))
        {
            string item = name.Substring(bagPrefix.Length);
            Inventory bag = Runtime.InventoryOf(Me);
            return ValueBox.OfNumber(bag != null ? bag.CountOf(item) : 0);
        }
        // `my bag has room` — 1 when anything at all would fit (see BagHasRoomAny).
        if (name == "bag room")
            return ValueBox.OfNumber(Runtime.BagHasRoomAny(Me, Sheet != null ? Sheet.Variables : null) ? 1 : 0);
        // `my bag has room for <thing>` — 1 when one more of it would fit (see BagHasRoom).
        const string bagRoomPrefix = "bag room for ";
        if (name.StartsWith(bagRoomPrefix, System.StringComparison.Ordinal))
        {
            string item = name.Substring(bagRoomPrefix.Length);
            return ValueBox.OfNumber(Runtime.BagHasRoom(Me, Sheet != null ? Sheet.Variables : null, item) ? 1 : 0);
        }
        // `my Ammo` is the held weapon's count, so one HUD line can show the selected
        // weapon's rounds without the sheet mirroring it (Task 38b).
        if (string.Equals(name, "Ammo", StringComparison.OrdinalIgnoreCase))
        {
            string held = Sheet != null && Me != null &&
                          Sheet.Variables.HasLocal(Me, WeaponData.CurrentWeaponVariable)
                ? Sheet.Variables.GetLocal(Me, WeaponData.CurrentWeaponVariable).AsText()
                : "";
            return ValueBox.OfNumber(WeaponData.ReadAmmo(this, held));
        }
        // `my "Fire Mastery" level` — this actor's level in a skill node (39a). The parser
        // builds the name as `skill level <name>`, so it is answered from the tree.
        const string skillLevelPrefix = "skill level ";
        if (name != null && Sheet != null &&
            name.StartsWith(skillLevelPrefix, System.StringComparison.OrdinalIgnoreCase))
            return ValueBox.OfNumber(SkillTree.ReadLevel(Sheet.Variables, Me,
                name.Substring(skillLevelPrefix.Length)));
        // `my "stim" time left` — seconds left on a buff (38c). The parser builds the variable
        // as `buff stim time left`, so a name that is not the time-left shape falls through.
        if (Game.Buffs.TryReadTimeLeft(name, out string buffName))
        {
            double left = Runtime != null ? Runtime.Buffs.TimeLeft(Me, buffName) : 0;
            return ValueBox.OfNumber(left);
        }
        // `my "reload" cooldown` / `my "stim" cooldown` — seconds left on a shared timer.
        if (Cooldowns.TryReadVariable(name, out string timer))
        {
            double left = Runtime != null && Runtime.Timers != null ? Runtime.Timers.Remaining(Me, timer) : 0;
            return ValueBox.OfNumber(left);
        }
        // `my FireballCooldown` — a known spell's own timer without the quotes (38e). A local of
        // that name wins, and an unknown spell leaves the name an ordinary variable.
        if (name.Length > "Cooldown".Length &&
            name.EndsWith("Cooldown", System.StringComparison.OrdinalIgnoreCase) &&
            !(Sheet != null && Sheet.Variables.HasLocal(Me, name)))
        {
            string spell = name.Substring(0, name.Length - "Cooldown".Length);
            if (Sheet != null && SpellData.IsKnown(Sheet.Variables, spell))
            {
                double left = Runtime != null && Runtime.Timers != null ? Runtime.Timers.Remaining(Me, spell) : 0;
                return ValueBox.OfNumber(left);
            }
        }
        // `my aim x` / `my aim z` / `my aim target` — the target-pick result (38a), read from the
        // most recent pick. `my aim target` is the picked unit's name and empty for a ground pick.
        if (name == "aim x" || name == "aim z" || name == "aim target" || name == "aim")
        {
            TargetingSession session = Runtime != null ? Runtime.AimSessionOf(Me) : null;
            if (session == null || !session.HasPick)
                return ValueBox.OfText("");
            if (name == "aim x")
                return ValueBox.OfNumber(session.PickX);
            if (name == "aim z")
                return ValueBox.OfNumber(session.PickZ);
            if (name == "aim target")
                return ValueBox.OfText(session.PickActor != null && Runtime != null
                    ? Runtime.World.NameOf(session.PickActor)
                    : "");
            return ValueBox.OfNumber(session.PickIsUnit ? 1 : 0);
        }
        // `my state is "chase"` — the sheet's current state name, read live (Flax
        // EventRuntime.cs:79-83 returns CurrentState, "default" when none was set), so a
        // mid-block re-check after a `wait` sees a state another event switched to. A sheet
        // local literally named `state` is shadowed by this read, as in Flax.
        if (string.Equals(name, "state", StringComparison.OrdinalIgnoreCase))
        {
            string state = Sheet != null ? Sheet.CurrentState : "";
            return ValueBox.OfText(string.IsNullOrEmpty(state) ? "default" : state);
        }
        return Sheet.Variables.GetLocal(Me, name);
    }

    public ValueBox ReadGlobal(string name)
    {
        return Sheet.Variables.GetGlobal(name);
    }

    public void Write(VariableValue variable, ValueBox box)
    {
        variable = Normalize(variable);
        if (variable.Owner == "my" || variable.Owner == "me")
            Sheet.Variables.SetLocal(Me, variable.Name, box);
        else if (variable.Owner == "other")
            Sheet.Variables.SetLocal(Other, variable.Name, box);
        else
            // `set Supply Used to 5` and `add 5 to supply` write the same canonical global (13.7b).
            Sheet.Variables.SetGlobal(ResourceManager.CanonicalOrName(variable.Name), box);
    }
}

public partial class EventRuntime
{
    public IEventWorld World;

    /// <summary>
    /// The one variable store every registered sheet shares (shared-store slice; Flax's
    /// `Runtime.Variables`). Globals are project-wide and locals are keyed by actor, so a
    /// sheet writing another actor's `my` variables — an item sheet pushing stats onto its
    /// wearer, say — is visible everywhere. Assigned to each sheet in <see cref="Add"/>;
    /// sheets constructed outside a runtime keep their own store.
    /// </summary>
    public readonly EventVariables Variables = new EventVariables();

    /// <summary>The RTS order queues, rally points and reach helpers (13.7c-1).</summary>
    public readonly OrderManager Orders = new OrderManager();
    public readonly List<SheetInstance> Sheets = new List<SheetInstance>();
    public double Time;
    public double TimeScale = 1.0;
    public string SceneName = "";

    /// <summary>Shared per-actor named timers (Task 38b): `reload` is one of them, so
    /// `reloading` is a countdown and `when reload completes` is its expiry edge.</summary>
    private readonly Cooldowns cooldowns = new Cooldowns();

    /// <summary>The timer table `reload`, `reloading` and `my "reload" cooldown` read.</summary>
    public Cooldowns Timers { get { return cooldowns; } }

    private readonly HashSet<string> warnedActions = new HashSet<string>();
    private readonly HashSet<string> warnedTriggers = new HashSet<string>();
    private readonly HashSet<string> warnedConditions = new HashSet<string>();
    /// <summary>Tag groups `show group`/`hide group` have seeded (Task 32a-1). Members are
    /// retained across a hide because the engine's tag search only finds active actors, so a
    /// hidden panel could never be found again from the world.</summary>
    private readonly Dictionary<string, List<GameObject>> groups = new Dictionary<string, List<GameObject>>();
    /// <summary>One warning per unknown `enemy type` name, so a sheet that names a type nothing
    /// defines says so once instead of every time it appears.</summary>
    private readonly HashSet<string> warnedEnemyTypes = new HashSet<string>();
    private bool sessionStarted;
    private AudioSource currentMusic;
    private float musicVolume = 1f;
    private float soundVolume = 1f;
    private float masterVolume = 1f;
    private bool musicFading;
    private float musicFadeStart, musicFadeTarget, musicFadeDuration, musicFadeElapsed;
    private bool musicDucked;
    private float musicDuckAmount, musicDuckRestoreAt;
    /// <summary>Which verb owns the camera (60d): follow, snap, aim or free, and the offsets they
    /// keep. Created on first use so a scene with no camera verbs pays nothing.</summary>
    private CameraState cameraState;
    public CameraState CameraOwners
    {
        get
        {
            if (cameraState == null)
                cameraState = new CameraState();
            return cameraState;
        }
    }
    private float shakeStrength;
    private double shakeEnd;
    private double shakeDuration;
    private Vector3 shakeOffset;
    private readonly List<string> cursorStack = new List<string>();
    private string sheetCursor = "";
    private bool cursorHidden;
    private readonly HashSet<string> knownCursors = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<GameObject, Inventory> inventories = new Dictionary<GameObject, Inventory>();
    private readonly Dictionary<GameObject, int> heldCells = new Dictionary<GameObject, int>();
    /// <summary>What each wearer has in each equip slot (Part F): actor → slot variable
    /// (`RingSlot`) → worn item name. The recorded slot is checked before the `my &lt;Slot&gt;Slot`
    /// variable a sheet write or a restored save left behind, mirroring Flax.</summary>
    private readonly Dictionary<GameObject, Dictionary<string, WornSlot>> slotItems =
        new Dictionary<GameObject, Dictionary<string, WornSlot>>();

    /// <summary>One worn item: its bag name and the actor carrying its roll (null for a plain
    /// name-only hand-authored item).</summary>
    private sealed class WornSlot
    {
        public string Name = "";
        public GameObject Actor;
    }

    /// <summary>Rolled affixes per item actor + applied-stat records (affix slice).</summary>
    private readonly ItemAffixes affixes = new ItemAffixes();

    /// <summary>What every spawned root came from and whether it was a prefab or a clone — filled
    /// by every `Misty.Object.Instantiate` a sheet asked for, and emptied when that root is
    /// destroyed, so a save never brings a dead clone back (task 40d, Flax `MarkSpawnedRoot`).</summary>
    private readonly SpawnedRoots spawnedRoots = new SpawnedRoots();

    /// <summary>Carried item actors per owner per bag name, in bag order (affix slice; Flax's
    /// side table over the same name→count bag — counts stay the truth, actors ride along).</summary>
    private readonly Dictionary<GameObject, Dictionary<string, List<GameObject>>> bagItems =
        new Dictionary<GameObject, Dictionary<string, List<GameObject>>>();

    /// <summary>Live item icons per bag name, in occurrence order (icon pool): cloned once from
    /// the parked `Icon&lt;ItemName&gt;` template and reparented into the item's top-left cell on
    /// every repaint, hidden when the item leaves the grid.</summary>
    private readonly Dictionary<string, List<GameObject>> liveIcons =
        new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Same pool idea for covered (non-anchor) cells: dimmed clones of the same
    /// templates, so a wide/tall item reads as one picture spanning its footprint instead
    /// of a blank grey hole next to its anchor cell.</summary>
    private readonly Dictionary<string, List<GameObject>> liveCoveredIcons =
        new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Vendor shelves remembered per runtime (Part D): canonical item name → stock
    /// left, -1 for unlimited. Dropped when `VendorData.events` reloads (see `VendorStock`).</summary>
    private readonly Dictionary<string, int> vendorStock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private int vendorStockVersion = -1;
    private readonly Dictionary<string, List<string>> lists = new Dictionary<string, List<string>>(System.StringComparer.OrdinalIgnoreCase);
    private readonly ChoiceManager choices = new ChoiceManager();
    private double lastTickTime;
    private readonly List<PlatformState> platforms = new List<PlatformState>();
    private readonly List<AnimState> animStates = new List<AnimState>();

    private sealed class PlatformState
    {
        public GameObject Subject;
        public string Axis = "x";
        public double Distance;
        public double Duration;
        public string Easing = "linear";
        public Vector3 Start;
        public double Phase;
    }

    private sealed class AnimState
    {
        public GameObject Subject;
        public bool Rotate;
        public string Axis = "y";
        public double Value;
        public double Duration;
        public string Easing = "linear";
        public Vector3 StartPos;
        public double Elapsed;
        public double PrevEased;
    }

    private static int levelCompletedVersion;
    public EventRuntime(IEventWorld world)
    {
        World = world;
    }

    /// <summary>
    /// Wakes a sheet for an event the runtime did not poll: Flax's <c>RaisePush</c>. The order
    /// layer (13.7c) raises its start / complete / path-blocked edges through this, the same way
    /// `play anim` raises `AnimStarts`. Virtual so a headless harness can capture the edges
    /// instead of needing a live scene to deliver them to.
    /// </summary>
    public virtual void RaisePush(object actor, PushSignal signal)
    {
        if (actor == null || signal == null)
            return;
        // A hit on a player is remembered, so its death credits the other player (38a).
        if (signal.Kind == TriggerKind.MessageArrives && IsDamageMessage(signal.Name))
            NoteDamage(actor, signal.Other);
        SheetInstance sheet = SheetForActor(actor as GameObject);
        if (sheet != null && sheet.PushQueue != null)
            sheet.PushQueue.Enqueue(signal);
    }

    /// <summary>
    /// Wakes every live sheet with one signal — Flax's <c>RaisePushAll</c>. `when &lt;building&gt; is
    /// placed` is the first user: a placement is news for the whole scene (a HUD, a counter, a
    /// rival), not only for the clone that has just appeared, and the clone's own sheet is not
    /// even attached until it runs.
    /// </summary>
    public void RaisePushAll(PushSignal signal)
    {
        if (signal == null)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || sheet.PushQueue == null)
                continue;
            sheet.PushQueue.Enqueue(signal);
        }
    }

    public void Add(SheetInstance sheet)
    {
        // One shared variable store for the whole run (Flax Runtime.Variables): every sheet
        // reads the same globals and the same per-actor locals from here on.
        sheet.Variables = Variables;
        sheet.AnchorTime = Time;
        Sheets.Add(sheet);
        sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.Appears });
        sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.SceneStart });
    }

    public void Remove(SheetInstance sheet)
    {
        // A death or despawn ends the actor's buffs and puts every stat they touched back, so a
        // respawned actor does not start with a stim still running (38c). Its skill records go
        // too, without reverting a second time (39b).
        if (sheet != null)
        {
            buffs.Clear(sheet.Actor);
            skillEffects.Forget(sheet.Actor);
            // A destroyed caster must not stay in target-pick mode (38a).
            targeting.Forget(sheet.Actor);
        }
        // A destroyed wearer takes its applied affix records with it (its own variables are
        // gone); a destroyed item actor forgets its roll and hands back any worn stats.
        affixes.ForgetWearer(sheet.Actor);
        if (sheet.Actor != null)
        {
            bagItems.Remove(sheet.Actor);
            slotItems.Remove(sheet.Actor);
            lastAttacker.Remove(sheet.Actor);
            affixes.Forget(sheet.Variables, sheet.Actor);
            // A destroyed root is not part of the run any more, so a save cannot recreate it.
            spawnedRoots.Forget(sheet.Actor);
        }
        Sheets.Remove(sheet);
        // A removed actor must not stay selected or inside a control group, or a group recall
        // would order a body that no longer exists.
        ForgetSelection(sheet?.Actor);
    }

    public void Tick(double time)
    {
        double delta = time - lastTickTime;
        lastTickTime = time;
        Time = time;
        UpdateAudio();
        var snapshot = new List<SheetInstance>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            if (Alive(Sheets[s]))
                snapshot.Add(Sheets[s]);
        }

        for (int s = 0; s < snapshot.Count; s++)
            EnsureBuilt(snapshot[s]);

        for (int s = 0; s < snapshot.Count; s++)
        {
            var fired = snapshot[s].FiredThisTick;
            if (fired == null)
                continue;
            for (int i = 0; i < fired.Length; i++)
                fired[i] = false;
        }

        if (!sessionStarted)
        {
            sessionStarted = true;
            for (int s = 0; s < snapshot.Count; s++)
                snapshot[s].PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.GameStart });
        }

        for (int s = 0; s < snapshot.Count; s++)
            ResumeWaits(snapshot[s]);

        for (int s = 0; s < snapshot.Count; s++)
            TickTyping(snapshot[s]);

        for (int s = 0; s < snapshot.Count; s++)
            TickAir(snapshot[s]);

        // Flight height (27c-4): a body whose sheet wrote `my altitude` is held at that height, and
        // an altitude back at 0 puts it down. Bodies that never wrote one are not touched, so jump and physics
        // keep their own Y. Before the pushes are drained, so a sheet sees the settled height.
        TickAltitude();

        // Fog of war (13.7e): the vision grid is recomputed and its reveal / hide / enter-fog edges
        // raised before the pushes are drained, so a sheet answers `when area becomes revealed` on
        // the frame the vision moved.
        TickFog();

        // Panels (61b): the minimap draws last frame's settled fog and terrain, throttled — the
        // snapshot walks every cell, so it does not run each tick.
        TickMinimap(delta);
        // Floating damage numbers (38a): aged and painted into the authored label pool. Off until
        // a sheet sets `DamageNumbers`, so a scene that never asks pays one dictionary read.
        TickDamageNumbers(delta);
        // Tweens (33) and the self-test deadline (47) run on the same event clock.
        TickTweens(delta);

        // Player slots (13.7g): each `Player1` / `Player2` sheet actor is bound to its slot and
        // `Player<n> Score` is polled, so `when player 2 score changes` answers a direct write too.
        TickPlayers();

        Runner.Tick(this);
        PollChoiceKeys();
        TickCursorArt();
        // The RTS selection reads keys 1-0 (and, in 13.7a part B, the mouse) before the pushes are
        // drained, so a control group recall reaches `when selection changes` this same tick. The
        // minimap's click (61c) runs first, so a click on the panel never reaches them.
        TickMinimapInput();
        // Target-pick mode (38a) reads the same click after the minimap, so a click that resolves
        // an aim is used up before the selection layer can act on it.
        TickAim(delta);
        TickSelection(delta);

        TickCamera(delta);
        // The free camera (60a) moves the scene camera after the follow and the shake, so the rig has
        // the last word while it is armed.
        TickFreeCamera(delta);
        // RTS construction and production advance on the event clock and raise their edges before
        // the pushes are drained, so a sheet answers `when construction completes` / `when Barracks
        // finishes training Marine` on the frame it happened (13.7d). Only managers that exist are
        // ticked, so a scene with no RTS content allocates neither.
        if (constructionManager != null)
            constructionManager.Tick(this);
        if (productionManager != null)
            productionManager.Tick(this, time);
        if (researchManager != null)
            researchManager.Tick(this, time);
        TickPushes(delta);
        TickPlatforms(delta);
        TickAnimations(delta);
        TickAnimPlays(snapshot, delta);
        // Scaled like every other event clock, so `set time scale` pauses a reload too.
        cooldowns.Tick(delta);
        // Buffs (38c) expire on the same scaled clock and raise their ends before the drain, so
        // `when buff "stim" ends` runs on the tick the timer ran out.
        TickBuffs(delta);

        for (int s = 0; s < snapshot.Count; s++)
            DrainPushes(snapshot[s]);

        // After the sheets have moved this tick, so "sprinting while actually moving" is measured
        // from where the bodies ended up.
        TickStamina(delta);
        TickClimbs(delta);
        TickGrabs(delta);
        TickWander(delta);
        // The order layer's arrival half (13.7c-2), after the bodies moved this tick.
        TickOrderWalks(snapshot, delta);

        for (int s = 0; s < snapshot.Count; s++)
            PollTriggers(snapshot[s]);

        // Every body has run this tick, so a self-test case that is still Running is either
        // waiting for its own gate (SKIP next round) or stuck past the deadline (47).
        TickSelfTest();
    }

    private void EnsureBuilt(SheetInstance sheet)
    {
        if (sheet.Program == null)
            return;
        int count = sheet.Program.Events.Count;
        if (sheet.FiredThisTick != null && sheet.FiredThisTick.Length == count)
            return;
        sheet.FiredThisTick = new bool[count];
        sheet.LastFire = new double[count];
        sheet.Watch = new WatchState[count];
        sheet.ReloadSeen = new int[count];
        sheet.CooldownSeen = new int[count];
        sheet.ArrivalContacts = new HashSet<object>[count];
        sheet.Triggers.Clear();
        for (int i = 0; i < count; i++)
        {
            TriggerDescriptor trigger = TriggerClassifier.Classify(sheet.Program.Events[i].Trigger);
            sheet.Triggers.Add(trigger);
            sheet.LastFire[i] = sheet.AnchorTime;
            sheet.Watch[i] = new WatchState();
            sheet.ArrivalContacts[i] = new HashSet<object>();
            WarnUnknownTrigger(sheet.Program.Events[i].Trigger, trigger);
        }
        WireSlotButtons(sheet);
        WireRowButtons(sheet);
        WireButtonTriggers(sheet);
        RegisterSelfTestCases(sheet);
    }

    private static bool Alive(SheetInstance sheet)
    {
        return sheet != null && sheet.Actor != null;
    }

    public void SwapSheetProgram(SheetInstance sheet, ProgramFile program)
    {
        sheet.Program = program;
        int count = program.Events.Count;
        sheet.FiredThisTick = new bool[count];
        sheet.LastFire = new double[count];
        sheet.Watch = new WatchState[count];
        sheet.ReloadSeen = new int[count];
        sheet.CooldownSeen = new int[count];
        sheet.ArrivalContacts = new HashSet<object>[count];
        sheet.Triggers.Clear();
        for (int i = 0; i < count; i++)
        {
            TriggerDescriptor trigger = TriggerClassifier.Classify(program.Events[i].Trigger);
            sheet.Triggers.Add(trigger);
            sheet.LastFire[i] = Time;
            sheet.Watch[i] = new WatchState();
            sheet.ArrivalContacts[i] = new HashSet<object>();
            WarnUnknownTrigger(program.Events[i].Trigger, trigger);
        }
        WireSlotButtons(sheet);
        WireRowButtons(sheet);
        WireButtonTriggers(sheet);
    }

    private void WarnUnknownTrigger(List<Token> trigger, TriggerDescriptor descriptor)
    {
        if (descriptor.Kind != TriggerKind.Unknown)
            return;
        string word = trigger.Count > 0 ? trigger[0].Text : "?";
        if (warnedTriggers.Add(word))
            Debug.Log("EventRuntime: trigger not supported yet: " + word);
    }

    private void ResumeWaits(SheetInstance sheet)
    {
        for (int i = sheet.Waiting.Count - 1; i >= 0; i--)
        {
            PendingRun run = sheet.Waiting[i];
            if (run.ResumeAt > Time)
                continue;
            sheet.Waiting.RemoveAt(i);
            var context = new EventContext
            {
                Me = sheet.Actor,
                Other = null,
                Runtime = this,
                Sheet = sheet,
            };
            RunBody(sheet, run.EventIndex, run.Body, run.LineIndex, run.Gate, run.ConditionGate, context);
        }
    }

    /// <summary>`push … for <n> seconds`: one entry per shoved target, re-applied every tick so a
    /// knockback lasts long enough to see (Flax's <c>OngoingPush</c>). The direction is kept as the
    /// written word and read in the target's frame each tick, so a shove follows the body as it
    /// turns, exactly as Flax's `DirectionOf(target, dir)` does.</summary>
    private class OngoingPush
    {
        public GameObject Target;
        public string Dir;
        public double Strength;
        public double Remaining;
    }

    private readonly List<OngoingPush> pushes = new List<OngoingPush>();

    /// <summary>`push` strength when the word gives none — Flax's 5 cm/s, a nudge rather than a
    /// throw; real sheets pass a number (usually `my knockback`).</summary>
    private const double PushDefaultStrength = 0.05;

    /// <summary>Flax's pace and stamina numbers (<c>Runtime/Sprint.cs</c>): a sprint multiplies
    /// every `move` by `my SprintSpeed` (default 2, never below 1) and is paid for out of
    /// `my Stamina`, drained while the body actually moves and refilled otherwise.</summary>
    private const double SprintDefaultSpeed = 2.0;
    private const double SprintMinSpeed = 1.0;
    private const double SprintDefaultStamina = 100.0;
    private const double SprintDrainPerSecond = 50.0;
    private const double SprintRegenPerSecond = 16.0;
    private const double SprintMovedEpsilon = 0.01;

    /// <summary>How much of the authored pace a crouched actor may use (Flax
    /// <c>Stance.CrouchSpeedFactor</c>).</summary>
    private const double CrouchSpeedFactor = 0.5;

    private void DrainPushes(SheetInstance sheet)
    {
        // A hidden actor's sheet keeps its queued pushes but runs no triggers while inactive
        // (Task 32a-1): they fire on reveal instead of being spent unseen.
        if (sheet.Actor != null && !sheet.Actor.activeInHierarchy)
        {
            foreach (PushSignal held in sheet.PushQueue)
                if (held.Kind == TriggerKind.Equipped || held.Kind == TriggerKind.Unequipped ||
                    held.Kind == TriggerKind.Dropped)
                    Debug.Log("EventManager: equip edge " + held.Kind + " held on sheet \"" + sheet.Source +
                              "\" (actor inactive in hierarchy)");
            return;
        }
        int pending = sheet.PushQueue.Count;
        for (int k = 0; k < pending; k++)
        {
            PushSignal signal = sheet.PushQueue.Dequeue();
            bool equipEdge = signal.Kind == TriggerKind.Equipped || signal.Kind == TriggerKind.Unequipped ||
                             signal.Kind == TriggerKind.Dropped;
            bool fired = false;
            for (int i = 0; i < sheet.Triggers.Count; i++)
            {
                if (sheet.FiredThisTick[i])
                    continue;
                if (Matches(sheet, sheet.Triggers[i], signal))
                {
                    RunEvent(sheet, i, signal);
                    fired = true;
                }
            }
            if (equipEdge)
                Debug.Log("EventManager: equip edge " + signal.Kind + " on sheet \"" + sheet.Source +
                          "\" " + (fired ? "fired" : "matched nothing"));
        }
    }

    /// <summary>
    /// The camera's own tick (60d): a dead subject is forgotten, then the verb that owns the position
    /// places the camera. `camera at` snaps to the actor with its captured offset; `camera follows`
    /// eases <c>1 - exp(-damping * dt)</c> of the gap each tick, scaled by the zoom, so the camera
    /// trails a moving subject and settles into its authored shot when it stops. Free-pan mode owns
    /// the position itself and is placed by its own tick.
    /// </summary>
    private void TickCamera(double delta)
    {
        Camera cam = Camera.main;
        if (cam == null)
            return;
        if (cameraState != null)
        {
            cameraState.ForgetDead(target => target is GameObject go && go == null);
            if (!freeCameraArmed && cameraState.FollowTarget is GameObject follow && follow != null)
            {
                double scale = CameraRig.ScaleFor(CameraRig.ZoomFrom(sheetsControllerVariables));
                Vector3 want = follow.transform.position + new Vector3(
                    (float)cameraState.FollowOffset.X,
                    (float)(cameraState.FollowOffset.Y * scale),
                    (float)(cameraState.FollowOffset.Z * scale));
                double alpha = CameraFollow.Alpha(
                    CameraFollow.DampingFrom(sheetsControllerVariables), delta);
                if (alpha >= 1.0)
                    cam.transform.position = want;
                else if (alpha > 0.0)
                    cam.transform.position += (want - cam.transform.position) * (float)alpha;
            }
            else if (!freeCameraArmed && cameraState.AtTarget is GameObject at && at != null)
            {
                cam.transform.position = at.transform.position + new Vector3(
                    (float)cameraState.AtOffset.X, (float)cameraState.AtOffset.Y, (float)cameraState.AtOffset.Z);
            }
        }
        if (Time < shakeEnd)
        {
            float f = (float)((shakeEnd - Time) / shakeDuration);
            Vector3 o = new Vector3((float)(Rng.NextDouble() * 2 - 1), (float)(Rng.NextDouble() * 2 - 1), 0f) * shakeStrength * f;
            cam.transform.position += o - shakeOffset;
            shakeOffset = o;
        }
        else if (shakeOffset.x != 0f || shakeOffset.y != 0f || shakeOffset.z != 0f)
        {
            cam.transform.position -= shakeOffset;
            shakeOffset = Vector3.zero;
        }
    }

    /// <summary>
    /// True when the acting sheet set the `Move Relative To Camera` flag — `set my MoveRelative to 1`
    /// (or the full name). It turns `move forward/back/left/right` into a view-relative walk (60d).
    /// </summary>
    private static bool MoveRelative(EventContext context, GameObject actor)
    {
        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        if (variables == null || actor == null)
            return false;
        return ClickSelect.IsSelectableFlag(variables, actor, CameraRelative.FlagName) ||
               ClickSelect.IsSelectableFlag(variables, actor, "Move Relative To Camera");
    }

    private void TickAnimations(double delta)
    {
        for (int i = animStates.Count - 1; i >= 0; i--)
        {
            AnimState a = animStates[i];
            if (a.Subject == null || a.Duration <= 0)
            {
                animStates.RemoveAt(i);
                continue;
            }
            a.Elapsed += delta;
            double t = a.Elapsed / a.Duration;
            if (t > 1.0)
                t = 1.0;
            double eased = Ease(t, a.Easing);
            if (a.Rotate)
            {
                float step = (float)(a.Value * (eased - a.PrevEased));
                if (a.Axis == "x")
                    a.Subject.transform.Rotate(step, 0f, 0f);
                else if (a.Axis == "z")
                    a.Subject.transform.Rotate(0f, 0f, step);
                else
                    a.Subject.transform.Rotate(0f, step, 0f);
                a.PrevEased = eased;
            }
            else
            {
                Vector3 pos = a.StartPos;
                float d = (float)(a.Value * eased);
                if (a.Axis == "x")
                    pos.x += d;
                else if (a.Axis == "z")
                    pos.z += d;
                else
                    pos.y += d;
                a.Subject.transform.position = pos;
            }
            if (t >= 1.0)
                animStates.RemoveAt(i);
        }
    }

    /// <summary>Advance every sheet's running `play anim` / `loop anim` clips and drop the ones
    /// that ended a grace period ago, so `when anim "&lt;name&gt;" ends` / `reaches` / `hits` can
    /// be polled against the latest play (Flax's per-actor anim poll).</summary>
    private void TickAnimPlays(List<SheetInstance> snapshot, double delta)
    {
        for (int s = 0; s < snapshot.Count; s++)
        {
            SheetInstance sheet = snapshot[s];
            if (sheet == null || sheet.AnimPlays == null)
                continue;
            for (int i = sheet.AnimPlays.Count - 1; i >= 0; i--)
            {
                AnimPlayState play = sheet.AnimPlays[i];
                play.Elapsed += delta;
                if (play.Length > 0 && !play.EndFired && play.Elapsed >= play.Length)
                    play.EndFired = true;
                // Keep the play around for a grace period past its end so the `ends` / `reaches
                // 100%` poll can fire, then drop it. A play with no known length is dropped after a
                // short while so it cannot accumulate.
                if (play.Length > 0 && play.Elapsed > play.Length + 0.5)
                    sheet.AnimPlays.RemoveAt(i);
                else if (play.Length <= 0 && play.Elapsed > 2.0)
                    sheet.AnimPlays.RemoveAt(i);
            }
        }
    }

    /// <summary>`when anim "&lt;name&gt;" ends` — true once the latest play of that clip has run to
    /// its length, then answered once for that trigger. The length comes from the sheet's
    /// `length &lt;s&gt;` qualifier, since Misty's Animator cannot report it.</summary>
    private bool PollAnimEnd(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null)
            return false;
        if (play.Length <= 0)
        {
            if (warnedActions.Add("anim-length:" + trigger.RequireName))
                Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" ends needs a length — write `play anim \"" + trigger.RequireName + "\" length <s>`");
            return false;
        }
        if (!play.EndFired || play.EndTriggers.Contains(index))
            return false;
        play.EndTriggers.Add(index);
        return true;
    }

    /// <summary>`when anim "&lt;name&gt;" reaches &lt;n&gt;%` — true when the latest play has
    /// crossed that normalised time, then answered once for that trigger.</summary>
    private bool PollAnimReaches(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null)
            return false;
        if (play.Length <= 0)
        {
            if (warnedActions.Add("anim-length:" + trigger.RequireName))
                Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" reaches needs a length — write `play anim \"" + trigger.RequireName + "\" length <s>`");
            return false;
        }
        if (play.ReachedTriggers.Contains(index))
            return false;
        double percent = play.Elapsed / play.Length * 100.0;
        if (percent < trigger.Threshold)
            return false;
        play.ReachedTriggers.Add(index);
        return true;
    }

    /// <summary>
    /// `when anim "&lt;name&gt;" hits "&lt;marker&gt;"` — Misty's Animator exposes no Animation
    /// Events, so the moment comes from the play itself: `play anim "Attack" length 1 hits
    /// "impact" at 60%` writes the marker's time as a percentage of the clip, and this poll fires
    /// when the latest play of that clip passes it. Once per play, like `ends` / `reaches`. A play
    /// that wrote no marker (or no length) warns once instead of guessing.
    /// </summary>
    private bool PollAnimHits(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null)
            return false;
        if (!MarkerReached(play.Marker, trigger.Marker, play.MarkerPercent, play.Length, play.Elapsed))
        {
            if (play.Length <= 0 || play.MarkerPercent < 0)
                WarnAnimMarker(trigger);
            return false;
        }
        if (play.HitTriggers.Contains(index))
            return false;
        play.HitTriggers.Add(index);
        return true;
    }

    private void WarnAnimMarker(TriggerDescriptor trigger)
    {
        if (warnedActions.Add("anim-hits:" + trigger.RequireName + ":" + trigger.Marker))
            Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" hits \"" + trigger.Marker +
                      "\" needs the marker's time — write `play anim \"" + trigger.RequireName +
                      "\" length <s> hits \"" + trigger.Marker + "\" at <n>%`");
    }

    /// <summary>
    /// The `hits` rule, kept public so the harness can test the timing without an Animator: the
    /// play knows its length and the marker's percentage, and the marker must be the one the
    /// trigger names.
    /// </summary>
    public static bool MarkerReached(string playMarker, string wantedMarker, double markerPercent,
        double length, double elapsed)
    {
        if (length <= 0 || markerPercent < 0)
            return false;
        if (!string.Equals(playMarker, wantedMarker, System.StringComparison.OrdinalIgnoreCase))
            return false;
        return elapsed / length * 100.0 >= markerPercent;
    }

    /// <summary>The latest running play of the named clip on this sheet, or null.</summary>
    private static AnimPlayState FindPlay(SheetInstance sheet, string name)
    {
        if (sheet == null || sheet.AnimPlays == null)
            return null;
        for (int i = 0; i < sheet.AnimPlays.Count; i++)
        {
            if (string.Equals(sheet.AnimPlays[i].Name, name, System.StringComparison.OrdinalIgnoreCase))
                return sheet.AnimPlays[i];
        }
        return null;
    }

    private void TickPlatforms(double delta)
    {
        for (int i = platforms.Count - 1; i >= 0; i--)
        {
            PlatformState p = platforms[i];
            if (p.Subject == null || p.Duration <= 0)
            {
                platforms.RemoveAt(i);
                continue;
            }
            p.Phase += delta / p.Duration;
            if (p.Phase >= 2.0)
                p.Phase %= 2.0;
            int leg = (int)p.Phase;
            double frac = p.Phase - leg;
            double eased = Ease(frac, p.Easing);
            double offset = (leg % 2 == 0) ? eased : 1.0 - eased;
            Vector3 pos = p.Start;
            float d = (float)(p.Distance * offset);
            if (p.Axis == "x")
                pos.x += d;
            else if (p.Axis == "y")
                pos.y += d;
            else
                pos.z += d;
            p.Subject.transform.position = pos;
        }
    }

    private static double Ease(double t, string mode)
    {
        if (t < 0)
            t = 0;
        if (t > 1)
            t = 1;
        switch (mode)
        {
            case "ease in":
                return t * t;
            case "ease out":
                return 1.0 - (1.0 - t) * (1.0 - t);
            case "ease in out":
                return t < 0.5 ? 2.0 * t * t : 1.0 - 2.0 * (1.0 - t) * (1.0 - t);
            default:
                return t;
        }
    }

    private static bool TryParseColor(string text, out Color color)
    {
        color = new Color(1f, 1f, 1f, 1f);
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string[] parts = text.Trim().Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || parts.Length > 4)
            return false;
        float r, g, b, a = 1f;
        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out r))
            return false;
        if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out g))
            return false;
        if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out b))
            return false;
        if (parts.Length == 4 && !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out a))
            return false;
        color = new Color(r, g, b, a);
        return true;
    }

    private static void SetTextOnLabel(GameObject go, string text, bool reveal)
    {
        Text label = go.GetComponent<Text>();
        if (label == null)
            label = go.GetComponentInChildren<Text>();
        if (label == null)
            return;
        if (reveal)
        {
            if (!go.activeSelf)
                go.SetActive(true);
            label.enabled = true;
        }
        label.text = text ?? "";
    }

    private static GameObject FindGameText(EventContext context)
    {
        GameObject go = GameObject.Find("GameText");
        if (go != null && go.GetComponent<Text>() != null)
            return go;
        if (context.Me != null && context.Me.GetComponent<Text>() != null)
            return context.Me;
        return null;
    }

    private static Vector3 DirVector(string dir)
    {
        switch (dir)
        {
            case "back": return new Vector3(0, 0, -1);
            case "left": return new Vector3(-1, 0, 0);
            case "right": return new Vector3(1, 0, 0);
            default: return new Vector3(0, 0, 1);
        }
    }

    private static double ApplyOp(char op, double left, double right)
    {
        switch (op)
        {
            case '+': return left + right;
            case '-': return left - right;
            case '*': return left * right;
            case '/': return right == 0 ? 0 : left / right;
            default: return left;
        }
    }
}
