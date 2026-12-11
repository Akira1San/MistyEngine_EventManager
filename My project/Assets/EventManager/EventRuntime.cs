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

    /// <summary>Records what a freshly spawned root came from (task 40d).</summary>
    public void MarkSpawnedRoot(GameObject actor, string source, string kind)
    {
        spawnedRoots.Mark(actor, source, kind);
    }

    /// <summary>Records a spawned root from a save, keeping the kind when it is already known.</summary>
    public void MarkSpawned(GameObject actor, string source, string kind = "")
    {
        if (actor != null)
            spawnedRoots.Mark(actor, source, kind);
    }

    /// <summary>Drops a destroyed root, so it is neither saved again nor patched later.</summary>
    public void ForgetSpawned(GameObject actor)
    {
        spawnedRoots.Forget(actor);
    }

    /// <summary>The template a spawned root came from, or "" when the run did not spawn it.</summary>
    public string SpawnedFrom(GameObject actor)
    {
        return spawnedRoots.SourceOf(actor);
    }

    /// <summary>`prefab` or `clone` for a spawned root, or "" for a scene actor.</summary>
    public string SpawnKindOf(GameObject actor)
    {
        return spawnedRoots.KindOf(actor);
    }

    /// <summary>Every root this run spawned and still has, for a save (task 40d). A root the
    /// engine reports as gone is dropped here, so a missed destroy call cannot resurrect it.</summary>
    public List<GameObject> SpawnedRoots()
    {
        spawnedRoots.Prune(actor => actor != null);
        var roots = new List<GameObject>();
        foreach (object actor in spawnedRoots.Roots())
        {
            GameObject body = actor as GameObject;
            if (body != null)
                roots.Add(body);
        }
        return roots;
    }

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

    private struct HeardSound
    {
        public int Id;
        public string Name;
        public Vector3 Position;
        public float Time;
    }

    private static readonly List<HeardSound> heardSounds = new List<HeardSound>();
    private static readonly Dictionary<SheetInstance, int> lastHeardBySheet = new Dictionary<SheetInstance, int>();
    private static int nextSoundId = 1;
    private const float HeardWindow = 1.0f;

    public static void RecordSound(string name, Vector3 position)
    {
        if (string.IsNullOrEmpty(name))
            return;
        heardSounds.Add(new HeardSound { Id = nextSoundId++, Name = name, Position = position, Time = Misty.Time.time });
        float cutoff = Misty.Time.time - 2.0f;
        for (int i = heardSounds.Count - 1; i >= 0; i--)
            if (heardSounds[i].Time < cutoff)
                heardSounds.RemoveAt(i);
    }

    public static bool Heard(string name, Vector3 listener, float dist)
    {
        if (string.IsNullOrEmpty(name))
            return false;
        float cutoff = Misty.Time.time - HeardWindow;
        for (int i = 0; i < heardSounds.Count; i++)
        {
            HeardSound h = heardSounds[i];
            if (h.Time < cutoff)
                continue;
            if (!string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if ((h.Position - listener).magnitude <= dist)
                return true;
        }
        return false;
    }

    public static bool HeardNew(SheetInstance sheet, string name, Vector3 listener, float dist)
    {
        if (sheet == null || string.IsNullOrEmpty(name))
            return false;
        int last = lastHeardBySheet.TryGetValue(sheet, out int seen) ? seen : 0;
        float cutoff = Misty.Time.time - HeardWindow;
        int best = last;
        bool found = false;
        for (int i = 0; i < heardSounds.Count; i++)
        {
            HeardSound h = heardSounds[i];
            if (h.Id <= last || h.Time < cutoff)
                continue;
            if (!string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if ((h.Position - listener).magnitude > dist)
                continue;
            if (h.Id > best)
            {
                best = h.Id;
                found = true;
            }
        }
        if (found)
            lastHeardBySheet[sheet] = best;
        return found;
    }

    private static readonly Dictionary<string, string> keyBindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static bool capturing;
    private static string captureTarget = "";
    private static int bindingsVersion;
    private static int levelCompletedVersion;

    private sealed class PlayerState
    {
        public int Id;
        public bool Joined;
        public bool Dead;
        public int Score;
        public int JoinVersion;
        public int DeathVersion;
        public int KillVersion;
        public GameObject Actor;
    }

    private static readonly Dictionary<int, PlayerState> players = new Dictionary<int, PlayerState>();
    /// <summary>Flax's per-player poll state, so a score change is an edge (13.7g).</summary>
    private static readonly Dictionary<int, PlayerWatch> playerWatches = new Dictionary<int, PlayerWatch>();
    private static int allPlayersDeadVersion;

    /// <summary>
    /// Who last hit each actor (38a): a `"damage"` (or `"hurt"`) message records its sender, so a
    /// player death can be credited to the other player. A projectile carries `my shooter`, which
    /// names the real attacker instead of the bullet clone.
    /// </summary>
    private static readonly Dictionary<object, object> lastAttacker = new Dictionary<object, object>();

    private static PlayerState Player(int id)
    {
        PlayerState ps;
        if (!players.TryGetValue(id, out ps))
        {
            ps = new PlayerState { Id = id };
            players[id] = ps;
        }
        return ps;
    }

    /// <summary>Read by `all players dead` (62c) as well as by the two places that raise the edge,
    /// so the condition and the trigger answer from one rule: a slot counts only after it joined,
    /// and no slot joined is not "all dead".</summary>
    internal static bool AllJoinedPlayersDead()
    {
        bool any = false;
        foreach (var ps in players.Values)
        {
            if (!ps.Joined)
                continue;
            any = true;
            if (!ps.Dead)
                return false;
        }
        return any;
    }

    /// <summary>
    /// True when a `set`/`add` names the acting unit's own health-family stat, which has to go
    /// through <see cref="HealthManager"/> instead of a plain write (Task 18 Part G). `my Health`
    /// and the bare `Health` both mean the unit's own, as the registry documents; `other's Health`
    /// stays a plain write on the other actor.
    /// </summary>
    private static bool IsOwnHealthWrite(VariableValue variable)
    {
        variable = EventContext.Normalize(variable);
        if (variable == null || string.IsNullOrEmpty(variable.Name))
            return false;
        if (!string.IsNullOrEmpty(variable.Owner) && variable.Owner != "my" && variable.Owner != "me")
            return false;
        return HealthManager.IsStat(variable.Name);
    }

    public static GameObject PlayerActor(int id)
    {
        PlayerState ps;
        return players.TryGetValue(id, out ps) ? ps.Actor : null;
    }

    /// <summary>
    /// Gives each player slot its body (13.7g): the live sheet whose actor is named
    /// <c>Player&lt;n&gt;</c> is that player, which is Flax's <c>FindPlayer</c> rule. Without this
    /// `player 2 is near me`, `send message … to player 2` and `spawn Gib at player 2` had no actor
    /// to resolve and quietly fell back to a broadcast. A slot whose actor left the scene is
    /// cleared, so a dead player stops answering.
    /// </summary>
    private void BindPlayerActors()
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            string name = World.NameOf(sheet.Actor);
            for (int number = 1; number <= Players.MaxPlayers; number++)
            {
                if (string.Equals(name, Players.ActorName(number), StringComparison.OrdinalIgnoreCase))
                    Player(number).Actor = sheet.Actor;
            }
        }
        for (int number = 1; number <= Players.MaxPlayers; number++)
        {
            PlayerState ps = Player(number);
            if (ps.Actor != null && !Alive(SheetForActor(ps.Actor)))
                ps.Actor = null;
        }
    }

    /// <summary>
    /// One tick of the player slots (Flax's <c>TickPlayers</c>): bind the bodies, then read
    /// <c>Player&lt;n&gt; Score</c> and hand a moved counter to the runtime's own score, which is
    /// what the polled <c>when player &lt;n&gt; score changes</c> compares against. A sheet that
    /// writes the global directly therefore raises the edge, not only the kills action.
    /// </summary>
    private void TickPlayers()
    {
        // A player who died since the last tick is credited to the last actor that hit them
        // (38a), before BindPlayerActors clears the slot's body.
        for (int number = 1; number <= Players.MaxPlayers; number++)
        {
            PlayerState ps = Player(number);
            if (ps.Actor == null || ps.Dead)
                continue;
            PlayerWatch watch;
            if (!playerWatches.TryGetValue(number, out watch) || !watch.Initialized || !watch.Alive)
                continue;
            if (Alive(SheetForActor(ps.Actor)))
                continue;
            ps.Dead = true;
            ps.DeathVersion++;
            CreditKillFor(number);
            if (AllJoinedPlayersDead())
                allPlayersDeadVersion++;
        }

        BindPlayerActors();
        EventVariables controller = sheetsControllerVariables;
        for (int number = 1; number <= Players.MaxPlayers; number++)
        {
            PlayerState ps = Player(number);
            if (!playerWatches.TryGetValue(number, out PlayerWatch watch))
            {
                watch = new PlayerWatch();
                playerWatches[number] = watch;
            }
            double score = Players.Read(controller, number, "Score");
            bool first = !watch.ScoreKnown;
            bool changed = Players.ScoreChanged(watch, score);
            if (first || changed)
                ps.Score = (int)score;
            watch.Alive = ps.Actor != null && !ps.Dead;
            watch.Initialized = true;
        }
    }

    /// <summary>The player slot an actor stands for (`Player1` / `player 1`), or 0.</summary>
    internal int PlayerNumberOf(object actor)
    {
        GameObject go = actor as GameObject;
        if (go == null)
            return 0;
        return Players.TryReadNumber(go.name, out int number) ? number : 0;
    }

    /// <summary>How many kills a player slot has been credited — the version
    /// `when player &lt;n&gt; kills player &lt;m&gt;` polls.</summary>
    public int PlayerKillVersion(int id)
    {
        return Player(id).KillVersion;
    }

    /// <summary>Who last hit this actor, or null. Read-only, for tests.</summary>
    public object AttackerOf(object victim)
    {
        if (victim == null)
            return null;
        object attacker;
        return lastAttacker.TryGetValue(victim, out attacker) ? attacker : null;
    }

    /// <summary>
    /// Turns the sender of a damage message into the actor to credit: a projectile carries
    /// `my shooter` (stamped by `spawn`), so a bullet from Player1 credits Player1 instead of the
    /// bullet clone. Anything else is its own attacker.
    /// </summary>
    internal object ResolveAttacker(object sender)
    {
        if (sender == null)
            return null;
        if (Variables.HasLocal(sender, "shooter"))
        {
            string name = Variables.GetLocal(sender, "shooter").AsText();
            if (name.Length > 0)
            {
                GameObject shooter = World.FindActor(name) as GameObject;
                if (shooter != null)
                    return shooter;
            }
        }
        return sender;
    }

    /// <summary>Remembers who hit what, so a player death can be credited to the other player.</summary>
    internal void NoteDamage(object target, object sender)
    {
        if (target == null || sender == null)
            return;
        lastAttacker[target] = ResolveAttacker(sender);
    }

    internal static bool IsDamageMessage(string message)
    {
        return string.Equals(message, "damage", System.StringComparison.OrdinalIgnoreCase) ||
               string.Equals(message, "hurt", System.StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Credits one kill to a player slot: one to `Player&lt;n&gt; Kills`, one to its score and one
    /// to the version `when player &lt;n&gt; kills player &lt;m&gt;` polls. Returns the new kill count.
    /// </summary>
    internal int CreditKill(int killerId)
    {
        PlayerState killer = Player(killerId);
        killer.KillVersion++;
        killer.Score++;
        Players.Write(Variables, killerId, "Score", killer.Score);
        int kills = (int)Players.Read(Variables, killerId, "Kills") + 1;
        Players.Write(Variables, killerId, "Kills", kills);
        return kills;
    }

    /// <summary>Credits the slot's death to whoever hit it last, unless it hit itself or nothing
    /// was recorded.</summary>
    private void CreditKillFor(int victimId)
    {
        object victim = Player(victimId).Actor;
        if (victim == null)
            return;
        object attacker;
        if (!lastAttacker.TryGetValue(victim, out attacker))
            return;
        lastAttacker.Remove(victim);
        int killer = PlayerNumberOf(attacker);
        if (killer == 0 || killer == victimId)
            return;
        CreditKill(killer);
    }

    public static bool PlayerNear(int id, Vector3 listener, float dist)
    {
        GameObject actor = PlayerActor(id);
        return actor != null && (actor.transform.position - listener).magnitude <= dist;
    }

    public static bool Capturing { get { return capturing; } }
    public static int BindingsVersion { get { return bindingsVersion; } }
    public static string BindingFor(string target) { return keyBindings.TryGetValue(target ?? "", out string k) ? k : ""; }

    public static bool PlayerActionDown(int player, string action)
    {
        KeyCode code;
        if (KeyNames.TryNormalize(BindingFor("player " + player + " " + action), out code))
            return Input.GetKeyDown(code);
        return false;
    }

    public static bool PlayerActionHeld(int player, string action)
    {
        KeyCode code;
        if (KeyNames.TryNormalize(BindingFor("player " + player + " " + action), out code))
            return Input.GetKey(code);
        return false;
    }

    private static string NormalizeBinding(string s)
    {
        return (s ?? "").Trim().ToLowerInvariant();
    }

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

    private void WireSlotButtons(SheetInstance sheet)
    {
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            TriggerDescriptor trigger = sheet.Triggers[i];
            if (trigger.Kind != TriggerKind.GridSlotClicked)
                continue;
            // Slot 0 is the wildcard (`when any slot ...`): wire every authored cell.
            int firstSlot = trigger.Slot == 0 ? 1 : trigger.Slot;
            int lastSlot = trigger.Slot == 0 ? MaxCells : trigger.Slot;
            for (int wanted = firstSlot; wanted <= lastSlot; wanted++)
            {
            GameObject go = FindSlotActor(trigger.Grid, wanted);
            Button button = go != null ? go.GetComponent<Button>() : null;
            if (button == null && go != null)
                button = go.GetComponentInChildren<Button>();
            if (button == null)
                continue;
            int slot = wanted;
            string grid = trigger.Grid;
            bool twoD = string.Equals(grid, InventoryBlockName(sheet.Variables), StringComparison.OrdinalIgnoreCase);
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(delegate
            {
                // An empty slot answers no click (Flax's CellClickMatches), so the body can trust
                // `my ClickedSlot` to be a real item — with one exception: on the authored 2-D
                // block a BLANK cell answers while an item is held, because the blank cell is
                // where a click-then-click move lands (Flax's CellsAuthored rule, Part C). The
                // flat list keeps the strict rule. `my ClickedSlot` then reads empty.
                Inventory bag = InventoryOf(sheet.Actor);
                if (bag == null)
                    return;
                if (twoD)
                {
                    bool holding = heldCells.TryGetValue(sheet.Actor, out int heldSlot) && heldSlot > 0;
                    if (bag.GridModel == null || (bag.GridModel.ItemAt(slot - 1) == null && !holding))
                        return;
                }
                else if (string.IsNullOrEmpty(bag.SlotText(slot)))
                    return;
                sheet.PushQueue.Enqueue(new PushSignal
                {
                    Kind = TriggerKind.GridSlotClicked,
                    Grid = grid,
                    Slot = slot,
                });
            });
            }
        }
    }

    /// <summary>
    /// Wire the authored list rows named by `when row &lt;n&gt; of list &lt;thing&gt; is clicked`
    /// (Task 32c-3). A row answers only when the runtime list actually holds that row, so a blank
    /// tail left by `clear list` never fires. The row actor needs an authored Button (or a child
    /// Button), the same way a grid slot does.
    /// </summary>
    private void WireRowButtons(SheetInstance sheet)
    {
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            TriggerDescriptor trigger = sheet.Triggers[i];
            if (trigger.Kind != TriggerKind.RowClicked)
                continue;
            GameObject go = FindRowActor(trigger.List, trigger.Row);
            Button button = go != null ? go.GetComponent<Button>() : null;
            if (button == null && go != null)
                button = go.GetComponentInChildren<Button>();
            if (button == null)
                continue;
            int row = trigger.Row;
            string list = trigger.List;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(delegate
            {
                // A blank row answers no click (Flax's CellClickMatches), so the body can trust
                // `my ClickedRow` to be a real row.
                List<string> rows = ListOf(list);
                if (row < 1 || row > rows.Count || string.IsNullOrEmpty(rows[row - 1]))
                    return;
                sheet.PushQueue.Enqueue(new PushSignal
                {
                    Kind = TriggerKind.RowClicked,
                    List = list,
                    Row = row,
                });
            });
        }
    }

    /// <summary>
    /// Wire the UI buttons named by `when &lt;thing&gt; is clicked/pressed/released`
    /// (Task 32c-2). Misty exposes only `Button.onClick` — no pressed state — so one completed
    /// click raises ButtonPressed, then Clicked, then ButtonReleased into every sheet's push
    /// queue and `Matches` filters by name, the way Flax broadcasts a click. A disabled button
    /// never fires onClick, so it stays silent. An actor with no Button keeps the 3D raycast
    /// path in `PollTriggers`. The click is broadcast rather than queued only on this sheet, so
    /// rewiring the same button from another sheet (RemoveAllListeners) still reaches everyone.
    /// </summary>
    private void WireButtonTriggers(SheetInstance sheet)
    {
        var wired = new HashSet<Button>();
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            TriggerDescriptor trigger = sheet.Triggers[i];
            if (trigger.Kind != TriggerKind.Clicked &&
                trigger.Kind != TriggerKind.ButtonPressed &&
                trigger.Kind != TriggerKind.ButtonReleased)
                continue;
            bool mine = string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
            GameObject go = mine ? sheet.Actor : World.FindActor(trigger.RequireName) as GameObject;
            Button button = go != null ? go.GetComponent<Button>() : null;
            if (button == null && go != null)
                button = go.GetComponentInChildren<Button>();
            if (button == null || !wired.Add(button))
                continue;
            string buttonName = go.name;
            GameObject captured = go;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(delegate { BroadcastButtonClick(buttonName, captured, button); });
        }
    }

    /// <summary>Raises one completed UI click (Task 32c-2) on every sheet: pressed, then
    /// clicked, then released. `Matches` decides whose trigger it is; `other` in a matched
    /// body is the button's actor.</summary>
    private void BroadcastButtonClick(string name, GameObject actor, Button button)
    {
        // The down state the pressed/released conditions read (62c): one frame per click.
        UiPresses.MarkDown(button, Misty.Time.frameCount);
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance target = Sheets[s];
            if (!Alive(target) || target.PushQueue == null)
                continue;
            target.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.ButtonPressed, Name = name, Other = actor });
            target.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.Clicked, Name = name, Other = actor });
            target.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.ButtonReleased, Name = name, Other = actor });
        }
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

    /// <summary>
    /// One tick of a push, in the target's own frame (Flax `FlaxActions.Movement.ApplyPush`): a
    /// dynamic body takes an impulse, anything else is stepped along by speed × dt so a `for`
    /// duration keeps moving it.
    /// </summary>
    private static void ApplyPush(GameObject target, string direction, double strength, double deltaTime)
    {
        if (target == null)
            return;
        Vector3 dir = PushDirection(target, direction);
        if (dir.sqrMagnitude < 1e-8f)
            return;
        Rigidbody body = target.GetComponent<Rigidbody>();
        if (body != null)
            body.AddForce(dir * (float)strength, ForceMode.Impulse);
        else
            target.transform.position += dir * (float)(strength * deltaTime);
    }

    /// <summary>An authored direction read against the target's own facing — `push other back`
    /// shoves the victim behind itself, not away from the pusher.</summary>
    private static Vector3 PushDirection(GameObject target, string direction)
    {
        Transform t = target.transform;
        switch (string.IsNullOrEmpty(direction) ? "" : direction.ToLowerInvariant())
        {
            case "forward":
                return t.forward;
            case "back":
            case "backward":
                return -t.forward;
            case "left":
                return -t.right;
            case "right":
                return t.right;
            case "up":
                return Vector3.up;
            case "down":
                return Vector3.down;
            default:
                return Vector3.zero;
        }
    }

    private void TickPushes(double delta)
    {
        if (pushes.Count == 0)
            return;
        for (int i = pushes.Count - 1; i >= 0; i--)
        {
            OngoingPush push = pushes[i];
            if (push.Target == null)
            {
                pushes.RemoveAt(i);
                continue;
            }
            ApplyPush(push.Target, push.Dir, push.Strength, delta);
            push.Remaining -= delta;
            if (push.Remaining <= 0.0)
                pushes.RemoveAt(i);
        }
    }

    /// <summary>Writes one of the mirrored state variables (`my Stance`, `my Sprinting`) onto the
    /// acting actor — the spellings Flax sheets read, so a ported gate keeps working.</summary>
    private static void WriteMirror(EventContext context, string name, ValueBox value)
    {
        if (context == null || context.Me == null || context.Sheet == null || context.Sheet.Variables == null)
            return;
        context.Sheet.Variables.SetLocal(context.Me, name, value);
    }

    /// <summary>`crouch` / `stand` / `toggle crouch`: the sheet's posture, mirrored into `my Stance`
    /// as Flax does. There is no CharacterController to shorten in this engine, so the capsule half
    /// of Flax's stance is the one part that cannot come across — the speed halving and the mirror
    /// do.</summary>
    private static void SetCrouch(EventContext context, bool crouched)
    {
        if (context.Sheet == null || context.Sheet.Crouched == crouched)
            return;
        context.Sheet.Crouched = crouched;
        WriteMirror(context, StanceVariable, ValueBox.OfText(crouched ? "crouch" : "stand"));
    }

    /// <summary>`sprint` / `walk` / `toggle sprint` (Flax <c>SetPace</c>): a pace, not a move — every
    /// `move` the sheet writes simply runs faster. `sprint` is refused while `my Stamina` is empty,
    /// and using any pace word is what lets the runtime manage the pool from then on.</summary>
    private static void SetPace(EventContext context, bool sprint)
    {
        if (context.Sheet == null)
            return;
        context.Sheet.UsesPace = true;
        if (sprint && StaminaOf(context, out double stamina) && stamina <= 0.0)
            return;
        if (context.Sheet.Sprinting == sprint)
            return;
        context.Sheet.Sprinting = sprint;
        WriteMirror(context, SprintingVariable, ValueBox.OfNumber(sprint ? 1 : 0));
    }

    /// <summary>The actor's `my Stamina`, when it declared one. False means "no pool" — a sheet
    /// with no stamina variable sprints for free.</summary>
    private static bool StaminaOf(EventContext context, out double stamina)
    {
        stamina = 0.0;
        if (context.Sheet == null || context.Sheet.Variables == null || context.Me == null ||
            !context.Sheet.Variables.HasLocal(context.Me, StaminaVariable))
            return false;
        stamina = context.Sheet.Variables.GetLocal(context.Me, StaminaVariable).AsNumber();
        return true;
    }

    /// <summary>The multiplier a sprint asks for: `my SprintSpeed`, else 2, never below 1 — so a
    /// sheet cannot use a fractional sprint to creep (Flax <c>Sprint.SpeedFactor</c>).</summary>
    private static double SprintSpeedFactor(EventContext context)
    {
        if (context.Sheet == null || context.Sheet.Variables == null || context.Me == null ||
            !context.Sheet.Variables.HasLocal(context.Me, SprintSpeedVariable))
            return SprintDefaultSpeed;
        return SprintFactor(context.ReadMy(SprintSpeedVariable).AsNumber());
    }

    /// <summary>The multiplier an authored `my SprintSpeed` produces — pure, so the floor and the
    /// default can be checked without a scene (Flax <c>Sprint.SpeedFactor</c>).</summary>
    public static double SprintFactor(double authored)
        => Math.Max(SprintMinSpeed, authored > 0.0 ? authored : SprintDefaultSpeed);

    /// <summary>
    /// One tick of a stamina pool (Flax <c>Sprint.Tick</c>): sprinting while the body actually moves
    /// drains, everything else refills, and the result clamps to 0..<paramref name="max"/> (a
    /// non-positive max means the default pool). Pure, so the economy is checkable without a scene.
    /// </summary>
    public static double StaminaTick(double stamina, bool sprinting, bool moving, double max, double delta)
    {
        double ceiling = max > 0.0 ? max : SprintDefaultStamina;
        double value = Math.Max(0.0, Math.Min(ceiling, stamina));
        if (delta <= 0.0)
            return value;
        if (sprinting && moving)
            value -= SprintDrainPerSecond * delta;
        else
            value += SprintRegenPerSecond * delta;
        return Math.Max(0.0, Math.Min(ceiling, value));
    }

    /// <summary>Everything that scales a `move` speed: the stance (a crouch halves it) times the
    /// pace (a sprint multiplies it), so a crouched sprint is 0.5 × 2 and neither word can cheat
    /// the other (Flax <c>PaceSpeedFactor</c>).</summary>
    private static float PaceSpeedFactor(EventContext context, GameObject subject)
    {
        if (context.Sheet == null || subject == null || subject != context.Me)
            return 1f;
        float factor = 1f;
        if (context.Sheet.Crouched)
            factor *= (float)CrouchSpeedFactor;
        if (context.Sheet.Sprinting)
            factor *= (float)SprintSpeedFactor(context);
        return factor;
    }

    private const string StanceVariable = "Stance";
    private const string SprintingVariable = "Sprinting";
    private const string StaminaVariable = "Stamina";
    private const string SprintSpeedVariable = "SprintSpeed";
    private const string MaxStaminaVariable = "MaxStamina";

    /// <summary>
    /// One tick of every sheet's `my Stamina` pool (Flax `FlaxActions.Body.StepSprint` over
    /// `Sprint.Tick`): sprinting while the body actually moves drains 50/s, everything else refills
    /// 16/s, clamped to `my MaxStamina` (default 100), and an empty pool drops the sheet back to
    /// `walk`. Only a sheet that used a pace word is touched, and only if it declared a pool — an
    /// NPC with no `my Stamina` sprints for free, and a sheet keeping its own counter is left alone.
    /// </summary>
    private void TickStamina(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || !sheet.UsesPace || sheet.Variables == null)
                continue;
            GameObject actor = sheet.Actor;
            Vector3 position = actor.transform.position;
            bool moving = sheet.PaceMark.HasValue &&
                          (position - sheet.PaceMark.Value).magnitude > (float)SprintMovedEpsilon;
            sheet.PaceMark = position;
            if (!sheet.Variables.HasLocal(actor, StaminaVariable))
                continue;
            double stamina = sheet.Variables.GetLocal(actor, StaminaVariable).AsNumber();
            double max = sheet.Variables.HasLocal(actor, MaxStaminaVariable)
                ? sheet.Variables.GetLocal(actor, MaxStaminaVariable).AsNumber()
                : SprintDefaultStamina;
            double value = StaminaTick(stamina, sheet.Sprinting, moving, max, delta);
            if (Math.Abs(value - stamina) > 1e-9)
                sheet.Variables.SetLocal(actor, StaminaVariable, ValueBox.OfNumber(value));
            if (sheet.Sprinting && value <= 0.0)
            {
                // Out of breath: back to a walk, so holding the key cannot keep the sprint up on
                // the trickle that refills it.
                sheet.Sprinting = false;
                sheet.Variables.SetLocal(actor, SprintingVariable, ValueBox.OfNumber(0));
            }
        }
    }

    /// <summary>The engine's own liveness test — a destroyed or unloaded object converts to false, so
    /// a ladder or a held crate that leaves the scene ends the hold instead of throwing on the next
    /// transform read.</summary>
    private static bool Present(Misty.Object o) => o;

    /// <summary>One of the acting actor's own variables as a number, or <paramref name="fallback"/> when
    /// the sheet never wrote it — the shape `my LadderHeight` / `my GrabDistance` take.</summary>
    private static double LocalNumber(EventContext context, string name, double fallback)
    {
        if (context == null || context.Sheet == null || context.Sheet.Variables == null || context.Me == null ||
            !context.Sheet.Variables.HasLocal(context.Me, name))
            return fallback;
        return context.Sheet.Variables.GetLocal(context.Me, name).AsNumber();
    }

    /// <summary>
    /// Let go of the ladder (Flax `StopClimb`): forget the climb, and put a dynamic body at rest so the
    /// climb pace cannot carry into the fall. A climber that was not climbing is a quiet no-op, so a
    /// key release can always say `stop climbing`.
    /// </summary>
    private static void StopClimb(SheetInstance sheet)
    {
        if (sheet == null || sheet.Climb == null)
            return;
        sheet.Climb = null;
        GameObject actor = sheet.Actor;
        Rigidbody body = actor != null ? actor.GetComponent<Rigidbody>() : null;
        if (body != null && !body.isKinematic)
            body.velocity = Vector3.zero;
    }

    /// <summary>`stop grabbing` (Flax `StopGrab`): let go, clear `my Grabbed`, and leave the body's
    /// gravity alone so it falls. A holder that grabbed nothing is a quiet no-op.</summary>
    private static void StopGrab(SheetInstance sheet)
    {
        if (sheet == null || sheet.Grab == null)
            return;
        sheet.Grab = null;
        if (sheet.Variables != null && sheet.Actor != null)
            sheet.Variables.SetLocal(sheet.Actor, GrabSpring.Variable, ValueBox.OfText(""));
    }

    /// <summary>The sheet already holding this body, if any — one crate, one pair of hands.</summary>
    private SheetInstance HolderOf(Rigidbody body)
    {
        if (body == null)
            return null;
        for (int s = 0; s < Sheets.Count; s++)
            if (Sheets[s] != null && Sheets[s].Grab != null && ReferenceEquals(Sheets[s].Grab.Body, body))
                return Sheets[s];
        return null;
    }

    /// <summary>
    /// Drops every hold this actor takes part in — as the holder, or as the body itself — because a
    /// warp is one jump a spring cannot follow (Flax `ForgetGrab`).
    /// </summary>
    private void ForgetGrab(GameObject subject)
    {
        if (subject == null)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Grab == null)
                continue;
            if (ReferenceEquals(sheet.Actor, subject) || ReferenceEquals(sheet.Grab.Target, subject))
                StopGrab(sheet);
        }
    }

    /// <summary>
    /// One tick of every climb (Flax `FlaxActions.Step`'s ladder block): hold the climber on the
    /// ladder's axis and drive its height at the climb pace, then let go at the end it was travelling
    /// toward. Flax moves the CharacterController when the climber has one and writes the position
    /// otherwise; this engine has no CharacterController, so the write is the whole climb.
    /// </summary>
    private void TickClimbs(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || sheet.Climb == null)
                continue;
            ClimbState climb = sheet.Climb;
            if (!Present(climb.Ladder))
            {
                StopClimb(sheet);
                continue;
            }
            Transform climber = sheet.Actor.transform;
            double y = Climb.Step(climber.position.y, climb.Bottom, climb.Top, climb.Speed,
                climb.Direction, delta);
            Vector3 ladderSpot = climb.Ladder.transform.position;
            climber.position = new Vector3(ladderSpot.x, (float)y, ladderSpot.z);
            if (Climb.Finished(y, climb.Bottom, climb.Top, climb.Direction))
                StopClimb(sheet);
        }
    }

    /// <summary>
    /// One tick of every hold (Flax `StepGrabs`). The hold point is the holder's position plus its
    /// forward times the grab distance, at the holder's own height; the force is the spring's answer
    /// on each axis (plus the lift that cancels gravity on Y) times the body's mass, through
    /// `AddForce(ForceMode.Force)`. The hold ends here when the body is torn past `my GrabBreak` or
    /// either end of it goes away, and the warning says which, because a crate that silently stopped
    /// following is the one failure a sheet cannot see.
    /// </summary>
    private void TickGrabs(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || sheet.Grab == null)
                continue;
            GrabState grab = sheet.Grab;
            if (!Present(grab.Body) || !Present(grab.Target))
            {
                StopGrab(sheet);
                continue;
            }
            Transform holder = sheet.Actor.transform;
            Vector3 holdPoint = holder.position + holder.forward * (float)grab.Distance;
            Vector3 bodyPosition = grab.Body.position;
            Vector3 offset = bodyPosition - holdPoint;
            if (GrabSpring.IsBroken(offset.x, offset.y, offset.z, grab.Break))
            {
                string name = grab.Target != null && grab.Target.name.Length > 0
                    ? grab.Target.name
                    : grab.Body.name;
                if (warnedActions.Add("grabbreak:" + sheet.Actor.name))
                    Debug.Log("EventRuntime: \"" + sheet.Actor.name + "\" let go of \"" + name +
                        "\" — it was torn more than " + grab.Break.ToString("0.##") + " m away.");
                StopGrab(sheet);
                continue;
            }
            Vector3 velocity = grab.Body.velocity;
            double ax = GrabSpring.Acceleration(bodyPosition.x, velocity.x, holdPoint.x, grab.Strength, grab.Damping);
            double az = GrabSpring.Acceleration(bodyPosition.z, velocity.z, holdPoint.z, grab.Strength, grab.Damping);
            double ay = GrabSpring.Acceleration(bodyPosition.y, velocity.y, holdPoint.y, grab.Strength, grab.Damping)
                      + GrabSpring.GravityCompensation(Physics.gravity.y);
            grab.Body.AddForce(new Vector3((float)ax, (float)ay, (float)az) * grab.Body.mass, ForceMode.Force);
        }
    }

    /// <summary>`wander` and `still` are two halves of one mode pair: a real move ends both
    /// (Flax <c>Wanderer.Clear</c>), so a sheet can switch between them freely.</summary>
    private static void ClearWander(SheetInstance sheet)
    {
        if (sheet == null)
            return;
        sheet.Wander = null;
        sheet.Still = false;
        sheet.FaceTarget = null;
        sheet.WalkTarget = null;
        sheet.WalkUsesAgent = false;
        sheet.WalkStarted = false;
    }

    /// <summary>
    /// Drops the walk an actor's NavMeshAgent was already following, which is what `wander` and
    /// `still` both need beyond touching `isStopped`. Without the `ResetPath` an actor caught
    /// mid-`goto` keeps walking toward its old destination while the wander also displaces its
    /// position, so the two orders fight over the body.
    ///
    /// <paramref name="stop"/> then decides what the agent does next: true parks it (`still`), false
    /// clears the stopped flag so the body can be walked again.
    /// </summary>
    private static void StopAgent(GameObject actor, bool stop)
    {
        NavMeshAgent agent = actor != null ? actor.GetComponent<NavMeshAgent>() : null;
        if (agent == null)
            return;
        agent.ResetPath();
        if (stop)
            agent.isStopped = true;
        else if (agent.isStopped)
            agent.isStopped = false;
    }

    /// <summary>
    /// The warp `teleport` and `respawn at` share (Flax `TeleportSubject`). A warp is one jump no
    /// spring or path can follow, so every ongoing move for the body is dropped first: its agent's
    /// path and walk, a climb, a wander, a face tracker, the shoves still pushing it, and anything
    /// it was holding (or a crate it was holding it). Its scripted fall and the `my Jumps` count
    /// are cleared, and a dynamic body is put at rest before the position is written. Health,
    /// state and animation stay the sheet's business, exactly as in Flax.
    /// </summary>
    private void Warp(SheetInstance sheet, GameObject actor, Vector3 position)
    {
        if (actor == null)
            return;
        StopAgent(actor, false);
        for (int i = pushes.Count - 1; i >= 0; i--)
            if (ReferenceEquals(pushes[i].Target, actor))
                pushes.RemoveAt(i);
        if (sheet != null)
        {
            StopClimb(sheet);
            ClearWander(sheet);
            sheet.Airborne = false;
            sheet.AirVelocity = 0f;
            sheet.AirDrift = Vector3.zero;
            sheet.JumpsSpent = 0;
        }
        ForgetGrab(actor);
        Rigidbody body = actor.GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        actor.transform.position = position;
    }

    /// <summary>The nearest actor tagged `Player`, or null — what `still` faces when the sheet names
    /// nobody (Flax resolves `nearest Player`).</summary>
    private GameObject NearestPlayer(GameObject me)
    {
        if (me == null)
            return null;
        GameObject best = null;
        double bestDistance = double.MaxValue;
        Vector3 here = me.transform.position;
        foreach (object candidate in World.Actors())
        {
            GameObject go = candidate as GameObject;
            if (go == null || go == me || !World.HasTag(go, "Player"))
                continue;
            double distance = (go.transform.position - here).magnitude;
            if (distance >= bestDistance)
                continue;
            bestDistance = distance;
            best = go;
        }
        return best;
    }

    /// <summary>Turn a body to walk along a flat heading, the way `goto ... facing forward` does — a
    /// wanderer that slides sideways reads as a bug.</summary>
    private static void FaceHeading(GameObject actor, Vector3 heading)
    {
        if (actor == null)
            return;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        if (flat.sqrMagnitude < 1e-8f)
            return;
        actor.transform.rotation = Quaternion.LookRotation(flat.normalized);
    }

    /// <summary>
    /// True when something solid that is not this actor sits within <paramref name="distance"/> along
    /// the heading. A transform move ignores colliders, so a wanderer would otherwise walk into a
    /// wall — and a body inside geometry loses line of sight, which reads as "the guard can't see
    /// me" (Flax's `WanderBlocked`).
    /// </summary>
    private static bool WallAheadOf(GameObject actor, Vector3 heading, float distance)
    {
        if (actor == null || distance <= 0f)
            return false;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        if (flat.sqrMagnitude < 1e-8f)
            return false;
        flat = flat.normalized;
        if (!Physics.Raycast(actor.transform.position, flat, out RaycastHit hit, distance))
            return false;
        Transform hitTransform = hit.transform;
        for (Transform t = hitTransform; t != null; t = t.parent)
            if (t.gameObject == actor)
                return false; // its own collider, or a child's
        return true;
    }

    /// <summary>
    /// One tick of `wander` and `still` (Flax `StepWanderers`): a wandering actor walks its leg's
    /// heading and turns to face it, taking a fresh random heading when the leg runs out or a wall is
    /// in the way; a still actor stands where it is and keeps facing its target.
    /// </summary>
    private void TickWander(double delta)
    {
        if (delta <= 0.0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            GameObject actor = sheet.Actor;
            if (sheet.Wander != null)
            {
                WanderLeg leg = sheet.Wander;
                // Time the leg first, so an expired one is replaced before this tick's heading is read.
                Wanderer.Advance(leg, delta);
                double step = leg.Speed * delta;
                Vector3 heading = Wanderer.Direction(leg.AngleDegrees);
                if (WallAheadOf(actor, heading, (float)(step + Wanderer.ProbeMargin)))
                {
                    // A wall in front ends the leg instead of walking through it. Turn to face the new
                    // heading only when it is walkable: turning on every blocked tick is what makes a
                    // body pinned to a wall spin in place.
                    leg.AngleDegrees = Wanderer.RandomAngle();
                    heading = Wanderer.Direction(leg.AngleDegrees);
                    if (!WallAheadOf(actor, heading, (float)(step + Wanderer.ProbeMargin)))
                        FaceHeading(actor, heading);
                    continue;
                }
                actor.transform.position += heading * (float)step;
                FaceHeading(actor, heading);
                continue;
            }
            // The face tracker is its own thing, the way Flax's ongoing face move is: it runs while
            // the actor stands (after `still`) and after `face <thing>`, whether or not it is still,
            // and whichever word wrote it last owns it.
            if (sheet.FaceTarget != null)
            {
                if (!Present(sheet.FaceTarget))
                {
                    sheet.FaceTarget = null; // the actor it was turning toward left the scene
                    continue;
                }
                Vector3 d = sheet.FaceTarget.transform.position - actor.transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-6f)
                    FaceHeading(actor, d.normalized);
            }
        }
    }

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

    private void UpdateAudio()
    {
        if (currentMusic == null)
            return;
        float vol = musicVolume * masterVolume;
        if (musicFading)
        {
            musicFadeElapsed += Misty.Time.deltaTime;
            float t = musicFadeDuration <= 0f ? 1f : Mathf.Clamp01(musicFadeElapsed / musicFadeDuration);
            vol = Mathf.Lerp(musicFadeStart, musicFadeTarget, t);
            if (t >= 1f)
            {
                musicFading = false;
                musicVolume = masterVolume <= 0f ? musicFadeTarget : musicFadeTarget / masterVolume;
            }
        }
        if (musicDucked)
        {
            if (Misty.Time.time >= musicDuckRestoreAt)
                musicDucked = false;
            else
                vol = Mathf.Max(0f, vol - musicDuckAmount);
        }
        currentMusic.volume = vol;
    }

    /// <summary>Gravity for the scripted (no-body) jump arc, m/s² — Flax's 981 cm/s².</summary>
    private const float AirGravity = 9.81f;

    /// <summary>`jump` with no strength, m/s — Flax's <c>DefaultJumpStrength</c> (350 cm/s).</summary>
    private const double DefaultJump = 3.5;

    /// <summary>Slowest take-off worth applying, m/s — Flax's <c>MinJumpStrength</c> floor.
    /// `jump strength -5` rises at this instead of driving the actor through the floor.</summary>
    private const double MinJump = 0.2;

    /// <summary>Sideways speed a `wall jump` springs away from the wall at, m/s — Flax's
    /// <c>WallJumpSpeed</c> (220 cm/s).</summary>
    private const double WallJumpPush = 2.2;

    /// <summary>`my Jumps` when the sheet never set one, and the blast radius when neither the
    /// qualifier nor `my blast` gives one (Flax <c>DefaultJumps</c> / 150 cm).</summary>
    private const int DefaultJumps = 1;
    private const double DefaultBlast = 1.5;

    /// <summary>Default gap at which `when me touches wall` counts as contact (m): just outside the
    /// body, so a projectile registers the wall where it visually meets it. Authored `by &lt;d&gt;`
    /// overrides it.</summary>
    private const double WallContactMargin = 0.15;

    /// <summary>Default reach at which `when me overlaps &lt;thing&gt;` counts as an overlap (m) — the
    /// same clearance the `me is touching` condition uses, but measured in 3-D so a body flying
    /// over another does not overlap it. Authored `by &lt;d&gt;` overrides it.</summary>
    private const double OverlapDistance = 0.5;

    /// <summary>How far ahead `bounce` looks for the surface (m) and how far clear of it the
    /// projectile steps, so the next tick is not still touching it — Flax's 120 cm and 8 cm.</summary>
    private const float BounceProbe = 1.2f;
    private const double BounceStep = 0.08;

    /// <summary>
    /// `me is airborne` — a take-off still in flight, or nothing solid underfoot (Flax's
    /// `Altitude > 0 || !IsOnGround`). `me is on ground` is its negation, so a sheet can never
    /// see both true at once, which the old plain ground ray allowed on a jump's first frames.
    /// </summary>
    public static bool IsAirborne(EventContext context)
    {
        if (context == null || context.Me == null)
            return false;
        if (context.Sheet != null && context.Sheet.Airborne)
            return true;
        return context.Runtime == null || !context.Runtime.World.IsOnGround(context.Me);
    }

    private void TickAir(SheetInstance sheet)
    {
        // Nothing in flight — the common case for every sheet on the ground, and the reason the
        // per-frame body lookup below is only paid by an actor that is actually jumping.
        if (!sheet.Airborne || sheet.Actor == null)
            return;
        Rigidbody body = sheet.Actor.GetComponent<Rigidbody>();
        if (body != null)
        {
            // The body's own gravity does the falling; the flag only says a take-off is in
            // flight. Touching down hands the `my Jumps` back, and nothing else clears it — the
            // same lifetime Flax's jump flag has.
            if (body.velocity.y <= 0.05f && World.IsOnGround(sheet.Actor))
                Land(sheet);
            return;
        }
        float dt = Misty.Time.deltaTime;
        sheet.AirVelocity -= AirGravity * dt;
        Vector3 p = sheet.Actor.transform.position;
        p.y += sheet.AirVelocity * dt;
        p += sheet.AirDrift * dt;
        if (sheet.AirVelocity < 0f && p.y <= sheet.AirGroundY)
        {
            p.y = sheet.AirGroundY;
            sheet.AirVelocity = 0f;
            sheet.AirDrift = Vector3.zero;
            Land(sheet);
        }
        sheet.Actor.transform.position = p;
    }

    /// <summary>Back on solid ground: the take-off ends and `my Jumps` comes back (Flax clears
    /// <c>JumpsSpent</c> on landing and on standing).</summary>
    private static void Land(SheetInstance sheet)
    {
        sheet.Airborne = false;
        sheet.JumpsSpent = 0;
    }

    /// <summary>
    /// The strength for one take-off: the spec's own number or variable, else Flax's default, and
    /// never below the floor. `jump strength <n>` does not store anything for the next jump — it
    /// takes off at <n> (Flax `PhysicsMovement.JumpVelocity`).
    /// </summary>
    private static double TakeOffStrength(EventContext context, ActionSpec spec)
    {
        double strength = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.HasNumber ? spec.Number : DefaultJump;
        return Math.Max(MinJump, strength);
    }

    /// <summary>`my Jumps` — take-offs allowed between landings — else Flax's default of one.</summary>
    private static int ConfiguredJumps(EventContext context)
    {
        if (context.Me == null || context.Sheet == null || context.Sheet.Variables == null)
            return DefaultJumps;
        if (!context.Sheet.Variables.HasLocal(context.Me, "Jumps"))
            return DefaultJumps;
        return Math.Max(0, (int)Math.Floor(context.ReadMy("Jumps").AsNumber()));
    }

    /// <summary>
    /// Shared take-off for `jump`, `jump again` and `wall jump`: a dynamic body gets the vertical
    /// speed (and the wall push, when there is one) with its X/Z replaced only for a push; an
    /// actor with no body runs the scripted arc, which owns Y alone — Flax drops the wall push for
    /// a bodyless actor rather than inventing horizontal motion it cannot sweep.
    /// </summary>
    private void TakeOff(EventContext context, double strength, double pushX, double pushZ)
    {
        SheetInstance sheet = context.Sheet;
        bool push = Math.Abs(pushX) > 1e-6 || Math.Abs(pushZ) > 1e-6;
        Rigidbody body = context.Me.GetComponent<Rigidbody>();
        if (body != null)
        {
            Vector3 v = body.velocity;
            body.velocity = new Vector3(push ? (float)pushX : v.x, (float)strength, push ? (float)pushZ : v.z);
        }
        else
        {
            sheet.AirVelocity = (float)strength;
            sheet.AirGroundY = context.Me.transform.position.y;
            sheet.AirDrift = Vector3.zero;
        }
        sheet.Airborne = true;
        // A jump owns the body's motion until it lands, so a wander leg would be walking it
        // sideways mid-air — drop it. Flax does not clear a wander on take-off; this is the same
        // rule its moves follow (a real move ends the leg), applied to a launch as well.
        ClearWander(sheet);
    }

    private void PollTriggers(SheetInstance sheet)
    {
        // Hidden sheets do not poll (Task 32a-1 decision, above DrainPushes).
        if (sheet.Actor != null && !sheet.Actor.activeInHierarchy)
            return;
        var context = new EventContext
        {
            Me = sheet.Actor,
            Other = null,
            Runtime = this,
            Sheet = sheet,
        };
        for (int i = 0; i < sheet.Triggers.Count; i++)
        {
            if (sheet.FiredThisTick[i])
                continue;
            TriggerDescriptor trigger = sheet.Triggers[i];
            bool fired = false;
            // The actor a poll trigger matched this tick (a touch), handed to the event as `other`.
            object firedOther = null;
            switch (trigger.Kind)
            {
                case TriggerKind.KeyHeld:
                    fired = World.IsKeyHeld(trigger.Key);
                    break;
                case TriggerKind.ControlGroupHeld:
                {
                    int group;
                    fired = int.TryParse(trigger.RequireName, out group) &&
                            World.IsKeyHeld(global::Selection.KeyForGroup(group));
                    break;
                }
                case TriggerKind.EverySeconds:
                    if (Time - sheet.LastFire[i] >= trigger.Seconds)
                    {
                        sheet.LastFire[i] = Time;
                        fired = true;
                    }
                    break;
                case TriggerKind.VarBecomes:
                case TriggerKind.VarBecomesNot:
                case TriggerKind.VarChanges:
                    fired = PollWatch(sheet, i, trigger, context);
                    break;
                case TriggerKind.ResourceChanges:
                    fired = PollResourceChanges(sheet, i);
                    break;
                case TriggerKind.SliderChanged:
                {
                    double value = PollSliderValue(trigger.RequireName);
                    if (double.IsNaN(value))
                        break;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && value != state.LastValue;
                    state.LastValue = value;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.TextChanged:
                {
                    InputField field = FindInputField(trigger.RequireName);
                    if (field == null)
                        break;
                    string text = field.text ?? "";
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && !string.Equals(state.LastText ?? "", text, StringComparison.Ordinal);
                    state.LastText = text;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.FieldFocused:
                case TriggerKind.FieldLostFocus:
                {
                    // Misty has no per-control focus read, so the UI selection is the focus: the
                    // field is focused while it is what EventSystem has selected (Task 32a-2).
                    InputField field = FindInputField(trigger.RequireName);
                    if (field == null)
                        break;
                    bool focused = IsUiSelected(field.gameObject);
                    WatchState state = sheet.Watch[i];
                    bool was = state.HasValue && state.LastValue > 0;
                    fired = trigger.Kind == TriggerKind.FieldFocused ? focused && !was : was && !focused;
                    state.LastValue = focused ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.FieldSubmitted:
                {
                    // `onEndEdit` also fires when the field merely loses focus, so submit is the
                    // key itself: Enter while this field holds the UI selection (Task 32c-4).
                    InputField field = FindInputField(trigger.RequireName);
                    if (field == null || !IsUiSelected(field.gameObject))
                        break;
                    fired = Input.GetKeyDown(KeyCode.Return);
                    break;
                }
                case TriggerKind.Near:
                {
                    object subject = ResolveTriggerSubject(trigger, context);
                    object target = World.FindActor(trigger.RequireName);
                    double dist = trigger.HasDistance ? trigger.Distance : 2.0;
                    bool near = World.Distance2D(subject, target) <= dist;
                    WatchState state = sheet.Watch[i];
                    bool wasNear = state.HasValue && state.LastValue > 0;
                    fired = near && !wasNear;
                    state.LastValue = near ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.Sees:
                case TriggerKind.StopsSeeing:
                {
                    object subject = ResolveTriggerSubject(trigger, context);
                    object target = World.FindActor(trigger.RequireName);
                    double dist = trigger.HasDistance ? trigger.Distance : 8.0;
                    bool sees = subject != null && target != null &&
                                World.Distance2D(subject, target) <= dist &&
                                World.CanSee(subject, target);
                    WatchState state = sheet.Watch[i];
                    bool wasSees = state.HasValue && state.LastValue > 0;
                    // One watch slot serves both kinds: `Sees` is the rising edge, `StopsSeeing`
                    // the falling one. A sight that was never true has not just been lost, so the
                    // first tick (no value yet) never fires the loss.
                    fired = trigger.Kind == TriggerKind.Sees ? sees && !wasSees : !sees && wasSees;
                    state.LastValue = sees ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.MeHears:
                {
                    if (context.Me == null)
                        break;
                    float dist = trigger.HasDistance ? (float)trigger.Distance : float.MaxValue;
                    fired = HeardNew(sheet, trigger.RequireName, context.Me.transform.position, dist);
                    break;
                }
                case TriggerKind.ReloadComplete:
                {
                    // `reload` is a named timer, so its completion count is the edge.
                    if (sheet.ReloadSeen == null || i >= sheet.ReloadSeen.Length)
                        break;
                    int completed = cooldowns.Completion(sheet.Actor, Cooldowns.ReloadTimer);
                    if (completed <= sheet.ReloadSeen[i])
                        break;
                    sheet.ReloadSeen[i] = completed;
                    fired = true;
                    break;
                }
                case TriggerKind.CooldownReady:
                {
                    // The completion count is the edge: `when "stim" is ready` answers once per
                    // timer that ran out, not every tick it sits ready (38d).
                    if (sheet.CooldownSeen == null || i >= sheet.CooldownSeen.Length)
                        break;
                    int done = cooldowns.Completion(sheet.Actor, trigger.RequireName);
                    if (done <= sheet.CooldownSeen[i])
                        break;
                    sheet.CooldownSeen[i] = done;
                    fired = true;
                    break;
                }
                case TriggerKind.Touches:
                {
                    // `when me touches <thing>` / `when me touches any <tag>` / `when me touches
                    // wall` — the moment of contact, fired once per touch (Task 38g, Task 27a).
                    // Contact is the same distance `me is touching` uses. A tag matches every
                    // actor carrying it, and the one actually touched rides along as `other`, so
                    // the event does not have to spell out which enemy it hit.
                    object subject = ResolveTriggerSubject(trigger, context);
                    object touched = null;
                    bool wallTouched = false;
                    if (subject != null)
                    {
                        if (trigger.RequireWall)
                        {
                            // The same four side probes, but measured from this body's own
                            // surface rather than the humanoid capsule, so a bullet bounces where
                            // it visually touches the wall instead of a metre short. `by <d>`
                            // asks for more room; a wall is not an actor, so nothing rides along
                            // as `other`.
                            double headingX, headingZ;
                            double margin = trigger.HasDistance ? trigger.Distance : WallContactMargin;
                            wallTouched = World.IsTouchingWallWithin(subject, margin, out headingX, out headingZ);
                        }
                        else if (!string.IsNullOrEmpty(trigger.RequireTag))
                        {
                            IReadOnlyList<object> candidates = World.ActorsWithTag(trigger.RequireTag);
                            for (int c = 0; c < candidates.Count; c++)
                            {
                                object candidate = candidates[c];
                                if (candidate == null)
                                    continue;
                                // Distance first: it is two position reads, while the parent walk
                                // below costs a native call per rung, and most tagged actors are
                                // nowhere near this bullet. Same matching as before — only the
                                // wasted walks are gone.
                                if (!IsTouch(subject, candidate, trigger))
                                    continue;
                                // My own body parts carry the tag too when a prefab tags its
                                // children, and touching yourself is not a hit.
                                if (candidate == subject || World.IsDescendantOf(candidate, subject))
                                    continue;
                                touched = candidate;
                                break;
                            }
                        }
                        else
                        {
                            object target = World.FindActor(trigger.RequireName);
                            if (target != null && IsTouch(subject, target, trigger))
                                touched = target;
                        }
                    }
                    WatchState state = sheet.Watch[i];
                    bool touching = touched != null || wallTouched;
                    bool wasTouching = state.HasValue && state.LastValue > 0;
                    fired = touching && !wasTouching;
                    state.LastValue = touching ? 1 : 0;
                    state.HasValue = true;
                    if (fired)
                        firedOther = touched;
                    break;
                }
                case TriggerKind.Overlaps:
                {
                    // `when me overlaps <thing>` (62b) — a polled enter edge on the 3-D distance,
                    // so it fires once when the two bodies come to the same spot and re-arms only
                    // when they part. `touches` reads the 2-D distance on purpose; this one does
                    // not, so a unit under a flying body is not "overlapped" by it.
                    object subject = ResolveTriggerSubject(trigger, context);
                    object overlapped = subject != null ? World.FindActor(trigger.RequireName) : null;
                    double reach = trigger.HasDistance ? trigger.Distance : OverlapDistance;
                    bool inside = overlapped != null && World.Distance(subject, overlapped) <= reach;
                    WatchState state = sheet.Watch[i];
                    bool wasInside = state.HasValue && state.LastValue > 0;
                    fired = inside && !wasInside;
                    state.LastValue = inside ? 1 : 0;
                    state.HasValue = true;
                    if (fired)
                        firedOther = overlapped;
                    break;
                }
                case TriggerKind.HealthLow:
                    fired = PollHealthLow(sheet, i, trigger);
                    break;
                case TriggerKind.PathBlocked:
                    fired = World.PathBlocked(context.Me);
                    break;
                case TriggerKind.ArrivesAt:
                    fired = PollArrival(sheet, i, trigger, out firedOther);
                    break;
                case TriggerKind.SoundDone:
                {
                    GameObject go = GameObject.Find(trigger.RequireName);
                    AudioSource src = go != null ? go.GetComponent<AudioSource>() : null;
                    bool playing = src != null && src.isPlaying;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue > 0 && !playing;
                    state.LastValue = playing ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.MusicEnd:
                {
                    AudioSource src = currentMusic;
                    if (!string.IsNullOrEmpty(trigger.RequireName))
                    {
                        GameObject go = GameObject.Find(trigger.RequireName);
                        AudioSource named = go != null ? go.GetComponent<AudioSource>() : null;
                        if (named != null)
                            src = named;
                    }
                    bool playing = src != null && src.isPlaying;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue > 0 && !playing;
                    state.LastValue = playing ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.ParticleEnd:
                {
                    ParticleSystem ps = FindParticle(context, trigger.RequireName);
                    bool playing = ps != null && ps.isPlaying;
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue > 0 && !playing;
                    state.LastValue = playing ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.AnimStarts:
                    // Raised as a push when the clip is played (see PlayAnimation); nothing to poll.
                    break;
                case TriggerKind.LiftOff:
                case TriggerKind.Lands:
                case TriggerKind.BuildingDestroyed:
                    // Pushed by the verbs and by a killed building; nothing to poll.
                    break;
                case TriggerKind.AnimEnds:
                    fired = PollAnimEnd(sheet, i, trigger);
                    break;
                case TriggerKind.AnimReaches:
                    fired = PollAnimReaches(sheet, i, trigger);
                    break;
                case TriggerKind.AnimHits:
                    fired = PollAnimHits(sheet, i, trigger);
                    break;
            case TriggerKind.Clicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse0) && PickMatches(sheet, trigger.RequireName);
                    break;
                case TriggerKind.RightClicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse1) && PickMatches(sheet, trigger.RequireName);
                    break;
                // `when <thing> is middle-clicked` (62b) — the third button, the same pick test.
                case TriggerKind.MiddleClicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse2) && PickMatches(sheet, trigger.RequireName);
                    break;
                case TriggerKind.BindingsChanged:
                {
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue != BindingsVersion;
                    state.LastValue = BindingsVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.LevelComplete:
                {
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue != levelCompletedVersion;
                    state.LastValue = levelCompletedVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.AllEnemiesDead:
                {
                    string myType = sheet.Variables.GetLocal(sheet.Actor, "Type").AsText();
                    int alive = 0;
                    if (!string.IsNullOrEmpty(myType))
                    {
                        for (int s = 0; s < Sheets.Count; s++)
                        {
                            SheetInstance other = Sheets[s];
                            if (other == null || other == sheet || !Alive(other))
                                continue;
                            string t = other.Variables.GetLocal(other.Actor, "Type").AsText();
                            if (string.Equals(t, myType, StringComparison.OrdinalIgnoreCase))
                                alive++;
                        }
                    }
                    WatchState state = sheet.Watch[i];
                    bool wasDead = state.HasValue && state.LastValue > 0;
                    fired = !string.IsNullOrEmpty(myType) && alive == 0 && !wasDead;
                    state.LastValue = alive == 0 ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerJoins:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.JoinVersion;
                    if (has)
                        state.LastValue = ps.JoinVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerDies:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.DeathVersion;
                    if (has)
                        state.LastValue = ps.DeathVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerKills:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.KillVersion;
                    if (has)
                        state.LastValue = ps.KillVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerScoreChanges:
                {
                    PlayerState ps;
                    bool has = players.TryGetValue(trigger.PlayerId, out ps);
                    WatchState state = sheet.Watch[i];
                    fired = has && state.HasValue && state.LastValue != ps.Score;
                    if (has)
                        state.LastValue = ps.Score;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.AllPlayersDead:
                {
                    WatchState state = sheet.Watch[i];
                    fired = state.HasValue && state.LastValue != allPlayersDeadVersion;
                    state.LastValue = allPlayersDeadVersion;
                    state.HasValue = true;
                    break;
                }
                case TriggerKind.PlayerPressed:
                    fired = EventRuntime.PlayerActionDown(trigger.PlayerId, trigger.RequireName);
                    break;
                case TriggerKind.DoubleClicked:
                {
                    if (Input.GetKeyDown(KeyCode.Mouse0) && PickMatches(sheet, trigger.RequireName))
                    {
                        float now = Misty.Time.time;
                        WatchState state = sheet.Watch[i];
                        bool isDouble = state.HasValue && (now - state.LastValue) <= 0.3;
                        state.LastValue = now;
                        state.HasValue = true;
                        fired = isDouble;
                    }
                    break;
                }
                case TriggerKind.GroundClicked:
                    fired = Input.GetKeyDown(KeyCode.Mouse0) && PickActor() != null;
                    break;
                // `when wheel scrolls up/down` (62b): the same delta the free camera zooms with,
                // polled so a notch fires once. A wheel at rest reads 0, so nothing fires.
                case TriggerKind.WheelScrollUp:
                    fired = Input.mouseScrollDelta.y > 0.0001f;
                    break;
                case TriggerKind.WheelScrollDown:
                    fired = Input.mouseScrollDelta.y < -0.0001f;
                    break;
                case TriggerKind.Hovered:
                {
                    bool hover = PickMatches(sheet, trigger.RequireName);
                    WatchState state = sheet.Watch[i];
                    fired = hover && !(state.HasValue && state.LastValue > 0);
                    state.LastValue = hover ? 1 : 0;
                    state.HasValue = true;
                    break;
                }
            }
            if (fired && ExtraConditionsPass(trigger, context))
                RunEvent(sheet, i, firedOther != null ? new PushSignal { Kind = trigger.Kind, Other = firedOther } : null);
        }
    }

    private bool IsTouch(object subject, object target, TriggerDescriptor trigger)
    {
        return trigger.HasDistance
            ? World.Distance2D(subject, target) <= trigger.Distance
            : World.IsTouching(subject, target);
    }

    private static bool PickMatches(SheetInstance sheet, string name)
    {
        GameObject hit = PickActor();
        if (hit == null)
            return false;
        if (string.Equals(name, "me", System.StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "my", System.StringComparison.OrdinalIgnoreCase))
        {
            Transform t = hit.transform;
            while (t != null)
            {
                if (sheet.Actor != null && t.gameObject == sheet.Actor)
                    return true;
                t = t.parent;
            }
            return false;
        }
        Transform cur = hit.transform;
        while (cur != null)
        {
            if (string.Equals(cur.name, name, System.StringComparison.OrdinalIgnoreCase))
                return true;
            cur = cur.parent;
        }
        return false;
    }

    private static GameObject PickActor()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return null;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
            return hit.collider.gameObject;
        return null;
    }

    private static object ResolveTriggerSubject(TriggerDescriptor trigger, EventContext context)
    {
        if (string.IsNullOrEmpty(trigger.Subject) || trigger.Subject == "me")
            return context.Me;
        if (trigger.Subject == "other")
            return context.Other;
        return context.Runtime.World.FindActor(trigger.Subject);
    }

    private static string PickRandom(string csv)
    {
        if (string.IsNullOrEmpty(csv))
            return "";
        string[] parts = csv.Split(',');
        int index = (int)(Rng.NextDouble() * parts.Length);
        if (index >= parts.Length)
            index = parts.Length - 1;
        return parts[index].Trim();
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

    /// <summary>How near counts as arrived, in metres — Flax's <c>ArrivalSlack</c> (50 cm).</summary>
    private const double ArrivalSlack = 0.5;

    /// <summary>
    /// `when me arrives at &lt;thing&gt;` / `… at there`: the entering edge of arriving at the thing
    /// walked to, re-armed after leaving it (Flax's <c>PollArrival</c>). Arrival is standing within
    /// <see cref="ArrivalSlack"/> **or** the NavMeshAgent finishing the walk it was given — a
    /// waypoint's collider parks the body short of its pivot, and raw distance alone would leave
    /// that patrol waiting forever. `there` reads the point the last `goto there` walked to, since
    /// a clicked spot is not an actor to measure against. The matched actor rides along as `other`.
    /// </summary>
    private bool PollArrival(SheetInstance sheet, int index, TriggerDescriptor trigger, out object other)
    {
        other = null;
        if (sheet == null || sheet.Actor == null || string.IsNullOrEmpty(trigger.RequireName))
            return false;
        // A walk only counts once the agent has really had a path for it. An agent with no path
        // also has no distance left, so without this the trigger fired on the very tick the `goto`
        // was issued — before the body had moved, or when the mesh refused the destination.
        if (sheet.WalkUsesAgent && !sheet.WalkStarted && AgentHasPath(sheet.Actor))
            sheet.WalkStarted = true;
        if (string.Equals(trigger.RequireName, "there", StringComparison.OrdinalIgnoreCase))
        {
            if (!sheet.ArrivalPointSet || sheet.ArrivedAtPoint)
                return false;
            Vector3 at = sheet.Actor.transform.position;
            Vector3 point = sheet.ArrivalPoint;
            double dx = at.x - point.x;
            double dz = at.z - point.z;
            // A collider can park the body short of the clicked point too, so the agent finishing
            // the walk it was given counts the same as standing within the slack.
            bool reached = Math.Sqrt(dx * dx + dz * dz) <= ArrivalSlack ||
                           (sheet.WalkUsesAgent && sheet.WalkStarted && AgentFinishedWalk(sheet.Actor));
            if (!reached)
                return false;
            sheet.ArrivedAtPoint = true;
            sheet.WalkUsesAgent = false;
            sheet.WalkStarted = false;
            return true;
        }
        HashSet<object> contacts = ArrivalContactsOf(sheet, index);
        var arriving = new List<object>();
        // The actor this sheet actually walked to comes first: a bare waypoint carries no
        // MonoBehaviour, so `World.Actors()` cannot list it, and the walk knows where it went.
        // Standing within the slack is an arrival, and so is the agent finishing the walk it was
        // given — a waypoint with a collider stops the body short of its pivot, which raw distance
        // alone would never accept and the patrol would stall.
        if (sheet.WalkTarget != null && ArrivalMatches(trigger.RequireName, sheet.WalkTarget) &&
            (World.Distance2D(sheet.Actor, sheet.WalkTarget) <= ArrivalSlack ||
             (sheet.WalkUsesAgent && sheet.WalkStarted && AgentFinishedWalk(sheet.Actor))))
            arriving.Add(sheet.WalkTarget);
        foreach (object candidate in World.Actors())
        {
            if (candidate == null || ReferenceEquals(candidate, sheet.Actor))
                continue;
            if (!ArrivalMatches(trigger.RequireName, candidate))
                continue;
            if (World.Distance2D(sheet.Actor, candidate) <= ArrivalSlack)
                arriving.Add(candidate);
        }
        contacts.RemoveWhere(known => !arriving.Contains(known));
        for (int i = 0; i < arriving.Count; i++)
        {
            if (contacts.Contains(arriving[i]))
                continue; // already arrived and still there — no refire
            contacts.Add(arriving[i]);
            other = arriving[i];
            // The walk's own arrival is spent once reported; the contact set re-arms by distance.
            if (ReferenceEquals(arriving[i], sheet.WalkTarget))
            {
                sheet.WalkUsesAgent = false;
                sheet.WalkStarted = false;
            }
            return true;
        }
        return false;
    }

    private static HashSet<object> ArrivalContactsOf(SheetInstance sheet, int index)
    {
        int count = sheet.Triggers.Count;
        if (sheet.ArrivalContacts == null || sheet.ArrivalContacts.Length < count)
            sheet.ArrivalContacts = new HashSet<object>[count];
        if (sheet.ArrivalContacts[index] == null)
            sheet.ArrivalContacts[index] = new HashSet<object>();
        return sheet.ArrivalContacts[index];
    }

    /// <summary>
    /// True once the actor's NavMeshAgent has finished the walk it was given: the path has
    /// resolved and nothing is left to travel beyond the agent's own stopping distance. This is
    /// what lets `when me arrives at &lt;thing&gt;` fire when a collider (or a `by &lt;n&gt;`
    /// stand-off) parked the body short of the waypoint's pivot, where raw distance never would.
    /// </summary>
    private static bool AgentHasPath(GameObject actor)
    {
        NavMeshAgent agent = actor != null ? actor.GetComponent<NavMeshAgent>() : null;
        return agent != null && agent.hasPath;
    }

    private static bool AgentFinishedWalk(GameObject actor)
    {
        NavMeshAgent agent = actor != null ? actor.GetComponent<NavMeshAgent>() : null;
        if (agent == null)
            return false;
        // A route the mesh refutes never walked anywhere, so it is `when path blocked`, not arrival.
        if (agent.pathStatus == NavMeshPathStatus.PathInvalid)
            return false;
        if (agent.pathPending)
            return false;
        if (!agent.hasPath)
            return true;
        return agent.remainingDistance <= Math.Max(agent.stoppingDistance, 0.05f);
    }

    /// <summary>The names `when me arrives at …` matches: the actor's own name, or any actor
    /// tagged Player for `nearest player` / `player` (Flax's <c>NameMatches</c>).</summary>
    private bool ArrivalMatches(string name, object candidate)
    {
        if (string.Equals(name, "nearest player", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "player", StringComparison.OrdinalIgnoreCase))
            return World.HasTag(candidate, "Player");
        return string.Equals(name, World.NameOf(candidate), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Drops the arrival contact for a target the body already stands on, so a new `goto` to the
    /// same waypoint fires `when me arrives at …` again (Flax's <c>ClearArrivalContact</c>).
    /// </summary>
    private static void ClearArrivalContact(SheetInstance sheet, GameObject target)
    {
        if (sheet == null || target == null || sheet.Actor == null || sheet.ArrivalContacts == null)
            return;
        Vector3 a = sheet.Actor.transform.position;
        Vector3 b = target.transform.position;
        double dx = a.x - b.x;
        double dz = a.z - b.z;
        if (Math.Sqrt(dx * dx + dz * dz) > ArrivalSlack)
            return;
        for (int i = 0; i < sheet.ArrivalContacts.Length; i++)
            sheet.ArrivalContacts[i]?.Remove(target);
    }

    /// <summary>
    /// `when resources change` (13.7b): one comparison per tick over the signature of every
    /// declared resource, so a tick in which two of them moved fires the event once. The first
    /// tick only records the baseline, exactly as Flax's <c>TickResourceChanges</c> does — loading
    /// a scene with a stockpile already set is not a change.
    /// </summary>
    private bool PollResourceChanges(SheetInstance sheet, int index)
    {
        string signature = ResourceManager.Snapshot(sheet.Variables);
        WatchState state = sheet.Watch[index];
        bool fired = state.HasValue && !string.Equals(state.LastText, signature, StringComparison.Ordinal);
        state.LastText = signature;
        state.HasValue = true;
        return fired;
    }

    private bool PollWatch(SheetInstance sheet, int index, TriggerDescriptor trigger, EventContext context)
    {
        ValueBox current = context.Read(new VariableValue { Owner = trigger.WatchOwner, Name = trigger.WatchName });
        double value = current.AsNumber();
        WatchState state = sheet.Watch[index];
        bool fired;
        if (trigger.Kind == TriggerKind.VarBecomes || trigger.Kind == TriggerKind.VarBecomesNot)
        {
            fired = BecomesFires(trigger.Kind == TriggerKind.VarBecomesNot,
                state.HasValue, state.LastValue, value, trigger.Threshold);
        }
        else
        {
            fired = state.HasValue && value != state.LastValue;
        }
        state.LastValue = value;
        state.HasValue = true;
        return fired;
    }

    /// <summary>
    /// The two `becomes` edges, kept in one place so the harness can test the rule. `becomes
    /// &lt;v&gt;` fires on the tick the value arrives at v — the first tick counts, so a flag that is
    /// already set when the scene loads still fires once, as Flax's poll does. `becomes not
    /// &lt;v&gt;` is the mirror: it fires on the tick the value leaves v, and a first tick that is
    /// already away from v only records the baseline.
    /// </summary>
    public static bool BecomesFires(bool not, bool hasValue, double last, double value, double target)
    {
        if (not)
            return hasValue && last == target && value != target;
        return value == target && (!hasValue || last != target);
    }

    private bool Matches(SheetInstance sheet, TriggerDescriptor trigger, PushSignal signal)
    {
        if (signal == null || trigger.Kind != signal.Kind)
            return false;
        switch (trigger.Kind)
        {
            case TriggerKind.SceneStart:
            case TriggerKind.GameStart:
            case TriggerKind.Appears:
                break;
            case TriggerKind.KeyPressed:
            case TriggerKind.KeyReleased:
                if (!string.Equals(trigger.Key, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.MessageArrives:
                // `"damage <amount>"` matches any message of that shape and captures its numbers
                // when the body runs; a slot-less name stays an exact compare (38a).
                if (trigger.MessagePattern)
                {
                    if (!MessagePattern.TryMatch(trigger.RequireName, signal.Name, out _))
                        return false;
                    break;
                }
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.LiftOff:
            case TriggerKind.Lands:
            case TriggerKind.BuildingDestroyed:
            {
                // `when <building> lifts off` / `lands` / `is destroyed`: `me`/`my` is this
                // sheet's own actor (the
                // push carries it in `Other`); anything else names the building template, and the
                // actor's own name is accepted too, as `when <building> is placed` does (62b).
                bool mine = string.IsNullOrEmpty(trigger.RequireName) ||
                            string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
                if (mine)
                {
                    if (!ReferenceEquals(sheet.Actor, signal.Other))
                        return false;
                    break;
                }
                if (string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    break;
                GameObject lifted = signal.Other as GameObject;
                if (lifted == null ||
                    !string.Equals(trigger.RequireName, World.NameOf(lifted), System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.TweenEnds:
                // `when tween <thing> ends` names the tweened actor.
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SelfTestEnds:
                break;
            case TriggerKind.AreaRevealed:
            case TriggerKind.AreaHidden:
                break;
            case TriggerKind.EntersFog:
            {
                // `when me enters fog` is this sheet's own actor; anything else names a unit.
                if (string.IsNullOrEmpty(trigger.RequireName))
                    break;
                if (string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase))
                {
                    if (!ReferenceEquals(sheet.Actor, signal.Other))
                        return false;
                    break;
                }
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.StateIs:
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.TextFinishes:
                if (!string.IsNullOrEmpty(trigger.RequireName) && !string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.Equipped:
            case TriggerKind.Unequipped:
            case TriggerKind.Dropped:
                // Item-sheet edges (F9 remainder): routed only to sheets using this item's
                // source (see RaiseEquipEdge), so the push itself is the match. Trigger
                // conditions still evaluate below, with the wearer as `me`.
                break;
            case TriggerKind.Clicked:
            case TriggerKind.ButtonPressed:
            case TriggerKind.ButtonReleased:
            {
                // UI click edges (Task 32c-2): `me`/`my` is this sheet's own button (the push
                // carries it in `Other`); anything else names the button. The 3D `is clicked`
                // poll in PollTriggers keeps serving collider actors and never comes here.
                bool mine = string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
                if (mine)
                {
                    var otherActor = signal.Other as GameObject;
                    if (otherActor == null || otherActor != sheet.Actor)
                        return false;
                }
                else if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.GridSlotClicked:
                // Slot 0 is the wildcard (`when any slot ...`): any cell of the grid matches.
                if (trigger.Slot != 0 && trigger.Slot != signal.Slot)
                    return false;
                if (!string.IsNullOrEmpty(trigger.Grid) && !string.Equals(trigger.Grid, signal.Grid, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.RowClicked:
                if (trigger.Row != signal.Row)
                    return false;
                if (!string.IsNullOrEmpty(trigger.List) && !string.Equals(trigger.List, signal.List, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.DialogueEnds:
                break;
            case TriggerKind.BagChanges:
                break;
            case TriggerKind.Selected:
            case TriggerKind.Deselected:
            {
                // `when me is selected` names this sheet's own actor; anything else names an actor.
                bool mine = string.Equals(trigger.RequireName, "me", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(trigger.RequireName, "my", System.StringComparison.OrdinalIgnoreCase);
                if (mine)
                {
                    var otherActor = signal.Other as GameObject;
                    if (otherActor == null || otherActor != sheet.Actor)
                        return false;
                }
                else if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            }
            case TriggerKind.SelectionChanged:
                break;
            case TriggerKind.AimPicked:
                // `when my aim picks a target` names no ability, so any pick matches; the ability
                // rides in `name` for a sheet that wants to branch on it.
                break;
            case TriggerKind.ControlGroupPressed:
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.AnimStarts:
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SkillLearned:
                // `when skill learned "Fire Mastery"` names the skill the point bought (39b).
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.SkillsReset:
                break;
            // `when objective "<id>" is completed` / `... is failed` (task 41): each edge has its
            // own kind, and the id matches ignoring case, spaces and punctuation. `when all
            // objectives are completed` has no name, so the push itself is the match.
            case TriggerKind.ObjectiveCompleted:
            case TriggerKind.ObjectiveFailed:
                if (!Quests.SameId(trigger.RequireName, signal.Name))
                    return false;
                break;
            case TriggerKind.AllObjectivesCompleted:
                break;
            case TriggerKind.CastFailed:
                // `when cast fails "Fireball"` names the spell the refusal carried (38e).
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.BuffStarts:
            case TriggerKind.BuffEnds:
                // `when buff "stim" starts` names the buff; the push already reached only the
                // buffed actor's sheet, so nothing else is filtered (38c).
                if (!string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.OrderStarts:
            case TriggerKind.OrderCompletes:
                // `when order completes` names no order and answers every one; `when attack-move
                // order completes` filters on the canonical name the push carries. `when queued
                // order starts` names none either, so it answers a promoted order and a freshly
                // issued one alike.
                if (!string.IsNullOrEmpty(trigger.RequireName) &&
                    !string.Equals(trigger.RequireName, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.BuildingPlaced:
            case TriggerKind.ConstructionCompleted:
                // `when construction completes` names no building and answers any; the named form
                // compares the template the building was placed from (its scene name carries a
                // clone suffix, so the template is the name a sheet writes), and `me`/`my` means
                // the sheet's own actor.
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet) &&
                    !string.Equals(trigger.RequireName, World.NameOf(signal.Other), System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.TrainingStarted:
            case TriggerKind.TrainingFinished:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                if (!string.IsNullOrEmpty(trigger.RequireUnit) &&
                    !string.Equals(trigger.RequireUnit, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.ProductionQueueEmpty:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                break;
            case TriggerKind.ResearchStarted:
            case TriggerKind.ResearchFinished:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                if (!string.IsNullOrEmpty(trigger.RequireUnit) &&
                    !string.Equals(trigger.RequireUnit, signal.Name, System.StringComparison.OrdinalIgnoreCase))
                    return false;
                break;
            case TriggerKind.ResearchQueueEmpty:
                if (!BuildingEdgeMatches(trigger.RequireName, signal, sheet))
                    return false;
                break;
            default:
                return false;
        }
        var context = new EventContext
        {
            Me = signal.MeOverride as GameObject ?? sheet.Actor,
            Other = signal.Other,
            Runtime = this,
            Sheet = sheet,
        };
        return ExtraConditionsPass(trigger, context);
    }

    /// <summary>
    /// Whether a construction/production edge answers the building a trigger names (13.7d): an
    /// unnamed trigger answers every building, `me` / `my` answers only the sheet's own actor, and
    /// anything else matches the template the building was placed from. The clone's scene name
    /// carries a suffix, so the template name the push carries is what a sheet writes.
    /// </summary>
    private static bool BuildingEdgeMatches(string written, PushSignal signal, SheetInstance sheet)
    {
        if (string.IsNullOrEmpty(written))
            return true;
        bool mine = string.Equals(written, "me", System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(written, "my", System.StringComparison.OrdinalIgnoreCase);
        if (mine)
            return sheet != null && ReferenceEquals(signal.Other, sheet.Actor);
        return string.Equals(written, signal.Material, System.StringComparison.OrdinalIgnoreCase);
    }

    private static bool ExtraConditionsPass(TriggerDescriptor trigger, EventContext context)
    {
        for (int i = 0; i < trigger.ExtraConditions.Count; i++)
        {
            if (!Conditions.Evaluate(trigger.ExtraConditions[i], context))
                return false;
        }
        return true;
    }

    public void SendMessage(string name, string toName)
    {
        SendMessage(name, toName, null);
    }

    /// <summary>
    /// Raises <c>message "&lt;name&gt;"</c> on the sheets of the matching actors. The
    /// <paramref name="sender"/> rides along as `other`, so a receiving sheet can read
    /// `other's damage` — a bullet's hit carries the number its weapon stamped on it (Task 38g).
    /// </summary>
    public void SendMessage(string name, string toName, GameObject sender)
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            if (!string.IsNullOrEmpty(toName) && !string.Equals(sheet.Actor.name, toName, System.StringComparison.OrdinalIgnoreCase))
                continue;
            // A bullet's `send message "damage" to other` is a hit too, so the death it causes
            // credits the shooter (38a). `RaisePush` notes the verb's own message.
            if (IsDamageMessage(name))
                NoteDamage(sheet.Actor, sender);
            sheet.PushQueue.Enqueue(new PushSignal
            {
                Kind = TriggerKind.MessageArrives,
                Name = name,
                Other = sender,
            });
        }
    }

    /// <summary>
    /// Resolves a `send message … to <target>` into the sheet name to deliver to, or false when the
    /// target names a player with no body — a private message must not fall through to a broadcast
    /// (13.7g). An empty target means "everyone", which is also how `to all players` reads.
    /// </summary>
    private bool TryResolveMessageTarget(EventContext context, string to, out string toName)
    {
        toName = "";
        switch (Players.TargetKind(to, out int number))
        {
            case PlayerTargetKind.Broadcast:
                return true;
            case PlayerTargetKind.Other:
                // `send message "damage" to other` — the actor the trigger matched, so a touch or a
                // sighting can answer whoever it was without naming them (Task 38g).
                toName = context.Other != null ? World.NameOf(context.Other) : "";
                return true;
            case PlayerTargetKind.Nearest:
            {
                GameObject nearest = null;
                float best = float.MaxValue;
                Vector3 me = context.Me != null ? context.Me.transform.position : Vector3.zero;
                for (int id = 1; id <= Players.MaxPlayers; id++)
                {
                    GameObject actor = PlayerActor(id);
                    if (actor == null || actor == context.Me)
                        continue;
                    float d = (actor.transform.position - me).magnitude;
                    if (d < best)
                    {
                        best = d;
                        nearest = actor;
                    }
                }
                if (nearest == null)
                {
                    if (warnedActions.Add("message-nearest"))
                        Debug.Log("EventRuntime: `send message … to nearest player` found no other player in the scene, so nothing was sent.");
                    return false;
                }
                toName = nearest.name;
                return true;
            }
            case PlayerTargetKind.Player:
            {
                GameObject actor = PlayerActor(number);
                if (actor == null)
                {
                    if (warnedActions.Add("message-player:" + number))
                        Debug.Log("EventRuntime: player " + number + " has no body in the scene (an actor named \"" +
                                  Players.ActorName(number) + "\"), so nothing was sent.");
                    return false;
                }
                toName = actor.name;
                return true;
            }
            default:
                toName = to;
                return true;
        }
    }

    /// <summary>Keys seen down on the last poll, for <see cref="PollKeyEdges"/>'s own edge
    /// detection: Misty's native down-edge can span more than one poll (event-boundary
    /// timing), which enqueued a key trigger twice for one physical press — two random
    /// items from one Space tap. Tracking the transition here makes one press one event,
    /// whatever the native edge does.</summary>
    private readonly HashSet<string> keysDown = new HashSet<string>();

    public void PollKeyEdges()
    {
        var keys = new HashSet<string>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            if (!Alive(Sheets[s]))
                continue;
            var triggers = Sheets[s].Triggers;
            for (int i = 0; i < triggers.Count; i++)
            {
                if (triggers[i].Kind == TriggerKind.KeyPressed || triggers[i].Kind == TriggerKind.KeyReleased)
                    keys.Add(triggers[i].Key);
            }
        }
        foreach (string key in keys)
        {
            KeyCode code;
            if (!KeyNames.TryNormalize(key, out code))
                continue;
            bool down = Input.GetKey(code);
            bool wasDown = keysDown.Contains(key);
            if (down && !wasDown)
                EnqueueKey(key, TriggerKind.KeyPressed);
            else if (!down && wasDown)
                EnqueueKey(key, TriggerKind.KeyReleased);
            if (down)
                keysDown.Add(key);
            else
                keysDown.Remove(key);
        }
        // A key whose last trigger sheet hid or died mid-hold must not stick in keysDown:
        // a later sheet binding the same key would otherwise miss its first press edge.
        keysDown.IntersectWith(keys);
    }

    private void EnqueueKey(string key, TriggerKind kind)
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            var triggers = sheet.Triggers;
            for (int i = 0; i < triggers.Count; i++)
            {
                if (triggers[i].Kind == kind && string.Equals(triggers[i].Key, key, System.StringComparison.OrdinalIgnoreCase))
                {
                    sheet.PushQueue.Enqueue(new PushSignal { Kind = kind, Name = key });
                    break;
                }
            }
        }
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
        }
        var context = new EventContext
        {
            Me = (signal != null ? signal.MeOverride as GameObject : null) ?? sheet.Actor,
            Other = signal != null ? signal.Other : null,
            Runtime = this,
            Sheet = sheet,
            DamageApplied = signal != null && signal.DamageApplied,
            CarriedDamage = signal != null ? signal.CarriedDamage : 0,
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

    private bool RunBody(SheetInstance sheet, int eventIndex, List<BodyLineNode> body, int startIndex, bool gate, bool conditionGate, EventContext context)
    {
        for (int i = startIndex; i < body.Count; i++)
        {
            BodyLineNode line = body[i];
            if (line.IsCondition)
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
                conditionGate = result;
                gate = conditionGate;
                if (line.Body != null && RunBody(sheet, eventIndex, line.Body, 0, gate, conditionGate, context))
                    return true;
                continue;
            }
            if (line.IsOtherwise)
            {
                gate = !conditionGate;
                if (line.Body != null && RunBody(sheet, eventIndex, line.Body, 0, gate, conditionGate, context))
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
            return false;
        }
        if (statement is PlayVoiceNode playVoice)
        {
            string value = ValueEvaluator.Evaluate(playVoice.Value, context.Resolve).AsText();
            PlayVoice(context, value);
            return false;
        }
        if (statement is AddBacklogNode backlog)
        {
            string value = ValueEvaluator.Evaluate(backlog.Value, context.Resolve).AsText();
            Debug.Log("EventManager: backlog += " + value);
            return false;
        }
        if (statement is SetPortraitNode portrait)
        {
            SetTextOfActor(portrait.Thing, portrait.Sprite);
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
                });
                return true;
            }
            if (spec.Verb == ActionVerb.StopEvent)
                return true;
            Execute(context, spec);
            return false;
        }
        if (warnedActions.Add(statement.GetType().Name))
            Debug.Log("EventRuntime: action not supported yet: " + statement.GetType().Name);
        return false;
    }

    private void Execute(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.Move:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                Vector3 dir = DirVector(spec.Dir);
                // `Move Relative To Camera` (60d): the four planar words follow the view's heading
                // instead of the body's facing, so A/D strafe. Up/down and other words keep the
                // actor-relative answer.
                Camera view = Camera.main;
                if (view != null && MoveRelative(context, go))
                {
                    Vector3 forward = view.transform.forward;
                    if (CameraRelative.TryHeading(forward.x, forward.y, forward.z,
                            out double headingX, out double headingZ) &&
                        CameraRelative.TryResolve(spec.Dir, headingX, headingZ,
                            out double relativeX, out double relativeZ))
                        dir = new Vector3((float)relativeX, 0f, (float)relativeZ);
                }
                // Stance × pace: a crouch halves the pace, a sprint multiplies it (Flax
                // PaceSpeedFactor), so a crouched sprint is 0.5 × 2 and neither word cheats.
                float speedFactor = PaceSpeedFactor(context, go);
                // The pace may be a literal or a value: `move forward speed my BulletSpeed` lets one
                // sheet drive every projectile at the speed its weapon stamped on it (Task 38g).
                double pace = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.Number;
                Vector3 stepTo = go.transform.position + dir * (float)pace * speedFactor * Misty.Time.deltaTime;
                // Terrain (22b): a unit never moves onto ground its own type cannot cross, so a
                // shore stops `move` as it stops an order walk.
                if (TerrainBlocksStep(context.Sheet != null ? context.Sheet.Variables : context.Variables, go, stepTo))
                    break;
                go.transform.position = stepTo;
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`).
                ClearWander(context.Sheet);
                break;
            }
            case ActionVerb.StopMoving:
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`).
                ClearWander(context.Sheet);
                break;
            case ActionVerb.Select:
                ExecuteSelect(context, spec);
                break;
            case ActionVerb.Deselect:
                ExecuteDeselect(context, spec);
                break;
            case ActionVerb.Selected:
                ExecuteOnSelection(context, spec);
                break;
            case ActionVerb.AttackMove:
                StartAttackMoveOrder(context, spec);
                break;
            case ActionVerb.Attack:
                StartAttackOrder(context, spec);
                break;
            case ActionVerb.Gather:
                StartGatherOrder(context, spec);
                break;
            case ActionVerb.Repair:
                StartRepairOrder(context, spec);
                break;
            case ActionVerb.StopOrder:
                StopOrderVerb(context);
                break;
            case ActionVerb.HoldPosition:
                HoldPositionOrder(context);
                break;
            case ActionVerb.AddOrderToQueue:
                AddOrderToQueueVerb(context);
                break;
            case ActionVerb.ClearOrders:
                ClearOrdersVerb(context);
                break;
            case ActionVerb.SetRallyPoint:
                SetRallyPointVerb(context, spec);
                break;
            case ActionVerb.Place:
                ExecutePlace(context, spec);
                break;
            case ActionVerb.Train:
                ExecuteTrain(context, spec);
                break;
            case ActionVerb.CancelBuild:
                ExecuteCancelBuild(context, spec);
                break;
            case ActionVerb.CancelTraining:
                ExecuteCancelTraining(context, spec);
                break;
            case ActionVerb.Research:
                ExecuteResearch(context, spec);
                break;
            case ActionVerb.CancelResearch:
                ExecuteCancelResearch(context, spec);
                break;
            case ActionVerb.LiftOff:
                ExecuteLiftOff(context, spec);
                break;
            case ActionVerb.Land:
                ExecuteLand(context, spec);
                break;
            case ActionVerb.Fly:
                ExecuteFly(context, spec);
                break;
            case ActionVerb.MarkTerrain:
                ExecuteMarkTerrain(context, spec);
                break;
            case ActionVerb.RevealArea:
                ExecuteRevealArea(context, spec);
                break;
            case ActionVerb.HideArea:
                ExecuteHideArea(context, spec);
                break;
            case ActionVerb.SetVisibility:
                ExecuteSetVisibility(context, spec);
                break;
            case ActionVerb.Turn:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                float sign = spec.Dir == "left" ? -1f : 1f;
                go.transform.Rotate(0, sign * (float)spec.Number, 0);
                break;
            }
            case ActionVerb.LookAt:
            case ActionVerb.Face:
            {
                // `look at <thing>` is a one-shot rotation snap; `face <thing>` is the continuous
                // tracker Flax keeps as an ongoing move with `FaceTarget` — the body turns toward
                // the actor every tick, so a `face` replaces whatever `still` was aiming at instead
                // of being overwritten by it. Both flatten the heading, as Flax does: an unflattened
                // LookAt pitches the model over when the target stands at nearly the same height.
                GameObject me = context.Me;
                if (me == null)
                    break;
                bool track = spec.Verb == ActionVerb.Face;
                GameObject lookTarget = null;
                Vector3 target;
                if (string.Equals(spec.Thing, "there", System.StringComparison.OrdinalIgnoreCase))
                {
                    // A clicked point is not something to keep turning toward, so `face there` is a
                    // single snap too.
                    target = World.GroundPoint();
                }
                else
                {
                    lookTarget = ResolveActor(context, spec.Thing);
                    if (lookTarget == null)
                    {
                        if (warnedActions.Add("lookat:" + spec.Thing))
                            Debug.Log("EventRuntime: look at target not found: \"" + spec.Thing + "\"");
                        break;
                    }
                    target = lookTarget.transform.position;
                }
                // The tracker is one slot, not a queue: the word that ran last owns it. A one-shot
                // snap ends it rather than letting an older `face` or `still` turn the body back on
                // the next tick.
                if (context.Sheet != null)
                    context.Sheet.FaceTarget = track && lookTarget != null ? lookTarget : null;
                Vector3 heading = target - me.transform.position;
                heading.y = 0f;
                if (heading.sqrMagnitude > 1e-6f)
                    FaceHeading(me, heading);
                break;
            }
            case ActionVerb.Goto:
            {
                GameObject me = context.Me;
                if (me == null)
                    break;
                Vector3 target;
                GameObject dest = null;
                bool walkThere = string.Equals(spec.Thing, "there", System.StringComparison.OrdinalIgnoreCase);
                if (walkThere)
                {
                    target = World.GroundPoint();
                }
                else
                {
                    // `goto random Waypoint` picks one of the actors with that name and `goto
                    // nearest player` the closest Player — Flax's ThingAt + ResolveThing.
                    dest = ResolveThing(context, spec.Thing);
                    if (dest == null)
                    {
                        if (warnedActions.Add("goto:" + spec.Thing))
                            Debug.Log("EventRuntime: goto target not found: \"" + spec.Thing + "\"");
                        break;
                    }
                    target = dest.transform.position;
                }
                double speed = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number
                    : context.Read(new VariableValue { Owner = "my", Name = "Speed" }).AsNumber();
                if (speed <= 0)
                    speed = 1.0;
                double stop = spec.HasStop ? spec.StopDistance : 0.0;
                // A real move ends the wander and the still park (Flax `Wanderer.Clear`), before the
                // walk is issued so an agent re-enabled below can take the order.
                ClearWander(context.Sheet);
                // A hand-issued `goto` takes the body over from the order queue: the sheet's own
                // script is driving this unit now, so a current order — and anything queued behind
                // it — is dropped rather than reissued next tick, which would walk the body back to
                // the order's destination and complete it on arrival. The order verbs are what keep
                // an order alive while moving; a sheet that wants the queue to survive a walk uses
                // `attack-move`/`gather`/`repair` instead of `goto`.
                ClearOrderWalk(context.Sheet);
                if (Orders.HasOrders(me))
                    Orders.Clear(context.Variables, me);
                StopAgent(me, false);
                SheetInstance walkSheet = context.Sheet;
                if (walkSheet != null)
                {
                    // This walk owns the arrival edge: `when me arrives at there` follows the new
                    // clicked point, and a waypoint the body already stands on is re-armed so
                    // `goto random Waypoint` can arrive there again (Flax's `Remember`).
                    walkSheet.WalkTarget = walkThere ? null : dest;
                    walkSheet.WalkStarted = false;
                    if (walkThere)
                    {
                        walkSheet.ArrivalPoint = target;
                        walkSheet.ArrivalPointSet = true;
                        walkSheet.ArrivedAtPoint = false;
                    }
                    else
                        ClearArrivalContact(walkSheet, dest);
                }
                // `facing forward`: turn onto the heading the walk starts on, now. From here the
                // body's own NavMeshAgent keeps turning it along the path (its `angularSpeed` and
                // `desiredVelocity` are exactly that job) — a per-frame snap from this script was
                // a second writer of the same rotation, so the engine smoothed onto the heading it
                // was steering for while the script snapped onto the lagging travelled one, and
                // the two visibly disagreed through every corner. A body without an agent walks
                // the straight line this verb steps it along, so this one snap is its whole turn.
                if (spec.Facing)
                {
                    Vector3 heading = target - me.transform.position;
                    heading.y = 0f;
                    FaceHeading(me, heading);
                }
                bool walked = World.SetDestination(me, target, speed, stop);
                if (walkSheet != null)
                    walkSheet.WalkUsesAgent = walked;
                if (!walked)
                {
                    if (warnedActions.Add("goto-noagent"))
                        Debug.Log("EventRuntime: goto needs a NavMeshAgent + baked nav mesh on \"" + me.name + "\" — falling back to a straight-line step");
                    Vector3 d = target - me.transform.position;
                    d.y = 0;
                    if (d.magnitude > 0.001f)
                        me.transform.position += d.normalized * (float)speed * Misty.Time.deltaTime;
                }
                break;
            }
            case ActionVerb.Teleport:
            {
                GameObject target = ResolveActor(context, spec.Thing);
                GameObject dest = ResolveActor(context, spec.To);
                if (target != null && dest != null)
                    Warp(SheetForActor(target), target, dest.transform.position);
                break;
            }
            case ActionVerb.Respawn:
            {
                // `respawn at <thing>` (40a, Flax `ActionVerb.Respawn`): the same warp as
                // `teleport`, to the named actor's own place. It does not read the four checkpoint
                // variables — in Flax it never did, and a sheet that wants those reads them itself.
                if (context.Me == null)
                {
                    if (warnedActions.Add("respawn:nome"))
                        Debug.Log("EventRuntime: `respawn` needs to run on an actor's sheet — the global Game sheet has no body to move.");
                    break;
                }
                GameObject at = ResolveActor(context, spec.To);
                if (at == null)
                {
                    if (warnedActions.Add("respawn:" + spec.To))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.To + "\" to respawn at.");
                    break;
                }
                Warp(context.Sheet, context.Me, at.transform.position);
                break;
            }
            case ActionVerb.SaveGame:
            case ActionVerb.Autosave:
                SaveGameWord(spec, context);
                break;
            case ActionVerb.LoadGame:
                LoadGameWord(spec, context);
                break;
            case ActionVerb.DeleteSave:
                DeleteSaveWord(spec);
                break;
            case ActionVerb.SaveCheckpoint:
            {
                // `save checkpoint` (40a, Flax `SaveCheckpoint`): the runtime cannot read a
                // transform, so the bridge takes the pose here and the engine-free half writes it
                // as four per-actor variables. The global Game sheet has no body to remember.
                if (context.Me == null || context.Sheet == null)
                {
                    if (warnedActions.Add("checkpoint:nome"))
                        Debug.Log("EventRuntime: `save checkpoint` needs to run on an actor's sheet — the global Game sheet has no body to remember.");
                    break;
                }
                Vector3 position = context.Me.transform.position;
                Quaternion rotation = context.Me.transform.rotation;
                var pose = new CheckpointPose
                {
                    X = position.x,
                    Y = position.y,
                    Z = position.z,
                    Yaw = Checkpoints.YawOf(rotation.x, rotation.y, rotation.z, rotation.w),
                };
                Checkpoints.Save(context.Sheet.Variables, context.Me, pose);
                break;
            }
            case ActionVerb.Scale:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                {
                    if (warnedActions.Add("scale:" + spec.Thing))
                        Debug.Log("EventRuntime: scale target not found: \"" + spec.Thing + "\"");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("scale-non"))
                        Debug.Log("EventRuntime: scale needs a number — like \"scale 2\" or \"scale Box to 2\"");
                    break;
                }
                go.transform.localScale = Vector3.one * (float)spec.Number;
                break;
            }
            case ActionVerb.Parent:
            {
                GameObject child = ResolveActor(context, spec.Thing);
                GameObject parent = ResolveActor(context, spec.To);
                if (child == null || parent == null)
                {
                    if (warnedActions.Add("parent:" + spec.Thing + "->" + spec.To))
                        Debug.Log("EventRuntime: parent target not found: \"" + spec.Thing + "\" to \"" + spec.To + "\"");
                    break;
                }
                child.transform.parent = parent.transform;
                break;
            }
            case ActionVerb.Unparent:
            {
                GameObject child = ResolveActor(context, spec.Thing);
                if (child == null)
                {
                    if (warnedActions.Add("unparent:" + spec.Thing))
                        Debug.Log("EventRuntime: unparent target not found: \"" + spec.Thing + "\"");
                    break;
                }
                child.transform.parent = null;
                break;
            }
            case ActionVerb.SetTimeScale:
            {
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("timescale-non"))
                        Debug.Log("EventRuntime: set time scale needs a number — like \"set time scale to 0\" (pause) or \"set time scale to 1\" (resume)");
                    break;
                }
                TimeScale = spec.Number;
                if (TimeScale < 0)
                    TimeScale = 0;
                break;
            }
            case ActionVerb.Spawn:
                SpawnAction(context, spec);
                break;
            case ActionVerb.Destroy:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go != null)
                {
                    Misty.Object.Destroy(go);
                    spawnedRoots.Forget(go);
                }
                break;
            }
            case ActionVerb.SendMessage:
                // A target that names one player with no body is nobody: a private message must
                // not turn into a broadcast (13.7g).
                if (TryResolveMessageTarget(context, spec.To, out string messageTarget))
                    SendMessage(spec.Thing, messageTarget, context.Me);
                break;
            case ActionVerb.PlaySound:
            {
                GameObject target;
                if (!string.IsNullOrEmpty(spec.To))
                    target = ResolveActor(context, spec.To);
                else if (!string.IsNullOrEmpty(spec.Thing))
                {
                    target = GameObject.Find(spec.Thing);
                    if (target == null)
                        target = context.Me;
                }
                else
                    target = context.Me;
                if (target == null)
                    break;
                AudioSource source = target.GetComponent<AudioSource>();
                if (source != null)
                {
                    source.volume = soundVolume * masterVolume;
                    source.Play();
                }
                else if (warnedActions.Add("audio:" + spec.Thing))
                    Debug.Log("EventRuntime: no AudioSource on \"" + target.name + "\" for play sound \"" + spec.Thing + "\" — add a sound-bank object named after the clip with an AudioSource + clip");
                RecordSound(spec.Thing, target.transform.position);
                break;
            }
            case ActionVerb.Rebind:
                capturing = true;
                captureTarget = NormalizeBinding(spec.Thing);
                break;
            case ActionVerb.Bind:
            {
                string target = NormalizeBinding(spec.Thing);
                keyBindings[target] = (spec.To ?? "").Trim();
                if (capturing && string.Equals(captureTarget, target, StringComparison.OrdinalIgnoreCase))
                    capturing = false;
                bindingsVersion++;
                break;
            }
            case ActionVerb.SaveBindings:
            {
                var sb = new System.Text.StringBuilder();
                foreach (var kv in keyBindings)
                {
                    if (sb.Length > 0)
                        sb.Append('\n');
                    sb.Append(kv.Key).Append('=').Append(kv.Value);
                }
                PlayerPrefs.SetString("eventmanager.bindings", sb.ToString());
                PlayerPrefs.Save();
                break;
            }
            case ActionVerb.LoadBindings:
            {
                keyBindings.Clear();
                string raw = PlayerPrefs.GetString("eventmanager.bindings", "");
                foreach (string line in raw.Split('\n'))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0)
                        keyBindings[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
                if (keyBindings.Count > 0)
                    bindingsVersion++;
                break;
            }
            case ActionVerb.EnemyType:
            {
                string typeName = (string.IsNullOrEmpty(spec.Thing) || spec.Thing == "my")
                    ? (context.Me != null ? context.Me.name : "")
                    : spec.Thing;
                // The type copies its stats onto the actor (`my Speed`, `my Health`, `my Hostile` …)
                // and writes canonical `my Type` (Flax EnemyTypes.Apply). An unknown type writes
                // nothing, as in Flax, and says which names do exist.
                if (!EnemyTypes.Apply(context, typeName) && warnedEnemyTypes.Add(typeName))
                {
                    Debug.Log("EventRuntime: no enemy type \"" + typeName +
                              "\" — known types: " + EnemyTypes.KnownTypeNames() + " (nothing was written)");
                }
                break;
            }
            case ActionVerb.NextLevel:
                levelCompletedVersion++;
                break;
            case ActionVerb.PlayerJoins:
            {
                PlayerState ps = Player((int)spec.Number);
                // The sheet that declares a join is that player's body when the scene has no
                // actor named `Player<n>` (13.7g).
                if (ps.Actor == null && context.Me != null)
                    ps.Actor = context.Me;
                if (!ps.Joined)
                {
                    ps.Joined = true;
                    ps.JoinVersion++;
                }
                break;
            }
            case ActionVerb.PlayerDies:
            {
                PlayerState ps = Player((int)spec.Number);
                if (!ps.Dead)
                {
                    ps.Dead = true;
                    ps.DeathVersion++;
                }
                if (AllJoinedPlayersDead())
                    allPlayersDeadVersion++;
                break;
            }
            case ActionVerb.PlayerKills:
            {
                PlayerState killer = Player((int)spec.Number);
                int victimId;
                if (int.TryParse(spec.To, out victimId))
                {
                    PlayerState victim = Player(victimId);
                    if (!victim.Dead)
                    {
                        victim.Dead = true;
                        victim.DeathVersion++;
                    }
                }
                killer.KillVersion++;
                killer.Score++;
                // `Player1 Score` / `Player1 Kills` read back what this action just counted
                // (13.7f): the number a sheet reads is the one the counter holds.
                EventVariables playerVariables = context.Sheet != null ? context.Sheet.Variables : null;
                Players.Write(playerVariables, killer.Id, "Score", killer.Score);
                Players.Write(playerVariables, killer.Id, "Kills",
                    Players.Read(playerVariables, killer.Id, "Kills") + 1);
                if (AllJoinedPlayersDead())
                    allPlayersDeadVersion++;
                break;
            }
            case ActionVerb.PlayMusic:
            case ActionVerb.LoopMusic:
            {
                string name = spec.Random ? PickRandom(spec.Thing) : spec.Thing;
                if (string.IsNullOrEmpty(name))
                {
                    if (warnedActions.Add("music-noname"))
                        Debug.Log("EventRuntime: play music needs a clip name — like \"play music \\\"theme\\\"\"");
                    break;
                }
                GameObject go = GameObject.Find(name);
                AudioSource source = go != null ? go.GetComponent<AudioSource>() : null;
                if (source == null)
                {
                    if (warnedActions.Add("music:" + name))
                        Debug.Log("EventRuntime: no AudioSource on \"" + name + "\" for play music — add a music-bank object named after the clip with an AudioSource + clip (loop)");
                    break;
                }
                if (currentMusic != null && currentMusic != source)
                    currentMusic.Stop();
                source.loop = true;
                source.volume = musicVolume * masterVolume;
                source.Play();
                currentMusic = source;
                break;
            }
            case ActionVerb.StopSound:
            {
                GameObject go = GameObject.Find(spec.Thing);
                AudioSource src = go != null ? go.GetComponent<AudioSource>() : null;
                if (src != null)
                    src.Stop();
                break;
            }
            case ActionVerb.StopMusic:
                if (currentMusic != null)
                {
                    currentMusic.Stop();
                    currentMusic = null;
                }
                musicFading = false;
                musicDucked = false;
                break;
            case ActionVerb.FadeMusic:
                if (currentMusic != null)
                {
                    musicFadeStart = currentMusic.volume;
                    musicFadeTarget = spec.HasNumber ? (float)spec.Number : 0f;
                    musicFadeDuration = (float)spec.Duration;
                    musicFadeElapsed = 0f;
                    musicFading = true;
                    musicDucked = false;
                }
                break;
            case ActionVerb.DuckMusic:
                if (currentMusic != null)
                {
                    musicDuckAmount = spec.HasNumber ? (float)spec.Number : 0f;
                    musicDuckRestoreAt = Misty.Time.time + (float)spec.Duration;
                    musicDucked = true;
                    musicFading = false;
                }
                break;
            case ActionVerb.SetVolume:
                if (spec.Thing == "music")
                {
                    musicVolume = spec.HasNumber ? (float)spec.Number : 1f;
                    musicFading = false;
                }
                else if (spec.Thing == "sound")
                    soundVolume = spec.HasNumber ? (float)spec.Number : 1f;
                else
                    masterVolume = spec.HasNumber ? (float)spec.Number : 1f;
                break;
            case ActionVerb.Jump:
            {
                if (context.Me == null)
                    break;
                // Refused while a take-off is already in flight — that is what keeps a held key
                // from chaining jumps. `jump again` is the counted exception: it passes only
                // while the actor's `my Jumps` still has one left (Flax PhysicsMovement.CanJump).
                SheetInstance sheet = context.Sheet;
                bool grounded = !IsAirborne(context);
                if (grounded)
                    sheet.JumpsSpent = 0;
                int jumpsLeft = Math.Max(0, ConfiguredJumps(context) - sheet.JumpsSpent);
                if (!grounded && !(spec.Again && jumpsLeft > 0))
                    break;
                sheet.JumpsSpent++;
                TakeOff(context, TakeOffStrength(context, spec), 0.0, 0.0);
                break;
            }
            case ActionVerb.WallJump:
            {
                if (context.Me == null)
                    break;
                double headingX, headingZ;
                bool wall = World.IsTouchingWall(context.Me, out headingX, out headingZ);
                // Flax `PhysicsMovement.CanWallJump`: refused on the ground (that is a plain
                // `jump`) and refused with no wall in reach — it is the spring back off a wall
                // the actor is falling past, pushing away from it rather than into it.
                if (!wall || !IsAirborne(context))
                    break;
                TakeOff(context, TakeOffStrength(context, spec), headingX * WallJumpPush, headingZ * WallJumpPush);
                break;
            }
            case ActionVerb.Bounce:
            {
                // Flax `BounceProjectile`: reflect the heading off whatever is just ahead and keep
                // flying. A `my Bounce` bullet calls this on contact; nothing here gates on air.
                if (context.Me == null)
                    break;
                GameObject me = context.Me;
                Vector3 forward = me.transform.forward;
                double dirX = forward.x, dirZ = forward.z;
                double length = Math.Sqrt(dirX * dirX + dirZ * dirZ);
                if (length < 1e-6)
                {
                    dirX = 0.0;
                    dirZ = 1.0;
                    length = 1.0;
                }
                dirX /= length;
                dirZ /= length;
                double normalX = -dirX, normalZ = -dirZ;
                if (Physics.Raycast(me.transform.position, new Vector3((float)dirX, 0f, (float)dirZ),
                        out RaycastHit hit, BounceProbe))
                {
                    Transform hitTransform = hit.transform;
                    if (hitTransform == null || hitTransform.gameObject != me)
                    {
                        normalX = hit.normal.x;
                        normalZ = hit.normal.z;
                    }
                }
                BulletMath.Reflect(dirX, dirZ, normalX, normalZ, out double outX, out double outZ);
                double yaw = Math.Atan2(outX, outZ) * 180.0 / Math.PI;
                me.transform.eulerAngles = new Vector3(0f, (float)yaw, 0f);
                me.transform.position += new Vector3((float)(outX * BounceStep), 0f, (float)(outZ * BounceStep));
                break;
            }
            case ActionVerb.Explode:
            {
                // Flax `ExplodeProjectile`: the blast where this projectile stopped. The Explosion
                // actor shows it, the sound bus carries it, every sheet in the radius takes a
                // "damage" message whose sender is the projectile (so `other's damage` reads the
                // real number), and the projectile removes itself.
                if (context.Me == null)
                    break;
                GameObject me = context.Me;
                double blast = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : context.ReadMy("blast").AsNumber();
                if (blast <= 0)
                    blast = DefaultBlast;
                Vector3 at = me.transform.position;
                GameObject template = GameObject.Find("Explosion");
                if (template != null)
                {
                    GameObject blastClone = Misty.Object.Instantiate(template, at, me.transform.rotation);
                    MarkSpawnedRoot(blastClone, "Explosion", SaveSpawned.KindClone);
                }
                EmitShotSound("explosion", at);
                for (int s = 0; s < Sheets.Count; s++)
                {
                    SheetInstance other = Sheets[s];
                    if (!Alive(other) || other.Actor == null || other.Actor == me)
                        continue;
                    // Don't chain-react through the rest of a spread or other projectiles.
                    if (context.Sheet.Variables != null &&
                        context.Sheet.Variables.HasLocal(other.Actor, "BulletSpeed"))
                        continue;
                    if (World.Distance(me, other.Actor) > blast)
                        continue;
                    other.PushQueue.Enqueue(new PushSignal
                    {
                        Kind = TriggerKind.MessageArrives,
                        Name = "damage",
                        Other = me,
                    });
                }
                Misty.Object.Destroy(me);
                spawnedRoots.Forget(me);
                break;
            }
            case ActionVerb.Crouch:
                SetCrouch(context, true);
                break;
            case ActionVerb.Stand:
                SetCrouch(context, false);
                break;
            case ActionVerb.ToggleCrouch:
                SetCrouch(context, context.Sheet == null || !context.Sheet.Crouched);
                break;
            case ActionVerb.Sprint:
                SetPace(context, true);
                break;
            case ActionVerb.Walk:
                SetPace(context, false);
                break;
            case ActionVerb.ToggleSprint:
                SetPace(context, context.Sheet == null || !context.Sheet.Sprinting);
                break;
            case ActionVerb.Push:
            {
                // `push <thing> <direction> [strength <value>] [for <s> seconds]` — the direction is
                // the target's, the strength defaults to Flax's nudge, and `for` keeps the shove
                // going so a knockback is visible instead of a single frame.
                GameObject target = ResolveActor(context, spec.Thing);
                if (target == null)
                {
                    if (warnedActions.Add("push:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to push.");
                    break;
                }
                double strength = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : PushDefaultStrength;
                ApplyPush(target, spec.Dir, strength, Misty.Time.deltaTime);
                if (spec.Duration > 0.0)
                {
                    // A second push on the same body replaces the first, so re-triggering a hit
                    // cannot stack two shoves.
                    for (int i = pushes.Count - 1; i >= 0; i--)
                        if (ReferenceEquals(pushes[i].Target, target))
                            pushes.RemoveAt(i);
                    pushes.Add(new OngoingPush
                    {
                        Target = target,
                        Dir = spec.Dir,
                        Strength = strength,
                        Remaining = spec.Duration,
                    });
                }
                break;
            }
            case ActionVerb.Climb:
            {
                // `climb <thing>` / `climb down <thing>` (Flax `StartClimb`): take hold of a ladder
                // and own the body — X/Z pinned to it, Y driven — until `stop climbing` or the end of
                // the ladder's span. A second `climb` replaces the first, as Flax's table does.
                if (context.Sheet == null || context.Me == null)
                {
                    if (warnedActions.Add("climb:nome"))
                        Debug.Log("EventRuntime: climb needs to run on an actor's sheet — the global Game sheet has nothing to climb with.");
                    break;
                }
                GameObject ladder = ResolveActor(context, spec.Thing);
                if (ladder == null)
                {
                    if (warnedActions.Add("climb:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find the ladder \"" + spec.Thing + "\" to climb.");
                    break;
                }
                double climbSpeed = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : Climb.DefaultSpeed;
                float ladderY = ladder.transform.position.y;
                context.Sheet.Climb = new ClimbState
                {
                    Ladder = ladder,
                    Speed = Climb.Pace(climbSpeed),
                    Direction = spec.Dir == "down" ? -1 : 1,
                    Bottom = ladderY,
                    Top = ladderY + Climb.Height(LocalNumber(context, Climb.HeightVariable, 0.0)),
                };
                // The climb owns X/Z and drives Y, so a wander leg would fight it for the body.
                ClearWander(context.Sheet);
                break;
            }
            case ActionVerb.StopClimbing:
                StopClimb(context.Sheet);
                break;
            case ActionVerb.Grab:
            {
                // `grab <thing>` (Flax `PhysicsGrab.Grab`): hold a dynamic body in front of the acting
                // actor until `stop grabbing`, until it is torn past `my GrabBreak`, or until one of
                // the pair leaves the scene. Every refusal warns once and changes nothing.
                if (context.Sheet == null || context.Me == null)
                {
                    if (warnedActions.Add("grab:nome"))
                        Debug.Log("EventRuntime: grab needs to run on an actor's sheet — the global Game sheet has no body to hold with.");
                    break;
                }
                GameObject held = ResolveActor(context, spec.Thing);
                if (held == null)
                {
                    if (warnedActions.Add("grab:" + spec.Thing))
                        Debug.Log("EventRuntime: I couldn't find \"" + spec.Thing + "\" to grab.");
                    break;
                }
                if (ReferenceEquals(held, context.Me))
                {
                    if (warnedActions.Add("grab:self"))
                        Debug.Log("EventRuntime: \"" + context.Me.name + "\" can't grab itself.");
                    break;
                }
                Rigidbody body = held.GetComponent<Rigidbody>();
                if (body == null)
                {
                    if (warnedActions.Add("grab:nobody:" + held.name))
                        Debug.Log("EventRuntime: \"" + held.name + "\" isn't a physics body — grab a crate, not a wall (it needs a Rigidbody).");
                    break;
                }
                if (body.isKinematic)
                {
                    if (warnedActions.Add("grab:kinematic:" + held.name))
                        Debug.Log("EventRuntime: \"" + held.name + "\" is kinematic, so no force moves it — clear Is Kinematic on its Rigidbody to grab it.");
                    break;
                }
                SheetInstance holder = HolderOf(body);
                if (holder != null && holder.Actor != context.Me)
                {
                    string who = holder.Actor != null ? holder.Actor.name : "another actor";
                    if (warnedActions.Add("grab:taken:" + held.name))
                        Debug.Log("EventRuntime: \"" + held.name + "\" is already held by \"" + who + "\".");
                    break;
                }
                // One body at a time, the way Flax replaces a hold: the old one is released first.
                StopGrab(context.Sheet);
                context.Sheet.Grab = new GrabState
                {
                    Target = held,
                    Body = body,
                    Distance = GrabSpring.PositiveOr(
                        LocalNumber(context, GrabSpring.DistanceVariable, 0.0), GrabSpring.DefaultDistance),
                    Break = GrabSpring.PositiveOr(
                        LocalNumber(context, GrabSpring.BreakVariable, 0.0), GrabSpring.DefaultBreak),
                    Strength = GrabSpring.DefaultStrength,
                    Damping = GrabSpring.DefaultDamping,
                };
                WriteMirror(context, GrabSpring.Variable, ValueBox.OfText(held.name));
                // A held body is the actor's business now: a wander leg would walk it out of reach.
                ClearWander(context.Sheet);
                break;
            }
            case ActionVerb.StopGrab:
                StopGrab(context.Sheet);
                break;
            case ActionVerb.Wander:
            {
                // `wander speed <n> [duration <s>]` (Flax `ActionVerb.Wander`): start a leg; the
                // walking is one tick at a time in TickWander.
                GameObject me = context.Me;
                if (me == null || context.Sheet == null)
                {
                    if (warnedActions.Add("wander:nome"))
                        Debug.Log("EventRuntime: wander needs to run on an actor's sheet — the global Game sheet has no body to walk.");
                    break;
                }
                double speed = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : Wanderer.DefaultSpeed;
                context.Sheet.Wander = Wanderer.Start(speed, spec.Duration);
                // A wander is a real move, so it ends `still` — and it drops any `goto` still in
                // progress, or the agent would keep walking to the old destination under the wander.
                context.Sheet.Still = false;
                context.Sheet.FaceTarget = null;
                StopAgent(me, false);
                break;
            }
            case ActionVerb.Still:
            {
                // `still` (Flax `ActionVerb.Still`): stop wandering, halt any walk, and keep facing the
                // nearest Player — an explicit `face Player` later just replaces this tracker.
                GameObject me = context.Me;
                if (me == null || context.Sheet == null)
                {
                    if (warnedActions.Add("still:nome"))
                        Debug.Log("EventRuntime: still needs to run on an actor's sheet — the global Game sheet has no body to park.");
                    break;
                }
                context.Sheet.Wander = null;
                context.Sheet.Still = true;
                context.Sheet.FaceTarget = NearestPlayer(me);
                StopAgent(me, true);
                break;
            }
            case ActionVerb.PlayAnimation:
            {
                GameObject target = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
                if (target == null)
                {
                    if (warnedActions.Add("animtarget:" + spec.To))
                        Debug.Log("EventRuntime: play anim target not found: \"" + spec.To + "\"");
                    break;
                }
                Animator animator = target.GetComponent<Animator>();
                if (animator != null)
                {
                    animator.Play(spec.Thing, -1, 0f);
                    Debug.Log("EventRuntime: play anim \"" + spec.Thing + "\" on " + target.name);
                    // Follow the play so `when anim "<name>" ends` / `reaches <n>%` / `hits` can
                    // answer it, and raise the `starts` edge. A new play of the same name replaces
                    // the old one, so the triggers track the latest clip (Flax's per-actor poll).
                    SheetInstance playSheet = context.Sheet;
                    if (playSheet != null)
                    {
                        for (int p = playSheet.AnimPlays.Count - 1; p >= 0; p--)
                        {
                            if (string.Equals(playSheet.AnimPlays[p].Name, spec.Thing, System.StringComparison.OrdinalIgnoreCase))
                                playSheet.AnimPlays.RemoveAt(p);
                        }
                        playSheet.AnimPlays.Add(new AnimPlayState
                        {
                            Name = spec.Thing,
                            // Misty's Animator cannot report a clip's length, so the sheet's
                            // `length <s>` qualifier is the only source (0 = unknown).
                            Length = spec.HasLength ? spec.Length : 0,
                            Marker = spec.Marker ?? "",
                            MarkerPercent = spec.HasMarker ? spec.MarkerPercent : -1,
                        });
                        playSheet.PushQueue.Enqueue(new PushSignal
                        {
                            Kind = TriggerKind.AnimStarts,
                            Name = spec.Thing,
                            Other = target,
                        });
                    }
                }
                else if (warnedActions.Add("anim:" + spec.Thing))
                    Debug.Log("EventRuntime: no Animator on \"" + target.name + "\" for play anim \"" + spec.Thing + "\" — add an Animator with that state");
                break;
            }
            case ActionVerb.PlayParticle:
            {
                ParticleSystem ps = FindParticle(context, spec.Thing);
                if (ps != null)
                    ps.Play();
                else if (warnedActions.Add("particle:" + spec.Thing))
                    Debug.Log("EventRuntime: no ParticleSystem for play particle \"" + spec.Thing + "\" — add a ParticleSystem named \"" + spec.Thing + "\" under this actor (or a scene actor of that name)");
                break;
            }
            case ActionVerb.StopParticle:
            {
                ParticleSystem ps = FindParticle(context, spec.Thing);
                if (ps != null)
                    ps.Stop();
                else if (warnedActions.Add("particle-stop:" + spec.Thing))
                    Debug.Log("EventRuntime: no ParticleSystem for stop particle \"" + spec.Thing + "\"");
                break;
            }
            case ActionVerb.SetLightIntensity:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-intensity"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light intensity — add a Light on this actor or a child");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("light-intensity-non"))
                        Debug.Log("EventRuntime: set light intensity needs a number — like \"set light intensity to 2\"");
                    break;
                }
                light.intensity = (float)spec.Number;
                break;
            }
            case ActionVerb.SetLightRange:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-range"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light range");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("light-range-non"))
                        Debug.Log("EventRuntime: set light range needs a number — like \"set light range to 10\"");
                    break;
                }
                light.range = (float)spec.Number;
                break;
            }
            case ActionVerb.SetLightColor:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-color"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light color");
                    break;
                }
                if (!TryParseColor(spec.Thing, out Color parsed))
                {
                    if (warnedActions.Add("light-color-parse:" + spec.Thing))
                        Debug.Log("EventRuntime: couldn't parse \"" + spec.Thing + "\" as a light color — use \"r g b\" or \"r g b a\" with 0-1 floats");
                    break;
                }
                light.color = parsed;
                break;
            }
            case ActionVerb.EnableLight:
            case ActionVerb.DisableLight:
            case ActionVerb.ToggleLight:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-toggle"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for " + spec.Verb.ToString().ToLowerInvariant());
                    break;
                }
                if (spec.Verb == ActionVerb.EnableLight)
                    light.enabled = true;
                else if (spec.Verb == ActionVerb.DisableLight)
                    light.enabled = false;
                else
                    light.enabled = !light.enabled;
                break;
            }
            case ActionVerb.Hide:
            case ActionVerb.Show:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go != null)
                    go.SetActive(spec.Verb == ActionVerb.Show);
                break;
            }
            case ActionVerb.ShowGroup:
            case ActionVerb.HideGroup:
                SetGroupVisible(spec.Thing, spec.Verb == ActionVerb.ShowGroup);
                break;
            case ActionVerb.Toggle:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                    break;
                Text text = go.GetComponent<Text>();
                if (text != null)
                {
                    text.enabled = !text.enabled;
                    break;
                }
                go.SetActive(!go.activeSelf);
                break;
            }
            case ActionVerb.ShowText:
            {
                GameObject label = FindGameText(context);
                if (label == null)
                {
                    if (warnedActions.Add("showtext"))
                        Debug.Log("EventRuntime: \"show text\" needs an actor named \"GameText\" with a Text component (or a Text on this sheet's actor)");
                    break;
                }
                Text text = label.GetComponent<Text>();
                if (text != null)
                {
                    if (!label.activeSelf)
                        label.SetActive(true);
                    text.enabled = true;
                    if (!string.IsNullOrEmpty(spec.Thing))
                        text.text = spec.Thing;
                }
                break;
            }
            case ActionVerb.HideText:
            {
                GameObject label = FindGameText(context);
                if (label == null)
                {
                    if (warnedActions.Add("hidetext"))
                        Debug.Log("EventRuntime: \"hide text\" needs an actor named \"GameText\" with a Text component");
                    break;
                }
                Text text = label.GetComponent<Text>();
                if (text != null)
                    text.enabled = false;
                break;
            }
            case ActionVerb.Set:
            case ActionVerb.Add:
                break;
            case ActionVerb.Print:
                Debug.Log(spec.Thing);
                break;
            case ActionVerb.Use:
                DoUse(context, spec);
                break;
            case ActionVerb.LoadScene:
                SceneManager.LoadScene(spec.Thing);
                break;
            case ActionVerb.RestartScene:
                if (string.IsNullOrEmpty(SceneName))
                {
                    if (warnedActions.Add("restart-noname"))
                        Debug.Log("EventRuntime: restart scene needs EventManager.SceneName set in the Inspector");
                }
                else
                    SceneManager.LoadScene(SceneName);
                break;
            case ActionVerb.Quit:
                Misty.Application.Quit();
                break;
            case ActionVerb.SpawnScene:
            case ActionVerb.AddScene:
                if (!string.IsNullOrEmpty(spec.Thing))
                {
                    // A loaded scene keeps its authored layout: Misty's SceneManager hands back no
                    // scene object, so there is nothing here to slide along a forward axis.
                    if (spec.HasSpawnOffset && spec.AmountNode == null && spec.SpawnOffset != 0 &&
                        warnedActions.Add("spawnscene-offset:" + spec.Thing))
                        Debug.Log("EventRuntime: `spawn scene` loads a scene where it was authored — an `offset` has no single body to move, so it is ignored");
                    SceneManager.LoadScene(spec.Thing, LoadSceneMode.Additive);
                }
                else if (warnedActions.Add("spawnscene-noname"))
                    Debug.Log("EventRuntime: spawn/add scene needs a name — like \"add scene \\\"HUD\\\"\"");
                break;
            case ActionVerb.UnloadScene:
                if (!string.IsNullOrEmpty(spec.Thing))
                    SceneManager.UnloadSceneAsync(spec.Thing);
                else if (warnedActions.Add("unloadscene-noname"))
                    Debug.Log("EventRuntime: unload scene needs a name — like \"unload scene \\\"HUD\\\"\"");
                break;
            case ActionVerb.MovePlatform:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                {
                    if (warnedActions.Add("moveplatform:" + spec.Thing))
                        Debug.Log("EventRuntime: moveplatform target not found: \"" + spec.Thing + "\"");
                    break;
                }
                if (!spec.HasNumber || spec.Duration <= 0)
                {
                    if (warnedActions.Add("moveplatform-non"))
                        Debug.Log("EventRuntime: moveplatform needs a distance and a positive time — like \"moveplatform Plat1 x 200 in 2\"");
                    break;
                }
                for (int i = platforms.Count - 1; i >= 0; i--)
                    if (ReferenceEquals(platforms[i].Subject, go))
                        platforms.RemoveAt(i);
                platforms.Add(new PlatformState
                {
                    Subject = go,
                    Axis = string.IsNullOrEmpty(spec.Dir) ? "x" : spec.Dir.ToLowerInvariant(),
                    Distance = spec.Number,
                    Duration = spec.Duration,
                    Easing = string.IsNullOrEmpty(spec.Easing) ? "linear" : spec.Easing,
                    Start = go.transform.position,
                    Phase = 0.0,
                });
                break;
            }
            case ActionVerb.Animate:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                {
                    if (warnedActions.Add("animate:" + spec.Thing))
                        Debug.Log("EventRuntime: animate target not found: \"" + spec.Thing + "\"");
                    break;
                }
                if (!spec.HasNumber || spec.Duration <= 0)
                {
                    if (warnedActions.Add("animate-non"))
                        Debug.Log("EventRuntime: animate needs a value and a positive time — like \"animate Door rotate y 90 over 1\"");
                    break;
                }
                for (int i = animStates.Count - 1; i >= 0; i--)
                    if (ReferenceEquals(animStates[i].Subject, go))
                        animStates.RemoveAt(i);
                animStates.Add(new AnimState
                {
                    Subject = go,
                    Rotate = string.Equals(spec.To, "rotate", System.StringComparison.OrdinalIgnoreCase),
                    Axis = string.IsNullOrEmpty(spec.Dir) ? "y" : spec.Dir.ToLowerInvariant(),
                    Value = spec.Number,
                    Duration = spec.Duration,
                    Easing = string.IsNullOrEmpty(spec.Easing) ? "linear" : spec.Easing,
                    StartPos = go.transform.position,
                    Elapsed = 0.0,
                    PrevEased = 0.0,
                });
                break;
            }
            case ActionVerb.CameraFollow:
            {
                // `camera follows <thing>` (60d): the offset is the shot the scene authored, captured
                // now, and the tick eases the camera into it. Following releases the snap and the
                // aim, and gives the camera back from free-pan mode.
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = Camera.main;
                if (target != null)
                {
                    CameraPoint offset = spec.HasOffset
                        ? new CameraPoint(spec.OffsetX, spec.OffsetY, spec.OffsetZ)
                        : cam != null
                            ? new CameraPoint(cam.transform.position.x - target.transform.position.x,
                                cam.transform.position.y - target.transform.position.y,
                                cam.transform.position.z - target.transform.position.z)
                            : CameraPoint.Zero;
                    CameraOwners.Follow(target, offset);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraLooksAt:
            {
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = Camera.main;
                if (target != null)
                {
                    // The aim keeps tracking each tick and releases a follow; it also stops free pan.
                    CameraOwners.LookAt(target);
                    if (cam != null)
                        cam.transform.LookAt(target.transform.position);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraAt:
            {
                // `camera at <thing>` keeps a live aim next to the snap, and uses the authored top-down
                // offset and pitch so a snapped shot matches the follow framing (the source's rule).
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = Camera.main;
                if (target != null)
                {
                    EventVariables globals = sheetsControllerVariables;
                    double height = CameraRig.ReadGlobal(globals, CameraFraming.HeightVariable, 0);
                    double depth = CameraRig.ReadGlobal(globals, CameraFraming.DepthVariable, 0);
                    double pitch = CameraFraming.ClampPitch(
                        CameraRig.ReadGlobal(globals, CameraFraming.PitchVariable, CameraFraming.DefaultPitch));
                    CameraOwners.SnapTo(target, new CameraPoint(0, height, depth));
                    if (cam != null)
                        cam.transform.rotation = Quaternion.Euler((float)pitch, 0f, 0f);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraSwitch:
            {
                GameObject target = ResolveActor(context, spec.Thing);
                Camera next = target != null ? target.GetComponent<Camera>() : null;
                if (next != null)
                {
                    Camera cur = Camera.main;
                    if (cur != null && cur != next)
                        cur.enabled = false;
                    next.enabled = true;
                    // The switched camera is fully in control: every target goes (source rule).
                    CameraOwners.Release();
                }
                break;
            }
            case ActionVerb.CameraFree:
                // `camera free` releases every target and arms the rig: height and depth from now on.
                CameraOwners.Release();
                ArmCameraRig();
                break;
            case ActionVerb.ZoomCamera:
            {
                if (freeCameraArmed)
                {
                    // Armed, zoom scales the camera's height and depth, never the field of view.
                    // Positive moves closer; `camera zoom in` / `out` step by ZoomStep.
                    double zoom = freeZoom;
                    if (spec.HasNumber)
                        zoom = CameraRig.ZoomBy(zoom, spec.Number);
                    else if (spec.Dir == "out")
                        zoom = CameraRig.ZoomedOut(zoom);
                    else
                        zoom = CameraRig.ZoomedIn(zoom);
                    freeZoom = zoom;
                    break;
                }
                Camera cam = Camera.main;
                if (cam != null)
                {
                    if (spec.Dir == "in")
                        cam.fieldOfView -= 5f;
                    else if (spec.Dir == "out")
                        cam.fieldOfView += 5f;
                    else if (spec.HasNumber)
                        cam.fieldOfView -= (float)spec.Number;
                    if (cam.fieldOfView < 10f) cam.fieldOfView = 10f;
                    if (cam.fieldOfView > 120f) cam.fieldOfView = 120f;
                }
                break;
            }
            case ActionVerb.PanCamera:
            {
                if (freeCameraArmed)
                {
                    // Armed, a pan moves the rig's focus, or the rig would undo it next tick. A bare
                    // `pan camera left` moves a tenth of a second's worth, as the source does.
                    if (!CameraRig.TryDirection(spec.Dir, out double dirX, out double dirZ))
                        break;
                    double distance = spec.HasNumber ? spec.Number : CameraRig.DefaultPanSpeed / 10.0;
                    CameraRig.Step(freePanX, freePanZ, dirX, dirZ, distance,
                        out double x, out double z);
                    freePanX = x;
                    freePanZ = z;
                    break;
                }
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 d = spec.Dir == "left" ? Vector3.left : spec.Dir == "right" ? Vector3.right : spec.Dir == "forward" ? Vector3.forward : Vector3.back;
                    double amount = spec.HasNumber ? spec.Number : 1.0;
                    cam.transform.position += d * (float)amount;
                }
                break;
            }
            case ActionVerb.Damage:
                ExecuteDamage(context, spec);
                break;
            case ActionVerb.DamageArea:
                ExecuteDamageArea(context, spec);
                break;
            case ActionVerb.Aim:
                ExecuteAim(context, spec);
                break;
            case ActionVerb.CancelAim:
                ExecuteCancelAim(context);
                break;
            case ActionVerb.SpawnLoot:
                ExecuteLoot(context, spec, false);
                break;
            case ActionVerb.RollLoot:
                ExecuteLoot(context, spec, true);
                break;
            case ActionVerb.Tween:
                StartTween(context, spec);
                break;
            case ActionVerb.Cast:
                ExecuteCast(context, spec);
                break;
            case ActionVerb.SpendSkillPoint:
                ExecuteSpendSkillPoint(context, spec);
                break;
            case ActionVerb.ResetSkills:
                ExecuteResetSkills(context);
                break;
            case ActionVerb.PutOnCooldown:
            {
                // `put "stim" on cooldown for 10 seconds` (38d): one shared named timer, the
                // same table `cast` and `reload` use. A body is needed, so a global sheet is told
                // once instead of silently timing nothing.
                if (string.IsNullOrEmpty(spec.Thing))
                    break;
                if (context.Me == null)
                {
                    if (warnedActions.Add("put cooldown"))
                        Debug.Log("EventRuntime: `put … on cooldown` needs an actor — run it on the unit's own sheet.");
                    break;
                }
                double seconds = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : 0;
                if (seconds < 0)
                    seconds = 0;
                Timers.Start(context.Me, spec.Thing, seconds);
                break;
            }
            case ActionVerb.ShakeCamera:
                shakeStrength = spec.HasNumber ? (float)spec.Number : 0.2f;
                shakeDuration = spec.Duration > 0 ? spec.Duration : 0.3;
                shakeEnd = Time + shakeDuration;
                break;
            default:
                if (warnedActions.Add(spec.Leftover))
                    Debug.Log("EventRuntime: action not supported yet: " + spec.Leftover);
                break;
        }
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

    /// <summary>
    /// <c>spawn &lt;thing&gt; [at &lt;spot&gt;] [offset &lt;n&gt;]</c> (Task 38b): a bullet resolves the
    /// held weapon first, so `spawn Bullet` fires a pistol ball, six shotgun pellets or a rocket
    /// depending on what the sheet has equipped. Every clone is stamped with the weapon's numbers
    /// so the bullet's own sheet can act on them (`my BulletSpeed`, `my damage`, `my Blast`).
    /// </summary>
    private void SpawnAction(EventContext context, ActionSpec spec)
    {
        GameObject dest = ResolveActor(context, spec.To);
        if (dest == null)
        {
            if (warnedActions.Add("spawn-target:" + spec.To))
                Debug.Log("EventRuntime: spawn target not found: \"" + spec.To + "\"");
            return;
        }
        string templateName = spec.Thing;
        if (string.IsNullOrEmpty(templateName))
        {
            if (warnedActions.Add("spawn-noname"))
                Debug.Log("EventRuntime: spawn needs a thing — like \"spawn Bullet at me\"");
            return;
        }
        bool isBullet = string.Equals(templateName, "Bullet", StringComparison.OrdinalIgnoreCase);
        WeaponStats weapon = null;
        if (isBullet)
        {
            // The shooter's own player tech rides on the numbers (38g).
            weapon = WeaponData.Effective(context);
            if (weapon != null && !string.IsNullOrEmpty(weapon.Bullet))
                templateName = weapon.Bullet;
        }
        GameObject template = GameObject.Find(templateName);
        if (template == null)
        {
            if (warnedActions.Add("spawn:" + templateName))
                Debug.Log("EventRuntime: spawn template not found: \"" + templateName + "\" — a template is a scene object with that name, placed away from the action");
            return;
        }
        // A literal and a `my Reach` both arrive here: the parser writes the number straight into
        // `SpawnOffset` and keeps a value node beside it for anything read at run time.
        double offset = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.HasSpawnOffset ? spec.SpawnOffset : 0;
        // `Multiplier` pellets per shot, fanned across `Spread` degrees around the aim.
        int pellets = weapon == null ? 1 : Math.Max(1, (int)Math.Round(weapon.Multiplier));
        double[] yaws = BulletMath.SpreadAngles(weapon == null ? 0 : weapon.Spread, pellets);
        Vector3 spawnAt = dest.transform.position + dest.transform.forward * (float)offset;
        Vector3 baseEuler = dest.transform.rotation.eulerAngles;
        for (int i = 0; i < pellets; i++)
        {
            GameObject clone = Misty.Object.Instantiate(template, spawnAt, dest.transform.rotation);
            if (clone == null)
                break;
            MarkSpawnedRoot(clone, templateName, SaveSpawned.KindClone);
            if (Math.Abs(yaws[i]) > 0.0001)
                clone.transform.rotation = Quaternion.Euler(baseEuler + new Vector3(0f, (float)yaws[i], 0f));
            if (isBullet && weapon != null)
                StampBullet(context, clone, weapon, pellets > 1);
            else if (isBullet)
                SetCloneVariable(context, clone, "shooter", ValueBox.OfText(dest.name));
            else if (!string.IsNullOrEmpty(spec.Rarity))
                StampRolledItem(context, clone, templateName, spec);
            // A building with a rally point sends what spawns at it walking (13.7c-5's last half,
            // Flax `ApplyRally`). Every other spot answers null and costs one lookup.
            ApplySpawnRally(context, dest, clone);
        }
        // A shot is heard as well as seen, so enemies react to gunfire without the shooter's
        // sheet remembering a `play sound` line. One sound per shot, not one per pellet.
        if (weapon != null && !string.IsNullOrEmpty(weapon.Sound))
            EmitShotSound(weapon.Sound, spawnAt);
    }

    /// <summary>
    /// `spawn Ring at me rarity "Rare" level 5` (affix slice): rolls the base with that rarity,
    /// remembers the roll on the clone and stamps the rolled stats onto it as its own `my`
    /// variables (plus `my ItemName` = the display name), so the clone's sheet — and the
    /// wearer, once equipped — reads real numbers. No rarity verb on a bullet spawn: bullets
    /// keep their weapon stamping above.
    /// </summary>
    private void StampRolledItem(EventContext context, GameObject clone, string baseName, ActionSpec spec)
    {
        double level = spec.Level > 0 ? spec.Level : 1;
        ItemRoll roll = ItemGenerator.Roll(context.Sheet.Variables, baseName, spec.Rarity, level);
        if (roll == null)
        {
            WarnOnce("spawn-rarity:" + spec.Rarity + ":" + baseName,
                "`spawn " + baseName + " ... rarity \"" + spec.Rarity + "\"` found no such rarity (known: " +
                string.Join(", ", AffixData.RarityNames(context.Sheet.Variables)) +
                ") or no item base named " + baseName + " \u2014 the clone is unrolled.");
            return;
        }
        affixes.Stamp(clone, roll);
        foreach (ItemStat stat in roll.Stats)
            SetCloneVariable(context, clone, stat.Stat, ValueBox.OfNumber(stat.Value));
        SetCloneVariable(context, clone, "ItemName", ValueBox.OfText(roll.DisplayName));
    }

    /// <summary>
    /// Copies the held weapon's projectile data onto a freshly spawned bullet, so the bullet's own
    /// sheet can act on it without looking the weapon up again: `my BulletSpeed`, `my Life`,
    /// `my damage`, `my knockback`, `my blast` and the `my Bounce` / `my Explosive` /
    /// `my Pierce` flags (Task 38b, spelled as the Flax bridge spelled them).
    /// </summary>
    private void StampBullet(EventContext context, GameObject clone, WeaponStats weapon, bool fromSpread)
    {
        SetCloneVariable(context, clone, "shooter", ValueBox.OfText(context.Me != null ? context.Me.name : ""));
        SetCloneVariable(context, clone, "BulletSpeed", ValueBox.OfNumber(weapon.Speed));
        SetCloneVariable(context, clone, "Life", ValueBox.OfNumber(weapon.Life));
        SetCloneVariable(context, clone, "TimeLeft", ValueBox.OfNumber(weapon.Life));
        // lowercase `damage` is what `other's damage` reads on the victim's sheet.
        SetCloneVariable(context, clone, "damage", ValueBox.OfNumber(weapon.Damage));
        SetCloneVariable(context, clone, "knockback", ValueBox.OfNumber(weapon.Knockback));
        SetCloneVariable(context, clone, "blast", ValueBox.OfNumber(weapon.Blast));
        SetCloneVariable(context, clone, "Bounce", ValueBox.OfBoolean(weapon.Bounce));
        SetCloneVariable(context, clone, "Explosive", ValueBox.OfBoolean(weapon.Explosive));
        SetCloneVariable(context, clone, "Pierce", ValueBox.OfBoolean(weapon.Pierce));
        // Marked so an explosion can skip its own siblings in the spread.
        SetCloneVariable(context, clone, "fromSpread", ValueBox.OfBoolean(fromSpread));
    }

    /// <summary>
    /// Writes one variable onto another actor. The port keeps one variable store per sheet, so the
    /// value goes into the clone's own store when it already has a sheet (a bullet template with an
    /// EventSheet has one the moment it is instantiated) and into the shooter's store otherwise.
    /// </summary>
    private void SetCloneVariable(EventContext context, GameObject clone, string name, ValueBox value)
    {
        if (clone == null || string.IsNullOrEmpty(name))
            return;
        SheetInstance target = SheetFor(clone);
        EventVariables variables = target != null ? target.Variables : context.Sheet.Variables;
        variables.SetLocal(clone, name, value);
    }

    /// <summary>
    /// Plays a shot: the weapon's sound goes on the sound bus (so `when me hears "gunshot"`
    /// answers) and is played by a sound-bank object of that name when the scene has one, exactly
    /// like `play sound` does.
    /// </summary>
    private void EmitShotSound(string name, Vector3 position)
    {
        if (string.IsNullOrEmpty(name))
            return;
        RecordSound(name, position);
        GameObject bank = GameObject.Find(name);
        AudioSource source = bank != null ? bank.GetComponent<AudioSource>() : null;
        if (source == null)
            return;
        source.volume = soundVolume * masterVolume;
        source.Play();
    }

    /// <summary>
    /// `set weapon to "Pistol"` / `weapon "Pistol"` — records what the actor holds and drops a
    /// reload in progress, because the new gun is not the one that was reloading.
    /// </summary>
    private void ExecuteSetWeapon(EventContext context, SetWeaponNode node)
    {
        string name = ValueEvaluator.Evaluate(node.Value, context.Resolve).AsText();
        if (string.IsNullOrEmpty(name))
        {
            if (warnedActions.Add("setweapon-noname"))
                Debug.Log("EventRuntime: set weapon needs a name — like \"set weapon to \\\"Pistol\\\"\"");
            return;
        }
        string canonical = WeaponData.CanonicalFor(context.Sheet.Variables, name);
        if (canonical == null && warnedActions.Add("weapon:" + name))
            Debug.Log("EventRuntime: I don't know the weapon \"" + name + "\" — the built-in weapons are " +
                      WeaponData.KnownNames() +
                      ", and a new one needs its own <Weapon><Field> variables (see WeaponData.events)");
        cooldowns.Forget(context.Me, Cooldowns.ReloadTimer);
        context.Write(new VariableValue { Owner = "my", Name = WeaponData.CurrentWeaponVariable },
            ValueBox.OfText(canonical ?? name));
    }

    /// <summary>
    /// `reload` — starts the held weapon's reload timer. The timer is what makes `reloading` true
    /// and later raises `when reload completes`.
    /// </summary>
    private void ExecuteReload(EventContext context, ReloadNode node)
    {
        // A bare `reload` reloads whatever is held; `reload Shotgun` names one.
        string weapon = string.IsNullOrEmpty(node.Weapon) && string.IsNullOrEmpty(node.WeaponVariable)
            ? context.ReadMy(WeaponData.CurrentWeaponVariable).AsText()
            : ResolveWeaponName(context, node.Weapon, node.WeaponVariable, "reload");
        double seconds = WeaponData.DefaultReload;
        if (weapon.Length > 0 && WeaponData.TryGet(context.Sheet.Variables, weapon, out WeaponStats stats))
            seconds = WeaponData.ApplyTech(stats, context.Sheet.Variables, Tech.PlayerIndexOf(context)).Reload;
        else if (warnedActions.Add("reload:" + weapon))
            Debug.Log("EventRuntime: I don't know the weapon \"" + weapon + "\", so `reload` uses " +
                      WeaponData.DefaultReload + " seconds");
        cooldowns.Start(context.Me, Cooldowns.ReloadTimer, seconds);
    }

    /// <summary>
    /// The weapon an ammo or reload line names. A blank name means `my Weapon` (whatever is held),
    /// and a sheet that has not set one gets a warning instead of silently doing nothing.
    /// </summary>
    private string ResolveWeaponName(EventContext context, string weapon, string variable, string line)
    {
        if (!string.IsNullOrEmpty(weapon))
            return weapon;
        string held = string.IsNullOrEmpty(variable)
            ? context.ReadMy(WeaponData.CurrentWeaponVariable).AsText()
            : context.ReadMy(variable).AsText();
        if (string.IsNullOrEmpty(held) && warnedActions.Add("weapon-none:" + line))
            Debug.Log("EventRuntime: `" + line + "` needs a weapon — set one first with \"set weapon to \\\"Pistol\\\"\"");
        return held ?? "";
    }

    /// <summary>The sheet driving an actor, or null when it has none — used for cross-sheet reads
    /// like `other's damage` on a victim's sheet (Task 38g).</summary>
    public SheetInstance SheetForActor(GameObject actor)
    {
        return actor != null ? SheetFor(actor) : null;
    }

    /// <summary>
    /// Names a target the way Flax's <c>ResolveThing</c> does: `nearest &lt;thing&gt;` and
    /// `random &lt;thing&gt;` pick among the actors carrying that name (a level stages several
    /// `Waypoint`s), and `nearest player` is the closest actor tagged Player. Anything else is an
    /// ordinary actor name.
    /// </summary>
    private static GameObject ResolveThing(EventContext context, string name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        if (name.StartsWith("nearest ", StringComparison.OrdinalIgnoreCase))
        {
            string thing = name.Substring("nearest ".Length);
            if (string.Equals(thing, "player", StringComparison.OrdinalIgnoreCase))
                return context.Runtime.NearestPlayer(context.Me);
            GameObject best = null;
            double bestDistance = double.MaxValue;
            foreach (object candidate in context.Runtime.World.Actors())
            {
                GameObject go = candidate as GameObject;
                if (go == null || go == context.Me || !NameIs(go, thing))
                    continue;
                double distance = context.Runtime.World.Distance2D(context.Me, go);
                if (distance >= bestDistance)
                    continue;
                bestDistance = distance;
                best = go;
            }
            // A single named actor the engine cannot enumerate (a bare waypoint has no
            // MonoBehaviour) is still reachable by name, so `nearest Waypoint` degrades to it.
            if (best == null)
                best = context.Runtime.World.FindActor(thing) as GameObject;
            if (best == null && context.Runtime.warnedActions.Add("noname:" + name))
                Debug.Log("EventRuntime: no \"" + thing + "\" in the scene to pick the nearest of");
            return best;
        }
        if (name.StartsWith("random ", StringComparison.OrdinalIgnoreCase))
        {
            string thing = name.Substring("random ".Length);
            var matches = new List<GameObject>();
            foreach (object candidate in context.Runtime.World.Actors())
            {
                GameObject go = candidate as GameObject;
                if (go != null && NameIs(go, thing))
                    matches.Add(go);
            }
            if (matches.Count == 0)
            {
                // Only one of that name is reachable (the engine finds actors by name), so it is
                // the pick instead of a warning.
                GameObject only = context.Runtime.World.FindActor(thing) as GameObject;
                if (only != null)
                    return only;
                if (context.Runtime.warnedActions.Add("noname:" + name))
                    Debug.Log("EventRuntime: no \"" + thing + "\" in the scene to pick a random one of");
                return null;
            }
            return matches[Misty.Random.Range(0, matches.Count)];
        }
        return ResolveActor(context, name);
    }

    private static bool NameIs(GameObject go, string name)
    {
        return string.Equals(go.name, name, StringComparison.OrdinalIgnoreCase);
    }

    private static GameObject ResolveActor(EventContext context, string name)
    {
        if (string.IsNullOrEmpty(name) || name == "me")
            return context.Me;
        if (name == "other")
            return context.Other as GameObject;
        // `spawn Gib at nearest player` — the parser keeps the qualifier with its word, so the
        // spot resolves to the closest actor tagged Player instead of an actor called "nearest".
        if (name.StartsWith("nearest ", System.StringComparison.OrdinalIgnoreCase) &&
            string.Equals(name.Substring("nearest ".Length), "player", System.StringComparison.OrdinalIgnoreCase))
            return context.Runtime.NearestPlayer(context.Me);
        // `spawn Gib at player 2` — the slot's body (13.7g), resolved before the scene lookup so a
        // scene object that happens to be called "player 2" cannot win.
        if (Players.TargetKind(name, out int playerNumber) == PlayerTargetKind.Player)
        {
            GameObject player = PlayerActor(playerNumber);
            if (player != null)
                return player;
        }
        return context.Runtime.World.FindActor(name) as GameObject;
    }

    private static Light FindLight(GameObject actor)
    {
        if (actor == null)
            return null;
        Light own = actor.GetComponent<Light>();
        return own != null ? own : actor.GetComponentInChildren<Light>();
    }

    /// <summary>`particle "&lt;name&gt;" is playing` (62c) — the same find `play particle` and
    /// `when particle … ends` use, read as a state instead of an edge.</summary>
    internal static bool ParticlePlaying(EventContext context, string name)
    {
        ParticleSystem ps = FindParticle(context, name);
        return ps != null && ps.isPlaying;
    }

    private static ParticleSystem FindParticle(EventContext context, string name)
    {
        GameObject me = context != null ? context.Me : null;
        if (!string.IsNullOrEmpty(name))
        {
            if (me != null)
            {
                ParticleSystem match = FindParticleByName(me.transform, name);
                if (match != null)
                    return match;
            }
            GameObject go = GameObject.Find(name);
            if (go != null)
            {
                ParticleSystem ps = go.GetComponent<ParticleSystem>();
                if (ps != null)
                    return ps;
            }
        }
        if (me != null)
        {
            ParticleSystem own = me.GetComponent<ParticleSystem>();
            if (own != null)
                return own;
            return me.GetComponentInChildren<ParticleSystem>();
        }
        return null;
    }

    private static ParticleSystem FindParticleByName(Transform root, string name)
    {
        if (root == null)
            return null;
        ParticleSystem own = root.gameObject.GetComponent<ParticleSystem>();
        if (own != null && string.Equals(root.gameObject.name, name, System.StringComparison.OrdinalIgnoreCase))
            return own;
        for (int i = 0; i < root.childCount; i++)
        {
            ParticleSystem found = FindParticleByName(root.GetChild(i), name);
            if (found != null)
                return found;
        }
        return null;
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