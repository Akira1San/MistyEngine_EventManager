using System.Collections.Generic;
using Game;

public enum TriggerKind
{
    Unknown,
    SceneStart,
    GameStart,
    Appears,
    KeyPressed,
    KeyHeld,
    KeyReleased,
    EverySeconds,
    MessageArrives,
    /// <summary>`when event "&lt;name&gt;" arrives` — a typed event sent by `send event`
    /// (GTA2 language upgrade 4, typed form). Its fields ride on <see cref="PushSignal.EventFields"/>.</summary>
    EventArrives,
    VarBecomes,
    VarChanges,
    StateIs,
    SliderChanged,
    Near,
    Sees,
    MeHears,
    TextFinishes,
    PathBlocked,
    SoundDone,
    MusicEnd,
    Clicked,
    RightClicked,
    DoubleClicked,
    Hovered,
    GroundClicked,
    BagChanges,
    GridSlotClicked,
    DialogueEnds,
    ParticleEnd,
    BindingsChanged,
    LevelComplete,
    AllEnemiesDead,
    PlayerJoins,
    PlayerDies,
    PlayerKills,
    PlayerScoreChanges,
    AllPlayersDead,
    PlayerPressed,
    /// <summary>`when <action> is held` — a player action's key or gamepad button, held (62f).</summary>
    PlayerHeld,
    ReloadComplete,
    Touches,
    /// <summary>`when me arrives at &lt;thing&gt;` — the arrival edge of a walk (Flax
    /// <c>TriggerKind.Arrives</c>), so a patrol sheet can say `goto random Waypoint` and answer
    /// the moment it gets there. Appended last so no saved enum value moves.</summary>
    ArrivesAt,
    /// <summary>`when me stops seeing &lt;thing&gt; [by &lt;dist&gt;]` — the falling edge of the same
    /// distance + line-of-sight test <see cref="Sees"/> watches, so a chase can leave on lost
    /// sight. Appended last so no saved enum value moves.</summary>
    StopsSeeing,
    /// <summary>`when me is selected` / `when &lt;thing&gt; is selected` (13.7a) — raised by the
    /// selection set, carrying the actor as `other`. Appended last so no saved enum value moves.</summary>
    Selected,
    /// <summary>`when &lt;thing&gt; is deselected` — the falling edge of the same edge.</summary>
    Deselected,
    /// <summary>`when selection changes` — one per select, deselect, clear or replace, not one per
    /// actor, so a HUD line redraws once.</summary>
    SelectionChanged,
    /// <summary>`when control group &lt;n&gt; is pressed` — the enter edge of key 1-0.</summary>
    ControlGroupPressed,
    /// <summary>`when control group &lt;n&gt; is held` — the polled form of the same key.</summary>
    ControlGroupHeld,
    /// <summary>`when anim "&lt;name&gt;" starts` — the clip was just played on this actor (Flax's
    /// <c>AnimStarts</c>). Raised as a push when `play anim` / `loop anim` runs. Appended last so
    /// no saved enum value moves.</summary>
    AnimStarts,
    /// <summary>`when anim "&lt;name&gt;" ends` — that play ended: an Animator state's
    /// normalized time reached 1 (or the state was left), a legacy clip stopped playing, or
    /// the sheet timer reached its `length &lt;s&gt;` as the fallback. A legacy clip play with
    /// no length and no engine end warns once and never ends.</summary>
    AnimEnds,
    /// <summary>`when anim "&lt;name&gt;" reaches &lt;n&gt;%` — the play's engine progress
    /// (Animator normalized time, or clip time over its length) crossed that percentage
    /// (0 % on the first tick, 100 % on the last frame), timer fallback included.</summary>
    AnimReaches,
    /// <summary>`when anim "&lt;name&gt;" hits "&lt;marker&gt;"` — the play's progress passed
    /// the percentage the sheet wrote on the play (`hits "&lt;marker&gt;" at &lt;n&gt;%`). The
    /// Animator API exposes no clip-event list, so the marker's moment stays authored.</summary>
    AnimHits,
    /// <summary>`when resources change` / `when ResourcesChange` (13.7b) — polled once per tick
    /// against the signature of every declared resource, so it fires once for a tick in which any
    /// of them moved. Appended last so no saved enum value moves.</summary>
    ResourceChanges,
    /// <summary>`when queued order starts` / the promoted-order edge (13.7c-1) — raised by
    /// <see cref="Game.OrderManager"/> when an order becomes the current one, carrying the order's
    /// canonical name as `name` so `when attack-move order completes` can filter on it. Appended
    /// last so no saved enum value moves.</summary>
    OrderStarts,
    /// <summary>`when order completes` — the active order finished and was dropped.</summary>
    OrderCompletes,
    /// <summary>`when construction completes` / `when Barracks construction completes` (13.7d) —
    /// raised once per building when its progress reaches 100, carrying the building's template
    /// name as `material`. Appended last so no saved enum value moves.</summary>
    ConstructionCompleted,
    /// <summary>`when Barracks starts producing Marine` — a unit became the current order.</summary>
    TrainingStarted,
    /// <summary>`when Barracks finishes training Marine` — the current order's time ran out.</summary>
    TrainingFinished,
    /// <summary>`when production queue is empty` — the last order drained or was cancelled.</summary>
    ProductionQueueEmpty,
    /// <summary>`when Barracks starts researching "Stim Pack"` / `when research starts` (13.7d) —
    /// an upgrade became the current research.</summary>
    ResearchStarted,
    /// <summary>`when Barracks finishes researching "Stim Pack"` — its time ran out and the
    /// building owner's level global was raised.</summary>
    ResearchFinished,
    /// <summary>`when research queue is empty` — the last upgrade finished or was cancelled.</summary>
    ResearchQueueEmpty,
    /// <summary>`when area becomes revealed` (13.7e) — a player's vision gained cells this tick.
    /// Appended last so no saved enum value moves.</summary>
    AreaRevealed,
    /// <summary>`when area becomes hidden` — a player's vision lost cells this tick.</summary>
    AreaHidden,
    /// <summary>`when &lt;unit&gt; enters fog` — the local player lost sight of a unit, carrying its
    /// name and the actor in `Other`.</summary>
    EntersFog,
    /// <summary>`when row &lt;n&gt; of list &lt;thing&gt; is clicked` — the list sibling of
    /// <see cref="GridSlotClicked"/>, raised by the row's UI Button (Task 32c-3). Appended last so
    /// no saved enum value moves.</summary>
    RowClicked,
    /// <summary>`when &lt;thing&gt; is pressed` — a UI button completed a click (Task 32c-2).
    /// Misty exposes only `Button.onClick`, so press and release are raised together on the
    /// click rather than on real pointer down/up. Appended last so no saved enum value moves.</summary>
    ButtonPressed,
    /// <summary>`when &lt;thing&gt; is released` — the release half of the same completed click
    /// (Task 32c-2), raised right after <see cref="ButtonPressed"/>.</summary>
    ButtonReleased,
    /// <summary>`when Barracks is placed` (13.7d's last piece, Flax Task 18 Part C) — `place`
    /// instantiated a clone and registered it, carrying the template name as `name` and the clone
    /// in `Other`. Appended last so no saved enum value moves.</summary>
    BuildingPlaced,
    /// <summary>`when me gets equipped` — this item was just worn (F9 remainder, Phase 6 Part F):
    /// pushed only to sheets using this item's source, with the wearer as `me`, so the item's own
    /// sheet can apply its stats. Appended last so no saved enum value moves.</summary>
    Equipped,
    /// <summary>`when me gets unequipped` — this item came off (displaced by another item, or
    /// dropped while worn), wearer still `me`.</summary>
    Unequipped,
    /// <summary>`when me gets dropped` — this item left the bag (or the wearer) for the ground;
    /// `me` is the item's own actor again. Flax's default for any other `gets &lt;word&gt;`.</summary>
    Dropped,
    /// <summary>`when buff "&lt;name&gt;" starts` (38c) — pushed to the buffed actor's sheet when a
    /// fresh copy begins; the applier rides along in `other`. A refresh does not re-fire it.
    /// Appended last so no saved enum value moves.</summary>
    BuffStarts,
    /// <summary>`when buff "&lt;name&gt;" ends` — the timer ran out or `remove buff` ended it, with
    /// the stats already restored.</summary>
    BuffEnds,
    /// <summary>`when "&lt;name&gt;" is ready` / `when my "&lt;name&gt;" is ready` (38d) — the expiry
    /// edge of a shared named timer, polled against `Cooldowns.Completion` so it fires once per
    /// expiry instead of every tick. Appended last so no saved enum value moves.</summary>
    CooldownReady,
    /// <summary>`when cast fails "&lt;spell&gt;"` / `when my cast fails "&lt;spell&gt;"` (38e) —
    /// pushed to the caster's own sheet when `cast` is refused (a live timer, a short mana pool
    /// or a skill-locked spell). Appended last so no saved enum value moves.</summary>
    CastFailed,
    /// <summary>`when skill learned "&lt;name&gt;"` (39b) — one push per level bought, on the
    /// actor that spent the point. Appended last so no saved enum value moves.</summary>
    SkillLearned,
    /// <summary>`when skills reset` / `when my skills reset` — the actor's tree was cleared.</summary>
    SkillsReset,
    /// <summary>`when game saves` — raised on every sheet after a slot was written, with the
    /// normalized slot name in <see cref="PushSignal.Name"/> (port task 40e). Appended last so no
    /// saved enum value moves.</summary>
    GameSaves,
    /// <summary>`when game loads` — raised on every sheet after a slot was fully restored.
    /// Appended last so no saved enum value moves.</summary>
    GameLoads,
    /// <summary>`when objective "&lt;id&gt;" is completed` (task 41, Flax `ObjectiveCompleted`) —
    /// raised once, on the transition, with the canonical id in <see cref="PushSignal.Name"/>, so
    /// a re-complete is a no-op. Every sheet hears it. Appended last so no saved enum value
    /// moves.</summary>
    ObjectiveCompleted,
    /// <summary>`when objective "&lt;id&gt;" is failed` — the other terminal edge, so a "mission
    /// complete" banner never hangs off a failure.</summary>
    ObjectiveFailed,
    /// <summary>`when all objectives are completed` — the success gate: raised once when the last
    /// pending objective completes, and only when one was staged and none failed.</summary>
    AllObjectivesCompleted,
    /// <summary>`when my aim picks a target` / `when aim picks a target` (38a) — a left click
    /// resolved an `aim`; raised on the caster's own sheet, with the ability in `name` and the
    /// picked actor in `other`. Appended last so no saved enum value moves.</summary>
    AimPicked,
    /// <summary>`when my Health is lower than &lt;n&gt;` (38a) — a polled downward edge on a per-unit
    /// health stat. Appended last so no saved enum value moves.</summary>
    HealthLow,
    /// <summary>`when tween &lt;thing&gt; ends` (33) — a `tween` reached its last frame; raised on the
    /// tweened actor's sheet with the actor's name. Appended last so no saved enum value moves.</summary>
    TweenEnds,
    /// <summary>`when self test ends` (47) — every self-test case settled; raised once on every
    /// sheet. Appended last so no saved enum value moves.</summary>
    SelfTestEnds,
    /// <summary>`when wheel scrolls up` (62b) — polled on the frame's scroll delta, so it fires
    /// once for a notch and not at all while the wheel is still. The free camera's zoom reads
    /// the same delta, so a sheet can zoom and answer the wheel at the same time. Appended last
    /// so no saved enum value moves.</summary>
    WheelScrollUp,
    /// <summary>`when wheel scrolls down` — the other direction of the same poll.</summary>
    WheelScrollDown,
    /// <summary>`when me overlaps &lt;thing&gt;` (62b) — Flax polled this instead of waiting for a
    /// physics contact, and the port does the same: the enter edge of the two actors sitting
    /// within the reach, measured in 3-D so a body flying over another does not overlap it (the
    /// 2-D `touches` test counts that). Appended last so no saved enum value moves.</summary>
    Overlaps,
    /// <summary>`when &lt;thing&gt; is middle-clicked` (62b) — the pointer's third button went down
    /// over that actor this frame, the sibling of <see cref="RightClicked"/>. Appended last so no
    /// saved enum value moves.</summary>
    MiddleClicked,
    /// <summary>`when &lt;var&gt; becomes not &lt;value&gt;` (62b, Flax `WatchBecomesNot`) — the
    /// mirror of <see cref="VarBecomes"/>: the tick the value leaves the target, so a sheet can
    /// answer both ends of one flag. The first tick only records the baseline. Appended last so
    /// no saved enum value moves.</summary>
    VarBecomesNot,
    /// <summary>`when &lt;building&gt; lifts off` (62b, Flax `LiftOff`) — a built building rose, as
    /// news for every sheet, the same way `when &lt;building&gt; is placed` arrives. Names the
    /// building template in the signal, with the actor in <c>Other</c>. Appended last so no saved
    /// enum value moves.</summary>
    LiftOff,
    /// <summary>`when &lt;building&gt; lands` (62b, Flax `Lands`) — the mirror edge of
    /// <see cref="LiftOff"/>: the tick the building came back down. Appended last so no saved
    /// enum value moves.</summary>
    Lands,
    /// <summary>`when &lt;building&gt; is destroyed` (62b, Flax `BuildingDestroyed`) — a building
    /// marked with `my Building` lost its last health point, so its queues, grid cells and
    /// selection are gone. A `cancel build` site raises nothing, so a sheet can tell a cancelled
    /// site from a killed building. Appended last so no saved enum value moves.</summary>
    BuildingDestroyed,
    /// <summary>`when &lt;thing&gt; text changes` (Task 32c-1) — polled on the Input Field's own
    /// text, since Misty exposes no text event to subscribe to. Appended last so no saved enum
    /// value moves.</summary>
    TextChanged,
    /// <summary>`when &lt;thing&gt; is focused` (Task 32a-2) — polled on the UI selection
    /// (`EventSystem.current.currentSelectedGameObject`), the engine's only focus read.</summary>
    FieldFocused,
    /// <summary>`when &lt;thing&gt; loses focus` (Task 32a-2) — the losing edge of
    /// <see cref="FieldFocused"/>.</summary>
    FieldLostFocus,
    /// <summary>`when &lt;thing&gt; submits` (Task 32c-4) — Enter while the field holds the UI
    /// selection, since the field's `onEndEdit` cannot be told apart from a focus loss.</summary>
    FieldSubmitted,
    /// <summary>`when &lt;thing&gt; is destroyed` for a multiword actor name (64c): polled
    /// existence edge (single-word names keep the `BuildingDestroyed` push, which the
    /// `destroy` verb now also raises). Appended last so no saved enum value moves.</summary>
    ThingDestroyed,
    /// <summary>`when all &lt;thing&gt; are gone` / `when no &lt;thing&gt; is left` (64c): the
    /// enter-edge of the count of actors with that name reaching zero. Appended last so no
    /// saved enum value moves.</summary>
    AllGone,
    /// <summary>`when me collides with &lt;thing&gt;` (64b): a physics contact began with this
    /// actor — pushed by `ColliderRelay`, never polled. Appended last so no saved enum value
    /// moves.</summary>
    Collides,
    /// <summary>`when me stops colliding with &lt;thing&gt;` (64b): the mirror exit edge of
    /// <see cref="Collides"/>. Appended last so no saved enum value moves.</summary>
    StopsColliding,
    /// <summary>`when new high score` (round 2 §10.3): polled enter-edge of the `BestScore`
    /// global rising (written by `set best score to …`). Appended last so no saved enum
    /// value moves.</summary>
    NewHighScore,
    /// <summary>`when me stops touching <thing|wall|any tag>` / `when me leaves any <tag>` —
    /// the polled exit edge of `Touches`. Appended last so no saved enum value moves.</summary>
    StopsTouching,
    /// <summary>`when me stops overlapping <thing>` — the polled exit edge of `Overlaps`.
    /// Appended last so no saved enum value moves.</summary>
    StopsOverlapping,
    /// <summary>`when <subject> is no longer near <thing>` — the polled exit edge of `Near`.
    /// Appended last so no saved enum value moves.</summary>
    NoLongerNear,
    /// <summary>`when <var> rises above <bound>` — polled upward threshold crossing.
    /// Appended last so no saved enum value moves.</summary>
    RisesAbove,
    /// <summary>`when <var> falls below <bound>` — polled downward threshold crossing.
    /// Appended last so no saved enum value moves.</summary>
    FallsBelow,
    /// <summary>`when <var> crosses <bound>` — polled threshold crossing in either direction.
    /// Appended last so no saved enum value moves.</summary>
    Crosses,
    /// <summary>`when state changes` — this sheet's own `set state` wrote a different name.
    /// `my old state` / `my previous state` reads the name it left. Appended last so no saved
    /// enum value moves.</summary>
    StateChanges,
    /// <summary>`when state leaves <name>` — the exit edge of `StateIs`: this sheet's own
    /// `set state` replaced <name> with a different name. Appended last so no saved enum value
    /// moves.</summary>
    StateLeaves,
    /// <summary>`when state is <name> for <s> seconds` — polled dwell: fires once the sheet has
    /// stayed in <name> for at least <s> seconds. Appended last so no saved enum value moves.</summary>
    StateIsFor,
    /// <summary>`when me is seen by <thing> [by <dist>]` — observer-side sight: fires on the
    /// rising edge of <thing> seeing this actor, with the observer as `other`. Appended last so
    /// no saved enum value moves.</summary>
    SeenBy,
    /// <summary>`when me makes noise` — polled rising edge of this actor's `my noise level` going
    /// from 0 (or less) to more than 0. Appended last so no saved enum value moves.</summary>
    MakesNoise,
    /// <summary>`when me is in shadow` — polled rising edge of this actor being inside a tagged
    /// shadow zone (or having `my InShadow` set). Appended last so no saved enum value moves.</summary>
    InShadow,
    /// <summary>`when me is in light` — the other edge: fires when the actor stops being in
    /// shadow. Appended last so no saved enum value moves.</summary>
    InLight,
    /// <summary>`when me enters vehicle` / `when me enters <thing>` (GTA2 gameplay trigger
    /// upgrade, item 7) — pushed by `enter <thing>` on the occupant's own sheet, with the
    /// vehicle as `other`. Appended last so no saved enum value moves.</summary>
    EntersVehicle,
    /// <summary>`when me exits vehicle` / `when me exits <thing>` — the mirror push from
    /// `exit vehicle`, with the vehicle left as `other`.</summary>
    ExitsVehicle,
    /// <summary>`when my vehicle is destroyed` — polled on an occupant's sheet: the bound
    /// vehicle went away or became inactive. Fires once. Appended last so no saved enum value
    /// moves.</summary>
    VehicleDestroyed,
    /// <summary>`when driver is <actor>` — polled on a vehicle's sheet: fires once when that
    /// vehicle's driver becomes the named actor (`me` = this sheet's actor). Appended last so
    /// no saved enum value moves.</summary>
    DriverIs,
    /// <summary>`when [any] slot <n> of grid <thing> starts being dragged` (Task 68) — a pointer
    /// drag passed the threshold on a filled 2-D grid cell; Slot 0 is the wildcard. Appended last
    /// so no saved enum value moves.</summary>
    SlotDragStarted,
    /// <summary>`when [any] slot <n> of grid <thing> is dropped on slot <m> of grid <thing>` /
    /// `when any slot of grid <thing> is dropped` (Task 68) — a dragged item landed on a valid
    /// target cell; carries the source slot/grid and the target slot/grid. Appended last so no
    /// saved enum value moves.</summary>
    SlotDropped,
    /// <summary>`when me stays near <thing> [by <dist>] for <s> seconds` — polled dwell: fires
    /// once when the actor has stayed inside the reach without a break for at least <s> seconds.
    /// Appended last so no saved enum value moves.</summary>
    StaysNear,
    /// <summary>`when me stays away from <thing> [by <dist>] for <s> seconds` — the away variant:
    /// fires once when the actor has stayed outside the reach for at least <s> seconds.
    /// Appended last so no saved enum value moves.</summary>
    StaysAwayFrom,
    /// <summary>`when <condition> [stays true] for <s> seconds` — polled dwell on any condition.
    /// Appended last so no saved enum value moves.</summary>
    ConditionStays,
    /// <summary>`when objective "&lt;id&gt;" is staged` (GTA2 gameplay trigger upgrade, objective
    /// sugar) — polled rising edge of a staged objective (its `Objective_&lt;id&gt;_State` /
    /// `_Text` globals appeared). Appended last so no saved enum value moves.</summary>
    ObjectiveStaged,
    /// <summary>`when team "&lt;name&gt;" scores` (GTA2 gameplay trigger upgrade, team / faction
    /// relations) — polled rising edge of the `Team_&lt;id&gt;_Score` global. Appended last so no
    /// saved enum value moves.</summary>
    TeamScores,
    /// <summary>`when mouse moves` (GTA2 gameplay trigger upgrade, input / session extras) —
    /// polled on the pointer delta, the same read as `mouse delta x|y`, so each tick the mouse
    /// moved fires once and a still mouse fires nothing. Appended last so no saved enum value
    /// moves.</summary>
    MouseMoved,
    /// <summary>`when player &lt;n&gt; leaves` (input / session extras) — polled version edge raised
    /// by `player &lt;n&gt; leaves`. Appended last so no saved enum value moves.</summary>
    PlayerLeaves,
    /// <summary>`when game pauses` — polled on the runtime's `TimeScale`: fires when
    /// `set time scale` takes it from above 0 to 0. Appended last so no saved enum value
    /// moves.</summary>
    GamePauses,
    /// <summary>`when game resumes` — the mirror: `TimeScale` goes from 0 to above 0. Appended
    /// last so no saved enum value moves.</summary>
    GameResumes,
    /// <summary>`when me enters trigger &lt;thing&gt;` / `when me enters trigger any &lt;tag&gt;` —
    /// the enter edge of a trigger volume, pushed by `ColliderRelay` from the engine's
    /// `OnTriggerEnter` callbacks (never polled). Solid contacts stay `Collides`. The
    /// per-trigger contact set makes the `any &lt;tag&gt;` form fire on the first member only.
    /// Appended last so no saved enum value moves.</summary>
    EntersTrigger,
    /// <summary>`when me exits trigger &lt;thing&gt;` / `when me exits trigger any &lt;tag&gt;` — the
    /// mirror exit edge of <see cref="EntersTrigger"/>; the `any &lt;tag&gt;` form fires only when
    /// the last member leaves, with the actor that left as `other`. Appended last so no saved
    /// enum value moves.</summary>
    ExitsTrigger,
    /// <summary>`when other touches me` — the mirror of `when me touches &lt;thing&gt;` for a
    /// sheet on the thing touched (a token pickup, a zone): polled each tick over the scene's
    /// actors, fires once when another actor comes into contact with this actor, and hands the
    /// toucher along as `other`. Appended last so no saved enum value moves.</summary>
    OtherTouchesMe,
    /// <summary>`when think` — the single AI decision trigger (optimization task 4): polled like
    /// `when every`, but the rate is `my ThinkRate` (or the global `ThinkRate`) when it is a
    /// number above 0, else the safe default of <see cref="EventRuntime.DefaultThinkRate"/>
    /// seconds. Works with the `state <name>` gate like any other polled trigger. Appended last
    /// so no saved enum value moves.</summary>
    Think,
}

public class TriggerDescriptor
{
    public TriggerKind Kind = TriggerKind.Unknown;
    public string Key = "";
    public string RequireName = "";
    /// <summary>For <c>when me touches any &lt;tag&gt;</c> and the trigger / collide / overlap
    /// `any &lt;tag&gt;` forms: the tag that matches, so contact does not depend on one hardcoded
    /// actor name (Task 38g).</summary>
    public string RequireTag = "";
    /// <summary>For <c>when me touches &lt;material&gt;</c> (and the stops-touching, trigger and
    /// collide forms): the collider physics-material name Flax keyed contact off. Matched alongside
    /// the actor name so `when me touches Key` still works in a scene with no material.</summary>
    public string RequireMaterial = "";
    /// <summary>For `when &lt;building&gt; finishes training &lt;unit&gt;` / `starts producing
    /// &lt;unit&gt;`: the unit the edge must name (13.7d).</summary>
    public string RequireUnit = "";
    /// <summary>For <c>when anim "&lt;name&gt;" hits "&lt;marker&gt;"</c>: the marker name the
    /// sheet wrote on the play (Task 33). The percentage is <c>MarkerPercent</c>; no clip fires it.</summary>
    public string Marker = "";

    /// <summary>For <c>when me touches wall</c>: contact with geometry rather than an actor — the
    /// angle a projectile bounces off or bursts on. Read from the same side probes the
    /// <c>me is touching wall</c> condition and <c>wall jump</c> use, so the three agree.</summary>
    public bool RequireWall;
    public double Seconds;
    public string WatchOwner = "";
    public string WatchName = "";
    public ValueNode WatchTarget;
    public double Threshold;
    public string Subject = "me";
    /// <summary>For `when me hears "<name>" from <thing>`: the actor name the sound must come
    /// from. Empty for any source.</summary>
    public string RequireSource = "";
    public double Distance;
    public bool HasDistance;
    /// <summary>For a `by my X` / `by X` qualifier on a distance trigger: the owner ("my" or
    /// "global") and variable name read live on every poll, the same rule a condition's `by …`
    /// uses. Empty for a literal distance.</summary>
    public string DistanceOwner = "";
    public string DistanceName = "";
    public int Slot;
    public string Grid = "";
    /// <summary>For `when slot <n> of grid <thing> is dropped on slot <m> of grid <thing>`
    /// (Task 68): the target cell (0 for `when any slot ... is dropped`) and its grid.</summary>
    public int TargetSlot;
    public string TargetGrid = "";
    /// <summary>For `when row &lt;n&gt; of list &lt;thing&gt; is clicked` (Task 32c-3): the 1-based
    /// row and the list it belongs to.</summary>
    public int Row;
    public string List = "";
    public int PlayerId;
    public int OtherPlayerId;
    /// <summary>True when the quoted message name carries `<slot>` placeholders and has to be
    /// matched as a pattern, with its numbers captured on the receiving sheet (Task 18 Part G).</summary>
    public bool MessagePattern;
    public List<ConditionNode> ExtraConditions = new List<ConditionNode>();
    /// <summary>For `when <condition> [stays true] for <s> seconds`: the condition the dwell
    /// polls every tick (GTA2 gameplay trigger upgrade, dwell).</summary>
    public ConditionNode DwellCondition;
}

public class WatchState
{
    public double LastValue;
    /// <summary>The signature text a text-shaped watch last read — `when resources change`
    /// compares the whole economy through it (13.7b).</summary>
    public string LastText = "";
    /// <summary>For exit edges: the actor that was touched or overlapped, so the leaving edge
    /// can hand it back as `other` (runtime-only, not saved).</summary>
    public object LastOther;
    public bool HasValue;
    /// <summary>For dwell triggers: the runtime time the condition started holding, or -1 while
    /// it does not hold. `HasValue` then means "already fired for this hold".</summary>
    public double Since = -1;
}

public class PushSignal
{
    public TriggerKind Kind = TriggerKind.Unknown;
    public string Name = "";
    public object Other;
    public string Grid = "";
    public int Slot;
    /// <summary>For <see cref="TriggerKind.SlotDropped"/> (Task 68): the destination cell and grid.
    /// Zero/empty when the trigger does not name them.</summary>
    public int TargetSlot;
    public string TargetGrid = "";

    /// <summary>For <see cref="TriggerKind.RowClicked"/> (Task 32c-3): the list and 1-based row the
    /// click carried.</summary>
    public string List = "";
    public int Row;
    /// <summary>For the construction/production edges (13.7d): the building's template name, which
    /// is what `when Barracks construction completes` names. The actor itself is the clone, whose
    /// scene name carries a suffix, so the template lives here.</summary>
    public string Material = "";
    /// <summary>For <see cref="TriggerKind.EventArrives"/>: the typed fields `send event … with`
    /// carried, bound as `my event_&lt;field&gt;` on the receiving sheet. Null when none were sent.</summary>
    public List<KeyValuePair<string, ValueBox>> EventFields;
    /// <summary>For equip edges (F9 remainder): the wearer `me` becomes in the item sheet's body,
    /// while the sheet itself still belongs to the item's actor. Null for ordinary pushes.</summary>
    public object MeOverride;
    /// <summary>
    /// For a <c>"damage"</c> message (38a): true when the <c>damage</c> verb decided the hit's
    /// number itself, so the receiving event must not look the attacker's <c>my damage</c> up.
    /// <see cref="CarriedDamage"/> is then what <c>other's damage</c> reads: 0 when the victim's
    /// own health already took the hit, or the remaining number when the victim has no health
    /// stat and its message handler is the only thing that can take it. A bullet's own message
    /// leaves this false, so that convention keeps working unchanged.
    /// </summary>
    public bool DamageApplied;
    /// <summary>For the state edges (GTA2 gameplay trigger upgrade): the state this sheet was in
    /// before the change, read as `my old state` / `my previous state` inside the event body.</summary>
    public string PreviousName = "";

    /// <summary>For a `"damage"` message (66e): true when the hit was blocked before health
    /// moved (`my Block` on the victim, `my Attacking` on the attacker), so the victim's sheet
    /// can play blockstun instead of treating it as a hurt hit.</summary>
    public bool Blocked;

    /// <summary>
    /// The number a verb-sent <c>"damage"</c> message carries, read as <c>other's damage</c>.
    /// Zero when the hit was already spent through the victim's health; the post-armour, post-shield
    /// remainder when the victim has no health stat to spend it on.
    /// </summary>
    public double CarriedDamage;
}

public class PendingRun
{
    public int EventIndex;
    public int LineIndex;
    public bool Gate;
    public bool ConditionGate;
    public double ResumeAt;
    public List<BodyLineNode> Body;
    /// <summary>The `repeat` loops this suspension sits inside (Task 65.2), innermost first,
    /// so a resumed wait can finish its iteration and keep looping. Null outside a repeat.</summary>
    public List<RepeatFrame> Repeats;
    /// <summary>The suspended run's `set local` scratch table (round 2 §9.2), carried across
    /// the wait so the resumed block reads the values it wrote before suspending.</summary>
    public Dictionary<string, ValueBox> Scratch;
}

/// <summary>One live `repeat` loop's cursor (Task 65.2): where the loop got to, what it
/// iterates, and where to continue the enclosing body when it finishes. Rides on the
/// <see cref="PendingRun"/> created by a `wait` inside the loop body.</summary>
public class RepeatFrame
{
    public BodyLineNode Line;
    public List<BodyLineNode> Body;
    public List<BodyLineNode> ParentBody;
    public int ParentIndex;
    public bool Gate;
    public bool ConditionGate;
    public RepeatKind Kind;
    /// <summary>Count form: passes to run. While form: unused (the condition decides).</summary>
    public int Total;
    /// <summary>For-each form: the actor snapshot taken at loop entry.</summary>
    public List<object> Items;
    /// <summary>For-each-key form: the table's keys snapshotted at loop entry, sorted like
    /// `random key of` (GTA2 language upgrade 1 follow-up).</summary>
    public List<string> Keys;
    /// <summary>While form: the condition's tokens, re-parsed and re-read every pass.</summary>
    public List<Token> ConditionWords;
    /// <summary>The pass currently in progress (0-based; also what `my repeat index` reads).</summary>
    public int Iteration;
    /// <summary>For-each form: the actor bound as `other` on the current pass.</summary>
    public object CurrentOther;
    public bool BindingsSaved;
    public object SavedOther;
    public bool HadIndex;
    public ValueBox SavedIndex;
    /// <summary>For-each-key form: whether the caller already had a `my repeat key` local, and
    /// its value, so the loop restores it when it ends.</summary>
    public bool HadKey;
    public ValueBox SavedKey;
}

public enum RepeatKind
{
    Count,
    ForEach,
    /// <summary>`repeat for each key in <table>` — one pass per key of a keyed table.</summary>
    ForEachKey,
    While,
}