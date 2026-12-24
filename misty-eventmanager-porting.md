# Porting the Flax EventManager to Misty

This document records how the Flax **EventManager** was ported to Misty 0.5.4. It
covers the API mapping, word coverage, architecture, caveats, and what is still
open. It is written from the port backlog in `tasks.md` §62 (2026-12-12), so it
describes the port as it stands and not the 2026 MVP.

The truth for any single word is `My project/Assets/EventManager/Parser/WordRegistry.cs`
(506 rows, each with its caveats) and the generated pages under `doc/`
(`doc/index.html` links the category pages). The truth for
what is missing is `tasks.md` §62d–§62j.

## 1. Flax → Misty API mapping

| Flax | Misty (this port) |
|---|---|
| `Actor` | `GameObject` (Misty) |
| `FlaxWorld` / `IEventWorld` impl | `MistyWorld : IEventWorld` (+ `NullEventWorld` for headless) |
| `Actor.name` | `GameObject.name` |
| `Actor.transform.position` | `Transform.position` |
| `Actor.transform.Rotate/LookAt` | `Transform.Rotate/LookAt` |
| `Actor.transform.localScale` | `Transform.localScale` |
| `Object.FindObjectsOfType<T>()` | `Misty.Object.FindObjectsOfType<T>()` |
| `GameObject.Find(name)` | `GameObject.Find(name)` (active objects only) |
| `GameObject.FindGameObjectsWithTag` | `GameObject.FindGameObjectsWithTag` |
| `Physics.Raycast` | `Physics.Raycast` |
| Actor collider's `PhysicalMaterial` surface tag | `Collider.sharedPhysicMaterial` / `PhysicMaterial.name` (the `.physicmat` asset file name; `when me touches <material>` matches it, alongside the actor name) |
| `Rigidbody.velocity` | `Rigidbody.velocity` |
| `Input.GetKey(KeyCode)` | `Input.GetKey(KeyCode)`, plus gamepad buttons and sticks (`PlayerInput`; buttons are data rows `Player<n> <Action>Button` beside the key ones) |
| `Object.Instantiate` / `Object.Destroy` | `Misty.Object.Instantiate` / `Misty.Object.Destroy` |
| Prefab path (`Content.Load<Prefab>`) | **absent** — a scene template actor named after the prefab is cloned |
| `AudioClip` at run time | `Resources.LoadAudioClip` / `Resources.Load<AudioClip>`, `AudioClip` name/length, `AudioSource.clip`, `PlayOneShot`, static `PlayClipAtPoint(clip, position, volume, pitch)` (loose names resolved by `AudioClips.cs`; a name with no clip file still falls back to a bank actor; music/voice still need a bank `AudioSource` actor as the player) |
| Audio mix asset / buses | **absent** — `AudioMix.cs` is the mixer and the runtime sets each source's volume |
| Sprite / texture at run time | **absent** — UI art is a hidden child actor named `Sprite_<name>` (`UiSprites.cs`) |
| `Canvas` / `RectTransform` | **absent** — `Text`, `Image`, `Button` and `Slider` sit on ordinary GameObjects |
| Animation Events | **absent** — a marker's time is authored on the play (`hits "<marker>" at <n>%`) |
| `Application.persistentDataPath` | **absent** — GameFiles are found by walking up from base/CWD/assembly dir |

## 2. Word coverage

The runtime runs **132 action verbs**, **103 trigger kinds** and **72 condition
kinds**. They cover the Flax vocabulary of these areas:

- **Movement and body:** `move`, `stop moving`, `still`, `wander`, `goto` (nav
  mesh with a straight-line fallback), `teleport`, `face`, `look at`, `turn`,
  `climb`, `fly`, `grab`/`throw`, `push`, `altitude`, formations, terrain gates.
- **Combat:** `damage`/`damage area` (typed hit: resist, armour, shield, health),
  `aim`/`cancel aim`, `shoot`, weapons and bullet stamps, `bounce`, `explode`,
  buffs, spells, skills, tech, `heal`, floating damage numbers.
- **RTS:** selection (click, box, group, hover), orders and queues, resources,
  construction, production, research, players and scores, fog of war (model and
  drawn plates), terrain map, minimap (world-space panel, click-to-pan, text
  mode), lift-off and landing.
- **Items and economy:** loot tables, item bases, affixes and runewords, bags and
  grid inventory, equipment, recipes, vendors, shops, checkpoints, quests and
  objectives.
- **UI:** text and typewriter reveal, buttons, sliders, progress and fills,
  colours, image swap through `Sprite_<name>` children, portraits, cursors,
  lists and their rows, dialogue choices, backlog rows.
- **Dialogue:** `.dialog` files with speaker, portrait, voice, choices, backlog
  history, `clear dialogue`, and a load-time audit.
- **Audio:** `play sound`, `play music`/`loop music` (+ `random from`), step
  sounds (a material variable can list clips; one is picked at random with pitch and
  volume variation), the music mix (fades, duck, three volume levels), `@voice`;
  sound files load at run time from `Assets/` (section 78 of `tasks.md`).
- **Camera:** follow, look-at, snap, switch, free pan, zoom, edge and key pan,
  framing, camera-relative movement, shake.
- **Animation:** `play anim`/`loop anim` with authored length, `ends`, `reaches`,
  `hits`, upper-body slot, and a data-driven marker; controller parameters with
  `set anim float|integer|bool|trigger "<name>" …` and the read
  `my anim "<name>" is <value>`.
- **Session:** saves and loads (actors, bags, quests, checkpoints, overlays,
  scene name), `load scene`/`restart scene`, levels and statistics, timers and
  cooldowns, the in-game self-test, tweens, messages and patterns.

**What a word does not do yet** is written in its registry row. Two groups are
missing on purpose: the UI hit-test rules (ported, but nothing calls them) and
scale pathfinding (§62f —
the first-person look, the aug energy, the debug sight overlay, the stealth
sighting, the security camera's cone, the vent crawl, the axis freeze, the
asset-name keys, the live `by …` reach, the numbered spawn names, `set game
file` and the key store are ported) and the words that
need an engine API Misty does not expose (§62h — real keyboard focus, Canvas
hover and tooltips, dynamic icons, `stop anim`, root motion, `set anim speed`).
Pointer drag-and-drop of the 2-D inventory grid works without that API by
polling projected slot boxes (task 68). The animator parameter words (§62e) do call
`Animator.SetFloat`/`GetFloat`/`SetInteger`/`GetBool`/`SetBool`/`SetTrigger`,
but no shipped controller authors a parameter, so none has been driven yet; an
unknown parameter name warns once. Engine state queries, `speed`, root motion
and a legacy `Animation` component with events are in upstream Misty PR #25
(open, not merged), so nothing is written against them.

## 3. Architecture

- **Parser reuse.** The Flax `Parser/` layer (Lexer, `EventParser`, `WordRegistry`,
  AST, `Values`, `ValueBox`, `ValueEvaluator`, `EventVariables`, `EventFiles`,
  `Token`, `Expressions`, `SystemStubs`, plus the dialogue-file parser and
  program) is copied in, with `SystemStubs` providing what the preview lacks.
  `.events` files parse to a program; `.dialog` files parse to a dialogue
  program.
- **One runtime, split by area.** `EventRuntime` is a partial class across 40
  files (`EventRuntime.Audio.cs`, `EventRuntime.Save.cs`,
  `EventRuntime.Minimap.cs`, …). The core tick is in `EventRuntime.cs`: snapshot
  → clear `FiredThisTick` → apply a pending load → resume waits → drain pushes →
  poll triggers. `EventRuntime.Execute.cs` runs one action;
  `EventRuntime.Statements.cs` runs one parsed statement; `RunEvent`/`RunBody`
  handle `if`/`unless`/`otherwise`, `wait` and `stop this event`.
  `SheetInstance` holds one sheet's state (variables, triggers, push queue,
  waits, anim play, watch state).
- **Engine-free model classes.** The Flax `Runtime/` rules that do not touch the
  engine are ported as their own classes in namespace `Game` and tested without
  a scene:   `AudioClips`, `AudioMix`, `Buffs`, `CameraState`/`CameraShake`/`CameraFollow`,
  `CombatHit`/`DamageTypes`, `ConstructionManager`, `DialogueRunner`/
  `DialogueAudit`, `FogOfWar`/`FogDraw`, `GridInventory`, `ItemAffixes`, `Loot`,
  `Minimap`, `OrderManager`, `PlayerInput`, `ProductionManager`, `Quests`,
  `SelectionBoxes`, `SelfTest`, `TerrainMap`, `Tweens`, `UiSprites`,
  `VoiceChannel` and more. The bridge calls them; they call nothing back.
- **Bridge.** All world access goes through `IEventWorld`; `MistyWorld`
  implements it over `Misty.*`, and `NullEventWorld` gives the harness a
  headless default. `KeyNames` maps sheet key names to `KeyCode`.
- **Loading.** `EventManager` (singleton, `DontDestroyOnLoad`) scans
  `GameFiles/*.events` and `*.dialog`, binds each `EventSheet` to a program by its
  `EventFile` field, and hot-reloads a changed file (keep variables, reset
  triggers). Data files such as `ItemData.events` and `WeaponData.events` load
  by name before the first tick.
- **Two checks, not one.** `Tools/EventHarness` drives the parser and every
  engine-free class and prints `ALL OK` (1430 checks); `Tools/SheetSweep` parses every
  shipped sheet and dialogue (123 sheets, 859 action lines, 210 conditions) and
  reports unreadable lines, unknown enemy types, unset states and dialogue-audit
  findings.

## 4. Caveats

- **Audio clip loading is real; other assets are still scene content.** Misty 0.5.4
  loads sound files with `Resources.LoadAudioClip` / `Resources.Load<AudioClip>`:
  `play sound` and `play step sound` play a clip with `PlayClipAtPoint` or
  `PlayOneShot` without a prepared source, and a missing clip file falls back to a
  sound-bank actor named after it. `play music` and `@voice` still need a bank
  `AudioSource` actor as the player, and the clip file of that name is assigned to
  `AudioSource.clip` when one exists. A UI image is a hidden child actor named
  `Sprite_<name>` under its box. A prefab is a template actor in the scene. A
  missing one warns once and the line does nothing.
- **No mixer.** `AudioMix.cs` keeps the master, music and sound levels, the fade
  ramp and the duck; the runtime writes the volume onto each source it plays.
- **No Canvas or RectTransform in the C# API.** `Text`, `Image`, `Button` and
  `Slider` are components on ordinary GameObjects, so there is no layout, no
  anchoring and no clipping. UI hover and tooltips are 3-D raycast only; real
  keyboard focus and navigation wait for an engine API (`tasks.md` §62h).
  Inventory drag-and-drop polls projected slot boxes instead (task 68).
- **No Animator clip-event list.** `when anim "<name>" ends`/`reaches <n>%` poll
  `GetCurrentAnimatorStateInfo` (legacy `Animation` clips: `IsPlaying`/`time`, with a
  sheet `length` for percentages); `hits "<marker>"` times the authored marker
  percentage against that progress. `play anim` prefers an `Animator` and falls back
  to a legacy `Animation` clip; `stop anim`, `set anim speed`, and root motion run
  on the chosen backend.
- **Units.** Flax works in centimetres and Misty in metres: authored Flax
  distances and speeds divide by 100 (150 cm → 1.5 m).
- **Path base.** `persistentDataPath` is missing, so GameFiles are located from
  `AppContext.BaseDirectory`, the CWD and the assembly directory. Run from the
  project root; the editor does.
- **Key names.** Flax sheet names (`left shift`, `space`, `mouse 0`, …) go
  through `KeyNames.TryNormalize`; an unknown name warns once and reads as not
  held.
- **Two-player input.** A pad button has an engine edge; a stick direction does
  not, so `PadEdgeTracker` makes the first tick past half way the edge.
- **Re-Play.** `EventManager` is `DontDestroyOnLoad`; a fresh instance takes over
  from a stale one and the runtime skips destroyed actors, so stop→Play is stable.
- **Scenes name themselves.** Misty has no active-scene query, so the
  `EventManager.SceneName` field names the scene for `restart scene` and for a
  save. A scene that leaves it empty saves no level name.

## 5. What is still open

- **§62d — UI extras:** complete in code. `focus`/`unfocus` and
  `navigate up/down/left/right` ship: a selectable control takes the engine's
  real selection, anything else is the logical focus, and both answer the focus
  triggers and condition. `navigate` is called by a sheet, not polled, and ranks
  controls by their projected centre and scale because Misty has no layout
  rectangle. `Assets/Scenes/FocusTest.scene` is the Play scene for both slices. A
  per-control focus read and `ActivateInputField` are still missing (§62h); no
  menu has been navigated in Play yet.
- **§62e — animator parameters:** the anim words' timing rule is closed (§30: the four anim
  triggers stay timers over the authored `length` and marker percentage, and no comment, row or
  doc now claims engine-state timing). The parameter verbs, the read and the name check are
  in (`58a`/`58b`/`58c`), and `Assets/anim/AnimParamTest.controller` now
  declares `Speed`/`Grounded`/`AnimLayer`/`Attack` with a blend tree, so the
  check runs against real declarations. The check stays project-wide: a name
  passes when any controller under `Assets/anim` declares it, because the C#
  `Animator` cannot name the controller an actor uses. `stop anim`, `set anim
  speed`, root motion and engine-state animation timing wait for upstream PR
  #25 (open) to merge into the engine build.
- **§62f — whole subsystems:** scale pathfinding (`Separation`, `Steering`,
  200+ units) and the UI hit-test/tooltip rules (ported and tested, but nothing
  calls them). The cursor art, the camera peek and focus navigation are in;
  `ICosmeticControl` needed no port and clip Animation Events moved to §62h.
- **§62h — engine-API-blocked:** a per-control focus read (`focus` covers the rest),
  Canvas hover and tooltips,
  dynamic icons, `stop anim`/root motion/parameter
  enumeration, a screen-space minimap panel.
- **§62i — content and verification debt:** the Flax `GameFiles/` sheets not yet
  copied (FPS, platformer, RPG, RTS examples), RTS Task 25 enemy AI and Task 31
  flow fields, the Flax test suite, and the Play-mode pass that most slices still
  owe. Everything is compile-and-harness verified; only a Play run can check the
  feel of the camera, the drawn selection boxes, the fog plates, the minimap
  panel and the sound.
