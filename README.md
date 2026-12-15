# Misty EventManager

A Misty 0.5.0 port of the Flax **EventManager** — a data-driven event system
where game logic lives in plain-text `.events` files instead of code. The Flax
parser is reused, and a runtime drives sheets (per-actor event programs) through
triggers, conditions and actions. The port covers the whole Flax vocabulary
(combat, RTS, items, dialogue, saves, camera, minimap) except the pieces listed
under **Known gaps**; `misty-eventmanager-porting.md` is the map and `tasks.md`
§62 is what is still open.

## Requirements

- **Misty Engine 0.5.0** (C# scripting preview build).
- **.NET SDK 10** (the Misty C# preview compiles against it).

## Open & run

1. Open `My project` in Misty Hub.
2. Open `Assets/Scenes/Main.scene` (or `Test.scene`).
3. Press **Play**.

The `Game` object carries `EventManager` + `ManagerProbe`; `Player` and `Enemy`
carry `EventSheet` components whose `EventFile` points at `Player` / `Enemy`.
`EventManager` loads every `*.events` in `Assets/EventManager/GameFiles` and
binds each sheet to the program whose file name matches its `EventFile`.

Console on start:

```
EventManager: loaded <N> program(s)
ManagerProbe: programs=<N> sheets=2
```

## Word list (a quick look)

The full list is `doc/index.html`, generated from
`Parser/WordRegistry.cs` (506 rows, each with its caveats) by
`Tools/KeywordsGenerator` — regenerate with
`dotnet run --project "My project/Tools/KeywordsGenerator"` from the repo root,
and do not edit the pages under `doc/` by hand. A sheet can say 132
action verbs, 103 trigger kinds and 72 condition kinds; the tables below are the
common shapes only.

### Triggers (`when …`)

| Sheet line | Fires when |
|---|---|
| `when scene starts` | the scene begins |
| `when game starts` | the session begins (once) |
| `when me appears` | this sheet registers |
| `when <key> is pressed` / `is released` | the key edge |
| `when <key> is held` | the key is down (polled) |
| `when every <n> seconds` | the timer elapses |
| `when message "<name>" arrives` | a sheet sends that message |
| `when <var> becomes <value>` | the variable reaches the value |
| `when <var> changes` | the variable changes |
| `when slider <thing> changes` | the named Slider's value changes |
| `when <subject> is near <thing> [by <dist>]` | enter edge at that distance |
| `when <subject> sees <thing> [by <dist>]` | enter edge with clear line-of-sight (≤8 m) |
| `when text [of <thing>] finishes` | a `type text` reveal completes |
| `when path blocked` | the NavMeshAgent's path is invalid |
| `when "<name>" is done` | a named AudioSource stops playing |
| `when <thing> is clicked` | a left-click on that actor (raycast pick) |
| `when <thing> is hovered` | the pointer enters that actor (3-D raycast pick; a Canvas control has no hover) |

Any trigger accepts `and <condition>` clauses (all must hold).

### Actions

| Sheet line | Effect |
|---|---|
| `move <forward/back/left/right> speed <n>` | one-shot step |
| `stop moving` | halts the walk and keeps the ordered queue |
| `turn <left/right> degrees <n>` | yaw |
| `look at <thing>` / `face <thing>` | snap rotation |
| `teleport me to <thing>` / `teleport <thing> to <thing>` | set position |
| `set scale to <n>` / `scale <n>` | local scale |
| `spawn <thing> at <thing>` / `spawn prefab "<name>" at <thing>` | instantiate a template |
| `destroy me` / `destroy <thing>` | destroy |
| `send message "<name>" [to <thing>]` | message bus |
| `set <var> to <value>` / `add <n> to <var>` | variables |
| `hide me` / `show me` | `SetActive` |
| `set text of <thing> to <value>` | set a `Text` component's text |
| `show text "<value>"` / `hide text` | show/hide the `GameText` label |
| `set button <thing> enabled/disabled` | `Button.interactable` |
| `set slider <thing> to <n>` | `Slider.value` (0–100) |
| `set progress of <thing> to <n>` | `Image.fillAmount` (0–1) |
| `set color of <thing> to "r g b [a]"` | `Image` / `Text` color |
| `print "<text>"` / `debug "<text>"` | write a line to the console |
| `toggle <thing>` | flip a Text's enabled / a GameObject's active |
| `type text "<text>" into <thing> speed <n>` | reveal a Text label char-by-char (0 = instant) |
| `goto <thing>` / `goto there [by <n>] [speed <n>]` | walk the nav mesh (straight-line fallback) |
| `play music "<name>"` / `loop music "<name>"` | play a looping music-bank source (one at a time) |
| `load scene "<name>"` / `restart scene` | `SceneManager.LoadScene` (restart uses `EventManager.SceneName`) |
| `camera follows/looks at/at/switch/free` | move/aim/switch the main `Camera` (`follows <thing> [by <x> <y> <z>]` = offset) |
| `zoom camera by <n>` / `zoom in/out` | `Camera.fieldOfView` |
| `pan camera <dir> [by <n>]` | move the camera in XZ |
| `shake camera [strength <n>] [for <s>]` | decaying camera shake |
| `wait <n> seconds` | pause the event, resume later |
| `stop this event` | end the event |

### Conditions

| Sheet line |
|---|
| `<var> is <value>` / `is not` / `is higher than` / `is lower than` |
| `<thing> exists` / `<thing> does not exist` |
| `chance <n>%` |
| `<key> is held` |
| `me is moving` / `me is on ground` |
| `me has tag "<tag>"` |
| `<subject> is [not] near <thing> [by <dist>]` (X/Z, default 2 m) |
| `<subject> is touching <thing>` (0.5 m overlap) |
| `<subject> is [not] above <thing> [by <dist>]` (Y height) |
| `<subject> is [not] in range of <target>` (vs `my attack range`, default 0.5 m) |

## Project layout

```
My project/Assets/
  EventManager/
    Parser/        # reused Flax parser (Lexer, EventParser, WordRegistry, AST, Values, …)
    GameFiles/     # *.events programs (Player, Enemy, RuntimeTest, …)
    EventManager.cs    # singleton loader/ticker + hot reload
    EventSheet.cs      # component: EventFile + UsePhysicsMovement
    SheetInstance.cs   # per-actor runtime state
    EventRuntime.cs    # tick loop, RunEvent, gates, waits, Execute
    TriggerTypes.cs    # TriggerKind / TriggerDescriptor / PushSignal / PendingRun / WatchState
    Triggers.cs        # TriggerClassifier.Classify
    Conditions.cs      # condition parse + evaluate
    Actions.cs         # action parse
    IEventWorld.cs     # slim world interface
    MistyWorld.cs      # Misty implementation + NullEventWorld + KeyNames
  Scripts/         # Rotator, ParseTest, WorldProbe, ManagerProbe
```

The runtime is one partial class across 40 files (`EventRuntime.Audio.cs`,
`EventRuntime.Save.cs`, `EventRuntime.Minimap.cs`, …), and the rules that do
not touch the engine are their own classes in namespace `Game` (`AudioMix`,
`OrderManager`, `SelectionBoxes`, `FogDraw`, `SaveSnapshot`, …). Two checks keep
them honest: `Tools/EventHarness` (`ALL OK`) and `Tools/SheetSweep`.

## Known gaps

These are the current limits. `tasks.md` §62h holds the ones that need an engine
API, §62f the missing subsystems, and §62i the content sheets and the Play pass
that are still owed.

- **No asset loading at run time.** A sound, a music track and a `@voice` clip
  are each an actor with a pre-authored `AudioSource`, found by name. A prefab is
  a template actor in the scene. A missing bank or template warns once.
- **No mixer.** `AudioMix.cs` holds the master, music and sound levels, the fade
  and the duck; the runtime writes the volume onto each source it plays.
- **No Canvas or RectTransform.** `Text`, `Image`, `Button` and `Slider` are
  components on ordinary GameObjects, so there is no layout, anchoring or
  clipping. Image art is a hidden child actor named `Sprite_<name>`
  (`set image of`, `set portrait of`), because the engine's `Image` has no sprite.
- **Canvas hover, tooltips, keyboard focus and pointer drag-and-drop are not
  available.** `when <thing> is hovered` and clicks are 3-D raycasts. Click then
  click (`hold inventory slot` + `move held item`) stands in for drag-and-drop.
- **No clip-event list on the Animator.** `when anim … ends`/`reaches` poll the
  controller's state info (normalized time/length), and `hits` times the marker
  percentage the sheet writes against that progress; a legacy `Animation` clip play
  uses `IsPlaying`/`time` and still needs a sheet `length` for percentages.
  `stop anim`, `set anim speed` and `set root motion on/off` run on both backends
  (Animator first, legacy `Animation` fallback). The animator parameter verbs
  (`set anim float|integer|bool|trigger` and `my anim "<name>" is <value>`) do
  run through `Animator.Set*`/`Get*`, but no shipped controller authors a
  parameter, so they warn once until one does.
- **Ported with no caller:** the UI hit-test rules, and `NavRoute` — the
  three-answer path rule needs a navmesh query the engine does not give (it
  reports one status for "no way" and "no mesh" both). Scale pathfinding's
  `Separation` (the sideways push that keeps chasers apart) and `WallSteering`
  (the corner fan and wall tangent) now run through `move toward <thing> …
  around walls`. `RootMotion`,
  `AnimPlayback` and clip Animation Events wait for
  animator members the engine does not have. The minimap is a world-space panel, not a screen-space
  one, and `when <thing> is hovered` on UI waits with the Canvas gap above.
- **Verification debt.** Almost every slice is compile-and-harness verified; the
  camera feel, the drawn selection boxes, the fog plates, the minimap panel and
  the sound have not been watched in Play. The harness reports `ALL OK` (1430
  checks) and `SheetSweep` parses every sheet and dialogue clean.
- **Path base and keys.** No `Application.persistentDataPath` and no
  `KeyCode.CapsLock`; the GameFiles folder is found by walking up from the
  base/CWD/assembly directory, and key names go through `KeyNames` (an unknown
  name warns once and reads as not held).

## Units

Flax works in centimetres; Misty works in metres. Convert authored Flax
distances/speeds by **÷100** when porting numbers.