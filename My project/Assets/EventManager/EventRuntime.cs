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
                Cursor.lockState = CursorLockMode.Locked;
                cursorHidden = false;
                Cursor.visible = true;
                SyncCursorGlobal();
                break;
            case CursorOp.Unlock:
                Cursor.lockState = CursorLockMode.None;
                break;
            case CursorOp.Toggle:
                Cursor.lockState = Cursor.lockState == CursorLockMode.None
                    ? CursorLockMode.Locked
                    : CursorLockMode.None;
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    cursorHidden = false;
                    Cursor.visible = true;
                }
                SyncCursorGlobal();
                break;
        }
    }

    private void SyncCursorGlobal()
    {
        string resolved = cursorStack.Count > 0
            ? cursorStack[cursorStack.Count - 1]
            : string.IsNullOrEmpty(sheetCursor) ? "default" : sheetCursor;
        if (cursorHidden)
            resolved = "hidden";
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

    private void WarnOnce(string key, string message)
    {
        if (warnedActions.Add(key))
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

    private void ClearDialogue(EventContext context)
    {
        CutVoice(context.Me);
        ChoiceSet set = choices.Take(context.Me);
        if (set != null)
        {
            for (int i = 0; i < set.Options.Count; i++)
            {
                GameObject go = World.FindActor(set.Options[i].Button) as GameObject;
                if (go != null)
                    go.SetActive(false);
            }
        }
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor != context.Me)
                continue;
            sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.DialogueEnds, Other = context.Me });
        }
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
            foreach (object found in World.ActorsWithTag(tag))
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

    private void TickCursorArt()
    {
        string active = "";
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Variables == null)
                continue;
            active = sheet.Variables.GetGlobal(Game.EventRuntime.CursorGlobal).AsText();
            break;
        }
        if (cursorHidden)
            active = "hidden";
        Vector3 mouse = Input.mousePosition;
        foreach (string name in knownCursors)
        {
            if (string.IsNullOrEmpty(name) || name == "hidden")
                continue;
            GameObject go = GameObject.Find("Cursor_" + name);
            if (go == null)
                continue;
            bool match = !cursorHidden && string.Equals(name, active, System.StringComparison.OrdinalIgnoreCase);
            go.transform.position = match ? new Vector3(mouse.x, mouse.y, 0f) : new Vector3(-9999f, -9999f, 0f);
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
