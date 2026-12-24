# GTA 2 → Misty EventManager Porting Documentation

This file documents porting GTA 2 features to the **Misty Engine 0.5.3 EventManager port**.

- **Engine API:** `My project/Library/ScriptAssemblies/build/MistyEngine.cs` (Misty 0.5.3 C# API)
- **EventManager code:** `My project/Assets/EventManager/` (runtime, parser, actions, triggers, conditions, save, UI, audio)
- **Sheets:** `My project/Assets/EventManager/GameFiles/` (`*.events`)
- **Word reference:** `My project/Assets/EventManager/Parser/WordRegistry.cs` and `doc/`

## Status legend

- **READY** — supported today by existing EventManager words / systems.
- **SHEET** — buildable with ordinary `.events` sheets using existing words (no runtime change needed).
- **EXTEND** — needs new runtime words and/or C# support.
- **BLOCKED** — needs an engine API Misty 0.5.3 does not expose.

## Sandbox conventions for every snippet below

- Events start with `when`; bodies are indented **2 spaces**. Top level allows only `when`, `var`, `const`, `include`, `bind`, and named blocks (`== name ==`). Bare `set` lines at top level are a load error; wrap setup in `when game starts` or `when scene starts`.
- Variables are **single-word names**. `my <name>` is per-actor; a capitalized bare name (e.g. `WantedLevel`, `Score`) is a shared global. Globals live in one shared `EventVariables` store that every live sheet reads (`EventRuntime.cs:363,573-576`). **Keyed tables** (language upgrade 1) hold per-gang/district values in one name: `set Respect key "Zaibatsu" to 10`, read with `Respect key "Zaibatsu"`. **Dynamic lookup** (language upgrade 8) reads or writes a variable by text name: `get variable named my StatName`, `set variable named my StatName to 5`.
- Writes are `set <var> to <value>`; `set my <name> to <value>`. `add <plain value> to <var>` takes one plain value — do arithmetic in a `set` line (`set Score to Score + 100 * ScoreMultiplier`); `add` rejects expressions at parse time.
- Numeric helpers work as words or calls: `clamp <value> to <min> and <max>`, `min <a> and <b>`, `max <a> and <b>`, `round <value>`, `abs <value>`, `10% of <value>`, and `clamp(value, min, max)`, `min(a, b)`, `max(a, b)`, `round/floor/ceil/abs(value)`. Operands and arguments take inline arithmetic (`clamp WantedLevel + 1 to 0 and 6`; the last word-form operand takes the operators after it), and parentheses group a value expression like `(A + B) * 2`. Helpers and grouping stay out of conditions, trigger values and `run` arguments.
- Conditions use words: `is`, `is not`, `is higher than`, `is lower than`, `is greater than`, `is less than`; `>=`, `<=`, `>`, `<` are not syntax. `elif <condition>` chains onto the `if` above it, and `switch <value>` with `case <label>` blocks (and optional `otherwise`) is lowered by the parser to the same `if`/`elif`/`otherwise` chain.
- `when <var> becomes <value>` fires when the value arrives at **that exact value**; it is not a threshold. To watch a threshold, use `when <var> changes` and test with `if <var> is higher than <n>`, guarded by a flag/state if the action must fire once.
- Triggers validate at load time. `<thing>` in a trigger is an unquoted actor name (one or more words, no quotes). `touches`/`overlaps` take a **single unquoted token** (`TokenGTA2`) or `touches any <tag>`; spawn targets are single actor names. Rename actors with underscores (`Payphone_Green1`, `Church_JesusSaves`, `PaynSpray`) and tag reusable things.
- Timed events are `when every <n> seconds` (`seconds` is always plural).
- Keys use the engine names (`W`, `Space`, `Left Shift`, `Mouse 0` for left click — `Left Mouse` is not a key name and falls through as a UI button).
- `#` starts a comment.
- Units: Flax uses centimetres, Misty uses metres (divide Flax cm by 100). A few word notes in the registry still say centimetres (e.g. `goto ... by`), so verify values per word; all snippets here use metres.
- Constants for the examples: `Player1` is the player actor (or `player 1 joins` binds the sheet's actor to slot 1); custom actors (`Payphone_Green1`, `NearPlayer`, `PoliceCar`, `SWATVan`, `ArmyTank`, `FuroreGT`, `PaynSpray`, `Waypoint`, `TokenGTA2`, `Church_JesusSaves`) are staged scene actors/templates, and sound/music names are pre-authored `AudioSource` actors.

## Misty 0.5.4 API facts that shape the port

- **Audio:** `AudioSource` exposes `Play/Stop/Pause/UnPause/isPlaying/volume/pitch/loop/mute/time` plus `clip` and `PlayOneShot`, and static `PlayClipAtPoint(clip, position, volume, pitch)`. Misty 0.5.4 also has `AudioClip` (`name`, `length`), `Resources.LoadAudioClip` and `Resources.Load<T>` (task 78 in `tasks.md`): one-shot sounds and steps load clip files by name/path without a prepared source, and a missing clip file falls back to a sound-bank actor. Music and voice still need a scene `AudioSource` as the player. No audio mixer assets/buses; the runtime owns volume levels.
- **Animation:** full `Animator` API (states, parameters, speed, root motion, IK) plus the legacy `Animation` component (clip events reach C# methods by name). There is no Animator clip-event list or sheet bridge; authored percentage markers (`hits "<marker>" at <n>%`) are the sheet path.
- **Physics:** `Rigidbody` (velocity, AddForce, AddTorque, AddExplosionForce, MovePosition, MoveRotation), `CharacterController`, `Physics` raycasts and colliders exist. `EventSheet.UsePhysicsMovement` exists as a field (`EventSheet.cs:6`) but is not read anywhere; movement uses `CharacterController`/`Rigidbody` automatically when present.
- **Scenes:** `SceneManager.LoadScene/LoadSceneAsync/UnloadSceneAsync`, additive scenes via `add scene`/`unload scene`; a level is a scene (set `EventManager.SceneName` in each scene for `restart scene` and saves).
- **UI:** `Text`, `Image`, `Button`, `Slider`, `Toggle`, `InputField` are scene-authored components. There is no `Canvas`, `RectTransform`, layout/anchoring API, UI creation from C#, or runtime sprite/texture setter; image art is a hidden child actor named `Sprite_<name>` under its box.
- **Files:** `Application.persistentDataPath` now exists in 0.5.3 (`MistyEngine.cs:2232`). EventManager still resolves `GameFiles` by walking up from base/CWD/assembly dir and stores saves under `<project root>/Saves`.
- **Missing:** networking classes, video playback, weather/atmospheric fog/day-night, audio mixer.

---

## High Priority — Core Gameplay

### 1. Faction & Respect System (GTA 2 Core)
- **Goal:** Replicate 7 gangs across 3 districts with mutual rivalry and respect meters.
- **TK equivalent:** Gang states, respect-based mission gating.
- **Status:** **SHEET (built 2026-12-24)** — no faction engine is needed. Keyed tables (upgrade 1) hold one respect per gang, and team relations (upgrade list below, `Teams.cs`) give alliance and hostility. The working sheet is `GameFiles/GTA_Factions.events`.
- **Gang data (GTA 2):**
  | District | Gangs | Rivals |
  |---|---|---|
  | Downtown | Zaibatsu, Loonies, Yakuza | Zaibatsu→Loonies, Loonies→Yakuza, Yakuza→Zaibatsu |
  | Residential | Zaibatsu, Rednecks, Scientists | Zaibatsu→Rednecks, Rednecks→Scientists, Scientists→Zaibatsu |
  | Industrial | Zaibatsu, Russian Mafia, Hare Krishna | Zaibatsu→Hare Krishna, Hare Krishna→Russian Mafia, Russian Mafia→Zaibatsu |

  Zaibatsu is the only gang in all three districts and faces a different rival in each, so the sheet keeps one rival table per district (`RivalDowntown`, `RivalResidential`, `RivalIndustrial`).
- **EventManager equivalent** (`GTA_Factions.events`):

```events
# One respect table, one data row per gang. Seeded in `when game starts`.
when game starts
  set RespectMax to 100
  set HostileBelow to 25
  set GangDistrict key "Loonies" to "Downtown"
  set RivalDowntown key "Zaibatsu" to "Loonies"
  set Respect key "Zaibatsu" to 0
  set UnlockAt key "Zaibatsu" to 20

# Any sheet changes respect with one typed event:
#   send event "respect" with gang "Loonies" and amount 5
# Fields arrive as `my event_gang` and `my event_amount`. This handler is the only
# place that writes, clamps and gates, so no `when <table key> changes` is needed.
when event "respect" arrives
  set my GangRespect to Respect[my event_gang] + my event_amount
  set my GangRespect to clamp my GangRespect to 0 and RespectMax
  set Respect[my event_gang] to my GangRespect
  if my GangRespect is lower than HostileBelow
    set GangFights key my event_gang to true
  if my GangRespect is higher than UnlockAt[my event_gang]
    unless Unlocked[my event_gang] is true
      set Unlocked[my event_gang] to true

# Killing a gang member costs respect: the victim sends it from its death path.
when my Health becomes 0
  if my Team is not ""
    send event "respect" with gang my Team and amount -5

# The shooting legs are not here: they run on the gang actors in GTA_City.events
# (`when me sees GangMember by 12 and my Role is "gang" and me is hostile to GangMember`).
```

- **Notes:**
  - Keyed tables, not one global per gang: `set Respect key "Zaibatsu" to 10`, `add 5 to Respect["Zaibatsu"]`, `deduct 5 from Respect["Zaibatsu"]`, `if Respect has key "Zaibatsu"`, `count of Respect`, `repeat for each key in Respect`. The table is a shared global and is saved, so `save game` keeps every meter. A missing key reads 0 and warns once, so seed each gang in `when game starts`.
  - `when RespectZaibatsu becomes > 50` and `when Respect["Zaibatsu"] becomes 50` are invalid: `becomes` takes one exact value and is not a threshold. The sheet tests the threshold in the same handler that writes the value, guarded by `Unlocked[<gang>]` so the unlock fires once. For a change made outside that handler, use `when Respect["Zaibatsu"] changes` + `if ... is higher than <n>`.
  - A trigger's extra condition stays on one line: `when me sees GangMember by 12 and me is hostile to GangMember`. An indented `and ...` line under a trigger is a load error (`and` needs a condition on both sides).
  - Attach `GTA_Factions.events` to one actor only: the handler is a write path, so two copies would add each respect change twice.
  - One actor runs one `EventSheet`: `EventManager.RegisterInternal` keeps the first sheet of an actor and drops the rest, and locals (`my X`) belong to the actor, not to the sheet. Two sheets on one actor therefore need two actors, and a sheet that must read a moving actor names it (`if Player1 is near <thing> by <n>` inside a poll).
  - `unlock Mission "Payphone Green"` is not a word. Gate access with a flag or an objective (`set objective "payphone_green" to "Payphone Green unlocked"`).
  - `gang "Loonies" attacks on sight` is sheet logic, not a word: set `my Team` on each gang actor, then write `when me sees <actor> by <n>` + `and me is hostile to <actor>` + `damage <actor> by my Damage`. The relations are `Teams.cs`: `is allied with`, `is hostile to`, `player 1 is on team "Zaibatsu"` and `when team "Zaibatsu" scores` (`Team_<id>_Score`). The sheet keeps a `GangFights` table so a hostile gang can be found by name. `enemy type` + `EnemyTypes.events` still works for one-type enemies.
  - No `.scene` exists yet, so the sheet is data and rules only: the actor it names (`GangMember`) and the respect bars arrive with the scene. No `.events` file is renamed to add the `GTA_` prefix silently — every GTA sheet uses that prefix from now on (`GTA_Factions`, then `GTA_Wanted`, `GTA_Missions`, ...).

### 2. Wanted / Law Enforcement System
- **Goal:** 6-level escalation → Police → SWAT → FBI → Army.
- **TK equivalent:** `CGameState` wanted level, police spawn per tier.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Wanted.events`. No wanted-level manager is needed: the global `WantedLevel`, a `CrimePoints` table and `spawn <template> at nearest player` do the work. Cop cars drive only when §7 vehicle words meet the scene.
- **Tiers:**
  | Level | Unit sent |
  |---|---|
  | 0 | none |
  | 1–3 | `PoliceCar` |
  | 4–5 | `SWATVan` |
  | 6 | `ArmyTank` |

  GTA 2 also sends FBI agents near level 5. Split the 4–5 branch and add one spawn line and one unit if FBI must be its own tier.
- **EventManager equivalent** (`GTA_Wanted.events`):

```events
# Crime points in one table, one row per crime. Seeded in `when game starts`.
when game starts
  set WantedMax to 6
  set WantedDecaySeconds to 30
  set WantedLevel to 0
  set my WantedTimer to 0
  set CrimePoints key "assault" to 1
  set CrimePoints key "cop killed" to 2
  set CrimePoints key "explosion" to 3
  clear TierSpawned

# Any sheet raises the level with one typed event:
#   send event "wanted" with crime "cop killed" and amount 1
# Fields arrive as `my event_crime` and `my event_amount`. `becomes` is exact-value
# only, so the tier test runs here, in the same run that writes the value.
when event "wanted" arrives
  set my WantedDelta to my event_amount
  if CrimePoints has key my event_crime
    set my WantedDelta to CrimePoints[my event_crime]
  set WantedLevel to WantedLevel + my WantedDelta
  set WantedLevel to clamp WantedLevel to 0 and WantedMax
  set my WantedTimer to WantedDecaySeconds

  if WantedLevel is 0
    clear TierSpawned
    stop this event
  if WantedLevel is higher than 5
    set my WantedTier to 6
  otherwise
    if WantedLevel is higher than 3
      set my WantedTier to 4
    otherwise
      set my WantedTier to 1

  # One unit per tier, not one per change: TierSpawned holds the tiers already sent.
  if TierSpawned[my WantedTier] is not true
    set TierSpawned[my WantedTier] to true
    if my WantedTier is 6
      spawn ArmyTank at nearest player
    elif my WantedTier is 4
      spawn SWATVan at nearest player
    elif my WantedTier is 1
      spawn PoliceCar at nearest player

# The chase cools down: each quiet second spends the timer, each spent timer drops a level.
when every 1 seconds
  if WantedLevel is higher than 0
    add -1 to my WantedTimer
  if my WantedTimer is lower than 0
    set my WantedTimer to 0
  if my WantedTimer is 0 and WantedLevel is higher than 0
    set WantedLevel to WantedLevel - 1
    set my WantedTimer to WantedDecaySeconds
    if WantedLevel is 0
      clear TierSpawned

# Pay 'n' Spray: the garage is a scene actor named `PaynSpray`. `respray me` repairs
# the car and the sheet clears the level, once per visit.
when me touches PaynSpray and me is driving and Money is higher than 99
  unless my GarageUsed is true
    set my GarageUsed to true
    respray me
    set Money to Money - 100
    set WantedLevel to 0
    clear TierSpawned
```

- **Notes:**
  - `clamp` takes two forms: `clamp <value> to <min> and <max>` and `clamp(value, min, max)`. Both accept expressions, so `set WantedLevel to clamp(WantedLevel + 1, 0, 6)` and `set WantedLevel to clamp WantedLevel + 1 to 0 and 6` work.
  - `spawn PoliceCar "Patrol" at Waypoint "NearPlayer"` is invalid: the shape is `spawn <template> at <spot>` with single actor names and no inline clone names. Stage the template `PoliceCar` and waypoint `NearPlayer` in the scene; `at nearest player` also works. Clones get the template sheet, so guard template movement/lifecycle with `my IsClone is true`.
  - `when me enters Respawn "Pay'n'Spray"` is invalid (`enters` is not a trigger; quoted tokens fail trigger shapes). Use `when me touches PaynSpray by 3` or `when me is near PaynSpray by 2`.
  - `when WantedLevel becomes N` fires only when the value lands exactly on N, so it skips a jump from 1 to 4. `when WantedLevel becomes 4` is not a threshold either. The sheet tests the tier in the run that writes the value and holds it in `TierSpawned`, so each tier sends its unit once. For a level changed outside that run, use `when WantedLevel changes` + `if WantedLevel is higher than <n>`.
  - `respray me` already sets `WantedLevel` to 0 when that global exists, so the explicit `set WantedLevel to 0` in the sheet is only there to clear `TierSpawned` in the same run.
  - Attach `GTA_Wanted.events` to one actor only: the handler is a write path, so two copies would add each crime twice. `when player 1 dies` clears the level.
  - That one actor must be the player. `me is driving` and `respray me` read the sheet's own actor, so a sheet on a data host can never run the garage block. One actor also runs one sheet, so the demo keys ride at the end of `GTA_Wanted.events` under a marked scaffolding section.
  - `GTA_Demo.scene` stages `PaynSpray` (a solid garage block) and `Car`. Press E to sit in the car, then drive into the garage: the sheet clears the level and takes 100 from `Money`. The demo starts `Money` at 200. `touches` measures collider surface to collider surface, so both actors need colliders.
  - `PoliceCar`, `SWATVan`, `ArmyTank` and `PaynSpray` are staged with `GTA_Demo.scene`, and `at nearest player` needs a joined player body.

### 3. District / Level Streaming
- **Goal:** 3 districts (Downtown/Residential/Industrial), score unlocks the next.
- **TK equivalent:** `CLevel` tile-based, level progression.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Districts.events`. No `DistrictManager` is needed: scene loading is READY and the score gate is sheet logic over keyed tables.
- **Districts:**
  | Number | Name | Scene | Points to pass |
  |---|---|---|---|
  | 1 | Downtown | `GTA_Downtown` | 10000 |
  | 2 | Residential | `GTA_Residential` | 20000 |
  | 3 | Industrial | `GTA_Industrial` | 30000 |

  The scene names are placeholders until the scenes exist. Four tables hold one row per district: `DistrictName`, `DistrictScene`, `DistrictScore` and `DistrictLoaded`.
- **EventManager equivalent** (`GTA_Districts.events`):

```events
# One row per district in four tables, the same style as GTA_Factions.events.
when game starts
  set DistrictCount to 3
  set CurrentDistrict to 1
  set DistrictName key "1" to "Downtown"
  set DistrictScene key "1" to "GTA_Downtown"
  set DistrictScore key "1" to 10000
  set TargetScore to DistrictScore[1]
  set Score to 0
  set DistrictLoaded key "1" to true

# Per-scene setup: the title for HUD labels and saves.
when scene starts
  set DistrictTitle to DistrictName[CurrentDistrict]

# Score opens the next district. `becomes` is exact-value only, so watch changes,
# test the threshold, and hold each load in the DistrictLoaded table.
when Score changes
  if CurrentDistrict is DistrictCount
    stop this event
  if Score is lower than TargetScore
    stop this event
  set NextDistrict to CurrentDistrict + 1
  if DistrictLoaded[NextDistrict] is true
    stop this event
  set DistrictLoaded[NextDistrict] to true
  set CurrentDistrict to NextDistrict
  set TargetScore to DistrictScore[NextDistrict]
  set Score to 0
  send message "district unlocked"
  # `load scene` takes a quoted literal, so each district names its own scene.
  if CurrentDistrict is 2
    load scene "GTA_Residential"
  elif CurrentDistrict is 3
    load scene "GTA_Industrial"
```

- **Notes:**
  - Top-level `set` lines (`set my CurrentDistrict "Downtown"`) are both a load error and missing `to`; wrap setup in `when game starts`/`when scene starts` and always write `set ... to ...`.
  - Districts are scenes. `load scene "<SceneName>"` loads one; `next level` + `when level complete` and `restart scene` also exist (see `LevelProgressTest.events`). `when level starts` is the same as `when scene starts`. Set `EventManager.SceneName` in each scene so `restart scene` and `save game`/`load game` know the level.
  - `reload District "Residential"` is not a word; use `load scene`.
  - If the score can jump past more than one target at once, the sheet still moves one district per load: `NextDistrict` clamps to the next number and `DistrictLoaded` refuses a second load of a district already entered. Moving `CurrentDistrict`/`TargetScore` before `load scene` keeps the new scene correct.
  - `CurrentDistrict` is a number now, not a text name, so comparisons are `is`, `is higher than` and `is DistrictCount`; read the name with `DistrictName[CurrentDistrict]`.
  - `load scene` takes one quoted literal (`Actions.cs`), so each district names its own scene in an `if`/`elif`. A table value cannot be passed to it.
  - Attach `GTA_Districts.events` to one actor that survives `load scene`, or the gate dies on the load it triggers. `when game starts` seeds the tables once per session; `when scene starts` runs on every load.
  - The last district does not open a new scene: the sheet stops and sends `"final district complete"` (the final job belongs to §4). `when message "restart district" arrives` resets the score and calls `restart scene`.
  - No `.scene` exists yet: `GTA_Downtown`, `GTA_Residential` and `GTA_Industrial` are the names to create.

### 4. Mission Manager (Payphone-Gated)
- **Goal:** Green/yellow/red payphones, respect-tiered missions, rewards.
- **TK equivalent:** `CPayphone` missions, `CGameState` mission tracking.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Missions.events`. Objectives are READY and the gating is sheet logic over keyed tables. No `Mission` or `tier` word exists, and none is needed.
- **Missions:**
  | Phone | Colour | Mission id | Needs | Money | Score | Respect |
  |---|---|---|---|---|---|---|
  | `Payphone_Green1` | green | `delivery` | open | 500 | 100 | +5 Zaibatsu |
  | `Payphone_Yellow1` | yellow | `hit` | Zaibatsu 30 | 1500 | 300 | +10 Zaibatsu |
  | `Payphone_Red1` | red | `assassinate` | Loonies 70 | 3000 | 800 | +15 Loonies |

  Six tables hold one row per mission: `MissionText`, `MissionGang`, `MissionRespect`, `MissionReward`, `MissionScore` and `MissionRespectReward`. `MissionId` maps a phone colour to a mission id.
- **EventManager equivalent** (`GTA_Missions.events`):

```events
# One row per mission. Add a mission by adding a row to each table plus one phone trigger.
when game starts
  set MissionId key "green" to "delivery"
  set MissionText key "delivery" to "Deliver the package"
  set MissionGang key "delivery" to "Zaibatsu"
  set MissionRespect key "delivery" to 0
  set MissionReward key "delivery" to 500
  set MissionScore key "delivery" to 100
  set MissionRespectReward key "delivery" to 5
  set MissionActive to ""
  set MissionsDone to 0
  clear DoneMissions
  clear LockedSound

# Yellow phone: needs Zaibatsu respect 30. The gate reads the respect table, not a global.
# `when me is near <thing>` reads the sheet's own actor and `when <actor> is near <thing>`
# is not a trigger, so the sheet polls instead and watches the player by name.
when every 0.2 seconds
  if Player1 is near Payphone_Yellow1 by 2
    set my PhoneMission to MissionId["yellow"]
    if MissionActive is ""
      unless DoneMissions has key my PhoneMission
        set my PhoneGang to MissionGang[my PhoneMission]
        if Respect[my PhoneGang] is lower than MissionRespect[my PhoneMission]
          unless LockedSound["yellow"] is true
            set LockedSound key "yellow" to true
            play sound "locked"
        otherwise
          set objective "hit" to MissionText[my PhoneMission]
          set MissionActive to my PhoneMission

# `when objective` takes a literal id, so each mission names its own gate.
when objective "hit" is completed
  send event "mission done" with id "hit"

when objective "hit" is failed
  if MissionActive is "hit"
    set MissionActive to ""

# One reward path. Fields arrive as `my event_id`; respect is written by GTA_Factions.
when event "mission done" arrives
  set my DoneId to my event_id
  if MissionActive is my DoneId
    set MissionActive to ""
  if DoneMissions has key my DoneId
    stop this event
  set DoneMissions key my DoneId to true
  set my DoneGang to MissionGang[my DoneId]
  set my DoneAmount to MissionRespectReward[my DoneId]
  set Money to Money + MissionReward[my DoneId]
  set Score to Score + MissionScore[my DoneId]
  set MissionsDone to MissionsDone + 1
  send event "respect" with gang my DoneGang and amount my DoneAmount
```

- **Notes:**
  - `when me is near Payphone "Green1"` is a load error (quoted token inside a trigger thing). Use one-token actor names (`Payphone_Green1`) or multi-word unquoted names matching the scene actor exactly.
  - `start Mission "Delivery" tier "easy"` is not supported; `when Mission "Delivery" completes` is not a trigger. Use objectives: `set objective "<id>" to "<text>"`, `complete objective "<id>"`, `fail objective "<id>"`, `when objective "<id>" is completed`, `when objective "<id>" is failed`, `when all objectives are completed`. Objective state lives in ordinary globals (`Objective_<id>_Text`, `Objective_<id>_State`) and pending objectives paint the scene's `ObjectiveList` in id order.
  - Tiers are rows, not globals: `set MissionRespect key "hit" to 30` and the gate reads `Respect[MissionGang[my PhoneMission]]` by name. `unless my Respect "Zaibatsu" becomes > 30` is invalid, and so is one global per gang (`RespectZaibatsu`); use the shared `Respect` table (see §1) and test it with `if Respect[my PhoneGang] is lower than MissionRespect[my PhoneMission]`.
  - One mission at a time: `MissionActive` holds a mission id or `""`, and the three phone triggers start a mission only when it is empty. `set state mission_hit` also works, but a shared id is easier to compare across sheets.
  - The failure and reward paths both free the phone only when the id equals `MissionActive`, so a late reward or a stale failed objective cannot end a different mission. `DoneMissions` holds the missions already paid, so a reward fires once.
  - Money and score rewards write the shared globals `Money` and `Score`, so `GTA_Districts` reads the score for its gate. Respect goes through `send event "respect"` to `GTA_Factions`.
  - `multiply my ScoreMultiplier by 1.1` is not a word; `set ScoreMultiplier to ScoreMultiplier * 1.1`.
  - `play sound "locked"` loads a clip file named `locked` from `Assets/` at run time (task 78); a name with no clip file still needs a pre-authored sound-bank actor named `locked`.

### 5. Living City Simulation
- **Goal:** Pedestrians, carjackers, pickpockets, gang patrols, emergent fights.
- **TK equivalent:** `CCivilian`, `CTraffic`, `CGangAI`.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_City.events`. One sheet drives both roles; the scene sets `my Role` on the actor. Traffic and carjacking need §7.
- **Roles:**
  | Role | Walks | Flees | Chases | Damage | Behaviour |
  |---|---|---|---|---|---|
  | `civilian` | 1 | 1.7 | 1.7 | 0 | `calm`: wander, `flee` on gunfire |
  | `gang` | 1.2 | 2.2 | 2.5 | 1 | `patrol`: waypoints, `engage` hostiles |

  Five tables hold one row per role: `RoleWalkSpeed`, `RoleFleeSpeed`, `RoleChaseSpeed`, `RoleDamage` and `RoleHealth`. An actor with no role is a civilian.
- **EventManager equivalent** (`GTA_City.events`):

```events
# One row per role. The scene sets `set my Role to "gang"` on a gang actor.
when game starts
  set RoleWalkSpeed key "civilian" to 1
  set RoleFleeSpeed key "civilian" to 1.7
  set RoleChaseSpeed key "civilian" to 1.7
  set RoleDamage key "civilian" to 0
  set RoleHealth key "civilian" to 40
  set RoleWalkSpeed key "gang" to 1.2
  set RoleFleeSpeed key "gang" to 2.2
  set RoleChaseSpeed key "gang" to 2.5
  set RoleDamage key "gang" to 1
  set RoleHealth key "gang" to 100

when me appears
  if my Role is ""
    set my Role to "civilian"
  set my Speed to RoleWalkSpeed[my Role]
  set my FleeSpeed to RoleFleeSpeed[my Role]
  set my ChaseSpeed to RoleChaseSpeed[my Role]
  set my Damage to RoleDamage[my Role]
  # A `.scene` holds no stat component, so health is a sheet value, seeded here.
  if my MaxHealth is lower than 1
    set my MaxHealth to RoleHealth[my Role]
    set my Health to RoleHealth[my Role]
  if my Role is "gang"
    set state patrol
  otherwise
    set state calm

# Civilians wander; gangs walk their waypoints.
when state is calm
  wander speed my Speed

when state is patrol
  goto random Waypoint speed my Speed facing forward

when me arrives at Waypoint state patrol
  wait random 0.5 to 2 seconds
  set state patrol

# Gunshots come through the sound bus. A hearing trigger sets no `other`, so the
# flee leg only picks a speed and a direction.
when me hears "gunshot" by 12
  unless my Invulnerable is true
    if my Role is "civilian"
      set state flee

when state is flee
  wander speed my FleeSpeed
  wait random 2 to 4 seconds
  if my state is "flee"
    set state calm

# Hostility is team relations (`Teams.cs`), not a name list: one line covers every
# rival pair, and a friendly gang member is never attacked.
when me sees GangMember by 12 and my Role is "gang" and me is hostile to GangMember
  set state engage

when state is engage
  if me is near GangMember by 1.5
    play anim "Attack"
    damage GangMember by my Damage
    wait 1 seconds
  otherwise
    goto GangMember speed my ChaseSpeed facing forward

when me stops seeing GangMember by 12 state engage
  set state patrol
```

- **Notes:**
  - `set my behavior "wander"` / `set my mode "patrol"` are load errors (missing `to`); write `set my behavior to "wander"`. Prefer the built-in state machine (`set state`, `when state is`, `state <name>` gate).
  - `wander`, `still`, `face`, `goto`, `goto random`, `when me arrives at`, `sees`, `stops seeing`, `hears` are built in. Stage several actors named `Waypoint` (or a per-route name like `EscapeWaypoint`) for `goto random`; there is no `goto random Waypoint "Escape"` inline-name form.
  - `when message "gunshot" near me` is not a trigger; use `when me hears "gunshot" by 12`.
  - `send message "hurt" to nearest Police` is valid, but the built-in hit path is `damage <target> by <n> [type]` (health/armor/resistances + `"damage"` message + death edges).
  - `when me appears` also fires on parked spawn templates; guard template actors with `my IsClone is true` (see `SpawnTest.events`).
  - One sheet, two roles: the role is data (`my Role`) and the speeds come from `RoleWalkSpeed[my Role]` and the other three tables, so a new role (a guard, a pickpocket) is one row per table plus one `if`. Do not attach the old separate civilian and gang sheets as well, or the actor gets two `wander` and `goto` legs in the same frame.
  - A gang actor takes its team from the `GangOfActor` table, keyed by the scene actor name (`GangMember_Zaibatsu1` → `Zaibatsu`), so one sheet covers every gang and the scene places no code. A different name needs a row here or `set my Team to "<gang>"` in its own sheet. Without a team, `me is hostile to <actor>` is false and the gang never fights. Rival pairs come from §1; the same `GangMember` name is used for the other side, so the scene actor name matters more than the gang name.

### 6. Scoring & Progression
- **Goal:** Target score per level, multiplier, destruction points.
- **TK equivalent:** `CGameState` score, multiplier, level progression.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Score.events`. Globals + `set` math + `clamp`; no score manager needed. Runs on its own empty host actor.
- **Points:** one row per source in the `ScoreSource` table: `kill` 50, `car` 100, `bonus` 500. A source with no row sends its own `amount`. The multiplier starts at 1 and stops at 3.
- **EventManager equivalent** (`GTA_Score.events`):

```events
when game starts
  set Score to 0
  set ScoreMultiplier to 1
  set ScoreSource key "kill" to 50
  set ScoreSource key "car" to 100
  set ScoreSource key "bonus" to 500
  set my Award to 0
  set my ScoredRecently to false

# One award. An amount of 0 falls back to the table row for that source.
when event "score" arrives
  set my Award to my event_amount
  if my Award is 0
    if ScoreSource has key my event_source
      set my Award to ScoreSource[my event_source]
  if my Award is 0
    stop this event
  set Score to Score + my Award * ScoreMultiplier
  set my ScoredRecently to true
  add 0.1 to ScoreMultiplier
  set ScoreMultiplier to clamp ScoreMultiplier to 1 and 3

# Decay: one quiet window passes, the next one takes 0.1 off the multiplier.
when every 10 seconds
  if my ScoredRecently is true
    set my ScoredRecently to false
  otherwise
    if ScoreMultiplier is higher than 1
      add -0.1 to ScoreMultiplier
      set ScoreMultiplier to clamp ScoreMultiplier to 1 and 3

when Car is destroyed
  send event "score" with source "car"

when event "score_reset" arrives
  set Score to 0
  set ScoreMultiplier to 1
  set my ScoredRecently to false
```

- **Notes:**
  - `Score` has one write path: this sheet. `GTA_Missions` sends `send event "score" with source "mission" and amount my DonePoints`, `GTA_Districts` sends `send event "score_reset"`, and the demo P key sends a `bonus` award. No other sheet writes the number.
  - A sheet can send a table read as its amount, but keeping it in a local (`my DonePoints`) is clearer and keeps the send line short.
  - `add 100 * my Multiplier to my Score` is rejected by the parser ("`add` takes one plain value — do the math in a `set` line instead"). Use `set Score to Score + 100 * ScoreMultiplier` (up to 3 operators).
  - `clamp(my Multiplier + 0.1, 1, 3)` is valid, and so is `set ScoreMultiplier to clamp ScoreMultiplier + 0.1 to 1 and 3`; the two-line `add 0.1 to ScoreMultiplier` then `clamp ScoreMultiplier to 1 and 3` shown above still works.
  - `when me destroys car` is not a trigger; `when me completes mission` is not a trigger (use objectives and events). Points from a kill arrive as an award, not from a score manager.
  - `every 5 seconds` at body/top level is a load error; write `when every 5 seconds`.
  - Decay needs a quiet window, not a vehicle test: `my ScoredRecently` skips the first window after an award, so a steady scorer never loses the multiplier.
  - `GTA_Districts` reads `Score` for the gate and `when Score changes`, but never writes it. A district change and a restart both send `score_reset`.

### 7. Vehicle System
- **Goal:** 50+ vehicles, enter/exit, carjack, damage, garages.
- **TK equivalent:** `CVehicle`, `CGarage`, `CWeapon` bullet types.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Vehicles.events`. The engine words exist: `enter <thing>` / `exit vehicle`, `when me enters/exits [vehicle|<thing>]`, `when my vehicle is destroyed`, `when driver is <actor>`, `me is in vehicle`, `me is driving`, `drive` / `steer` / `coast`, `my vehicle speed`, `my vehicle health` / `my vehicle max health`, and `respray me`. The sheet only carries the data and the key lines.
- **Classes:** one row per class in five tables: `VehicleTopSpeed`, `VehicleAccel`, `VehicleDrag`, `VehicleTurnSpeed`, `VehicleTurnAccel`. The scene sets `my Class`; with no class the actor is a `sedan`.
- **Out of the sheet:** fuel drain needs a per-tick "someone is driving" state that no trigger gives, seats and carjacking are §7 Part D, and the 50+ vehicle types are scene actors with a class row.

**Words now in:** `set my control "vehicle"` / `set my control "normal"` (also with `to`), plus `enter`/`exit`, `respray me`, the vehicle triggers and conditions, `my vehicle speed` / `my fuel` / `my vehicle health` / `my vehicle max health`.

**What exists to build on:** Misty 0.5.3 has `Rigidbody` (velocity/AddForce/AddTorque/AddExplosionForce/MovePosition/MoveRotation), `CharacterController`, colliders, `Physics` raycasts, `parent <thing> to <parent>` / `unparent <thing>`, `teleport me to <thing>`, `hide`/`show`, `damage`, `play sound`, `play particle`.

**Suggested extension (add to parser/Actions/Triggers/Conditions/WordRegistry/EventRuntime + a C# `VehicleController`):**
- Trigger: `when me enters vehicle` / `when me exits vehicle` (or `when me enters <thing>`).
- Condition: `me is in vehicle`.
- Actions: `enter <thing>` / `exit vehicle`, `respray me` (restore health/colour, optionally clear `WantedLevel`).
- Runtime: occupant/driver binding per vehicle, seat transform, exit point, vehicle health/wreck, garage trigger via `when me touches PaynSpray`.

**Sheet** (`GTA_Vehicles.events`, one copy on every vehicle actor):

```events
when game starts
  set VehicleTopSpeed key "sedan" to 12
  set VehicleAccel key "sedan" to 8
  set VehicleDrag key "sedan" to 6
  set VehicleTurnSpeed key "sedan" to 90
  set VehicleTurnAccel key "sedan" to 180
  set VehicleTopSpeed key "sports" to 18
  set VehicleAccel key "sports" to 12
  set VehicleDrag key "sports" to 8
  set VehicleTurnSpeed key "sports" to 120
  set VehicleTurnAccel key "sports" to 240

# One row per class. A parked clone template takes no keys.
when me appears
  if my Class is ""
    set my Class to "sedan"
  set my TopSpeed to VehicleTopSpeed[my Class]
  set my Accel to VehicleAccel[my Class]
  set my Drag to VehicleDrag[my Class]
  set my TurnSpeed to VehicleTurnSpeed[my Class]
  set my TurnAccel to VehicleTurnAccel[my Class]
  if my IsClone is true
    stop this event

# The driver holds the keys; the car reads them on its own sheet.
when driver is Player1 and W is held
  drive forward speed my TopSpeed accel my Accel drag my Drag

when driver is Player1 and S is held
  drive back speed my TopSpeed accel my Accel drag my Drag

when driver is Player1 and A is held
  steer left speed my TurnSpeed accel my TurnAccel

when driver is Player1 and D is held
  steer right speed my TurnSpeed accel my TurnAccel

# Wreck: the health path runs `destroy`, and the car pays the points.
when me is destroyed
  play particle "explosion"
  play sound "explosion"
  send event "score" with source "car"
```

- **Notes:**
  - `when driver is <actor>` names one actor, and the trigger polls on the vehicle's own sheet. A second player needs a second line with that player's actor name.
  - The walk lines on the player's sheet must be gated with `me is not in vehicle`, or the player body moves inside the car and fights the drive lines.
  - `when Left Mouse is pressed` is not a key: `Left Mouse` is absent from `KeyNames` (`MistyWorld.cs:712`), so it parses as a UI button trigger on an actor named "Left Mouse" and never fires. Use `when Mouse 0 is pressed`.
  - `when me is near Car "FuroreGT"` is a load error (quoted token in a trigger), and `Car`/`FuroreGT` are not type/name pairs; give the actor a single-token name (`FuroreGT`) and use `when me is near FuroreGT by 2`.
  - `when me enters Garage "PayntSpray"` is invalid; a garage is a scene actor (`PaynSpray`) and the sheet uses `when me touches PaynSpray` / `when me is near PaynSpray by 2` (see the garage sheet below).

**Garage sheet (Pay 'n' Spray pattern, §7 Part C):** a garage is a scene actor named `PaynSpray` with a trigger volume. No garage runtime type is needed: the sheet uses `touches`, `me is driving`, `my vehicle health` and `respray me`.

```events
# Pay 'n' Spray: repair, respray and clear WantedLevel when a driven vehicle touches it
when me touches PaynSpray and me is driving and my vehicle health is lower than my vehicle max health
  respray me
  set Money to Money - 100

when me stops touching PaynSpray
  set my LeftGarage to true
```

- `respray me` restores the actor's and the driven vehicle's health to max, clears the wreck, stops the vehicle, resets its renderer colour and sets the global `WantedLevel` to 0 when that global exists.
- Price, payment and cooldown stay in the sheet: gate on `Money` and use `when me stops touching PaynSpray` to re-arm a charge.

### 8. Side Missions & Collectibles
- **Goal:** Kill Frenzies, 50 tokens/district, 8 Wang Cars.
- **TK equivalent:** `CKillFrenzy`, `CTokens`, `CWangCars`.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_SideJobs.events` (frenzy clock, kill count, token count) and `GameFiles/GTA_Token.events` (one copy on each token pickup). Wang Cars stays **EXTEND**: it needs the §2 garage delivery path.
- **Frenzy:** one row per frenzy weapon in three tables: `FrenzySeconds`, `FrenzyTarget`, `FrenzyReward`. A frenzy starts from `send event "frenzy start" with weapon "pistol"`; kills arrive as `send event "kill"`.
- **EventManager equivalent** (`GTA_SideJobs.events`):

```events
when game starts
  set FrenzySeconds key "pistol" to 60
  set FrenzyTarget key "pistol" to 20
  set FrenzyReward key "pistol" to 2000
  set FrenzySeconds key "flame" to 30
  set FrenzyTarget key "flame" to 10
  set FrenzyReward key "flame" to 1500
  set TokenCount to 0
  set TokenTarget to 50
  set my FrenzyLeft to 0
  set my FrenzyCount to 0
  set my FrenzyWeapon to ""

when event "frenzy start" arrives
  set my FrenzyWeapon to my event_weapon
  set my FrenzyLeft to FrenzySeconds[my FrenzyWeapon]
  set my FrenzyCount to 0
  print "GTA: kill frenzy, " + my FrenzyLeft + " seconds"

when every 1 seconds
  if my FrenzyLeft is higher than 0
    add -1 to my FrenzyLeft
    if my FrenzyLeft is lower than 1
      set my FrenzyLeft to 0
      set my FrenzyCount to 0
      print "GTA: kill frenzy over"

when event "kill" arrives
  if my FrenzyLeft is higher than 0
    add 1 to my FrenzyCount
    play sound "frenzy"
    set my Target to FrenzyTarget[my FrenzyWeapon] - 1
    if my FrenzyCount is higher than my Target
      set my Reward to FrenzyReward[my FrenzyWeapon]
      send event "score" with source "bonus" and amount my Reward
      set my FrenzyLeft to 0
      set my FrenzyCount to 0
```

- **Tokens** (`GTA_Token.events`, one copy on each token actor):

```events
when other touches me
  send event "token"
  play sound "token"
  destroy me
```

  `GTA_SideJobs` counts them: `when event "token" arrives` -> `add 1 to TokenCount`; at `set TokenTarget to 50` it pays one `bonus` award.

- **Notes:**
  - `every 1 second` is a load error on two counts (missing `when`, singular `second`); use `when every 1 seconds`.
  - The frenzy clock is a value, not `when my FrenzyTimer becomes 0`: the tick that reaches 0 also resets the count, so a late kill cannot land after the end.
  - `when me kills pedestrian and my FrenzyTimer > 0` is invalid (unknown trigger, no `>` in conditions). Kills come as typed events, and the `if` tests the clock.
  - `if my FrenzyCount >= 20` is invalid; use `if my FrenzyCount is higher than 19`, or `set my Target to ... - 1` and compare, as the sheet does.
  - A gang death sends the event from `GTA_City.events`: `when my Health becomes 0` + `if my MaxHealth is higher than 0` + `if my Role is "gang"` -> `send event "kill"`. `when me dies` is not a trigger.
  - A table read cannot be a `send event` amount (`Unknown`); copy it into a local (`my Reward`) first.
  - `when me touches Token "GTA2"` is a load error (quoted token). The token carries its own sheet, so one sheet serves every pickup.
  - `when my TokenCount becomes 50` fails on a global; the sheet tests `if TokenCount is TokenTarget` inside the token event.
  - Wang Cars needs the §7 vehicle words plus a per-car delivery counter; the natural home is the §2 garage block.

### 9. Radio / Audio Channels
- **Goal:** Multiple stations, dynamic in-vehicle playback.
- **TK equivalent:** `CSoundPlayer`, `CSoundEffect`.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Radio.events`, on its own empty host actor. Station playback needs one music-bank actor per station; the sheet cannot create them.
- **Stations:** one row per station in `StationName`, plus a volume and a music line in each switch branch, because both words take a literal.
- **Wiring:** `GTA_Vehicles.events` sends `radio on` from `when driver is Player1`, and the player's sheet sends `radio off` from `when me exits vehicle`. `Left Shift` sends `radio next`.
- **EventManager equivalent** (`GTA_Radio.events`):

```events
when game starts
  set RadioCount to 3
  set StationName key "1" to "K-JAH"
  set StationName key "2" to "WCTR"
  set StationName key "3" to "V-Rock"
  set RadioIndex to 1
  set RadioStation to StationName[1]
  set RadioOn to false

when event "radio on" arrives
  set RadioOn to true
  if RadioStation is "K-JAH"
    set music volume to 0.7
    loop music "K-JAH"
  otherwise
    if RadioStation is "WCTR"
      set music volume to 0.7
      loop music "WCTR"
    otherwise
      set music volume to 0.8
      loop music "V-Rock"

when event "radio off" arrives
  set RadioOn to false
  stop music

when event "radio next" arrives
  if RadioOn is true
    set RadioIndex to RadioIndex + 1
    if RadioIndex is higher than RadioCount
      set RadioIndex to 1
    set RadioStation to StationName[RadioIndex]
    if RadioStation is "K-JAH"
      set music volume to 0.7
      loop music "K-JAH"
    otherwise
      if RadioStation is "WCTR"
        set music volume to 0.7
        loop music "WCTR"
      otherwise
        set music volume to 0.8
        loop music "V-Rock"
```

- **Notes:**
  - `play radio`, `loop radio`, `stop radio` are not words. Use `play music "<bank>"`, `loop music "<bank>"`, `stop music`, `fade music to <0-1> in <s>`, `duck music by <n> for <s>`, plus `set music volume to <n>`.
  - `loop music` and `set music volume to` take a quoted string or a plain number only, so a station table cannot feed them: `set music volume to StationVolume[1]` and `set music volume to my Volume` are both load errors. Each station keeps its own branch with its own literal.
  - Tracks are pre-authored looping `AudioSource` actors named `K-JAH`, `WCTR`, `V-Rock`; a clip file of that name is loaded into the actor at run time when one exists, otherwise its authored clip plays. `play music random from "a, b"` picks from a quoted list if a shuffle station is wanted.
  - Top-level `set my RadioStation "K-JAH"` lines are a load error (no `when`, missing `to`); wrap in `when game starts` and write `set ... to ...`.
  - The radio is not on the player's own sheet, because one actor runs one sheet and the player already runs `GTA_Wanted`. The vehicle edge and the exit edge send events instead, so the music bus still has one owner.
  - `when Left Shift is pressed` is a valid key name (`KeyNames` maps `left shift`).

### 10. Save System
- **Goal:** "Jesus Saves" church, pay points to save, load on death.
- **TK equivalent:** `CSaveGame`, `CGameState` persistence.
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Save.events`, on its own empty host actor. The EventManager has full saves, slots, autosave and load events; the church and the price are sheet logic.
- **EventManager equivalent** (`GTA_Save.events`):

```events
when game starts
  set SavePrice to 1000
  set my AtChurch to false

# `when me is near <thing>` is not a trigger, so the church is polled.
when every 0.5 seconds
  if Player1 is near Church_JesusSaves by 2
    if my AtChurch is false
      set my AtChurch to true
      if Money is higher than 999
        set Money to Money - SavePrice
        save game to "slot1"
        play sound "save"
        print "GTA: game saved"
      otherwise
        print "GTA: the church wants 1000"
  otherwise
    set my AtChurch to false

# A new district is a checkpoint.
when message "district unlocked" arrives
  autosave

when player 1 dies
  if save slot exists "slot1"
    load game from "slot1"
```

- **Notes:**
  - `save my GameState` / `load my GameState` are not words. Use `save game to "slot1"`, `save game` (default slot), `autosave`, `load game from "slot1"`, `load game`, `delete save "slot1"`, `save slot exists "slot1"` (value), `when game saves`, `when game loads`.
  - `save game` writes every global, the loaded scene name (`EventManager.SceneName`) plus additive overlays, every sheet's transform/variables/bag/equipment/state, spawned clones, and rolled items. `load game` asynchronously reloads the saved scene and applies state a tick or two later; a missing/damaged save leaves the current game running.
  - `save checkpoint` writes only the actor's `CheckpointX/Y/Z/Yaw` locals; `respawn at <thing>` is a warp to a named actor (`respawn me at last SavePosition` is invalid — there is no `SavePosition` and `respawn` takes only `at <thing>`). `load game` already restores saved positions; for a no-reload respawn use `respawn at <actor>` or `teleport me to <actor>`.
  - `when me dies` is not a trigger; use `when player 1 dies` (`when all players dead` for every joined slot) or `when my Health becomes 0`.
  - `if my SaveExists` is not a variable; use `if save slot exists "slot1"`.
  - `display text "..."` is not a word; use `show text "..."` (requires an actor named `GameText` or a Text on the sheet's actor) or `set text of <label> to "..."`.
  - `when me is near Church "JesusSaves"` is a load error (quoted token); use `Church_JesusSaves` (or `when me touches Church_JesusSaves by 2`).
  - `and me has enough Money 1000` is not a condition; use `and Money is higher than 999`. `max` in `clamp(..., 0, max)` is not a keyword; use a number or a declared variable (`my MaxMoney`).
  - `when game starts` runs once per session; `when scene starts` runs on every scene load (including after `load game`). Use `when game starts` for run initialization like `set WantedLevel to 0`; use `when scene starts` for per-scene setup.
  - One write path: this sheet is the only place that saves. `GTA_Districts` already sends `district unlocked`, so the checkpoint costs no extra line there.
  - The demo stages `Church_JesusSaves` at `(-6, 1.5, 3)` with a Mesh Collider. Walk to it with at least 1000 `Money` to save.

---

## Medium Priority — Systems Enhancement

### 11. Physics Movement Opt-in
- **Status:** **REMOVED / DEPRECATED** — do not enable `UsePhysicsMovement`; the field exists in `EventSheet.cs:6` but nothing reads it.
- Misty EventManager movement already uses `CharacterController` automatically when the actor has one (and `Rigidbody`/transform paths where applicable), including stepping, falls, jumps and collisions. There is no `[UsePhysicsMovement]` directive syntax in `.events` (that line is a load error).
- Misty 0.5.3 exposes `CharacterController` (`Move`, `SimpleMove`, `isGrounded`, `velocity`, `slopeLimit`, `stepOffset`, ...) and `Rigidbody` (`velocity`, `AddForce`, `AddTorque`, `AddExplosionForce`, `MovePosition`, `MoveRotation`, ...). If physics-velocity movement is needed for vehicles/gang AI, implement it in the new vehicle/controller C# scripts (§7), not via this flag.

### 12. Sound System Integration
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Audio.events`, on its own empty host actor. The engine words are ready; the sheet holds the tables, the cue routing and the mute switch.
- **Cues:** one row per cue in `CueCategory` (`gunshot`, `explosion`, `horn` -> `sfx`; `siren` -> `voice`), plus a `CategoryMute` row per category. Another sheet asks with `send event "cue" with cue "gunshot"`, and a silent category drops the cue before a clip is chosen.
- **Owner split:** this sheet owns the sound bus; `GTA_Radio.events` owns the music bus. This sheet only ducks music for a moment, so two sheets never write one level.
- **EventManager equivalent** (`GTA_Audio.events`):

```events
when game starts
  set CueCategory key "gunshot" to "sfx"
  set CueCategory key "explosion" to "sfx"
  set CueCategory key "horn" to "sfx"
  set CueCategory key "siren" to "voice"
  set CategoryMute key "sfx" to false
  set CategoryMute key "voice" to false
  set GrassStep to "foot_grass"
  set StoneStep to "foot_stone"
  set MetalStep to "foot_metal"
  set sound volume to 0.9

# A silent category drops the cue before the clip is chosen.
when event "cue" arrives
  set my Cat to CueCategory[my event_cue]
  if CategoryMute[my Cat] is true
    stop this event
  if my event_cue is "gunshot"
    play sound "gunshot" at Player1
  otherwise
    if my event_cue is "explosion"
      play sound "explosion" at Player1
    otherwise
      if my event_cue is "horn"
        play sound "horn" at Player1
      otherwise
        play sound "siren" at Player1

when event "step" arrives
  if my event_material is "grass"
    play step sound "grass"
  otherwise
    if my event_material is "stone"
      play step sound "stone"
    otherwise
      play step sound "metal"

when event "announcement" arrives
  duck music by 0.6 for 4

# One category at a time; this is the only writer of `CategoryMute`.
when event "audio mute" arrives
  if my event_category is ""
    stop this event
  if CategoryMute[my event_category] is true
    set CategoryMute[my event_category] to false
  otherwise
    set CategoryMute[my event_category] to true
```

- **Mapping:**
  - Sound effects: a scene actor with an `AudioSource` named after the sound (`play sound "locked"`, `play sound "shot" at Enemy`). Asset paths resolve loosely (`"sounds/hurt.wav"` -> bank actor `hurt`; folder/extension stripped, suffixes tried via `AssetNames`/`FindNamedActor`). No `at` = 2D; `at <actor>` = positional one-shot.
  - Sound bus: any `play sound` can be heard with `when me hears "<name>" by <distance>` (metres, e.g. `when me hears "gunshot" by 12`).
  - Music: `play music "<bank>"`, `loop music "<bank>"`, `play music random from "a, b"`, `stop music`, `fade music to <0-1> in <s>`, `duck music by <n> for <s>`, `when music ends`, `when "<name>" is done`.
  - Volumes: `set master volume to <n>`, `set music volume to <n>`, `set sound volume to <n>`; the runtime writes volumes onto each source it plays.
  - Weapon shots: `WeaponData.events` rows (`<Weapon>Sound`) and `play sound` use the same bank-actor rule. Footsteps: `play step sound "<material>"` reads `my <Material>Step` / `<Material>Step` / `GrassStepSound` / `StepSoundGrass` / `Step` fallbacks.
  - **Limits:** run-time clips are available (task 78: `play sound`, `play step sound` and weapon sounds load clip files with `PlayClipAtPoint`/`PlayOneShot`; a missing file falls back to a bank actor), but music and voice still need a scene `AudioSource` actor as the player, there are no audio mixer assets/buses, and `play sound ... at` takes a single actor name.
- **Notes:**
  - `play sound`, `play step sound`, `set music volume to` and `set sound volume to` take a literal only. The table picks the category; a branch names the clip and the number. `play sound my event_cue` and `set sound volume to CategoryVolume[my Cat]` are load errors.
  - A step clip comes from the material's own variable (`set GrassStep to ...`), so each material is one `set` line plus one branch. A table cannot build a variable name.
  - `loop sound` and `stop sound` are not words. A looping city ambience or a siren must be a looping `AudioSource` actor started through the music bus (`loop music`) or left running in the scene.
  - `duck music by <n> for <s>` is a short dip that restores itself, so it does not fight `GTA_Radio`'s station level.
  - `CategoryMute` has one writer: the `audio mute` event, which flips one row. A table with no writer is dead: the first draft seeded `CategoryMute` but nothing ever set a row, so the guard in `when event "cue" arrives` could never fire.
  - The demo wires Space to `send event "cue" with cue "gunshot"` and the M key to `send event "audio mute" with category "sfx"`. Cue clips still need the `gunshot`, `explosion`, `horn` and `siren` clip files or bank actors, or the sheet is silent.

### 13. Weapon/Ammo System
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Weapons.events`. The engine words were already there; the sheet carries the GTA 2 roster, the ammo, the fire gate and the reload.
- **Guns:** one row per gun in three tables: `WeaponAmmo`, `WeaponDamage` and `WeaponFireRate` (`pistol` 12 / 5 / 0.4, `shotgun` 6 / 15 / 0.9). The scene sets `my Gun`; with no gun the actor carries a pistol.
- **EventManager equivalent** (`GTA_Weapons.events`):

```events
when game starts
  set WeaponAmmo key "pistol" to 12
  set WeaponDamage key "pistol" to 5
  set WeaponFireRate key "pistol" to 0.4
  set WeaponAmmo key "shotgun" to 6
  set WeaponDamage key "shotgun" to 15
  set WeaponFireRate key "shotgun" to 0.9

when me appears
  if my Gun is ""
    set my Gun to "pistol"
  set my Mag to WeaponAmmo[my Gun]
  set my ShotDamage to WeaponDamage[my Gun]
  set my FireWindow to WeaponFireRate[my Gun]
  if my Gun is "shotgun"
    set weapon to "Shotgun"
    set ammo Shotgun to my Mag
  otherwise
    set my Gun to "pistol"
    set weapon to "Pistol"
    set ammo Pistol to my Mag

# One shot per window: the `"fire"` timer is the fire rate.
when every 0.5 seconds
  if me is near Player1 by 10
    if ammo Pistol is higher than 0
      if my "fire" is ready
        damage Player1 by my ShotDamage
        add -1 to ammo Pistol
        put "fire" on cooldown for my FireWindow seconds
        send event "cue" with cue "gunshot"
    otherwise
      play sound "reload"
      reload

when reload completes
  if my Gun is "shotgun"
    set ammo Shotgun to my Mag
  otherwise
    set ammo Pistol to my Mag
```

- **Notes:**
  - `set weapon to "Pistol"` and `set ammo Pistol to <n>` need a literal weapon name, so each gun keeps a branch; every number still comes from a table row. A table with only literals beside it is dead weight, so the row values feed `my Mag`, `my ShotDamage` and `my FireWindow`.
  - `put "fire" on cooldown for my FireWindow seconds` and `my "fire" is ready` are the fire rate. No `when every <s>` poll is needed for a cooldown.
  - The demo shooter fires a direct `damage` line instead of `spawn Bullet`, so the demo needs no bullet template and no bullet sheet. A real gun swaps that line for `spawn Bullet at me offset 0.6`.
  - The fire leg reads `ammo Pistol` only, because the demo shooter carries a pistol. A shotgun shooter needs its own `ammo Shotgun` leg.
  - Demo: `Gunner1` at `(-8, 0.75, -8)` runs this sheet. Walk within 10 m and it fires every 0.4 s; the player now starts with `my MaxHealth` 100 and `my Health` 100 in the demo scaffolding, or `damage` would do nothing.
- **Data-driven weapon types:**
  - `GameFiles/WeaponData.events` writes globals per weapon: `FlamerBullet`, `FlamerDamage`, `FlamerFireRate`, `FlamerSpread`, `FlamerMultiplier`, `FlamerReload`, `FlamerSound`, `FlamerSmoke`, `FlamerAmmoPerShot`, `FlamerAmmo`, `FlamerSpeed`, `FlamerKnockback`, `FlamerLife`, `FlamerBlast`, `FlamerBounce`, `FlamerExplosive`, `FlamerPierce`. Add Pistol/Shotgun/other rows the same way.
  - Bullet sheets (`Bullet.events`, `Tanks_Bullet.events`, `Tanks_EnemyBullet.events`) read `my BulletSpeed`, `my damage`, `my shooter`, etc.
- **Words:**
  - `set weapon to "Pistol"`, `set ammo Pistol to 12`, `add -1 to ammo my Weapon`, `weapon is Pistol`, `ammo my Weapon is 0`, `reload`, `when reload completes`, `reloading`, `set ammo <name> to <n>`.
  - Shot: `spawn Bullet at me offset 0.6` + `add -1 to ammo my Weapon`; bullets credit kills (a bullet's `my shooter` names the owner, so `when player 1 kills player 2` works).
  - Damage: `damage <target> by <n> [type]` and `damage area around <spot> by <n> <type> for radius <r>`; types are `fire`, `cold`, `poison`, ... with `<Type>Resist` percentages, plus `my Armor`/`my Shield`/`my Health`; `explode radius <r>` and `bounce`.
- **Reference:** `GameFiles/WeaponTest.events`, `WeaponData.events`, `Bullet.events`, `Tanks_*`.
- **GTA2 additions needed:** fire-rate timers via `put "fire" on cooldown for <s> seconds` / `my "fire" is ready` or a `my FireCooldown` counter (see the cooldown/timer words); weapon pickups via `when me touches <pickup>` + `set weapon to ...`/`add ... to ammo ...`/`destroy`.

### 14. Animation Control
- **Status:** **READY** — already implemented.
- **Words:**
  - `play anim "<name>" [on <actor>] [length <s>] [hits "<marker>" at <n>%]`; `loop anim ...` is an alias of `play anim` in this port (looping follows the Animator state's Loop Time or the legacy clip's setup); `stop anim [on <actor>]`; `stop anim upper body`; `play/loop anim "<name>" upper body`; `set anim speed to <n>`; `set root motion on/off`.
  - Triggers: `when anim "<name>" starts`, `when anim "<name>" ends`, `when anim "<name>" reaches <n>%`, `when anim "<name>" hits "<marker>"`.
  - Parameters: `set anim float|bool|integer|trigger "<name>" ...` and conditions (`<actor> anim "<name>" is <value>`, `me anim "<name>" is ...`), with `Animator` parameter kind checks.
- **Details:**
  - `<name>` matches an Animator controller state when the actor has an `Animator`, else a legacy `Animation` clip (file name without `.anim`) on its `Animation` component. An Animator state reports its own length; a legacy clip needs `length <s>` for `reaches`/`hits` percentages and as the `ends` fallback.
  - Misty 0.5.3 has no Animator clip-event list and no sheet bridge for legacy clip events; use authored markers: `play anim "Attack" length 1 hits "impact" at 60%` then `when anim "Attack" hits "impact"`.
  - The GTA2 examples `loop anim "Walk"`, `loop anim "Run"`, `play anim "Attack"`, `when anim "Name" ends` are already valid — keep them.

### 15. Invulnerability / Hurt State
- **Status:** **SHEET (built 2026-12-24)** — `GameFiles/GTA_Hurt.events`. Health, damage, resistances and the 0-health edge are built in; the sheet adds lives, the hurt sound and a safe window.
- **Built-in health/damage:** `damage <target> by <n> [<type>]`, `damage area around <spot> by <n> <type> for radius <r>`, `my Health`, `my MaxHealth`, `my Armor`, `my Shield`, `<Type>Resist` / `my AllResist`, `when my Health becomes 0`, `when my Health is lower than <n>`, `add -<n> to Health` (never below 0), `add -my DamageTaken to Health` (spends a `"damage <amount>"` message capture), `explode`.
- **Lives and health:** one row per role in three tables: `RoleLives`, `RoleRespawnSeconds` and `RoleHealth`. The scene sets `my HurtRole`; with no role the actor is a civilian with one life and 40 health.
- **EventManager equivalent** (`GTA_Hurt.events`):

```events
when game starts
  set RoleLives key "civilian" to 1
  set RoleLives key "gang" to 2
  set RoleLives key "player" to 3
  set RoleRespawnSeconds key "civilian" to 1
  set RoleRespawnSeconds key "gang" to 5
  set RoleRespawnSeconds key "player" to 3
  set RoleHealth key "civilian" to 40
  set RoleHealth key "gang" to 100
  set RoleHealth key "player" to 100

when me appears
  if my HurtRole is ""
    set my HurtRole to "civilian"
  set my Lives to RoleLives[my HurtRole]
  set my DownTime to RoleRespawnSeconds[my HurtRole]
  if my MaxHealth is lower than 1
    set my MaxHealth to RoleHealth[my HurtRole]
    set my Health to RoleHealth[my HurtRole]
  set my Invulnerable to false

# One hit: a hurt sound and a short safe window, so a burst cannot chain-kill.
when message "damage <amount>" arrives
  unless my Invulnerable is true
    play sound "hurt"
    set my Invulnerable to true
    wait 0.5 seconds
    set my Invulnerable to false

when my Health becomes 0
  if my MaxHealth is higher than 0
    if my Lives is higher than 1
      add -1 to my Lives
      set my Health to my MaxHealth
      set my Invulnerable to true
      play anim "Down" length 1
      hide me
      wait my DownTime seconds
      show me
      set my Invulnerable to false
    otherwise
      set my Lives to 0
      play sound "die"
      set my Invulnerable to false
```

- **Notes:**
  - `damage` already takes the health off and sends `"damage <amount>"`, so the sheet must not subtract a second time. The doc's old `add -my DamageTaken to Health` line doubled every hit that came through `damage`; it is gone.
  - `my Invulnerable` is an ordinary variable; the runtime has no built-in invulnerability flag. It is only a guard for the message leg and the respawn wait.
  - `hide me` / `show me` work (they call `SetActive`). A hidden actor's sheet runs **no triggers** while inactive (queued pushes wait), but its pending `wait` blocks still resume, so the block above can `show me`. Active-only lookups (`GameObject.Find`) cannot find it while hidden.
  - `wait` takes a value, so `wait my DownTime seconds` works and keeps the number in the table. `wait 1 second` must be `wait 1 seconds`.
  - `play sound "hurt.wav"` resolves to a bank actor named `hurt` if one exists (folder and extension stripped); stage the `hurt` and `die` audio actors, or the sound is silent.
  - `my MaxHealth` at 0 marks an actor with no stats: it is left out, the same guard `GTA_City` uses for gang deaths. A `.scene` file has no stat component, so every actor that must take damage needs a `RoleHealth` row and the seed block above; a scene alone cannot give an actor health.
  - Demo: `Y` hits `GangMember_Zaibatsu1` for 40, so a real gang death sends `kill` to `GTA_SideJobs`. The `H` key stays as a manual kill for a scene with no health.
  - Every actor runs one sheet, so an actor that also has a role sheet (`GTA_City`) cannot take this one. Use this sheet on the actors that need lives, or copy the two table legs into the role sheet.
  - Demo: `Thug1` at `(-3, 0.75, 4)` and `Thug2` at `(-4, 0.75, -5)` run this sheet; the `T` key hits `Thug1` for 20, so two hits take its first life.

### 16. Line-of-Sight Detection
- **Status:** **DONE (code and headless checks, 2026-12-19; not watched in Play)** — distance + raycast sight/hearing plus an optional horizontal FOV cone on `sees`.
- **Words:**
  - `when me sees <thing> by <dist>` / `when me stops seeing <thing> [by <dist>]` — `<thing>` is an actor name (e.g. `Player`); `<dist>` is metres, `by my SightDistance` or `by <global>` (read live every poll); walls block via raycast.
  - **Sight cone:** `set my SightFOV to <degrees>` on the watching actor (default 360 = full circle; `180` sees only in front, 90 is narrow). The cone is horizontal around the actor's forward vector. It applies to the `when me sees` / `when me stops seeing` triggers and to the `me sees <thing>` condition. A sheet that never writes `my SightFOV` keeps the old full-circle behaviour.
  - `when me is near <thing> by <dist>` — distance only; `when me hears "<sound>" by <dist>` — sound bus.
  - Stealth guards: tick `EventSheet.StealthAware`; they read `my mode` / `my Zone`, raise zone levels and narrow `my SightDistance` in shadow zones.
  - `me is visible to enemy`, `me is hidden`, optional fog of war (`FogOfWarManager` globals).
- **FOV cone:** tick `EventSheet.SecurityCamera` on a camera actor (forward = local +Z) and set its locals: `my CameraFOV` (degrees across the lens, default 70 — write `180` for wide), `my CameraRange` (m, default 9), `my CameraFillSeconds` (2.5), `my CameraDrainSeconds` (4), `my CameraTargetHeight` (0.9), `my CameraWalls` (1/0), `my CameraMeter` (default `CameraDetection`). The runtime writes the meter 0..100 and `CamerasLive`/`AlarmRaised`; see `SecurityConeTest.events` and `SecurityAlarm.events`.
- **180° NPC FOV:** done via `my SightFOV` (`SightCone.cs`, rule `SightCone.InFieldOfView`; read in `EventRuntime.WithinSightFieldOfView`). `MistyWorld.CanSee` stays the raycast only; `sees` is unchanged for sheets that do not write the variable. The security-camera cone (`my CameraFOV`, 3D, meter) stays separate.
- [x] **Done (2026-12-19, code + headless checks; not watched in Play):**
  - [x] `sees` / `stops seeing` trigger and `me sees` condition: distance + raycast.
  - [x] `my SightFOV` cone (default 360; 180 = front half) applied to both.
  - [x] `by my X` / `by X` live reach on `sees`, `stops seeing`, `hears`, `is near`.
  - [x] `me is near`, `hears`, stealth `my SightDistance`, `me is visible to enemy`, `me is hidden`, fog, security-camera `my CameraFOV` cone.
  - [x] EventHarness `ALL OK`; SheetSweep 146 sheets, 0 unreadable.
  - [ ] Watch a guard with `set my SightFOV to 180` in Play (cone blocks sight from behind).

### 17. Multiplayer
- **Status:** local 2-player **READY**; network multiplayer **BLOCKED** (Misty 0.5.3 API has no networking classes — no `NetworkBehaviour`, transport, socket or RPC API in `MistyEngine.cs`).
- **Local 2-player words:** `player 1 joins` / `player 2 joins`, `player 1 dies`, `player 1 kills player 2`; triggers `when player <n> joins`, `when player <n> dies`, `when player <n> score changes`, `when player <n> kills player <m>`, `when all players dead`; counters `Player<n> Score`, `Player<n> Lives`, `Player<n> Kills`; per-player input via `bind player <n> <action> to <key>`, `rebind player <n> <action>`, `when player <n> <action> is pressed`; targeting `send message ... to player <n>` / `to all players` / `to nearest player`, `spawn ... at player <n>`; `player <n> is near me by <dist>`. Reference `GameFiles/MultiplayerTest.events`, `TwoPlayerTest.events`, `PlayerInputTest.events`.
- **Remove "implement with Flax networking."** Deathmatch/TDM/Tag/Race modes are game-sheet logic on top of local slots; true network play requires a new engine/transport layer outside this port (mark as future C# work, not an EventManager word).

---

## Low Priority — Polish

### 18. HUD/UI
- **Status:** **SHEET** with scene-authored UI components; no `Canvas`/`RectTransform`/layout API and no runtime sprite setter in Misty 0.5.3.
- **Word set:** `set text of <label> to <value>`, `show text "<value>"` / `hide text` (label `GameText` or the sheet's own Text), `set progress of <bar> to <0-100 or 0-1>` (Image.fillAmount), `set image of <box> to "<sprite>"` / `set portrait of <box> to "<sprite>"` (shows the hidden child actor `Sprite_<name>` and hides the box's other `Sprite_*` children), `set color of <thing> to "r g b [a]"`, `set button <thing> enabled/disabled`, `set slider <thing> to <n>`, `toggle <thing>`, `tween <thing> ...`, `show/hide group <tag>`, `focus`/`unfocus`/`navigate`, widget conditions (`text of ... is`, `progress of ... is`, `slider ... is`, `<thing> is disabled/focused`, `text changes`), `when <thing> is clicked` etc.
- **Mapping:**
  - Respect meters per gang: one `Image` bar per gang, updated with `set progress of RespectZaibatsuBar to RespectZaibatsu` (keep values 0..100 or scale with `set` math). Watch `when RespectZaibatsu changes` to repaint or bind a label with `bind`.
  - Wanted stars: one box actor per star with hidden `Sprite_1`..`Sprite_6` children, or show/hide star actors from `WantedLevel` (`show group`/`hide group`, `toggle`).
  - District name / score with multiplier / radio station: `Text` labels updated with `set text of <label> to ...` (string concatenation is not a `set` expression; use `bind` labels/formats or precomposed text; `print "Score " + my Score` demonstrates `+` concatenation for debug output only).
  - Minimap: world-space panel only (`MinimapTest.scene`, `MinimapTest.events`); no Canvas creation, no RenderTexture/viewport-rect camera API in 0.5.3.
  - UI art: scene-authored sprites/children; no `Image.sprite` setter and no `Sprite`/texture loading at runtime.
  - Reference: `GameFiles/UITest.events`, `ButtonsTest.events`, `BagPanel.events`, `FocusTest.scene`.

### 19. Retro-Futuristic Aesthetic
- **Status:** **EXTEND** — visual style is scene authored; gameplay-affecting weather/day-night needs custom C#/sheets.
- **Available in Misty 0.5.3:** `Light` (color/intensity/range; words `set light color/intensity/range to ...`, `enable/disable/toggle light`), `Renderer` + `material.color`, `ParticleSystem` (scene-authored; `play particle "<name>"`, `stop particle`, `when particle "<name>" ends`, `particle "<name>" is playing`), `AudioSource`, camera/rig words.
- **Missing:** weather/rain system, atmospheric fog volume, day/night clock, runtime mesh/material/particle creation from sheets. Implement day/night with a timer (`when every 1 seconds`) driving light intensity/color or custom C#; author neon materials, rain particle templates and lights in the scene (no runtime asset creation). No Play-mode automation replaces actual scene content.

### 20. Live-Action Intro
- **Status:** **BLOCKED** — Misty 0.5.3 `MistyEngine.cs` has no video playback API (no `VideoPlayer`, VideoTexture, URL/streaming video). The 8-minute pre-rendered film cannot be played directly.
- **Workaround:** replace with an in-engine cutscene (camera moves via `camera`/`look at`/`tween`, `show text`, `set image of` sprite swaps, `play music`, `fade`), or add a video playback feature request for the engine. Mark as out of scope for the EventManager port.

---

## Architecture Mapping

| GTA 2 system | Misty EventManager status / what to add |
|---|---|
| Faction/Respect System | **SHEET (built)**: `GameFiles/GTA_Factions.events` — keyed tables (`Respect["Zaibatsu"]`, `RivalDowntown`, `UnlockAt`, `GangFights`) over shared globals + team relations (`my Team`, `is allied with`, `is hostile to`, `when team "<name>" scores`); no class. |
| Wanted Level | **SHEET**: global `WantedLevel` + `clamp` + `spawn <template> at <spot>`; exact `becomes` edges. |
| District Streaming | **READY/SHEET**: districts are scenes (`load scene`, `next level`, `restart scene`, `when level starts/completes`); score gates in sheets; no DistrictManager. |
| Mission Manager | **READY/SHEET**: objectives (`set/complete/fail objective`, completion/failure edges, `when all objectives are completed`, `ObjectiveList` HUD); gating flags/states; no Mission class needed. |
| Living City | **READY/SHEET**: existing `GuardTest`/`CivilianTest` patterns, `wander`, `still`, `goto random`, `face`, sheet states, `sees`/`hears`, `enemy type` + `EnemyTypes.events`; traffic/vehicles are **EXTEND**. |
| Scoring/Progression | **SHEET**: globals + `set` arithmetic + `clamp` + `changes`/`becomes`; no ScoreManager. |
| Vehicles | **EXTEND**: new runtime words (`enter`/`exit`, `when me enters/exits vehicle`, `me is in vehicle`, `respray me`) + C# `VehicleController` on `Rigidbody`/`CharacterController`; carjacking/garage logic. |
| Side Missions | **SHEET** for Kill Frenzy/tokens (timers, counters, `touches`, `destroy`, objectives/messages); Wang Cars **EXTEND** (vehicles). |
| Radio | **SHEET**: `play/loop/stop/fade/duck music` over pre-authored music-bank actors; station layer in sheets with `if/otherwise`; vehicle enter/exit hook is **EXTEND**. |
| Save System | **READY**: `save game`, `load game`, `autosave`, `delete save`, `save slot exists`, `save checkpoint`, `respawn`, `when game saves/loads`; church trigger + payment is sheet logic. |
| Physics Movement | **READY**: `CharacterController`/`Rigidbody` handled by movement; `UsePhysicsMovement` field is unused — remove the flag; add velocity control only inside new vehicle/AI C# if required. |
| Animation | **READY**: `play/loop/stop anim`, speed/root motion/parameters, `when anim starts/ends/reaches/hits`. |
| HUD/UI | **SHEET**: scene-authored `Text`/`Image`/`Button`/`Slider`/`Toggle`/`InputField`, `set text/progress/image/color of`, `tween`, `show/hide group`; no Canvas/RectTransform; minimap world-space only. |
| Networking | **BLOCKED**: local 2-player slots exist; no network API in Misty 0.5.3. |
| Video intro | **BLOCKED**: no video playback API; use in-engine cutscene. |
| Weather / day-night | **EXTEND**: custom C# / scene-authored lights and particle templates; no built-in weather or fog volume. |

## Porting Priority Order

| Phase | Focus | Status / Effort |
|---|---|---|
| **P0** | Rewrite all sheet examples to valid syntax; build Faction/Respect + Wanted + District + Mission sheets | Sheet work on existing words; no runtime changes. Short effort (1-2 days of sheet tests) |
| **P1** | Living City (civilian/gang patrols), Scoring/Progression, Kill Frenzy + Tokens | Reuse `GuardTest`/`CivilianTest`/`EnemyTypes`; the main work is scene content and messages (~1 week) |
| **P2** | Vehicle system + Radio + HUD | Vehicle system is the only real runtime extension (new words + C# `VehicleController`); radio/HUD are sheet-scene work (~2-3 weeks) |
| **P3** | Polish, local 2-player modes, optional extensions | Local 2P exists; 180° FOV/weather/day-night custom C#; networking/video blocked (as scoped) |

---

## EventManager Upgrade TODOs (Beyond GTA 2)

These are proposed EventManager language/runtime upgrades gathered while porting GTA 2. Items are ordered by usefulness for GTA 2 first, then by general value for other game types. Checkboxes are intentionally `- [ ]`; tick them as they land in `My project/Assets/EventManager/`.

### GTA2-motivated upgrades

- [x] **Vehicle system words + runtime** (GTA2 §7; highest priority) — **done 2026-12-22 (Parts A–E).** Builds on the item 7 occupancy binding. Part A: `respray me` / `respray <thing>` restores `Health` to `MaxHealth` on the actor and its bound vehicle (when both stats exist), clears the wreck, stops the vehicle, resets the remembered renderer colour (remembered when the runtime first sees the object, e.g. on `enter`) and sets global `WantedLevel` to 0 when it exists. Part B: a known vehicle (a sheet with a `VehicleState`, a driver's vehicle, or a vehicle someone is in) whose `Health` reaches 0 becomes a wreck on the tick poll: speed and turn go to 0, every occupant exits with the usual pushes, `enter` fails, the drive words do nothing, `respray` clears it, and `when my vehicle is destroyed` sees the vehicle as not alive; the wreck actor stays in the scene. New values `my vehicle health` and `my vehicle max health`. Part C: garages are sheet logic — a scene actor named e.g. `PaynSpray` with `when me touches PaynSpray` + `me is driving` + `respray me` (example and notes in §7). Part D: `enter` parents the occupant to the vehicle and sets a local seat offset (driver at the centre, passengers 0.8 m left then right then the back row, 0.9 m per row back); `exit` and a wreck unparent it and place it 1.2 m to the vehicle's right with the vehicle's rotation; this only moves scene objects with transforms. Part E: `SaveActor` / `SaveActorView` gain `Vehicle` (vehicle actor name) and `Driver` (bool); JSON writes `vehicle` and `driver` only for an occupant, so saves of actors on foot keep their bytes; a load clears the old occupancy and rebuilds it silently from the actor records (`RestoreOccupancy`), with the driver flag and seat taken from the save; a missing vehicle warns once and leaves the actor on foot. Implemented in `Actions.cs` (`Respray`), `VehicleMotion.cs` (`VehicleSeats`), `EventRuntime.Vehicle.cs` (`Respray`, `Wreck`, `IsWrecked`, `CheckWreck`, `VehicleStatOf`, `SeatOccupant`, `UnseatOccupant`), `EventRuntime.Execute.cs`, `EventRuntime.cs` (`my vehicle health` / `my vehicle max health`, removal hooks), `EventParser.cs`, `WordRegistry.cs`, `SaveFile.cs`, `SaveActors.cs`, `EventRuntime.Save.cs`. EventHarness `ALL OK`; SheetSweep clean; docs regenerated (582 words). Not checked in Play: renderer colour reset, seat placement and the save restore over a real scene (headless tests cover the pure offsets, `Wreck`, `Respray`, value reads and the save round trip). Part F: `set my control "vehicle"` makes the actor's drive words act on the vehicle it sits in (and `move`/`goto` do nothing, and `my current speed`/`my turn speed` read that vehicle); `"normal"` is the default and is restored by exit, a wreck, removal and a load. Part G: the optional `VehicleController` component (`MaxSpeed`, `Accel`, `Drag`, `TurnSpeed`, `TurnAccel`; 0 uses the line value, else the default) tunes a vehicle; `TickVehicle` moves a non-kinematic `Rigidbody` vehicle by velocity + `MoveRotation`, a `CharacterController` by `controller.Move`, and a plain actor by transform write; `respray`/wreck zero the physics velocity. Implemented in `VehicleController.cs`, `VehicleMotion.cs` (`VehiclePhysics`, `VehicleControlRule`), `EventRuntime.Vehicle.cs`, `EventRuntime.cs`, `EventRuntime.Execute.cs`, `EventRuntime.Statements.cs`, `EventRuntime.Save.cs`, `Parser/Ast.cs`, `Parser/EventParser.cs` and `Parser/WordRegistry.cs`. EventHarness `ALL OK`; SheetSweep clean; docs regenerated (583 words). Not checked in Play: the `Rigidbody`/`CharacterController` movement path on screen. All planned §7 work is in.
  - Actions: `enter <thing>` / `exit vehicle`, `respray me`.
  - Triggers: `when me enters vehicle` / `when me exits vehicle` (or `when me enters <thing>`), garage entry via existing `touches`/`near`.
  - Condition: `me is in vehicle`.
  - Runtime: driver/occupant binding, entry/exit slot, vehicle health/wreck, save persistence of the in-vehicle state; C# `VehicleController` on `Rigidbody`/`CharacterController` (both exist in Misty 0.5.3).
  - Also enables §8 Wang Cars and the vehicle hooks in §9 Radio.
- [x] **Sight FOV for `sees`** (GTA2 §16) — **done 2026-12-19.** `my SightFOV` on the watching actor (degrees, default 360 = full circle) narrows `sees` / `stops seeing` / `me sees` to a horizontal cone around its forward vector, in front of the raycast (`SightCone.InFieldOfView` + `EventRuntime.WithinSightFieldOfView`). No new word shape: `sees` with no `my SightFOV` behaves as before. Same change fixes `by my X` / `by X` on the distance triggers (`sees`, `stops seeing`, `hears`, `is near`), which used to fall back to the default reach. Not watched in Play; EventHarness `ALL OK`, SheetSweep clean.
- [ ] **Dynamic HUD text formatting** (GTA2 §18)
  - `set text of <label> to <value>` takes one value; composed HUD strings (`"Score 1250 x2.3"`, `"$1234"`, `"Wanted: 4"`) currently need split labels, `bind` templates with `{0}`, or debug `print` concatenation.
  - Add a value/action such as `format "<template>" with ...` (placeholders filled from values/globals) or `set text of <label> to "<template>" with ...`.
- [ ] **Optional GTA2 sugar words** (only if sheets prove the shape)
  - `faction` / `respect` helpers are no longer needed: keyed tables (`add 5 to Respect key "Zaibatsu"`) and team relations cover it — see §1 and `GameFiles/GTA_Factions.events`.
  - `play radio` / `next radio` / `stop radio` over the existing `play/loop/stop music` words (vehicle hook still required).
  - `mission` words over objectives (`start mission` / `complete mission` sugar; objectives already provide state and edges).

### Language upgrades useful for GTA2 and other game types

- [x] **Arrays / tables / dictionaries** (high general value; optional for GTA2) — **done 2026-12-20 (word-based keyed tables).** One name holds keys mapped to values, as a shared global (`Respect`) or per actor (`my Respect`). Write a key: `set Respect key "Zaibatsu" to 10` · `set my Inventory key "Sword" to 1`. Add to a numeric key: `add 5 to Respect key "Zaibatsu"` (a missing key starts at 0). Read a key as a value: `Respect key "Zaibatsu"` (also `my Respect key my Gang`, so the key can be a variable). Count keys: `count of Respect` (tables win over actor counts for that name). Pick a key at random: `random key of Respect`. Remove or empty: `remove key "Zaibatsu" from Respect`, `clear Respect`. Test a key: `if Respect has key "Zaibatsu"` / `does not have key`. Keys are numbers, quoted text or variables; values keep number / text / boolean kinds. A missing key reads 0 / `""` / false and warns once. Writing a key to a scalar name turns it into a table. A table name and a scalar name share one namespace. Save: `SaveVariable` gains `kind = "table"` with sorted `entries` (old saves keep their bytes); `SaveSnapshot` capture/restore/ShareGlobals, actor locals, `wipe game variables`, `save/load stats` and hot-reload carry all copy tables. Implemented in `Parser/EventVariables.cs` (table stores + methods), `Parser/Values.cs` (`TableKeyValue`, `RandomTableKeyValue`, `TableValues`), `Parser/ValueEvaluator.cs` (`TableReadResolver`), `Parser/Ast.cs` (`SetTableKeyNode`, `AddTableKeyNode`, `RemoveTableKeyNode`, `ClearTableNode`), `Parser/EventParser.cs` (`ReadValue`, `ParseSet`, `ParseAdd`, `ParseRemove`, `TryParseClearTable`), `Conditions.cs` (`TableHasKey` + `ReadValue`) and `Triggers.cs` (`ReadValue`), `EventRuntime.cs` (`EventContext` table helpers + `count of` table check), `EventRuntime.Statements.cs`, `SaveFile.cs`, `SaveSnapshot.cs`, `SaveActors.cs` and `EventRuntime.Save.cs`. No lexer change. EventHarness `ALL OK` (parse shapes, load errors, headless `RunBody` set/get/add/count/has-key/remove/clear/random key, missing-key warning once, local table store, save round trip, capture/restore/share/carry/stats/wipe, condition and value evaluation); SheetSweep clean; docs regenerated (537 words). Not watched in Play.
  - `repeat for each key in [my|global|other's] <table>` loops walk a keyed table's keys: keys are snapshotted sorted at loop entry, the key is text in `my repeat key` (saved and restored like `repeat index`), `other` is unchanged, and a missing or empty table gives zero passes. Implemented in `TriggerTypes.cs` (`RepeatKind.ForEachKey`, frame `Keys`/`HadKey`/`SavedKey`), `EventRuntime.Repeat.cs` (`ParseRepeat`, `RunRepeat`, `RepeatDone`, bindings), `Parser/EventParser.cs` (`ValidateRepeat`) and `Parser/WordRegistry.cs`. Bracket sugar works too: `Respect["Zaibatsu"]` reads a key, `set Respect["Zaibatsu"] to 10` and `add 5 to Respect["Zaibatsu"]` write it (also `my Respect[...]` / `other's Respect[...]`); a key in brackets is quoted text, a number, true/false or a variable (`Respect[my repeat key]`, `Respect[Gang]`). It works in set/add lines, expressions, conditions on either side (`if Respect["Zaibatsu"] is higher than 5`) and triggers; implemented in `Parser/Values.cs` (`TableValues.TryReadBracketKey`, `SplitBrackets`, `TryParseKeyRead`), `Parser/EventParser.cs` (`SplitValuePunctuation`, `ParseSet`, `ParseAdd`, `ReadValue`), `Conditions.cs` (`SplitConditionTokens`, left-side bracket read) and `Triggers.cs` (`ReadValue`); Bracket targets also work in `remove key Respect["Zaibatsu"]`, `deduct 5 from Respect["Zaibatsu"]` and `increase Respect["Zaibatsu"] by 5` (also `my` / `other's` / `global` owners and variable keys); deduct subtracts from the numeric key and clamps at 0, increase adds to it, remove drops the key (implemented in `Parser/Values.cs` `TryReadBracketTarget`, `Parser/EventParser.cs` `ParseRemove`/`ParseDeduct`/`ParseIncrease`, `Parser/Ast.cs` `DeductTableKeyNode`, `EventRuntime.cs` `DeductTableKey`, `EventRuntime.Statements.cs`); `clear` and the word-form `remove key`/`deduct`/`increase` stay as they are. No save change.
  - Existing other collections stay as they were: runtime **lists/grids** (`add row to list`, `row 1 of list`, `set row n of list`, `clear list`, `fill list/grid from my bag`) are UI/string-backed and tied to authored row/slot actors; static **data tables** are `*.events` globals plus `field "<field>" of "<row>" in "<table>"` lookups (`ItemData`, `EnemyTypes`, `WeaponData`, `Loot`, `RecipeData`, `VendorData`, `SkillTree`, `SpellData`, `AffixData`); actor collections use `repeat for each <thing>`, `nearest`/`random <thing>`, tags.
- [x] **`or` conditions and grouping** (high value across all genres) — **done 2026-12-20.** `and` and `or` combine conditions inside one condition, and parentheses group: `if WantedLevel is higher than 3 or AlarmRaised is true`, `if (A is 1 or B is 2) and C is 3`. `and` binds tighter than `or`, so `A or B and C` is `A or (B and C)`. `unless` negates the whole condition. Works in `if`/`elif`/`unless`, bare condition lines, `repeat while`, `expect`, dialogue gates and trigger extra conditions (`when me overlaps Enemy and A or B`, `and (A or B)`); a trigger's words after its first `and` are now one condition, not a list split at every `and`. Evaluation stops early. An unknown leaf inside a group still counts as unknown (runtime warns once; dialogue `@if` fails at load). Structural mistakes are load errors: missing or unmatched `)`, empty `()`, an empty side of `and`/`or`. An `and` between the arguments of a value-form `run "x" with a and b` inside a condition stays inside the run call (the call ends at `or`, at an `and` followed by a condition mark like `is`, or at the end); a condition-level `and` after the call still works. No lexer change: condition parsing splits `(` and `)` off adjacent words in a copy of the condition word list. Implemented in `Conditions.cs` (`ConditionKind.Group`, `Children`/`IsAny`, `ParseOr`/`ParseAnd`/`SplitConditionTokens`, `ValidateGrouping`, `ForEachLeaf`, `HasUnknown`, group short-circuit in `Evaluate`), `Triggers.cs` (`Classify`), `Parser/EventParser.cs` (`ValidateTrigger`, `ValidateRepeat`, `ParseBodyLine`, `expect`), `EventRuntime.Statements.cs` (`HasUnknown`), `Parser/DialogueFileParser.cs`, `Parser/AnimParamCheck.cs`, `Tools/SheetSweep/Program.cs` and `Parser/WordRegistry.cs` (one structural row, `or` in suggestables). No save format change. EventHarness `ALL OK` (parse shapes and precedence, headless evaluation truth tables, `if`/`unless`/`repeat while`/`expect`/bare lines, trigger extra groups, load errors); SheetSweep clean; docs regenerated (543 words). Not watched in Play.
- [x] **`elif` / `switch`** (medium; parser-only sugar) — **done 2026-12-20.** `elif <condition>` continues the `if`/`elif` chain (tested only while no branch has run; never reopens an enclosing false block). `switch <value>` with `case <label>` blocks and an optional `otherwise` is lowered by the parser to `if`/`elif`/`otherwise` (`ExpandSwitch` in `EventParser.cs`), so the runtime only gained the `elif` branch (`EventRuntime.Statements.cs`). Labels compare like `is`; empty stacked `case` labels share the next non-empty case's block; no fallthrough. No lexer change. EventHarness `ALL OK` (parse, load errors, lowered AST, headless `RunBody` checks for elif chains, nested false branch, text/numeric switch and grouped cases); SheetSweep clean; docs regenerated. Not watched in Play.
  - Examples: see [Design examples → `elif` / `switch`](#elif--switch) — the proposed syntax now parses.
- [x] **Parameterized messages / events** (medium) — **done 2026-12-20 (text slots and typed events).** Message patterns take typed slots: a plain `<name>` or `<name:number>` is a strict number slot (existing sheets unchanged), and `<name:text>` captures one word as text. `when message "killed <gang:text> <amount>" arrives` sets `my gang` to text `"Loonies"` and `my amount` to a number; `my DamageTaken` keeps the last number slot (left alone when the pattern has no number slot). An unknown type suffix (like `<gang:word>`) is a load error. Implemented in `MessagePattern.cs` (typed captures `ValueBox`, `Validate`), `EventParser.ValidateTrigger` (load error) and `EventRuntime.Extras.cs` (`WriteMessageCaptures`). The typed event form also works: `send event "respect" [to <target>] [with gang "Loonies" and amount 5]` sends typed fields by the same targets as `send message` (no `to` = everyone); fields are read when sent (number, quoted text, `my X`, `other's X`, true/false or a variable). `when event "respect" arrives` matches the name without case and writes each field as `my event_<field>` (kind kept; `my DamageTaken` untouched); it takes `and <condition>` extras. Implemented in `Actions.cs` (`SendEvent`, `EventFields`, `ReadSendEvent`), `TriggerTypes.cs` (`TriggerKind.EventArrives`, `PushSignal.EventFields`), `Triggers.cs`, `EventRuntime.Matching.cs` (`SendEvent`, `Matches`), `EventRuntime.Execute.cs`, `EventRuntime.Statements.cs` and `EventRuntime.Extras.cs` (`WriteEventFields`). EventHarness `ALL OK`; SheetSweep clean; docs regenerated. Not watched in Play.
  - Examples and the old `other` workaround: see [Design examples → Parameterized messages / events](#parameterized-messages--events).
- [x] **Parameterized subroutines / macros** (low-medium) — **done 2026-12-20.** A block header takes parameters after `with` (`== award respect with gang and amount ==`), and a call passes arguments (`run "award respect" with "Zaibatsu" and 5`; each argument is one plain value, separated by `and`). Parameters bind in the run's `set local` scratch slots, so the block reads and writes them as `my <param>`; caller slots are saved and restored around the call, and the scratch carries the parameters across a `wait` inside the block. `return <value>` ends a block with a value; the value form `set my Bonus to run "bonus score" with my Multiplier` evaluates it (0 when the block has no `return`). A `wait` or `stop this event` inside a value-form call warns once and gives 0. Argument count is checked at load against the header; `return` outside a block or with no value is a load error. `NamedBlockAudit` finds calls in both statement and value form. An argument may also be an actor: `run "clear block" with other` or `with me` passes the actor reference itself (new `ActorValue` node, `ValueKind.Actor` / `ValueBox.OfActor`, runtime-only in the scratch table). Inside the block an action target or a condition that names the parameter resolves that actor (`face target`, `damage target by 1`, `if target is near me` with the header `== hit with target ==`), and `my target` gives the actor name as text. Implemented in `Parser/Ast.cs`, `Parser/Values.cs` (`RunValues`, `ActorValue`), `Parser/ValueBox.cs` (`ValueKind.Actor`), `Parser/ValueEvaluator.cs` (`RunResolver`), `Parser/EventParser.cs`, `Parser/NamedBlocks.cs` (`Validate`), `Parser/Conditions.cs`, `Triggers.cs`, `EventRuntime.cs` (`ResolveRun`, `Evaluate` for `ActorValue`), `EventRuntime.Actors.cs` (`TryScratchActor`, `ResolveActor`), `EventRuntime.Statements.cs` (`EvaluateRunBlock`). EventHarness `ALL OK`; SheetSweep clean; docs regenerated. Not watched in Play.
  - Named blocks (`== cleanup ==` + `run "cleanup"`) and `include` exist, but `run` takes no arguments and returns nothing.
  - Desired: `run "award respect" with "Zaibatsu" and 5`, optional return value; useful for shared score/respect/spawn/reward routines.
  - Needs: `Ast.cs` block signature/arguments/return, `EventParser.cs` header/call shapes, `EventRuntime.Statements.cs` call frame (including `PendingRun` when a block waits), `NamedBlockAudit.cs` arity checks.
  - Proposed examples and today's variable workaround: see [Design examples → Parameterized subroutines](#parameterized-subroutines).
- [x] **Random helpers** (low-medium) — **done 2026-12-20 (quoted-list and data-table picks).** Two value forms work wherever a value does (`set`/`add`, conditions, trigger values): `random from "a, b, c"` picks one item of a quoted comma list as text (reuses `AudioMix.SplitChoices`/`PickChoice`), and `random row in "<table>" [weighted by "<field>"]` picks one row name of a loaded data table in file order, evenly or by a numeric field (`RandomTable.cs`; every `DataTable` registers under its `FileName`, so `EnemyTypes`, `ItemData`, `WeaponData`, `Loot`, `RecipeData`, `VendorData`, `AffixData`, `SpellData`, `SkillTree` are reachable). A weighted pick reads the data file's weights; rows with weight 0 or less, or no such field, never win. Unknown table, unknown field or no weight gives empty text. The existing `random <low> to <high>`, `random <thing>` actor pick, `play music random from` and `Loot` rolls are unchanged. EventHarness `ALL OK`; SheetSweep clean; docs regenerated. Not watched in Play.
  - `random key of` for general keyed tables landed with item 1 (`random key of Respect`); data-table row names are covered by `random row in "<table>"`.
  - Example: `set my Gang to random from "Zaibatsu, Loonies, Rednecks"` · `set my NextEnemy to random row in "EnemyTypes" weighted by "Weight"`.
- [x] **Helper/expression call sugar** (low; convenience only) — **done 2026-12-20.** Helpers take inline arithmetic in their operands (`clamp WantedLevel + 1 to 0 and 6`, `min my A * 2 and my B + 1`) with the same precedence as `set` lines; each operand stops at the helper's own words (`to`, `and`, `of`, `)`, `,`). The last word-form operand takes the arithmetic after it (`clamp X to 0 and 6 + 1` clamps to 6 + 1). Function-call style works too: `clamp(value, min, max)`, `min(a, b)`, `max(a, b)`, `round/floor/ceil/abs(value)`, with arguments that are full expressions and nest. Grouping parentheses work in value expressions (`(A + B) * 2`). No lexer change: the value reader splits `(`, `)`, `,` off adjacent tokens only in value positions, so names, text and `cell 0,3` are unchanged. Missing `)`, empty values, wrong value counts, `,` outside a call and unmatched `)` are load errors. Helpers stay out of `run` arguments and conditions/triggers, as before. Implemented in `Parser/EventParser.cs` (`ReadOperandExpression`, `ReadHelperCall`, `ReadParenthesized`, `SplitValuePunctuation`) and `Parser/Values.cs` (run-argument guard); no runtime change. EventHarness `ALL OK`; SheetSweep clean; docs regenerated. Not watched in Play.
- [x] **Transform read/write values and math helpers** (medium; extra path, no existing word replaced) — **done 2026-12-22.** `.events` sheets can read and write an actor's transform directly: `my position x|y|z` (world position), `my rotation x|y|z` in degrees (`my pitch` = x, `my yaw` = y, `my roll` = z; yaw 0 = +Z, positive turns right, matching `atan2(x, z) * 180 / PI`) and `my scale x|y|z` (localScale). `set` and `add` write at once and keep the other two rotation axes; writing position or rotation ends ongoing author-driven motion for that actor (wander, `still`/`face`, NavMesh path, vehicle throttle, climb), writing `position y` releases the `my altitude` pin, a dynamic Rigidbody warns once and is written anyway, and a hidden/destroyed actor reads 0 and ignores writes. Cross-actor reads use `Tank1's position x` or `position x of Tank1` (a missing actor warns once and reads 0). New values `sqrt`, `sin`, `cos`, `atan2` (degrees) and `lerp` work in word form (`sqrt X`, `atan2 <y> and <x>`, `lerp <a> and <b> and <t>`) and call form (`sqrt(X)`, `atan2(y, x)`, `lerp(a, b, t)`), with call form also in `if` comparisons and trigger values; `delta time` is the scaled event clock step for the tick (same clock as timers). The optional `turn toward <thing> [at <deg/s>]` convenience keeps the actor pointed at a target every tick, yaw and pitch together (roll kept, pitch clamped to ±89°), at a capped rate (360°/s when `at` is not written; `at` takes a number or a value such as `my TurnRate`); it builds on the same rotation convention and one-slot tracker as `face`, so `turn toward` clears `face` and `face`/`look at`/`still`/`wander`/a real move clear it; a `set my position` write keeps the turn tracker (a `set my rotation` write drops it), so a homing tick can move and turn at once. Existing `move` / `look at` / `face` / `tween` / `teleport` words are unchanged. Implemented in `TransformValues.cs`, `EventRuntime.Transform.cs`, `EventRuntime.cs` (`TryReadTransform`/`TryWriteTransform`, `DeltaTime`), `Parser/EventParser.cs`, `Parser/Values.cs`, `Parser/ValueEvaluator.cs`, `HelperCalls.cs`, `Conditions.cs`, `Triggers.cs`, `TurnToward.cs` (`Step` rule), `Actions.cs`, `EventRuntime.Execute.cs`, `EventRuntime.Body.cs`, `SheetInstance.cs`, `SelectionInfo.cs` and `Parser/WordRegistry.cs`; docs regenerated (591 words). EventHarness `ALL OK` (name/possessive parse, null-actor read 0, transform targets and expression use, cross-actor spellings, `delta time`, helpers word/call form, helper in an `if` comparison, `turn toward` parse, pure yaw/pitch math and the position-write/rotation-write tracker rule); real transform read/write, per-tick `turn toward` rotation, motion-clear and Rigidbody paths not run headlessly; not watched in Play.
- [x] **Dynamic variable/field lookup** (low; overlaps tables) — **done 2026-12-20.** Read a variable by text name: `get variable named <name>` (also `variable named <name>`, and `my variable named <name>` for one actor's local). `<name>` is one value: quoted text, a variable, a global or a table key read; use `(A + B)` for a joined name. Write: `set variable named <name> to <value>`, `set my variable named <name> to <value>` (value may use arithmetic) and `add <amount> to variable named <name>` / `add <amount> to my variable named <name>` (a missing variable starts at 0). A global name matches an existing global exactly then without case; a new name is created as written. A read of a missing or blank name gives 0 / `""` / false and warns once; a blank write warns once and changes nothing. Works as a value in set lines, helpers, repeat counts, triggers, and on either side of a condition (`if get variable named StatName is higher than 3`). The static `field ... of ... in ...` lookup and keyed table reads (`Respect key my Gang`) were already done. Implemented in `Parser/Values.cs` (`VariableNamedValue`, `DynamicNames`), `Parser/ValueEvaluator.cs` (`VariableNameResolver`), `Parser/Ast.cs` (`SetVariableNamedNode`, `AddVariableNamedNode`), `Parser/EventParser.cs` (`ReadValue`, `ParseSet`, `ParseAdd`), `Conditions.cs` (`ReadValue`, `LeftValue`, `Compare`), `Triggers.cs` (`ReadValue`), `EventRuntime.cs` (`ResolveVariableByName`, `WriteVariableByName`, `AddVariableByName`, `FindVariableName`) and `EventRuntime.Statements.cs`. No save format change (ordinary variables). EventHarness `ALL OK` (parse shapes and load errors, headless read/write/add, case-insensitive match, missing and blank name warnings once, dynamic names in conditions on the left and right, repeat count and trigger value parse); SheetSweep clean; docs regenerated (541 words). Not watched in Play.

### Trigger & condition upgrades (gameplay)

The current language already has 131 triggers and 73 conditions (`doc/triggers.html`, `doc/conditions.html`): keys/actions/buttons/wheel, UI focus/submit/text-changes, `touches`/`overlaps`/`collides`/`stops colliding`/`touches wall`, `near`/`above`/`arrives`, `sees`/`stops seeing`, `hears`, `appears`/equipped/dropped, aim target, objectives, timers/cooldowns, animation/particle/music edges, buffs, skills/casting, saves/loads, fog, selection/groups, RTS orders/production/research, dialogue, high score. The list below is what is still genuinely missing around gameplay. Proposed syntax sketches and today's workarounds are in [Design examples → Triggers and conditions](#triggers-and-conditions).

High-value gaps (GTA2 first, broadly useful):

- [x] **Tag-aware `nearest`/`random` picks and actor-valued touch targets** (high; found while making the Tanks enemy clear loop generic) — **done 2026-12-22.** `nearest <thing>` / `random <thing>` try the actor name first and, when no actor has that name, read the word as a tag and pick among `World.ActorsWithTag(<tag>)`, skipping the acting actor (`face nearest blocks_to_destroy`, `random Enemy`, and the same through `goto`, `damage`, `spawn … at`, `grab`, `in range of`). `ConditionKind.Touching` (and `Above` / `Sees`) now resolve the target with `ResolveRangeTarget`, which handles `me`, `other`, `nearest`/`random` and tags, so `me is touching other` works inside `when me touches any <tag>` blocks; `ResolveRangeTarget` also resolves `me` / `other`; the named target of `when me touches <thing>` resolves through `ResolveThing`. `Tanks_Enemy.events` and its embedded copy now use `face nearest blocks_to_destroy` in the clear loop instead of the hardcoded `block_Concrete` / `block_Brick` names. Implemented in `EventRuntime.Actors.cs` (`ResolveThing`), `Conditions.cs` (`Touching`, `Above`, `Sees`, `ResolveRangeTarget`), `EventRuntime.TriggerPoll.cs` (`PollTouchContact`), `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (touch `other` and named-target checks); the tag fallback in `ResolveThing` reads `GameObject`, so the harness does not cover it; SheetSweep clean. Not watched in Play.

- [x] **Shared actor reference resolution helper** (code cleanup; no word or sheet change) — **done 2026-12-24.** `ActorRefs.cs` now holds the actor-reference and tag-scan rules: `me`, `other`, scratch block actors, `player <n>` / `Player<n>`, `nearest player`, `nearest`/`random <thing>` (name scan, tag fallback, `FindActor` fallback), tag candidates with self/descendant exclusion, exit `other`, name-or-tag and numbered-clone matching. The rules take only `IEventWorld` and plain objects, so they run headlessly; runtime pieces (player slot table, nearest-player pick, warnings) come in as delegates. `ResolveActor` / `ResolveThing` (`EventRuntime.Actors.cs`, passing `other` and the scratch actor lookup through), `Conditions.ResolveSubject` / `ResolveRangeTarget` (`Conditions.cs`, `TouchingAny` uses `TryTagContact`), `ResolveTriggerSubject` / `PollTouchContact` / `ExitOther` (`EventRuntime.TriggerPoll.cs`), `EventRuntime.MatchesThingOrTag`, `Repeat.SnapshotThing` and `Ui.SetGroupVisible` now go through it, and the duplicate `ActorsWithTag` loops are gone. Behavior is preserved: subjects still do not resolve players/`nearest`/`random`/tags, condition targets still do not resolve `player <n>`, and `ExitOther` is unchanged. EventHarness `ALL OK` (new checks for each path); SheetSweep clean; not watched in Play.

- [x] **Exit edges for touch / overlap / near** (high) — **done 2026-12-21.** `when me stops touching <thing>` (also `wall`, `any <tag>`, `by <d>`), `when me leaves any <tag>` (same trigger), `when me stops overlapping <thing> [by <d>]` and `when <subject> is no longer near <thing> [by <dist>]` are polled exit edges with the same reach rules as their enter forms. The first tick only records baseline; `other` names the actor left when it still exists (empty for wall and near). Implemented in `TriggerTypes.cs` (`StopsTouching`, `StopsOverlapping`, `NoLongerNear`, `WatchState.LastOther`), `Triggers.cs`, `EventRuntime.TriggerPoll.cs` (`PollTouchContact`, `ExitOther`, `ExitEdgeFires`) and `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (classification and edge rule); not watched in Play.
  - GTA2: leave garage/respawn/marker/safehouse/district zone, leave stealth shadow. Other: area enter/exit, RTS capture points, platformer coyote time, tower-defense paths.
  - Workaround before this: `when every 0.1 seconds` poll + `unless me is near X` or a flag; `stops colliding` covers physics-contact exits only.
- [x] **Dwell / sustained-condition triggers** (high) — **done 2026-12-22.** Three polled dwell forms: `when me stays near <thing> [by <dist>] for <s> seconds`, `when me stays away from <thing> [by <dist>] for <s> seconds` and `when <condition> [stays true] for <s> seconds` (e.g. `when WantedLevel is 0 for 10 seconds`, `when me is in shadow for 3 seconds`). Each fires once when its condition has held without a break for at least `<s>` seconds. The clock starts at the first poll the condition holds. It resets and the trigger re-arms when the condition turns false, so a broken hold starts over. `<s>` must be a plain number; another value fails at load. `by` takes a number, `my X` or a global, read live like `is near` (default reach 2 m). `stays away` is the mirror: it holds while the distance is past the reach, and a target not in the scene counts as away. `and`/`or`/parentheses work inside the condition when the whole line ends in `for <s> seconds`; a trailing `and <condition>` after the dwell still works on the near/away forms. An unknown condition fails at load. `when state is <name> for <n> seconds` keeps its own kind and `my state time` clock. The dwell clock is runtime-only (not saved), and the poll runs like `when every …` (a hidden sheet does not poll). Implemented in `TriggerTypes.cs` (`StaysNear`, `StaysAwayFrom`, `ConditionStays`, `TriggerDescriptor.DwellCondition`, `WatchState.Since`), `Triggers.cs` (`TryReadDwell`, no `and` split on a `for <n> seconds` tail), `EventRuntime.TriggerPoll.cs` (`PollNearDwell`, `PollConditionDwell`, `DwellFires`), `Parser/EventParser.cs` (`ValidateTrigger`), `Parser/WordRegistry.cs`; docs regenerated (600 words). EventHarness `ALL OK` (classification, multiword target, `by` literal and `by my`, condition parse and evaluation, load errors, dwell rule); the poll loop itself was not run headless, and nothing was watched in Play.
  - GTA2: hold Payphone marker to start mission, lose cops after 10 s at Wanted 0, hold territory. Other: battle-royale zone timer, capture points, stealth dwell, regeneration, DoT timing.
  - Old workaround: `when every 1 seconds` + counter + reset flag; fragile across waits.
- [x] **Generic threshold-crossing triggers** (high) — **done 2026-12-21.** `when <var> rises above <bound>`, `when <var> falls below <bound>` and `when <var> crosses <bound>` fire on polled crossings. `rises above` goes from at-or-below to above; `falls below` from at-or-above to below; `crosses` either direction. The first poll only records the baseline, each trigger is silent while staying on one side and re-arms after returning. `<bound>` is a live value expression (number, variable, arithmetic) or a percent-of form with an explicit denominator, like `falls below 25% of my MaxHealth`, read as `percent / 100 * denominator` every poll. Malformed percent bounds fail at load. Implemented in `TriggerTypes.cs` (`RisesAbove`, `FallsBelow`, `Crosses`), `Triggers.cs` (`TryReadThreshold`, `TryReadThresholdBound`), `EventRuntime.TriggerPoll.cs` (`PollWatch`, `ThresholdEdgeFires`), `Parser/EventParser.cs` (`ValidateTrigger`) and `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (classification, percent bound, load errors, edge rule and live bound evaluation); runtime polling not run headless, not watched in Play.
  - GTA2: WantedLevel reaching 1/4/6, Respect ≥ 50, FrenzyTimer < 10 warning, boss HP phase. Other: any meter (stamina, combo, XP, RTS resources/supply, score).
  - Before this: `when <var> becomes <value>` was exact-value only; `when <var> changes` + `if` + guard flag was the workaround; only health had `when my Health is lower than <n>`.
- [ ] **Kill / death attribution triggers** (high)
  - `when me kills <thing>`, `when <thing> kills <thing>`, `when me is killed by <thing>` with `other` = victim/attacker and a `my killer`/`my last hitter` read.
  - GTA2: gang respect/score on kills by gang, bounty credit, friendly-fire crime. Other: RPG XP/loot on kill, kill feed, kill-N quests, multiplayer stats.
  - Today: `when player n kills player m` exists; otherwise the victim's `when my Health becomes 0` sends a message to the killer; `kills <enemyType>` counter; bullets carry `my shooter`. Needs last-attacker tracking for all actors (partially exists for player kills).
  - Built-in variables note: **this task can be done with the already built-in variables and words.** In the victim's `when my Health becomes 0`, send a message carrying `my shooter` (or `my Name`), and let the attacker keep `my Killer` from `other` in its `when message "damage <amount>" arrives` handler (`set my Killer to other's Name`). `kills <type>` and `when player n kills player m` already count kills. A kill feed or a bounty check reads the two locals plus `me is allied with other`.
- [ ] **Hit / shield / armor edges** (high)
  - `when me is hit [by <thing>] [with <type>]`, `when my Shield breaks`, `when my Armor breaks`, `when my Health becomes full`; plus a first-class typed-damage trigger (`my DamageTaken` + attacker `other` + type).
  - GTA2: fire/explosion reactions, armor break, hurt state, heal-complete UI. Other: on-hit status effects, shield-break abilities, thorns/lifesteal, boss phases.
  - Today: `when message "damage <amount>" arrives` + `my DamageTaken` + `other`; shield/armor edges need polling.
  - Built-in variables note: **this task can be done with the already built-in variables and words.** `when message "damage <amount>" arrives` fires on every hit and gives `other` (the attacker) and `my DamageTaken`. Keep `my Shield` and `my Armor` as locals, deduct the hit in that handler, and test the break with `when my Shield becomes 0` or `when my Shield falls below 1`. A full-health edge is `when my Health rises above my MaxHealth - 1`. The damage type can ride in its own message name (`send message "damage_fire 10" to other`).
- [x] **State exit / timing** (high) — **done 2026-12-22.** `when state changes` fires once each time the sheet's own `set state` writes a different name (ignoring case); setting the same name again still re-fires `when state is <name>` and restarts the timer, but is not a change. `when state leaves <name>` is the exit edge: it fires when `set state` replaces that name with another (leaving an unset state fires nothing). Inside either body, `my old state` and `my previous state` read the state left (`"default"` when none was set), carried on the push so it stays right even if the sheet changed again before the event ran; `my state` is the new name. `when state is <name> for <n> seconds` is a polled dwell: it fires once when the sheet has stayed in the named state for at least `n` seconds (a plain number; another value fails at load), the clock starts at `set state` and restarts on a re-set or a load, and leaving the state cancels the wait and re-arms it. `my state time` reads the seconds spent in the current state (0 before any state was set and after a load). `StateCheck` now also reports `state leaves` and dwell names the program never sets. Implemented in `TriggerTypes.cs` (`StateChanges`, `StateLeaves`, `StateIsFor`, `PushSignal.PreviousName`), `Triggers.cs`, `SheetInstance.cs` (`PreviousState`, `StateSince`), `EventRuntime.Statements.cs` (pushes and clock on `set state`), `EventRuntime.Matching.cs`, `EventRuntime.TriggerPoll.cs` (`PollStateIsFor`, `StateDwellFires`), `EventRuntime.cs` (`my old state`, `my previous state`, `my state time`), `EventRuntime.Save.cs` (clock reset on load), `Parser/EventParser.cs` (load checks and state-trigger modifier guard), `Parser/StateCheck.cs` and `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (classification, parse/load errors, StateCheck, value reads, dwell rule); runtime polling and push flow were not run headless, not watched in Play.
  - GTA2: chase → search timeout, patrol abandonment, cleanup on state exit, animation/loop stop. Other: AI FSM exit hooks, UI modes, RTS order states, platformer states.
  - Still open: `other` is not set to the old state (use `my old state`); the previous state is runtime-only and is not saved.
- [ ] **Impact / landing / movement values** (high)
  - `when me lands` with `my FallDistance` / `my FallSpeed`, `when me crashes into <thing> at speed <n>`, value `my speed`, `my impact speed`.
  - GTA2: fall damage, car crashes, explosion/knockback, vehicle collisions. Other: platformer landing/coyote, physics/sports/racing.
  - Today: `me is on ground`/`me is touching wall` conditions and `collides with` (no speed/impact); height/speed must be tracked manually.
  - Built-in variables note: **this task can be done with the already built-in variables and values.** `my position x|y|z`, `delta time`, `me is on ground` and `me is touching wall` hold what a small tick loop needs. In `when every 0.05 seconds`, save `my position y` to `my LastY`; a landing is `me is on ground` plus a falling `LastY`; fall speed is `(my LastY - my position y) / delta time`. Speed is the position delta per `delta time`; a crash is `me is touching wall` or `me is near <thing> by 1` while that speed is over a threshold.
- [x] **Observer-side perception & sound source** (high) — **done 2026-12-22.** `when me is seen by <thing> [by <dist>]` fires once when that actor starts seeing this sheet's actor (same distance, line-of-sight raycast and the observer's `my SightFOV` cone as `sees`), with the observer as `other`; the normal form `when <thing> sees me` now accepts `me` as the watched target too. Sound records now carry the actor that made them (`play sound … at <actor>`, weapon shots, spells, step sounds, dialogue voice); `when me hears "<name>" from <thing> [by <dist>]` only accepts a sound from that actor and hands the source actor back as `other`; the name matches ignoring case, a clone suffix (`Guard 2`) and `(Clone)`. `my noise level` is a per-actor number the sheet writes (0 before any write; shadowing `my noise level` plan) and `when me makes noise` is its polled rising edge above 0. `me is in shadow` / `me is in light` (and `me is not …`) read the shared shadow-zone test (actors with the `StealthShadowTag` tag, default `shadow`, and `my ShadowRadius`) or the actor's `my InShadow`; `when me is in shadow` / `when me is in light` are the polled enter edges. Implemented in `TriggerTypes.cs` (`SeenBy`, `MakesNoise`, `InShadow`, `InLight`, `TriggerDescriptor.RequireSource`), `Triggers.cs`, `EventRuntime.TriggerPoll.cs`, `EventRuntime.Audio.cs` (`HeardSound.Source`/`SourceName`, `RecordSound` source, `HeardNew` from-source overload, `SoundSourceMatches`), `EventRuntime.Stealth.cs` (`InShadowZone`, `ActorInShadow`), `Conditions.cs` (`InShadow`, `InLight`), `EventRuntime.cs` (`my noise level`), `EventRuntime.Execute.cs` / `EventRuntime.Spawn.cs` / `EventRuntime.Spells.cs` / `EventRuntime.Extras.cs` (record the sound source), `Parser/EventParser.cs` (`noise level` value pair) and `Parser/WordRegistry.cs`; docs regenerated (567 words). EventHarness `ALL OK` (classification, parse, conditions, noise value parse/read, source-filtered hearing); runtime polling and push flow not run headless, not watched in Play.
  - GTA2: witnessed crime → wanted level, guards noticing Player, AI investigating gunshot origin. Other: stealth detection UI, squad AI, tower-defense alerts, horror/immersive sims.
  - Today: `when me sees <thing>` is self→other only; `me is visible to enemy` is fog-based; `hears` gives name+distance but not source; `me is hidden` exists but light level is not exposed.
- [x] **Vehicle triggers & conditions** (high; see GTA2 §7) — **done 2026-12-22.** A small occupancy binding sits in `EventRuntime.Vehicle.cs`: `enter <thing>` binds the acting actor to that vehicle (first occupant becomes driver, a second one is a passenger; an actor already in a vehicle exits first) and raises `when me enters vehicle` / `when me enters <thing>` on its own sheet with the vehicle as `other`; `exit vehicle` (or `exit`) unbinds it, raises `when me exits vehicle` / `when me exits <thing>`, and promotes the first remaining occupant when the driver leaves. The binding is runtime-only and moves or hides nothing; the vehicle's own sheet keeps using `drive`/`steer` (Task 67). `when my vehicle is destroyed` is polled on an occupant's sheet and fires once when the bound vehicle goes away or is inactive, dropping the occupant. `when driver is <actor>` is polled on a vehicle's sheet and fires once when its driver becomes that actor (`me` = the vehicle itself); the driver is `other`. Conditions `me is in vehicle` (driver or passenger) and `me is driving` (driver only) take `is not`; `my vehicle speed` reads the current speed of the bound vehicle, or the sheet's own `VehicleState.Speed` on a vehicle's own sheet (0 otherwise); `my fuel` is a per-actor local `fuel` the sheet writes (`set my fuel to 20`), 100 before any write, with no automatic drain. Occupancy entries are dropped when the actor or vehicle is removed. Implemented in `Actions.cs` (`EnterVehicle`, `ExitVehicle` verbs), `TriggerTypes.cs` (`EntersVehicle`, `ExitsVehicle`, `VehicleDestroyed`, `DriverIs`), `Triggers.cs`, `EventRuntime.Matching.cs`, `EventRuntime.TriggerPoll.cs`, `EventRuntime.Vehicle.cs`, `EventRuntime.Execute.cs`, `Conditions.cs` (`InVehicle`, `Driving`), `EventRuntime.cs` (`my vehicle speed`, `my fuel`, removal hook), `Parser/EventParser.cs` (`vehicle speed` value pair) and `Parser/WordRegistry.cs`; docs regenerated (579 words). Also fixed `my noise level` from item 6 to read the saved local name `noise level` (same case as the parser writes). EventHarness `ALL OK` (classification, parse, conditions, action parse, headless occupancy bind/exit/promotion, speed and fuel reads); runtime polling and push flow were not run headless, not watched in Play.
  - Parts A–G landed 2026-12-22 (`respray me`, vehicle health/wreck, garage sheet pattern, seat placement, saved occupancy binding, `set my control "vehicle"`, `VehicleController` physics path). §7 has no open items left.
  - Triggers: `when me enters vehicle`, `when me exits vehicle`, `when my vehicle is destroyed`. Conditions: `me is in vehicle`, `me is driving`, `when driver is <actor>`, `my vehicle speed is higher than <n>`, `my fuel is lower than <n>`.
  - Today: the driving model already exists (Task 67: `VehicleState`, `steer`, `coast`, `my current speed`, `my turn speed`, `TickVehicle`). Entry/exit binding, occupant slots, driver/vehicle health, save persistence, and the vehicle triggers/conditions above are still missing.

Situational / other-genre gaps:

- [x] **Facing / relative geometry conditions** (medium) — **done 2026-12-23.** Four conditions: `<subject> is behind <thing>`, `<subject> is in front of <thing>`, `<subject> is facing <thing>` and `<subject> is facing away from <thing>`, on the ground plane (XZ). `behind` / `in front of` test the target's own facing; `facing` / `facing away from` test the subject's own facing, with the project heading rule (yaw 0 = +Z, positive turns right). Any subject works (`me`, `other`, a name), `is not` and `unless` negate, and the target resolves like `near` (`nearest <thing>`, `random <thing>`, `other`, `me`, an aim target or an actor name). A missing target, a hidden actor or the same actor reads false (negated it reads true); a target exactly to the side is neither in front nor behind. Values: `distance to <thing>` (ground distance, metres; a missing target reads a very large number so `< 5` is false, and warns once), `angle to <thing>` (signed bearing in (-180, 180]: 0 ahead, positive to the right; missing or same spot reads 0), `height above ground` (downward probe that skips the actor's own colliders; the y = 0 plane when there is no floor below) and `position x|y|z of <thing>` (the target may be `nearest <thing>` / `random <thing>` / `other` / `me` / an aim target or a name; `Tank1's position x` and `position x of Tank1` still read a named actor). Values work in `set`/`add` (stopping at an arithmetic operator), conditions and trigger bounds. Implemented in `FacingGeometry.cs` (pure rules and value-name reader), `EventRuntime.Relative.cs` (`ReadRelativeValue`), `IEventWorld.cs` / `MistyWorld.cs` (`TryPose` and `HeightAboveGround`, plus `NullEventWorld` stubs), `Conditions.cs` (`Behind`, `InFrontOf`, `Facing`, `FacingAway` kinds, parse and evaluate; `ResolveSubject` / `ResolveRangeTarget` now `internal`), `EventRuntime.cs` (`EventContext.Read` hook), `Parser/EventParser.cs` (value shapes) and `Parser/WordRegistry.cs`; docs regenerated (608 words). EventHarness `ALL OK` (parse shapes, pure forward/behind/facing/angle math, condition truth table on a pose world, missing/same-actor rule, value parse in `set` and `if`, live value reads and comparisons); the real `MistyWorld.TryPose` / ground probe were not run headlessly, and nothing was watched in Play.
  - GTA2: backstabs/stealth kills, flanking AI, shield facing. Other: stealth, tactical/RTS, sport/melee.
  - Today: positions are not exposed as values; compute manually from actor transforms only in C#.
- [ ] **Spatial queries & zones** (medium)
  - `me is in area <zone>` / `me is inside <area>`; `count of <thing> near <spot> by <d>`; `nearest <thing> to <spot>` usable in conditions/triggers; `when me enters/leaves <zone>`; `when me enters water` / `me is underwater` (+ breath/oxygen value).
  - GTA2: garages, district boundaries, mission markers, safehouses, drowning. Other: RTS units in area, battle-royale counts, AoE/tower-defense/zone logic, HUD nearest objective.
  - Today: `near`/`sees` are fixed to `me`/Player and trigger-only; `nearest`/`random` only in actions; `touches any <tag>` approximates enter, exit missing; water needs tag + manual head check.
  - Built-in variables note: **this task can be done with the already built-in variables and words.** `me is near <spot> by <d>` is an in-area test around a marker, and `distance to <thing>` gives the exact ground distance. Tag the zone and use `when me touches any <tag>` plus `when me leaves any <tag>` for enter/exit; set `my InZone` to 1 there and clear it on the exit, and an area condition is `my InZone is 1`. Count or find with `repeat for <thing>` and `if distance to <thing> is lower than <d>`. Water is `me touches any water` (or a `my InWater` flag) and a head-height check with `position y of <thing>`.
- [x] **Objective conditions / staged edge** (medium) — **done 2026-12-23 (conditions and staged edge).** `[my] objective "<id>" is [not] pending|completed|failed` reads the same `Objective_<id>_State` global the objective words write (0 pending, 1 complete, 2 failed), through `Quests.Exists` / `Quests.StateOf`; `complete` / `fails` are accepted as aliases. The id matches like the objective actions (case, spaces and punctuation ignored). An objective nobody staged reads false for all three states, so `is not pending` reads true for it. `when [my] objective "<id>" is staged` is a polled rising edge: it fires once when the objective's globals appear (staged by `set objective`, or restored and then re-staged), the first tick only records the baseline so an already staged objective does not fire, and re-staging a staged objective fires nothing. Implemented in `Conditions.cs` (`ConditionKind.ObjectiveState`, parse, `ObjectiveStateHolds`), `TriggerTypes.cs` (`TriggerKind.ObjectiveStaged`), `Triggers.cs`, `EventRuntime.TriggerPoll.cs` (`PollObjectiveStaged`, `ObjectiveStagedEdgeFires`), `Parser/EventParser.cs` (load shapes) and `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (trigger parse both spellings, staged edge rule, condition parse all three states and negation, live evaluation for staged pending, completed, failed and unstaged ids); the poll loop itself was not run headless, and nothing was watched in Play.
  - Still open: `when objective "<id>" expires` and `my objective "<id>" time left` (timed objectives) — use a timer variable and a threshold trigger for now.
  - GTA2: mission tracker/HUD gates, payphone staging, timed missions. Other: quest logs, tutorial gating.
- [ ] **UI change triggers** (medium)
  - `when slider <thing> changes`, `when toggle/checkbox <thing> changes` / `when <thing> is toggled`, `when choice/dropdown changes`, `when <thing> loses hover`.
  - GTA2: settings (music/sound volume, look sensitivity, invert Y, difficulty), menu toggles. Other: options menus, filters, inventory toggles, tooltips.
  - Today: `when <thing> text changes`, `when slider <thing> changes`, `when <thing> loses focus` (and `when <thing> is focused`) already exist. Toggle/checkbox/dropdown changes and UI hover exit still need polling or button edges; hover has `me is hovered`/`when me is hovered` on world actors for enter, but no hover exit.
  - Built-in variables note: **this task can be done with the already built-in variables and words.** A sheet can mirror a checkbox or choice into a local (`my Toggle`, `my Choice`) and watch it with `when my Toggle changes`; `when <thing> is pressed` and `when <thing> is released` supply the click. Hover exit is a `my Hovered` flag set in `when me is hovered` and cleared in `when every 0.05 seconds` while `unless me is hovered`. Reading the widget's own checked/selected state still needs a small C# read.
- [ ] **Time-of-day / weather words** (medium; also engine/C# support)
  - `when day starts`, `when night falls`, `when weather changes`, `if time of day is higher than 18`, `if weather is "rain"`, `set world time to <h>`.
  - GTA2: neon at night, day/night ambience, rain. Other: open-world, survival, farming, schedules.
  - Today: no clock or weather system in EventManager or Misty 0.5.3; a sheet timer + globals can fake logic only.
  - Built-in variables note: **the game logic can be done with the already built-in variables and timers; real lighting and rain cannot.** Keep `my Hour` / `WorldWeather` globals, advance the hour with `when every …` or a cooldown (`put "day" on cooldown for 60 seconds`), and gate on `when my Hour rises above 18` / `when WorldWeather changes`. Changes to the actual sun, sky and weather still need engine support.
- [x] **Team / faction relations** (medium) — **done 2026-12-23 (relations, player team condition and team score edge).** An actor's team is its `my Team` local (`set my Team to "Red"`); there is no team manager. Team names match ignoring case, spaces and punctuation (`Red Team` and `red-team` are one team). `<subject> is allied with <thing>` is true when both actors have a team and the teams are equal; `<subject> is hostile to <thing>` when both have a team and the teams differ. The subject is `me`, `other` or a name; the target takes `other`, `me`, a name, `nearest <thing>` or `random <thing>`. `is not` negates. An actor with no team, or a missing target, reads false for both. `player <n> is on team "<name>"` reads the `my Team` local of that slot's body (`EventRuntime.PlayerActor(n)`); `is not on team` negates, and a slot with no body reads false. A team's score is the global `Team_<id>_Score` (`"Red Team"` → `Team_redteam_Score`), raised by an ordinary `add 1 to Team_redteam_Score`. `when team "<name>" scores` is a polled rising edge of that global: the first tick only records the baseline (a loaded score does not fire), a drop only moves the baseline, and each later rise fires once. Implemented in `Teams.cs` (pure rules), `Conditions.cs` (`ConditionKind.Allied`, `Hostile`, `PlayerOnTeam`; parse, `TeamVariables` / `TeamFor`), `TriggerTypes.cs` (`TriggerKind.TeamScores`), `Triggers.cs`, `EventRuntime.TriggerPoll.cs` (`PollTeamScores`, `TeamScoreEdgeFires`), `Parser/EventParser.cs` and `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (trigger parse, score edge rule, score global name, allied/hostile parse and live evaluation for same team, different team, no team and missing actor, player-on-team parse, no-body read, team name matching); the poll loop itself was not run headless, and nothing was watched in Play.
  - Still open: `when player <n> joins team "<name>"` / `leaves team` (a polled edge over the slot body's `my Team` local) and a team-score action word such as `team "<name>" scores 1` — write the `Team_<id>_Score` global for now.
  - GTA2: gang alliances/rivalry, friendly-fire rules. Other: RTS/MOBA teams, co-op, battle royale squads.
- [ ] **Weapon / ammo edges** (medium-low)
  - `when ammo <name> becomes 0` / `when out of ammo`, `when me fires`, `when reload starts`, `weapon time left` / `my ammo count`.
  - GTA2: auto-reload prompt, "no ammo" bark, guards reacting to gunfire, HUD ammo. Other: shooters, stealth noise.
  - Today: `ammo <name> is 0`, `reloading`, `when reload completes`, `weapon is <name>`; poll for empty/reload start; gunfire noise via `play sound` + `hears`.
  - Built-in variables note: **this task can be done with the already built-in variables and words.** `ammo <name> is 0` already answers empty: poll it in `when every 0.05 seconds` with a `my OutOfAmmo` flag, and clear the flag when the ammo is above 0 for a one-shot edge. A fire edge is `when <action> is pressed` (or `when me makes noise` if the sheet raises `my noise level` on a shot). A reload-start edge is `reloading` turning true in the same loop, or the start of the block that runs `reload`; `when reload completes` already covers the end. Copy the held weapon's count into a local when you need a value to print.
- [ ] **Buff / status conveniences** (low)
  - `my buff "<name>" is active`, `when buff "<name>" refreshes`, `my status "<name>" is active`; `me is stunned` / `me is knocked back` only if engine state is added.
  - GTA2: stun/ragdoll/on-fire reactions. Other: combat UI, status icons.
  - Today: `my "<name>" time left is higher than 0`; buff start/end triggers exist; stun/ragdoll have no physics primitive yet.
  - Built-in variables note: **the buff and status timing can be done with the already built-in variables and words.** Active is `my "<name>" time left is higher than 0`; `when buff "<name>" starts` / `when buff "<name>" ends` and `when "<name>" is ready` are the start, refresh and expire edges. A status such as stun is a `my Stunned` flag the sheet sets and clears. True stun and knockback motion still need engine physics.
- [ ] **Input / session extras** (low) — **part done 2026-12-23: `mouse delta` / `when mouse moves`, `when player <n> leaves`, `when game pauses` / `when game resumes`.** `when mouse moves` is a polled edge on the pointer delta: it fires on each tick the pointer moved, and a still mouse fires nothing. The values `mouse delta x` / `mouse delta y` (also `my mouse delta x|y`) give the pointer movement since the last tick in pixels: X positive right, Y positive down (Misty's `Input.mouseDelta` grows up, so Y is flipped in `MouseInput.DeltaY`, the same rule `MouseLook` / First Person already use). They work in `set`/`add`, helper operands, conditions and trigger values. Implemented in `MouseInput.cs` (pure sign and move rule), `EventRuntime.cs` (`EventContext.Read`), `Parser/EventParser.cs` (value read, with and without `my`), `TriggerTypes.cs` (`TriggerKind.MouseMoved`), `Triggers.cs`, `EventRuntime.TriggerPoll.cs` and `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (trigger classification, `MouseInput` sign and still-mouse rules, `mouse delta` parse with and without `my`); the live `Input.mouseDelta` read was not run headless, and nothing was watched in Play. Also done: `player <n> leaves` is a new action that ends the slot's participation — the slot stops counting as joined (so `all players dead` ignores it) and its body is unbound until `player <n> joins` runs again (which fires `when player <n> joins` again); `when player <n> leaves` is a polled version edge with the first tick as baseline. A player actor that dies or is destroyed stays a death (`when player <n> dies`), not a leave. `when game pauses` / `when game resumes` poll the runtime's `TimeScale` — the value `set time scale` writes: pause fires when the scale goes from above 0 to 0, resume when it goes from 0 to above 0; a change like 1 to 0.5 is neither, and the first tick only records the baseline. The left flag and edge baselines are runtime-only (not saved). Implemented in `EventRuntime.Players.cs` (`PlayerState.Left`, `LeaveVersion`, binding skip), `Actions.cs` (`ActionVerb.PlayerLeaves`), `EventRuntime.Execute.cs` (`PlayerLeaves`, re-join clears left), `TriggerTypes.cs` (`PlayerLeaves`, `GamePauses`, `GameResumes`), `Triggers.cs`, `EventRuntime.TriggerPoll.cs` (the three poll cases, `PlayerLeaveEdgeFires`, `GamePauseEdgeFires`) and `Parser/WordRegistry.cs`; docs regenerated. EventHarness `ALL OK` (action parse, the three trigger classifications, player-leave version edge rule, pause/resume edge rule table); the poll loop itself was not run headless, and nothing was watched in Play.
  - `when mouse moves`, `my mouse delta x/y`, `when game pauses/resumes` (or `game is paused`), `when player <n> leaves`, `when save fails`.
  - GTA2: custom camera/drag-select, pause menu, co-op drop-in/out, save error bark. Other: RTS drag-select, twin-stick, menus, local multiplayer.
  - Today: keys/actions/wheel, mouse delta and `when mouse moves`, `player <n> leaves` / `when player <n> leaves`, and `when game pauses` / `when game resumes` exist, plus `set time scale to 0`; `when game saves/loads` exists (no fail edge). Still open: `when save fails`.
  - Built-in variables note: only `when save fails` is left, and it cannot be done with built-in variables — a save-fail result needs save-API support. Until then, `when game saves` fires on the attempt and a sheet can keep its own `my Saved` flag.
- [ ] **Crime / witness event layer (optional GTA2 sugar)** (low-medium; build on the above)
  - `when crime committed by <actor> against <actor>`, `when <actor> witnesses crime`, `when alarm raised`.
  - GTA2: one clean wanted-system hook instead of chaining kills/hit/sees/near; other: stealth/immersive sims.
  - Today: build from kill/hit attribution + `seen by`/`hears` once those exist; variables/messages for now.
  - Built-in variables note: **this task can be done with the already built-in variables and events.** A witness sees the act through `when <thing> sees me` / `when me is seen by <thing>`; a cry for help is `when me hears "crime"` from a message the victim sends (`send message "crime" to nearest Guard`). A crime is the existing `when message "damage"` or `when player n kills player m` edge; raise a `my WantedLevel` / global counter there and let `when my WantedLevel rises above <n>` fire the alarm. A single `when crime committed` word would only bundle these edges.

Already covered — do not re-implement: `stops colliding with`, `stops seeing`, `touches wall`/`me is touching wall`, `hears`, `near`/`above`, `when <thing> is destroyed` + `destroy`-raised edges, `when all enemies dead`/`all <thing> are gone`, `when player n kills player m`/`joins`/`dies`/`score changes`, `kills <type>`/`accuracy`/`time elapsed`, `aim picks a target`/`my aim target`/`my aim is a unit`, selection/groups (`selection changes`, `control group n`), `my "<name>" cooldown`/`time left`/`is ready`, buff start/end, objective completed/failed, fog reveal/hide/enter-fog, RTS order/production/research/path-blocked edges, `when any slot of grid ... is clicked`, `when row n of list ... is clicked`, dialogue `choice picked`/`dialogue ends`, `when text finishes`, `when tween ends`, `when new high score`, `when slider <thing> changes`, `when <thing> is focused`/`loses focus`.

### Design examples (proposed syntax + current workaround)

Everything in this subsection is **proposed** syntax and does not parse in the current EventManager; each item shows the valid syntax you can write today until the upgrade lands. These examples feed the checkboxes above.

#### `elif` / `switch`

**Done 2026-12-20:** the syntax in this subsection now parses and runs. `elif` chains onto the preceding `if`; the first true branch runs and the rest are skipped. `switch <value>` compares a value against `case` labels and runs only the first matching case (implicit break, no fallthrough); `otherwise` is the default. Labels can be strings or numbers.

**Proposed `elif` (GTA2 wanted tiers):**

```events
when message "bounty" arrives
  add 1 to WantedLevel
  if WantedLevel is higher than 5
    set WantedLevel to 6
    spawn ArmyTank at NearPlayer
  elif WantedLevel is higher than 3
    spawn SWATVan at NearPlayer
  elif WantedLevel is higher than 0
    spawn PoliceCar at NearPlayer
  otherwise
    play sound "evaded"
```

**Valid today** (`otherwise` + nested `if`):

```events
when message "bounty" arrives
  add 1 to WantedLevel
  if WantedLevel is higher than 5
    set WantedLevel to 6
    spawn ArmyTank at NearPlayer
  otherwise
    if WantedLevel is higher than 3
      spawn SWATVan at NearPlayer
    otherwise
      if WantedLevel is higher than 0
        spawn PoliceCar at NearPlayer
      otherwise
        play sound "evaded"
```

District choice:

```events
# proposed
if CurrentDistrict is "Downtown"
  set NextScene to "Residential"
elif CurrentDistrict is "Residential"
  set NextScene to "Industrial"
otherwise
  set NextScene to "Ending"
```

**Proposed `switch` (GTA2 radio station cycle):**

```events
when Left Shift is pressed and my RadioEnabled is true
  switch RadioStation
    case "K-JAH"
      set RadioStation to "WCTR"
      loop music "WCTR"
    case "WCTR"
      set RadioStation to "V-Rock"
      loop music "V-Rock"
    case "V-Rock"
      set RadioStation to "K-JAH"
      loop music "K-JAH"
    otherwise
      set RadioStation to "K-JAH"
      loop music "K-JAH"
```

**Valid today** (nested `otherwise`/`if`):

```events
when Left Shift is pressed and my RadioEnabled is true
  if RadioStation is "K-JAH"
    set RadioStation to "WCTR"
    loop music "WCTR"
  otherwise
    if RadioStation is "WCTR"
      set RadioStation to "V-Rock"
      loop music "V-Rock"
    otherwise
      set RadioStation to "K-JAH"
      loop music "K-JAH"
```

**Proposed numeric `switch` (wanted tier):**

```events
when WantedLevel changes
  switch WantedLevel
    case 0
      set my WantedState to "clear"
    case 1
    case 2
    case 3
      set my WantedState to "police"
    case 4
    case 5
      set my WantedState to "swat"
    case 6
      set my WantedState to "army"
```

Empty stacked `case` labels are an optional grouped-case design with no fallthrough; without that sugar, give each case its own block or `run` a shared named block.

Optional variants worth deciding when implementing: `case "a", "b"` or `case "a" or "b"` multiple labels; guard cases like `case higher than 3` if `switch` should double as `if`/`elif`; strings compare like `is` (case-insensitive), numbers numerically, `otherwise` runs once when nothing matches.

Implementation: parser/block-structure only — `EventParser.ParseBody` accepts `elif`/`switch`/`case`, AST branch nodes, `EventRuntime` executes one branch; no lexer change while they stay plain words.

#### Parameterized messages / events

**Supported now (2026-12-20):** a message pattern slot is typed. A plain `<name>` and `<name:number>` capture one number (strict: any other word fails the match, so existing `damage <amount>` sheets are unchanged). `<name:text>` captures one word as text. Literal words must match exactly (case-insensitive). An unknown type suffix (`<name:word>`) is a load error. `send message "respect Loonies 5" to Player1` sends the text; the receiver below pulls `"Loonies"` and `5` out of it.

**Text + numeric slots** — one block handles every gang instead of one per gang:

```events
# Sender: the victim/kill actor sends a single message with a name and a number
when my Health becomes 0
  send message "killed Loonies 5" to Player1
  destroy me

# Receiver: <gang:text> captures text ("Loonies"), <amount> captures the number (5)
when message "killed <gang:text> <amount>" arrives
  add my amount to Respect key my gang      # needs tables (other TODO)
  play sound "respect"
```

Without tables, use `switch`/`elif` on `my gang`:

```events
when message "killed <gang> <amount>" arrives
  if my gang is "Zaibatsu"
    add my amount to RespectZaibatsu
  elif my gang is "Loonies"
    add my amount to RespectLoonies
  otherwise
    add my amount to RespectRednecks
```

**Typed event form (done 2026-12-20, optional alternative):**

```events
send event "respect" to Player1 with gang "Loonies" and amount 5

when event "respect" arrives
  # my event_gang = "Loonies", my event_amount = 5
  add my event_amount to Respect key my event_gang
```

**Valid today: numeric captures + the sender's variable.** The sender can carry its gang as a normal variable and the receiver reads it through `other` (message triggers expose the sender actor as `other`, the same pattern as `other's damage` in `CivilianTest.events`):

```events
# Sender actor (gang member has `my Gang to "Loonies"` in when me appears)
send message "respect 5" to Player1

# Receiver
when message "respect <amount>" arrives
  if other's Gang is "Zaibatsu"
    add my amount to RespectZaibatsu
  otherwise
    if other's Gang is "Loonies"
      add my amount to RespectLoonies
    otherwise
      add my amount to RespectRednecks
```

Another workaround is one message name per value (`send message "killed Loonies" to Player1` plus separate `when message "killed Loonies" arrives` blocks).

Implementation (text slots, done 2026-12-20): `MessagePattern.cs` reads a slot as `<name>`, `<name:number>` or `<name:text>` and returns typed captures (`List<KeyValuePair<string, ValueBox>>`); a number slot is strict, a text slot takes one word. `EventParser.ValidateTrigger` calls `MessagePattern.Validate` so an unknown type suffix fails at load. `EventRuntime.Extras.cs` `WriteMessageCaptures` writes `my <slot>` as text or number and sets `my DamageTaken` to the last number slot only (not written when the pattern has no number slot). `EventContext` reads already handle text/number locals and the save format is unchanged.

Implementation (typed event form, done 2026-12-20): `send event "<name>" [to <target>] [with <field> <value> and ...]` is an action (`Actions.cs`: `ActionVerb.SendEvent`, `ActionSpec.EventFields`, `ReadSendEvent`); `to` takes the same targets as `send message` and no `to` broadcasts. Each field value is read when sent. The signal carries the fields (`PushSignal.EventFields`) and `when event "<name>" arrives` (`TriggerKind.EventArrives`) matches by name without case; `EventRuntime.Extras.cs` `WriteEventFields` writes `my event_<field>` on the receiving sheet before the body runs. No save format change.

#### Parameterized subroutines

Today named blocks exist (`== name ==` + `run "name"`), execute inline in the caller's sheet context, and take no arguments or return values (`EventRuntime.Statements.cs:348-370`; `Ast.cs:12-22`). `include "<file>"` splices shared blocks/events across sheets but still has no parameters.

**Proposed: parameters in the block header, args at the call:**

```events
# Definition — parameters are block-local values (names declared after `with`)
== award respect with gang and amount ==
  if my gang is "Zaibatsu"
    add my amount to RespectZaibatsu
  elif my gang is "Loonies"
    add my amount to RespectLoonies
  otherwise
    add my amount to RespectRednecks
  play sound "respect"

# Caller — one line, no scratch globals
when objective "delivery" is completed
  run "award respect" with "Zaibatsu" and 5
```

**Proposed: optional return value:**

```events
== bonus score for multiplier ==
  return 500 * my multiplier

when objective "delivery" is completed
  set my Bonus to run "bonus score for" with my Multiplier
  add my Bonus to Score
```

Design points to settle:
- Caller's own `my gang`/`my amount` must be restored after the call (a call frame or parameter namespace); nested/recursive calls get their own frames; a `wait` inside a block suspends the frame rather than losing the parameters (store the frame on `PendingRun`, `EventRuntime.Statements.cs:72-74`).
- Missing/extra arguments become a load-time error once block headers are known; `NamedBlockAudit.cs` grows arity/signature checks and keeps the recursion depth cap of 64.
- Arguments reuse normal text/number values (including expressions/globals), like actions do.

**Valid today: inputs/outputs through `my` variables or globals.** Named blocks run inline in the calling sheet's context, so the caller sets `my` variables first and the block reads them; results come back through a variable the block sets:

```events
when objective "delivery" is completed
  set my RewardGang to "Zaibatsu"
  set my RewardAmount to 5
  run "award respect"
  add my LastReward to Score

== award respect ==
  set my LastReward to 0
  if my RewardGang is "Zaibatsu"
    add my RewardAmount to RespectZaibatsu
    set my LastReward to 500
  otherwise
    if my RewardGang is "Loonies"
      add my RewardAmount to RespectLoonies
      set my LastReward to 300
    otherwise
      add my RewardAmount to RespectRednecks
      set my LastReward to 100
  play sound "respect"
```

Caveats of the workaround: caller and callee share the same `my` locals, so a nested call or a `wait` can clobber inputs unless each call site uses distinct names (or `set local` scratch); `run` cycles are stopped by the depth cap and warned at load by `NamedBlockAudit`; blocks with no `run` target are reported unreachable.

Implementation (done 2026-12-20): `Ast.cs` — `NamedBlock` holds name + parameter names + body, `RunBlockNode` gains argument expressions, `ReturnNode` added; `Parser/Values.cs` — `RunValues` reads `run "name" [with v1 and v2]` as a call (statement) or a `RunValue` node (value form, in set lines, conditions and triggers); `EventParser.cs` — parses `== name with a and b ==`, `run ... with ...`, `return <value>` (with arithmetic) and calls `NamedBlockAudit.Validate` at the end of a parse (arity per call, `return` only inside a block); `EventRuntime.Statements.cs` — on a call, evaluates arguments, binds them in the `set local` scratch (saved/restored around the call; the scratch rides `PendingRun` across a `wait`), runs the body, and for a value-form call returns the `return` value or 0 (`EvaluateRunBlock`); wait/stop inside a value call warns once and gives 0. No lexer change was needed — `with`, `and`, `return` are ordinary words.

#### Triggers and conditions

The syntax in this part was **proposed** when written; some of it now parses (dwell triggers, exit edges, threshold crossings, state timing and vehicle triggers are done), and each block keeps the older workaround below it. All proposed triggers accept the usual `and <condition>` clause and `state <name>` gate unless noted.

**Exit edges and dwell (zones, markers, shadow):**

```events
# proposed
when me stops touching Water
when me leaves any Garage              # tagged trigger volume
when me stops overlapping Enemy
when me is no longer near Payphone_Green1 by 2
when me stays near Payphone_Green1 by 2 for 3 seconds
when WantedLevel is 0 for 10 seconds
```

```events
# valid today: enter edge + timer poll + counter for dwell
when me is near Payphone_Green1 by 2
  unless my AtPayphone is true
    set my AtPayphone to true
    set my PayphoneTicks to 0

when every 1 seconds
  if me is near Payphone_Green1 by 2
    add 1 to my PayphoneTicks
    if my PayphoneTicks is 3
      set objective "pickup" to "Wait by the green payphone"
  otherwise
    set my AtPayphone to false
    set my PayphoneTicks to 0
```

(For leave edges the same pattern uses `when every 0.2 seconds` + `unless me is near X` to fire once on the exit; there is no `me is touching <thing>`-style stop-touch trigger yet.)

**Generic threshold crossings:**

```events
# proposed — first tick the variable passes the bound, not exact-value arrival
when WantedLevel rises above 0
when RespectZaibatsu falls below -30
when my FrenzyTimer falls below 10
when Score crosses TargetScore
```

```events
# valid today: exact-value `becomes` only works when the value lands on the bound
when WantedLevel changes
  if WantedLevel is higher than 0
    unless my CopsCalled is true
      set my CopsCalled to true
      spawn PoliceCar at NearPlayer

when WantedLevel becomes 0
  set my CopsCalled to false
```

**Kills, hits, shields and armor:**

```events
# proposed
when me kills Loonie                    # other = victim; my killer/last hitter added
when me is killed by PoliceCar          # other = killer
when me is hit by Player1 with fire
when my Shield breaks
when my Armor breaks
when my Health becomes full
when me fires                            # a shot left this actor (AI hearing / stealth)
```

```events
# valid today: victim reports its death; damage message carries amount + attacker
when my Health becomes 0
  send message "loonie killed" to Player1
  destroy me

when message "damage <amount>" arrives
  unless my Invulnerable is true
    add -my DamageTaken to Health
    if other has tag Fire
      play sound "burn"
```

Player-vs-player attribution already has `when player 1 kills player 2`; bullets expose `my shooter`. A shared `my last hitter`/`my killer` read for all actors is the main runtime addition.

**State exit and state time:**

```events
# proposed
when state changes                       # my previous state read
when state leaves chase
when state is search for 4 seconds
if my state time is higher than 10
```

```events
# valid today: entry edges only; poll my state in the block or on a timer
when state is chase
  set my SearchTicks to 0

when every 1 seconds state chase
  add 1 to my SearchTicks
  if my SearchTicks is higher than 5
    set state search
```

**Impact, landing, speed and position values:**

```events
# proposed triggers / values
when me lands                             # my FallDistance, my FallSpeed
when me crashes into Car at speed 5       # my impact speed
if my speed is higher than 8
if distance to Player is lower than 4
if me is behind Player
if me is facing Player
if me is in area ZoneGarage
when me enters water
```

```events
# valid today: distance/position are not sheet values; track height or speed manually
when me is on ground
  ...                                     # no fall distance; monitor Y in C# or a script

when me collides with Car
  ...                                     # no impact speed; collide edge only
```

**Observer-side perception and sound source:**

```events
# proposed
when me is seen by Police                 # observer sheet or HUD sheet
when me hears "gunshot" from Player1      # other = sound source actor
when me makes noise                       # my noise level value; stealth
if me is in shadow
if me is in light
when crime committed by Player1 against Pedestrian
when Pedestrian witnesses crime
when alarm raised
```

```events
# valid today: observer's own sheet does the looking; gunshot source travels via other/global
when me sees Player by 8 state patrol
  set state chase

when me hears "gunshot" by 12
  set state investigate
  # no source actor is bound; use a global/custom message set by the shooter
```

**Vehicles (details in GTA2 §7 and the vehicle TODO above):**

```events
# proposed
when me enters vehicle
when me exits vehicle
when my vehicle is destroyed
when driver is Player1
if me is in vehicle
if me is driving
if my vehicle speed is higher than 15
if my fuel is lower than 10
```

```events
# valid today: placeholder flag only; no real vehicle words exist yet
when me is near FuroreGT by 2
  set my InVehicle to true
```

**Spatial queries, zones, objectives, UI, world and teams:**

```events
# proposed
if objective "delivery" is pending
when objective "delivery" is staged
when slider MusicSlider changes
when toggle InvertLook changes
when choice DifficultyDropdown changes
when day starts
when night falls
when weather changes
if weather is "rain"
if player 1 is on team "Red"
if me is allied with other
if me is hostile to other
when game pauses
when game resumes
when player 2 leaves
when save fails
```

```events
# valid today: objectives are ordinary globals (0 pending, 1 complete, 2 failed)
if ObjectiveDeliveryState is 0
  play sound "pending"
```

Existing equivalents for the remaining items: objectives read `Objective_<id>_State` / `Objective_<id>_Text` globals (for id `delivery`, the globals are `Objective_delivery_State` / `Objective_delivery_Text`; check the exact written name — the objective words match ignoring case/spaces/punctuation); teams use `my Gang` / `other's Gang` or `other has tag Ally`; pause uses `set time scale to 0`; save feedback uses `when game saves` / `when game loads` (no fail edge); day/night and weather have no engine clock in Misty 0.5.3 (see the engine/API-blocked list).

Implementation notes for this group:
- New triggers/conditions still need only `WordRegistry.cs` rows + parser shape branches + `TriggerKind`/`ConditionKind` + runtime polling/push; no lexer change for word forms.
- Threshold crossings and state changes need poll maintenance in `EventRuntime.TriggerPoll.cs` (edge memory per sheet/trigger) and must survive `save game`/`load game` reload (re-baseline on load, like `becomes`/`changes` already do).
- Dwell and state-time need a timer stamp per trigger/sheet; clear it on state change, death, or scene reload.
- Kill/hit attribution needs last-hitter data on the victim (extend the player-kill tracker to every actor and enemy type) and reads like `my killer` / `my previous state`.
- Position/speed/impact values read from `Transform`/`Rigidbody` in `EventContext.ReadMy`/`ReadValue`; impact speed and fall distance come from the collision/jump bookkeeping in `EventRuntime.Body.cs` and the collider relay.
- Observer-side `seen by`/`hears from` reuse the existing `sees` raycast and sound-bus push (`PushSignal`); expose the source actor as `other` on hearing.
- UI change triggers need `Slider.onValueChanged`/`Toggle.onValueChanged` (or polling) in the UI runtime, mirroring `when <thing> text changes`.
- Zone/area helpers can start from tagged colliders (`touches any <tag>`) and add exit overlay tracking; water needs an engine-surface/underwater probe if a real volume is wanted.

### Engine/API-blocked (not EventManager language work; revisit when Misty grows the API)

- [ ] **Networking / transport** — Misty 0.5.3 `MistyEngine.cs` has no `NetworkBehaviour`, socket or RPC API; only local 2-player slots exist.
- [ ] **Video playback** — no `VideoPlayer`/VideoTexture/streaming video API; GTA 2's live-action intro is blocked (use an in-engine cutscene).
- [ ] **UI beyond scene-authored components** — no `Canvas`, `RectTransform`/layout, UI creation from C#, per-control focus/activate, pointer hover/tooltips (and true UI pointer drag events — the 2-D inventory grid drag works by polling projected slot boxes, task 68), runtime sprite/texture setter, or `Camera.targetTexture`/viewport rect (screen-space minimap).
- [ ] **Weather / day-night / atmosphere** — no rain/weather system, atmospheric fog volume or day/night clock; use custom C# + scene-authored lights/particles.
- [ ] **Audio mixer** — no audio mixer assets/buses; the runtime owns volume levels. Runtime audio clips are supported since Misty 0.5.4 (task 78: `AudioClip`, `PlayClipAtPoint`, `PlayOneShot`, `AudioSource.clip`, `Resources.LoadAudioClip`); music and voice still need a scene `AudioSource` as the player, and a missing clip file falls back to a bank actor.
- [ ] **Animator clip events / legacy clip-event sheet bridge** — legacy `Animation` clip events reach C# methods by name, but there is no Animator clip-event list and no EventManager sheet bridge; authored percentage markers (`hits "<marker>" at <n>%`) are the shipped path.
- [ ] **Runtime object creation** — no static `new GameObject` / `AddComponent` hierarchy building from sheets/C# scripts; scene templates + `spawn` are the route.

### Already supported — do not re-implement

- Numeric helpers: `clamp`, `min`, `max`, `round`, `floor`, `ceil`, `abs`, `N% of <value>`; health/mana auto-clamp and resistance 0..100 clamp.
- Math: `set` with up to 3 operators (`+ - * /`); `add`, `deduct`, `increase`; comparisons `is` / `is not` / `is higher than` / `is lower than` / `is greater than` / `is less than`; `if` / `unless` / `elif` / `otherwise`; `switch <value>` with `case <label>` blocks (lowered to `if`/`elif`/`otherwise`); trigger `and` extra conditions; `becomes` / `changes` edges.
- Flow: `wait` (with random ranges), `when every <n|value> seconds`, `put "<name>" on cooldown for <s> seconds` + `when "<name>" is ready`, `repeat <n> times`, `repeat while`, `repeat for each <thing>`, `set local`, top-of-file `var`/`const`, named blocks `run "<name>"`, `include "<file>"`.
- State/data: sheet states (`set state`, `when state is`, `state <name>` gate), messages with numeric and text pattern captures (`<slot>`, `<slot:number>`, `<slot:text>`), random pick values (`random 1 to 4`, `random from "a, b"`, `random row in "<table>" weighted by "Weight"`), `my` locals + shared globals, `*.events` data tables + `field ... of ... in ...`, enemy types, objectives, inventory/bag/grid/vendor/crafting/skills/research, dialogue trees, save/load/checkpoint/slots, scene loads/additive/unload, local 2-player slots, dialogue/trading/crafting systems.
- World/feedback: movement/wander/goto/NavMesh/steering, `sees`/`hears`/stealth/security-camera cone, damage/health/armor/shield/resistances, projectiles (`spawn`/`bounce`/`explode`/`damage area`), particles/lights/tweens, audio bank actors + music words, animation/parameters/markers, UI labels/buttons/sliders/progress/image swaps/focus navigation, selection/groups/fog of war/world-space minimap, camera rigs.

### Extension touchpoints (where a new word lands)

| Layer | File(s) | Notes |
|---|---|---|
| Lexer | `Parser/EventLexer.cs` | **Only needed for new token syntax** (`[` `]` `(` `)` `->`/`→`, comparison symbols, escapes). Normal words like `enter` already lex as `TokenType.Word`. |
| Registry | `Parser/WordRegistry.cs` | Add `WordEntry` rows (trigger/action/condition/value/structural); `ActionWords`, `TriggerShapes` and `ConditionMarks` derive from it, and docs `doc/` are generated from it. |
| Parser | `Parser/EventParser.cs` | Trigger shape special cases; body statement dispatch/shapes (`set`/`add`/new verbs); `repeat`/`if`/`otherwise` grammar; `ValueNode`/`ValueBox` parsing. |
| Triggers | `Triggers.cs`, `TriggerTypes.cs`, `EventRuntime.TriggerPoll.cs`, push raisers | `TriggerKind` enum, `TriggerDescriptor`, classifier branch, polling/push edge. |
| Actions | `Actions.cs` (`ActionVerb` enum, `ActionSpec`, `Actions.Parse`), `EventRuntime.Execute.cs` + runtime managers | Parse shape, execution switch, state. |
| Conditions | `Conditions.cs` (`ConditionKind`, parse branch, evaluator) | Condition kind + word grammar + evaluation. |
| Save/state | `SaveFile.cs`, `SaveSnapshot.cs`, `EventRuntime.Save.cs` | Any new variable/collection or persistent runtime state needs save round-trip support. |
| Tests/docs | `GameFiles/*.events`, harness tests, `doc/` generation, `WordRegistry` rows | Add a test sheet and tick the checkbox above when parsed/executed; Play-mode verification is tracked separately. |

## TK ↔ EventManager Correspondences Key

| TK feature | Misty EventManager equivalent | Events syntax |
|---|---|---|
| **8-dir Movement** | `move forward/back/left/right speed <m/s>` (metres), `wander`, `goto` | `when W is held`<br>`  move forward speed 1`<br>`  loop anim "Walk"` |
| **Rotation** | First-person: `EventSheet.FirstPerson` checkbox + `lock cursor` + look words; snap: `look at <thing>`; continuous: `face <thing>` | `when game starts`<br>`  set look sensitivity to 0.12`<br>`  lock cursor` — `set LookAtMouse to 1` has no effect |
| **Enemy AI States** | `set state <name>`, `when state is <name>`, `state <name>` gate, `goto random`, `wander`, `still`, `face` | `when me appears`<br>`  set state patrol`<br>`when me sees Player by 8 state patrol`<br>`  set state chase`<br>`  goto Player speed my ChaseSpeed facing forward` |
| **Line-of-sight** | `sees <thing> by <dist>` / `stops seeing <thing>`; `hears "<name>" by <dist>`; camera cone for FOV | `when me sees Player by 8`<br>`  set state chase`<br>`  loop anim "Run"`<br>`  goto Player` |
| **Shooting** | `when Mouse 0 is pressed`; `spawn Bullet at me offset 0.6`; `play sound "shot"`; ammo words | `when Mouse 0 is pressed`<br>`  spawn Bullet at me offset 0.6`<br>`  play sound "shot"`<br>`  add -1 to ammo my Weapon` |
| **Global State** | One shared `EventVariables` store across all sheets; globals are `CapitalizedName` (no special `Game.events` sheet required) | `when game starts`<br>`  set Score to 0`<br>`  set Lives to 3` |
| **Physics Movement** | `CharacterController`/`Rigidbody` automatic; `UsePhysicsMovement` unused — no directive syntax | `move forward speed 1` with a `CharacterController` on the actor (do **not** write `[UsePhysicsMovement]`) |
| **Waypoints** | `goto random Waypoint [speed my Speed] [facing forward]` + `when me arrives at Waypoint` | `when state is patrol`<br>`  goto random Waypoint speed my Speed facing forward`<br>`when me arrives at Waypoint state patrol`<br>`  wait random 0.5 to 2 seconds`<br>`  set state patrol` |
| **Animation Control** | `loop anim` / `play anim` / `stop anim` / `set anim speed`, `when anim ... starts/ends/reaches/hits` | `loop anim "Walk"` / `play anim "Attack"` / `when anim "Attack" ends` |
| **Distance Checks** | `when me is near <thing> by <dist>` (metres); real hit via `damage <thing> by <n>` | `when me is near Player by 1.5`<br>`  play anim "Attack"`<br>`  damage Player by 1` |
| **Hurt/Invulnerability** | health/damage system + `my Invulnerable` variable + `hide/show` + `Lives` | `when message "damage <amount>" arrives`<br>`  unless my Invulnerable is true`<br>`    add -my DamageTaken to Health`<br>`    play sound "hurt"`<br>`    set my Invulnerable to true`<br>`    hide me`<br>`    wait 1 seconds`<br>`    show me`<br>`    set my Invulnerable to false` |

---

## TK Game Architecture (Reference)

The original TK game (SDL/C++) consists of these core subsystems:

1. **Character Movement** (`CPlayer`, `CCharacter`) — 8-directional with collision maps (Misty: `move`/`wander`/`goto` over `CharacterController`/`Rigidbody`, metres).
2. **Enemy AI** (`CEnemy`) — states: Wander, Assault, Still; Patrol -> Chase -> Attack (Misty: `state`/`when state is`/`state <name>` gate + `goto random`/`wander`/`face`/`sees`/`hears`).
3. **Game States** (`CGameState`) — level progression, co-op/deathmatch, statistics (Misty: shared globals + `Player<n> Score/Lives/Kills` + local 2-player slots; scenes for levels).
4. **Weapons & Ammo** (`CBullet`, `CWeaponBase`) — multiple types, ammo, reloading (Misty: `WeaponData.events`, `set weapon`, `set/add ammo`, `reload`, bullet sheets, `damage`).
5. **Rendering** (`CGraphics`, `CGameDrawManager`) — sprite-based 2D, animation frames (Misty: scene meshes/UI image children/`Sprite_<name>`, `Animator`/`Animation`).
6. **Audio** (`CSoundPlayer`) — sound effect management (Misty: sound-bank `AudioSource` actors, `play sound`/`play music`/`loop music`, `when me hears`).
7. **Level Data** (`CLevel`) — tile-based format, collision, line-of-sight (Misty: scenes, colliders, `Physics`, `sees` raycast, terrain marks/fog of war words).

This document is the working guide for porting GTA 2 mechanics to the **Misty Engine 0.5.3 EventManager port**. Every snippet above targets words verified in the EventManager parser/registry unless marked **EXTEND** or **BLOCKED**.
