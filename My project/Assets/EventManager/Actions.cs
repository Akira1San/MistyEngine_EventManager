using System;
using System.Collections.Generic;
using Game;

public enum ActionVerb
{
    Unknown,
    Move,
    /// <summary>`move toward &lt;thing&gt;` — the chase step (62f), not a one-step walk.</summary>
    MoveToward,
    StopMoving,
    Turn,
    /// <summary>`drive forward|back [speed …] [accel …] [drag …]` (Task 67) — the vehicle
    /// throttle request for this tick; drag coasts when the line stops running.</summary>
    Drive,
    /// <summary>`steer left|right [speed …] [accel …] [drag …]` (Task 67) — the vehicle turn-rate
    /// request for this tick, in degrees per second, scaled by deltaTime.</summary>
    Steer,
    /// <summary>`coast` (Task 67) — drop the drive and steer requests so drag slows the actor.</summary>
    Coast,
    /// <summary>`brake` (Task 67) — stop vehicle speed and turn faster than coasting.</summary>
    Brake,
    LookAt,
    Face,
    /// <summary>`turn toward &lt;thing&gt; [at &lt;deg/s&gt;]` (optional transform task convenience) —
    /// keep the actor pointed at the target every tick, yaw and pitch together, at a capped rate.</summary>
    TurnToward,
    Goto,
    Teleport,
    Scale,
    Spawn,
    Destroy,
    SendMessage,
    /// <summary>`send event "&lt;name&gt;" [to &lt;target&gt;] [with &lt;field&gt; &lt;value&gt; and …]` — the
    /// typed event form (GTA2 language upgrade 4). Fields are <see cref="ActionSpec.EventFields"/>.</summary>
    SendEvent,
    Set,
    Add,
    Hide,
    Show,
    ShowText,
    HideText,
    /// <summary>`show group &lt;tag&gt;` (32a-1) — re-activate every retained member of the tag group.</summary>
    ShowGroup,
    /// <summary>`hide group &lt;tag&gt;` (32a-1) — deactivate the tag group, retaining its members.</summary>
    HideGroup,
    Toggle,
    Wait,
    StopEvent,
    PlaySound,
    PlayAnimation,
    /// <summary>`set anim float|bool|integer "&lt;name&gt;" to &lt;value&gt;` / `set anim trigger
    /// "&lt;name&gt;"` (58a) — drives a controller parameter instead of forcing a state.</summary>
    SetAnimParam,
    PlayMusic,
    LoopMusic,
    LoadScene,
    RestartScene,
    CameraFollow,
    CameraLooksAt,
    CameraAt,
    CameraSwitch,
    CameraFree,
    /// <summary>`camera split vertical|horizontal` — two views, one per player: left/right columns
    /// or top/bottom rows. The views use the cameras on or under Player1 / Player2 (or actors named
    /// Camera1 / Camera2).</summary>
    CameraSplit,
    /// <summary>`camera split off` — back to one full-screen view and the cameras' own rects.</summary>
    CameraSplitOff,
    ZoomCamera,
    PanCamera,
    ShakeCamera,
    Print,
    /// <summary>`debug sight &lt;n&gt;` / `debug sight &lt;n&gt; post &lt;thing&gt; by &lt;n&gt;` /
    /// `debug post &lt;thing&gt; by &lt;n&gt;` (62f) — the editor-play sight overlay (Flax
    /// <c>SightDebug</c>).</summary>
    DebugSight,
    /// <summary>`debug off` — drops this actor's sight overlay.</summary>
    DebugOff,
    Use,
    PlayParticle,
    StopParticle,
    SetLightIntensity,
    SetLightColor,
    SetLightRange,
    EnableLight,
    DisableLight,
    ToggleLight,
    SetTimeScale,
    /// <summary>`set look sensitivity to &lt;n&gt;` — the first-person look's degrees per pixel (FPS Phase 1, 62f).</summary>
    SetLookSensitivity,
    /// <summary>`set look invert x|y to true|false` — flips one axis of the first-person look.</summary>
    SetLookInvert,
    Quit,
    SpawnScene,
    AddScene,
    UnloadScene,
    MovePlatform,
    Animate,
    Parent,
    Unparent,
    /// <summary>`throw &lt;dir&gt; &lt;force&gt; on &lt;thing&gt;` (66d) — push a non-kinematic
    /// Rigidbody along the thrower's facing with an impulse.</summary>
    Throw,
    Rebind,
    Bind,
    SaveBindings,
    LoadBindings,
    EnemyType,
    NextLevel,
    /// <summary>`set level to &lt;n&gt;` — records the run's level without loading a scene (62f).</summary>
    SetLevel,
    PlayerJoins,
    PlayerDies,
    /// <summary>`player &lt;n&gt; leaves` — ends that player slot's participation (input / session
    /// extras): it stops counting as joined and unbinds its body until it joins again.</summary>
    PlayerLeaves,
    PlayerKills,
    /// <summary>`player <n> uses keyboard|gamepad|both` — gates that slot's actions to one input device.</summary>
    PlayerUses,
    StopSound,
    StopMusic,
    FadeMusic,
    DuckMusic,
    SetVolume,
    Jump,
    WallJump,
    Bounce,
    Explode,
    Crouch,
    Stand,
    ToggleCrouch,
    AimDownSights,
    StopAiming,
    Sprint,
    Walk,
    ToggleSprint,
    Push,
    Climb,
    StopClimbing,
    Grab,
    StopGrab,
    Wander,
    Still,
    /// <summary>`select me` / `select all Marine` / `select units near me by 5` (13.7a).</summary>
    Select,
    /// <summary>`deselect me` / `deselect all` (13.7a).</summary>
    Deselect,
    /// <summary>`focus &lt;thing&gt;` (32a-2) — moves the UI focus to that actor, and the engine's
    /// selection when the actor holds a control the engine can select.</summary>
    Focus,
    /// <summary>`unfocus &lt;thing&gt;` (32a-2) — clears the focus when this actor holds it.</summary>
    Unfocus,
    /// <summary>`navigate up|down|left|right` (32a-3) — one focus step to the nearest focusable
    /// control that way.</summary>
    Navigate,
    /// <summary>`selected units goto there` / `selected buildings stop` / `selected move left speed 2`
    /// — one order run once per selected actor (13.7a part C).</summary>
    Selected,
    /// <summary>`attack &lt;target|there&gt;` — close to this unit's attack range and stop (13.7c-2).</summary>
    Attack,
    /// <summary>`attack-move to &lt;target|there&gt;` — travel toward the thing (13.7c-2).</summary>
    AttackMove,
    /// <summary>`gather &lt;node&gt;` — walk a worker beside a resource node (13.7c-2).</summary>
    Gather,
    /// <summary>`repair &lt;target&gt;` — walk beside a damaged friendly (13.7c-2).</summary>
    Repair,
    /// <summary>`stop` on its own — the RTS cancel that drops the queue (Flax `StopOrder`).</summary>
    StopOrder,
    /// <summary>`hold position` — freeze and keep facing (13.7c-2).</summary>
    HoldPosition,
    /// <summary>`add order to queue` — append a copy of the current order (13.7c-2).</summary>
    AddOrderToQueue,
    /// <summary>`clear orders` — silently drop the queue (13.7c-2).</summary>
    ClearOrders,
    /// <summary>`set rally point to &lt;target|there&gt;` — where a building's new units walk (13.7c-5).</summary>
    SetRallyPoint,
    /// <summary>`place &lt;building&gt; at &lt;target|Mouse&gt;` — clone a building template (13.7d).</summary>
    Place,
    /// <summary>`train &lt;unit&gt; at &lt;building&gt;` — queue a unit on a building (13.7d).</summary>
    Train,
    /// <summary>`cancel build [<building>]` — stop construction and destroy the site (13.7d).</summary>
    CancelBuild,
    /// <summary>`cancel training <unit> [at <building>]` — drop a unit from the queue (13.7d).</summary>
    CancelTraining,
    /// <summary>`research "<name>" at <building>` — queue an upgrade and charge it (13.7d).</summary>
    Research,
    /// <summary>`cancel research "<name>" [at <building>]` — drop it and refund (13.7d).</summary>
    CancelResearch,
    /// <summary>`lift off [by <n>]` — raise a building and hold its queues (27c-4).</summary>
    LiftOff,
    /// <summary>`land` — put a lifted building back down and resume its queues (27c-4).</summary>
    Land,
    /// <summary>`fly to <place> at <n>` — set `my altitude` and fly the straight line there (27c-4).</summary>
    Fly,
    /// <summary>`reveal area around me by <n>` — pins a fog circle visible (13.7e).</summary>
    RevealArea,
    /// <summary>`hide area around me by <n>` — sends a fog circle back to unexplored (13.7e).</summary>
    HideArea,
    /// <summary>`set visibility to <n>` — the actor's own vision radius (13.7e).</summary>
    SetVisibility,
    /// <summary>`mark <kind> at <spot>` / `mark <kind> around <spot> by <n>` — paint the terrain
    /// grid that `place`, `land` and walking read (22b).</summary>
    MarkTerrain,
    /// <summary>`put "&lt;name&gt;" on cooldown for &lt;n&gt; [seconds]` — start a shared named timer
    /// on the acting unit (38d).</summary>
    PutOnCooldown,
    /// <summary>`cast "&lt;spell&gt;" [at &lt;thing&gt;]` — spend mana, start the spell's timer and
    /// send its projectile or message (38e).</summary>
    Cast,
    /// <summary>`spend skill point on "&lt;skill&gt;"` — buy one level of a skill tree node (39b).</summary>
    SpendSkillPoint,
    /// <summary>`reset skills` — refund the tree and take back what its levels added (39b).</summary>
    ResetSkills,
    /// <summary>`save checkpoint` — write this actor's own pose as four per-actor variables
    /// (Flax `Checkpoints`).</summary>
    SaveCheckpoint,
    /// <summary>`respawn at &lt;thing&gt;` — the same warp as `teleport`, to the named actor's place
    /// (Flax `ActionVerb.Respawn`).</summary>
    Respawn,
    /// <summary>`save game` / `save game to "&lt;slot&gt;"` — the whole run into a slot (40e).</summary>
    SaveGame,
    /// <summary>`autosave` — the fixed autosave slot (40e).</summary>
    Autosave,
    /// <summary>`load game` / `load game from "&lt;slot&gt;"` — puts a slot back (40e).</summary>
    LoadGame,
    /// <summary>`delete save "&lt;slot&gt;"` — removes one slot file (40e).</summary>
    DeleteSave,
    /// <summary>`damage &lt;target&gt; by &lt;n&gt; [&lt;type&gt;]` — one typed hit; the victim's
    /// `&lt;Type&gt;Resist`, then armour, shield and health (38a).</summary>
    Damage,
    /// <summary>`damage area around &lt;spot&gt; by &lt;n&gt; [&lt;type&gt;] [for radius &lt;r&gt;]` —
    /// the same typed hit on every actor in the radius (38a).</summary>
    DamageArea,
    /// <summary>`aim "&lt;ability&gt;" [at a point|a unit|me] [for &lt;n&gt; seconds]` — arms the
    /// target-pick mode (38a).</summary>
    Aim,
    /// <summary>`cancel aim` — leaves target-pick mode without a pick (38a).</summary>
    CancelAim,
    /// <summary>`spawn item from "<table>" at <spot>` — one weighted loot drop (38f).</summary>
    SpawnLoot,
    /// <summary>`roll "<rarity>" from "<table>"` — the same drop at the acting actor (38f).</summary>
    RollLoot,
    /// <summary>`tween <thing> position|alpha|scale|color to <target> in <s> [easing …]` (33).</summary>
    Tween,
    /// <summary>`step &lt;n&gt; cells [forward|back|left|right]` (64a) — tile movement for arcade
    /// sheets: hop `Number` cells in `Dir` on the shared grid, refusing a wall cell.</summary>
    Step,
    /// <summary>`snap to grid` (64a) — settle this actor onto the centre of its current cell.</summary>
    SnapToGrid,
    /// <summary>`move &lt;thing&gt; to cell &lt;x&gt;,&lt;z&gt;` (Task 65.1) — put a named actor on a
    /// cell centre without stepping it by facing.</summary>
    MoveToCell,
    /// <summary>`stop repeating` (65.2 follow-up) — leave the innermost `repeat` loop and
    /// continue the enclosing event, where `stop event` ends the event outright.</summary>
    StopRepeat,
    /// <summary>`watch &lt;value&gt;` (round 2 §11.3) — log the value only when it changes
    /// (first sight announces the starting value), the quiet `print` for loops.</summary>
    Watch,
    /// <summary>`set best score to &lt;var&gt;` (round 2 §10.3) — record the value as the
    /// `BestScore` global only when it beats the best so far.</summary>
    SetBestScore,
    /// <summary>`set local &lt;name&gt; to &lt;value&gt;` (round 2 §9.2) — write this event run's
    /// scratch slot, read back by `my &lt;name&gt;` until the run ends.</summary>
    SetLocal,
    /// <summary>`stop anim` — halt this actor's animation playback: the legacy clip stops
    /// outright; an Animator is disabled (pose kept) until the next `play anim`.</summary>
    StopAnimation,
    /// <summary>`set anim speed to &lt;n&gt;` — playback speed of this actor's Animator or
    /// legacy Animation component (1 normal, 0 paused).</summary>
    SetAnimSpeed,
    /// <summary>`set root motion on|off` — whether this actor's Animator root motion moves it.</summary>
    SetRootMotion,
    /// <summary>`fall &lt;n&gt; cells [speed &lt;n&gt;]` (Task 65.4) — cell-quantised gravity descent:
    /// drops the acting piece down whole rows until the cell below refuses (a block or the
    /// board floor) and raises `when me lands`.</summary>
    Fall,
    /// <summary>`lock to grid` (Task 65.4) — freezes the acting piece on its cells, clears its
    /// fall state, and tags the piece and its parented blocks `Locked`.</summary>
    LockToGrid,
    /// <summary>`enter <thing>` (GTA2 gameplay trigger upgrade, item 7) — binds this actor as an
    /// occupant of that vehicle (the driver when the seat is free).</summary>
    EnterVehicle,
    /// <summary>`exit vehicle` / `exit` — leaves the vehicle this actor is in.</summary>
    ExitVehicle,
    /// <summary>`respray me` / `respray <thing>` (GTA2 §7, Part A) — restores health on the actor
    /// and its vehicle, stops the vehicle, resets its colour and clears `WantedLevel`.</summary>
    Respray,
}

public class ActionSpec
{
    public ActionVerb Verb = ActionVerb.Unknown;
    public string Thing = "";
    public string To = "";
    public string Dir = "";
    public double Number;
    public bool HasNumber;
    public double StopDistance;
    public bool HasStop;
    public double Duration;
    public bool HasOffset;
    public float OffsetX;
    public float OffsetY;
    public float OffsetZ;
    /// <summary>`camera follow … at height &lt;n&gt;` (round 2 §10.5): the follow offset's height
    /// component, overriding that one axis of the captured/xyz offset.</summary>
    public bool HasFollowHeight;
    public float FollowHeight;
    /// <summary>`camera follow … depth &lt;n&gt;` (round 2 §10.5): metres behind the target,
    /// overriding the offset's depth axis (stored negative, behind).</summary>
    public bool HasFollowDepth;
    public float FollowDepth;
    public bool Random;
    public ValueNode AmountNode;
    /// <summary>`send event … with &lt;field&gt; &lt;value&gt; and …` — the typed fields in written
    /// order; each value is read when the event is sent. Null for a plain message or no fields.</summary>
    public List<KeyValuePair<string, ValueNode>> EventFields;
    /// <summary>`print "…" + &lt;value&gt; + …` — the evaluated parts when the line carries a
    /// top-level `+` (concatenation, each part read live); null keeps the legacy literal print.</summary>
    public List<ValueNode> PrintParts;
    /// <summary>`wait random &lt;a&gt; to &lt;b&gt; seconds` — the range, rolled when the wait runs
    /// (Flax `TryReadWaitSeconds`); null for a plain `wait &lt;n&gt; seconds`.</summary>
    public ValueNode WaitNode;
    /// <summary>`spawn … offset &lt;n&gt;` — the written value, kept beside
    /// <see cref="AmountNode"/> so a literal and a `my Reach` land in the same place (Flax's
    /// <c>SpawnOffset</c> / <c>HasSpawnOffset</c>).</summary>
    public bool HasSpawnOffset;
    public double SpawnOffset;
    /// <summary>`spawn … rarity "Rare"` — roll the spawned item with this rarity's affixes
    /// (affix slice; empty for an unrolled spawn).</summary>
    public string Rarity = "";
    /// <summary>`spawn … level 12` — the item level the roll is made at; 1 when unwritten.</summary>
    public double Level = 1;
    /// <summary>`damage … by 20 fire` — the typed hit's element (`fire`, `cold`, `poison`, …).
    /// Empty means an untyped hit, which no resistance meets (38a).</summary>
    public string Type = "";
    public bool HasType;
    /// <summary>`damage area … for radius 2` — the blast radius in metres; the value may be a
    /// literal or a `my` variable, which is why the node is kept beside the number.</summary>
    public double Radius;
    public bool HasRadius;
    public ValueNode RadiusNode;
    /// <summary>`aim "psi storm"` — the ability's name, carried on the pick.</summary>
    public string Ability = "";
    /// <summary>`aim "heal" at a point|a unit|me` — what a click may pick; the default is a point
    /// or a unit, as Flax's session uses.</summary>
    public TargetAccepts Accepts = TargetAccepts.Point | TargetAccepts.Unit;
    /// <summary>`tween …`: which property animates, where to, and the colour of a colour tween.</summary>
    public bool HasTween;
    public TweenKind TweenProperty;
    public string TweenTarget = "";
    public string TweenColor = "";
    public ValueNode TweenValue;
    public ValueNode TweenDuration;
    /// <summary>`goto … facing forward` — the body turns onto its walk heading (Flax
    /// <c>OngoingMove.FaceForward</c>).</summary>
    public bool Facing;
    /// <summary>`move toward … around walls` — probe and corner-sample around obstacles instead of
    /// walking into them (62f, Flax <c>WallSteering</c>).</summary>
    public bool AroundWalls;
    /// <summary>`jump again` — the counted air take-off (Flax <c>ActionSpec.Again</c>).</summary>
    public bool Again;
    /// <summary>`play anim "&lt;name&gt;" length &lt;s&gt;` — the state/clip length in seconds
    /// when the sheet writes one. An Animator state also reports its length, so this is now
    /// chiefly the legacy Animation component's length source (and a timer fallback) for
    /// `when anim "&lt;name&gt;" ends` / `reaches &lt;n&gt;%`.</summary>
    public double Length;
    public bool HasLength;
    /// <summary>`play anim "&lt;name&gt;" length &lt;s&gt; hits "&lt;marker&gt;" at &lt;n&gt;%` — the
    /// marker's own time in the state/clip, as a percentage. The Animator API exposes no
    /// clip-event list, so the sheet supplies the moment `when anim "&lt;name&gt;" hits
    /// "&lt;marker&gt;"` fires, timed against engine normalized progress. <see cref="HasMarker"/>
    /// is false when the play wrote none.</summary>
    public string Marker = "";
    public double MarkerPercent = -1;
    public bool HasMarker;
    /// <summary>`set anim float|bool|integer|trigger "&lt;name&gt;" …` (58a) — which
    /// <c>Animator</c> parameter kind the named parameter is, because the C# API can only write
    /// a parameter whose kind the caller knows.</summary>
    public AnimParamKind ParamKind = AnimParamKind.Unknown;
    /// <summary>`set anim bool "&lt;name&gt;" to on|off` — the value as a word rather than a
    /// number, so a sheet never has to spell a bool as 1 or 0.</summary>
    public bool HasBool;
    public bool BoolValue;
    /// <summary>`select all &lt;name&gt;` / `deselect all` — the whole-selection form (Flax
    /// <c>ActionSpec.All</c>).</summary>
    public bool All;
    /// <summary>`select units near me by &lt;n&gt;` — a radius select instead of one actor (Flax
    /// <c>ActionSpec.Near</c>).</summary>
    public bool Near;
    /// <summary>`selected units …` — which part of the selection the order runs on (13.7a part C).</summary>
    public SelectionOrderScope Scope = SelectionOrderScope.All;
    /// <summary>`place … on grid` — snap the building to a cell and reserve its footprint (13.7d).</summary>
    public bool OnGrid;
    /// <summary>`drive` / `steer` (Task 67) — the optional `speed`, `accel` and `drag` qualifiers,
    /// each a number or a value such as `my Accel`; null when the line wrote none.</summary>
    public ValueNode VehicleSpeedNode;
    public ValueNode VehicleAccelNode;
    public ValueNode VehicleDragNode;
    /// <summary>`move &lt;thing&gt; to cell &lt;x&gt;,&lt;z&gt;` (Task 65.1) — the two cell values,
    /// literal or variable, read live when the action runs.</summary>
    public ValueNode CellX;
    public ValueNode CellZ;
    /// <summary>`fall &lt;n&gt; cells [speed &lt;n&gt;]` (Task 65.4) — the cells to drop (1 when the
    /// line names none) and the optional paced speed, read live as `FallSpeedNode`.</summary>
    public int FallCells = 1;
    public ValueNode FallSpeedNode;
    /// <summary>`explode cross &lt;n&gt;` — the Bomberman grid blast (64a follow-up): cross-shaped
    /// flame cells stopped by walls and crates, instead of the radius sphere.</summary>
    public bool CrossBlast;
    /// <summary>`place … on grid by &lt;n&gt;` — an explicit cell size instead of `BuildGridSize`.</summary>
    public bool HasGridSize;
    public double GridSize;
    /// <summary>`debug sight &lt;n&gt;` — the sight ring radius, in metres (Flax held centimetres).</summary>
    public double SightRadius;
    public bool HasSightRadius;
    /// <summary>`debug … post &lt;thing&gt; by &lt;n&gt;` — the guard post's leash ring radius, in metres.</summary>
    public double PostRadius;
    public bool HasPostRadius;
    /// <summary>The order words after a <c>selected</c> prefix, parsed once and run per actor.</summary>
    public List<Token> OrderWords;
    public string Leftover = "";
    public string Easing = "linear";
}

public static class Actions
{
    private static bool IsWord(List<Token> words, int index, string text)
    {
        return index < words.Count && words[index].Type == TokenType.Word && words[index].Text == text;
    }

    /// <summary>`40%` — a percentage token's text, read the same way `when anim "…" reaches
    /// <n>%` reads it (the clip-time spelling two anim verbs share).</summary>
    private static bool TryPercent(string text, out double percent)
    {
        percent = 0;
        if (string.IsNullOrEmpty(text) || !text.EndsWith("%", System.StringComparison.Ordinal))
            return false;
        return double.TryParse(text.Substring(0, text.Length - 1),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out percent);
    }

    private static bool IsNumber(List<Token> words, int index)
    {
        return index < words.Count && words[index].Type == TokenType.Number;
    }

    private static bool IsStr(List<Token> words, int index)
    {
        return index < words.Count && words[index].Type == TokenType.Str;
    }

    /// <summary>
    /// Reads the optional `to <target>` and `with <field> <value> and …` of a `send event` line
    /// (GTA2 language upgrade 4, typed form). The target takes the same shapes as `send message`;
    /// a value is one plain value: number, quoted text, `my <name>`, `<other>'s <name>`,
    /// true/false, or a variable name. False leaves the line unknown.
    /// </summary>
    private static bool ReadSendEvent(List<Token> words, ActionSpec spec)
    {
        int at = 3;
        if (IsWord(words, at, "to"))
        {
            at++;
            if (at >= words.Count)
                return false;
            if (IsWord(words, at, "player") && IsNumber(words, at + 1))
            {
                spec.To = "player " + words[at + 1].Text;
                at += 2;
            }
            else if (IsWord(words, at, "all"))
            {
                spec.To = "all";
                at++;
                if (IsWord(words, at, "players"))
                    at++;
            }
            else if (IsWord(words, at, "nearest"))
            {
                spec.To = "nearest";
                at++;
                if (IsWord(words, at, "player"))
                    at++;
            }
            else if (words[at].Type == TokenType.Word)
            {
                spec.To = words[at].Text;
                at++;
            }
            else
            {
                return false;
            }
        }
        if (at == words.Count)
            return true;
        if (!IsWord(words, at, "with") || at + 1 >= words.Count)
            return false;
        at++;
        var fields = new List<KeyValuePair<string, ValueNode>>();
        while (at < words.Count)
        {
            if (words[at].Type != TokenType.Word)
                return false;
            string field = words[at].Text;
            at++;
            if (at >= words.Count)
                return false;
            ValueNode value = ReadEventValue(words, ref at);
            if (value == null)
                return false;
            fields.Add(new KeyValuePair<string, ValueNode>(field, value));
            if (at == words.Count)
                break;
            if (!IsWord(words, at, "and") || at + 1 >= words.Count)
                return false;
            at++;
        }
        spec.EventFields = fields;
        return true;
    }

    /// <summary>Reads one `send event` field value; null when the token cannot start one.</summary>
    private static ValueNode ReadEventValue(List<Token> words, ref int at)
    {
        Token token = words[at];
        if (token.Type == TokenType.Number)
        {
            at++;
            return new NumberValue { Value = token.Number };
        }
        if (token.Type == TokenType.Str)
        {
            at++;
            return new TextValue { Text = token.Text };
        }
        if (token.Type != TokenType.Word)
            return null;
        if (string.Equals(token.Text, "true", StringComparison.OrdinalIgnoreCase))
        {
            at++;
            return new BooleanValue { Value = true };
        }
        if (string.Equals(token.Text, "false", StringComparison.OrdinalIgnoreCase))
        {
            at++;
            return new BooleanValue { Value = false };
        }
        if (string.Equals(token.Text, "my", StringComparison.OrdinalIgnoreCase) &&
            at + 1 < words.Count && words[at + 1].Type == TokenType.Word)
        {
            at += 2;
            return new VariableValue { Owner = "my", Name = words[at - 1].Text };
        }
        if (token.Text.EndsWith("'s", StringComparison.Ordinal) &&
            at + 1 < words.Count && words[at + 1].Type == TokenType.Word)
        {
            string owner = token.Text.Substring(0, token.Text.Length - 2);
            at += 2;
            return new VariableValue { Owner = owner, Name = words[at - 1].Text };
        }
        at++;
        return new VariableValue { Name = token.Text };
    }

    /// <summary>
    /// Reads one value for a spec — `3.5`, `my JumpPower`, `other's Power` or a bare name — into
    /// <see cref="ActionSpec.Number"/> or <see cref="ActionSpec.AmountNode"/>, the same shapes
    /// `move … speed` takes. A number is kept as written; anything else is read at run time, so
    /// `jump strength my JumpPower` follows the variable and not the value it had at load.
    /// </summary>
    /// <summary>One amount with an optional arithmetic tail (round 2 §9.3 remainder):
    /// `speed my Speed + 2` folds into one <see cref="ExpressionValue"/> in
    /// <see cref="ActionSpec.AmountNode"/>, the shape every amount consumer already evaluates.
    /// A plain amount keeps its exact old shape (number in <see cref="ActionSpec.Number"/>,
    /// or the single node), so existing parses are unchanged.</summary>
    private static int ReadAmount(List<Token> words, int index, ActionSpec spec)
    {
        int consumed = ReadAmountSingle(words, index, spec);
        if (consumed == 0)
            return 0;
        var parts = new List<ValueNode> { spec.AmountNode ?? new NumberValue { Value = spec.Number } };
        var ops = new List<char>();
        int at = index + consumed;
        while (at < words.Count && words[at].Type == TokenType.Word &&
               words[at].Text.Length == 1 && "+-*/".IndexOf(words[at].Text[0]) >= 0)
        {
            char op = words[at].Text[0];
            at++;
            if (at >= words.Count)
                break;
            spec.AmountNode = null;
            spec.HasNumber = false;
            int used = ReadAmountSingle(words, at, spec);
            if (used == 0)
                break;
            ops.Add(op);
            parts.Add(spec.AmountNode ?? new NumberValue { Value = spec.Number });
            at += used;
        }
        if (ops.Count > 0)
        {
            spec.AmountNode = new ExpressionValue { Parts = parts, Ops = ops };
            spec.HasNumber = false;
        }
        else
        {
            // Restore the plain single-value shape the loop's reset may have cleared.
            ValueNode only = parts[0];
            if (only is NumberValue number)
            {
                spec.AmountNode = null;
                spec.Number = number.Value;
                spec.HasNumber = true;
            }
            else
            {
                spec.AmountNode = only;
            }
        }
        return at - index;
    }

    private static int ReadAmountSingle(List<Token> words, int index, ActionSpec spec)
    {
        if (index >= words.Count)
            return 0;
        Token token = words[index];
        if (token.Type == TokenType.Number)
        {
            spec.Number = token.Number;
            spec.HasNumber = true;
            return 1;
        }
        if (string.Equals(token.Text, "my", StringComparison.OrdinalIgnoreCase) && index + 1 < words.Count)
        {
            spec.AmountNode = new VariableValue { Owner = "my", Name = words[index + 1].Text };
            return 2;
        }
        if (token.Text.EndsWith("'s", StringComparison.Ordinal) && index + 1 < words.Count)
        {
            spec.AmountNode = new VariableValue
            {
                Owner = token.Text.Substring(0, token.Text.Length - 2),
                Name = words[index + 1].Text,
            };
            return 2;
        }
        // `row <n> of list <thing>` (round 2 §9.5) — a list row read as this amount, carried
        // in the variable name like the parser's readers build it.
        if (string.Equals(token.Text, "row", StringComparison.OrdinalIgnoreCase) &&
            index + 4 < words.Count && words[index + 1].Type == TokenType.Number &&
            string.Equals(words[index + 2].Text, "of", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(words[index + 3].Text, "list", StringComparison.OrdinalIgnoreCase) &&
            words[index + 4].Type == TokenType.Word)
        {
            spec.AmountNode = new VariableValue
            {
                Name = "row " + words[index + 1].Text + " of list " + words[index + 4].Text,
            };
            return 5;
        }
        spec.AmountNode = new VariableValue { Name = token.Text };
        return 1;
    }

    /// <summary>
    /// Reads the optional `speed`, `accel` and `drag` qualifiers of `drive` / `steer` (Task 67)
    /// in any order; each is a number or a value such as `my Accel`. False when a word is neither a
    /// qualifier nor a readable amount, so the line stays Unknown.
    /// </summary>
    private static bool ReadVehicleQualifiers(List<Token> words, int index, ActionSpec spec)
    {
        while (index < words.Count)
        {
            string key = words[index].Text;
            if (!IsWord(words, index, "speed") && !IsWord(words, index, "accel") &&
                !IsWord(words, index, "drag"))
                return false;
            var amount = new ActionSpec();
            int used = ReadAmount(words, index + 1, amount);
            if (used == 0)
                return false;
            ValueNode node = amount.AmountNode ?? new NumberValue { Value = amount.Number };
            if (key == "speed")
                spec.VehicleSpeedNode = node;
            else if (key == "accel")
                spec.VehicleAccelNode = node;
            else
                spec.VehicleDragNode = node;
            index += 1 + used;
        }
        return true;
    }

    /// <summary>
    /// Reads what follows a spawn's thing: `at &lt;spot&gt;` and `offset &lt;value&gt;`, in either
    /// order and on the plain, `prefab` and `scene` forms alike. Flax's <c>TargetAt</c> keeps a
    /// `nearest`/`random` qualifier with the word after it, so `spawn Gib at nearest player`
    /// targets the closest player instead of an actor literally called "nearest".
    /// </summary>
    private static void ReadSpawnQualifiers(List<Token> words, int from, ActionSpec spec)
    {
        int index = from;
        while (index < words.Count)
        {
            if (IsWord(words, index, "at"))
            {
                // `spawn Gib at player 2` — two words for the spot, not one (13.7g), so the target
                // parses as `player 2` instead of the bare word `player`.
                if (IsWord(words, index + 1, "player") && IsNumber(words, index + 2))
                {
                    spec.To = "player " + words[index + 2].Text;
                    index += 3;
                    continue;
                }
                string spot = ReadQualifiedThing(words, index + 1, out int spotUsed);
                if (spot != null)
                {
                    spec.To = spot;
                    index += 1 + spotUsed;
                    continue;
                }
            }
            if (IsWord(words, index, "rarity") && index + 1 < words.Count &&
                words[index + 1].Type == TokenType.Str)
            {
                spec.Rarity = words[index + 1].Text;
                index += 2;
                continue;
            }
            if (IsWord(words, index, "level") && IsNumber(words, index + 1))
            {
                spec.Level = words[index + 1].Number;
                index += 2;
                continue;
            }
            if (IsWord(words, index, "offset"))
            {
                int offsetUsed = ReadSpawnOffset(words, index + 1, spec);
                if (offsetUsed > 0)
                {
                    index += 1 + offsetUsed;
                    continue;
                }
            }
            index++;
        }
    }

    /// <summary>The word after `at` or after `goto` (Flax's <c>ThingAt</c>): `nearest` and
    /// `random` qualify the next word, so `nearest player` and `random Waypoint` each read as one
    /// name instead of an actor called "nearest" or "random".</summary>
    private static string ReadQualifiedThing(List<Token> words, int index, out int used)
    {
        used = 0;
        if (index >= words.Count || words[index].Type != TokenType.Word)
            return null;
        string name = words[index].Text;
        used = 1;
        if ((name == "nearest" || name == "random") && index + 1 < words.Count &&
            words[index + 1].Type == TokenType.Word)
        {
            used = 2;
            return name + " " + words[index + 1].Text;
        }
        return name;
    }

    /// <summary>
    /// Reads the value after `offset` (Flax's <c>ValueNodeAt</c>): a literal is kept as written,
    /// and `my Reach` / `other's Reach` / a bare name is evaluated when the line runs, so a
    /// shotgun's spread follows the pack's own reach instead of one frozen number.
    /// </summary>
    private static int ReadSpawnOffset(List<Token> words, int index, ActionSpec spec)
    {
        if (index >= words.Count)
            return 0;
        Token token = words[index];
        if (token.Type == TokenType.Number)
        {
            spec.SpawnOffset = token.Number;
            spec.HasSpawnOffset = true;
            spec.AmountNode = new NumberValue { Value = token.Number };
            return 1;
        }
        if (string.Equals(token.Text, "my", StringComparison.OrdinalIgnoreCase) && index + 1 < words.Count)
        {
            spec.HasSpawnOffset = true;
            spec.AmountNode = new VariableValue { Owner = "my", Name = words[index + 1].Text };
            return 2;
        }
        if (token.Text.EndsWith("'s", StringComparison.Ordinal) && index + 1 < words.Count)
        {
            spec.HasSpawnOffset = true;
            spec.AmountNode = new VariableValue
            {
                Owner = token.Text.Substring(0, token.Text.Length - 2),
                Name = words[index + 1].Text,
            };
            return 2;
        }
        if (token.Type == TokenType.Word)
        {
            spec.HasSpawnOffset = true;
            spec.AmountNode = new VariableValue { Name = token.Text };
            return 1;
        }
        return 0;
    }

    /// <summary>Reads the radius after `for radius` into <see cref="ActionSpec.RadiusNode"/>:
    /// a literal is kept as written, and `my Reach` / a bare name is read when the line runs.</summary>
    private static int ReadRadius(List<Token> words, int index, ActionSpec spec)
    {
        if (index >= words.Count)
            return 0;
        Token token = words[index];
        if (token.Type == TokenType.Number)
        {
            spec.Radius = token.Number;
            spec.HasRadius = true;
            spec.RadiusNode = new NumberValue { Value = token.Number };
            return 1;
        }
        if (string.Equals(token.Text, "my", StringComparison.OrdinalIgnoreCase) && index + 1 < words.Count)
        {
            spec.RadiusNode = new VariableValue { Owner = "my", Name = words[index + 1].Text };
            return 2;
        }
        if (token.Type == TokenType.Word)
        {
            spec.RadiusNode = new VariableValue { Name = token.Text };
            return 1;
        }
        return 0;
    }

    /// <summary>The directions a word like `push` accepts, in the target's own frame (Flax's
    /// <c>IsDirection</c>).</summary>
    private static bool IsDirection(string text)
    {
        switch (text)
        {
            case "forward":
            case "back":
            case "backward":
            case "left":
            case "right":
            case "up":
            case "down":
                return true;
            default:
                return false;
        }
    }

    private static string Join(List<Token> words, int from, int toExclusive)
    {
        var parts = new List<string>();
        for (int i = from; i < toExclusive && i < words.Count; i++)
            parts.Add(words[i].Text);
        return string.Join(" ", parts);
    }

    private static int FindWord(List<Token> words, string text)
    {
        for (int i = 0; i < words.Count; i++)
            if (words[i].Type == TokenType.Word && words[i].Text == text)
                return i;
        return -1;
    }

    private static string PrintText(List<Token> words, int start)
    {
        if (start < words.Count && words[start].Type == TokenType.Str)
            return words[start].Text;
        var parts = new List<string>();
        for (int i = start; i < words.Count; i++)
            parts.Add(words[i].Text);
        return string.Join(" ", parts);
    }

    public static ActionSpec Parse(List<Token> words)
    {
        var spec = new ActionSpec();
        if (words.Count == 0)
            return spec;
        spec.Leftover = words[0].Text;
        string verb = words[0].Text;

        switch (verb)
        {
            case "step":
            {
                // `step <n> cells [forward|back|left|right]` (64a): the count defaults to one
                // cell and the direction to forward, so `step cells` and `step 2 cells left`
                // are the whole vocabulary. The actor is always `me` (this sheet) — tile
                // movement is the mover's own verb, like `move`.
                spec.Verb = ActionVerb.Step;
                spec.Dir = "forward";
                spec.Number = 1;
                spec.HasNumber = true;
                int i = 1;
                if (i < words.Count && words[i].Type == TokenType.Number)
                {
                    spec.Number = words[i].Number;
                    i++;
                }
                if (IsWord(words, i, "cells") || IsWord(words, i, "cell"))
                    i++;
                if (i < words.Count)
                    spec.Dir = words[i].Text;
                break;
            }

            case "snap":
                // `snap to grid` (64a) — the standalone settle. Any other `snap …` stays
                // Unknown and warns once, as before.
                if (IsWord(words, 1, "to") && IsWord(words, 2, "grid"))
                    spec.Verb = ActionVerb.SnapToGrid;
                break;

            case "fall":
            {
                // `fall <n> cells [speed <n>]` (Task 65.4): cell-quantised gravity descent.
                // `fall cells` / `fall` alone drops one cell; `speed <n>` takes a number, a
                // variable or arithmetic (`speed my FallSpeed`) and paces one cell at a time.
                // Leftover words that are not the optional `speed` stay Unknown.
                int i = 1;
                int cells = 1;
                if (i < words.Count && words[i].Type == TokenType.Number)
                {
                    cells = (int)Math.Round(words[i].Number);
                    i++;
                }
                if (IsWord(words, i, "cells") || IsWord(words, i, "cell"))
                    i++;
                ValueNode speed = null;
                if (IsWord(words, i, "speed") && i + 1 < words.Count)
                {
                    List<Token> tail = words.GetRange(i + 1, words.Count - i - 1);
                    EventRuntime.TryReadCellSide(tail, out speed);
                    i = words.Count;
                }
                if (i == words.Count && cells >= 1)
                {
                    spec.Verb = ActionVerb.Fall;
                    spec.FallCells = cells;
                    spec.FallSpeedNode = speed;
                }
                break;
            }

            case "lock":
                // `lock to grid` (Task 65.4) — the piece's lock verb. `lock cursor` is read
                // before the word table (CursorNode), so only `to grid` is handled here.
                if (IsWord(words, 1, "to") && IsWord(words, 2, "grid"))
                    spec.Verb = ActionVerb.LockToGrid;
                break;

            case "move":
            {
                // `move <thing> to cell <x>,<z>` (Task 65.1): a cell placement for a named
                // actor, not the walk verb. A `to cell` that does not read as a cell pair warns
                // once as an unknown action instead of walking a thing called `to`.
                int toCell = -1;
                for (int i = 2; i + 1 < words.Count; i++)
                {
                    if (IsWord(words, i, "to") && IsWord(words, i + 1, "cell"))
                    {
                        toCell = i;
                        break;
                    }
                }
                if (toCell > 1)
                {
                    spec.Thing = Join(words, 1, toCell);
                    if (EventRuntime.TryReadCellPairToEnd(words, toCell + 2, out ValueNode cellX,
                            out ValueNode cellZ))
                    {
                        spec.Verb = ActionVerb.MoveToCell;
                        spec.CellX = cellX;
                        spec.CellZ = cellZ;
                    }
                    else
                    {
                        spec.Verb = ActionVerb.Unknown;
                        spec.Leftover = Join(words, 0, words.Count);
                    }
                    break;
                }
            }
                spec.Verb = ActionVerb.Move;
                if (words.Count >= 2)
                    spec.Dir = words[1].Text;
                // `move toward <thing> [speed <n>] [around walls] [facing forward]` (62f): a chase,
                // so its own verb — the runtime probes and steers toward the thing instead of
                // stepping one fixed direction. Read before the plain `speed` tail, because the
                // chase keeps its speed after the target's name.
                if (IsWord(words, 1, "toward") && words.Count >= 3)
                {
                    spec.Verb = ActionVerb.MoveToward;
                    spec.Thing = words[2].Text;
                    for (int i = 3; i < words.Count; i++)
                    {
                        if (IsWord(words, i, "speed") && i + 1 < words.Count)
                        {
                            if (IsNumber(words, i + 1))
                            {
                                spec.Number = words[i + 1].Number;
                                spec.HasNumber = true;
                                i++;
                            }
                            else if (IsWord(words, i + 1, "my") && i + 2 < words.Count)
                            {
                                spec.AmountNode = new VariableValue { Owner = "my", Name = words[i + 2].Text };
                                i += 2;
                            }
                            else if (words[i + 1].Type == TokenType.Word)
                            {
                                spec.AmountNode = new VariableValue { Name = words[i + 1].Text };
                                i++;
                            }
                        }
                        else if (IsWord(words, i, "around") && IsWord(words, i + 1, "walls"))
                        {
                            spec.AroundWalls = true;
                            i++;
                        }
                        else if (IsWord(words, i, "facing") && IsWord(words, i + 1, "forward"))
                        {
                            spec.Facing = true;
                            i++;
                        }
                    }
                    break;
                }
                if (IsWord(words, 2, "speed") && IsNumber(words, 3))
                {
                    spec.Number = words[3].Number;
                    spec.HasNumber = true;
                }
                else if (IsWord(words, 2, "speed") && words.Count >= 4)
                {
                    // `move forward speed my BulletSpeed` — a bullet's pace is stamped on it by
                    // the weapon, so one sheet serves every projectile (Task 38g).
                    if (IsWord(words, 3, "my") && words.Count >= 5)
                        spec.AmountNode = new VariableValue { Owner = "my", Name = words[4].Text };
                    else if (IsWord(words, 3, "my") || IsWord(words, 3, "other"))
                        spec.AmountNode = new VariableValue { Owner = words[3].Text, Name = words.Count >= 5 ? words[4].Text : "" };
                    else
                        spec.AmountNode = new VariableValue { Name = words[3].Text };
                }
                break;

            case "select":
            {
                // `select me` / `select Marine` / `select all Marine` / `select units near me by 5`
                // (13.7a, Flax ActionWords SelectAction): the plain form adds one actor, the other
                // two replace the selection.
                spec.Verb = ActionVerb.Select;
                if (IsWord(words, 1, "all") && words.Count >= 3)
                {
                    spec.All = true;
                    spec.Thing = words[2].Text;
                    break;
                }
                if (IsWord(words, 1, "units") && IsWord(words, 2, "near") && words.Count >= 4)
                {
                    spec.Near = true;
                    spec.Thing = words[3].Text;
                    spec.Number = 5;
                    spec.HasNumber = true;
                    if (IsWord(words, 4, "by") && IsNumber(words, 5))
                        spec.Number = words[5].Number;
                    break;
                }
                if (words.Count >= 2 && words[1].Type == TokenType.Word)
                    spec.Thing = words[1].Text;
                break;
            }

            case "deselect":
            {
                // `deselect me` / `deselect all` (13.7a).
                spec.Verb = ActionVerb.Deselect;
                if (IsWord(words, 1, "all"))
                {
                    spec.All = true;
                    break;
                }
                if (words.Count >= 2 && words[1].Type == TokenType.Word)
                    spec.Thing = words[1].Text;
                break;
            }

            case "selected":
            {
                // `selected units goto there` / `selected buildings stop` / `selected face Player` —
                // the scoped form, whose order words are parsed when it runs so the dispatcher can
                // hand the same spec to every selected actor (13.7a part C).
                spec.Verb = ActionVerb.Selected;
                int orderIndex = 1;
                if (orderIndex < words.Count && SelectionInfo.TryScopeWord(words[orderIndex].Text, out SelectionOrderScope scope))
                {
                    spec.Scope = scope;
                    orderIndex++;
                }
                spec.OrderWords = new List<Token>();
                for (int i = orderIndex; i < words.Count; i++)
                    spec.OrderWords.Add(words[i]);
                break;
            }

            case "lift":
            {
                // `lift off` / `lift off by 4` (27c-4).
                if (IsWord(words, 1, "off"))
                {
                    spec.Verb = ActionVerb.LiftOff;
                    if (IsWord(words, 2, "by") && IsNumber(words, 3))
                    {
                        spec.HasNumber = true;
                        spec.Number = words[3].Number;
                    }
                }
                break;
            }

            case "land":
                spec.Verb = ActionVerb.Land;
                break;

            case "cancel":
            {
                // `cancel training Marine [at Barracks]` / `cancel build [Barracks]` (13.7d) and
                // `cancel aim` (38a).
                if (IsWord(words, 1, "aim"))
                {
                    spec.Verb = ActionVerb.CancelAim;
                    spec.Leftover = "";
                    break;
                }
                if (IsWord(words, 1, "research") && words.Count >= 3 &&
                    (words[2].Type == TokenType.Str || words[2].Type == TokenType.Word))
                {
                    spec.Verb = ActionVerb.CancelResearch;
                    spec.Thing = words[2].Text;
                    if (IsWord(words, 3, "at") && words.Count >= 5)
                        spec.To = ReadQualifiedThing(words, 4, out int cancelResearchTarget);
                    break;
                }
                if (IsWord(words, 1, "training") && words.Count >= 3 && words[2].Type == TokenType.Word)
                {
                    spec.Verb = ActionVerb.CancelTraining;
                    spec.Thing = words[2].Text;
                    if (IsWord(words, 3, "at") && words.Count >= 5)
                        spec.To = ReadQualifiedThing(words, 4, out int cancelTrainingTarget);
                    break;
                }
                if (IsWord(words, 1, "build"))
                {
                    spec.Verb = ActionVerb.CancelBuild;
                    if (words.Count >= 3 && words[2].Type == TokenType.Word)
                        spec.Thing = words[2].Text;
                    break;
                }
                break;
            }

            case "place":
            {
                // `place Barracks at Mouse on grid by 2` / `place Barracks at there` (13.7d) — the
                // template is a scene actor and the target is where the clone appears.
                spec.Verb = ActionVerb.Place;
                if (words.Count >= 2 && words[1].Type == TokenType.Word)
                    spec.Thing = words[1].Text;
                for (int i = 2; i < words.Count; i++)
                {
                    if (IsWord(words, i, "at") && i + 1 < words.Count)
                    {
                        spec.To = ReadQualifiedThing(words, i + 1, out int placeTarget);
                        i += placeTarget;
                    }
                    else if (IsWord(words, i, "on") && IsWord(words, i + 1, "grid"))
                    {
                        spec.OnGrid = true;
                        i++;
                    }
                    else if (IsWord(words, i, "by") && IsNumber(words, i + 1))
                    {
                        spec.HasGridSize = true;
                        spec.GridSize = words[i + 1].Number;
                        i++;
                    }
                }
                break;
            }

            case "research":
            {
                // `research "Stim Pack" [at Barracks]` (13.7d). Flax accepted the upgrade as a
                // quoted string or a bare word.
                spec.Verb = ActionVerb.Research;
                if (words.Count >= 2 && (words[1].Type == TokenType.Str || words[1].Type == TokenType.Word))
                    spec.Thing = words[1].Text;
                if (IsWord(words, 2, "at") && words.Count >= 4)
                    spec.To = ReadQualifiedThing(words, 3, out int researchTarget);
                break;
            }

            case "train":
            {
                // `train Marine at Barracks` (13.7d). A missing `at` means the acting building.
                spec.Verb = ActionVerb.Train;
                if (words.Count >= 2 && words[1].Type == TokenType.Word)
                    spec.Thing = words[1].Text;
                if (IsWord(words, 2, "at") && words.Count >= 4)
                    spec.To = ReadQualifiedThing(words, 3, out int trainTarget);
                break;
            }

            case "climb":
            {
                // `climb Ladder` / `climb down Ladder` / `climb Ladder speed 1.5` (Flax ActionWords
                // `climb`): take hold of a ladder actor. No speed means the default pace, and
                // `speed my ClimbSpeed` works like every other amount.
                int climbIndex = 1;
                if (IsWord(words, climbIndex, "down"))
                {
                    spec.Dir = "down";
                    climbIndex++;
                }
                if (climbIndex < words.Count && words[climbIndex].Type == TokenType.Word)
                {
                    spec.Verb = ActionVerb.Climb;
                    spec.Thing = words[climbIndex].Text;
                    climbIndex++;
                    if (IsWord(words, climbIndex, "speed"))
                        climbIndex += 1 + ReadAmount(words, climbIndex + 1, spec);
                    spec.Leftover = climbIndex < words.Count ? Join(words, climbIndex, words.Count) : "";
                    break;
                }
                spec.Verb = ActionVerb.Unknown;
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            case "wander":
            {
                // `wander` / `wander speed <n|my Speed>` / `wander speed 1 duration 2` (Flax
                // ActionWords `wander`): a fresh random heading every third of a second to a second,
                // or for the authored duration. The walking itself happens in the tick.
                spec.Verb = ActionVerb.Wander;
                int wanderIndex = 1;
                if (IsWord(words, wanderIndex, "speed"))
                    wanderIndex += 1 + ReadAmount(words, wanderIndex + 1, spec);
                if (IsWord(words, wanderIndex, "duration"))
                {
                    if (!IsNumber(words, wanderIndex + 1))
                    {
                        spec.Verb = ActionVerb.Unknown;
                        spec.Leftover = Join(words, 0, words.Count);
                        break;
                    }
                    spec.Duration = words[wanderIndex + 1].Number;
                    wanderIndex += 2;
                }
                spec.Leftover = wanderIndex < words.Count ? Join(words, wanderIndex, words.Count) : "";
                break;
            }

            case "still":
                // `still` — park and keep facing the target (Flax `ActionVerb.Still`).
                spec.Verb = ActionVerb.Still;
                spec.Leftover = words.Count > 1 ? Join(words, 1, words.Count) : "";
                break;

            case "grab":
            {
                // `grab Crate` (Flax PhysicsGrab): the tune is `my GrabDistance` / `my GrabBreak`,
                // because a held crate is one setting for the whole game, not a number a sheet
                // retypes on every line.
                if (words.Count >= 2 && words[1].Type == TokenType.Word)
                {
                    spec.Verb = ActionVerb.Grab;
                    spec.Thing = words[1].Text;
                    spec.Leftover = words.Count > 2 ? Join(words, 2, words.Count) : "";
                    break;
                }
                spec.Verb = ActionVerb.Unknown;
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            case "aim":
            {
                // `aim down sights` (FPS Phase 4, 62f): the first-person aim, not the ability
                // pick below. It takes no ability name, so it is read before the quoted form.
                if (IsWord(words, 1, "down") && IsWord(words, 2, "sights"))
                {
                    spec.Verb = ActionVerb.AimDownSights;
                    break;
                }
                // `aim "psi storm"` (38a): the ability is quoted, then `at a point|a unit|me`
                // narrows what a click accepts and `for <n> seconds` overrides the 8 s lapse.
                if (IsStr(words, 1))
                {
                    spec.Verb = ActionVerb.Aim;
                    spec.Ability = words[1].Text;
                    spec.Thing = words[1].Text;
                    int aimIndex = 2;
                    if (IsWord(words, aimIndex, "at"))
                    {
                        if (IsWord(words, aimIndex + 1, "a") &&
                            (IsWord(words, aimIndex + 2, "point") || IsWord(words, aimIndex + 2, "unit")))
                        {
                            spec.Accepts = IsWord(words, aimIndex + 2, "point")
                                ? TargetAccepts.Point
                                : TargetAccepts.Unit;
                            aimIndex += 3;
                        }
                        else if (IsWord(words, aimIndex + 1, "me"))
                        {
                            spec.Accepts = TargetAccepts.Me;
                            aimIndex += 2;
                        }
                        else
                        {
                            spec.Verb = ActionVerb.Unknown;
                            spec.Leftover = Join(words, 0, words.Count);
                            break;
                        }
                    }
                    if (IsWord(words, aimIndex, "for") && IsNumber(words, aimIndex + 1) &&
                        IsWord(words, aimIndex + 2, "seconds"))
                    {
                        spec.Duration = words[aimIndex + 1].Number;
                        aimIndex += 3;
                    }
                    spec.Leftover = aimIndex < words.Count ? Join(words, aimIndex, words.Count) : "";
                    break;
                }
                spec.Verb = ActionVerb.Unknown;
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            case "damage":
            {
                // `damage area around <spot> by <n> [<type>] [for radius <r>]` (38a): the AoE
                // primitive. The spot is an actor, `there`, or the pick an `aim` just made.
                if (IsWord(words, 1, "area") && IsWord(words, 2, "around"))
                {
                    int damageIndex = 3;
                    string spot;
                    if (IsWord(words, damageIndex, "my") && IsWord(words, damageIndex + 1, "aim") &&
                        IsWord(words, damageIndex + 2, "target"))
                    {
                        spot = "my aim target";
                        damageIndex += 3;
                    }
                    else if (IsWord(words, damageIndex, "my") && IsWord(words, damageIndex + 1, "aim"))
                    {
                        spot = "my aim";
                        damageIndex += 2;
                    }
                    else
                    {
                        spot = ReadQualifiedThing(words, damageIndex, out int spotUsed);
                        damageIndex += spotUsed;
                    }
                    if (!string.IsNullOrEmpty(spot) && IsWord(words, damageIndex, "by"))
                    {
                        spec.Thing = spot;
                        damageIndex += 1 + ReadAmount(words, damageIndex + 1, spec);
                        // `... by 30 fire` — the type comes before the radius qualifier.
                        if (damageIndex < words.Count && words[damageIndex].Type == TokenType.Word &&
                            !IsWord(words, damageIndex, "for"))
                        {
                            spec.Type = words[damageIndex].Text.ToLowerInvariant();
                            spec.HasType = true;
                            damageIndex++;
                        }
                        if (IsWord(words, damageIndex, "for") && IsWord(words, damageIndex + 1, "radius"))
                            damageIndex += 2 + ReadRadius(words, damageIndex + 2, spec);
                        spec.Verb = ActionVerb.DamageArea;
                        spec.Leftover = damageIndex < words.Count ? Join(words, damageIndex, words.Count) : "";
                        break;
                    }
                }
                // `damage <target> by <n> [<type>]` (38a): one actor, one typed hit.
                if (words.Count >= 4)
                {
                    string target;
                    int targetUsed;
                    if (IsWord(words, 1, "my") && IsWord(words, 2, "aim") && IsWord(words, 3, "target"))
                    {
                        target = "my aim target";
                        targetUsed = 3;
                    }
                    else
                    {
                        target = ReadQualifiedThing(words, 1, out targetUsed);
                    }
                    int hitIndex = 1 + targetUsed;
                    if (!string.IsNullOrEmpty(target) && IsWord(words, hitIndex, "by"))
                    {
                        spec.Thing = target;
                        hitIndex += 1 + ReadAmount(words, hitIndex + 1, spec);
                        if (hitIndex < words.Count && words[hitIndex].Type == TokenType.Word)
                        {
                            spec.Type = words[hitIndex].Text.ToLowerInvariant();
                            spec.HasType = true;
                            hitIndex++;
                        }
                        spec.Verb = ActionVerb.Damage;
                        spec.Leftover = hitIndex < words.Count ? Join(words, hitIndex, words.Count) : "";
                        break;
                    }
                }
                spec.Verb = ActionVerb.Unknown;
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            case "attack":
            {
                // `attack Enemy` / `attack there`, and the two-word `attack move to X` the
                // hyphen-less spelling produces. `attack to X` is accepted too.
                int attackIndex = 1;
                if (IsWord(words, attackIndex, "move"))
                {
                    attackIndex++;
                    spec.Verb = ActionVerb.AttackMove;
                    if (IsWord(words, attackIndex, "to"))
                        attackIndex++;
                }
                else
                {
                    spec.Verb = ActionVerb.Attack;
                    if (IsWord(words, attackIndex, "to"))
                        attackIndex++;
                }
                if (attackIndex < words.Count)
                    spec.Thing = Join(words, attackIndex, words.Count);
                spec.Leftover = attackIndex < words.Count ? Join(words, attackIndex, words.Count) : "";
                break;
            }

            case "attack-move":
            {
                spec.Verb = ActionVerb.AttackMove;
                int moveIndex = 1;
                if (IsWord(words, moveIndex, "to"))
                    moveIndex++;
                if (moveIndex < words.Count)
                    spec.Thing = Join(words, moveIndex, words.Count);
                spec.Leftover = moveIndex < words.Count ? Join(words, moveIndex, words.Count) : "";
                break;
            }

            case "gather":
            {
                spec.Verb = ActionVerb.Gather;
                int gatherIndex = 1;
                if (IsWord(words, gatherIndex, "from"))
                    gatherIndex++;
                if (gatherIndex < words.Count)
                    spec.Thing = Join(words, gatherIndex, words.Count);
                spec.Leftover = gatherIndex < words.Count ? Join(words, gatherIndex, words.Count) : "";
                break;
            }

            case "repair":
            {
                spec.Verb = ActionVerb.Repair;
                int repairIndex = 1;
                if (repairIndex < words.Count)
                    spec.Thing = Join(words, repairIndex, words.Count);
                spec.Leftover = repairIndex < words.Count ? Join(words, repairIndex, words.Count) : "";
                break;
            }

            case "hold":
                // `hold position` — the RTS park (Flax `HoldPosition`). `hold inventory slot`
                // never reaches here: the parser keeps that line for the bag (see EventParser).
                if (IsWord(words, 1, "position"))
                    spec.Verb = ActionVerb.HoldPosition;
                break;

            case "clear":
                // `clear orders` — drop the queue without leaving a stop/hold behind.
                if (IsWord(words, 1, "orders"))
                    spec.Verb = ActionVerb.ClearOrders;
                break;

            case "stop":
                // A bare `stop` is the RTS cancel; the `stop <thing>` forms below are the other
                // stop words, and only fall through to the order when none of them match.
                spec.Verb = ActionVerb.StopOrder;
                if (IsWord(words, 1, "moving"))
                    spec.Verb = ActionVerb.StopMoving;
                else if (IsWord(words, 1, "climbing"))
                    spec.Verb = ActionVerb.StopClimbing;
                else if (IsWord(words, 1, "grabbing"))
                    spec.Verb = ActionVerb.StopGrab;
                else if (IsWord(words, 1, "aiming"))
                    spec.Verb = ActionVerb.StopAiming;
                else if (IsWord(words, 1, "this") && IsWord(words, 2, "event"))
                    spec.Verb = ActionVerb.StopEvent;
                else if (IsWord(words, 1, "repeating") || IsWord(words, 1, "repeat"))
                    spec.Verb = ActionVerb.StopRepeat;
                else if (IsWord(words, 1, "particle") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.StopParticle;
                    spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "sound") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.StopSound;
                    spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "music"))
                    spec.Verb = ActionVerb.StopMusic;
                else if (IsWord(words, 1, "anim"))
                {
                    // `stop anim` (optionally `stop anim on <thing>`) halts playback on the
                    // chosen backend. `stop anim upper body` names a Flax animation slot this
                    // engine cannot address, so it stays unknown instead of cancelling orders.
                    if (words.Count == 2)
                        spec.Verb = ActionVerb.StopAnimation;
                    else if (IsWord(words, 2, "on") && words.Count >= 4)
                    {
                        spec.Verb = ActionVerb.StopAnimation;
                        spec.To = words[3].Text;
                    }
                    else
                    {
                        spec.Verb = ActionVerb.Unknown;
                        spec.Leftover = Join(words, 0, words.Count);
                    }
                }
                break;

            case "fade":
                if (IsWord(words, 1, "music") && IsWord(words, 2, "to") && IsNumber(words, 3) && IsWord(words, 4, "in") && IsNumber(words, 5))
                {
                    spec.Verb = ActionVerb.FadeMusic;
                    spec.Number = words[3].Number;
                    spec.HasNumber = true;
                    spec.Duration = words[5].Number;
                }
                break;

            case "duck":
                if (IsWord(words, 1, "music") && IsWord(words, 2, "by") && IsNumber(words, 3) && IsWord(words, 4, "for") && IsNumber(words, 5))
                {
                    spec.Verb = ActionVerb.DuckMusic;
                    spec.Number = words[3].Number;
                    spec.HasNumber = true;
                    spec.Duration = words[5].Number;
                }
                break;

            case "jump":
            {
                // `jump` / `jump again` / `jump strength 3.5` / `jump strength my JumpPower` /
                // `jump again strength 4` (Flax ActionWords `jump`): the strength belongs to *this*
                // take-off — it is not stored for later jumps — and `again` is the counted air
                // take-off that spends one of the actor's `my Jumps`.
                spec.Verb = ActionVerb.Jump;
                spec.Again = IsWord(words, 1, "again");
                int jumpIndex = spec.Again ? 2 : 1;
                if (IsWord(words, jumpIndex, "strength"))
                    ReadAmount(words, jumpIndex + 1, spec);
                break;
            }

            case "wall":
                if (IsWord(words, 1, "jump"))
                {
                    spec.Verb = ActionVerb.WallJump;
                    if (IsWord(words, 2, "strength"))
                        ReadAmount(words, 3, spec);
                }
                break;

            case "bounce":
                // `bounce` — a projectile reflects off what it just hit (Flax `BounceProjectile`),
                // not an actor hop.
                spec.Verb = ActionVerb.Bounce;
                break;

            case "explode":
            case "explosive":
                // `explode` / `explode radius 3.2` (Flax `ExplodeProjectile`): the blast where
                // this projectile stopped, radius qualifier overriding the weapon's `my blast`.
                // `explode cross <n>` (64 follow-up) is the port-native Bomberman variant: a
                // grid cross stopped by walls and crates, `<n>` counted in cells.
                spec.Verb = ActionVerb.Explode;
                if (IsWord(words, 1, "radius"))
                    ReadAmount(words, 2, spec);
                else if (IsWord(words, 1, "cross"))
                {
                    spec.CrossBlast = true;
                    ReadAmount(words, 2, spec);
                }
                break;

            case "respray":
                // `respray me` / `respray <thing>` (GTA2 §7, Part A): restores health, stops the
                // vehicle, resets its colour and clears the global WantedLevel.
                if (words.Count >= 2)
                {
                    spec.Verb = ActionVerb.Respray;
                    spec.Thing = Join(words, 1, words.Count);
                    spec.Leftover = "";
                }
                break;

            case "enter":
            {
                // `enter <thing>` (GTA2 gameplay trigger upgrade, item 7): the actor becomes an
                // occupant of that vehicle, and its driver when the vehicle has none.
                if (words.Count >= 2)
                {
                    spec.Verb = ActionVerb.EnterVehicle;
                    spec.Thing = Join(words, 1, words.Count);
                    spec.Leftover = "";
                }
                break;
            }

            case "exit":
                // `exit vehicle` / `exit` — leave the vehicle this actor is in.
                if (words.Count == 1 || (words.Count == 2 && IsWord(words, 1, "vehicle")))
                {
                    spec.Verb = ActionVerb.ExitVehicle;
                    spec.Leftover = "";
                }
                break;

            case "drive":
            {
                // `drive forward|back [speed <n>] [accel <n>] [drag <n>]` (Task 67): the vehicle
                // throttle for this tick. The qualifiers read in any order, each a number or a
                // value (`my Accel`); anything else stays Unknown and warns once.
                if (words.Count >= 2 &&
                    (IsWord(words, 1, "forward") || IsWord(words, 1, "back") || IsWord(words, 1, "backward")) &&
                    ReadVehicleQualifiers(words, 2, spec))
                {
                    spec.Verb = ActionVerb.Drive;
                    spec.Dir = IsWord(words, 1, "forward") ? "forward" : "back";
                    spec.Leftover = "";
                    break;
                }
                spec.Verb = ActionVerb.Unknown;
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            case "steer":
            {
                // `steer left|right [speed <deg/s>] [accel <deg/s²>] [drag <deg/s²>]` (Task 67):
                // the target turn rate for this tick, scaled by deltaTime.
                if (words.Count >= 2 &&
                    (IsWord(words, 1, "left") || IsWord(words, 1, "right")) &&
                    ReadVehicleQualifiers(words, 2, spec))
                {
                    spec.Verb = ActionVerb.Steer;
                    spec.Dir = words[1].Text;
                    spec.Leftover = "";
                    break;
                }
                spec.Verb = ActionVerb.Unknown;
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            case "coast":
                if (words.Count == 1)
                {
                    spec.Verb = ActionVerb.Coast;
                    spec.Leftover = "";
                }
                break;

            case "brake":
                if (words.Count == 1)
                {
                    spec.Verb = ActionVerb.Brake;
                    spec.Leftover = "";
                }
                else
                    spec.Leftover = Join(words, 0, words.Count);
                break;

            case "turn":
            {
                // `turn toward <thing> [at <deg/s>]` (optional transform task convenience): the
                // continuous tracker `TickWander` steps every tick, like `face` but yaw and pitch
                // and with an optional turn-rate cap in degrees per second. `at` takes a number or
                // a value such as `my TurnRate`. No `at` uses `TurnToward.DefaultRate`.
                if (IsWord(words, 1, "toward"))
                {
                    string toward = ReadQualifiedThing(words, 2, out int towardUsed);
                    if (!string.IsNullOrEmpty(toward))
                    {
                        spec.Verb = ActionVerb.TurnToward;
                        spec.Thing = toward;
                        int turnAt = 2 + towardUsed;
                        if (IsWord(words, turnAt, "at"))
                        {
                            var amount = new ActionSpec();
                            if (ReadAmount(words, turnAt + 1, amount) > 0)
                            {
                                spec.AmountNode = amount.AmountNode;
                                if (amount.HasNumber)
                                {
                                    spec.Number = amount.Number;
                                    spec.HasNumber = true;
                                }
                            }
                        }
                    }
                    break;
                }
                // `turn by <degrees> [on grid]` (Task 65.3): an exact relative turn for a
                // falling piece. Positive degrees turn right (like `turn right`); `on grid`
                // rounds the yaw to a quarter turn and snaps the actor and its children onto
                // cell centres. Any other `turn by …` stays Unknown and warns once.
                if (IsWord(words, 1, "by"))
                {
                    if (words.Count >= 3 && words[2].Type == TokenType.Number)
                    {
                        spec.Verb = ActionVerb.Turn;
                        spec.Dir = "by";
                        spec.Number = words[2].Number;
                        spec.HasNumber = true;
                        if (IsWord(words, 3, "on") && IsWord(words, 4, "grid"))
                            spec.OnGrid = true;
                    }
                    break;
                }
                spec.Verb = ActionVerb.Turn;
                if (words.Count >= 2)
                    spec.Dir = words[1].Text;
                // `turn left 2` / `turn left degrees 2` / `turn left degrees my TurnSpeed`
                // Index 2 may be the optional word "degrees"; the amount starts at 2 or 3.
                int turnAmountAt = IsWord(words, 2, "degrees") ? 3 : 2;
                if (ReadAmount(words, turnAmountAt, spec) > 0)
                    spec.HasNumber = true;
                break;
            }

            case "look":
                if (IsWord(words, 1, "at") && words.Count >= 3)
                {
                    spec.Verb = ActionVerb.LookAt;
                    spec.Thing = words[2].Text;
                    // `look at there from camera` / `from AimOrigin`: measure the heading from a
                    // stable point instead of the actor itself, so walking does not swing the aim.
                    if (words.Count >= 5 && IsWord(words, 3, "from"))
                        spec.To = words[4].Text;
                }
                break;

            case "face":
                spec.Verb = ActionVerb.Face;
                if (words.Count >= 2)
                    spec.Thing = words[1].Text;
                break;

            case "goto":
            {
                // `goto <thing>` reads the thing first (a `nearest`/`random` qualifier belongs to
                // it), then `speed`, `by` and `facing forward` in any order — Flax's one loop, so
                // `goto Enemy by 70 facing forward speed 40` reads the same as the plainer order.
                spec.Verb = ActionVerb.Goto;
                if (words.Count < 2)
                    break;
                string thing = ReadQualifiedThing(words, 1, out int thingUsed);
                spec.Thing = thing;
                int index = 1 + thingUsed;
                while (index < words.Count)
                {
                    if (IsWord(words, index, "by") && IsNumber(words, index + 1))
                    {
                        spec.StopDistance = words[index + 1].Number;
                        spec.HasStop = true;
                        index += 2;
                        continue;
                    }
                    if (IsWord(words, index, "speed"))
                    {
                        // A literal is kept as written; `speed my Speed` is read when the walk runs.
                        int speedUsed = ReadAmount(words, index + 1, spec);
                        if (speedUsed > 0)
                        {
                            index += 1 + speedUsed;
                            continue;
                        }
                    }
                    if (IsWord(words, index, "facing") && IsWord(words, index + 1, "forward"))
                    {
                        spec.Facing = true;
                        index += 2;
                        continue;
                    }
                    index++;
                }
                break;
            }

            case "fly":
            {
                // `fly to LZ at 120` — Flax `ActionWords.cs:945`: raise to that height and fly the
                // straight line there. `at my CruiseHeight` keeps the variable and reads it when
                // the word runs; without the `at <height>` clause the word is unknown, as in Flax.
                int flyIndex = 1;
                if (IsWord(words, flyIndex, "to"))
                    flyIndex++;
                string flySpot = ReadQualifiedThing(words, flyIndex, out int flyUsed);
                int flyAt = flyIndex + flyUsed;
                if (!string.IsNullOrEmpty(flySpot) && IsWord(words, flyAt, "at"))
                {
                    int heightUsed = ReadAmount(words, flyAt + 1, spec);
                    if (heightUsed > 0)
                    {
                        spec.Verb = ActionVerb.Fly;
                        spec.Thing = flySpot;
                        break;
                    }
                }
                spec.Verb = ActionVerb.Unknown;
                break;
            }

            case "teleport":
                spec.Verb = ActionVerb.Teleport;
                if (words.Count >= 2)
                    spec.Thing = words[1].Text;
                if (IsWord(words, 2, "to") && words.Count >= 4)
                    spec.To = words[3].Text;
                break;

            case "scale":
                spec.Verb = ActionVerb.Scale;
                if (IsNumber(words, 1))
                {
                    spec.Number = words[1].Number;
                    spec.HasNumber = true;
                }
                else if (words.Count >= 4 && IsWord(words, 2, "to") && IsNumber(words, 3))
                {
                    spec.Thing = words[1].Text;
                    spec.Number = words[3].Number;
                    spec.HasNumber = true;
                }
                break;

            case "tween":
            {
                // `tween <thing> position to <actor> in <s>`, and the alpha/scale/color forms
                // (33). Flax's own shapes: `tween PausePanel alpha to 0 in 0.3`,
                // `tween PausePanel color to "1 0 0" in 0.5 easing ease out`.
                int tweenIndex = 1;
                string subject = ReadQualifiedThing(words, tweenIndex, out int subjectUsed);
                tweenIndex += subjectUsed;
                if (string.IsNullOrEmpty(subject) || tweenIndex >= words.Count)
                {
                    spec.Verb = ActionVerb.Unknown;
                    spec.Leftover = Join(words, 0, words.Count);
                    break;
                }
                bool knownTween = true;
                switch (words[tweenIndex].Text)
                {
                    case "position": spec.TweenProperty = TweenKind.Position; break;
                    case "alpha": spec.TweenProperty = TweenKind.Alpha; break;
                    case "scale": spec.TweenProperty = TweenKind.Scale; break;
                    case "color": spec.TweenProperty = TweenKind.Color; break;
                    default: knownTween = false; break;
                }
                if (!knownTween)
                {
                    spec.Verb = ActionVerb.Unknown;
                    spec.Leftover = Join(words, 0, words.Count);
                    break;
                }
                spec.Thing = subject;
                tweenIndex++;
                if (!IsWord(words, tweenIndex, "to"))
                {
                    spec.Verb = ActionVerb.Unknown;
                    spec.Leftover = Join(words, 0, words.Count);
                    break;
                }
                tweenIndex++;
                if (spec.TweenProperty == TweenKind.Position)
                {
                    spec.TweenTarget = ReadQualifiedThing(words, tweenIndex, out int targetUsed);
                    tweenIndex += targetUsed;
                }
                else if (spec.TweenProperty == TweenKind.Color)
                {
                    if (!IsStr(words, tweenIndex))
                    {
                        spec.Verb = ActionVerb.Unknown;
                        spec.Leftover = Join(words, 0, words.Count);
                        break;
                    }
                    spec.TweenColor = words[tweenIndex].Text;
                    tweenIndex++;
                }
                else
                {
                    tweenIndex += ReadAmount(words, tweenIndex, spec);
                    spec.TweenValue = spec.AmountNode;
                }
                double duration = 0.25;
                if (IsWord(words, tweenIndex, "in"))
                {
                    tweenIndex++;
                    int used = ReadAmount(words, tweenIndex, spec);
                    tweenIndex += used;
                    if (used == 1)
                        duration = spec.Number;
                    else if (used > 0)
                        spec.TweenDuration = spec.AmountNode;
                }
                if (IsWord(words, tweenIndex, "easing"))
                {
                    tweenIndex++;
                    if (IsWord(words, tweenIndex, "linear"))
                    {
                        spec.Easing = "linear";
                        tweenIndex++;
                    }
                    else if (IsWord(words, tweenIndex, "ease") && IsWord(words, tweenIndex + 1, "in") &&
                             IsWord(words, tweenIndex + 2, "out"))
                    {
                        spec.Easing = "ease in out";
                        tweenIndex += 3;
                    }
                    else if (IsWord(words, tweenIndex, "ease") && IsWord(words, tweenIndex + 1, "in"))
                    {
                        spec.Easing = "ease in";
                        tweenIndex += 2;
                    }
                    else if (IsWord(words, tweenIndex, "ease") && IsWord(words, tweenIndex + 1, "out"))
                    {
                        spec.Easing = "ease out";
                        tweenIndex += 2;
                    }
                }
                spec.Duration = duration;
                spec.HasTween = true;
                spec.Verb = ActionVerb.Tween;
                spec.Leftover = tweenIndex < words.Count ? Join(words, tweenIndex, words.Count) : "";
                break;
            }

            case "roll":
                // `roll "Rare" from "Loot"` (38f): one drop at the acting actor.
                if (IsStr(words, 1) && IsWord(words, 2, "from") && IsStr(words, 3))
                {
                    spec.Verb = ActionVerb.RollLoot;
                    spec.Rarity = words[1].Text;
                    spec.Thing = words[3].Text;
                }
                break;

            case "spawn":
                // `spawn item from "Loot" at me` (38f): a weighted table decides the base.
                if (IsWord(words, 1, "item") && IsWord(words, 2, "from") && IsStr(words, 3))
                {
                    spec.Verb = ActionVerb.SpawnLoot;
                    spec.Thing = words[3].Text;
                    if (IsWord(words, 4, "at") && words.Count > 5)
                        spec.To = ReadQualifiedThing(words, 5, out int lootSpotUsed);
                    break;
                }
                spec.Verb = ActionVerb.Spawn;
                if (IsWord(words, 1, "scene") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.SpawnScene;
                    spec.Thing = words[2].Text;
                    ReadSpawnQualifiers(words, 3, spec);
                }
                else if (IsWord(words, 1, "prefab") && IsStr(words, 2))
                {
                    spec.Thing = words[2].Text;
                    ReadSpawnQualifiers(words, 3, spec);
                }
                else
                {
                    if (words.Count >= 2)
                        spec.Thing = words[1].Text;
                    // `spawn Bullet at me offset 0.6` — slide the clone along the spot's forward
                    // axis, in metres (Task 38b; the offset is what keeps a shot out of the
                    // shooter's own collider).
                    ReadSpawnQualifiers(words, 2, spec);
                }
                break;

            case "destroy":
                spec.Verb = ActionVerb.Destroy;
                if (words.Count >= 2)
                    spec.Thing = words[1].Text;
                break;

            case "send":
                if (IsWord(words, 1, "message") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.SendMessage;
                    spec.Thing = words[2].Text;
                    if (IsWord(words, 3, "to") && words.Count >= 5)
                    {
                        if (IsWord(words, 4, "player") && IsNumber(words, 5))
                            spec.To = "player " + words[5].Text;
                        else if (IsWord(words, 4, "all"))
                            spec.To = "all";
                        else if (IsWord(words, 4, "nearest"))
                            spec.To = IsWord(words, 5, "player") ? "nearest" : Join(words, 4, words.Count);
                        else
                            spec.To = Join(words, 4, words.Count);
                    }
                }
                else if (IsWord(words, 1, "event") && IsStr(words, 2))
                {
                    // `send event "respect" [to <target>] [with gang "Loonies" and amount 5]`
                    // (GTA2 language upgrade 4, typed form).
                    if (ReadSendEvent(words, spec))
                    {
                        spec.Verb = ActionVerb.SendEvent;
                        spec.Thing = words[2].Text;
                    }
                }
                break;

            case "player":
                if (IsNumber(words, 1) && IsWord(words, 2, "joins"))
                {
                    spec.Verb = ActionVerb.PlayerJoins;
                    spec.Number = words[1].Number;
                    spec.HasNumber = true;
                }
                else if (IsNumber(words, 1) && IsWord(words, 2, "dies"))
                {
                    spec.Verb = ActionVerb.PlayerDies;
                    spec.Number = words[1].Number;
                    spec.HasNumber = true;
                }
                else if (IsNumber(words, 1) && IsWord(words, 2, "leaves"))
                {
                    spec.Verb = ActionVerb.PlayerLeaves;
                    spec.Number = words[1].Number;
                    spec.HasNumber = true;
                }
                else if (IsNumber(words, 1) && IsWord(words, 2, "kills") && IsWord(words, 3, "player") && IsNumber(words, 4))
                {
                    spec.Verb = ActionVerb.PlayerKills;
                    spec.Number = words[1].Number;
                    spec.HasNumber = true;
                    spec.To = words[4].Text;
                }
                else if (IsNumber(words, 1) && IsWord(words, 2, "uses") && words.Count == 4 &&
                         PlayerInput.TryReadDevice(words[3].Text, out _))
                {
                    spec.Verb = ActionVerb.PlayerUses;
                    spec.Number = words[1].Number;
                    spec.HasNumber = true;
                    spec.Thing = words[3].Text;
                }
                break;

            case "mark":
            {
                // `mark water around Mouse by 3` / `mark land at Mouse` (22b, Flax ActionWords): the
                // kind is a word (land/water/air), the place a target or `Mouse`, and the size
                // `by <n>` in metres — Flax's `by 300` is `by 3` here.
                if (words.Count >= 3 && words[1].Type == TokenType.Word)
                {
                    spec.Verb = ActionVerb.MarkTerrain;
                    spec.Thing = words[1].Text;
                    if (IsWord(words, 2, "around") && words.Count > 3)
                    {
                        spec.To = words[3].Text;
                        if (IsWord(words, 4, "by"))
                            ReadAmount(words, 5, spec);
                    }
                    else if (IsWord(words, 2, "at") && words.Count > 3)
                    {
                        spec.To = words[3].Text;
                    }
                }
                break;
            }

            case "reveal":
            {
                // `reveal area around me by 200` — RTS fog (13.7e, Flax ActionWords). The radius is
                // the `by <n>`; `around <thing>` is accepted but the verb always reveals around the
                // sheet's own actor, as Flax's did.
                if (IsWord(words, 1, "area"))
                {
                    spec.Verb = ActionVerb.RevealArea;
                    if (IsWord(words, 2, "around") && words.Count > 3)
                        spec.To = words[3].Text;
                    if (IsWord(words, 4, "by"))
                        ReadAmount(words, 5, spec);
                }
                break;
            }

            case "hide":
                if (IsWord(words, 1, "group") && words.Count >= 3)
                {
                    // `hide group bag` (32a-1) — before the generic `hide <thing>`.
                    spec.Verb = ActionVerb.HideGroup;
                    spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "area"))
                {
                    // `hide area around me by 200` (13.7e).
                    spec.Verb = ActionVerb.HideArea;
                    if (IsWord(words, 2, "around") && words.Count > 3)
                        spec.To = words[3].Text;
                    if (IsWord(words, 4, "by"))
                        ReadAmount(words, 5, spec);
                }
                else if (IsWord(words, 1, "text"))
                {
                    spec.Verb = ActionVerb.HideText;
                }
                else
                {
                    spec.Verb = ActionVerb.Hide;
                    if (words.Count >= 2)
                        spec.Thing = words[1].Text;
                }
                break;

            case "show":
                if (IsWord(words, 1, "group") && words.Count >= 3)
                {
                    // `show group bag` (32a-1) — before the generic `show <thing>`.
                    spec.Verb = ActionVerb.ShowGroup;
                    spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "text"))
                {
                    spec.Verb = ActionVerb.ShowText;
                    if (IsStr(words, 2))
                        spec.Thing = words[2].Text;
                }
                else
                {
                    spec.Verb = ActionVerb.Show;
                    if (words.Count >= 2)
                        spec.Thing = words[1].Text;
                }
                break;

            case "toggle":
                if (IsWord(words, 1, "crouch"))
                {
                    spec.Verb = ActionVerb.ToggleCrouch;
                }
                else if (IsWord(words, 1, "sprint"))
                {
                    spec.Verb = ActionVerb.ToggleSprint;
                }
                else if (IsWord(words, 1, "light"))
                {
                    spec.Verb = ActionVerb.ToggleLight;
                }
                else
                {
                    spec.Verb = ActionVerb.Toggle;
                    if (words.Count >= 2)
                        spec.Thing = words[1].Text;
                }
                break;

            case "crouch":
                spec.Verb = ActionVerb.Crouch;
                break;

            case "stand":
                spec.Verb = ActionVerb.Stand;
                break;

            case "sprint":
                spec.Verb = ActionVerb.Sprint;
                break;

            case "walk":
                spec.Verb = ActionVerb.Walk;
                break;

            case "push":
            {
                // `push <thing> <direction> [strength <value>] [for <s> seconds]` (Flax ActionWords
                // `push`). The direction is read in the *target's* frame at apply time, and `for`
                // keeps shoving so a knockback lasts long enough to see. The old parse swallowed
                // the whole tail as the target name, so every Flax-shaped line silently missed.
                if (words.Count < 3 || words[1].Type != TokenType.Word || words[2].Type != TokenType.Word ||
                    !IsDirection(words[2].Text))
                {
                    spec.Verb = ActionVerb.Unknown;
                    spec.Leftover = Join(words, 0, words.Count);
                    return spec;
                }
                spec.Verb = ActionVerb.Push;
                spec.Thing = words[1].Text;
                spec.Dir = words[2].Text;
                int pushIndex = 3;
                if (IsWord(words, pushIndex, "strength"))
                    pushIndex += 1 + ReadAmount(words, pushIndex + 1, spec);
                if (IsWord(words, pushIndex, "for") && pushIndex + 2 < words.Count &&
                    words[pushIndex + 1].Type == TokenType.Number && IsWord(words, pushIndex + 2, "seconds"))
                {
                    spec.Duration = words[pushIndex + 1].Number;
                    pushIndex += 3;
                }
                // Parse seeds Leftover with the verb, so a clean parse has to clear it.
                spec.Leftover = pushIndex < words.Count ? Join(words, pushIndex, words.Count) : "";
                break;
            }

            case "enable":
                if (IsWord(words, 1, "light"))
                    spec.Verb = ActionVerb.EnableLight;
                break;

            case "disable":
                if (IsWord(words, 1, "light"))
                    spec.Verb = ActionVerb.DisableLight;
                break;

            case "wait":
                spec.Verb = ActionVerb.Wait;
                if (IsNumber(words, 1))
                {
                    spec.Number = words[1].Number;
                    spec.HasNumber = true;
                }
                else if (IsWord(words, 1, "random") && IsNumber(words, 2) &&
                         IsWord(words, 3, "to") && IsNumber(words, 4))
                {
                    // `wait random 0.5 to 2 seconds` (Flax TryReadWaitSeconds): kept as a range
                    // node and rolled when the wait runs, so every execution waits a fresh time.
                    spec.WaitNode = new RandomRangeValue
                    {
                        Min = new NumberValue { Value = words[2].Number },
                        Max = new NumberValue { Value = words[4].Number },
                    };
                }
                break;

            case "print":
                spec.Verb = ActionVerb.Print;
                spec.Thing = PrintText(words, 1);
                // `print "Score " + my Score` substitutes (Flax print expressions): a top-level
                // `+` word splits the line into parts read live at run time. Without one the
                // line stays the legacy literal print above, byte for byte (`print hello world`
                // still logs the words). A `+` inside a quoted string is one Str token, so it
                // never splits.
                if (words.Exists(w => w.Type == TokenType.Word && w.Text == "+"))
                {
                    spec.PrintParts = new List<ValueNode>();
                    var segment = new List<Token>();
                    for (int i = 1; i <= words.Count; i++)
                    {
                        if (i == words.Count || (words[i].Type == TokenType.Word && words[i].Text == "+"))
                        {
                            if (segment.Count > 0)
                                spec.PrintParts.Add(TriggerClassifier.ReadValue(segment, 0));
                            segment = new List<Token>();
                        }
                        else
                        {
                            segment.Add(words[i]);
                        }
                    }
                }
                break;

            case "watch":
                // `watch <value>` (round 2 §11.3): one value, read with the amount reader;
                // the raw words stay in Thing as the log label and the change-table key.
                if (words.Count < 2)
                {
                    spec.Verb = ActionVerb.Unknown;
                    spec.Leftover = Join(words, 0, words.Count);
                    break;
                }
                spec.Verb = ActionVerb.Watch;
                ReadAmount(words, 1, spec);
                spec.Thing = PrintText(words, 1);
                break;

            case "use":
                spec.Verb = ActionVerb.Use;
                if (words.Count >= 2)
                    spec.Thing = words[1].Text;
                if (words.Count >= 4 && (IsWord(words, 2, "with") || IsWord(words, 2, "on")))
                    spec.To = words[3].Text;
                break;

            case "debug":
            {
                // `debug sight <n>` / `debug sight <n> post <thing> by <n>` / `debug post <thing>
                // by <n>` are the editor-play sight overlay (Flax `SightDebug`), and `debug off`
                // drops it. This port counts metres, so the radius a sheet writes is metres.
                // Every other `debug ...` stays the long-standing alias for `print`, because the
                // sheets use it as a readout.
                if (IsWord(words, 1, "off") && words.Count == 2)
                {
                    spec.Verb = ActionVerb.DebugOff;
                    spec.Leftover = "";
                    break;
                }
                if (IsWord(words, 1, "sight") || IsWord(words, 1, "post"))
                {
                    int debugIndex = 1;
                    if (IsWord(words, debugIndex, "sight") && IsNumber(words, debugIndex + 1))
                    {
                        spec.SightRadius = words[debugIndex + 1].Number;
                        spec.HasSightRadius = true;
                        debugIndex += 2;
                    }
                    if (IsWord(words, debugIndex, "post") && debugIndex + 3 < words.Count &&
                        IsWord(words, debugIndex + 2, "by") && IsNumber(words, debugIndex + 3))
                    {
                        spec.Thing = words[debugIndex + 1].Text;
                        spec.PostRadius = words[debugIndex + 3].Number;
                        spec.HasPostRadius = true;
                        debugIndex += 4;
                    }
                    // A `debug` overlay that lost a number is not a readout either: it stays
                    // unknown, so the sheet is told the shape it needs instead of printing it.
                    spec.Verb = spec.HasSightRadius || spec.HasPostRadius
                        ? ActionVerb.DebugSight
                        : ActionVerb.Unknown;
                    spec.Leftover = debugIndex < words.Count ? Join(words, debugIndex, words.Count) : "";
                    break;
                }
                spec.Verb = ActionVerb.Print;
                spec.Thing = PrintText(words, 1);
                break;
            }

            case "play":
                if (IsWord(words, 1, "sound") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.PlaySound;
                    spec.Thing = words[2].Text;
                    if (IsWord(words, 3, "at") && words.Count >= 5)
                        spec.To = words[4].Text;
                }
                else if (IsWord(words, 1, "music"))
                {
                    spec.Verb = ActionVerb.PlayMusic;
                    if (IsWord(words, 2, "random") && IsWord(words, 3, "from") && IsStr(words, 4))
                    {
                        spec.Random = true;
                        spec.Thing = words[4].Text;
                    }
                    else if (IsStr(words, 2))
                        spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "anim") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.PlayAnimation;
                    spec.Thing = words[2].Text;
                    int ai = 3;
                    if (IsWord(words, ai, "on") && words.Count >= ai + 2)
                    {
                        spec.To = words[ai + 1].Text;
                        ai += 2;
                    }
                    // `length <s>` — optional now: an Animator state reports its length, while
                    // the legacy Animation component exposes no length, so a clip still needs
                    // the sheet's value for `reaches <n>%` / `hits` percentages (and as the
                    // timer fallback for `ends`).
                    if (IsWord(words, ai, "length") && ai + 1 < words.Count && IsNumber(words, ai + 1))
                    {
                        spec.Length = words[ai + 1].Number;
                        spec.HasLength = true;
                        ai += 2;
                    }
                    // `hits "<marker>" at <n>%` — the marker's time as a percentage of the
                    // state/clip: poll `when anim "…" hits "…"` times it against engine
                    // normalized progress (the Animator API exposes no clip-event list).
                    if (IsWord(words, ai, "hits") && ai + 3 < words.Count && IsStr(words, ai + 1) &&
                        IsWord(words, ai + 2, "at") && TryPercent(words[ai + 3].Text, out double markerPercent))
                    {
                        spec.Marker = words[ai + 1].Text;
                        spec.MarkerPercent = markerPercent;
                        spec.HasMarker = true;
                    }
                }
                else if (IsWord(words, 1, "particle") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.PlayParticle;
                    spec.Thing = words[2].Text;
                }
                break;

            case "rebind":
                spec.Verb = ActionVerb.Rebind;
                spec.Thing = Join(words, 1, words.Count);
                break;

            case "bind":
            {
                int to = FindWord(words, "to");
                if (to > 0)
                {
                    spec.Verb = ActionVerb.Bind;
                    spec.Thing = Join(words, 1, to);
                    spec.To = Join(words, to + 1, words.Count);
                }
                break;
            }

            case "save":
                // `save game` / `save game to "slot"` (40e) — the whole run into a slot. Read
                // before `save checkpoint`, because both start with `save`.
                if (IsWord(words, 1, "game"))
                {
                    if (words.Count == 2)
                        spec.Verb = ActionVerb.SaveGame;
                    else if (words.Count == 4 && IsWord(words, 2, "to") && IsStr(words, 3))
                    {
                        spec.Verb = ActionVerb.SaveGame;
                        spec.Thing = words[3].Text;
                    }
                    else
                    {
                        spec.Verb = ActionVerb.Unknown;
                        spec.Leftover = Join(words, 0, words.Count);
                    }
                    break;
                }
                // `save checkpoint` writes this actor's own pose (40a). `save stats` and
                // `save bindings` never reach here as actions: the parser makes them statement
                // lines `save` still reads, and `save bindings` keeps its own verb below.
                if (IsWord(words, 1, "checkpoint"))
                {
                    spec.Verb = ActionVerb.SaveCheckpoint;
                    spec.Leftover = words.Count > 2 ? Join(words, 2, words.Count) : "";
                }
                else if (IsWord(words, 1, "bindings"))
                    spec.Verb = ActionVerb.SaveBindings;
                break;

            case "respawn":
            {
                // `respawn at Checkpoint2` (Flax ActionWords `respawn`): a thing to come back at,
                // read like every other target. The shape is strict, so a misspelling is unknown
                // rather than a warp to nowhere.
                if (IsWord(words, 1, "at"))
                {
                    string respawnTarget = ReadQualifiedThing(words, 2, out int respawnUsed);
                    if (respawnTarget != null)
                    {
                        spec.Verb = ActionVerb.Respawn;
                        spec.To = respawnTarget;
                        spec.Leftover = 2 + respawnUsed < words.Count
                            ? Join(words, 2 + respawnUsed, words.Count)
                            : "";
                        break;
                    }
                }
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            // `navigate up|down|left|right` (32a-3): one focus step. A word that is not a
            // direction leaves the line unknown, so the runtime warns instead of moving the
            // focus somewhere arbitrary.
            case "navigate":
            {
                FocusDirection? focusStep = words.Count >= 2
                    ? FocusNavigation.ParseDirection(words[1].Text)
                    : (FocusDirection?)null;
                if (focusStep.HasValue)
                {
                    spec.Verb = ActionVerb.Navigate;
                    spec.Dir = FocusNavigation.DirectionName(focusStep.Value);
                    spec.Leftover = words.Count > 2 ? Join(words, 2, words.Count) : "";
                }
                break;
            }

            // `focus <thing>` / `unfocus <thing>` (32a-2): a UI control, not a variable. The
            // target takes the same shapes every other thing does (`NameBox`, `nearest Button`).
            case "focus":
            {
                string focusTarget = ReadQualifiedThing(words, 1, out int focusUsed);
                if (!string.IsNullOrEmpty(focusTarget))
                {
                    spec.Verb = ActionVerb.Focus;
                    spec.Thing = focusTarget;
                    spec.Leftover = 1 + focusUsed < words.Count ? Join(words, 1 + focusUsed, words.Count) : "";
                }
                break;
            }

            case "unfocus":
            {
                string unfocusTarget = ReadQualifiedThing(words, 1, out int unfocusUsed);
                if (!string.IsNullOrEmpty(unfocusTarget))
                {
                    spec.Verb = ActionVerb.Unfocus;
                    spec.Thing = unfocusTarget;
                    spec.Leftover = 1 + unfocusUsed < words.Count ? Join(words, 1 + unfocusUsed, words.Count) : "";
                }
                break;
            }

            case "enemy":
                if (IsWord(words, 1, "type") && words.Count >= 3)
                {
                    spec.Verb = ActionVerb.EnemyType;
                    spec.Thing = words[2].Text;
                }
                break;

            case "next":
                if (IsWord(words, 1, "level"))
                    spec.Verb = ActionVerb.NextLevel;
                break;

            case "loop":
                if (IsWord(words, 1, "music"))
                {
                    spec.Verb = ActionVerb.LoopMusic;
                    if (IsWord(words, 2, "random") && IsWord(words, 3, "from") && IsStr(words, 4))
                    {
                        spec.Random = true;
                        spec.Thing = words[4].Text;
                    }
                    else if (IsStr(words, 2))
                        spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "anim") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.PlayAnimation;
                    spec.Thing = words[2].Text;
                    int ai = 3;
                    if (IsWord(words, ai, "on") && words.Count >= ai + 2)
                    {
                        spec.To = words[ai + 1].Text;
                        ai += 2;
                    }
                    // `length <s>` — optional now: an Animator state reports its length, while
                    // the legacy Animation component exposes no length, so a clip still needs
                    // the sheet's value for `reaches <n>%` / `hits` percentages (and as the
                    // timer fallback for `ends`).
                    if (IsWord(words, ai, "length") && ai + 1 < words.Count && IsNumber(words, ai + 1))
                    {
                        spec.Length = words[ai + 1].Number;
                        spec.HasLength = true;
                        ai += 2;
                    }
                    // `hits "<marker>" at <n>%` — the marker's time as a percentage of the
                    // state/clip: poll `when anim "…" hits "…"` times it against engine
                    // normalized progress (the Animator API exposes no clip-event list).
                    if (IsWord(words, ai, "hits") && ai + 3 < words.Count && IsStr(words, ai + 1) &&
                        IsWord(words, ai + 2, "at") && TryPercent(words[ai + 3].Text, out double markerPercent))
                    {
                        spec.Marker = words[ai + 1].Text;
                        spec.MarkerPercent = markerPercent;
                        spec.HasMarker = true;
                    }
                }
                break;

            case "autosave":
                // `autosave` stands alone and always writes the fixed slot (40e), so a checkpoint
                // can never overwrite a save the player made on purpose.
                if (words.Count == 1)
                {
                    spec.Verb = ActionVerb.Autosave;
                    spec.Thing = SaveFile.AutosaveSlot;
                }
                else
                {
                    spec.Verb = ActionVerb.Unknown;
                    spec.Leftover = Join(words, 0, words.Count);
                }
                break;

            case "delete":
                // `delete save "slot"` (40e) removes a slot file, not a scene actor.
                if (IsWord(words, 1, "save"))
                {
                    if (words.Count == 3 && IsStr(words, 2))
                    {
                        spec.Verb = ActionVerb.DeleteSave;
                        spec.Thing = words[2].Text;
                    }
                    else
                    {
                        spec.Verb = ActionVerb.Unknown;
                        spec.Leftover = Join(words, 0, words.Count);
                    }
                }
                break;

            case "load":
                // `load game` / `load game from "slot"` (40e), before `load bindings` and
                // `load scene`.
                if (IsWord(words, 1, "game"))
                {
                    if (words.Count == 2)
                        spec.Verb = ActionVerb.LoadGame;
                    else if (words.Count == 4 && IsWord(words, 2, "from") && IsStr(words, 3))
                    {
                        spec.Verb = ActionVerb.LoadGame;
                        spec.Thing = words[3].Text;
                    }
                    else
                    {
                        spec.Verb = ActionVerb.Unknown;
                        spec.Leftover = Join(words, 0, words.Count);
                    }
                    break;
                }
                if (IsWord(words, 1, "bindings"))
                {
                    spec.Verb = ActionVerb.LoadBindings;
                }
                else if (IsWord(words, 1, "scene") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.LoadScene;
                    spec.Thing = words[2].Text;
                }
                break;

            case "restart":
                if (IsWord(words, 1, "scene"))
                {
                    spec.Verb = ActionVerb.RestartScene;
                    spec.Leftover = "restart scene";
                }
                break;

            case "quit":
                spec.Verb = ActionVerb.Quit;
                break;

            case "add":
                if (IsWord(words, 1, "order"))
                {
                    // `add order to queue` — append a copy of the current order (13.7c-2).
                    spec.Verb = ActionVerb.AddOrderToQueue;
                    break;
                }
                if (IsWord(words, 1, "scene") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.AddScene;
                    spec.Thing = words[2].Text;
                }
                break;

            case "unload":
                if (IsWord(words, 1, "scene") && IsStr(words, 2))
                {
                    spec.Verb = ActionVerb.UnloadScene;
                    spec.Thing = words[2].Text;
                }
                break;

            case "moveplatform":
            {
                spec.Verb = ActionVerb.MovePlatform;
                if (words.Count >= 2)
                    spec.Thing = words[1].Text;
                if (words.Count >= 3)
                {
                    string axis = words[2].Text.ToLowerInvariant();
                    spec.Dir = (axis == "x" || axis == "y" || axis == "z") ? axis : "x";
                }
                if (words.Count >= 4 && IsNumber(words, 3))
                {
                    spec.Number = words[3].Number;
                    spec.HasNumber = true;
                }
                if (words.Count >= 6 && IsWord(words, 4, "in") && IsNumber(words, 5))
                {
                    spec.Duration = words[5].Number;
                }
                if (words.Count >= 8 && IsWord(words, 6, "easing"))
                {
                    if (IsWord(words, 7, "linear"))
                    {
                        spec.Easing = "linear";
                    }
                    else if (IsWord(words, 7, "ease"))
                    {
                        int k = 8;
                        bool hasIn = k < words.Count && IsWord(words, k, "in");
                        if (hasIn)
                            k++;
                        bool hasOut = k < words.Count && IsWord(words, k, "out");
                        spec.Easing = hasIn && hasOut ? "ease in out" : hasIn ? "ease in" : "ease out";
                    }
                }
                break;
            }

            case "spend":
            {
                // `spend skill point on "Fire Mastery"` (Task 39b).
                if (IsWord(words, 1, "skill") && IsWord(words, 2, "point") && IsWord(words, 3, "on") &&
                    IsStr(words, 4))
                {
                    spec.Verb = ActionVerb.SpendSkillPoint;
                    spec.Thing = words[4].Text;
                }
                break;
            }

            case "reset":
                // `reset skills` (Task 39b) must not be read as `reset scene`.
                if (IsWord(words, 1, "skills"))
                    spec.Verb = ActionVerb.ResetSkills;
                break;

            case "cast":
            {
                // `cast "Fireball"` / `cast "Heal" at player` (Task 38e). The name is quoted, so
                // a spell is never read as a target.
                if (IsStr(words, 1))
                {
                    spec.Verb = ActionVerb.Cast;
                    spec.Thing = words[1].Text;
                    if (IsWord(words, 2, "at"))
                        spec.To = ReadQualifiedThing(words, 3, out _) ?? words[words.Count - 1].Text;
                }
                break;
            }

            case "put":
            {
                // `put "stim" on cooldown for 10 seconds` (Task 38d). The name is quoted, so a
                // two-word timer stays one name; `for 0 seconds` is allowed and leaves it ready.
                if (IsStr(words, 1) && IsWord(words, 2, "on") && IsWord(words, 3, "cooldown") &&
                    IsWord(words, 4, "for") && words.Count >= 6)
                {
                    spec.Verb = ActionVerb.PutOnCooldown;
                    spec.Thing = words[1].Text;
                    ReadAmount(words, 5, spec);
                    if (!spec.HasNumber && spec.AmountNode == null)
                        spec.Verb = ActionVerb.Unknown;
                }
                break;
            }

            case "animate":
            {
                spec.Verb = ActionVerb.Animate;
                if (words.Count >= 2)
                    spec.Thing = words[1].Text;
                if (words.Count >= 3)
                {
                    string prop = words[2].Text.ToLowerInvariant();
                    spec.To = (prop == "rotate" || prop == "rotation") ? "rotate" : "move";
                }
                if (words.Count >= 4)
                {
                    string axis = words[3].Text.ToLowerInvariant();
                    spec.Dir = (axis == "x" || axis == "y" || axis == "z") ? axis : "y";
                }
                if (words.Count >= 5 && IsNumber(words, 4))
                {
                    spec.Number = words[4].Number;
                    spec.HasNumber = true;
                }
                if (words.Count >= 7 && IsWord(words, 5, "over") && IsNumber(words, 6))
                {
                    spec.Duration = words[6].Number;
                }
                if (words.Count >= 9 && IsWord(words, 7, "easing"))
                {
                    if (IsWord(words, 8, "linear"))
                    {
                        spec.Easing = "linear";
                    }
                    else if (IsWord(words, 8, "ease"))
                    {
                        int k = 9;
                        bool hasIn = k < words.Count && IsWord(words, k, "in");
                        if (hasIn)
                            k++;
                        bool hasOut = k < words.Count && IsWord(words, k, "out");
                        spec.Easing = hasIn && hasOut ? "ease in out" : hasIn ? "ease in" : "ease out";
                    }
                }
                break;
            }

            case "parent":
            {
                // `parent <thing> to <parent>` (66d): both sides may be several words
                // (`parent nearest Enemy to me`), so the thing is everything before `to` and
                // the parent everything after it. `parent X to itself` stays the unparent
                // spelling it was.
                spec.Verb = ActionVerb.Parent;
                int toIndex = FindWord(words, "to");
                if (toIndex > 1 && toIndex < words.Count - 1)
                {
                    spec.Thing = Join(words, 1, toIndex);
                    string target = Join(words, toIndex + 1, words.Count);
                    string lowered = target.ToLowerInvariant();
                    if (lowered == "itself" || lowered == "its self")
                        spec.Verb = ActionVerb.Unparent;
                    else
                        spec.To = target;
                }
                else if (words.Count >= 2)
                {
                    spec.Thing = Join(words, 1, words.Count);
                }
                break;
            }

            case "unparent":
                // `unparent <thing>` (66d): the whole tail is the target, so
                // `unparent nearest Enemy` keeps both words. `unparent <thing> from <parent>`
                // stops at `from`.
                spec.Verb = ActionVerb.Unparent;
                if (words.Count >= 2)
                {
                    int fromIndex = FindWord(words, "from");
                    spec.Thing = fromIndex > 1 ? Join(words, 1, fromIndex) : Join(words, 1, words.Count);
                }
                break;

            case "throw":
            {
                // `throw <dir> <force> on <thing>` (66d): push a non-kinematic Rigidbody along
                // the thrower's own facing. The direction is in the thrower's frame
                // (forward/back/left/right/up/down); the force is a number or a variable
                // (`my ThrowForce`). `on <thing>` names the body, and nearest/random qualifiers
                // work like every other target.
                if (words.Count >= 4 && IsDirection(words[1].Text))
                {
                    int throwIndex = 2;
                    int forceUsed = ReadAmount(words, throwIndex, spec);
                    throwIndex += forceUsed;
                    if (forceUsed > 0 && IsWord(words, throwIndex, "on"))
                    {
                        string target = ReadQualifiedThing(words, throwIndex + 1, out int throwTargetUsed);
                        if (!string.IsNullOrEmpty(target))
                        {
                            spec.Verb = ActionVerb.Throw;
                            spec.Dir = words[1].Text;
                            spec.Thing = target;
                            spec.Leftover = throwIndex + 1 + throwTargetUsed < words.Count
                                ? Join(words, throwIndex + 1 + throwTargetUsed, words.Count)
                                : "";
                            break;
                        }
                    }
                }
                spec.Verb = ActionVerb.Unknown;
                spec.Leftover = Join(words, 0, words.Count);
                break;
            }

            case "camera":
                if ((IsWord(words, 1, "follows") || IsWord(words, 1, "follow")) && words.Count >= 3)
                {
                    spec.Verb = ActionVerb.CameraFollow;
                    spec.Thing = words[2].Text;
                    int oi = 3;
                    if (IsWord(words, oi, "by") || IsWord(words, oi, "offset"))
                        oi++;
                    if (IsNumber(words, oi) && IsNumber(words, oi + 1) && IsNumber(words, oi + 2))
                    {
                        spec.HasOffset = true;
                        spec.OffsetX = (float)words[oi].Number;
                        spec.OffsetY = (float)words[oi + 1].Number;
                        spec.OffsetZ = (float)words[oi + 2].Number;
                        oi += 3;
                    }
                    // `at height <n>` / `depth <n>` (round 2 §10.5): named axes that override
                    // just their component of the captured (or xyz) offset, in either order.
                    while (oi < words.Count)
                    {
                        if (IsWord(words, oi, "at") && IsWord(words, oi + 1, "height") && IsNumber(words, oi + 2))
                        {
                            spec.HasFollowHeight = true;
                            spec.FollowHeight = (float)words[oi + 2].Number;
                            oi += 3;
                        }
                        else if (IsWord(words, oi, "depth") && IsNumber(words, oi + 1))
                        {
                            spec.HasFollowDepth = true;
                            spec.FollowDepth = (float)words[oi + 1].Number;
                            oi += 2;
                        }
                        else
                            break;
                    }
                }
                else if (IsWord(words, 1, "looks") && IsWord(words, 2, "at") && words.Count >= 4)
                {
                    spec.Verb = ActionVerb.CameraLooksAt;
                    spec.Thing = words[3].Text;
                }
                else if (IsWord(words, 1, "at") && words.Count >= 3)
                {
                    spec.Verb = ActionVerb.CameraAt;
                    spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "switch") && words.Count >= 3)
                {
                    spec.Verb = ActionVerb.CameraSwitch;
                    spec.Thing = words[2].Text;
                }
                else if (IsWord(words, 1, "free"))
                {
                    spec.Verb = ActionVerb.CameraFree;
                }
                else if (IsWord(words, 1, "split"))
                {
                    if (IsWord(words, 2, "vertical") || IsWord(words, 2, "columns"))
                    {
                        spec.Verb = ActionVerb.CameraSplit;
                        spec.Dir = "vertical";
                    }
                    else if (IsWord(words, 2, "horizontal") || IsWord(words, 2, "rows"))
                    {
                        spec.Verb = ActionVerb.CameraSplit;
                        spec.Dir = "horizontal";
                    }
                    else if (IsWord(words, 2, "off"))
                    {
                        spec.Verb = ActionVerb.CameraSplitOff;
                    }
                }
                else if (IsWord(words, 1, "zoom"))
                {
                    if (IsWord(words, 2, "in")) { spec.Verb = ActionVerb.ZoomCamera; spec.Dir = "in"; }
                    else if (IsWord(words, 2, "out")) { spec.Verb = ActionVerb.ZoomCamera; spec.Dir = "out"; }
                    else if (IsWord(words, 2, "by") && IsNumber(words, 3)) { spec.Verb = ActionVerb.ZoomCamera; spec.Dir = "by"; spec.Number = words[3].Number; spec.HasNumber = true; }
                }
                break;

            case "zoom":
            {
                int zi = 1;
                if (IsWord(words, zi, "camera")) zi++;
                if (IsWord(words, zi, "in")) { spec.Verb = ActionVerb.ZoomCamera; spec.Dir = "in"; }
                else if (IsWord(words, zi, "out")) { spec.Verb = ActionVerb.ZoomCamera; spec.Dir = "out"; }
                else if (IsWord(words, zi, "by") && IsNumber(words, zi + 1)) { spec.Verb = ActionVerb.ZoomCamera; spec.Dir = "by"; spec.Number = words[zi + 1].Number; spec.HasNumber = true; }
                break;
            }

            case "pan":
            {
                int pi = 1;
                if (IsWord(words, pi, "camera")) pi++;
                if (pi < words.Count)
                {
                    spec.Verb = ActionVerb.PanCamera;
                    spec.Dir = words[pi].Text;
                    pi++;
                    if (IsWord(words, pi, "by") && IsNumber(words, pi + 1))
                    {
                        spec.Number = words[pi + 1].Number;
                        spec.HasNumber = true;
                    }
                }
                break;
            }

            case "shake":
                if (IsWord(words, 1, "camera"))
                {
                    spec.Verb = ActionVerb.ShakeCamera;
                    int si = 2;
                    if (IsWord(words, si, "strength") && IsNumber(words, si + 1))
                    {
                        spec.Number = words[si + 1].Number;
                        spec.HasNumber = true;
                        si += 2;
                    }
                    if (IsWord(words, si, "for") && IsNumber(words, si + 1))
                    {
                        spec.Duration = words[si + 1].Number;
                        si += 2;
                    }
                }
                break;

            case "set":
                // `set anim speed to <n>` — whole-component playback speed (`Animator.speed` /
                // legacy `Animation.speed`), not a controller parameter. Read before the
                // parameter kinds below, whose `speed` word is unknown to them. The parser
                // already routes this line to the action parser (EventParser.ParseSet).
                if (IsWord(words, 1, "anim") && IsWord(words, 2, "speed") && IsWord(words, 3, "to") &&
                    words.Count >= 5)
                {
                    spec.Verb = ActionVerb.SetAnimSpeed;
                    ReadAmount(words, 4, spec);
                    break;
                }
                // `set root motion on|off` — the actor's Animator root-motion switch. Also
                // routed here by the parser; a bare `set root motion` stays unknown.
                if (IsWord(words, 1, "root") && IsWord(words, 2, "motion") && words.Count >= 4 &&
                    (IsWord(words, 3, "on") || IsWord(words, 3, "off")))
                {
                    spec.Verb = ActionVerb.SetRootMotion;
                    spec.HasBool = true;
                    spec.BoolValue = IsWord(words, 3, "on");
                    break;
                }
                // `set anim float "Speed" to 1.5` / `set anim bool "Grounded" to on` /
                // `set anim integer "Clip" to 2` / `set anim trigger "Attack"` (58a) — a
                // controller parameter, not a variable. Read before every other `set` shape, or
                // `anim` would be taken for a variable name.
                if (IsWord(words, 1, "anim") && words.Count >= 4 && words[2].Type == TokenType.Word)
                {
                    AnimParamKind paramKind = AnimParams.KindOfWord(words[2].Text);
                    if (paramKind == AnimParamKind.Trigger && words.Count == 4 && IsStr(words, 3))
                    {
                        spec.Verb = ActionVerb.SetAnimParam;
                        spec.ParamKind = paramKind;
                        spec.Thing = words[3].Text;
                        break;
                    }
                    if (paramKind != AnimParamKind.Unknown && paramKind != AnimParamKind.Trigger &&
                        words.Count >= 6 && IsStr(words, 3) && IsWord(words, 4, "to"))
                    {
                        spec.Verb = ActionVerb.SetAnimParam;
                        spec.ParamKind = paramKind;
                        spec.Thing = words[3].Text;
                        if (paramKind == AnimParamKind.Bool)
                        {
                            Token valueWord = words[5];
                            if (valueWord.Type == TokenType.Number)
                            {
                                spec.Number = valueWord.Number;
                                spec.HasNumber = true;
                            }
                            else if (valueWord.Type == TokenType.Word || valueWord.Type == TokenType.Str)
                            {
                                spec.BoolValue = AnimParams.IsYes(valueWord.Text);
                                spec.HasBool = true;
                            }
                        }
                        else
                        {
                            // A number, `my <name>` or a global: the same read `move … speed`
                            // takes, so a speed parameter can follow a variable.
                            ReadAmount(words, 5, spec);
                        }
                        break;
                    }
                }
                if (IsWord(words, 1, "look") && IsWord(words, 2, "sensitivity") && IsWord(words, 3, "to"))
                {
                    // `set look sensitivity to <n>` (FPS Phase 1, 62f): the look feel word, beside
                    // the `LookSensitivity` global it writes. The value is an amount, so `my Sens`
                    // or a bare global works as well as a number.
                    spec.Verb = ActionVerb.SetLookSensitivity;
                    ReadAmount(words, 4, spec);
                    break;
                }
                if (IsWord(words, 1, "look") && IsWord(words, 2, "invert") &&
                    (IsWord(words, 3, "x") || IsWord(words, 3, "y")) && IsWord(words, 4, "to"))
                {
                    // `set look invert x|y to true|false` (FPS Phase 1, 62f): `1` / `0` and
                    // `on` / `off` read the same, and a missing value turns the invert on.
                    spec.Verb = ActionVerb.SetLookInvert;
                    spec.Dir = words[3].Text;
                    spec.HasBool = true;
                    spec.BoolValue = true;
                    if (IsNumber(words, 5))
                        spec.BoolValue = words[5].Number != 0;
                    else if (words.Count > 5 &&
                             (words[5].Type == TokenType.Word || words[5].Type == TokenType.Str))
                        spec.BoolValue = AnimParams.IsYes(words[5].Text);
                    break;
                }
                if (IsWord(words, 1, "level") && IsWord(words, 2, "to"))
                {
                    // `set level to <n>` (62f) — the level the run is on, not a variable.
                    spec.Verb = ActionVerb.SetLevel;
                    ReadAmount(words, 3, spec);
                    break;
                }
                if (IsWord(words, 1, "rally") && IsWord(words, 2, "point") && IsWord(words, 3, "to"))
                {
                    // `set rally point to <target|there>` (13.7c-5) — the same thing an order
                    // takes: an actor name, `nearest …`, or `there` for the ground point under
                    // the pointer when the line runs.
                    spec.Verb = ActionVerb.SetRallyPoint;
                    spec.Thing = ReadQualifiedThing(words, 4, out int rallyUsed) ?? "";
                    break;
                }
                if (IsWord(words, 1, "visibility") && IsWord(words, 2, "to"))
                {
                    // `set visibility to 300` — the actor's fog vision radius (13.7e).
                    spec.Verb = ActionVerb.SetVisibility;
                    ReadAmount(words, 3, spec);
                    break;
                }
                if (IsWord(words, 1, "best") && IsWord(words, 2, "score") && IsWord(words, 3, "to"))
                {
                    // `set best score to my Score` (round 2 §10.3) — the gated write: the
                    // `BestScore` global only ever rises (see the execute case).
                    spec.Verb = ActionVerb.SetBestScore;
                    ReadAmount(words, 4, spec);
                    break;
                }
                if (IsWord(words, 1, "local"))
                {
                    // `set local <name> to <value>` (round 2 §9.2) — the parser already checked
                    // a `to` exists; the name is everything between `local` and it (multiword
                    // names welcome), the value one amount.
                    int toIndex = -1;
                    for (int i = 2; i < words.Count; i++)
                    {
                        if (words[i].Text == "to")
                        {
                            toIndex = i;
                            break;
                        }
                    }
                    if (toIndex > 2)
                    {
                        spec.Verb = ActionVerb.SetLocal;
                        spec.Thing = Join(words, 2, toIndex);
                        ReadAmount(words, toIndex + 1, spec);
                        break;
                    }
                }
                if (IsWord(words, 1, "light") && IsWord(words, 2, "intensity") && IsWord(words, 3, "to"))
                {
                    spec.Verb = ActionVerb.SetLightIntensity;
                    if (IsNumber(words, 4))
                    {
                        spec.Number = words[4].Number;
                        spec.HasNumber = true;
                    }
                }
                else if (IsWord(words, 1, "light") && IsWord(words, 2, "color") && IsWord(words, 3, "to") && IsStr(words, 4))
                {
                    spec.Verb = ActionVerb.SetLightColor;
                    spec.Thing = words[4].Text;
                }
                else if (IsWord(words, 1, "light") && IsWord(words, 2, "range") && IsWord(words, 3, "to"))
                {
                    spec.Verb = ActionVerb.SetLightRange;
                    if (IsNumber(words, 4))
                    {
                        spec.Number = words[4].Number;
                        spec.HasNumber = true;
                    }
                }
                else if (IsWord(words, 1, "scale") && IsWord(words, 2, "to"))
                {
                    spec.Verb = ActionVerb.Scale;
                    if (IsNumber(words, 3))
                    {
                        spec.Number = words[3].Number;
                        spec.HasNumber = true;
                    }
                }
                else if (IsWord(words, 1, "time") && IsWord(words, 2, "scale") && IsWord(words, 3, "to"))
                {
                    spec.Verb = ActionVerb.SetTimeScale;
                    if (IsNumber(words, 4))
                    {
                        spec.Number = words[4].Number;
                        spec.HasNumber = true;
                    }
                }
                else if ((IsWord(words, 1, "music") || IsWord(words, 1, "sound") || IsWord(words, 1, "master")) &&
                         IsWord(words, 2, "volume") && IsWord(words, 3, "to") && IsNumber(words, 4))
                {
                    spec.Verb = ActionVerb.SetVolume;
                    spec.Thing = words[1].Text;
                    spec.Number = words[4].Number;
                    spec.HasNumber = true;
                }
                break;
        }
        return spec;
    }
}