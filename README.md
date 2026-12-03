# Misty EventManager (MVP port)

A Misty 0.5.0 port of the Flax **EventManager** — a data-driven event system
where game logic lives in plain-text `.events` files instead of code. This is
the **MVP subset**: the Flax parser is reused as-is, and a small runtime drives
sheets (per-actor event programs) through triggers, conditions, and actions.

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

## MVP word list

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
| `when <thing> is hovered` | the pointer enters that actor (raycast pick) |

Any trigger accepts `and <condition>` clauses (all must hold).

### Actions

| Sheet line | Effect |
|---|---|
| `move <forward/back/left/right> speed <n>` | one-shot step |
| `stop moving` | no-op (MVP one-shot model) |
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

## Known gaps

- **No collisions / navmesh / RTS** — "hit" is a key press; chase is
  `face` + `move` on a timer.
- **UI is text/button/slider/image only** — `set text of`, `show text`/`hide text`,
  `set button … enabled/disabled`, `set slider`, `set progress of` (filled Image),
  `set color of`. No image/sprite swap or layout (the C# API has no
  `Canvas`/`RectTransform` and no runtime sprite loading); `play sound` needs a
  pre-authored `AudioSource` (no runtime clip loading).
- **Prefab loading** uses a template actor named after the prefab
  (`GameObject.Find(Thing)`); there is no prefab-path loader in the C# preview.
- **C# preview API gaps** — e.g. no `Application.persistentDataPath`, no
  `KeyCode.CapsLock`; the GameFiles folder is located by walking up from the
  base/CWD/assembly directory, and key names are mapped through `KeyNames`.
- **Bullet is a static clone** — `spawn Bullet at me` does not give it velocity.

## Units

Flax works in centimetres; Misty works in metres. Convert authored Flax
distances/speeds by **÷100** when porting numbers.