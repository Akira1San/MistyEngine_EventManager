## Task — `.events` editing support (syntax coloring, autocomplete, hover docs)

**Goal:** make `.events` files pleasant to author. Target features:
- syntax coloring (structure verbs, triggers, conditions, actions, values, `#` comments, strings, numbers)
- indentation: 2 spaces per level, tabs rejected; folding by indent where the editor supports it
- autocomplete from `Assets/EventManager/Parser/WordRegistry.cs`
- docs-on-hover per word / phrase (`WordEntry.Example` + `WordEntry.AltShape`)

**Source of truth:** `My project/Assets/EventManager/Parser/WordRegistry.cs` (words, kinds, examples,
caveats) and `EventLexer.cs` / `EventParser.cs` (syntax: 2-space indent, `#` comments, `when` blocks,
`if`/`otherwise`/`elif`, `repeat`, `include`, `bind`, `var`/`const`, `== name ==`).
`MistyEngine.cs` under `Library/ScriptAssemblies/` is only the C# API for EventManager's own code;
it does not define `.events` syntax.

### Phase 1 — external editor support (no Misty engine changes)

- [ ] Write a generator (extend `My project/Tools/KeywordsGenerator` or add a small tool) that reads
      `WordRegistry.All` and emits:
      - keyword lists per `Kind` (structural, trigger, condition, action, value, directive);
        strip `<placeholder>` tokens from `Word`
      - a docs table `{ kind, word, example, doc }` (doc = `AltShape`, fall back to `Example`)
      - optional phrase patterns (template → regex) for hover matching, since entries look like
        `when <key> is pressed`, `me is near <thing> by <dist>`
- [ ] Notepad++ UDL (`Events.xml` in `%APPDATA%\Notepad++\userDefineLangs\`):
      ext `events`, `#` line comment, `"` strings, numbers, keyword groups from the generator,
      tab size 2, indentation folding if available. Optional `autoCompletion/Events.xml`.
      (UDL has no hover docs; keep the generated `doc/*.html` reference open.)
- [ ] VS Code extension (recommended when hover/autocomplete matter):
      `syntaxes/events.tmLanguage.json` from the same keyword data, a `CompletionItemProvider`
      from the docs table, and a `HoverProvider` matching the word/phrase under the cursor.
      `.events` already opens in the OS default editor from Misty (Misty Code Editor
      "Open in External Editor" works too).
- [ ] Verify: open sample sheets (`Door.events`, `Player.events`, `BomberDemo.events`) and check
      coloring, comment toggle, indent width, completion and hover for both a single word (`when`,
      `touches`) and a phrase template (`when W is pressed`, `me is near Player by 4`).

### Phase 2 — optional: native support in Misty Editor (requires touching the Rust editor)

Prereq check: no plugin/language API exists in `crates/misty_editor`; languages are selected by file
extension. All paths under `Misty_engine_git/crates/misty_editor/src/`.

- [ ] New `panels/code_editor/events.rs`: `is_events(path)`, tokenizer (`#`, strings, numbers,
      words split by keyword kind), indentation-based `structure` (`indent = spaces / 2`, folds
      from nesting), optional line-level `check` mirroring `EventLexer` (tab indent, indent not
      multiple of 2, indent jump > 1, unterminated string).
- [ ] Wire extension:
      - `panels/code_editor/mod.rs`: `Document::new` → `comment = "#"`, `tab_size = 2`;
        `Document::analysis` and `check_syntax` branches
      - `panels/project.rs:285`: route `.events` to the Code Editor
      - `panels/code_editor/ui.rs:897`: language label "Events"
      - `panels/code_editor/input.rs`: completion branch (context from line/indent + items from
        registry; `Item.signature`/`doc` already render in the popup, `view.rs:788`)
      - `panels/code_editor/view.rs:663` `quick_info`: hover branch for `.events` (phrase match)
      - `panels/code_editor/find.rs`: include `.events`
      - `panels/code_editor/commands.rs`: Enter auto-indent after `when`/`if`/`otherwise`/`elif`/
        `repeat`; `format_document` must not use the Lua lexer for `.events`
      - `panels/code_editor/diagnostics.rs`: recognize `File.events:<line>` in Console messages
      - `actions.rs` / `asset_actions.rs`: optional `AssetKind::EventSheet` + template
- [ ] Vocabulary: prefer reading `Assets/EventManager/Parser/WordRegistry.cs` at runtime with a
      cache (project files may be outside the engine), or embed a generated table like `api.rs`.
- [ ] Rebuild: `cargo build --release -p misty_editor`; add unit tests for tokenizer/structure.

---

## Task — Split merged global data-table names into `Row Field`  - Done [X]

**Goal:** Author global data-table assignments with the row and field separated by a
space, e.g. `set TankHeavy SightDistance to 10` instead of
`set TankHeavySightDistance to 10`, and `set Fireball Mana to 10` instead of
`set FireballMana to 10`. Support all shared `DataTable` tables and keep the old
run-together spelling working as a compatibility alias.

**What exists today**
- `Parser/DataTable.cs` loads literal `set` targets through `DataFile.ForEachLiteral`,
  splits `<Row><Field>` by matching a field suffix (`TrySplit`), and reads live overrides
  as `row + field` (`TryRead`, `CanonicalFor`).
- `EventParser.Variables.ReadVariable` consumes one capitalized token for a global;
  only special cases join two words (`Player1 Score`, `Player2 PistolDamage`,
  `Max Health`). `set` therefore rejects `set TankHeavy SightDistance to 10`.
- `Conditions.ReadVariable` and `Triggers.ReadVariable` already join words into one
  variable name, so conditions/triggers produce `TankHeavy SightDistance`; the stored
  global spelling must match.
- `Players` and `Tech` already store spaced globals (`Player1 Score`,
  `Player2 PistolDamage`) and parse the old run-together spelling as an alias.
- Shared `DataTable`-backed files: `EnemyTypes.events` (140 merged lines),
  `AffixData.events` (134), `ItemData.events` (63), `SpellData.events` (34),
  `SkillTree.events` (30), `WeaponData.events` (17), `Loot.events` (16),
  `RecipeData.events` (7), `VendorData.events` (7). `Matchups.events` (9) and
  `Upgrades` use their own splitters; `Resources.events` is not row/field data.
- `GameFilesEmbedded.cs` is a generated snapshot of `GameFiles`.

**Todo**
- [ ] Choose the canonical live-global key. Preferred: spaced
      (`TankHeavy SightDistance`), matching `Player1 Score` and condition/trigger reads;
      accept legacy compact (`TankHeavySightDistance`) as an alias.
- [ ] Parser: support separated global table names in
      `EventParser.Variables.ReadVariable` / `set` targets (e.g.
      `set TankHeavy SightDistance to 10`), plus expression/read sites
      (`set X to TankHeavy SightDistance + 1`, comparisons, `add`/`deduct`, triggers).
      Preserve existing multiword forms (`Player1 Score`, `Max Health`,
      `set build time`, etc.).
- [ ] `DataTable`: handle spaced names in `TrySplit` (trim the row separator) and in
      `TryRead` / `CanonicalFor` (check live global `<Row> <Field>` and legacy
      `<Row><Field>`, spaced canonical first); keep data-file rows and live overrides
      working for `enemy type`, `WeaponData`, `ItemData`, `AffixData`, `SpellData`, etc.
- [ ] Update other readers of merged global names: `FieldLookup.TryRead`,
      `SkillData.KnownSkills`, and any `RandomTable`/data consumer that builds
      `row + field`; update custom loaders (`ResearchManager.TrySplit`,
      `Matchups.TrySplit`) if included in scope.
- [ ] Migrate the shared `DataTable` files to spaced writes and update their header
      comments/examples (`<Row> <Field>`), plus code docs and `WordRegistry`
      descriptions showing `PistolReload`, `ZombieSightDistance`, `FireballMana`, etc.
      Update `SpellData.events` to forms such as `set Fireball Mana to 10` and
      `set Fireball Cooldown to 1.2`.
- [ ] Regenerate `GameFilesEmbedded.cs` with
      `dotnet run --project Tools/GameFilesEmbedder`; run `SheetSweep` and
      `EventHarness`.
- [ ] Tests:
  - spaced `set TankHeavy SightDistance to 10` resolves to the same row/field as
    legacy `set TankHeavySightDistance to 10`;
  - spaced `SpellData` assignment, e.g. `set Fireball Mana to 10`, loads through
    `SpellData` / `Spells.cs` like the old run-together form;
  - `DataTable.LoadData` reads spaced rows; `EnemyTypes.TryStat` /
    `enemy type "TankHeavy"` get file values and live overrides;
  - spaced live override is visible to
    `field "SightDistance" of "TankHeavy" in "EnemyTypes"`, conditions, and
    `enemy type`;
  - legacy compact live overrides still work; define and test precedence if both
    spellings exist;
  - `SheetSweep` over all sheets; Play smoke check with a `TankHeavy` enemy and a
    spell cast using `SpellData`.
- [ ] Acceptance: `EnemyTypes.events` uses `set TankHeavy SightDistance to 10`, and a
      sheet can override it with `set TankHeavy SightDistance to 12` without changing
      `enemy type "TankHeavy"`; `SpellData.events` uses spaced rows/fields without
      changing existing spell behavior.

**Open decisions**
- Canonical stored key: spaced (recommended, matches `Player1 Score` / conditions) vs
  compact (less lookup churn). If both spellings exist, prefer spaced or last written?
- Migration scope: the nine shared `DataTable` files only, or also `Upgrades` and
  `Matchups` custom splitters? (`Matchups` is attacker/field/defender, not a simple
  row/field table.)
- Keep run-together names as permanent aliases, or warn/deprecate them later?
- Support multiword row names (`set Fire Mastery Cost to 1`) now, or only
  single-token `Row` + `Field`?

---

## Task — Rewrite character stats/types into a `CharacterBody` datatype

**Goal:** Replace the scattered per-actor character locals and type helpers (`EnemyTypes`,
`UnitTypes`, `AttackTypes`, `HealthManager` health stats, and the generic movement state
for climb/jump/grab/crouch/sprint/fall, flight altitude, axis freeze and stamina pace
bookkeeping) with a unified, typed per-actor `CharacterBody`
hierarchy that owns character state, including the body capsule shape (`CharacterBodySettings`,
Flax's `Configure Character Body` opt-in) and a capability profile for arcade movement traits
(climb, double/multi-jump, wall jump, grab, crouch, sprint). Existing `.events` syntax,
names, data files and behavior stay unchanged. Player body types are
open/user-selectable datatypes, not a fixed engine roster.

**Not in scope:** editing any `.events` file, `GameFilesEmbedded.cs`, `EnemyTypes.events`
row format, or existing sheet words.

**What exists today**
- `EnemyTypes.cs` holds `Builtins` (only hardcoded `Zombie`/`Turret`), loads
  `EnemyTypes.events` rows through `DataTable`, and `enemy type` copies row fields onto the
  actor as `my Speed`, `my SightDistance`, `my Health`, `my Weapon`, `my Hostile`,
  `my ExplosionDeath`, `my Level`, `my Type`. Live `<Type><Field>` globals override rows;
  an unknown type writes nothing and warns once.
- `UnitTypes.cs` and `AttackTypes.cs` read per-actor string locals (`my unit type` →
  land/air/sea, `my attack type` → melee/ranged) from `EventVariables`; terrain, air
  targeting/pathing, matchups, orders, conditions and stealth check them through those
  helpers.
- `HealthManager.cs` clamps `Health` / `MaxHealth` / `Shield` / `MaxShield` / `Armor` /
  `Mana` / `MaxMana` stored as ordinary locals (with spelling aliases); combat, buffs,
  damage types, vehicles, right-click rules and statements call it. An actor with no
  health variables keeps plain arithmetic; death edge is when health crosses 0.
- `EventVariables.cs` stores all `my` variables untyped per actor; `SheetInstance` holds
  per-actor sheet/runtime state; `EventRuntime.Add`/`Remove` register and clean up sheets;
  saves enumerate `LocalNames` and restore locals; hot reload swaps programs without
  resetting live variables.
- Arcade movement mechanics exist as generic verbs/locals, not as body traits:
  - Climb/grab: `Climb.cs` and `GrabSpring.cs` hold the pure rules (`Climb.DefaultSpeed`
    1.5 m/s, `Climb.DefaultHeight` 4 m, `GrabSpring.DefaultDistance` 1.2 m,
    `GrabSpring.DefaultBreak` 2 m); `SheetInstance.Climb`/`Grab` hold live state;
    `EventRuntime.Body.cs` ticks climbs/grabs and `EventRuntime.Execute.cs` runs
    `climb`/`stop climbing`/`grab`/`stop grabbing`; conditions read `Climbing`; locals
    include `ClimbSpeed`, `LadderHeight`, `GrabDistance`, `GrabBreak`, `Grabbed`.
  - Jump/double-jump/wall-jump: `AirMotion.cs` holds gravity 9.81 m/s², jump strength 3.5,
    min 0.2, carry max 3, carry window 1, wall-jump push 2.2; `my Jumps` (default 1,
    2 = double jump, N = multi-jump) gates `jump again` through
    `SheetInstance.JumpsSpent`/`ConfiguredJumps`; `jump`/`jump again`/`wall jump` are
    `ActionVerb` cases; locals include `JumpStrength`, `JumpMin`, `JumpCarryMax`,
    `JumpCarryWindow`, `Gravity`, `WallJumpPush`.
  - Crouch/sprint: `SheetInstance.Crouched`/`Sprinting` (mirrored as `my Stance` /
    `my Sprinting`) drive `CrouchStance`, pace multipliers and the stamina tick
    (`my SprintSpeed` default 2 / floor 1, drain 50/s, regen 16/s, `my Stamina` /
    `my MaxStamina`); conditions read `Crouched`/`Sprinting`.
  - There is no dedicated `ArcadeBody`, `ArcadeMovement`, or `MovementProfile` class;
    `SheetInstance` holds the movement state directly and each verb reads `my` locals.
    The arcade-labeled `EnemyTypes.events` rows (`Knife`, `Brute`, `GrenadeGay`) are
    stats only and carry no traversal traits; Flax's `Arcade_Enemy.events` /
    `Arcade_Spawner.events` are not ported.
- Other per-body movement/sensor state is still on `SheetInstance`/runtime dictionaries
  or plain locals, not typed on a body:
  - Flight altitude: `Altitude.cs` holds the pure rules and both local spellings
    (`my altitude`/`my Altitude`); `EventRuntime.Altitude.cs` keeps the pinned ground in
    its `altitudeGrounds` dictionary, `TickAltitude` pins/lands, `ChaseAltitude` makes a
    chaser climb, and `EventRuntime.Fly.cs` (`fly to ... at ...`) and `lift off` write the
    altitude. `AirPath.cs` and `AirTargeting.cs` treat a unit as flying when its kind is
    air or its altitude is above 0 (so lifting buildings count as air); `LiftOff`/building
    footprints add the building-specific half.
  - Arcade fall hazard: `SheetInstance.Falling`, `FallCellsLeft`, `FallSpeed` and
    `FallAccum` hold the live `fall <n> cells [speed <n>]` descent and `lock to grid`
    clears them (`EventRuntime.Arcade.cs`).
  - Axis freeze: `AxisConstraint.cs`/`EventRuntime.Axis.cs` read the per-actor locals
    `my ConstraintX/Y/Z` (1 = frozen) and drop frozen components from a walk heading.
    Flax has `EventSheet.ConstrainX/Y/Z` copied to `SheetInstance.Frozen` (`AxisFreeze`);
    Misty's `EventSheet` has no inspector fields, so the locals are the only flag.
  - Stamina pace bookkeeping: `SheetInstance.UsesPace` and `PaceMark` track whether the
    runtime owns `my Stamina` and where the body last stood for the drain/regen tick
    (`Sprint.cs`); Flax's `EventSheet.SprintStamina` opt-in is not exposed in Misty's
    `EventSheet` (its words opt in dynamically through `UsesPace`).
  - Sight cone: `SightCone.cs` reads `my SightFOV` (degrees, default 360 = full circle)
    through `EventRuntime.Sight.cs`; it is untyped alongside `SightDistance`. Other
    per-actor stats (`Team`, `CritChance`, `CritMultiplier`, `LifeLeech`, `<Type>Resist`/
    `AllResist`, ammo) and derived/AI state (`InShadow`, `Zone`, `mode`, `BaseSightDistance`)
    stay plain locals/runtime state and are not body fields.
- Flax's body capsule configuration is unported: `New/.../Runtime/PhysicsMovement.cs` has
  `CharacterBodySettings` (`Radius` 50 cm, `Height` 150 cm between sphere centres,
  `StepOffset` 30 cm, `SlopeLimit` 45°, `GroundCheckDistance` 10 cm, `Sanitized()`), and
  `Bridge/EventSheet.cs` has the `Configure Character Body` opt-in plus `CharacterRadius`,
  `CharacterHeight`, `CharacterStepOffset`, `CharacterSlopeLimit`,
  `CharacterGroundCheckDistance`; `OnStart.ApplyCharacterBody` applies the sanitized
  numbers to the actor's `CharacterController` when ticked (warns if there is no
  controller), and `ReadCharacterBodySettings` supplies `GroundCheckDistance` even when
  unticked. Misty's `EventSheet.cs` has none of those fields (only `EventFile`,
  `UsePhysicsMovement`, `FirstPerson`, `StealthAware`, `SecurityCamera`, `VentVolume`),
  and `SheetInstance` has no `GroundCheckDistance`. Movement instead reads the actor's
  `CharacterController` directly: `CrouchStance`/`EventRuntime.Stance.cs` resizes
  `controller.height`/`center` for crouch (Misty's `CapsuleCollider` carries no size),
  grounded/push/chase probes read `controller.height`/`radius` ad hoc (`MistyWorld.cs`,
  `EventRuntime.Body.cs`, `EventRuntime.Chase.cs`), and `slopeLimit`/`stepOffset` are
  never authored or applied by Misty.
- There is no `CharacterBody` class and no player-type data table. Player identity is only
  `Players.IsPlayerActorName` (`Player`, `Player1`, `Player2`).
- Existing `.events` sheets read/write the names above directly, e.g. `set my Speed to 2`,
  `set my Health to 3`, `add -other's damage to my hp`, `set my unit type to "air"`,
  `set my attack type to "ranged"`, `set my attack range to 2`, `enemy type "Zombie"`,
  `enemy type my name`, `me is air`, `me is ranged`, `my Type`, `my type is Zombie`.

**Design decisions**
- `CharacterBody` is the **authoritative state holder**, not a wrapper or mirror over
  locals. `SheetInstance.Body` references the actor's body; `EventVariables` becomes the
  sheet-word binding that delegates character names to the body. C# consumers read/write
  body fields/methods directly.
- Core `CharacterBody` fields: role, type name, player ownership, building flag, `Speed`,
  `SightDistance`, `SightFOV`, `Level`, `Weapon`, health family, movement/combat
  classification and attack range. Each field has a presence flag so “never set” stays
  distinct from 0 (needed by stealth's missing-sight rule, legacy health tracking, and
  EnemyTypes' only-present-fields behavior).
- Arcade movement lives on `CharacterBody` as a `MovementTraits` capability profile plus
  live movement state, replacing the scattered `SheetInstance` fields and generic
  verb/local coupling. Defaults match today:
  - Climb: `CanClimb`, `ClimbSpeed` 1.5 m/s, `LadderHeight` 4 m.
  - Jump/multi-jump: `CanJump`, `MaxJumps` 1 (2 = double jump, N = multi-jump),
    `JumpStrength` 3.5, `JumpMin` 0.2, `JumpCarryMax` 3, `JumpCarryWindow` 1, `Gravity`
    9.81; `jump again` spends a jump and `Land`/respawn resets the count.
  - Wall jump: `CanWallJump`, `WallJumpPush` 2.2.
  - Grab: `CanGrab`, `GrabDistance` 1.2 m, `GrabBreak` 2 m.
  - Crouch/sprint: `CanCrouch`, `CrouchSpeedFactor` 0.5, `CanSprint`, `SprintSpeed` 2 /
    floor 1, `SprintDrain` 50/s, `SprintRegen` 16/s, default `MaxStamina` 100.
  Live state (`Climb`, `Grab`, `JumpsSpent`, `Crouched`, `Sprinting`, airborne/air velocity/
  air-carry, stamina) moves off `SheetInstance` onto the body; `SheetInstance` keeps only
  non-character runtime state (wander, vehicle, orders, etc.). Existing `my` locals
  (`my Jumps`, `my Gravity`, `my ClimbSpeed`, `my LadderHeight`, `my WallJumpPush`,
  `my SprintSpeed`, `my Stamina`, etc.) remain readable/writable as per-actor overrides
  with the same fallback/`HasLocal` semantics; untyped/default base bodies keep all
  current verbs working. A body/profile may disable a trait (the verb can refuse), and
  no hardcoded arcade type roster is introduced: any `PlayableBody`/`EnemyBody`/
  user-defined body can supply its own profile. `EnemyTypes.events` arcade lane rows stay
  ordinary `EnemyBody` templates with default traits until data rows gain fields (no
  `.events` edit in this task).
- Body capsule shape lives on `CharacterBody` as a `CharacterBodySettings Capsule`
  (Misty metres; Flax field meanings): `Radius` 0.5, `Height` 1.5 (between sphere
  centres), `StepOffset` 0.3, `SlopeLimit` 45°, `GroundCheckDistance` 0.1, plus
  `Sanitized()` clamping (radius/height ≥ 0.01 m — Flax's 1 cm floor — step ≥ 0 and
  ≤ height, slope 0..100, ground ≥ 0). `EventSheet` gets Flax's opt-in inspector fields
  (`ConfigureCharacterBody` default false, `CharacterRadius`, `CharacterHeight`,
  `CharacterStepOffset`, `CharacterSlopeLimit`, `CharacterGroundCheckDistance`) copied
  into `Body.Capsule` on attach/registration: ticked applies the sanitized shape to the
  actor's `CharacterController` (warn once when no controller exists); unticked leaves
  the authored controller alone but still carries `GroundCheckDistance`. No `.events`,
  scene or embedded-file change; unticked default keeps every existing scene unchanged.
  Applying to Unity's controller maps Flax's between-centres height to total height
  (`controller.height = Height + 2 * Radius`). Stance resize (`CrouchStance`/
  `EventRuntime.Stance.cs`), grounded checks (`GroundCheckDistance`), wall/push/chase
  body radius, crouch headroom and vent crawl read `Body.Capsule` instead of ad-hoc
  `CharacterController` values, and `stand` restores the authored shape.
- Remaining per-body movement state moves onto `CharacterBody` too:
  - **Altitude/flight**: `Altitude` + `HasAltitude` (presence) and the pinned ground
    height live on the body, replacing `altitudeGrounds`; `my altitude`/`my Altitude`
    delegate to `Body.Altitude`, `IsAltitudePinned`/airborne helpers and `AirPath`/
    `AirTargeting` read the body, and `fly`/`lift off`/`ChaseAltitude` write body state.
  - **Fall hazard**: `Falling`, `FallCellsLeft`, `FallSpeed` and `FallAccum` live on the
    body (the `fall <n> cells [speed <n>]` / `lock to grid` runtime), distinct from the
    jump/air arc state.
  - **Axis freeze**: `Frozen` (`AxisFreeze`) lives on the body; `my ConstraintX/Y/Z`
    delegate to it and `AxisConstraint`/`EventRuntime.Axis` read the body, with the same
    “1 = frozen, unset = free” semantics.
  - **Stamina pace**: `UsesPace` and `PaceMark` live with the body's stamina/sprint state
    instead of `SheetInstance`; the sprint drain/regen tick and the “only own a sheet-used
    pool” rule stay identical.
  - **Sight FOV**: `SightFOV` + presence on the body beside `SightDistance`; `my SightFOV`
    delegates and `SightCone`/`EventRuntime.Sight` read the body. `BaseSightDistance` and
    `InShadow` remain derived stealth locals, not body fields.
- Not body fields: `Team` (faction identity, stays `my Team` local via `Teams.cs`),
  equipment/buff stats (`CritChance`, `CritMultiplier`, `LifeLeech`, `<Type>Resist`,
  `AllResist`, weapon ammo) stay free-form locals so items/buffs can set arbitrary names,
  derived sensor/AI state (`InShadow`, `Zone`, `mode`, `BaseSightDistance`, `CameraMeter`)
  stays locals/runtime, and navigation/behaviour state (`Wander`, `Vehicle`, orders,
  `Steering`, `WalkTarget`, facing/turn targets) stays on the sheet/runtime, not the body.
- Classification: `CharacterRole { Neutral, Playable, Enemy }`,
  `UnitKind { Land, Air, Sea }`, `CombatKind { Melee, Ranged }` (sheet vocabulary stays
  `melee` / `ranged`; “close” is only a label/alias for `Melee`, not a new sheet word).
  Building status is a separate `Building` flag/presence flag exposed as `my Building`,
  orthogonal to character role and unit kind — a building can be neutral, player-owned or
  enemy, and no `BuildingBody` class or building type catalog is required.
- Player ownership (`PlayerNumber` / `my Player`, with presence) lives on base
  `CharacterBody`, not only `PlayableBody`: buildings need `my Player` for production and
  research banks, fog and right-click ownership. Subclasses: `EnemyBody : CharacterBody`
  adds `Hostile` and `ExplosionDeath`; `PlayableBody : CharacterBody` marks a playable
  character role and adds playable-specific fields/defaults. User-defined player unit
  types extend `PlayableBody`/`CharacterBody` with their own defaults and fields — no
  hardcoded list of player classes.
- Building identity is separate from `my Type`: the building template/name comes from
  `Construction.BuildingOf(actor)` (recorded by `place <Building>`) falling back to
  `World.NameOf(actor)`, i.e. `BuildingNameOf`, and keys `<Building>GridWidth`,
  `<Building>GridDepth`, `<Building>QueueCap`, `<Building>BuildTime`,
  `<Building>ResearchTime`, `<Building>Cost`, etc. `my Type` stays the enemy type name
  and must never store a building name. `my Building` remains the flag behind
  `IsBuildingActor`/`IsBuildingSheet`, box-select whole-bounds rules, `selected
  buildings`, building cards, right-click and fog footprints; `my Selectable` stays
  readable/writable through `EventVariables` delegation.
- Selectable type catalog: a registry keyed by type id maps to a factory/defaults so a
  scene/designer or game code can choose which body datatype an actor uses; selection is
  explicit, not guessed from actor names. Actors with no selection get a plain base
  `CharacterBody`, so existing sheets/props keep working. The selected type id is saved
  with the actor.
- Sheet vocabulary compatibility: `EventVariables.HasLocal`/`GetLocal`/`SetLocal`/
  `RemoveLocal`/`LocalNames` delegate character names (and health/spelling aliases,
  `Type`/`type`, `unit type`/`UnitType`, `attack type`/`AttackType`, `attack range`/
  `AttackRange`) to the actor's body; all other locals stay ordinary event variables.
  `EventVariables` used standalone (headless tests) with no body attached keeps the
  current local behavior.
- RTS selection compatibility (initial rewrite — Option A): preserve current selection
  semantics exactly. Click/drag selection and box filtering read the actor locals
  (`my Selectable`, `my Building`, `my Player` through fog/right-click, `ResourceNode`,
  `NodeAmount`); they do not gate on unit/attack type. `KindOfActor`, `selected kind`,
  `selection is all <name>` and `select all <name>` remain `.events`-source-name based.
  Unit/attack type, attack range, terrain and matchups continue to affect selected-unit
  orders/behavior after selection. Body-class/body-type selection is explicitly deferred
  to a separate later feature (see Open decisions), not part of this task.
- Selection and direct-read locals must stay reachable through `EventVariables`
  delegation: `Selectable`, `Building`, `Player`, `Hostile`, `Type`, `ResourceNode` and
  `NodeAmount` keep their current read/write behavior. In particular, `Hostile` must
  work through delegation regardless of whether it lives on `EnemyBody` or the base
  (right-click rules read it directly), base `CharacterBody.PlayerNumber` must stay
  connected to `my Player`, fog registration/filtering, right-click `SamePlayerAs` and
  production/research building ownership (`RightClickOrders.PlayerOf`), and `my Type`
  continues to mean the enemy type name (not body class). Direct reads such as
  `AllEnemiesDead`'s `GetLocal(..., "Type")` in `EventRuntime.TriggerPoll.cs` must keep
  working.
- `EnemyTypes` becomes the `EnemyTypes.events` row loader / template store for
  `EnemyBody`: `LoadData` builds typed `EnemyBody` templates (still backed by `DataTable`
  for live `<Type><Field>` overrides), `Builtins` become `EnemyBody` instances, and
  `enemy type` applies the template to the actor's body — creating/upgrading an
  `EnemyBody` only when needed, writing only fields present in the row, and recording
  `TypeName`/canonical type as today. `KnownTypeNames`, `AllTypeNames`, `CanonicalFor` and
  clone-name matching (`Pistolboy 2`) keep working.
- `UnitTypes` and `AttackTypes` fold into body traits; only word conversion/canonical
  helpers remain. Update all consumers to body fields/enums: `TerrainMap`, `AirPath`,
  `AirTargeting`, `Matchups`, `OrderManager`, `Conditions`, `EventRuntime.Orders`,
  `EventRuntime.Production`, `EventRuntime.Terrain`, `EventRuntime.LiftOff`,
  `EventRuntime.Stealth`, `RightClickOrders`, etc.
- Building terrain classification uses the same base `UnitKind`: `place` checks the
  staged template actor's `my unit type` against terrain before the clone's sheet runs
  (`EventRuntime.Production.cs`), and `land` checks the building's own type against the
  landing spot (`EventRuntime.LiftOff.cs`). A lifted building counts as air in attack
  gates while its stored kind stays `land`; an untyped building remains `land`. Template
  actors must have their bodies attached/readable through `EventVariables` before
  `place` so a template's `my unit type` is seen.
- Health family moves into `CharacterBody`; clamping/damage/death-edge logic lives on
  body methods (or thin helpers taking a body). Update `CombatHit`, `DamageTypes`,
  `Buffs`, `Vehicle`, `RightClickOrders`, `EventRuntime.Statements`/`Players` health-write
  hooks. Health spellings/aliases and legacy untracked behavior stay identical.
- Buffs continue to capture/restore arbitrary stats through `EventVariables`; character
  stats now route to the body. Verify buffs on `Speed`, `Health`, etc.
- Saving/loading: body fields serialize/restore with actor state (via save locals and/or
  an explicit body record) plus the selected body type id; old saves with plain stat
  locals hydrate the body on load. Hot reload refreshes `EnemyTypes` templates only; live
  bodies keep their values.

**Todo**
- [ ] Add `CharacterBody.cs` (core class, enums, presence flags, health methods,
      `CharacterBodySettings` capsule shape + `Sanitized()`, `MovementTraits` arcade
      capability profile, `EnemyBody`, `PlayableBody`) and type catalog/registry with
      registration, lookup and creation by id.
- [ ] Add body ownership to `SheetInstance`/runtime: attach body in `EventRuntime.Add`
      before `ApplyDeclarations`, detach on `Remove`, expose `BodyOf(actor)` and explicit
      assignment/selection API. Ensure staged template actors are live/attached before
      `place` reads their unit type.
- [ ] Move arcade movement state into `CharacterBody` and route traversal through the
      body: `Climb`, `Grab`, `JumpsSpent`, `Crouched`, `Sprinting`, airborne/air velocity/
      air-carry, fall hazard (`Falling`, `FallCellsLeft`, `FallSpeed`, `FallAccum`) and
      stamina/pace bookkeeping (`UsesPace`, `PaceMark`); update `TickClimbs`/`TickGrabs`/
      `TickFalls`, jump/wall-jump/climb/grab/crouch/sprint/fall actions, stamina and stance
      ticks, and `Airborne`/`Climbing`/`Crouched`/`Sprinting` conditions. Preserve default
      values, `my` override fallbacks/presence, landing/respawn resets, and all current
      sheet behavior; keep `MovementTraits` configurable per body type (including
      disabling a trait) without hardcoding an arcade roster.
- [ ] Move altitude/flight, axis freeze and SightFOV onto `CharacterBody`: `Altitude` +
      presence + pinned ground replacing `altitudeGrounds`, with `IsAltitudePinned`,
      `AirPath`/`AirTargeting`, `fly`/`lift off`/`ChaseAltitude` reading/writing the body;
      `Frozen` (`AxisFreeze`) on the body with `ConstraintX/Y/Z` delegation and
      `AxisConstraint`/`EventRuntime.Axis` reading it; `SightFOV` + presence beside
      `SightDistance` with `SightCone`/`EventRuntime.Sight` reading the body.
- [ ] Add body capsule configuration: `CharacterBodySettings` (+ `Sanitized()`), `Capsule`
      on `CharacterBody`, and `EventSheet`'s `Configure Character Body` opt-in + five
      capsule fields with Flax defaults converted to metres; apply on attach/registration
      (ticked → `CharacterController` radius/height/step/slope, warn if no controller;
      unticked → leave controller, still read `GroundCheckDistance`), map Flax height to
      Unity total height. Route stance resize/restore, grounded probes, wall/push/chase
      radius, crouch headroom and vent crawl through `Body.Capsule`.
- [ ] Route character variable names through bodies in `EventVariables`; enumerate body
      fields in `LocalNames`; keep standalone `EventVariables` behavior unchanged. Cover
      movement locals (`Jumps`, `JumpStrength`, `JumpMin`, `JumpCarryMax`,
      `JumpCarryWindow`, `Gravity`, `WallJumpPush`, `ClimbSpeed`, `LadderHeight`,
      `GrabDistance`, `GrabBreak`, `Grabbed`, `SprintSpeed`, `Stamina`, `MaxStamina`,
      `Stance`/`Sprinting`, `Altitude`/`altitude`, `ConstraintX`/`ConstraintY`/`ConstraintZ`,
      `SightFOV`) through the same delegation, preserving `HasLocal` semantics.
- [ ] Wire selection-related locals for Option A: keep `Selectable`, `Building`, `Player`,
      `Hostile`, `Type`, `ResourceNode`, `NodeAmount` readable/writable through
      `EventVariables` delegation; connect base `CharacterBody.PlayerNumber` to `my Player`
      and fog/right-click/production/research player reads; preserve `AllEnemiesDead`'s
      direct `Type` lookup.
- [ ] Preserve building semantics: model `Building` as an orthogonal base body flag (or
      delegated local) with no `BuildingBody` class/catalog; keep building template identity
      in `BuildingNameOf` (`Construction.BuildingOf` fallback `World.NameOf`), never in
      `my Type`; keep `IsBuildingActor`/`IsBuildingSheet`, box-select whole-bounds,
      `selected buildings`, building cards, right-click, fog footprints and
      production/research ownership using `my Player` working; make `place`/`land` terrain
      gates read base `UnitKind` from the template/building body; default untyped buildings
      to `land`.
- [ ] Rewrite `EnemyTypes` to load/apply `EnemyBody` templates; preserve built-ins, data
      overrides, missing-field semantics, unknown-type warnings and type-name matching.
- [ ] Rewrite `UnitTypes`/`AttackTypes` into body classification; update all C# consumers
      and conditions/actions/triggers that read them.
- [ ] Fold `HealthManager` and the health family into `CharacterBody`; update statements,
      buffs, combat, damage, vehicles and right-click rules; preserve aliases, clamping,
      death edge and legacy untracked behavior.
- [ ] Implement player body selection: user-definable `PlayableBody` subclasses,
      catalog registration, authoring/scene selection (or explicit C# assignment) and
      runtime selection for spawning/player choice; default base body for unassigned
      actors. Include selecting an arcade `MovementTraits` profile with the body type; do
      not hardcode a player roster.
- [ ] Add save/load support for body fields and selected body type + backward-compatible
      hydration from old stat locals; verify hot reload keeps live bodies.
- [ ] Update tests and tools: `EventHarness` coverage for existing sheet words through
      bodies, missing-vs-zero stats, health aliases/damage/death, buffs on body stats,
      `enemy type` row/built-in/override/unknown cases, unit/attack types and ranges,
      custom `PlayableBody` selected by id, save/load round trip and hot reload. Add
      building coverage: `place` terrain gate from the template body's `my unit type`,
      `land` terrain refusal from the building body, untyped buildings defaulting to
      `land`, `my Building` delegation, `BoxSelect` whole-bounds, building selection/cards
      and right-click, fog footprint, and `my Player` ownership in production/research.
      Run `SheetSweep` and `EventHarness`; compile the Unity project.
- [ ] Add arcade movement Test coverage in `EventHarness` and existing sheets:
      double jump via `my Jumps` 2 + `jump again` (and refusal with 1 / after spending),
      jump strength/min/carry/gravity/landing reset, wall jump push, climb/grab state and
      conditions, crouch/sprint pacing and stamina, `ClimbGrabTest`, `JumpTest`,
      `FlappyDemo`, `PlayerGrab`, `StanceTest`, `FPSLookTest`, `TPSPlayer`, `VentCrawlTest`,
      plus a custom `MovementTraits` profile disabling/overriding a trait. Add coverage for
      arcade lane rows `Knife`/`Brute`/`GrenadeGay` as `EnemyBody` templates (including
      `enemy type my name` clone matching and `kills my Type`) and direct base-body
      `Health` writes from the `BomberDemo`/`BomberEnemy` pattern. Run `SheetSweep` and
      `EventHarness`; compile the Unity project.
- [ ] Add capsule configuration coverage in `EventHarness`: `Configure Character Body`
      ticked applies sanitized radius/height/step/slope to the `CharacterController` with
      the height mapping, unticked leaves authored values alone but still supplies
      `GroundCheckDistance`, missing controller warns once, `Sanitized()` clamps invalid
      ranges, crouch shortens and `stand` restores the body shape, grounded/wall/push/chase
      probes use `Body.Capsule`, and existing TPS/FPS/Vent scenes keep current behavior
      with the box unticked by default.
- [ ] Add altitude/flight, fall-hazard, axis-freeze and SightFOV coverage in
      `EventHarness` and existing sheets: `my altitude`/`my Altitude` pin/land, airborne
      classification and chase altitude, `lift off`/`fly to ... at` and lifted-building
      air gating, `fall <n> cells`/`lock to grid` state, `my ConstraintX/Y/Z`
      frozen-axis walking and `HasLocal` behavior, `my SightFOV` cone width and default
      360, plus untyped bodies keeping current behavior.
- [ ] Verify existing RTS selection still works after the rewrite: click/drag selection
      (`SelectTest.events`), `my Selectable`/`my Building`, box-select friendly filtering,
      control groups, right-click orders (`Hostile`, `Player`, resource nodes), fog
      visibility/player reads, `AllEnemiesDead` (`Type` reads), and tank enemy `my Type`
      transitions. Keep `KindOfActor`/`selected kind` `.events`-source based — do not add
      body-type selection in this task.
- [ ] Confirm no `.events`, `GameFilesEmbedded.cs` or docs changed unless a new sheet
      selection word is explicitly added later.

**Acceptance**
- Every existing `.events` sheet parses and behaves the same (`my Speed`, `my Health`,
  `my unit type`, `my attack type`, `my attack range`, `enemy type`, `my Type`,
  `my Hostile`, health aliases, `me is ...` conditions).
- Character stats, body capsule shape and movement state exist once, in `CharacterBody`
  (including `MovementTraits`, `CharacterBodySettings`, `SightFOV`, altitude/flight and
  pinned-ground state, axis freeze, fall hazard, pace bookkeeping, and live
  climb/grab/jump/crouch/sprint/air state); no parallel copies remain in `SheetInstance`,
  `EventVariables` or static helper classes.
- Flight altitude, fall hazard, axis freeze and SightFOV keep their current behavior:
  `my altitude`/`my Altitude` pin/land and classify units as air, `lift off`/`fly to ...
  at` and lifted-building air gates work, `fall <n> cells`/`lock to grid` descends,
  `my ConstraintX/Y/Z` freeze walking axes, `my SightFOV` widens/narrows sight (default
  360), and untyped bodies keep all current defaults. `Team`, equipment/buff stats and
  derived/AI state remain plain locals/runtime state.
- Capsule configuration is opt-in on `EventSheet` like Flax's `Configure Character Body`:
  ticked applies the sanitized body shape to the actor's `CharacterController` (warn if
  none), unticked leaves the authored controller alone, and the default unticked state
  keeps every existing scene behaving as before; stance, ground probes, wall/push/chase
  radius, headroom and vent crawl all read the body's capsule.
- Arcade movement behavior is unchanged: climb/grab, double/multi-jump via `my Jumps` +
  `jump again`, wall jump, crouch/sprint/stamina and all `my` overrides keep current
  defaults and sheet semantics; a body profile can configure or disable those traits
  without a hardcoded roster. `Knife`/`Brute`/`GrenadeGay` remain ordinary `EnemyBody`
  templates and direct `my Health` writes on untyped base bodies still work.
- A project/game can define and register its own player body types and select one for an
  actor in scene/C# without changing `.events` or engine code.
- Existing RTS selection behaves the same: click/drag selection, box filtering, control
  groups, right-click orders and fog/player checks keep working; `KindOfActor`,
  `selected kind` and selection by `.events` source name are unchanged. No body-type-based
  selection is added in this task.
- Selection-critical locals remain readable/writable through `EventVariables` delegation
  (`Selectable`, `Building`, `Player`, `Hostile`, `Type`, `ResourceNode`, `NodeAmount`),
  including `AllEnemiesDead`'s direct `Type` lookup, base `CharacterBody.PlayerNumber`
  consistency with fog, and production/research ownership on buildings.
- Buildings behave the same: `my Building` is an orthogonal flag (no building body
  catalog), building template identity stays via `BuildingNameOf` and never `my Type`,
  and `IsBuildingActor`, box-select whole-bounds, building selection/cards/right-click,
  fog footprints, and production/research ownership keep working. `place` and `land`
  terrain gates use base `UnitKind` from the template/building body; untyped buildings
  remain `land`.
- `EnemyTypes.events` and built-in `Zombie`/`Turret` keep their current behavior.

**Open decisions**
- Body-type/body-class selection is deferred out of this task (initial rewrite preserves
  current `.events`-source selection semantics). If added later, whether via an optional
  additive sheet word (e.g. `character type "Rifleman"`) to select a body from `.events`
  or an explicit selection feature; adding a word touches `WordRegistry.cs`, parser and
  docs.
- How selection is exposed in Unity: a new authoring component (e.g.
  `CharacterBodyChoice`) vs a field on `EventSheet`; and whether player-facing selection is
  an in-game menu/spawn API only.
- Whether `Hostile`/`ExplosionDeath` stay only on `EnemyBody` or `Hostile` moves to the
  base (right-click rules can check it on any actor). Either placement must keep
  `my Hostile` reads/writes and right-click behavior unchanged through delegation.
- Final naming of the combat enum/value (`Melee` vs `Close`) while keeping the existing
  `melee`/`ranged` sheet words as aliases.
- Arcade movement profile shape: keep the existing trait set (climb, double/multi-jump,
  wall jump, grab, crouch, sprint) or add new abilities later (e.g. ledge grab/vault,
  wall slide, dash/roll, glide, air control). Confirm whether a disabled trait should
  refuse its verb when a body type opts out, or profiles only supply defaults; untyped
  base bodies keep all current abilities regardless.
- Capsule units/height convention: mirror Flax's `CharacterBodySettings` field meanings in
  metres (`Height` between sphere centres, mapped to Unity's total height
  `Height + 2 * Radius` on apply; crouch then operates on the mapped total) versus storing
  Unity's total `controller.height` directly. Confirm whether the `EventSheet` inspector
  fields use Misty metres as above (Flax's cm values divided by 100) and whether
  `Configure Character Body` should also be selectable per body type/catalog rather than
  only per `EventSheet` component.

---

## Task — Shared actor reference resolution helper  - Done [X]

**Goal:** Unify how `.events` actor references are resolved (`me`, `other`, scratch block
actors, `player <n>` / `Player<n>`, `player` / `nearest player`, `nearest <thing>`,
`random <thing>`, name lookup and tag fallback) and how tag candidates are scanned
(`World.ActorsWithTag` plus self/descendant exclusion) behind shared helpers. Existing
`.events` behavior stays the same unless a divergence is deliberately fixed and tested.

**What exists today**
- `EventRuntime.Actors.cs`: `ResolveThing` handles `nearest`/`random <thing>` (exact-name
  scan over `World.Actors()`, tag fallback, `FindActor` fallback), `nearest player` and
  delegates other names to `ResolveActor`; `ResolveActor` handles `me`, `other`, scratch
  block actors, `nearest player`, `player <n>` / `Player<n>` via `Players.TargetKind`,
  `nearest`/`random`, then `FindActor`. `NameIs` is an exact-name comparison.
- `Conditions.cs`: `ResolveSubject` only handles `me`, `other`, scratch and `FindActor` —
  it does **not** resolve `player`, `nearest player`, `nearest`/`random <thing>` or tags.
  `ResolveRangeTarget` handles aim targets, `nearest`/`random` → `ResolveThing`,
  `me`/`other`/scratch and `FindActor` — but not `player <n>`/`nearest player`.
  `Touching` uses both; `TouchingAny` (`<subject> is touching any <tag>`) scans
  `World.ActorsWithTag` directly with self/descendant exclusion.
- `EventRuntime.TriggerPoll.cs`: `PollTouchContact` duplicates the tag scan/exclusion for
  `me touches any <tag>` / `me stops touching any <tag>` and resolves named/material
  targets its own way; `ExitOther` only checks `FindActor(RequireName)` or the previous
  actor, ignoring tags/nearest/random/player. `Triggers.cs` parses touch forms with a
  hard-coded `me` subject.
- `EventRuntime.Arcade.cs`: `MatchesThingOrTag` is another name-or-tag rule
  (`NameMatchesThing` for numbered clones + `World.HasTag`) used by grid occupancy/lists.
  `EventRuntime.Ui.cs` also calls `World.ActorsWithTag` directly.
- `Players.cs` owns player word/number parsing (`TryReadNumber`, `TryReadReference`,
  `TargetKind`); `EventRuntime.Players.cs` owns `PlayerActor` and slot bindings.

**Todo**
- [ ] Add shared actor-reference resolution helpers (no engine types needed for the pure
      rules; usable headlessly through `IEventWorld`) covering `me`, `other`, scratch block
      actors, `player <n>` / `Player<n>`, `player` / `nearest player`, `nearest <thing>`,
      `random <thing>` (name scan then tag fallback with self exclusion), and `FindActor`
      fallback; expose explicit subject/target/action/exit entry points where their current
      semantics differ.
- [ ] Add a shared tag-candidate helper (tag scan + self/descendant exclusion, and
      name-or-tag matching where appropriate) and reuse it for `nearest`/`random` tag
      fallback, `TouchingAny`, `PollTouchContact`, `ExitOther`, `Arcade.MatchesThingOrTag`
      / grid queries and `Ui` where the semantics match.
- [ ] Route `ResolveActor`, `ResolveThing`, `Conditions.ResolveSubject`,
      `Conditions.ResolveRangeTarget`, `PollTouchContact` named-target resolution and
      `ExitOther` through the helper; remove duplicated scan loops.
- [ ] Decide whether `ResolveSubject` should also resolve players/nearest/random/tags and
      whether `ExitOther` should resolve tags/nearest/random/player like `Touching` —
      preserve current behavior explicitly with tests or fix as a deliberate change.
- [ ] Tests in `EventHarness`: `me`/`other`/scratch, `player 1`/`player 2`,
      `nearest player`, `nearest <name>` vs tag fallback vs `FindActor` fallback,
      `random <name>/<tag>`, self/descendant exclusion, `me is touching any <tag>` and
      `when me touches/stops touching/leaves any <tag>`, `me is touching other`/`nearest`,
      exit `other`, and `MatchesThingOrTag` numbered clones. Run `SheetSweep` and
      `EventHarness`; compile the Unity project.
- [ ] Confirm `CharacterBody` delegation uses this single resolution path for all actor
      reads/writes (including right-click, trigger and condition lookups) and no `.events`,
      `GameFilesEmbedded.cs`, docs or existing sheet words change.

**Acceptance**
- Each reference-resolution and tag-scan path above goes through one shared helper; no
  duplicated `World.ActorsWithTag` scan loops or divergent `me`/`other`/`player` handling
  remain.
- All new harness tests plus existing `SheetSweep`/`EventHarness` pass with current
  `.events` behavior unchanged (or documented intentional fixes).

**Open decisions**
- Scope: full unified resolver (players/nearest/random/tags across subject, target,
  trigger and exit) vs a narrower touch/tag helper only.
- Whether to preserve or intentionally fix `ResolveSubject`'s missing player/nearest/tag
  support and `ExitOther`'s tag/nearest/random/player gaps.
- Whether `Arcade.MatchesThingOrTag` (numbered-clone name matching + `HasTag`) becomes the
  single name-or-tag rule, or stays separate because nearest/random intentionally use
  exact names and exclude self.
- Sequencing relative to the `CharacterBody` rewrite: do this helper before body
  delegation so body-backed reads/writes have one resolution path, or alongside it.