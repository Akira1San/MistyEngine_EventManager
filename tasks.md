# Task list: EventManager → Misty Engine port

## Overview

Port a playable subset of the Flax EventManager into Misty Engine v0.5.0 as C# scripts (`using Misty;`, `class X : MonoBehaviour`).

- **Misty build**: `C:\Users\plame\Downloads\MistyEngine-v0.5.0-windows-x64` (latest build; no 0.5.1 yet)
- **Port project root**: `C:\Users\plame\Documents\akira\MistyEngine_EventManager\My project` (Misty 0.5.0 default 3D template; contains `Assets/`, `ProjectSettings/`, `Main.scene`)
- **Plan folder**: `C:\Users\plame\Documents\akira\MistyEngine_EventManager\` (this `tasks.md` lives here, one level above the project)
- **Flax reference**: `C:\Users\plame\Documents\akira\New\EventManager\EventManager\Source\Game`

## Project facts

- **Project root**: `C:\Users\plame\Documents\akira\MistyEngine_EventManager\My project`
- **Misty build**: `C:\Users\plame\Downloads\MistyEngine-v0.5.0-windows-x64` (no 0.5.1 build yet)
- **Template assets**: `Assets/Materials/{Accent,Platform}.mat`, `Assets/Scenes/Main.scene`
- **`.meta` files**: every asset/folder has one; the editor writes them on import — commit them, don't hand-edit GUIDs
- **Build Settings** (`ProjectSettings/BuildSettings.json`): lists scenes for File ▸ Build; add any new test scene there when testing builds

## Decisions (confirmed)

1. **Parser: keep full** — copy `Events/` verbatim (Ast, Lexer, Parser, WordRegistry, Values, EventFiles + exception types). Words we don't execute yet warn at runtime ("not supported in Misty port yet") instead of failing to parse.
2. **Runtime: rewrite a slim core** — do NOT copy `EventRuntime.cs` (3,333 lines; calls Orders/Production/Research/Buffs/Weapons/Items/Spells/Save/Fog… directly and won't compile). Write `EventRuntime.cs` fresh (~800–1,200 lines) reusing `Ast`, `ValueBox`, `ValueEvaluator`, `Expressions`, `EventVariables`, plus the parse halves of `ActionWords`/`Conditions`/`Triggers`.
3. **Bridge: rewrite** — `EventsManager` → `EventManager : MonoBehaviour` ticker/loader; `EventSheet` → component with `public string EventFile;`; `FlaxWorld` → `MistyWorld` slim `IEventWorld` adapter; `FlaxActions` → MVP word executors.

## misty engine local git clone - C:\Users\plame\Documents\akira\Misty_engine_git

## Layout inside the Misty project

```
My project/                    ← C:\Users\plame\Documents\akira\MistyEngine_EventManager\My project
├─ Assets/
│  ├─ EventManager/
│  │  ├─ EventManager.cs       # singleton ticker, loads .events files, DontDestroyOnLoad
│  │  ├─ EventSheet.cs         # component: public string EventFile; Register/Unregister
│  │  ├─ EventRuntime.cs       # slim runtime: SheetInstance, Tick, gates, waits
│  │  ├─ MistyWorld.cs         # slim IEventWorld over Misty.* (FindActor, NameOf, Actors, Distance, HasTag, IsKeyHeld…)
│  │  ├─ EventWords.cs         # MVP triggers/actions/conditions executors
│  │  ├─ Parser/               # copied verbatim from Flax Events/
│  │  │  ├─ Ast.cs  Token.cs  Values.cs  Lexer.cs  EventParser.cs  WordRegistry.cs
│  │  │  ├─ EventFiles.cs  LexException.cs  ParseException.cs
│  │  └─ GameFiles/            # sample .events sheets
│  ├─ Scenes/                  # Test.scene (Main.scene is the default template scene)
│  ├─ Prefabs/                 # Bullet.prefab, Enemy.prefab
│  └─ Editor/                  # optional custom inspector later
├─ ProjectSettings/
├─ .gitignore                  # Library/, Builds/ (default); add Logs/, Temp/, obj/, bin/, *.csproj.user, .vs/
└─ README.md
```

## MVP vocabulary (v1)

**Triggers**
- `when scene starts` / `when game starts`
- `when me appears`
- `when <key> is pressed` / `is held` / `is released` (mouse buttons named like keys: "mouse 0", …)
- `when every <n> seconds`
- `when message "<name>" arrives`
- `when <var> becomes <value>` / `when <var> changes`

**Actions**
- `move forward/back/left/right speed <n>` (transform movement)
- `turn left/right degrees <n>` / `look at <thing>` / `face <thing>`
- `teleport me to <thing>` / `teleport <thing> to <thing>`
- `set scale …` / `scale …`
- `spawn <thing> at <thing>` / `spawn prefab "<name>" at <thing>`
- `destroy me` / `destroy <thing>`
- `send message "<name>" [to <thing>]`
- `set <var> to <value>` / `add <n> to <var>`
- `hide me` / `show me`
- `wait <n> seconds` / `stop this event`

**Conditions** (gated under `unless`/`if`/`otherwise` lines)
- `<var> is / is not / is higher than / is lower than <value>`
- `<thing> exists` / `does not exist`
- `chance <n>%`
- `<key> is held`

**Explicitly out of scope v1:** collisions/touch, navmesh `goto`, animations, UI/text, audio, scene load, RTS, inventory, spells.

## Tasks

### 1. Scaffold the Misty project
- [x] Misty project created at `C:\Users\plame\Documents\akira\MistyEngine_EventManager\My project` (default template with `Main.scene`); `tasks.md` lives in `...\MistyEngine_EventManager\`
- [x] `Assets/`, `ProjectSettings/` verified present; `Main.scene` opens in the editor
- [x] Extend `My project\.gitignore` (currently `Library/`, `Builds/`) with `Logs/`, `Temp/`, `obj/`, `bin/`, `*.csproj.user`, `.vs/`
- [x] Play `Main.scene`: Scene Viewer renders, Console error-free, press Stop → back in editor (nothing moves yet — that's expected with no scripts attached)
- [x] C# smoke test: add `My project\Assets\Scripts\Rotator.cs` (`transform.Rotate` every `Update`), attach it to a cube, Play → cube spins; keep it until we add EventManager
Acceptance: editor starts, scene plays without errors, and C# scripts compile + run (Rotator spins).

### 2. Import the Flax parser (`Events/`)
- [x] Copy into `My project\Assets\EventManager\Parser/`: `Ast.cs`, `Token.cs`, `Values.cs`, `Lexer.cs`, `EventParser.cs`, `WordRegistry.cs`, `EventFiles.cs`, `LexException.cs`, `ParseException.cs`, `ProgramIncludes.cs`, `DialogueFileParser.cs`, `DialogueFiles.cs`, plus `Runtime\Conditions.cs` (`ConditionNode`), `Runtime\Bindings.cs` (`BindSpec`), `Runtime\DialogueProgram.cs` (`DialogueProgram`, `DialogueNodeDef`), `Runtime\Cooldowns.cs`
- [x] Keep `namespace Game` (parser classes don't derive MonoBehaviour, so they don't need file-name==class-name)
- [x] Compile check: editor reports "C# scripts compiled." with no red underlines once a stub MonoBehaviour exists
- [x] Write a throwaway `.events` in `My project\Assets\EventManager/GameFiles/` and confirm `EventParser.Parse` runs without throw (load via `System.IO.File.ReadAllText`) — confirmed compiles; runtime path for the stub is relative to the Misty project root, not `Assets/` (fix when wiring the real loader in Task 5)
Acceptance: parser compiles and parses a sample sheet; unknown words inside sheets do not prevent load.

### 3. Core value/variable layer
- [x] Copy `Runtime/ValueBox.cs`, `ValueEvaluator.cs`, `Expressions.cs`, `EventVariables.cs`
- [x] `Bindings.cs`: copied earlier (compiles standalone — pulls only `Cooldowns`, which is also in `Parser/`)
Acceptance: compile; `EventVariables` can set/get globals and per-actor locals.

### 4. Slim `IEventWorld` + `MistyWorld`

**Files**
- `My project\Assets\EventManager\IEventWorld.cs` — interface (MVP subset, `object` actors)
- `My project\Assets\EventManager\MistyWorld.cs` — `public class MistyWorld : IEventWorld` + `NullEventWorld`
- `My project\Assets\Scripts\WorldProbe.cs` — acceptance probe

**Interface** (signatures copied from Flax `Runtime\EventWorld.cs`, MVP subset only; the rest is v2):
```csharp
using System.Collections.Generic;

public interface IEventWorld
{
    bool IsKeyHeld(string key);
    double Distance(object from, object to);
    double Distance2D(object from, object to);
    bool HasTag(object target, string tag);
    string NameOf(object actor);
    bool IsTouching(object a, object b);
    bool IsMoving(object actor);
    bool IsOnGround(object actor);
    double Height(object actor);
    object FindActor(string name);
    IReadOnlyList<object> Actors();
    IReadOnlyList<object> ActorsWithTag(string tag);
    bool IsDescendantOf(object child, object root);
    object ParentOf(object actor);
}
```
Out of scope v1: UI/hover, animation progress, particles, gamepad, all RTS queries.

**Misty mapping**
| Method | Misty C# |
|---|---|
| `FindActor` | `GameObject.Find(name)` (active, exact name) |
| `Actors` | `Object.FindObjectsOfType<MonoBehaviour>()` → `.gameObject`, dedupe |
| `ActorsWithTag` | `GameObject.FindGameObjectsWithTag(tag)` |
| `NameOf` | `((GameObject)actor).name` |
| `HasTag` | `((GameObject)target).CompareTag(tag)` |
| `Distance` / `Distance2D` | `Vector3.Distance` / XZ distance on `transform.position` |
| `Height` | `transform.position.y` |
| `IsOnGround` | `Physics.Raycast(pos, Vector3.down, out _, 0.1f)` |
| `IsMoving` | `Rigidbody.velocity.magnitude > 0.01f`, else false |
| `IsTouching` | distance < 0.5f (no colliders in MVP) |
| `IsDescendantOf` / `ParentOf` | walk `transform.parent` |
| `IsKeyHeld` | `Input.GetKey(KeyCode)` after `KeyNames.Normalize(key)` |

**Key names**: add `static class KeyNames` mapping Flax sheet names → Misty (`"left shift"`→`LeftShift`, `"space"`→`Space`, `"w"`→`W`, `"mouse 0"`→`Mouse0`, …). Unknown names log once and return false (Task 7 triggers otherwise silently fail).

**NullEventWorld**: same defaults as Flax `DefaultEventWorld` (FindActor→null, Actors→empty, IsOnGround→true, NameOf→ToString).

**Acceptance**: `WorldProbe : MonoBehaviour` on the `Game` root logs at Start:
`WorldProbe: FindActor("Player")=Player  Actors=N  IsOnGround=true`
and `IsKeyHeld("w")` flips true while W is held in Play.

### 5. Components: `EventManager` + `EventSheet` + `SheetInstance` stub

**Status: DONE** — all four files written; verified against the generated Misty 0.5.0 API (`Library/ScriptAssemblies/build/MistyEngine.cs`).
- [x] `EventManager.cs` — singleton ticker/loader (Awake guard + DontDestroyOnLoad + MistyWorld; Start loads `*.events`; Update ticks + 0.25 s hot-reload poll; Register/Unregister queue sheets; reload keeps Variables)
- [x] `EventSheet.cs` — `EventFile` + `UsePhysicsMovement`; Awake→Register, OnDestroy→Unregister
- [x] `SheetInstance.cs` — stub (`Program`, `Variables`, `Actor`, `Source`, `Triggers`, `Tick(double){}`) + minimal `TriggerState` placeholder for Task 6
- [x] `ManagerProbe.cs` — logs `ManagerProbe: programs=N sheets=N` at Start

**Files**
- `My project\Assets\EventManager\EventManager.cs` — singleton ticker/loader
- `My project\Assets\EventManager\EventSheet.cs` — component with `EventFile`
- `My project\Assets\EventManager\SheetInstance.cs` — minimal stub (Task 6 fills triggers/actions)
- `My project\Assets\Scripts\ManagerProbe.cs` — acceptance probe

**Path base (DEVIATION)**: `Application.persistentDataPath` does **not** exist in Misty 0.5.0 (confirmed against the API source), and ParseTest's CWD-relative path failed earlier. `EventManager.ResolveGameFilesFolder()` instead walks up from `AppContext.BaseDirectory`, `Directory.GetCurrentDirectory()`, and the executing assembly's directory to locate `Assets/EventManager/GameFiles`, falling back to the relative path.

**EventManager**
- `public static EventManager Instance;`
- `Awake`: singleton guard (`Instance != null && Instance != this` → `Destroy(gameObject)`), `DontDestroyOnLoad(gameObject)`, create `MistyWorld` (Task 4).
- `Start`: load every `*.events` in the folder → `Dictionary<string, ProgramFile>` via `EventParser.Parse(File.ReadAllText(path))`; log `EventManager: loaded N program(s)`; attach programs to sheets registered so far.
- `Update`: `Tick(Time.time)`; every ~0.25 s poll `File.GetLastWriteTime` per file.
- `Register(EventSheet)` / `Unregister(EventSheet)`: add/remove `SheetInstance`; if program already loaded, attach now; else queue.
- Hot reload: on timestamp change → re-parse; replace `ProgramFile` in the cache; **keep** each `SheetInstance`'s `EventVariables` (globals + per-actor locals) and clear `FiredThisTick`; log `EventManager: reloaded <file>`.

**EventSheet**
- `public string EventFile = "";` (blank → `gameObject.name`), `public bool UsePhysicsMovement = false;`
- `Awake`: `EventManager.Instance?.Register(this)` (queue if manager not ready).
- `OnDestroy`: `EventManager.Instance?.Unregister(this)`.

**SheetInstance (stub)**
- `ProgramFile Program`, `EventVariables Variables`, `GameObject Actor`, `List<TriggerState> Triggers = new()`, `Tick(double time) { }` — Task 6 implements triggers/actions/waits.
- Two sheets with the same `EventFile` share `Program` but get separate `SheetInstance`/`Variables`.

**Acceptance**: `ManagerProbe : MonoBehaviour` on the `Game` root logs at Start:
`ManagerProbe: programs=1  sheets=1`
Edit `Test.events` while in Play → Console shows `EventManager: reloaded Test.events` without restarting.

### 6. Runtime core (`EventRuntime.cs` + minimal `Conditions.cs`)

**Status: DONE** — runtime core written; verified against the parser AST and the generated Misty 0.5.0 API.
- [x] `EventRuntime.cs` — tick loop (snapshot → clear FiredThisTick → resume waits → drain pushes → poll), `RunEvent`/`RunBody`, gates (`if`/`unless`/`otherwise`), `wait`/`stop this event`, `EventContext` (Read/Resolve/ReadMy/ReadGlobal/Write)
- [x] `TriggerTypes.cs` — `TriggerKind`, `TriggerDescriptor`, `PushSignal`, `PendingRun`, plus `Triggers.Classify` (MVP: SceneStart/GameStart/Appears/EverySeconds)
- [x] `Conditions.cs` — `ConditionKind` (Equal/NotEqual/Higher/Lower/ThingExists/ThingMissing/Chance/KeyHeld), `ConditionNode`, `Parse`, `Evaluate` via `ValueEvaluator` + `World`
- [x] `RuntimeTest.events` — acceptance sheet
- [x] `SheetInstance` expanded to full data shape; `EventManager` refactored to own an `EventRuntime` (Register/Unregister/Tick delegate to it)

**Deviations / notes**
- `PendingRun` gains an `EventIndex` field (the spec's `LineIndex`-only shape can't resume without knowing which event to continue).
- `Triggers.Classify` is minimal here (SceneStart/GameStart/Appears/EverySeconds); Task 7 fills the rest of `Matches`/`TryPolled` and the message bus + variable watchers.
- Global `EventRuntime` (this file) shadows the parser's `Game.EventRuntime` stub — no collision because the global namespace wins over `using Game;`.
- `ManagerProbe` now also logs `my step` each second from the `RuntimeTest` sheet (Task 5 version only logged counts).

**Files**
- `My project\Assets\EventManager\EventRuntime.cs` — tick loop, `RunEvent`, gates, waits
- `My project\Assets\EventManager\TriggerTypes.cs` — `TriggerKind`, `TriggerDescriptor`, `PushSignal`, `PendingRun`
- `My project\Assets\EventManager\Conditions.cs` — MVP condition enum/node/parse/evaluate
- `My project\Assets\EventManager\GameFiles\RuntimeTest.events` — acceptance sheet

**Data types (MVP)**
```csharp
public enum TriggerKind { SceneStart, GameStart, Appears, KeyPressed, KeyHeld, KeyReleased,
                          EverySeconds, MessageArrives, VarBecomes, VarChanges }

public class TriggerDescriptor {
    public TriggerKind Kind;
    public string Name = "";      // key name, message name, variable name
    public double Seconds;        // EverySeconds
    public double Value;          // VarBecomes
}

public class PushSignal {
    public TriggerKind Kind;
    public string Name = "";
    public object Other;
}

public class PendingRun {
    public int LineIndex;
    public bool Gate;
    public bool ConditionGate;
    public double ResumeAt;
}
```

**SheetInstance (expand Task 5 stub)**
`Actor` (GameObject), `ActorName`, `Source`, `Program`, `Variables`, `List<TriggerDescriptor> Triggers`, `Queue<PushSignal> PushQueue`, `List<PendingRun> Waiting`, `bool[] FiredThisTick`, `double[] LastFire`, `double AnchorTime`.

**Tick(double time) order**
1. `Time = time`; snapshot sheets.
2. Clear `FiredThisTick[i] = false` for every sheet/event.
3. **Resume waits**: for each sheet, move `Waiting` entries with `ResumeAt <= Time` back into execution at their saved `LineIndex`/`Gate`/`ConditionGate`.
4. **Drain pushes**: for each sheet, dequeue `PushSignal`s; scan events top-to-bottom; skip `FiredThisTick[i]`; `Matches(sheet, Triggers[i], signal)` → `RunEvent(sheet, i, signal)`.
5. **Poll triggers**: for each sheet/event not fired, `TryPolled` (KeyHeld, EverySeconds via `LastFire`, VarChanges via watch state).
6. Clear one-shot push kinds (KeyPressed/Released) after the tick.

**RunEvent(sheet, eventIndex, signal)**
- Set `FiredThisTick[eventIndex] = true`; build `EventContext { Me = sheet.Actor, Other = signal.Other, Runtime = this, Sheet = sheet }`.
- Walk `Program.Events[eventIndex].Body` with `gate = true`, `conditionGate = true`.
- `unless <cond>` / `if <cond>`: evaluate → `conditionGate`; `gate = conditionGate`; `otherwise` → `gate = !conditionGate`.
- Action lines run only while `gate` is true; a false gate skips until the next gate line.
- `wait <n> seconds`: enqueue `PendingRun { LineIndex = i+1, Gate, ConditionGate, ResumeAt = Time + n }` and stop this event.
- `stop this event`: stop this event.
- Unknown action words: log once `EventRuntime: action not supported yet: <word>` and continue.

**Conditions.cs (MVP)**
`ConditionKind { Equal, NotEqual, Higher, Lower, ThingExists, ThingMissing, Chance, KeyHeld }`, `ConditionNode`, `Parse(List<Token>)`, `Evaluate(EventContext)` using `ValueEvaluator` + `World` (`FindActor`, `IsKeyHeld`). Unknown condition → `ConditionKind.Unknown` + one warning.

**Acceptance**: `RuntimeTest.events`:
```
when scene starts
  set my step to 0
  add 1 to my step
  wait 0.5 seconds
  add 1 to my step

when every 0.25 seconds
  add 1 to my step
```
`ManagerProbe` logs `my step` each second; expected: +1 immediately, +1 after 0.5 s, then +1 per 0.25 s — proving order, wait resume, and once-per-tick.

**Boundary with Task 7**: Task 6 defines the loop, `RunEvent`, gates, waits, and the MVP condition evaluator; Task 7 fills `Matches`/`TryPolled` for each `TriggerKind` and adds the message bus + variable watchers.

### 7. Triggers (MVP)

**Status: DONE** — full trigger classification, push/poll matching, message bus, and variable watchers written; verified against the parser trigger shapes and the generated Misty 0.5.0 API (`Input.GetKeyDown/Up(KeyCode)`).
- [x] `Triggers.cs` — `TriggerClassifier.Classify` for all MVP shapes (SceneStart/GameStart/Appears/KeyPressed/KeyHeld/KeyReleased/EverySeconds/MessageArrives/VarBecomes/VarChanges) + `and …` ExtraConditions
- [x] `TriggerTypes.cs` — expanded `TriggerDescriptor` (Key/RequireName/Seconds/WatchOwner/Name/Target/Threshold/ExtraConditions) + `WatchState`
- [x] `EventRuntime.cs` — full `Matches` (push, with ExtraConditions), `TryPolled`/`PollWatch` (KeyHeld/Every/VarBecomes/VarChanges via `WatchState`), `SendMessage` bus (toName filter), `PollKeyEdges`/`EnqueueKey`
- [x] `TriggerTest.events` — acceptance sheet
- [x] `EventManager.Update` calls `Runtime.PollKeyEdges()` before `Tick`; `ManagerProbe` logs `my hits`/`my flag`
- [x] `Conditions.Parse(words, from, toExclusive)` overload added so trigger `and …` conditions parse without a leading `if`

**Notes**
- `TriggerKind` keeps the Task 6 names (`EverySeconds`/`MessageArrives`/`VarBecomes`/`VarChanges`) — semantically identical to the spec's `Every`/`Message`/`WatchBecomes`/`WatchChanges`.
- `VarBecomes` fires on `current == Threshold && last != Threshold` (or first observation); `VarChanges` fires on `current != last` after the first observation.
- `KeyHeld` stays a poll (not an edge); `KeyPressed`/`KeyReleased` are edge pushes polled in `EventManager.Update` only for keys actually used by some sheet.

**Files**
- `My project\Assets\EventManager\Triggers.cs` — `TriggerClassifier.Classify`, MVP `TriggerDescriptor`
- `My project\Assets\EventManager\EventRuntime.cs` — add `Matches` / `TryPolled` (Task 6 owns the loop)
- `My project\Assets\EventManager\GameFiles\TriggerTest.events` — acceptance sheet

**TriggerDescriptor (MVP fields)**
`Kind`, `Key` (key name), `RequireName` (message name), `Seconds` (Every), `WatchOwner` (`my`/`global`), `WatchName`, `WatchTarget` (ValueNode), `Threshold` (VarBecomes), `ExtraConditions` (from `and …`).

**Classify (MVP shapes)**
| Sheet line | Kind | Fields |
|---|---|---|
| `when scene starts` | `SceneStart` | — |
| `when game starts` | `GameStart` | — |
| `when me appears` | `Appears` | — |
| `when <key> is pressed` | `KeyPressed` | `Key` |
| `when <key> is held` | `KeyHeld` | `Key` |
| `when <key> is released` | `KeyReleased` | `Key` |
| `when every <n> seconds` | `Every` | `Seconds` |
| `when message "<name>" arrives` | `Message` | `RequireName` |
| `when <var> becomes <value>` | `WatchBecomes` | `WatchOwner/Name/Target`, `Threshold` |
| `when <var> changes` | `WatchChanges` | `WatchOwner/Name` |

Unknown shape → `TriggerKind.Unknown` + one warning at load; the event never fires.

**Push signals (raised by EventManager each frame / by actions)**
- `SceneStart` / `GameStart`: enqueued once (GameStart guarded by a `SessionStarted` flag).
- `Appears`: enqueued when a sheet registers.
- `KeyPressed` / `KeyReleased`: `EventManager.Update` polls `Input.GetKeyDown/Up` for the keys named in any sheet and enqueues per-sheet signals (only for keys actually used).
- `MessageArrives`: `SendMessage(name, toName)` → if `toName` empty, enqueue to all sheets; else only sheets whose `Actor.name == toName`; signal carries `Name`.

**Matches(sheet, descriptor, signal) (push)**
- `descriptor.Kind == signal.Kind`.
- `KeyPressed/KeyReleased/KeyHeld`: `descriptor.Key` equals the key name (normalized via `KeyNames`).
- `Message`: `descriptor.RequireName == signal.Name`.
- `SceneStart/GameStart/Appears`: always true.
- `ExtraConditions`: all must evaluate true via `Conditions.Evaluate`.

**TryPolled(sheet, eventIndex) (poll)**
- `KeyHeld`: `World.IsKeyHeld(descriptor.Key)`.
- `Every`: `Time - LastFire[i] >= Seconds` → fire and set `LastFire[i] = Time`.
- `VarBecomes`: read current value; fire when `current == Threshold && last != Threshold`; store last.
- `VarChanges`: fire when `current != last`; store last.
- `WatchState` per event: `double LastValue; bool HasValue;`.

**Message bus**: instance-level scan of sheets in `SendMessage`; no static state so multiple scenes don't leak.

**Acceptance**: `TriggerTest.events`:
```
when scene starts
  set my hits to 0

when W is pressed
  add 1 to my hits

when every 1 seconds
  add 1 to my hits

when message "boom" arrives
  add 10 to my hits

when my hits becomes 3
  set my flag to "three"
```
`ManagerProbe` logs `my hits` / `my flag`; press W, wait 1 s, `send message "boom"` from another sheet, and confirm each edge fires exactly once.

### 8. Actions (MVP)

**Status: DONE** — MVP action parse + execute written; verified against the parser (RawActionNode for `move`/`teleport`/`spawn`/`destroy`/`set time scale`/etc.) and the generated Misty 0.5.0 API (`Transform.position/localScale/Rotate/LookAt`, `Object.Instantiate/Destroy`, `GameObject.SetActive`, `Time.deltaTime`, Vector3 ops).
- [x] `Actions.cs` — `ActionVerb` (Move/StopMoving/Turn/LookAt/Face/Teleport/Scale/Spawn/Destroy/SendMessage/Set/Add/Hide/Show/Wait/StopEvent), `ActionSpec`, `Parse` for all MVP shapes
- [x] `EventRuntime.cs` — `Execute(EventContext, ActionSpec)` switch + `ResolveActor` (me/other/name→FindActor) + `DirVector`; `RunStatement` now routes RawActionNode through `Actions.Parse`/`Execute` (Wait/StopEvent still handled by RunEvent)
- [x] `ActionTest.events` — acceptance sheet
- [x] `ManagerProbe` logs `my n` + position for the ActionTest sheet

**Notes**
- `set`/`add` arrive as `SetNode`/`AddNode` (Task 6) and are executed there; `Actions.Parse` only produces `Scale` for the raw `set scale to`/`set time scale to` forms (real `set <var>`/`add <n>` never reach RawActionNode).
- `StopMoving` is a no-op in the MVP one-shot model; `Spawn` uses `GameObject.Find(Thing)` as the template (no prefab-path loader in the C# preview).
- Unknown verb → one `EventRuntime: action not supported yet: <word>` log.

**Files**
- `My project\Assets\EventManager\Actions.cs` — MVP `ActionVerb`, `ActionSpec`, `Parse`
- `My project\Assets\EventManager\EventRuntime.cs` — `Execute(EventContext, ActionSpec)` switch
- `My project\Assets\EventManager\GameFiles\ActionTest.events` — acceptance sheet

**ActionVerb (MVP)**
`Move, StopMoving, Turn, LookAt, Face, Teleport, Scale, Spawn, Destroy, SendMessage, Set, Add, Hide, Show` (`Wait`/`StopEvent` are executed by Task 6's `RunEvent`; parse them here).

**ActionSpec (MVP fields)**
`Verb`, `Thing` (target/actor/message name), `To` (destination), `Dir` (`forward/back/left/right`), `Number`, `HasNumber`, `AmountNode` (ValueNode), `Leftover`.

**Parse shapes**
| Sheet line | Verb | Fields |
|---|---|---|
| `move <dir> speed <n>` | `Move` | `Dir`, `Number` |
| `stop moving` | `StopMoving` | — |
| `turn <dir> degrees <n>` | `Turn` | `Dir`, `Number` |
| `look at <thing>` / `face <thing>` | `LookAt`/`Face` | `Thing` |
| `teleport me to <thing>` / `teleport <thing> to <thing>` | `Teleport` | `Thing`, `To` |
| `set scale to <n>` / `scale <n>` | `Scale` | `Number` |
| `spawn <thing> at <thing>` | `Spawn` | `Thing`, `To` |
| `spawn prefab "<name>" at <thing>` | `Spawn` | `Thing` (template name), `To` |
| `destroy me` / `destroy <thing>` | `Destroy` | `Thing` |
| `send message "<name>" [to <thing>]` | `SendMessage` | `Thing` (message), `To` |
| `set <var> to <value>` | `Set` | `Thing` (var), `AmountNode` |
| `add <n> to <var>` | `Add` | `Thing` (var), `AmountNode` |
| `hide me` / `show me` | `Hide`/`Show` | `Thing` |
| `wait <n> seconds` | `Wait` | `Number` |
| `stop this event` | `StopEvent` | — |

Unknown verb → log once `EventRuntime: action not supported yet: <word>` and continue.

**Execute (per verb)**
- Resolve `me` = `context.Me`, `other` = `context.Other`, name → `World.FindActor(name)`.
- `Move`: `transform.position += dirVector(Dir) * Number * Time.deltaTime` (one-shot per run; `when <key> is held` drives continuous movement).
- `StopMoving`: no-op in MVP (one-shot model).
- `Turn`: `transform.Rotate(0, (Dir=="left"?-1:1) * Number, 0)`.
- `LookAt`/`Face`: `transform.LookAt(target.transform.position)`.
- `Teleport`: `target.transform.position = dest.transform.position`.
- `Scale`: `transform.localScale = Vector3.one * Number`.
- `Spawn`: template = `GameObject.Find(Thing)` or `sheet.Template`; `Object.Instantiate(template, dest.transform.position, Quaternion.identity)`. No prefab-path loader in the C# preview — use a template actor named after the prefab.
- `Destroy`: `Object.Destroy(target)`.
- `SendMessage`: `EventManager.Instance.SendMessage(Thing, To)` (broadcast when `To` empty).
- `Set`/`Add`: `sheet.Variables.SetLocal/SetGlobal` or `Add` via `ValueEvaluator`.
- `Hide`/`Show`: `target.SetActive(false/true)`.

**Acceptance**: `ActionTest.events`:
```
when scene starts
  set my n to 0

when W is held
  move forward speed 4

when T is pressed
  teleport me to Marker

when Space is pressed
  spawn Bullet at me

when message "boom" arrives
  destroy me
```
`ManagerProbe` logs position / `my n`; hold W (cube moves), T (teleports to `Marker`), Space (spawns `Bullet`), and `send message "boom"` (cube destroyed).

**Boundary**: Task 6 executes `wait`/`stop this event`; Task 8 parses all MVP verbs and executes the rest; Task 9 covers conditions (already partly in Task 6's evaluator).

### 9. Conditions (MVP) — expand Task 6's `Conditions.cs`

**Status: DONE** — added `Moving`/`OnGround`/`HasTag` kinds, `Tag` field, parse shapes, and evaluate cases; verified `IEventWorld.IsMoving/IsOnGround/HasTag` exist.
- [x] `Conditions.cs` — `ConditionKind` now includes `Moving`/`OnGround`/`HasTag`; `ConditionNode.Tag`; parse for `me is moving`, `me is on ground`, `me has tag "<tag>"` (placed before the generic `is` scan); Evaluate via `World.IsMoving/IsOnGround/HasTag(context.Me, …)`
- [x] `ConditionTest.events` — acceptance sheet
- [x] `ManagerProbe` logs `my hp` / `my gate` for the ConditionTest sheet

**Notes / deviation**
- The task's literal `ConditionTest.events` puts `unless`/`if` at column 0, which the parser rejects (`throw UnknownWord` — top-level lines must start with `when`/`include`/`bind`). The conditions are therefore indented under a `when`. To reproduce the acceptance behavior (hurt immediately, low after 5 s) the `if … hurt` runs under `scene starts` and the `unless … low` under `every 1 seconds`, so the gate re-evaluates as hp decays.
- `ConditionNode` keeps `Target` (VariableValue) for Owner/Name instead of separate `Owner`/`Name` fields — equivalent.

**Files**
- `My project\Assets\EventManager\Conditions.cs` — expand the Task 6 evaluator
- `My project\Assets\EventManager\GameFiles\ConditionTest.events` — acceptance sheet

**ConditionKind (MVP)**
`Equal, NotEqual, Higher, Lower, ThingExists, ThingMissing, KeyHeld, Chance, Moving, OnGround, HasTag` (Task 6 created the first 8; add `Moving`/`OnGround`/`HasTag` here).

**ConditionNode (MVP fields)**
`Kind`, `Owner` (`my`/`global`/empty), `Name` (variable), `Right` (ValueNode), `Thing` (actor name), `Key` (key name), `Tag`, `Percent`.

**Parse shapes**
| Sheet line | Kind | Fields |
|---|---|---|
| `<var> is <value>` | `Equal` | `Owner/Name`, `Right` |
| `<var> is not <value>` | `NotEqual` | `Owner/Name`, `Right` |
| `<var> is higher than <value>` | `Higher` | `Owner/Name`, `Right` |
| `<var> is lower than <value>` | `Lower` | `Owner/Name`, `Right` |
| `<thing> exists` | `ThingExists` | `Thing` |
| `<thing> does not exist` | `ThingMissing` | `Thing` |
| `chance <n>%` | `Chance` | `Percent` |
| `<key> is held` | `KeyHeld` | `Key` |
| `me is moving` | `Moving` | — |
| `me is on ground` | `OnGround` | — |
| `me has tag "<tag>"` | `HasTag` | `Tag` |

Unknown shape → `ConditionKind.Unknown` + one warning; evaluates false.

**Evaluate(EventContext)**
- `Equal/NotEqual/Higher/Lower`: `ValueEvaluator.Evaluate(node.Right, context)` → `ValueBox`; read `Owner/Name` via `context.ReadMy`/`ReadGlobal`; compare numerically (or text for Equal/NotEqual).
- `ThingExists/ThingMissing`: `World.FindActor(node.Thing) != null`.
- `Chance`: `Random.value * 100 < node.Percent`.
- `KeyHeld`: `World.IsKeyHeld(node.Key)`.
- `Moving`/`OnGround`: `World.IsMoving(context.Me)` / `World.IsOnGround(context.Me)`.
- `HasTag`: `World.HasTag(context.Me, node.Tag)`.

**Gate integration** (already in Task 6's `RunEvent`): `unless`/`if` set `conditionGate`; `otherwise` inverts; actions run only while `gate` is true.

**Acceptance**: `ConditionTest.events`:
```
when scene starts
  set my hp to 10

unless my hp is higher than 5
  set my gate to "low"

if my hp is lower than 20
  set my gate to "hurt"

when every 1 seconds
  add -1 to my hp
```
`ManagerProbe` logs `my gate`; expected: `hurt` immediately, `low` after 5 s; `otherwise` flips the branch.

**Boundary**: Task 6 creates `Conditions.cs` with the core 8 kinds + `Evaluate`; Task 9 adds `Moving`/`OnGround`/`HasTag`, the full parse table, and the gate acceptance test.

### 10. Sample game test

**Status: DONE** — verified in-editor (Play): WASD moves the Player cube, T teleports to Marker, Space spawns Bullet clones, F destroys the Enemy, Enemy faces/chases the Player, and stop→Play works after the re-Play fix.
- [x] `Player.events` / `Enemy.events` created in `GameFiles/`
- [x] `Main.scene` wired: EventManager + ManagerProbe on Game, EventSheet (EventFile=Player/Enemy) on Player/Enemy
- [x] Re-Play fix: fresh EventManager takes over from a stale DontDestroyOnLoad instance; Start scans scene for sheets; RegisterInternal idempotent; EventRuntime skips dead actors; `Misty.Time.deltaTime` fully-qualified

**Notes**
- `spawn Bullet at me` creates a static clone — the bullet does not travel (no bullet-movement logic in MVP; add a `when every … move forward` sheet later).
- Enemy "chase" = `face Player` + `move forward` every 0.5 s (no navmesh).

**Scene**: `My project\Assets\Scenes\Test.scene` (or repurpose `Main.scene`)

**Hierarchy**
- `Game` (empty) + `EventManager` + `ManagerProbe`
- `Player` (cube) + `EventSheet` → `EventFile = "Player"`
- `Enemy` (cube) + `EventSheet` → `EventFile = "Enemy"`
- `Marker` (empty) at e.g. (5, 0, 0)
- `Bullet` (small cube) — template actor; place far away or set inactive

**`My project\Assets\EventManager\GameFiles\Player.events`**
```
when scene starts
  set my hp to 3

when W is held
  move forward speed 4

when S is held
  move back speed 4

when A is held
  move left speed 4

when D is held
  move right speed 4

when T is pressed
  teleport me to Marker

when Space is pressed
  spawn Bullet at me

when F is pressed
  send message "die" to Enemy
```

**`My project\Assets\EventManager\GameFiles\Enemy.events`**
```
when scene starts
  set my hp to 2

when every 0.5 seconds
  face Player
  move forward speed 2

when message "die" arrives
  destroy me
```

**Notes**
- `spawn Bullet at me` resolves the template via `GameObject.Find("Bullet")` (no prefab-path loader in the C# preview).
- `send message "die" to Enemy` targets the sheet whose `Actor.name == "Enemy"`.
- No collisions in MVP — "hit" is the `F` key; swap for a distance check later.
- Enemy "chase" = `face Player` + `move forward` every 0.5 s (no navmesh in MVP).

**Acceptance** (press Play):
- WASD moves the Player cube; `T` teleports to `Marker`; `Space` spawns `Bullet` clones; `F` destroys `Enemy`.
- `Enemy` turns toward `Player` and steps forward every 0.5 s.
- Console: `EventManager: loaded 2 program(s)`, `ManagerProbe: programs=2 sheets=2`.
- Add `Test.scene` to `ProjectSettings/BuildSettings.json` when testing a build.

### 11. Hot reload + friendly errors

**Status: DONE** — hot reload re-parses changed `.events` and swaps the program into live sheets (keeps variables/waiting, clears FiredThisTick, LastFire=Time to avoid a re-fire burst); parse errors log `file:line` and keep the old program; unknown action/trigger/condition log once per word per session.
- [x] `EventManager.CheckHotReload()` — 0.25 s poll, `stamps[key]=write` marked seen (no error spam), re-parse + `SwapSheetProgram` on success, keep old on failure
- [x] `EventRuntime.SwapSheetProgram()` — rebuild triggers/arrays, keep `Variables`/`Waiting`, `LastFire[i]=Time`
- [x] `ErrorLocation()` — `name:line` from `ParseException`/`LexException`
- [x] Once-per-word warnings for unknown trigger (`WarnUnknownTrigger`) and condition (in `RunBody`); actions already via `warnedActions`

**Notes**
- On a failed reload the file's write time is still recorded, so the error logs once per bad save (not every 0.25 s); the next save re-parses.
- `LoadAll` uses the same `SwapSheetProgram`/`ErrorLocation` path for the initial load.

**Files**
- `My project\Assets\EventManager\EventManager.cs` — `CheckHotReload()` + `SwapProgram()`
- `My project\Assets\EventManager\GameFiles\Player.events` — edit target for acceptance

**Change detection**
- `Dictionary<string, FileStamp>` where `FileStamp { DateTime LastWrite; ProgramFile Program; }`.
- Every ~0.25 s in `Update`, for each watched file: if `File.GetLastWriteTime(path) != stamp.LastWrite` → re-parse.

**Reload algorithm**
1. `EventParser.Parse(File.ReadAllText(path))`.
2. On success: replace `stamp.Program`; for every `SheetInstance` whose `Source == file` call `SwapSheetProgram(sheet, newProgram)`:
   - keep `sheet.Variables` (globals + per-actor locals) untouched;
   - clear `sheet.FiredThisTick`;
   - set `sheet.LastFire[i] = Time` (avoid an immediate re-fire burst);
   - keep `Waiting` entries (they resume against the new program by index).
   - log `EventManager: reloaded <file>`.
3. On failure (`ParseException`/`LexException`): log `EventManager: <file>:<line> <message>` and **keep the old program** — the sheet keeps playing.

**Friendly errors**
- Parse errors: `file:line` from the exception.
- Runtime unknown action/trigger/condition: log once per word per session (`HashSet<string> _warned`), e.g. `EventRuntime: action not supported yet: <word>`.

**Acceptance**
- Play `Test.scene`; edit `Player.events` (`move forward speed 4` → `8`), save → Console `EventManager: reloaded Player.events`; cube moves faster without restarting Play.
- Introduce a syntax error (e.g. `when W is press`), save → Console `EventManager: Player.events:<line> …`; old behavior continues until fixed.

### 12. Docs

**Status: DONE** — both docs written and accurate to the implemented MVP state.
- [x] `MistyEngine_EventManager/README.md` — what/requirements/run, MVP word list (triggers/actions/conditions), project layout, known gaps, units
- [x] `New/Docs/misty-eventmanager-porting.md` — Flax→Misty API map, word coverage (implemented vs deferred), architecture, caveats, next steps

**Files**
- `C:\Users\plame\Documents\akira\MistyEngine_EventManager\README.md`
- `C:\Users\plame\Documents\akira\MistyEngine_EventManager\misty-eventmanager-porting.md` (corrected: lives beside `tasks.md`, not `New/Docs/`)

**README.md sections**
1. What this is — Misty port of the Flax EventManager (MVP subset).
2. Requirements — Misty 0.5.0 build, .NET SDK 10.
3. Open & run — open `My project` in Misty Hub, open `Test.scene`, Play.
4. MVP word list — triggers/actions/conditions table (Tasks 7–9).
5. Project layout — `Assets/EventManager/{Parser,GameFiles}`, `Assets/Scripts`.
6. Known gaps — no collisions/navmesh/UI/audio/RTS; prefab loading via template actors; C# preview API gaps.
7. Units — Flax cm → Misty m (÷100).

**misty-eventmanager-porting.md sections**
1. Flax→Misty API mapping table (`Actor`→`GameObject`, `FlaxWorld`→`MistyWorld`, etc.).
2. Word coverage — implemented vs deferred.
3. Architecture — parser reuse, slim runtime, bridge.
4. Caveats — C# preview gaps, key-name mapping, path base (`Application.persistentDataPath`).
5. Next steps — v2 list.

**Acceptance**: both docs exist, accurate to implemented state, no stale claims.

### 16. States (runtime wiring) — ported back

**Status: DONE** — the parser already parsed states (`SetStateNode`, `BodyLineNode.RequiredState`, `when state is <name>` / `state <name>` modifier); this task wires the runtime side.
- [x] `TriggerKind.StateIs` added; `TriggerClassifier` classifies `when state is <name>`
- [x] `SheetInstance.CurrentState`
- [x] `RunEvent` gates on `RequiredState` (event only fires while the state matches)
- [x] `SetStateNode` executed: sets `CurrentState` and enqueues a `StateIs` push
- [x] `Matches` handles `StateIs` (name match)
- [x] `StateTest.events` acceptance sheet; `ManagerProbe` logs `state` + `my note`

**Notes**
- `set state <name>` (no `to`) is the action form; `when state is <name>` is the trigger; `state <name>` after a trigger is a modifier that gates the event.
- The `StateIs` signal is enqueued on `set state` and drained on the next tick (push model), so state-change handlers fire once per change.

### 17. Sound (MVP)

**Status: DONE** — `play sound "<name>" [at <thing>]` / `play music "<name>"` plays the resolved actor's `AudioSource`. Verified `AudioSource.Play()` exists in the Misty 0.5.0 build.
- [x] `ActionVerb.PlaySound`; `Actions.Parse` handles `play sound`/`play music`
- [x] `EventRuntime.Execute` resolves the target (To → named actor → Me) and calls `AudioSource.Play()`; warns once if no AudioSource
- [x] `SoundTest.events` acceptance sheet; `ManagerProbe` logs `my plays`

**Notes / limitation**
- The Misty C# preview `AudioSource` has **no runtime clip loading** (no `clip` setter / `PlayOneShot`) — the clip must be authored on the AudioSource component in the editor. `play sound "<name>"` resolves the actor (named `<name>`, or `at <thing>`, or Me) and plays its AudioSource.
- `when "<name>" is done` is deferred (no registered trigger shape; would need an `isPlaying` poll).

### 18. UI (MVP) — Text / Button / Slider / Image

**Status: DONE** — `set text of <thing> to <value>`, `show text "<value>"` / `hide text`, `set button <thing> enabled/disabled`, `set slider <thing> to <n>`, `set progress of <thing> to <n>`, and `set color of <thing> to "r g b [a]"` written against the Misty 0.5.0 `UIBehaviour` API (`Text.text`, `Button.interactable`, `Slider.value`, `Image.fillAmount/color`). Verified by compiling every source together with `Library/ScriptAssemblies/build/MistyEngine.cs` — 0 errors.
- [x] `EventRuntime.cs` — `SetTextNode` → `SetText` (resolve actor → `Text.text`, optional reveal via `SetActive(true)`); `SetButtonEnabledNode` → `SetButtonEnabled` (`Button.interactable`); `SetSliderNode` → `SetSlider` (`Slider.value` 0–100); `SetProgressNode` → `SetProgress` (`Image.fillAmount` 0–1, reveal); `SetControlColorNode` → `SetControlColor` (`Image.color` else `Text.color`, parsed "r g b [a]"); `ActionVerb.ShowText`/`HideText` → `FindGameText` (a `GameText` label, else the sheet actor's own `Text`)
- [x] `Actions.cs` — `ShowText`/`HideText` verbs; `show text "..."` / `hide text` parsed out of the `show`/`hide` action words (so `show <thing>` / `hide <thing>` still work)
- [x] `UITest.events` acceptance sheet; `ManagerProbe` logs `my shows` + `Label` text + `GameTextActive` + `slider` + `fill` + `red`

**Notes / limitations**
- The parser already produced `SetTextNode` / `SetButtonEnabledNode` / `SetSliderNode` / `SetProgressNode` / `SetControlColorNode` (copied verbatim); until now they fell through `RunStatement` to the "action not supported yet" fallback.
- `show text` / `hide text` target an actor named `GameText` with a `Text` component (Flax's convention); `set text of <thing>` targets any named actor with a `Text`.
- `GameObject.Find` only finds *active* objects, so `set text of` a hidden label needs the label active first (the reveal step re-activates it once found).
- Deferred (no runtime sprite/clip loading in the preview): `set image of <thing> to <sprite>`, `set portrait of` — they log `action not supported yet: <Node>`.
- No `Canvas`/`RectTransform` in the C# API; UI elements are GameObjects with `Text` / `Image` / `Button` / `Slider` (`UIBehaviour`) components.

**Files**
- `My project\Assets\EventManager\EventRuntime.cs` — `SetText` / `SetButtonEnabled` / `SetSlider` / `SetProgress` / `SetControlColor` / `ShowText` / `HideText`
- `My project\Assets\EventManager\Actions.cs` — `ShowText` / `HideText` parse
- `My project\Assets\EventManager\GameFiles\UITest.events` — acceptance sheet

**Acceptance**: add `Label` (Text), `GameText` (Text), `HealthBar` (Slider + filled Image), and `HeartIcon` (Image) actors to the scene and an `EventSheet` (`EventFile = UITest`) on `Game`; `ManagerProbe` logs `Label="ready"`, `slider=50`, `fill=0.5`, `red=1`; `T` → `GameTextActive=true`; `H` → `GameTextActive=false`; `U` → `Label="updated"`.

### 21. Print / debug (MVP)

**Status: DONE** — `print "<text>"` and `debug "<text>"` (the print alias) write a line to the console via `Debug.Log`; `debug sight ...` / `debug post ...` / `debug off` are the editor-play sight overlay: the rules are engine-free (`SightDebug.cs`, 62f) and the drawing is `EventRuntime.Sight.cs`. Verified by compiling every source with `Library/ScriptAssemblies/build/MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — `ActionVerb.Print`; `print` / `debug` parse (single string literal used verbatim, else the remaining tokens joined with spaces, mirroring Flax `ParsePrint`); `debug sight/post/off` parse into `ActionVerb.DebugSight` / `DebugOff` (62f)
- [x] `EventRuntime.cs` — `Execute` case `Print` → `Debug.Log(spec.Thing)`
- [x] `PrintTest.events` acceptance sheet; `ManagerProbe` logs `my prints`

**Notes**
- `print` / `debug` are action words → `RawActionNode` (no dedicated AST node), so they route through `Actions.Parse`.
- A bare `print W is held` joins the tokens → `W is held`; a single quoted string is used verbatim.
- `debug sight` / `debug post` / `debug off` are ported in 62f. The table and the words are engine-free and harness-checked. The drawing needs an authored flat quad named `SightDebugBar`, because Misty has no debug-draw line.

**Files**
- `My project\Assets\EventManager\Actions.cs` — `Print` verb + parse
- `My project\Assets\EventManager\EventRuntime.cs` — `Print` execute
- `My project\Assets\EventManager\GameFiles\PrintTest.events` — acceptance sheet

**Acceptance**: put an `EventSheet` (`EventFile = PrintTest`) on `Game`; the console shows `scene started`, `tick` each second, and `T pressed` on `T`; `ManagerProbe` logs `my prints` (0 → 1 on `T`).

### 22. Slider trigger + toggle (MVP)

**Status: DONE** — `when slider <thing> changes` fires whenever the named `Slider`'s value changes (polled each tick), and `toggle <thing>` flips a target's visibility (`Text.enabled` for a Text, else `GameObject.SetActive`). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `TriggerTypes.cs` — `TriggerKind.SliderChanged`
- [x] `Triggers.cs` — classify `when slider <thing> changes` (checked before the generic `<var> changes`)
- [x] `EventRuntime.cs` — poll the slider value each tick (`PollSliderValue`), fire on change; `ActionVerb.Toggle` execute
- [x] `Actions.cs` — `Toggle` verb + `toggle <thing>` parse
- [x] `UITest.events` — `when slider HealthBar changes` + `toggle GameText` demo

**Notes**
- The slider is polled via `World.FindActor(name)` + `GetComponent<Slider>()`; a missing slider never fires (NaN guard).
- `toggle light` flips the whole GameObject (the Misty C# API has no per-component Light toggle); `toggle` on a Text flips `Text.enabled`.

**Files**
- `My project\Assets\EventManager\TriggerTypes.cs`, `Triggers.cs`, `EventRuntime.cs`, `Actions.cs`
- `My project\Assets\EventManager\GameFiles\UITest.events`

**Acceptance**: drag the `HealthBar` slider → console prints `slider changed`; press `Y` → `Y: toggle GameText` and the GameText visibility flips.

### 23. Collisions / distance (MVP)

**Status: DONE** — conditions `<subject> is [not] near <thing> [by <dist>]`, `<subject> is touching <thing>`, `<subject> is above <thing> [by <dist>]` (X/Z distance, side touch, Y height), plus an enter-edge trigger `when <subject> is near <thing> [by <dist>]`. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Conditions.cs` — `Near` / `Above` / `Touching` kinds; parse `<subject> is [not] near/above/touching <thing> [by <dist>]`; evaluate via `World.Distance2D` / `IsTouching` / `Height`
- [x] `TriggerTypes.cs` — `TriggerKind.Near` + `Subject` / `Distance` / `HasDistance`
- [x] `Triggers.cs` — classify `when <subject> is near <thing> [by <dist>]`
- [x] `EventRuntime.cs` — poll the near edge each tick (`ResolveTriggerSubject`)
- [x] `CollisionTest.events` acceptance sheet; `ManagerProbe` logs `my hits`

**Notes**
- `near` measures X/Z only (Y ignored); `above` measures Y. A missing `by` defaults to 2 m for `near`, 0 for `above`.
- A missing subject/target resolves to null; `Distance2D` returns `double.MaxValue` (never near) and `IsTouching` returns false — fail-safe.
- `me is touching <thing>` uses a 0.5 m overlap in `MistyWorld.IsTouching` (no real collider side-probes in the MVP).
- `<subject>` may be `me`, `other`, or a thing name.

**Files**
- `My project\Assets\EventManager\Conditions.cs`, `TriggerTypes.cs`, `Triggers.cs`, `EventRuntime.cs`
- `My project\Assets\EventManager\GameFiles\CollisionTest.events`

**Acceptance** (use `Main.scene`, which has `Player`/`Enemy`): put an `EventSheet` (`EventFile = CollisionTest`) on `Enemy`; walk `Player` within 3 m of `Enemy` → console prints `near Player` and `ManagerProbe` logs `my hits` (0 → 1).

### 24. In-range + line-of-sight (MVP)

**Status: DONE** — condition `<subject> is [not] in range of <target>` (XZ distance vs `my attack range`, default 0.5 m), trigger `when <subject> sees <thing> [by <dist>]` (enter edge = XZ distance + raycast line-of-sight), and a fix so `above` fails safe when subject/target is missing. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Conditions.cs` — `InRange` kind; parse `<subject> is [not] in range of <thing>`; evaluate vs `my attack range`; `Above` null guard
- [x] `IEventWorld.cs` / `MistyWorld.cs` — `CanSee(from, to)` (`Physics.Raycast`; target self-hit or clear path = seen); `NullEventWorld.CanSee` = false
- [x] `TriggerTypes.cs` / `Triggers.cs` — `TriggerKind.Sees`; classify `when <subject> sees <thing> [by <dist>]`
- [x] `EventRuntime.cs` — poll the sees enter edge
- [x] `CollisionTest.events` — `me is in range of Player`, `when me sees Player by 8`, `me is touching Player`

**Notes**
- `in range of` reads `my attack range` (metres); a unit that never set it defaults to 0.5 m (Flax's 50 cm melee reach).
- `sees` needs colliders to block (same requirement as Flax `me sees`); a clear path or a hit on the target itself counts as seen. Default sight distance 8 m.
- `above` now returns false when subject or target is missing (so `me is not above Missing` → true).

**Files**
- `My project\Assets\EventManager\Conditions.cs`, `IEventWorld.cs`, `MistyWorld.cs`, `TriggerTypes.cs`, `Triggers.cs`, `EventRuntime.cs`
- `My project\Assets\EventManager\GameFiles\CollisionTest.events`

**Acceptance** (Main.scene): put `EventSheet` (`EventFile = CollisionTest`) on `Enemy`; approach `Player` → `sees Player` (≤8 m, clear path), `near Player` (≤3 m), `in range of Player` (≤`my attack range`).

### 25. Typewriter text (MVP)

**Status: DONE** — `type text "..." into <thing> speed <n>` reveals a `Text` label one character at a time at N chars/sec (`speed 0` = instant), and `when text [of <thing>] finishes` fires once at the end. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `SheetInstance.cs` — `TypingState` + `Typing` list
- [x] `EventRuntime.cs` — `TypeTextNode` → `RunTypeText` (resolve Text, start typing or instant); `TickTyping` advances the reveal each tick and enqueues `TextFinishes`
- [x] `TriggerTypes.cs` / `Triggers.cs` — `TriggerKind.TextFinishes`; classify `when text [of <thing>] finishes`
- [x] `UITest.events` — `I` types into `Label`; `when text finishes` prints

**Notes**
- The reveal is tick-based (`Accumulator += delta * cps`); a destroyed target drops out.
- Click-to-skip (show the rest) is not implemented in the MVP.
- `speed 0` (or negative) shows the whole line at once and fires `text finishes` immediately.

**Files**
- `My project\Assets\EventManager\SheetInstance.cs`, `EventRuntime.cs`, `TriggerTypes.cs`, `Triggers.cs`
- `My project\Assets\EventManager\GameFiles\UITest.events`

**Acceptance** (Test.scene): press `I` → `Label` types out "Hello, traveler." at 20 cps; console prints `text finished` when done.

### 26. Goto (navmesh) (MVP)

**Status: DONE** — `goto <thing>` / `goto there` walk the baked nav mesh via `NavMeshAgent` (`speed <n>` = m/s, `by <n>` = stopping distance in m, default speed `my Speed` = 1.0), and `when path blocked` fires on `PathInvalid`. Falls back to a straight-line step when the actor has no `NavMeshAgent` / no baked mesh. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `IEventWorld.cs` / `MistyWorld.cs` — `SetDestination(actor, target, speed, stop)`, `PathBlocked(actor)`, `GroundPoint()` (mouse raycast); `NullEventWorld` stubs
- [x] `Actions.cs` — `Goto` verb + parse (`goto <thing|there> [by <n>] [speed <n>]`; `facing forward` ignored)
- [x] `EventRuntime.cs` — `Goto` execute (navmesh with straight-line fallback); `TriggerKind.PathBlocked` polled
- [x] `TriggerTypes.cs` / `Triggers.cs` — `PathBlocked`; classify `when path blocked`
- [x] `GotoTest.events` + `ManagerProbe` logs `my arrived`

**Notes**
- Requires a `NavMeshAgent` component on the actor and a baked nav mesh in the scene; without them, `goto` degrades to a single straight-line step (Flax's "no mesh → straight line").
- Units: `speed` and `by` are metres / m·s⁻¹ (Flax cm ÷ 100); default speed `my Speed` = 1.0.
- `goto there` raycasts the mouse to the ground (first hit within 1000 m).
- `facing forward` is ignored (the `NavMeshAgent` already turns the body).

**Files**
- `My project\Assets\EventManager\IEventWorld.cs`, `MistyWorld.cs`, `Actions.cs`, `EventRuntime.cs`, `TriggerTypes.cs`, `Triggers.cs`
- `My project\Assets\EventManager\GameFiles\GotoTest.events`

**Acceptance** (scene with baked mesh + `NavMeshAgent` on the sheet actor): press `G` → actor walks to `Player`; `ManagerProbe` logs `my arrived` (0 → 1 within 0.5 m); `path blocked` prints if the mesh refutes the route.

### 20. Music (MVP)

**Status: DONE** — `play music "<name>"` / `loop music "<name>"` play a pre-authored looping `AudioSource` (named bank, one track at a time), `play music random from "a, b"` picks one clip, and `when "<name>" is done` fires when that source stops. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — `PlayMusic` / `LoopMusic` verbs; parse `play|loop music "<name>"` and `play|loop music random from "a, b"`
- [x] `EventRuntime.cs` — `currentMusic` (one track at a time, stops the previous); `PickRandom`; `TriggerKind.SoundDone` polled from `AudioSource.isPlaying`
- [x] `TriggerTypes.cs` / `Triggers.cs` — `SoundDone`; classify `when "<name>" is done`
- [x] `MusicTest.events` + `ManagerProbe` logs `my tracks`

**Notes**
- The Misty C# preview `AudioSource` has **no runtime clip loading** (no `clip` setter / `PlayOneShot`), so music uses pre-authored looping sources named after the clip (same named-bank pattern as `play sound`).
- `play music` and `loop music` are equivalent here (both loop); `play music` stops the previous track first.
- Music-fade edges are not implemented (no fade coroutine); `when "<name>" is done` covers the stop edge.

**Files**
- `My project\Assets\EventManager\Actions.cs`, `EventRuntime.cs`, `TriggerTypes.cs`, `Triggers.cs`
- `My project\Assets\EventManager\GameFiles\MusicTest.events`

**Acceptance**: add a music-bank object named `theme` with an `AudioSource` + looping clip, put `EventSheet` (`EventFile = MusicTest`) on any actor; press `M` → `theme` plays (looping), `ManagerProbe` logs `my tracks` (0 → 1); stop the source → `theme done` prints.

### 19. Animations (MVP)

**Status: DONE** — `play anim "<name>" [on <thing>]` / `loop anim "<name>" [on <thing>]` plays an `Animator` state. Verified `Animator.Play(string)` exists in the Misty 0.5.0 build.
- [x] `ActionVerb.PlayAnimation`; `Actions.Parse` handles `play anim` / `loop anim` (with optional `on <thing>`)
- [x] `EventRuntime.Execute` resolves the target (To → Me) and calls `Animator.Play(state)`; warns once if no Animator
- [x] `AnimationTest.events` acceptance sheet; `ManagerProbe` logs `my anims`

**Notes / limitation**
- The clip/state must be authored on the `Animator` component in the editor; `Animator.Play(stateName)` jumps to that state (layer -1 searches every layer).
- `stop anim`, `set anim speed`, and the `when anim "<name>" ends/starts/reaches/hits` triggers are deferred (no runtime handler / no clip-event API in the preview).
- `loop anim` is treated the same as `play anim` for MVP (looping depends on the authored state's clip).

### 13. Stretch (v2) — not part of MVP

Priority order (1–6 done; 7 RTS remains):
1. [x] Collisions/distance (`touches`, `overlaps`, `near`) — Tasks 23/24 (distance checks, XZ touch, LOS).
2. [x] Navmesh `goto`/`arrives`/`sees` — Task 26 (`NavMeshAgent` + `when path blocked`).
3. [x] Animations (`play anim`, `anim ends`) — Task 19 (`Animator`).
4. [x] Audio (`play sound`, `music`) — Tasks 17/20 (`AudioSource` named bank).
5. [x] UI (`show text`, `hide`, buttons, slider, image color, typewriter) — Tasks 18/22/25.
6. [x] Scene load/restart (`load scene`, `restart scene`) — `SceneManager.LoadScene`; `restart scene` uses `EventManager.SceneName` (set in Inspector); `SceneTest.events`.
7. RTS (selection, resources, fog, production, orders) — large v2, broken into sub-tasks below.

### 13.7 RTS sub-tasks (v2)

**13.7a — Selection** (`select me` / `select <unit>` / `select all <unit>` / `select units near me by <n>` / `deselect …`; `when <thing> is selected` / `is deselected`; `when selection changes`; `when control group <n> is pressed` / `is held`; `me is selected`; `set my Selectable to 0`).

**Status: DONE (verified headlessly; the click and drag layer has not been run in Play).** `Selection.cs` is the set (Flax `Runtime/Selection.cs`), `ClickSelect.cs` / `BoxSelect.cs` are the click and drag decision halves (Flax `Runtime/ClickSelect.cs` / `Runtime/BoxSelect.cs`), `SelectionInfo.cs` is the scope helper (Flax `Runtime/SelectionInfo.cs`), and `EventRuntime.Selection.cs` is the bridge: the 1-0 key poll, the click ray, the marquee projection, the `select` / `deselect` verbs, `set my control group to <n>` (which parsed and did nothing before) and the `selected …` dispatch. The language is wired: `when <thing> is selected` / `deselected`, `when selection changes`, `when control group <n> is pressed` / `held`, `me is selected`, `selection count is <n>`, `my selected kind` / `unit` / `building` as values and as `is <kind>` tests, `selection is all units|buildings|<kind>`, `my control group <n> is assigned`, and `selected units|buildings|<order>` for the verbs that exist (goto, move, stop moving, face, look at, still, wander, teleport — 13.7c/d's order verbs join that table as they land).

Notes from the port:
- Flax's `GlobalHost` exclusion is dropped (Misty has no controller actor), and `set my control group to <n>` reads the live selection instead of asking a global host: a non-empty selection becomes the group, an empty one means the acting actor alone.
- Keys 1-0 are `D1`…`D0` in the key table (`KeyNames` gained the D-digit spellings) and a bare digit works too. Shift + number assigns; a bare number recalls.
- Buildings are boxed by the eight corners of their own `localScale` box — Misty's colliders and renderers expose no bounds — and `my Building` is what marks one.
- No drawing: Flax paints selection boxes as UI images and turns ring prefabs on. Misty has no canvas and no ring art, so `Selection.OnActorSelected` / `OnActorDeselected` are the hook a scene's own UI binds to.
- The marquee's `Friendly` filter reads the fog grid (`BoxSelect.IsFriendly`, 13.7e), so a drag keeps only the local player's own visible actors; teams as a separate concept (13.7g) are still unported, and `my Player` is the team answer fog reads.
- Verified: 136 checks in the compile harness (set, groups, words, click table, marquee math, scope/shape) and `SheetSweep` over 52 sheets (286 action lines, 40 conditions, 0 unreadable), plus `GameFiles/SelectTest.events`.

Split into three, in this order:
- **The set** (pure, `Runtime/Selection.cs`): the selected list in selection order, `Select` / `Deselect` / `Clear` / `ReplaceSelection` / `Forget`, ten control groups with assign / recall / add / remove / clear / assigned, `PollControlGroupKeys` over keys 1–0 with Shift assigning, and the `OnActorSelected` / `OnActorDeselected` / `OnSelectionChanged` callbacks the triggers read. Files: new `Selection.cs`, `IEventWorld.cs` / `MistyWorld.cs`, `TriggerTypes.cs` / `Triggers.cs` (`Selected`, `Deselected`, `SelectionChanged`, `ControlGroupPressed`), `EventRuntime.cs` (execute the already-parsed `SetControlGroupNode`), `Conditions.cs` (`Selected` and the selection conditions), `Parser/EventParser.cs` (the `my selected …` values).
- **Click and box** (`Runtime/ClickSelect.cs`, `Runtime/BoxSelect.cs`): `my Selectable` (0 opts a sheet out; `my Building` reads the same flag), plain click replaces, Shift toggles, a ground click clears, and the drag rectangle that selects every friendly on-screen candidate whose projected box it covers. Files: new `ClickSelect.cs` / `BoxSelect.cs`, `EventRuntime.cs` (the per-frame poll). Fidelity limit: Flax's `SelectionBoxes.cs` paints the boxes as Flax `Image` controls and `Selection.OnActorSelected` turns selection rings on — Misty has no canvas and no ring art, so the hit test ports and the drawing does not; a scene that wants boxes adds its own UI later.
- **Scope** (pure, `Runtime/SelectionInfo.cs`): `selected units …` / `selected buildings …` / `selected …`, plus `my selected unit` / `building` / `kind` / `count`, `selection is all units|buildings|<kind>` — first unit, first building, the all-of-a-kind tests, and the kind name normalized out of an `.events` name.
- Acceptance: `SelectTest.events` — `select me`, `when me is selected` prints, a box drag selects two, `set my control group to 1` then `1` recalls it.
- Source: `Runtime/Selection.cs`, `Runtime/ClickSelect.cs`, `Runtime/BoxSelect.cs`, `Runtime/SelectionBoxes.cs`, `Runtime/SelectionInfo.cs`, `Runtime/ActionWords.cs` (`SelectAction`, `DeselectAction`), `Bridge/FlaxActions/FlaxActions.Selection.cs` (`ExecuteSelect`, `ExecuteDeselect`, `ExecuteOnSelection`).

**13.7b — Resources** (`Resources.events` → `set Resources to "Minerals, Gas, …"`; resource globals; `when resources change`; `when Minerals becomes <n>`; `can afford <building>` / `enough <res> for <thing>`; `<Building>Cost`; `add <n> to <res>`).

**Status: DONE (verified headlessly; the acceptance sheet has not been run in Play).** `ResourceManager.cs` is the port of Flax's `Runtime/ResourceManager.cs`: the declared list and its aliases, `Snapshot`, `CostsOf` over `<Name>Cost` / `<Name><Resource>Cost`, `CanAfford` (supply included), `SupplyCap`, and the per-player banks (`BankName` / `BankValue` / `WriteBank`, 1-based so player 2's stockpile is `Player2 Minerals`). `GameFiles/Resources.events` is the data file; the bridge parses and reads it before the other sheets (and again on hot reload), so `set Supply Used to 5`, `increase Supply Max by 8` and `add 5 to minerals` all reach one canonical global — the `ResourceManager` shell in `Parser/SystemStubs.cs` is gone. `when resources change` is a polled trigger (`TriggerKind.ResourceChanges`) over the signature of every declared resource: one event per tick in which any of them moved, and the first tick only records the baseline. `can afford <building>` and `enough <res> for <thing>` are real conditions (`ConditionKind.CanAfford` / `EnoughFor`), the resource spelling canonicalised at parse time. Reads and writes canonicalise through `EventContext.Read` / `Write`, and an unset resource reads 0 without the read-before-set warning. The two rows that already worked keep working through the generic variable machinery (`when Minerals becomes <n>` is the ordinary `becomes` edge, `add <n> to Minerals` the ordinary `add`), and the registry now says exactly that.

Notes from the port:
- The data file adds its spellings on top of the built-ins (`mineral`, `supply used`, `food`, `ru`, …), so it renames nothing the existing sheets already use; a file that declares nothing restores the built-in nine.
- Supply is a cost too: `<Building>SupplyCost` (or `<Building>SupplyUsedCost`) is checked against `Supply Used` + `SupplyCap`, so a Barracks that needs 2 supply is refused at the cap.
- **The stockpile is per sheet, not per game.** A resource is an ordinary global, and Misty keeps its globals on the `SheetInstance` (`SheetInstance.Variables`), so `add 100 to Minerals` on one sheet writes *that* sheet's store and is invisible to every other sheet: `when resources change` on another sheet never fires, and `Minerals is higher than 50` there reads 0. Flax had one shared `EventVariables`, so this is the one place the economy does not port verbatim. A game therefore keeps its economy on one sheet — the controller — and puts `when resources change`, `can afford`, `enough … for …` and the stockpile writes on that same sheet; a HUD sheet that only reads `Minerals` sees 0 unless it writes the number itself (or is the same sheet). Reading and writing across sheets, if a game really wants it, is a separate task.
- Wiring the table exposed a typo in `UITest.events`: `set progress Fill to 0.5` only parsed because the stub accepted any words before `to` as a resource name. It is now `set progress of Fill to 0.5`.
- Verified: 191 checks in the compile harness (including two sheets keeping two stockpiles) (names and aliases, the cost table, supply, the snapshot, the banks, the data-file reload, the words, the parse) and `SheetSweep` over 56 sheets (`297 action lines, 46 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable`), exit 0. **Not verified:** anything in Play — the Console lines, `when resources change` on a live sheet, and the label updates.

Scope, from `Runtime/ResourceManager.cs` (which is 456 lines, not the registry table the task used to imply):
- The data file `Resources.events`: `Resources` (the ordered list), `ResourceAliases`, `SupplyUsedResource`, `SupplyCapResource`, `SupplyCapFallbackResource`, `DefaultCostResource`. Canonical names plus aliases, so `Supply`, `Supply Used` and `SupplyUsed` are one slot.
- Read through the globals the sheets already write (`Read` / `ReadNumber` / `TryReadAt`), `Snapshot` for the change trigger, `CostsOf` over `<Name>Cost` per resource (a building can cost two resources), `CanAfford`, `SupplyCap` / supply used, and the per-player banks (`BankName` / `BankValue` / `WriteBank`) that 13.7d's train and research charge.
- `when resources change` raises once per tick in which a declared resource moved; the `<res> becomes <n>` forms stay on the generic variable trigger and only need their registry rows rewritten to say so.
- Files: new `ResourceManager.cs`; `EventManager.cs` (load `Resources.events` with the data files — it already special-cases `WeaponData` by name); `TriggerTypes.cs` / `Triggers.cs`; `Conditions.cs` (`CanAfford`, `enough <res> for <thing>`); `EventRuntime.cs`; `Parser/WordRegistry.cs`; `GameFiles/ResourceTest.events`.
- Acceptance: `GameFiles/ResourceTest.events` — `add 100 to Minerals` (spelled `minerals`, through the alias), `when resources change` prints and counts once per change, `enough Minerals for Barracks` / `enough Gas for Barracks` follow `BarracksCost` / `BarracksGasCost`, `can afford Barracks` adds the supply clause (`BarracksSupplyCost` against `Supply Used` / `SupplyMax`), and a building with no cost variable (`Factory`) always has enough.

**13.7c — Orders** (queue, order verbs, right-click defaults, rally points).

**Status: 13.7c-1 to 13.7c-5 DONE (verified headlessly).** The order verbs, the three published order read-backs and the three order edges all describe what runs. Registry rows that still describe behaviour no code has (each warns once and changes nothing today): `set rally point to <target>` (13.7c-5). Already in place and to be built on, not rebuilt: `goto <thing> [by <n>] [speed …]` / `move` (straight line or NavMesh route; `IEventWorld.SetDestination(actor, target, speed, stopDistance)` already takes the stop distance an attack approach needs), `when path blocked` + `World.PathBlocked`, `me is in range of <target>` reading `my attack range`, and the `wander` / `still` / `face` state from 27c-2 that every order has to clear.

Split into five; each ships its own sheet. Re-read the Flax file named against every part before writing it.

##### 13.7c-1 — The queue (`Runtime/OrderManager.cs`, pure) — **DONE**
Flax's `Runtime/OrderManager.cs` holds no engine types, so it ports almost verbatim as `My project/Assets/EventManager/OrderManager.cs` and can be driven from a headless harness before a single verb exists.
- [x] `UnitOrderKind` — `None`, `Move`, `AttackMove`, `Attack`, `Gather`, `Repair`, `Build`, `Hold`, `Stop` (`Build` stays unused until 13.7d).
- [x] `UnitOrder` — `Kind`, canonical `Name` (`move`, `attack-move`, `attack`, `gather`, `repair`), `Target` actor, `TargetName` (or `there`), `HasPositionTarget`, plus the captured clicked point (`HasPoint` / `PointX/Y/Z`, `SetPoint`). Capturing the point is what lets a queued or selection-wide order keep the spot it was given instead of reading the last click when it finally starts.
- [x] `UnitOrderQueue` — `Items` (FIFO, `[0]` is current), `IdleOrder` (`""` / `"stop"` / `"hold"`), and the rally fields (`RallyTarget`, `RallyTargetName`, `RallyHasPoint`, `RallyX/Y/Z`). One queue per unit object, in a `Dictionary<object, UnitOrderQueue>`.
- [x] `StartOrder` (replace everything, raise `OrderStarts`), `AddOrder` (append; starts the unit when the queue was empty), `Complete` (drop `[0]`, raise `OrderCompletes` for the finished order then `OrderStarts` for the promoted one), `Stop` (`IdleOrder = "stop"`), `Hold` (`"hold"`), `Clear` (silent), `ReportPathBlocked` (`PathBlocked` push carrying the order's name and target), `Destroyed` / `Reset`.
- [x] Read-backs: `CurrentOrderName` (`idle` / `stop` / `hold` / the order's name), `OrderTargetName`, `CurrentOrderOf`, `OrderCount`, `OrderNames`, `HasOrders`, `IsHolding`.
- [x] `Publish` mirrors `current order`, `order target` and `order queue` as per-actor variables whenever the queue changes, so the sheet reads one source of truth and `my current order is attack-move` needs no condition word of its own.
- [x] Pace and reach, in metres: `MoveSpeedOf` (`my Speed`, then `my MoveSpeed`, else 1.0 — Flax's 100 cm/s), `DeclaredAttackRange` (`my attack range`, then `my AttackRange`), `DefaultRangeFor(attackType)`, `AttackRangeOf`, `StopDistanceFor` (declared range → ranged default → 0 = walk into contact), `ApproachPoint` (a point one range short of the target on the straight line, never past it), constants `DefaultAttackRange` 0.5, `DefaultInteractionRange` 0.6, `DefaultRangedAttackRange` 3.
- Source: `Runtime/OrderManager.cs` (`UnitOrderKind`, `UnitOrder`, `UnitOrderQueue`, `OrderManager`).
- Fidelity limits: Flax's `AttackRangeOf` falls back to the unit's attack type (`melee` 0.5 / `ranged` 3). Misty has no attack-type table yet — `Conditions.InRange` hard-codes `my attack range` else 0.5 — so either port the type read with this part or keep the melee default and say so; do not leave the ranged default unreachable while the registry claims it.
- Files: `OrderManager.cs` (new), `EventRuntime.cs` (`Orders` field), `TriggerTypes.cs` (the push signals it raises).
- Acceptance: a headless harness over the queue (issue / append / promote / stop / hold / clear / path blocked / the published mirrors), like `Wanderer.cs` got in 27c-2.
- **Landed:** `OrderManager.cs` is the whole of Flax's file — the enum, `UnitOrder` (with the captured point), `UnitOrderQueue` (with the rally fields), the queue verbs, the read-backs, the pace/reach helpers and the rally setters — with distances in metres (`DefaultAttackRange` 0.5, `DefaultInteractionRange` 0.6, `DefaultRangedAttackRange` 3, `DefaultMoveSpeed` 1). `EventRuntime.Orders` holds the one instance, `RaisePush(actor, signal)` is the new (virtual) delivery seam Flax called directly, `TriggerKind.OrderStarts` / `OrderCompletes` are the two new pushes and `EventContext.Variables` was added so `AttackRangeOf(context)` can read `my attack range`.
- **Deviations:** (1) `EventRuntime` is spelled `global::EventRuntime` in the signatures because `Parser/SystemStubs.cs` declares a static `Game.EventRuntime` and this class is in `namespace Game`. (2) There is no `AttackTypes` table, so `IsRanged` reads the authored `my attack type` text and treats anything but `ranged` as melee — which makes the 3 m ranged default reachable and keeps Flax's melee default for every sheet that wrote nothing. (3) There is one range rule: `me is in range of …` (`Conditions.InRange`) now calls `OrderManager.AttackRangeOf(context)` instead of hard-coding "declared range else 0.5", so the condition, `AttackRangeOf` and `StopDistanceFor` cannot disagree — the same helper also accepts the `AttackRange` spelling and ignores a zero/negative declared range. **Behaviour change:** a sheet that writes `my attack type` `ranged` and no range now counts as 3 m in that condition (it said 0.5 m before); every sheet that declares `my attack range` or neither is unchanged. The condition path itself is not exercised headlessly (the harness cannot construct actors for `FindActor`/`Distance2D`), so it is covered by compile + sweep only. (4) `ReportPathBlocked` reports the current order's name, or `move` when nothing is active (Flax's `?.` fallback).
- **Verified:** 22 new harness checks (idle / start + published mirrors / start push / append without a second push / promote + both pushes / idle after the last / path blocked / stop / hold / clear / three pace reads / melee-ranged-declared reach / two approach points / three rally reads), the pushes captured through a `CaptureRuntime : EventRuntime` subclass — 213 checks in total, `ALL OK`. No Play mode: nothing calls the queue yet, so there is no in-editor behaviour to see until 13.7c-2.

##### 13.7c-2 — The authored verbs (`attack`, `attack-move`, `gather`, `repair`, `stop`, `hold position`, `add order to queue`, `clear orders`) — **DONE**
Port `Bridge/FlaxActions/FlaxActions.Orders.cs` verb by verb. Every one of them needs the acting unit's own sheet and warns once (no body to move) otherwise.
- [x] `attack-move to <target|there>` — resolve the target, start the order, walk it at `MoveSpeedOf`; arrival completes the order and the sheet's `me is in range of …` decides when to swing.
- [x] `attack <target|there>` — close to `StopDistanceFor` and stop there; a target already inside that range is not walked into. Flax gates the pair through `AirTargeting.Refusal`; that table does not exist here yet, so either port the matchup gate with 13.7f or leave the warning hook in place and note it.
- [x] `gather <node>` — warn when the actor is not tagged as a resource node (`my ResourceNode` / `my NodeAmount`), then walk to `DefaultInteractionRange` of it. The mining stays authored, on the node's own sheet.
- [x] `repair <target>` — warn when the ally is not damaged (`my Health` below `my MaxHealth`, read through whatever spelling the sheet used), then walk to `DefaultInteractionRange`. The healing stays on the sheet's own `me is near …` block.
- [x] `stop` — halt the walk, drop current and queued orders, `IdleOrder = "stop"`.
- [x] `hold position` — halt, `still` (Flax `Wander.SetStill`), `IdleOrder = "hold"`. This is the one order verb that parks the body rather than moving it, and the reason `still` exists.
- [x] `add order to queue` — append a copy of the current order behind it; a quiet warn-once when there is nothing to copy.
- [x] `clear orders` — halt and drop both lists without writing an idle order.
- [x] Target resolution shared by all of them: an actor by name, or `there` from the last clicked ground point (which warns once when nothing has been clicked).
- [x] Wander tie — Flax calls `Wander.Clear` in `attack-move`, `attack`, `gather`, `repair`, `stop`, `clear orders` and in every right-click order, because an order owns the body. Call `ClearWander(sheet)` in the same places here; `hold position` writes the still/face state instead. A `goto` an order issues must also reset the agent first, exactly as 27c-2's path-reset fix does.
- Source: `Bridge/FlaxActions/FlaxActions.Orders.cs` (`StartAttackMove`, `StartAttack`, `StartGather`, `StartRepair`, `StopOrder`, `HoldPosition`, `AddOrderToQueue`, `ClearOrders`, `TryResolveOrderTarget`, `BeginOrderMove`).
- Files: `Actions.cs` (verbs + parse), `EventRuntime.cs` (apply + the order walk), `Parser/WordRegistry.cs` (rewrite the rows from the code that then exists), `GameFiles/OrderTest.events`.
- Acceptance: `OrderTest.events` — `attack-move to Enemy` then `when order completes` prints; `hold position` then `me is still`; a second order replaces a wander.
- **Landed:** `EventRuntime.Orders.cs` (new partial) holds the eight verbs, the shared target resolution, the one walk path `BeginOrderMove` and the per-tick `TickOrderWalks`; `Actions.cs` gained the verbs and their parse shapes (`attack`, `attack-move`/`attack move`, `gather [from]`, `repair`, bare `stop`, `hold position`, `add order to queue`, `clear orders`); `SelectionInfo.AllowsOrderScope` lets all eight run under `selected units …`; `SheetInstance` gained `WalkOrder` / `WalkCompletesOrder` / `OrderHandled`; `AirTargeting.TargetOf` now reads the active order's target (the 13.7f seam closed); `GameFiles/OrderTest.events` is the acceptance sheet; the eight registry rows describe what the code does.
- **How completion works here:** Flax's bridge polled pending orders; this port does the same in `TickOrderWalks`, once per tick after the bodies have moved — the current order completes at 0.5 m (or when its agent finishes), the order promoted behind it starts its own walk, and a body with no NavMeshAgent is stepped along the straight line (Flax's `DirectRoute` fallback). A new order forgets the previous order's walk before it replaces the queue — an `attack` on a target already in range halts the old walk outright — so the poll can never complete a fresh order against the destination the last one walked to.
- **Deviations:** (1) `RightClickOrders` is 13.7c-4, so the gather/repair pre-checks are local helpers reading the target's own `my NodeAmount` / `my ResourceNode` and `my Health` against `my MaxHealth`. (2) `there` is `World.GroundPoint()` taken when the order runs — Misty has no stored last click — and the order captures that point, so a queued copy keeps the spot. (3) Misty's world has no route query to refute a path, so an order never raises `when path blocked` itself; a refused destination walks straight, exactly as `goto` does. (4) `attack` refuses a pair the matchup table forbids through `AirTargeting.Refusal` (one warning), while `attack-move` still travels. (5) A hand-issued `goto` **drops the unit's orders** (`Orders.Clear`) as well as its order walk: a scripted `goto` and an order cannot both own one body, and leaving the order current would make the poll reissue it next tick, walk the body back to the order's destination and complete it there. A sheet that wants the queue to survive a walk uses `attack-move` / `gather` / `repair` (or says `clear orders` and walks itself).
- **Verified:** 11 new harness checks (all eight parse shapes, `stop` vs `stop moving`, the selection scope) — 224 checks in total, `ALL OK`; `SheetSweep`: 57 sheets, 320 action lines, 53 conditions, 0 unreadable. **Not run in Play:** the walks, `me is still` after `hold position`, and the arrival completion have not been watched in the editor — `OrderTest.events` still needs a scene with a unit, an Enemy, a Tank and a MineralField.

##### 13.7c-3 — Order conditions and triggers — **DONE**
- [x] `when order completes`, `when <order> order completes` (named kind), `when queued order starts` — new `TriggerKind` members (`OrderCompletes`, `OrderStarts`) fed by the pushes `OrderManager` already raises, with the order's name carried as the signal's `Name` so the `<order>` form filters on it. `when path blocked` already exists and needs only to keep reading the current order.
- [x] `my current order is <order>`, `my order target is <target>`, `my order queue is <n>` — these parse today as plain variable comparisons against unset locals, so either make the published mirrors do the work (nothing to write beyond the registry row) or give them a real condition kind; do not ship two paths that can disagree.
- [x] Rewrite the six registry rows so each says what the code does, including that `stop` and `hold` read back as the current order and that a completed queue reads `idle`.
- Source: `Runtime/OrderManager.cs` (`Raise`, `Publish`), `Runtime/Triggers.cs` (the order trigger rows).
- Files: `TriggerTypes.cs`, `Triggers.cs`, `EventRuntime.cs`, `Parser/WordRegistry.cs`.
- Acceptance: `OrderTest.events` gains the named form (`when attack-move order completes`) and a queued pair (`add order to queue`, `when queued order starts`).
- **Landed:** `TriggerClassifier` classifies the three forms onto the `TriggerKind.OrderCompletes` / `OrderStarts` pushes 13.7c-1 already declared (no new enum members), carrying the order's canonical name in `RequireName` for the named form; `EventRuntime.Matches` filters those two pushes on the name only when one is written, so `when order completes` answers every order and `when attack-move order completes` answers one. The three order read-backs needed no code at all: they already parse as ordinary comparisons against the locals `OrderManager.Publish` writes (`current order`, `order target`, `order queue`), which is the single path the task asked for — no second condition kind was added. `GameFiles/OrderTest.events` gained the three edge triggers beside its timed polls, and the six registry rows describe what runs.
- **Deviations:** (1) `when queued order starts` fires for *any* order that becomes current, not only one promoted out of a queue — `StartOrder` and `Complete` raise the same push, so a freshly issued or shifted-in order answers it too. The registry row says so; a sheet that wants only the promoted edge filters inside the block with `my current order is …`. (2) `stop`, `hold position` and `clear orders` raise no `OrderCompletes`: the order was cancelled, not completed, so those three words only change what `my current order` reads back (`stop` / `hold` / `idle`). (3) The named form accepts any word as the order name (`when banana order completes` parses and never fires) instead of validating against a list, so 13.7d's `build` orders need no trigger-table change; `queued` is excluded from that shape so `when queued order completes` is not read as an order called "queued" — it stays `Unknown` with the usual once-per-word warning.
- **Verified:** 4 new harness checks (the three forms classify to the right kind and filter word, and `order completes and my Health …` keeps the edge while its `and` condition parses) — 230 checks, `ALL OK`; `SheetSweep`: 57 sheets, 323 action lines, 53 conditions, 0 unset states, 0 unreadable, exit 0. **Not run in Play:** the pushes have still never been delivered in the editor, so nothing has watched `when order completes` fire; `OrderTest.events` needs a scene with a unit, an `Enemy`, a `Tank` and a `MineralField`.

##### 13.7c-4 — Right-click default orders and formations (`Runtime/RightClickOrders.cs`, `Runtime/Formations.cs`)
The StarCraft right click, as a table rather than rules scattered through the runtime. **Depends on 13.7a** (a selection to order) and, for the team test only, on `my Player`; without a selection it is a no-op.
- [x] `RightClickTarget` (`Nothing`, `Ground`, `Enemy`, `Friendly`, `OwnBuilding`, `ResourceNode`) and `Classify(hasActor, hasPoint, isBuilding, samePlayer, isResourceNode, hostile, hidden)`.
- [x] `RightClickOrders.Table` — enemy → attack, ground → move, resource node → gather, damaged friendly → repair, own building → rally point, nothing → no order; plus the `Resolve` overrides (a standing building takes a rally point, a lifted one takes the unit rules, a healthy ally is sent back to no order).
- [x] The enemy test in two halves: same player where a player is authored, else the declared `my Hostile` (`enemy type` writes it, `when all enemies dead` reads it), so a scene with no player data still attacks its enemy sheets.
- [x] `IssueDefaultOrder` over the whole selection: one classification per click, one order per actor (so a drag-selected group all move), shift appends to each queue instead of replacing, and a refused pair warns once for the click rather than once per unit.
- [x] `Formations` — per-unit slots around a group destination (`Formations.Slot(kind, index, count, spacing, dx, dz, out ox, out oz)`), read from `my Formation` / `my FormationSpacing`. A single selected unit, or an actor target, keeps the point unchanged.
- [x] `BeginOrderMove` as the one walk path: actor target snaps to it (or to the approach point at `stopDistance`), a position target uses the order's captured point, a group ground order spreads over the formation, and the walk goes through `World.SetDestination` with a `PathBlocked` report instead of walking through walls.
- [x] Flax's fog and flying branches do not port yet: `HiddenFromPlayer` needs 13.7e, and the flyer branch (`AirPath.IsFlying`, `ChaseAltitude`, `DirectRoute`) needs 27c-4. Leave both out with a comment naming the task rather than porting a stub.
- Source: `Runtime/RightClickOrders.cs`, `Runtime/Formations.cs`, `Bridge/FlaxActions/FlaxActions.Orders.cs` (`IssueDefaultOrder`, `UnitOrderKindOf`, `SamePlayerAs`, `HiddenFromPlayer`, `FormationSlot`, `BeginOrderMove`).
- Files: `RightClickOrders.cs` (new), `Formations.cs` (new), `EventRuntime.cs` (the click hook), `MistyWorld.cs` (the ray/actor hit), `Parser/EventParser.cs` (`selected units <order>` dispatch), `Parser/WordRegistry.cs`, `GameFiles/OrderTest.events`.
- Acceptance: `OrderTest.events` — select two units, right-click ground: both walk, spread over slots; right-click an enemy: both attack; shift-click appends.
- **Landed:** new `RightClickOrders.cs` (`RightClickTarget`, `DefaultOrderKind`, the six-row `Table` with its `Reason`, `RuleFor`, `Classify`, `Resolve`, `IsHostile`, `IsDeclaredEnemy`, `PlayerOf`, `SamePlayerAs`, `IsDamaged`, `IsResourceNode`, `OrderName`, `StartsWalkNow`) and `Formations.cs` (`FormationKind`, `Name`, `TryParse`, `KindFrom`, `SpacingFrom`, `Slot`, `DefaultSpacing`), both in `namespace Game` with no engine types. `EventRuntime.Orders.cs` gained `IssueDefaultOrder` (one ray's worth of classification, one order per selected actor, Shift appends, a matchup refusal warned once for the click, a building taking a rally point with the clicked point kept for 13.7d), `KindOfDefaultOrder`, `FormationSlot` and `TickOrderRightClick` (the ray, then the order), called from `TickSelection` right after the left click so a click-and-order in one frame sees the new selection. `BeginOrderMove` spreads a position destination over the unit's formation slot. The `gather`/`repair` pre-checks and the right click now share one resource-node/damage rule (`RightClickOrders`). `EventManager` needs no change: both files are compiled into the same assembly. `GameFiles/OrderTest.events` gained the group move/attack pair in scripted form, and `Parser/WordRegistry.cs` gained the formation and right-click rows plus the full `selected` order list.
- **Deviations:** (1) Fog was 13.7e when this landed; `IssueDefaultOrder` now passes `hidden: IsFogHidden(...)` and the branch is live (13.7e). (2) Lift-off is 27c-4 and has landed, so `Resolve` is now called with `liftedBuilding: IsLifted(me)`: a standing building takes the rally point, a lifted one takes the unit rules (Flax's `Runtime/LiftOff.cs` check). (3) `SamePlayerAs` reads `my Player` from each actor's own sheet (default 0) instead of Flax's fog grid, which is the same answer an unauthored scene gives; `my Hostile` remains the enemy fallback. (4) The formation shape/gap are read from the acting unit's own `my Formation` / `my FormationSpacing` first, then the sheet's global of the same name, because Misty has no single global store Flax's `variables.GetGlobal` reached. (5) Flax's `AirPath.IsFlying` half of `BeginOrderMove` is now ported: new pure `AirPath.cs` (`IsFlying` = `my unit type` air or an altitude above 0, `ReportsBlocked`, `ChaseAltitude` / `ChaseAltitudeFor`) and the flyer branch in `BeginOrderMove` — an air chase raises the mover's altitude to the target's (`ChaseAltitude`, with the ground captured first), the destination is given at the mover's own ground level so the altitude tick holds it up, the engine is never asked for a NavMesh route (the order's straight-line step walks it, so `when path blocked` can never fire), and the no-agent warning is skipped for it. The NavMesh/straight-line halves for ground units are unchanged.
- **Verified:** 29 new harness checks (the table and `RuleFor`; `Classify` for nothing/ground/node/hostile/hidden/friendly/own building/enemy; the `Resolve` overrides; `StartsWalkNow`; the five order names; `IsResourceNode` on a live `NodeAmount` and a dead one; `IsDeclaredEnemy` both ways; `IsDamaged` against `MaxHealth`; the column/line/wedge offsets and the no-offset cases; `KindFrom`/`SpacingFrom` defaults, local override and `TryParse`) — 259 checks, `ALL OK`; `SheetSweep`: 57 sheets, 327 action lines, 55 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** the right click itself, the formation spread on a real walk, and the shift-append have never been watched in the editor — `OrderTest.events` still needs a scene with a unit, an `Enemy`, a `Tank` and a `MineralField`, and a mouse.

##### 13.7c-5 — Rally points
- [x] `set rally point to <target|there>` on a building: store the target name and, for `there`, the clicked point captured at set time.
- [x] Read-backs used by 13.7d: `HasRallyPoint`, `RallyPointOf`, `RallyTargetNameOf`, `RallyHasPointOf`, `RallyPointPositionOf`.
- [x] The walking half — a newly trained unit taking the rally order — belongs to 13.7d; this part only stores and reads it. Note that 13.7d cannot be accepted without this.
- Source: `Bridge/FlaxActions/FlaxActions.Orders.cs` (`SetRallyPoint`), `Runtime/OrderManager.cs` (`SetRallyPoint`, `Rally*`).
- Files: `Actions.cs`, `Parser/EventParser.cs`, `Parser/WordRegistry.cs`, `OrderManager.cs`.
- Acceptance: `set rally point to there` then the read-backs answer it (the trained-unit walk waits for 13.7d).
- **Landed:** `ActionVerb.SetRallyPoint` and the `case "set"` branch in `Actions.cs` (`set rally point to <target|there>`, the target read with `ReadQualifiedThing` so `nearest Enemy` works), dispatched from `EventRuntime.Execute`. `EventRuntime.Orders.cs` gained `SetRallyPointVerb`: it resolves the target through the same `TryResolveOrderTarget` the order verbs use, captures `World.GroundPoint()` for `there`, warns once on a sheet that never wrote `set my Building to 1`, and calls the one `OrderManager.SetRallyPoint`. `OrderManager.SetRallyPoint` now takes the building's `EventVariables` (optional, so the harness and any older caller still compile) and publishes the mirror locals `rally target`, `rally point` and `rally x` / `rally z` alongside the state the read-back methods already exposed. New acceptance sheet `GameFiles/RallyTest.events`: it declares `my Building`, sets the rally to `there`, polls both read-backs, then replaces the spot with an actor target. The `set rally point` registry row now describes what runs and a `my rally target` value row documents the mirrors.
- **Deviations:** (1) The doc's acceptance read the rally back through `my order target`; this port publishes a `rally target` mirror instead, because the rally and the order queue are different state on the same building and one variable for both would make `my order target` lie about a running production order. (2) `set rally point` is not gated on `my Building` (Flax stored it on any actor): it stores and warns once, so a sheet can set a point before it declares itself a building. (3) There is no stored last click in Misty, so `there` is the live pointer's ground point; when the pointer is over nothing the verb refuses with one warning (as Flax did) rather than storing the world origin. That refusal needed `IEventWorld.TryGroundPoint`, because `GroundPoint()` cannot tell a real hit at the origin from a miss.
- **Verified:** 6 new harness checks (the plain and `nearest` parse shapes; the clicked-spot publish; an actor rally clearing `rally point` while keeping its name; a standing building's read-backs; and the no-hit pointer having no spot to store) — 265 checks, `ALL OK`; `SheetSweep`: 58 sheets, 333 action lines, 58 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no rally point has been set and read in the editor, and no trained unit walks to one (that half is 13.7d); `RallyTest.events` needs a building in the scene.
- **Landed (the walking half — a spawn takes the rally):** `OrderManager.RallyOrderOf(building)` is Flax's `ApplyRally` order as data (`Bridge/FlaxActions/FlaxActions.Prefabs.cs:10`, called from `FlaxActions.Spawn.cs:163`): `null` when the spot has no rally, else a `move` order carrying the rally's actor target and name, or — when the rally was set to `there` — `HasPositionTarget` plus the clicked point. New `EventRuntime.Orders.cs:ApplySpawnRally(context, spawnAt, clone)` asks that manager, starts the order on the clone's own queue through `Orders.StartOrder` and walks it with the same `BeginOrderMove` every other order uses; `SpawnAction` calls it for each clone it makes, so a unit spawned at a barracks with a rally walks away while a bullet fired from a rifle still walks nowhere. The order and the walk are the ordinary move ones, so `when order starts` / `when order completes` answer for it and `13.7d`'s `spawn … at Barracks` now leaves the building moving.
- **Verified (spawn takes the rally):** 4 new harness checks (a spot with no rally sending nothing walking, an actor rally becoming a `move` order to that actor with no point, a clicked rally becoming a point order with its coordinates, and a later actor rally replacing the clicked spot) — 418 checks, `ALL OK`; `SheetSweep`: 68 sheets, 415 action lines, 70 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no unit has been spawned at a rallied building in the editor, so the walk itself has not been watched; `RallyTest.events` needs a building and a template to spawn.

**13.7d — Production / Research** (buildings; `place` / `train` / `research`; construction progress; production and research queues; the production triggers).

**Source:** [Runtime/ConstructionManager.cs](../New/EventManager/EventManager/Source/Game/Runtime/ConstructionManager.cs), [Runtime/ProductionManager.cs](../New/EventManager/EventManager/Source/Game/Runtime/ProductionManager.cs), [Runtime/ResearchManager.cs](../New/EventManager/EventManager/Source/Game/Runtime/ResearchManager.cs), [GameFiles/Upgrades.events](../New/EventManager/EventManager/Source/Game/GameFiles/Upgrades.events), [Bridge/FlaxActions/FlaxActions.Placement.cs](../New/EventManager/EventManager/Source/Game/Bridge/FlaxActions/FlaxActions.Placement.cs). The per-player tech level this task writes is Task 38g; the words `cast` and `put … on cooldown` are Tasks 38e and 38d.

**Status: SLICES 1–2 DONE (verified headlessly).** What runs: the three build statements (`set build progress to <n>`, `add <n> to build progress`, `set build time … to <n> seconds`, each with an optional `of <building>`); `place <building> at <target|Mouse> [on grid [by <n>]]` with the cell grid and footprints; `train <unit> at <building>` with the per-building queue, its cap and its tick; and the four edges `when construction completes` (named or bare), `when <building> starts producing|training <unit>`, `when <building> finishes training <unit>`, `when production queue is empty`; `cancel build [<building>]` / `cancel training <unit> [at <building>]`; and the research half — `research "<name>" [at <building>]`, `cancel research "<name>" [at <building>]` with the refund, the per-building research queue and its tick, the `Player2 <Upgrade>` level globals and the start / finish / empty edges. Not started: the terrain gate and the construction animation. Two items in the old task text belong elsewhere: `lift off` / `land` / `fly to … at …` are 27c-4 (this task only takes the production-pause half it exposes), and `me is airborne` already exists from the jump work.

Split into three:
- **Construction** (`Runtime/ConstructionManager.cs`): `place <X> at <point|Mouse> on grid [by <n>]`, cloning an authored template (`Misty.Object.Instantiate` is already how `spawn` works), the grid (`BuildGridSize`, 64 cm cells) with a per-cell footprint reserved so two buildings cannot overlap, the `my Building` marker (`Building` / `building`), progress 0–100 with completion at 100, `set`/`add` build progress, `when construction completes`, `cancel build`.
- **Production** (`Runtime/ProductionManager.cs`): a per-building training queue, `train <unit> at <building>` charging the cost up front, `cancel training <unit>`, a 5 s default build time (`ProductionBuildTime`) and queue cap 5 (`ProductionQueueCap`), the queue paused while the building is lifted (27c-4), the read-outs `my train time`, `my queue count`, `my train left`, `my queue cap`, `set build time`, and the triggers `TrainingStarted` / `TrainingFinished` / `ProductionQueueEmpty` (`when <building> starts producing`, `when <building> finishes training <unit>`, `when production queue is empty`).
- **Research** (`Runtime/ResearchManager.cs`): `Upgrades.events` rows (name, time, cost, `Requires` building), per-player level globals (`Player2 Stim Pack`, owner only), `research "<name>" at <building>`, `cancel research` refunding what was paid scaled by `ResearchRefund`, and the triggers `ResearchStarted` / `ResearchFinished` / `ResearchQueueEmpty` (`when <building> starts|finishes researching "<name>"`, `when research starts` / `finishes`, `when research queue is empty`).
- Files: new `ConstructionManager.cs`, `ProductionManager.cs`, `ResearchManager.cs` (and `UnitTypes.cs` if 13.7f has not added it by then); `Actions.cs` (place / train / cancel / research verbs); `EventRuntime.cs` (execute the three parsed nodes, tick the queues); `TriggerTypes.cs` / `Triggers.cs`; `Conditions.cs`; `EventManager.cs` (load `Upgrades.events`); `Parser/WordRegistry.cs`; `GameFiles/ProdTest.events`.
- Source: `Runtime/ConstructionManager.cs` (330 lines), `Runtime/ProductionManager.cs` (369), `Runtime/ResearchManager.cs` (715), `Runtime/UnitTypes.cs`, `Runtime/LiftOff.cs` (pause/resume only), `Bridge/FlaxActions/FlaxActions.Placement.cs` (`Place`, `CancelBuild`, `Train`, `CancelTraining`, `ResearchUpgrade`, `CancelResearchUpgrade`).
- Limitation: Flax plays a construction animation on the placed clone (`PlayConstructionAnimation`); Misty has no runtime clip API at load, so the animation stays a sheet concern.
- Acceptance: `ProdTest.events` — `place Barracks on grid`, `when construction completes` prints; `train Marine at Barracks`, `when Barracks finishes training Marine` prints; `research "Stim Pack" at Barracks`, the per-player level global moves.
- **Landed (first slice):** new `ConstructionManager.cs` (progress state per actor, `CompleteAt` 100, `SetProgress` / `AddProgress` / `ProgressOf` / `IsUnderConstruction` / `IsBuilding` / `BuildingOf` / `RegisterPlaced` / `Destroyed` / `Reset`, and the `build progress` mirror) and `ProductionManager.cs` (the `ProductionOrder` / `ProductionQueue` container, `SetBuildTime`, `BuildTimeOf`, `ResolveBuildTime`, `HasQueue` / `QueueCount` / `CurrentUnit` / `BuildingOf` / `Destroyed` / `Reset`, and the `build time` mirror) — both pure, in `namespace Game`, ported from Flax's `Runtime/ConstructionManager.cs` and the queue/build-time half of `Runtime/ProductionManager.cs`. New partial `EventRuntime.Production.cs` holds the two lazily-created managers, `ExecuteSetBuildProgress` / `ExecuteAddBuildProgress` / `ExecuteSetBuildTime`, the `of <building>` target resolver (`ResolveBuildTarget`, with a once-per-word warning), `VariablesFor` (the building's own sheet when it has one) and `BuildingNameOf` (the template a future `place` records, else the actor's name). `EventRuntime.Execute` now dispatches the three node types, which previously fell through to the generic unsupported-action path. `GameFiles/BuildTest.events` is the acceptance sheet; the six registry rows describe what runs and a `my build progress` value row documents both mirrors.
- **Deviations:** (1) The mirror is spelled `build progress` (the words the sheet says) instead of Flax's `BuildProgress`, so the read-back and the documented condition are one name in this language. (2) `add … to build progress` keeps a state from the first write, so a scene-authored building accumulates; Flax only kept state for a building its own `place` had registered, which made its `add` write the mirror and then start from 0 again. (3) `set build progress` clamps at 100 (`CompleteAt`), where Flax only clamped at 0. (4) Nothing ticks or raises edges yet: `when construction completes`, `train`, `place` and the queues' `Enqueue`/`Tick` are the remaining slices, and `ProductionManager` therefore has no `Enqueue` yet — `ResolveBuildTime` is ported ready for it.
- **Verified (first slice):** 10 new harness checks (the three statements still parse to their nodes; progress clamps at 0 and 100; `add` accumulates on a building the runtime never registered; the `build progress` mirror follows every write; `destroyed` drops progress and its mirror; `set build time` mirrors `build time` and `BuildTimeOf` reads it back; a negative time clamps to 0; `ResolveBuildTime` prefers `<Unit>BuildTime`, then `<Building>BuildTime`, then `ProductionBuildTime`, then 5 s) — 275 checks, `ALL OK`; `SheetSweep`: 59 sheets, 342 action lines, 61 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0.
- **Follow-up — the condition read the wrong name:** `build progress is higher than <n>` did *not* read the mirror. `Conditions.ReadVariable` kept only the first word before `is`, so the condition compared a local called `build` and could never be true; the same fault made `my current order is …` read `current` and `my order target is …` read `order`. The reader now joins every word up to `is` / `has` into the name, which is what the language documents (`current order`, `order target`, `rally target`, `build progress`); one-word names (`health`, `Health`) are unchanged. The `build progress is higher than <n>` registry row now says it compares that mirror and that the whole phrase is the name. 4 new harness checks (the parse of `build progress is higher than 100`, `my build progress is lower than 99`, `my current order is attack-move`, and `my health is lower than 25` keeping `health`) — 279 checks, `ALL OK`; sweep unchanged at 59 sheets, 61 conditions, 0 unset states, exit 0. **Not verified in Play** — the value still has not been compared against a live building. **Not run in Play:** nothing in the editor — no building has had its progress advanced, and `BuildTest.events` needs a building in the scene.
- **Landed (second slice — placement, the queues and the four edges):** `ConstructionManager.cs` grew the cell grid (`DefaultGridSize` 0.64, `GridSizeVariable` `BuildGridSize`, `ResolveGridSize`, `SnapToGrid`, `CellOf`, `Footprint` from `<Building>GridWidth` × `<Building>GridDepth`, `TryReserveCells` / `CanReserveCells` / `OwnsCells` / `ReleaseCells`), a one-shot `CompletionRaised` so each building completes once, `Cancel`, and `Tick(EventRuntime)` that clamps 0–100, raises `TriggerKind.ConstructionCompleted` through `RaisePush` (carrying the template in `Material` and the actor in `Other`) and re-arms when the progress is lowered below 100. `ProductionManager.cs` grew `Enqueue` / `EnqueueOrder`, `Cancel`, `SetPaused` / `IsPaused`, `RemainingOf` / `CurrentDurationOf`, the caps (`DefaultQueueCap` 5, `<Building>QueueCap`, `ProductionQueueCap`, `CanEnqueue`) and `Tick(EventRuntime, double time)`, which finishes the current unit at its time and raises `TrainingFinished`, then `TrainingStarted` for the promoted order, or `ProductionQueueEmpty` when the last one drains. `TriggerTypes.cs` gained the four kinds (appended after `OrderCompletes`, so no saved value moves), `TriggerDescriptor.RequireUnit` and `PushSignal.Material`; `Triggers.cs` classifies the four forms before the generic key shapes (so `construction` and `production` are never read as keys); `EventRuntime.Matches` filters them through the new `BuildingEdgeMatches` (empty = any building, `me` / `my` = this sheet's actor, anything else = the template name); `EventRuntime.RaisePush(PushSignal)` is `virtual` so the harness can capture it. `Actions.cs` gained `ActionVerb.Place` / `Train`, `ActionSpec.OnGrid` / `HasGridSize` / `GridSize` and the two parse shapes; `EventRuntime.Production.cs` gained `ExecutePlace` (find the template actor, take the `Mouse` ground point or the target's position and facing, snap to the cell, `Misty.Object.Instantiate`, reserve the footprint, refuse an occupied cell by destroying the clone, then `RegisterPlaced`) and `ExecuteTrain` (`Enqueue`, one warning at the cap) plus their dispatch cases and the two tick hooks in `EventRuntime.Tick` — both guarded on a manager that already exists, so a scene with no RTS content allocates neither. `GameFiles/ProdTest.events` is the acceptance sheet; the two verb rows and four trigger rows describe what runs.
- **Deviations (second slice):** (1) `place` at `Mouse` with no ground under the pointer is refused with one warning instead of cloning at the origin, as `set rally point to there` already does — Flax placed at the world origin in that case. (2) The `place` clone keeps Unity's `(Clone)` scene name; the template name travels in `PushSignal.Material` and in `BuildingNameOf`, so `when Barracks construction completes` never depends on the scene name. (3) `construction completes` compares the template name first and the actor's name second, so a hand-placed building whose actor is literally `Barracks` also answers. (4) `train` charged nothing at this slice (13.7b's banks existed but the charge waited on research's refund rules) — the cost is charged now, see the training-cost bullet below. (5) Not ported, with a comment naming the task instead of a stub: `PlayConstructionAnimation` (no runtime clip API); `cancel build` / `cancel training` were unstarted at this slice. Flax's terrain gate (`TerrainMap.IsPassable`, 22b) and the `when <building> is placed` push **have since landed**, see the 61e bullet and the placement-push bullet below. (6) `place` is behind a key press in `ProdTest.events`, because a clone carries the same sheet — a `place` in `when scene starts` would place a clone whose own `when scene starts` places another.
- **Verified (second slice):** 22 new harness checks (cell snapping and the 0.64 default; a footprint reserving its cell and staying free for its owner; a 2-wide footprint refusing a held cell and blocking the next one; released cells free again; one completion push carrying the template, raised once even when ticked twice; a lowered and refilled building completing again; `Cancel` dropping progress and footprint; an idle queue starting at once; the tick finishing at its time with the empty edge; the next order promoted with both pushes; the cap refusing; a paused building not advancing; cancelling the current order emptying the queue; the `place` and `train` parse shapes; the four trigger forms and a plain click still classifying as `Clicked`) — 301 checks, `ALL OK`; `SheetSweep`: 60 sheets, 355 action lines, 62 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** nothing in the editor — no `place`, no clone, no queue tick and no edge has been seen firing; `ProdTest.events` needs a scene with a `Barracks` actor (and a hidden `Barracks` template plus a `Marine` template).
- **Landed (cancelling):** `ActionVerb.CancelBuild` / `CancelTraining` with the `cancel` parse case in `Actions.cs` (`cancel build [<building>]`, `cancel training <unit> [at <building>]`; Flax's `cancel aim` / `cancel research` still fall through to the unknown-verb warning) and `ExecuteCancelBuild` / `ExecuteCancelTraining` in `EventRuntime.Production.cs`, dispatched from `EventRuntime.Execute`. `cancel build` calls `Construction.Cancel` — which already dropped the progress, its mirror and the grid footprint — then runs Flax's three clean-up calls (`Production.Destroyed`, `Orders.Destroyed`, `ForgetSelection`) and `Misty.Object.Destroy`s the site, with no destroy push so a cancelled site is not a killed building; a building that is not under construction is refused with one warning instead of being destroyed. `cancel training` goes straight to `ProductionManager.Cancel` (empty unit name = the current order), so cancelling the current order promotes the next one with `TrainingStarted` or raises `ProductionQueueEmpty`. The two `cancel` registry rows now describe what runs; Flax's `cancel research` row went with it and returns with the research slice. `GameFiles/ProdTest.events` gained the `b` (train then cancel training) and `c` (cancel build) key blocks.
- **Deviations (cancelling):** (1) Nothing was refunded at this slice, because nothing was charged yet; cancelling now refunds the unit's paid cost, see the training-cost bullet below. (2) `cancel build` refuses a building whose progress the runtime never wrote rather than destroying an actor the sheet did not declare under construction; Flax's `Cancel` had the same `false` answer, but Flax's caller then fell through to the warning too, so the behaviour matches. (3) `cancel training` needs the unit name (Flax's parse did too), so there is no `cancel training all` and no way to empty a queue at once.
- **Verified (cancelling):** 7 new harness checks (both `cancel build` shapes and both `cancel training` shapes; a bare `cancel` staying `Unknown`; cancelling a later order keeping the queue and raising nothing; an unknown unit refused; cancelling a build freeing its cell for the next site and a second cancel on the same actor refused) — 308 checks, `ALL OK`; `SheetSweep`: 60 sheets, 360 action lines, 62 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no cancel has been pressed in the editor, and `ProdTest.events`' `b` / `c` blocks have never been keyed.
- **Landed (research):** new `ResearchManager.cs` ports Flax's `Runtime/ResearchManager.cs` — `Upgrades` (the `Upgrades.events` table: `&lt;Upgrade&gt;Time` / `Cost` / `Requires` / `MaxLevel`, read once per load through `DataFile.ForEachLiteral`, with `DurationOf` / `DeclaredCostOf` / `RequiresOf` / `MaxLevelOf` / `KeyOf` / `DisplayName` / `TrySplit`) and `ResearchManager` (the per-building queue, `Enqueue` with the five `ResearchStartResult` answers, `Cancel` with the refund, `SetPaused`, `Destroyed`, `RemainingOf` / `ProgressOf` / `CurrentUpgrade` / `IsQueued`, and the `Tick` that finishes an upgrade, applies its level, then raises `ResearchFinished` / `ResearchStarted` / `ResearchQueueEmpty`). New `Tech.cs` is the real per-player level table Flax's parser already assumed — `Player2 StimPack`, `LevelOf` / `SetLevel` / `VariableName` / `TryReadVariableName` both spellings — replacing the `SystemStubs.cs` shell, so `Player2 StimPack` in a sheet now reads the global research writes. `EventRuntime.Research.cs` (new partial) holds the lazily-created manager, `ExecuteResearch` (one warning per refusal reason: wrong building, already queued, at its top level, unaffordable) and `ExecuteCancelResearch`, dispatched from `EventRuntime.Execute`; `EventRuntime.Tick` ticks the manager beside construction and production. `TriggerTypes.cs` gained the three kinds, `Triggers.cs` classifies `when <building> starts|finishes researching "<name>"` (quoted, so a two-word upgrade is one token), the bare `when research starts|finishes` and `when [<building>] research queue is empty`, and `EventRuntime.Matches` filters them through the same `BuildingEdgeMatches`. `Parser/WordRegistry.cs` gained five trigger rows (which is what lets the parser accept the shapes at all — `ValidateTrigger` builds its table from the registry) and the `cancel research` action row; `EventManager.cs` loads `Upgrades.events` when a project has one; `GameFiles/ResearchTest.events` is the acceptance sheet.
- **Deviations (research):** (1) Mirrors are `my research progress` / `my research name` rather than Flax's `ResearchProgress` / `ResearchName`, matching the `build progress` / `build time` spelling this language uses. (2) Merged into a single class in `ResearchManager.cs` instead of a separate `Upgrades` file, since the table is only read by the manager and the two verbs. (3) Misty keeps a global table per sheet, so a queue remembers the store its `research` line ran on and the tick applies the level and refunds into that store — Flax had one global table and did not need the reference. (4) `ResourceManager`'s banks are 1-based (`Player1 Minerals` is the bare global) while the level globals are 0-based like Flax's, so the bank calls shift the player index by one; `my Player` on the building's sheet decides which bank and which level. (5) `Upgrades.events` `Requires` and any text row must be quoted (`set StimPackRequires to "Barracks"`), because a bare capitalised word parses as a variable name — the data-file reader only keeps literals.
- **Verified (research):** 16 new harness checks (the field split for `Time` / `MaxLevel` / `Levels` and a refusal for an unrelated global; the 20 s and one-level defaults; a live `<Upgrade>Time`; charging the bank up front with the `ResearchStarted` push and both mirrors; the duplicate refusal; progress mirroring at 50 %; finishing raising `Player1 StimPack` with the finish and empty pushes and clearing the name; `AtMaxLevel` afterwards; a full refund by default and a half refund under `ResearchRefund` 0.5; `CannotAfford`; a quoted `Contains`-style `Requires` row refusing the wrong building and `Reset` forgetting it; the two `Tech.TryReadVariableName` spellings, `Player1 Score` staying a counter, and per-player level isolation; the `research` / `cancel research` parse shapes; the four trigger classifications) — 324 checks, `ALL OK`; `SheetSweep`: 61 sheets, 373 action lines, 63 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** nothing in the editor — no upgrade has been researched, no bank charged or refunded and no level global read back live; `ResearchTest.events` needs a `Barracks` actor, and a project needs either `StimPackTime` / `StimPackCost` globals or an `Upgrades.events` row.
- **Landed (the 27c-4 pause half):** `lift off [by <n>]` / `land` in `EventRuntime.LiftOff.cs` (new partial) with `ActionVerb.LiftOff` / `Land` and their parse shapes in `Actions.cs`. `lift off` raises the acting building (the written `by <n>`, else `my LiftHeight`, else the `LiftOffHeight` global, else 2 m — `ResolveLiftHeight`), mirrors `my altitude` and `my lifted`, remembers the ground height, and calls `Production.SetPaused(building, true)` **and** `Research.SetPaused(building, true)`; `land` puts the transform back, clears the mirrors and resumes both queues, so work already queued keeps its orders and its elapsed time instead of restarting. Flax did exactly those two pauses in `Runtime/LiftOff.cs:152` / `:201`. The registry rows for both words describe what runs, and `ProdTest.events` gained the `l` / `k` key blocks.
- **Air gate and landing (27c-4's rest):** `AirTargeting.EffectiveTypeOf` now answers <c>air</c> for anything holding an altitude above 0 — `AirTargeting.IsAirborne` reads the `my altitude` mirror — and gained a runtime-aware overload (`EffectiveTypeOf(EventRuntime, EventVariables, object)`) that asks `EventRuntime.IsLifted` first, because the state lives on the runtime while Misty keeps a variable store per sheet. `IsType` (`target is air`), `CanAttackType` (`me can attack ground`), `Refusal` (the `attack` warning) and `Matchups.CanAttackBetween` / `CanAttackTarget` all go through it, so a land unit cannot hit a lifted barracks and `attack` says why. Take-off now frees the building's grid cells and remembers the footprint, position and cell size — the size being the one `ConstructionManager.TryReserveCells` actually reserved with, kept in a per-actor table that `GridSizeOf` reads and `ReleaseCells` deliberately does not clear, so a building placed `on grid by 2` lands on its two-metre footprint instead of the scene default 0.64 (which would have let it overlap a site that took its ground); `land` runs Flax's dry run (`LiftOff.cs:196`) — if `ConstructionManager.CanReserveCells` refuses, the building stays up, warns once and raises `when path blocked` with `Name = "land"`; otherwise it re-reserves the cells and lands, resuming both queues.
- **`fly to <place> at <n>` (27c-4's last verb):** `ActionVerb.Fly` + `EventRuntime.Fly.cs`, ported from Flax `Bridge/FlaxActions/FlaxActions.Navigation.cs:244` (`FlyTo`) and its `ActionWords.cs:945` parse. The height is the written number or the variable it names read when the word runs, clamped at 0 (`ResolveFlyHeight`); it writes `my altitude` (so the air gate and `target is air` see it), and `at 0` drops the altitude back to 0 so every gate reads it as land again — Flax's "one word both lands and moves". The spot is the named actor, or `there` = the ground under the pointer (refused with a warning when the pointer is over nothing, as `goto there` is). The line itself is flown as a takeover, not a path: wander and arrival contacts are cleared and the order queue dropped the way `goto` does, then `IEventWorld.SetDestination` steers the body straight there at `my Speed` (1 when unset), warning once when there is no agent. No terrain gate and no `when path blocked` yet — Flax's `FlyTo` had neither, it only remembered a direct move. A flight is deliberately not a `lift off`: nothing is paused and `land` refuses it.
- **Flight height, the tick half (27c-4, Flax Task 28 Part A):** new pure `Altitude.cs` (`VariableNames` = `Altitude`/`altitude` read capitalised-first, `HeightOf` returning `null` when the sheet wrote none, `Of`, `IsAirborne`, `GroundY`, `PinY`, and `Step` — Flax's `StepAltitude` rule with no world: `Idle` when no altitude, `Pinned` capturing `Y − altitude` as the ground the first time and re-pinning to `ground + altitude` after, `Landed` putting the body on the ground when the altitude reaches 0). `EventRuntime.Altitude.cs` ticks it: `altitudeGrounds` remembers the ground under each flyer (Flax's table of the same name), destroyed bodies are pruned, and only bodies whose own sheet wrote an altitude are touched — which is what leaves `jump`, `platform` and physics owning every other actor's Y. Called from `Tick` after the per-sheet air ticks and before the pushes are drained, so a sheet sees the settled height. `AirTargeting.IsAirborne` now delegates to `Altitude.IsAirborne`, so `fly`, `lift off` and a hand-written `set my altitude to 120` all move the body and count as air.
- **Not ported from 27c-4, with comments rather than stubs:** the terrain gate (22b's `TerrainMap.IsPassable`) and the fog re-reveal (13.7e). Both **have since landed**: the terrain gate under 61e (`land` now keeps a lifted building up over ground its own type cannot cross and raises `when path blocked` with `Name = "land"`), and the fog re-reveal under 13.7e (below). Landing on a footprint someone else took from a `fly` **has since landed too** (below): a flight now claims the ground under it and checks it before coming down. Landing on a footprint someone else took from a `fly` (a flight holds no grid cells, so it lands anywhere) and the fog re-reveal are the rest of 27c-4.
- **Verified (lift-off):** 12 new harness checks (the two parse shapes and the height fallback; a paused training queue keeping both orders, `RemainingOf` and its current unit across a 498 s tick, then advancing one second after landing resumes; a paused research queue keeping its order, remaining time and 25 % progress, then resuming; a grounded building reading as land and an altitude making it air whatever `my unit type` says; `Matchups.CanAttackBetween` refusing land-vs-lifted and allowing it again after landing; the take-off freeing the cell, a rival claiming it, the landing refused while it is held, and allowed and re-reserved once it is free; `place … on grid by 2` resolving a 2-unit cell, the manager recording that size, the size surviving the take-off, the two-unit landing refused while a rival holds the cell — with a check that today's 0.64 default would have called that same cell free, which is the bug the recording fixes — and allowed and re-reserved once it is free; `fly to LZ at 120` parsing its spot and height, `fly LZ at 120` without the optional `to`, `fly to there at 0` as a landing, `fly to LZ at my CruiseHeight` keeping the expression for the run-time read, `fly to LZ` without an `at` staying unknown, and a negative height clamping to 0; both altitude spellings reading one height, a missing altitude reading as none rather than 0, a negative one reading as the ground, `GroundY`/`PinY` agreeing, the first flight capturing its ground and pinning, a body already flying returning to its height instead of drifting with the ground, an altitude of 0 landing on the ground it flew over, and a sheet with no altitude left untouched for jump and physics) — 356 checks, `ALL OK`. The existing `SetPaused` checks in the production and research sections cover the same pause from the manager side. **Not run in Play:** no building has been lifted, so nothing has been watched rising, holding or resuming in the editor.
- **Landed (training cost and refund):** `ProductionOrder` gained `Player` and a `Paid` map (exactly what each bank lost, as research's orders keep), and `ProductionManager.Enqueue` now has a six-argument overload returning the new `ProductionStartResult` (`Started` / `Invalid` / `QueueFull` / `CannotAfford`): after the cap check it prices the unit with `ResourceManager.CostsOf` (`<Unit><Resource>Cost`, default resource Minerals, so a unit with no cost row stays free), refuses with nothing charged when `CanPay` fails, else writes the banks down through `ResourceManager.WriteBank` before queueing. `CanPay` is public so a command card can grey its button out on the same answer. `Cancel` gained a `variables` overload and refunds the removed order through `ProductionManager.Refund`, scaled by the new `TrainingRefund` global (clamped 0–1, default 1) — exactly research's `ResearchRefund` rule and 1-based bank shift, so the existing four-argument `Cancel` and five-argument `Enqueue` keep their signatures for tests. `ExecuteTrain` reads the building's player with `RightClickOrders.PlayerOf` and warns once when the answer is `CannotAfford` ("its cost is more than player N's bank holds") instead of reporting a full queue; `ExecuteCancelTraining` passes the building's store into `Cancel` so the refund lands in the right sheet. Registry rows for `train` (cost charged up front) and `cancel training` (refund scaled by `TrainingRefund`) describe it.
- **Verified (training cost):** 7 new harness checks (training pays the declared cost from the bank; a unit the bank cannot cover is `CannotAfford` with the bank unchanged; cancelling refunds exactly what was paid; `TrainingRefund` 0.5 refunds half; a zero `TrainingRefund` refunds nothing; a unit with no cost row still starts for free; a full queue refuses as `QueueFull` without charging) — 398 checks, `ALL OK`. **Not run in Play:** no `train` has been keyed in the editor, so no bank has been watched falling on a queue or rising on a cancel; the checks drive the manager directly. A project needs the unit's cost global (`MarineCost`) for anything to be charged.
- **Landed (the Train button's gate):** a card in this port is event language — its buttons are authored scene actors the sheet switches with `set button <thing> enabled/disabled` — so the wire is a condition that asks the manager's own answer instead of a second copy of the rule. New `ConditionKind.CanTrainUnit` behind `can train <unit>` (and `can not train <unit>`), parsed next to `can afford` so the generic variable comparison never sees it. It reads the acting sheet's `my Player` with `RightClickOrders.PlayerOf` (the player the `train` verb charges), then asks the new `ProductionManager.CanStart` — the two refusals the verb makes, in the same order: the queue cap (`<Building>QueueCap`, then `ProductionQueueCap`, else 5, for the `buildingName` passed in so a building that never queued anything still reads its own cap) and then the bank (`CanPay`). The condition passes `context.Me` and the building's template name (`BuildingNameOf`, now `internal`), so one condition covers a full queue and a short bank; with no runtime or no acting building it stays false. Registry row added and updated to name both reasons. The same work exposed a second gap: `queue has room` was documented in the registry from the production slice but had no `Conditions.Parse` shape, so it read as `Unknown`; it is now `ConditionKind.QueueHasRoom`, parsing the three words and answering `ProductionManager.CanEnqueue` for the acting building. `GameFiles/ProdTest.events` gained the card block that exercises both, so the sweep parses the gate instead of only the harness: a 1-second block enables an authored `TrainButton` when `can train Marine` and `queue has room` both hold and disables it otherwise (nested `otherwise`).
- **The research button had the same disagreement (checked, then fixed):** `can afford <name>` reads the acting sheet's own stockpile globals (`Minerals`, `StimPackCost`) through `ResourceManager.CanAfford`, while `research` charges `<Unit><Resource>Cost` (plus a declared `Cost`) through `ResearchManager.CanPay` into the **player bank** — `Player1 Minerals` for player 0, `Player2 Minerals` above it — so for any player past the first the button and the verb read different purses. New `ResearchManager.CanResearch(variables, building, buildingName, upgrade, player)` asks the verb's four refusals in order: the `Requires` building is this one, the upgrade is not already queued, it is below its top level, and the player bank covers the price. New `ConditionKind.CanResearchUpgrade` behind `can research \"<name>\"` (quoted, like the verb, and `can not research \"<name>\"`) passes `context.Me`, its template name and the sheet's `my Player` to it; with no runtime or no acting building it stays false. Registry row added next to `can afford`, naming the difference. `GameFiles/ResearchTest.events` gained the card block that exercises it in the sweep: a 1-second block enabling an authored `ResearchButton` while `can research \"Stim Pack\"` holds and disabling it otherwise.
- **The harness now lives in the repo:** the headless checks moved out of a temp folder into `My project/Tools/EventHarness/` (`EventHarness.csproj`, `Program.cs`, a `.gitignore` for `bin/` and `obj/`), laid out like `Tools/SheetSweep` and compiling the same sources (`Library/ScriptAssemblies/build/MistyEngine.cs` plus `Assets/**/*.cs` with relative paths, so it works from a fresh clone). Run it from the repo root: `dotnet run --project "My project/Tools/EventHarness/EventHarness.csproj"` — every check prints `ok` or `FAIL`, and the last line prints `ALL OK` only when all pass. No `.meta` is needed because `Tools/` sits outside `Assets/`.
- **Landed (placement push — 13.7d's last unported piece):** `TriggerKind.BuildingPlaced` (appended last, so no saved value moves) behind `when <building> is placed`, classified before the key shapes and the generic `is <value>` comparison so `placed` is never a key or a variable. Flax's `RaisePushAll` is ported as `EventRuntime.RaisePushAll(PushSignal)`, which wakes every live sheet — a placement is news for a HUD, a counter or a rival, and the clone's own sheet is not attached yet when `place` returns. `ExecutePlace` raises it right after `Construction.RegisterPlaced`, carrying the template name in `Name` and the clone in `Other`; `Matches` filters it through the same `BuildingEdgeMatches` as `when construction completes`, so `when Barracks is placed` compares the template (never the `(Clone)` scene name) and `when me is placed` answers the sheet whose actor was just placed. Registry row added with the whole shape.
- **Verified (placement push):** 4 new harness checks (`when Barracks is placed` naming the template, `when me is placed` naming this sheet's actor, the other two trigger shapes that contain the same words still classifying as before — `construction completes` as the completion edge and `is selected` as the selection edge) — 432 checks, `ALL OK`; `SheetSweep`: 69 sheets, 455 action lines, 72 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no `place` has been keyed in the editor, so the push itself has never been delivered; the harness cannot construct the clone a placement needs, so the classification is what is checked here. `ProdTest.events` is the sheet to try it with.
- **Verified (research button gate):** 6 new harness checks (`can research \"Stim Pack\"` parsing the quoted name, the inverted form, the gate opening on a payable bank, a short bank closing it on both a fresh and a queued hall, an already-queued upgrade closing it, and an upgrade at its top level closing it) — 414 checks, `ALL OK`; `SheetSweep`: 68 sheets, 415 action lines, 70 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0 (the new condition comes from `ResearchTest.events`' card block). **Not run in Play:** no authored Research button has been watched greying out, and nothing here has been keyed in the editor.
- **Verified (Train button gate):** 7 new harness checks (`can train Marine` parsing the unit, `can not train Marine` inverting it, a roomy queue the bank can pay for opening the gate — including a unit with no cost row — a FULL queue closing it while `CanPay` still says yes, a short bank closing it on an empty queue while the `train` verb's own `Enqueue` answers `CannotAfford`, the building's own `<Building>QueueCap` of 0 closing it before any queue exists, and the same cap restored opening it again; `queue has room` parsing to its own kind, answering `CanEnqueue` before and after the queue fills, and agreeing with `CanStart`'s cap half) — 408 checks, `ALL OK`; `SheetSweep`: 68 sheets, 415 action lines, 69 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0 (two conditions and no action lines are new: `ProdTest.events`' card block parses now — before the `queue has room` shape existed the sweep reported that sheet as 1 unreadable at line 63). **Not run in Play:** no authored button has been watched greying out — the checks drive the condition directly, and nothing has been pressed in the editor.

**13.7e — Fog of war** (per-player visibility grid; `me is hidden` / `me is visible to enemy`; reveal/hide area; `set visibility to <radius>`).

**Status: DONE (verified headlessly; nothing has been watched in Play).** `me sees` is still `World.CanSee`, a raycast line of sight behind `when me sees` / `when me stops seeing`, and fog does not gate it, as Flax's did not.

- **Landed:** new `FogOfWar.cs` (`FogState` unexplored/explored/visible; `FogActor` with player, position, radius and footprint rectangle; `FogOfWarManager` with `SetActor` / `RemoveActor` / `Prune` / `Reset`, `PlayerOf` / `VisionRadiusOf` / `SetVisionRadius`, `StateAt` / `IsExplored` / `IsVisibleTo` / `IsVisibleToEnemy` / `IsHidden`, `RevealArea` / `HideArea` / `RevealAround` / `HideAround`, and `Tick(EventRuntime)` raising the three edges) ported from Flax `Runtime/FogOfWarManager.cs`, with one unit change: the default cell is **0.64 m**, not Flax's 64 cm, so a footprint lines up with 13.7d's build grid. `EventRuntime.Fog.cs` (new partial) is the bridge: `Fog` is created on first use, `TickFog` reads the `FogOfWar` global (the first live sheet stands in for Flax's one shared store), registers every live sheet actor with `my Player`, `my VisionRadius` (falling back to the global `VisionRadius`) and — for a building — `my Footprint` as the rectangle, prunes the gone, and runs the grid's tick before the pushes are drained. The three verbs `reveal area around me by <n>` / `hide area around me by <n>` / `set visibility to <n>` execute (`ActionVerb.RevealArea` / `HideArea` / `SetVisibility`; `set visibility` writes `my VisionRadius` back so the next tick agrees). `ConditionKind.IsHidden` / `IsVisibleToEnemy` behind `me is hidden` / `me is visible to enemy` (and `me is not hidden`), `TriggerKind.AreaRevealed` / `AreaHidden` / `EntersFog` behind `when area becomes revealed` / `hidden` and `when <unit> enters fog` (with `when me enters fog` reading this sheet's own actor), and the right-click gate: `IssueDefaultOrder` now passes `hidden: IsFogHidden(...)` into `RightClickOrders.Classify`, so an enemy the local player cannot see reads as bare ground instead of an attack. `GameFiles/FogTest.events` is the acceptance sheet; the five registry rows describe what runs.
- **Deviations:** (1) **The drawing is re-expressed, not ported.** Flax swapped draw passes and blended fog through `FlaxActions.Core.cs`; Misty cannot blend, so 62g draws the fog as flat quads over the ground instead: `FogDraw.Rows` merges cells of one state into row rectangles (unexplored dark, explored dimmer, visible none) inside the seen box, capped at 600 a frame, and `EventRuntime.FogDraw.cs` places them on clones of an authored `FogCell` quad with a transparent material, 2 cm above y = 0. A scene without that quad keeps the fog undrawn with one warning. (2) The marquee's friendly filter (13.7a) now goes through `BoxSelect.IsFriendly(Fog.Enabled, Fog.LocalPlayer, Fog.PlayerOf(actor), Fog.IsVisibleTo(...))`, Flax's `MarqueeView.TryProject` rule. (3) Globals are per sheet in Misty, so `FogOfWar` and `VisionRadius` are read from the first live sheet (the controller) — the same rule 13.7b's economy states. (4) `set visibility` also writes `my VisionRadius`, which Flax did not need because its scan re-read the live grid object. (5) A scene that writes no `my Player` leaves everyone on player 0, so nobody is hidden and every existing sheet behaves exactly as before.
- **Landed (a flight claims and checks its footprint — 27c-4's last piece):** `ConstructionManager.TryLandFlight(actor, building, variables, x, z, size)` is the landing dry run: it releases the cells the building claimed while it was up, asks `CanReserveCells` at the spot it is coming down on, re-reserves there when that ground is free, and — when it is not — puts the old claim back so a refused landing leaves the building exactly as it was, still up and still holding what it held. `EventRuntime.Fly.cs` keeps a small `flightFootprints` map: a building that goes up (`at <n>` above 0) claims its ground with `TryReserveCells` using its own recorded grid size (`GridSizeOf`, else the default) and remembers the template name and size; a flight that comes down (`at 0`) runs `TryLandFlight` at the spot it is landing on and, when that is refused, does not write the altitude, keeps flying, warns once and raises `when path blocked` with `Name = "land"` — the same edge a lifted building's refused landing raises. A non-building, and a building with no flight in it, take the old path unchanged.
- **Verified (flight footprint):** 4 new harness checks (a claimed cell refusing another building, a landing on taken ground refused with the old claim restored, a landing on free ground re-claiming it, and a building that never claimed anything still landing and claiming the new spot) — 440 checks, `ALL OK`; `SheetSweep`: 69 sheets, 455 action lines, 72 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no building has been flown and landed in the editor, so no refusal has been watched; the checks drive the manager directly. **Note:** the claim is taken where the building is when `fly` runs, and the landing is checked at the spot the word names — a body still in transit when `at 0` runs is checked at its destination, not where it has got to.
- **Landed (a building that is up lights no ground — 27c-4's fog piece):** `FogActor` gained `Airborne`, and `FogOfWarManager` gained `SetAirborne` / `IsAirborne`; `Tick` skips a footprint rectangle while the actor is airborne but keeps its authored `FootprintX` / `FootprintZ`, so nothing has to re-read `my Footprint` to come back. `EventRuntime.RegisterFogActor` sets the flag every tick from `IsLifted(actor) || Altitude.Of(variables, actor) > 0`, so `lift off`, `fly to … at …` and `land` all arrive through one poll with no per-verb bookkeeping. The cells under the building go back to `Explored` while it is up and are `Visible` again the tick after it lands. A unit's vision circle is deliberately untouched — a flying unit still sees, as Flax's did.
- **Verified (airborne footprint):** 4 new harness checks (a landed building lighting its footprint, the same building dropped to `Explored` with `Airborne` true, the same cells `Visible` again after it lands without re-reading the footprint, and an airborne unit keeping its vision circle) — 436 checks, `ALL OK`; `SheetSweep`: 69 sheets, 455 action lines, 72 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no building has been lifted in the editor, so no ground has been watched going dark and coming back. own-team visibility and the player read-back; an enemy outside vision hidden and not visible to an enemy; live vision marking cells visible and explored; ground remembered as `Explored` after vision leaves; an enemy in vision no longer hidden; a building footprint revealing its rectangle; `RevealArea` pinning a circle that survives a tick with no source; `HideArea` returning it to unexplored; `FogOfWar` off refusing a reveal; `Prune` dropping a gone actor; the three verb parse shapes; the three trigger shapes with `Enemy` as the unit name; the two conditions plus the negated form; and the marquee filter's five — your own visible unit friendly, an unseen enemy dropped, an enemy inside your vision visible but still not friendly, fog off making everyone friendly, and `BoxSelect.Includes` leaving a not-friendly candidate out) — 376 checks, `ALL OK`; 7 more for the two 13.7c-4 seams (a ground unit not flying, an air type flying at any height, a lifted land unit flying, a flyer keeping its own height over the ground, an air chase climbing to the target's, the chase reading both actors' types and altitudes, and a lifted building taking the unit rules where a standing one takes the rally) — **391 checks, `ALL OK`**. `SheetSweep`: 62 sheets, 387 action lines, 65 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no fog has been seen or clicked through in the editor — `FogTest.events` needs two sheets on different `my Player` values and a scene with a unit to hide.

Scope, from `Runtime/FogOfWarManager.cs` (416 lines): a per-player grid of `FogState` (`Unseen`, `Explored`, `Visible`) at 64 cm cells, the `FogOfWar` global that turns it off, `my Player` (0 local, 1 enemy), `my VisionRadius`, `my Footprint` (building rectangles), per-actor `SetActor` / `RemoveActor` / `Prune` driven from the runtime's tick, `RevealArea` / `HideArea` / `RevealAround` / `HideAround`, and the queries `IsVisibleTo` / `IsVisibleToEnemy` / `IsHidden` / `StateAt` / `IsExplored`.
- **The visible half is a render toggle.** Flax swaps draw modes and blends fog through `Bridge/FlaxActions/FlaxActions.Core.cs` (`SetFogVisibility`, `HideFogDrawModes`). Misty's only switch is `Renderer.enabled` over every renderer under an actor, so hiding is all-or-nothing: `Explored` survives in the grid but cannot be drawn as remembered terrain, and there is no blend — a scene that needs that has to tint a per-instance `Renderer.material` itself.
- **Where it gates:** the right-click classification (13.7c-4's `HiddenFromPlayer`), the `aim` unit pick, and the `me is hidden` / `me is visible to enemy` conditions. It does **not** gate `me sees`, which stays a ray.
- Files: new `FogOfWarManager.cs`; `IEventWorld.cs` / `MistyWorld.cs` (actor → renderers, the `my Player` read); `EventRuntime.cs` (tick + reveal/hide actions + `set visibility`); `Conditions.cs`; `TriggerTypes.cs` / `Triggers.cs` (`EntersFog`, area revealed/hidden); `Actions.cs`; `Parser/WordRegistry.cs`; `GameFiles/FogTest.events`.
- Source: `Runtime/FogOfWarManager.cs`, `Runtime/SightDebug.cs`, `Bridge/FlaxActions/FlaxActions.Core.cs`. Flax's `Runtime/Minimap.cs` is deferred to **Task 61**.
- Acceptance: `FogTest.events` — an enemy under `my Player` 1 is inert until a `my Player` 0 unit's `my VisionRadius` reaches it, then right-click attacks it; `me is hidden` flips with it.

**13.7f — Combat / deathmatch** (`enemy type "<name>"` stats, `Player<n> Score`, health clamping, unit types and the matchup table).

**Status: DONE (verified headlessly; the acceptance sheet has not been run in Play).** Already in the repo, and not to be re-planned: `when all enemies dead` (counts other sheets whose `my Type` matches the listener's and fires once on the transition to none), `when player <n> joins` / `dies` / `score changes` / `kills player <m>`, `all players dead`, the `player 1 joins` / `player 2 dies` / `player 1 kills player 2` actions (they keep a per-player `Score`), `enemy type "<name>"` / `enemy type my name` (writes `my Type`), and `add 1 to kills <type>` with `kills <type> is <n>` / `kills total`.

Still missing, and what is left of this sub-task:
- [x] `Runtime/EnemyTypes.cs` — ported as `EnemyTypes.cs` with `GameFiles/EnemyTypes.events` under 57c: the stat table (`Type`, `Speed`, `SightDistance`, `Health`, `Weapon`, `Hostile`, `ExplosionDeath`, `Level`), the built-in Zombie/Turret defaults, `TypeForActorName` (so `enemy type my name` reads `Pistolboy 2` as a Pistolboy) and canonical names. `enemy type` now copies the stats onto `my …`, which is where `my Hostile` — the flag 13.7c-4's declared-enemy test and 13.7c-2's `attack` want — comes from.
- [x] `Runtime/Players.cs` — ported as `Players.cs`: `MaxPlayers`, `Fields` (`Score`, `Lives`, `Kills`), `ActorName`, `VariableName`, `TryReadNumber`, `TryReadReference`, `IsPlayerActorName`, `IsNearestReference`, `IsAllReference`, and both `TryReadVariableName` overloads, which join `Player1 Score` / `Player1Score` into one global. The `Players` stub is gone from `Parser/SystemStubs.cs`, `player <n> kills player <m>` now writes `Player<n> Score` and `Player<n> Kills` through `Players.Write`, and `Conditions.cs` joins the same two words so `Player1 Score is higher than 3` reads the counter instead of comparing the actor's name. **Not ported:** `PlayerWatch` (Flax's per-tick score poll) — the `when player <n> score changes` trigger still watches the runtime's own counter, so a sheet that writes `set Player1 Score` directly does not raise it.
- [x] Health clamping — ported as `HealthManager.cs` (Flax `Runtime/HealthManager.cs`): `set Health` / `Shield` / `Mana` clamp to 0..their maximum, a maximum write pulls the current value down with it, `set`/`add` never go below 0, and an actor that never declared a health stat keeps the old plain assignment. `EventRuntime` routes own-unit `set` / `add` / `deduct` through it (`IsOwnHealthWrite`); `other's Health` is still a plain write, and `enemy type`'s own copy of the stats bypasses the clamp on purpose, exactly as Flax does. `Runtime/Players.cs`'s `DamageResult` came with it, so armor → shield → health is the damage path for `add -n to Health` / `deduct n from Health`.
- [x] Unit types and matchups — ported under 57c as `UnitTypes.cs` (`my unit type`: land / air / sea, canonical spellings, default land), `Matchups.cs` (`<Attacker>CanAttack<Defender>` globals, `Matchups.events` loaded by `EventManager`, the built-in RTS shape) and `AirTargeting.cs` (`CanAttackType`, `Refusal`), with `ConditionKind.UnitIs` / `TargetIs` / `CanAttack` behind `me is land` / `target is air` / `me can attack air`. **Not ported:** the terrain halves (`UnitTypes.Ground` / `GroundFrom` / `CanCross`, which need 22b's terrain map), the altitude clause of `EffectiveTypeOf` (27c-4's lift-off), the order half of `TargetOf` (13.7c-1) and the damage/hurt message gate (13.7c-2 keeps the `attack` refusal).
- Files: new `EnemyTypes.cs`, `Players.cs`, `UnitTypes.cs`, `Matchups.cs`, `AirTargeting.cs`, `HealthManager.cs`; `Conditions.cs`; `EventRuntime.cs` (`enemy type` applying stats, player counters, the health write path); `EventManager.cs` (load `EnemyTypes.events`, `Matchups.events`); `Parser/SystemStubs.cs` (drop the `HealthManager` / `Players` / `UnitTypes` / `AttackTypes` stubs the real files replace — `HealthManager`, `Players` and `UnitTypes` are gone, `AttackTypes` remains); `Parser/WordRegistry.cs`; `GameFiles/EnemyTypes.events`, `GameFiles/Matchups.events`, `GameFiles/CombatTest.events`.
- Source: `Runtime/EnemyTypes.cs`, `Runtime/Players.cs`, `Runtime/UnitTypes.cs`, `Runtime/Matchups.cs`, `Runtime/AirTargeting.cs`, `Runtime/HealthManager.cs`, `Runtime/CombatHit.cs` (only for the damage shape; `CombatHit` itself is not ported).
- [x] `GameFiles/CombatTest.events` — the acceptance sheet: it applies `enemy type "Zombie"` (printing `my Type` / `my Speed` / `my Hostile`), declares `MaxHealth` 60 and asks for `Health` 200 (prints 60), branches on `me can attack air` as a land unit, runs `player 1 kills player 2` and prints `Player1 Score` / `Player1 Kills`, then writes `Player2 Score` itself and reads it back. `when all enemies dead` prints once the last one goes.
- Verified headlessly: 30/30 checks (clamp to MaxHealth, 0 floor, MaxHealth write pulling health down, heal ceiling, armor → shield → health; the `Players` words, counter read/write and the `Player1Score` join; and the parser joining `set Player1 Score` / `set Player2 Kills` / `set Max Health` and `if Player1 Score is higher than 3` into one variable each). `SheetSweep` on the shipped folder: `51 sheets, 277 action lines, 38 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable`, exit 0. **Not verified:** anything in Play — the Console lines, `when all enemies dead` on real actors, and the trigger's score edge.

**13.7g — Local two-player** (`when player <n> joins`; `player <n> is near me by <dist>`; `send message "…" to player <n>` / `to all players` / `to nearest player`; `spawn … at player <n>`).

**Status: DONE (verified headlessly; nothing has been watched in Play).** `when player <n> joins`, the `player <n> is near me by <dist>` condition (`ConditionKind.PlayerNear`), `player 1 joins` / `player 2 dies` / `player 1 kills player 2`, `when all players dead`, `send message "…" to all players`, and now the body half:

- **Bodies (13.7g's fix).** `EventRuntime.TickPlayers` binds each slot to the live sheet whose actor is named `Player<n>` (Flax's `FindPlayer` rule) and clears a slot whose actor left the scene; `player <n> joins` also binds the slot to the sheet's own actor when the scene has no actor of that name. So `PlayerActor(id)` is no longer always null, and `player 2 is near me`, `send message … to player 2` / `to nearest player` and `spawn … at player 2` have someone to reach.
- **Routing.** `Players.TargetKind` reads a message target into `Broadcast` (empty / `all` / `all players`), `Other`, `Nearest` (`player`, `nearest player`), `Player` (`player 2`, `Player2`) or `Named`, and `TryResolveMessageTarget` returns the sheet to deliver to. A numbered slot with no body, or `nearest` with no other player, sends **nothing** and warns once — a private message no longer falls through to a broadcast.
- **Spawn parse.** `spawn Gib at player 2` now reads two words for the spot (`player 2`) instead of one (`player`), and `ResolveActor` resolves that slot's body before the scene lookup, so `spawn … at nearest player` and `spawn … at player 2` both land on an actor.
- **Score poll (Flax `PlayerWatch`).** `Players.ScoreChanged(watch, score)` is Flax's edge (first poll records a baseline, then every change is an edge) and `TickPlayers` reads `Player<n> Score` from the controller store each tick, handing a moved counter to the runtime's own score — so a sheet's direct `set Player2 Score to 3` raises `when player 2 score changes`, not only `player 1 kills player 2`.
- **Not ported:** Flax's death-credits-a-kill rule (a health drop to 0 crediting the last `"damage"` sender) and `PlayerInput`/`Levels` scoring hooks; the explicit `player <n> dies` action is still what marks a death.
- **Files:** `Players.cs` (enum, `TargetKind`, `ScoreChanged`, `PlayerWatch`), `EventRuntime.cs` (`TickPlayers`, `BindPlayerActors`, `TryResolveMessageTarget`, `ResolveActor` player slot, joins binding), `Actions.cs` (spawn spot), `Parser/WordRegistry.cs` (four rows), `GameFiles/TwoPlayerTest.events`.
- **Verified:** 8 new harness checks (the five target kinds and the two numbered slots; the score poll's baseline, no-double-fire, up edge and down edge; the `spawn Gib at player 2` parse; `send message` keeping `player 2` / `all` / `nearest` as written) — 384 checks, `ALL OK`; `SheetSweep`: 63 sheets, 398 action lines, 66 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable, exit 0. **Not run in Play:** no two-player scene has been played — `Player1` / `Player2` bodies, the per-player send, the spawn on a slot and the score edge all need the editor and a `Gib` template.
- Source: `Runtime/Players.cs`, `Runtime/MessagePattern.cs`, `Bridge/FlaxActions` (`send message` routing).

### 14. Definition of Done (milestone)

**Review (Task 18 pass, 2026-12-02):**
- [x] No compile errors — verified by compiling every source (EventManager + Scripts + `MistyEngine.cs`) with `dotnet build` (net10.0): **0 errors**; only the pre-existing `MistyEngine.cs` `AsyncOperation.Reset` warning. (Runtime Console still needs an in-editor Play.)
- [x] Docs (README + porting) written and accurate — README Actions/Known-gaps and `misty-eventmanager-porting.md` updated for Task 18 (UI text/button); porting-doc path corrected to `MistyEngine_EventManager/misty-eventmanager-porting.md`.
- [x] Known gaps documented — README + porting doc list UI-beyond-text/button, no `Canvas`, no runtime sprite/clip loading, prefab template, CWD-relative path base, key-name mapping, units.
- [ ] All acceptance probes pass (`WorldProbe`, `ManagerProbe`, `RuntimeTest`, `TriggerTest`, `ActionTest`, `ConditionTest`, `UITest`) — **pending in-editor Play** (needs the Misty editor; not runnable here).
- [ ] Sample game (`Test.scene`) runs end-to-end — **pending in-editor Play**.
- [ ] Hot reload works without restart — **pending in-editor Play** (edit a `.events` while playing).

## Porting backlog (remaining Flax words, not yet in tasks.md)

Grouped by area; each is a candidate task. The parser already recognizes most of these (they reach `RawActionNode`/`Unknown` and warn once), so they fail safe until implemented.

### 27. Movement / physics verbs
`jump` / `jump strength <n>`, `wall jump` / `wall jump strength <n>`, `climb <thing>` / `climb down <thing>` / `stop climbing`, `grab <thing>` / `stop grabbing`, `crouch` / `stand` / `toggle crouch`, `sprint` / `walk` / `toggle sprint`, `push`, `parent` / `unparent`, `save checkpoint` / `respawn at <thing>`, `bounce`, `explode`, `fly to <spot> at <height>`, `lift off` / `land`, `wander` / `still`.
- Files: `Actions.cs`, `EventRuntime.cs`, `Conditions.cs` (Airborne/Climbing/Still/Wandering), `MistyWorld.cs`.

**Status: PARTIAL** — `scale` and `parent`/`unparent` are done (rest of the bundle still pending). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `scale <n>` / `set scale to <n>` (own actor) **and** `scale <thing> to <n>` (named thing) → `ActionVerb.Scale` sets `transform.localScale` (warns once if no number / target missing)
- [x] `parent <thing> to <thing>` / `parent <thing> to me` / `parent <thing> to its self|itself` (→ unparent) / `unparent <thing>` → sets `transform.parent` (`SetParent`, worldPositionStays)
- [x] `ScaleParentTest.events`
- [ ] The rest is split into three (the engine has no CharacterController/NavMesh, so each verb is a transform-based approximation):

#### 27a — Jump, bounce & explode (air)

**Status: DONE** — re-reviewed against the Flax source (`FlaxActions.Jump.cs`, `PhysicsMovement.cs`, `Conditions.cs`, `Spells.cs`) after the first pass turned out to have invented two verbs. `jump` / `jump again` / `jump strength <n|my X>`, `wall jump` / `wall jump strength <n>`, `bounce` (projectile reflect), `explode` / `explode radius <n>` / `explosive` (projectile blast), `me is airborne` / `me is on ground` / `me is touching wall`. Verified by compiling every source (0 errors) and a 21-check headless harness over the parse and condition layers.
- [x] `SheetInstance.cs` — `JumpsSpent` (the `my Jumps` counter); arc fields kept
- [x] `Actions.cs` — `Jump`/`WallJump`/`Bounce`/`Explode` verbs + parse (`Again`, strength as a value)
- [x] `EventRuntime.cs` — `TakeOff`/`Land`/`IsAirborne`/`ConfiguredJumps`, Rigidbody + arc, projectile `bounce`/`explode`
- [x] `Conditions.cs` — `Airborne` (probe + jump flag), `OnGround` (its negation), `TouchingWall`
- [x] `IEventWorld.cs` / `MistyWorld.cs` — `IsTouchingWall` (four side probes, heading away from the wall)
- [x] `Parser/WordRegistry.cs` — duplicate 27a stub rows removed; the faithful rows now describe what the code does
- [x] `JumpTest.events`

**Notes**
- `jump strength <n>` is **this take-off's** strength, not a stored setting (Flax `PhysicsMovement.JumpVelocity`); plain `jump` is 3.5 m/s (350 cm/s) with a 0.2 m/s floor. `jump again` bypasses the airborne gate only while `my Jumps` (default 1) still has one left; landing hands the count back.
- `bounce` and `explode` are **projectile** verbs, as in Flax: `bounce` mirrors the heading off the surface a short ray finds (reusing `BulletMath.Reflect`) and steps 8 cm clear; `explode` spawns the `Explosion` actor, emits the `explosion` sound, sends a `damage` message from the projectile to every sheet inside the radius (qualifier → `my blast` → 1.5), skips other projectiles, then destroys itself.
- `wall jump` is refused on the ground and refused with no wall within about a metre, then springs **away** from the probed wall at 2.2 m/s — the first pass had the gate inverted and pushed along the facing direction.
- `me is airborne` is `a take-off in flight || nothing underfoot`, so walking off a ledge reads airborne and `me is on ground` is exactly its negation (the old pair could both be true on a jump's first frames).
- `when me touches wall` is a trigger of its own (`TriggerDescriptor.RequireWall`), because Flax keyed it off a physics material the port does not have. It reads the same four side probes as `me is touching wall` / `wall jump` but measured from the **body's own surface** (0.15 m clearance, or `by <d>`), so a bullet bounces where it visually touches the wall; the condition and `wall jump` keep the humanoid 50 cm + 60 cm reach. `Bullet.events` keeps a wall branch on it (`my Bounce` ricochets, `my Explosive` bursts, anything else stops there) and an enemy branch that sends its damage and bursts when explosive.
- Files: `SheetInstance.cs`, `Actions.cs`, `EventRuntime.cs`, `Conditions.cs`, `IEventWorld.cs`, `MistyWorld.cs`, `TriggerTypes.cs`, `Triggers.cs`, `Parser/WordRegistry.cs`, `GameFiles/JumpTest.events`, `GameFiles/Bullet.events`.

#### 27b — Stance, speed & push

**Status: DONE** — re-read against `Runtime/Stance.cs`, `Runtime/Sprint.cs` and `FlaxActions.Body.cs`. `push <thing> <direction> [strength <value>] [for <s> seconds]` (direction in the target's frame, impulse or stepped move per body kind, repeated for the duration); `sprint` / `walk` / `toggle sprint` multiply every `move` by `my SprintSpeed` (default 2, floored at 1) and spend `my Stamina` at 50/s while the body actually moves, refilling 16/s otherwise, dropping back to `walk` at 0 and refusing a sprint at 0; `crouch` / `stand` / `toggle crouch` halve the pace. `my Stance` and `my Sprinting` are mirrored as Flax mirrors them, so a ported `my Stance is \"crouch\"` gate works; `me is crouched` / `me is sprinting` remain Misty shorthands over the same state. The one thing that cannot come across is Flax's shortened CharacterController capsule and its sink — this engine has no CharacterController. Verified by compiling every source plus a headless harness over the pace/stamina arithmetic.
- [x] `SheetInstance.cs` — `Crouched`/`Sprinting`
- [x] `Actions.cs` — verbs + parse (extended `toggle`)
- [x] `EventRuntime.cs` — apply cases; `move` stance multiplier; `push` (Rigidbody impulse / transform)
- [x] `Conditions.cs` — `Crouched`/`Sprinting`
- [x] `Parser/WordRegistry.cs` — action rows
- [x] `StanceTest.events`

**Notes**
- `push` resolves its direction against the **target's** facing (`back` = behind the victim), takes `my knockback`-style values, and keeps shoving for a `for <s> seconds`. A missing target warns once instead of silently doing nothing.
- Crouch/sprint only affect the sheet's own `move` (not other actors), as Flax does.
- The stamina pool is only touched on a sheet that used a pace word (`UsesPace`) **and** declared `my Stamina`; an actor without a pool sprints for free, and a sheet keeping its own counter is never drained or topped up. `my MaxStamina` caps it (default 100).
- Still missing, deliberately: Flax's EventSheet `Sprint Stamina` opt-in tick box (a sheet that manages stamina by hand but wants the runtime's economy), and the stance capsule/sink.
- Files: `SheetInstance.cs`, `Actions.cs`, `EventRuntime.cs`, `Conditions.cs`, `Parser/WordRegistry.cs`, `GameFiles/StanceTest.events`.

#### 27c — Traversal & checkpoints

Split into four (read the original source first — see the porting-fidelity note in Open notes):

##### 27c-1 — Traversal (climb / grab)

**Status: DONE** — re-read against `Jump.cs` (`StartClimb`/`StopClimb`/`LadderHeight`), the ladder block in `Step.cs`, `PhysicsMovement.ClimbStep`/`ClimbFinished`, `PhysicsGrab.cs` and `GrabSpring.cs`. `climb <thing>` / `climb down <thing>` / `climb <thing> speed <n|my ClimbSpeed>` / `stop climbing` and `me is climbing`; `grab <thing>` / `stop grabbing` with `my GrabDistance`, `my GrabBreak` and the `my Grabbed` mirror. Verified by compiling every source (0 errors) and a 54-check headless harness over the parse, the climb arithmetic, the spring arithmetic, the condition and the registry, plus a sweep of all 47 shipped `.events` files (0 unknown actions or conditions, via `Tools/SheetSweep`). Play-mode behaviour is unverified — see the notes.
- [x] `Climb.cs` — `Step`/`Finished`/`Pace`/`Height`, pure and in metres (1.5 m/s, 4 m, span swapped if written backwards)
- [x] `GrabSpring.cs` — Flax's spring ported verbatim in metres (`Acceleration`, `GravityCompensation`, `Distance`, `IsBroken`, `PositiveOr`), 1.2 m hold, 2 m break, 100/20, 40 m/s² cap
- [x] `SheetInstance.cs` — `ClimbState` / `GrabState` and the `Climb` / `Grab` fields (Flax's `Climbs` / `Grabs` tables, kept on the sheet)
- [x] `Actions.cs` — `Climb`/`StopClimbing`/`Grab`/`StopGrab` verbs and parse (`climb [down] <thing> [speed <value>]`, `grab <thing>`, `stop climbing`, `stop grabbing`)
- [x] `EventRuntime.cs` — apply + `TickClimbs`/`TickGrabs`, `StopClimb`/`StopGrab`/`HolderOf`/`ForgetGrab`, the teleport hook, and the warn-once refusals
- [x] `Conditions.cs` — `Climbing`
- [x] `Parser/WordRegistry.cs` — the five rows, written from the code that now exists
- [x] `ClimbGrabTest.events`

`climb <thing>` / `climb down <thing>` / `stop climbing` (`Jump.cs` `StartClimb`/`StopClimb`/`LadderHeight`, the climb tick in `Step.cs`, `PhysicsMovement.ClimbStep`/`ClimbFinished`): take hold of a ladder actor, cancel any pending move, and own the body — every tick snap X/Z to the ladder's own position and drive Y at the climb speed, clamped to the ladder's span. Reaching the end it was travelling toward ends the climb (as does a ladder or climber that goes away), so a sheet steps off the top with `move forward`. Speed is a magnitude: `speed 120` or `speed my ClimbSpeed`, default 150 cm/s when it reads under 1; `climb down` only reverses the direction. Height = `my LadderHeight` (cm) > tallest collider under the ladder > 400 cm, and the span runs from the ladder actor's own Y upward (ladder props are pivoted at the base). `stop climbing` clears the state, zeroes a dynamic body's velocity so the climb speed cannot carry into the fall, and is a quiet no-op for an actor not on a ladder. `me is climbing` reads that same state.

`grab <thing>` / `stop grabbing` (`PhysicsGrab.cs`, `GrabSpring.cs`): hold a dynamic body `my GrabDistance` (default 120 cm) in front of the acting actor at the holder's own height, with a damped spring that answers gravity so the crate neither sags nor floats. Per axis: `(hold − body) × strength − velocity × damping`, clamped to 4000 cm/s² (strength 100, damping 20, negative counts as none), times the body's mass through `AddForce(ForceMode.Force)`, plus gravity compensation on Y; the body is woken each tick. Past `my GrabBreak` (200 cm) the hold ends itself with one warning naming the body, so a crate jammed behind a wall lets go instead of dragging the holder through it. Refusals, each a warn-once that changes nothing: no such actor, the holder itself, not a physics body, a kinematic one (a spring cannot move it), a body some other actor already holds. One body per holder — grabbing again releases the old one first — and `my Grabbed` mirrors the held actor's name, `""` when free, so the gate is `my Grabbed is not ""` and needs no condition word. `teleport` / `respawn` / the holder's death drops the hold.
- Source: `Bridge/FlaxActions/FlaxActions.Jump.cs` (start/stop climb, ladder height), `Bridge/FlaxActions/FlaxActions.Step.cs` (the climb tick), `Runtime/PhysicsMovement.cs` (`ClimbStep`, `ClimbFinished`, `DefaultClimbSpeed` 150, `DefaultLadderHeight` 400), `Bridge/PhysicsGrab.cs` (`Grab`/`StopGrab`/`StepGrabs`/`ForgetGrab`/`MirrorGrabbed`), `Runtime/GrabSpring.cs`.
- Fidelity limits: Flax drives the climber's `CharacterController` when it has one and writes the position otherwise — Misty has no CharacterController, so the write branch is the whole climb. Flax measures the ladder from its tallest collider; Misty's colliders carry no size, so a ladder without `my LadderHeight` gets the 4 m default (document it, as with the stance capsule). `grab` ports whole: Misty's `Rigidbody` has `mass`/`isKinematic`/`useGravity`/`velocity`/`position`/`AddForce(ForceMode.Force)` and `Physics.gravity` exists.
- Files: `SheetInstance.cs` (climb/grab state), `Actions.cs` (verbs + parse), `EventRuntime.cs` (the climb and grab ticks), `Conditions.cs` + `IEventWorld.cs`/`MistyWorld.cs` (`Climbing`), `Parser/WordRegistry.cs`, `GameFiles/ClimbGrabTest.events`.

**Notes**
- Units: the project's metre convention is applied once, at authoring time — Flax's 150 cm/s ladder pace is `1.5`, its 400 cm ladder is `4 m`, its 120/200 cm grab distances are `1.2 m` / `2 m`, and its 4000 cm/s² spring cap is `40 m/s²`. The spring constants themselves (100 strength, 20 damping) are scale-free and unchanged.
- Flax ends a climb when either end leaves the scene; here the same test is the engine's own liveness conversion (a destroyed or unloaded object converts to false), so a destroyed ladder lets go instead of throwing on the next transform read.
- `me is not <state>` is supported for every state word (`moving`, `airborne`, `on ground`, `crouched`, `sprinting`, `climbing`, `reloading`, `touching wall`) from one shared table, so the negated form cannot drift from the positive one; the node carries the flag and each state read applies it. `unless me is climbing` still works and means the same thing.
- `ClimbGrabTest.events` gates the climb start on `if me is not climbing`, which is the new grammar.
- Unverified in Play: that the climber visibly rides the ladder, that the hold point sits 1.2 m in front of the holder at its own height, and that the break distance feels right. The spring maths is checked, the transform wiring is not.

##### 27c-2 — Wander / still (TK)

**Status: DONE** — re-read against `Runtime/Wandering.cs`, `FlaxActions.Movement.cs` (`StepWanderers`) and `FlaxActions.Execute.cs`. `wander` / `wander speed <n|my Speed>` / `wander speed <n> duration <s>` walks a random heading for a third of a second to a second (or the authored duration), then picks another; `still` parks the actor, halts its NavMesh walk and keeps it facing the nearest Player; `me is wandering` / `me is still` read the state, with `me is not …` for free from the shared state table; a real `move` / `goto` / `teleport` clears both. Verified by compiling every source (0 errors), a 44-check headless harness (parse, leg timing/heading maths, condition shapes, registry) and a sweep of all 48 shipped `.events` files (0 unknown actions or conditions, via `Tools/SheetSweep`).
- [x] `Wanderer.cs` — `WanderLeg`, `RandomAngle`, `LegSeconds`, `Start`, `Advance`, `Direction`, pure and in metres (0.05 m/s default, 1/3–1 s legs, 0° = forward)
- [x] `SheetInstance.cs` — `Wander` / `Still` / `StillTarget` (Flax's `Wanderer` tables, kept on the sheet)
- [x] `Actions.cs` — `Wander`/`Still` verbs and parse (`wander [speed <value>] [duration <s>]`, `still`)
- [x] `EventRuntime.cs` — apply, `TickWander` (leg advance, wall probe, facing), `ClearWander` on every real move, `StopAgent`, `NearestPlayer`
- [x] `Conditions.cs` — `Wandering` / `Still`
- [x] `Parser/WordRegistry.cs` — both action rows rewritten, both condition rows added
- [x] `WanderTest.events`

**Notes**
- Flax's default pace is 5 cm/s, which is 0.05 m/s here — a shuffle, so a sheet that wants a real one writes a speed (`wander speed 0.5` is the old 50 cm/s guard).
- Legs are timed in seconds, as in Flax after the guard complaint: a frame-counted leg read as a body standing still at editor frame rates.
- The wall probe is a flat ray one step plus 2 cm ahead (Flax's `WanderProbe`); a blocked leg rolls a new heading, and the body only turns when the new heading is walkable, so a body pinned to a wall cannot spin in place.
- `face <thing>` is the continuous tracker Flax keeps as an ongoing `FaceTarget` move — one slot, so `face Other` replaces the nearest Player a `still` picked and a later `still` replaces a `face`. `look at` stays the one-shot snap and ends the tracker; `face there` snaps once, since a clicked point is not something to keep turning toward.
- `wander` and `still` reset any path the NavMeshAgent was already following before they take over, and a `climb`, `grab` or `jump` drops the wander leg — two orders never share the body.
- Flax also steers a wanderer back onto the NavMesh when it drifts off (`WanderNavMeshLeash`, 50 cm). That is not ported: Misty's `goto` already falls back to a straight line when there is no baked mesh, and a wander is straight-line by design.
- Unverified in Play: that the shuffle reads as wandering rather than twitching, and that the facing turn looks right. The leg timing and headings are checked; the transform wiring is not.
- The sheet sweep now lives in the repo instead of being rebuilt per task: `dotnet run --project "My project/Tools/SheetSweep/SheetSweep.csproj"` parses every shipped `.events`, asks `Actions.Parse` about every action line and `Conditions.Parse` about every condition, prints `file:line` for each one that comes back unknown, and exits 1 if any do. Run it after touching the action or condition grammar.

##### 27c-3 — Checkpoint / respawn
`save checkpoint` (writes `CheckpointX/Y/Z/Yaw` per-actor vars), `respawn at <thing>` (same warp as `teleport`).
- Source: `Runtime/Checkpoints.cs`, `Bridge/FlaxActions/FlaxActions.Execute.cs`.
- Files: `Actions.cs`, `EventRuntime.cs`.

##### 27c-4 — Lift off / land / fly (RTS core)
`lift off` / `land` — raise to `my Altitude` (`LiftHeight`/`LiftOffHeight`, default 200), set `Flying`, raise `when lift off` / `when land`. **The RTS production-pause / build-grid-free parts are deferred** (no Construction/Production/Research in the Misty port).

`fly to <spot|there> at <height>` belongs here rather than with traversal: it is the air-pathing half of `tasks_RTS.md` "Part A — Altitude" / "Part B — Air pathing" (`Altitude.cs` + `AirPath.cs`), and it means nothing without `my Altitude`. It writes the altitude, captures the ground under the unit *before* changing its height, then flies one straight XZ waypoint — no NavMesh route, no terrain gate, and a flyer never raises `when path blocked`. `at 0` puts the unit down where it stands, so one word both lands and moves; `there` is the last clicked position. A per-tick `StepAltitude` pins every flyer's Y to ground + altitude (and settles it on that captured ground once the sheet writes 0), an air-vs-air chase climbs to its target's altitude, and a flying unit's `direction.Y` is flattened so `goto` slides it along its plane. Flax's speed for the hop is a hardcoded 5 cm/s, which reads as a placeholder — choose a real speed (default or `my FlySpeed`) instead of copying it.
- Status: NOT STARTED — `lift off`, `land` and `fly to LZ at 120` all parse to `Unknown`. The `fly` registry row is already deleted (with `climb`); the `lift` / `land` rows still describe behaviour no code has and go with this pass.
- Source: `Runtime/LiftOff.cs`, `Bridge/FlaxActions/FlaxActions.Placement.cs` (lift/land), `Runtime/Altitude.cs`, `Runtime/AirPath.cs`, `Bridge/FlaxActions/FlaxActions.Navigation.cs` (`FlyTo`, `StepAltitude`, `RememberDirectMove`, `ChaseAltitude`), `tasks_RTS.md` (Part A — Altitude, Part B — Air pathing).
- Files: `Actions.cs`, `EventRuntime.cs`, `Triggers.cs`/`TriggerTypes.cs`, `Conditions.cs`, `Parser/WordRegistry.cs`, `GameFiles/FlyTest.events`.

### 28. Camera verbs (MVP)

**Status: DONE** — `camera follows <thing> [by <x> <y> <z>]` / `camera looks at <thing>` / `camera at <thing>` / `camera switch <thing>` / `camera free`, `zoom camera by <n>` / `zoom in` / `zoom out`, `pan camera <left|right|forward|backward> [by <n>]`, `shake camera [strength <n>] [for <s> seconds]`. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — verbs + parse (`camera …`, `zoom …`, `pan …`, `shake …`)
- [x] `EventRuntime.cs` — execute + `TickCamera` (follow re-applies each tick; shake is a decaying offset removed when done)
- [x] `CameraTest.events` acceptance sheet

**Notes**
- `camera follows` stores the current camera→target offset and re-applies it each tick; `camera follows <thing> by <x> <y> <z>` sets an explicit offset; `camera free` clears it.
- `camera switch` enables the target's `Camera` and disables `Camera.main`.
- `zoom` adjusts `fieldOfView` (clamped 10–120); `pan` moves the camera in XZ; `shake` adds a decaying random offset.
- `camera at <x> <y> <z>` (coordinates) is not supported — use `camera at <thing>`.

**Files**
- `My project\Assets\EventManager\Actions.cs`, `EventRuntime.cs`
- `My project\Assets\EventManager\GameFiles\CameraTest.events`

**Acceptance**: put `EventSheet` (`EventFile = CameraTest`) on any actor; `C` → camera follows `Player`; `V` → free; `Z` → zoom in; `X` → shake.

### 29. Lighting & particles

**Status: DONE** — `set light intensity/color/range to <n>`, `enable light` / `disable light` / `toggle light` (on the sheet actor's `Light`, or a child's), `play particle "<name>"` / `stop particle "<name>"`, and the enter-edge trigger `when particle "<name>" ends` (fires on the `isPlaying` falling edge). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — `PlayParticle`/`StopParticle`/`SetLightIntensity`/`SetLightColor`/`SetLightRange`/`EnableLight`/`DisableLight`/`ToggleLight` verbs; parse for `play|stop particle "<name>"`, `set light intensity|color|range to …`, `enable|disable|toggle light` (the `toggle` case splits `light` from the UI `toggle <thing>`)
- [x] `TriggerTypes.cs` — `TriggerKind.ParticleEnd`
- [x] `Triggers.cs` — classify `when particle "<name>" ends` (before the generic `changes`/`becomes` scans)
- [x] `EventRuntime.cs` — `FindLight` (own or child `Light`), `FindParticle`/`FindParticleByName` (named child → scene actor → own/first `ParticleSystem`), the light/particle `Execute` cases, and the `ParticleEnd` poll; `LightTest.events` + `ManagerProbe` logs `my glow` + `intensity` + `lit` + `smoking`

**Notes / limitations**
- The Misty C# preview has no runtime particle-asset loading — the `ParticleSystem` must be authored in the editor (a child named `<name>` under the sheet actor, or a scene actor of that name). Same named-bank pattern as `play sound`/`play music`.
- `set light …` / `enable|disable|toggle light` act on `context.Me`'s `Light` (or a child's); the recommended setup is the `Light` under the actor the `EventSheet` is on.
- `when "<name>" is done` stays the audio `SoundDone` edge (Task 20); particles use `when particle "<name>" ends`.

**Files**
- `My project\Assets\EventManager\Actions.cs`, `TriggerTypes.cs`, `Triggers.cs`, `EventRuntime.cs`
- `My project\Assets\EventManager\GameFiles\LightTest.events`

**Acceptance** (actor with a `Light` + a child `ParticleSystem` named `smoke`, `EventSheet` `EventFile = LightTest`): `L` → intensity 2 + red + `my glow` 1; `K` → `lit=false`; `J` → `lit=true`; `P` → `smoke` plays; when it finishes → `my glow` +10.

### 30. Animation extras

**Status: DONE (2026-12-15, current Misty build)** — both animation backends are used through the same sheet words: `Animator` states when the actor has one, else the legacy `Animation` clips (simple top-down actors, no blending/states). Verified by compiling every source with `MistyEngine.cs` (harness `ALL OK`); Play verification with a real controller/clip pair is still open.
- [x] `play anim "<clip>" [on <thing>]` (Task 9) → `Animator.Play`, with legacy `Animation.Play` fallback (`ClipAnimTest.events`)
- [x] `stop anim` / `set anim speed to <n>` / `set root motion on/off` — **landed with the full Animator API:** stop halts a legacy clip outright and disables an Animator (pose kept) until the next play; speed writes `Animator.speed` / `Animation.speed`; root motion writes `applyRootMotion` and `EventSheet.OnAnimatorMove` forwards the frame (manual apply only without a Character Controller).
- [x] `when anim "<name>" starts` / `reaches <n>%` / `hits "<marker>"` / `ends` — **engine-state now (2026-12-15):** `starts` stays a play-push; `reaches`/`hits`/`ends` poll `GetCurrentAnimatorStateInfo` normalized time/length (legacy clips: `IsPlaying`/`time`), with the sheet timer as fallback. `hits` keeps the authored `hits "<marker>" at <n>%` percentage — the Animator API still exposes no clip-event list (§62h). A legacy clip play still needs `length <s>` for percentages.
- [x] `crossfade animation "<from>" to "<to>"` — triggerable via `Animator.CrossFade` (no completion event, since state can't be queried).

**Notes / limitations**
- Misty now exposes **both** `Animator` (Mecanim) and the legacy **`Animation`** component; there is still no public `AnimationClip` length/event-list API. `play anim` prefers the Animator when an actor has both.
- **Holding the last frame** (e.g. a door staying open) is an **Animator-Controller authoring** choice: set the clip **Loop = off** and give the state **no exit transition**; the script just fires `play anim "Open" on Door`.
- **Caveat:** Task 9 found `Animator.Play` may be a **runtime stub** in the preview (only ever verified to log) — whether it actually animates a real controller is unverified; test in-editor with `DoorTest.events`.
- Fallback that always works (no controller): the new `animate` verb (Task 33) — `animate Door rotate y 90 over 1` sets and **holds** the final transform.

**Files**
- `My project\Assets\EventManager\Actions.cs`, `EventRuntime.cs` (existing `PlayAnimation`)
- `My project\Assets\EventManager\GameFiles\DoorTest.events`

### 31. Audio extras

**Status: DONE** — the Misty engine supports it (`AudioSource`: `Play`/`Stop`/`volume`/`isPlaying`/`loop`; no AudioMixer, so `master` is a tracked multiplier). `stop sound "<name>"`, `stop music`, `fade music to <n> in <s>`, `duck music by <n> for <s>`, `set music/sound/master volume to <n>`, `when music "<name>" ends` / `when music ends` (`when "<name>" is done` already existed). Verified by compiling every source — 0 errors.
- [x] `Actions.cs` — `StopSound`/`StopMusic`/`FadeMusic`/`DuckMusic`/`SetVolume` verbs + parse (`stop sound/music`, `fade`, `duck`, `set … volume`)
- [x] `EventRuntime.cs` — audio volume state + per-frame `UpdateAudio` (fade/duck); apply cases; `PlaySound`/`PlayMusic` respect volumes
- [x] `TriggerTypes.cs` — `MusicEnd`
- [x] `Triggers.cs` — parse `when music ["<name>"] ends`
- [x] `Parser/WordRegistry.cs` — `fade`/`duck` action rows
- [x] `AudioExtrasTest.events`

**Notes**
- `fade`/`duck`/`stop music`/`set music volume` act on the current music (`play music "<clip>"`); `set sound volume` applies to later `play sound`s; `master` scales both.
- `stop sound "<name>"` stops the AudioSource on the object named `<name>`.
- Files: `Actions.cs`, `EventRuntime.cs`, `TriggerTypes.cs`, `Triggers.cs`, `Parser/WordRegistry.cs`, `GameFiles/AudioExtrasTest.events`.

### 32. UI extras (beyond text/button/slider)

**Status: NOT STARTED — reviewed 2026-12-06 against the Flax source and the generated Misty 0.5.0 API.**

Task 32 is three different fidelity tiers, not one feature:
- **Faithful / feasible** — 32b widget value conditions, 32a-1 groups (with a member registry), 32c-1 text changes (polled).
- **Approximate** — 32a-2 focus and 32a-3 navigate (runtime-owned logical focus; Misty has no engine focus API), 32c-2 button press/release (only `Button.onClick`; no pointer state), 32c-4 submit (`InputField.onEndEdit` also fires on blur).
- **Blocked by the Misty preview API** — real keyboard focus for `focus`/`navigate`, UI hit-testing/hover, a button `IsPressed` state, and tooltips. Do not pretend these work.

**Review findings — the current parser silently misparses several Task 32 words.** Fix the parse ordering in the same pass; do not leave these as "unsupported":
- `show group bag` / `hide group bag` hit the generic `show`/`hide` action and become `Show`/`Hide` of an actor named `group` (`Actions.cs:676`, `EventRuntime.cs:3251`) → silent no-op.
- `<thing> is pressed` is parsed as a **key** press (`Conditions.cs:273`) → `RestartButton is pressed` never fires and never warns.
- `text of <thing> is <value>`, `progress of <thing> is <value>`, `slider <thing> is <value>`, `<thing> is focused`, `<thing> is released`, `<thing> is disabled` all fall into the generic `<var> is <value>` comparison (`Conditions.cs:370–448`) and read a variable named `text` / `progress` / `slider` / `<thing>` → silent false.
- `when <thing> is pressed` / `is released` become `KeyPressed`/`KeyReleased` with the button name as the key (`Triggers.cs:134–143`) → `KeyNames.TryNormalize` skips them silently (`EventRuntime.cs:1982`).
- `when <thing> text changes` becomes `VarChanges` on a variable named `<thing>` (`Triggers.cs:383`) → never fires.
- `when <thing> is focused` / `loses focus` / `submits`, and `when row <n> of list <thing> is clicked`, are `Unknown`.
- `set tooltip of <thing> to <value>` parses to `SetTooltipNode` (`Parser/Ast.cs:205`) but no runtime case handles it → falls through to "action not supported yet".

**Task text correction:** Flax has no `when button <n> …`; the shipped trigger shapes are `when <thing> is pressed` / `is released` (`WordRegistry.cs:36–37`, `Triggers.cs:608`). Use the Flax shape.

#### 32.0 — Pre-work bug fixes (do these first)

**Status: DONE (2026-12-08).** All source/doc fixes landed; the project compiles against `MistyEngine.cs` with 0 errors and `SheetSweep` is clean (`57 sheets, 323 action lines, 53 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable`). The Play-only gate passed: `button_test.scene` logged `ButtonClickBug: onClick listener added`, `ButtonClickBug: LMB down (input works)`, `ButtonClickBug: BUTTON CLICKED`, so `Button.onClick.AddListener` fires and 32c-2/32c-3 can rely on it.

Independent UI bugs found during the review. They make the 32 acceptance sheets trustworthy and are needed by 48b anyway.

- [x] `Inventory.cs:45` — `CountOf` returned 0 for every non-empty name: `!string.IsNullOrEmpty(thing) || !bag.TryGetValue(...)` is now `&&`. Verified with a headless harness (`Sword=2, Potion=1, missing=0`), so `my bag count of <thing>`, `combine`, and recipes read real counts.
- [x] `EventRuntime.PaintList` (`:4089`) — repaints every authored row and blanks the ones past `rows.Count`, so `clear list` (and a shorter refill) leaves no stale labels. The row lookup is `<List>Row<n>`, then the legacy `<List><n>`, then a `Row<n>` child of `<List>`.
- [x] `EventRuntime.PaintGrid` (`:4112`) — the slot lookup is `<Grid>Slot<n>`, then the legacy `<Grid><n>`, then a `Slot<n>` child; blanking the tail was already covered by the 64-slot loop.
- [x] `EventRuntime.WireSlotButtons` (`:553`) — uses the same `FindSlotActor` lookup as painting, falls back to a child `Button`, and refuses an empty slot.
- [x] `GridSlotClicked` — `RunEvent` (`:2171`) writes `my ClickedSlot` (the slot text) before the body, and the click listener ignores an empty slot (Flax `BindClickedCell` / `CellClickMatches`).
- [x] `SetText` / `TypeText` (`:4486`, `:4628`) — resolve `GetComponentInChildren<Text>()` as well as `GetComponent<Text>()`, so a Button with a child label works; `SetText` also writes `InputField.text` (Flax `SetText` handles a TextBox, `FlaxActions.Ui.cs:44`).
- [x] `SetControlColor` (`:4592`) — same child fallback for `Image`/`Text`.
- [x] `SetTooltipNode` — `RunStatement` now logs a specific "no tooltip or hover API in this Misty build" warning instead of the generic node-name warning, and the `WordRegistry` row says the same.
- [x] `WordRegistry.cs` — corrected `set tooltip`, `show/hide group`, `focus`/`unfocus`/`navigate`, `my ClickedRow`/`my ClickedSlot`, `clear list`, and the pressed/released/disabled/focused/text/progress/slider rows to say what actually ships. The two `row/slot clicked` trigger rows carried prose in `AltShape`, which is shape data, so the prose was removed and the shapes kept.
- [x] Re-test `Button.onClick.AddListener` in Play before 32c-2 depends on it. **Passed 2026-12-08** (`button_test.scene`): Console showed `ButtonClickBug: onClick listener added`, `ButtonClickBug: LMB down (input works)`, `ButtonClickBug: BUTTON CLICKED`. Task 48c's old note that it did not fire is stale; the `UiEvent` path (`MistyEngine.cs:2735`) invokes the C# listener. 32c-2/32c-3 can use `onClick`; no 3D-collider fallback needed.

**Scene naming change:** `Adventure_test.scene` now names the bag rows/slots Flax-style — `BagList1/2` → `BagListRow1/2`, `BagGrid1/2` → `BagGridSlot1/2` (and their `…Label` children/text). The legacy `<Thing><n>` names still resolve as a fallback, so an old scene keeps working. `my ClickedRow` and the list-row click trigger stay with 32c-3.

#### 32a — Groups, focus & navigation

Split by fidelity — do not ship logical focus as if it were engine focus.

##### 32a-1 — Groups (faithful, one authoring caveat)

**Status: DONE (code/parse) — 2026-12-08.** `show group <tag>` / `hide group <tag>` parse before the generic show/hide (`Actions.cs` `ShowGroup`/`HideGroup`, bare-word tag); `EventRuntime.SetGroupVisible` seeds members from `World.ActorsWithTag`, retains them in a `Dictionary<string, List<GameObject>>` across hides (the engine tag search is active-only), `SetActive`s each member, and on show walks the revealed subtree registering sheets via `EventManager.Register` (which dedupes by actor). An unknown tag warns once. Decision taken: a hidden sheet keeps its queued pushes but runs no triggers — `DrainPushes`/`PollTriggers` skip `!activeInHierarchy` — so `when me appears` fires on reveal. The authoring caveat is documented in code and the registry rows: author panels active, hide on `when scene starts`; an inactive-at-start panel cannot be discovered. Verified headlessly (6 action-parse checks; `SheetSweep` clean, 65 sheets). **Play acceptance passed 2026-12-08** (panel toggles on B/N; the driver sheet must live on an always-active actor, not on the panel itself — a hidden sheet runs no triggers, by design).

- [x] `Actions.cs` — `ActionVerb.ShowGroup`/`HideGroup`; parse `show group <tag>` / `hide group <tag>` **before** the generic `show`/`hide` cases (`Actions.cs:663–689`). The tag is a bare word (Flax `show group bag`), not quoted.
- [x] `EventRuntime.cs` — `SetGroupVisible(tag, on)` over a runtime `Dictionary<string, List<GameObject>>`:
  - [x] seed from `World.ActorsWithTag(tag)` while the group is still active;
  - [x] **retain** members across `hide group` (the engine's `FindGameObjectsWithTag` is active-only, so a hidden panel cannot be found again);
  - [x] `SetActive(on)` on each member (children follow);
  - [x] on `show`, walk the revealed subtree (`Transform.childCount`/`GetChild` + `GetComponent<EventSheet>()`) and `EventManager.Register` each sheet found — an inactive-at-start panel never ran `Awake`;
  - [x] warn once when the tag matches nothing (Flax warns).
- [x] Caveat to document: a panel authored **inactive at scene start** cannot be discovered by the engine; author panels active and hide them with `hide group` on `when scene starts`, or add a small registration component later.
- [x] Decide whether hidden actors' sheets keep ticking. Today `Alive` only checks `Actor != null` (`EventRuntime.cs:502`), so a hidden panel still runs timers/keys; Flax's world queries skip inactive actors. Pick one and document it (recommended: skip trigger polling for `!activeInHierarchy`).
- [x] Acceptance: panel active at start → `hide group bag` hides it; `show group bag` restores it; a missing tag logs once; a sheet inside the panel registers on reveal. **Passed in Play 2026-12-08** (driver sheet on an always-active actor, not on the panel itself).

##### 32a-2 — Focus (logical model only)

- [x] `Actions.cs` — `ActionVerb.Focus`/`Unfocus`; parse `focus <thing>` / `unfocus <thing>`. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `TriggerTypes.cs` — `TriggerKind.Focused`, `TriggerKind.LostFocus`. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `Conditions.cs` — `ConditionKind.Focused`; parse `<thing> is focused` **before** the generic `is` comparison and the key forms. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `Triggers.cs` — `when <thing> is focused` / `when <thing> loses focus` **before** the generic key shape (`Triggers.cs:134`) and the `changes` watcher. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `EventRuntime.cs` — `string FocusedUi`; `focus` sets it (broadcast a `Focused` push), `unfocus` clears it (broadcast `LostFocus`); `Matches` filters by name / `me`. — **code landed (62d/32a-2)** as `UiFocus` plus `FocusActor`; the engine selection is taken when the actor holds a control. **Only the Play check is open.**
- [x] If `InputField.onValueChanged` fires in Play, treat a value change as the user focusing that field and mirror it; otherwise focus state is purely authored. — **Answered without `onValueChanged`:** the engine's selection is mirrored once per tick (`TickUiFocus`), so a click moves the logical focus. **Only the Play check is open.**
- [x] **Limit:** Misty has no `Control.IsFocused` / `Select()` / `ActivateInputField()` (`MistyEngine.cs:1729–1740`), so `focus` does **not** move real keyboard focus or start typing. Document this in the task and the porting doc. — **Documented** in the code, the registry rows and `misty-eventmanager-porting.md` (§62h). No code left.
- [x] Acceptance: `focus NameBox` → `NameBox is focused`; `when NameBox is focused` fires once; `unfocus` fires the loss edge. — **Code done (62d); only the Play check is open.**

##### 32a-3 — Navigate (approximate)

- [x] `FocusNavigation` — port Flax's pure `FocusCandidate` / `First` / `Choose` / `Gap` (`Runtime/FocusNavigation.cs:19–166`) into a new `FocusNavigation.cs` in the port; it is engine-free and testable. — **Code landed (62d)** as `FocusNavigation.cs`. **Only the Play check is open.**
- [x] `Actions.cs` — `ActionVerb.Navigate`, parse `navigate up/down/left/right`. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] Candidate source: a registry of focusable controls (Button / Slider / InputField / Toggle). Prefer an explicit authoring hook — a tag (e.g. `Focusable`) or a tiny `UiFocusable : MonoBehaviour` that registers in `Awake` — because `FindObjectsOfType` only returns scripts and is active-only. — **Landed with a deviation (62d):** candidates are found per step (InputField/Button/Slider on an active actor or child); there is no registry component. **Only the Play check is open.**
- [x] Geometry: centers from `Camera.WorldToScreenPoint(transform.position)`; Misty exposes no control size/rect, so use point centers and document that a straight row/column is preferred but overlap cannot be detected. — **Landed with a deviation (62d):** the projected transform centre plus half its scale, because Misty exposes no layout rect. **Only the Play check is open.**
- [x] Acceptance: three stacked Buttons → `navigate down` moves the logical focus in order; nothing focusable logs one warning (Flax `FlaxActions.Execute.cs:216`). — **Code done (62d); only the Play check is open.**

#### 32b — Widget value conditions (implement first)

- [x] `Conditions.cs` — `ConditionKind.TextIs`, `ProgressIs`, `SliderIs` (+ `ButtonDisabled` while here; Flax has `<thing> is pressed/released/disabled`, `Conditions.cs:1019–1037`). — **code landed (62b/62c/62d); only the Play check is open.**
- [x] Parse **before** the generic key/`is` branches (`Conditions.cs:265–278`, `370–448`), or these shapes keep comparing variables named `text` / `progress` / `slider`. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `IEventWorld.cs` / `MistyWorld.cs` / `NullEventWorld` — `TextOf`, `ProgressOf`, `SliderOf`, `IsButtonDisabled` (Flax `EventWorld.cs:69–77`): — **Landed with a deviation (62c):** the reads are `EventRuntime` helpers on the named actor, not new `IEventWorld` members. **Only the Play check is open.**
  - `TextOf` reads `InputField.text`; optionally fall back to a `Text` on the same actor (port convenience, document it);
  - `ProgressOf` reads `Image.fillAmount` (0–1, already what the port writes);
  - `SliderOf` reads raw `Slider.value` (tolerance 1.0, Flax `Conditions.cs:1058–1066`);
  - `IsButtonDisabled` = `!Button.interactable`; decide what a missing button returns (Flax treats missing as disabled, `FlaxWorld.cs:243`).
- [x] `EventRuntime.SetText` — also write `InputField.text` (Flax `SetText`, `FlaxActions.Ui.cs:44–51`). **Landed in 32.0.**
- [x] `TextIs` supports `<thing> is not <value>` (Flax `Conditions.cs:381–387`). — **code landed (62b/62c/62d); only the Play check is open.**
- [x] Acceptance: `UiExtrasTest.events` asserts text exact/not, progress at 0.5, slider 50, and a disabled button; all parse without an `Unknown` warning. — **The parses are checked headlessly (62c); only the Play check is open.**

#### 32c — Button, list & text-input triggers

Split into four; 32c-1 is safe, the rest depend on UI listeners or approximations.

##### 32c-1 — Text changes (safe; polling)

- [x] `TriggerTypes.cs` — `TriggerKind.TextChanged`. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `Triggers.cs` — `when <thing> text changes` **before** the generic `changes` watcher (`Triggers.cs:383`). — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `EventRuntime.cs` — poll `InputField.text` once per tick against a per-actor last-value dictionary (Flax `EventsManager.UpdateTextControls`, `EventsManager.cs:1956–1978`); fire on a change. Do not depend on `onValueChanged` here. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] Acceptance: typing into a field fires once per edit; `set text of` on a Text does **not** fire it (it is a user-input word). — **Code done (62b); only the Play check is open.**

##### 32c-2 — Button pressed / released (test-dependent)

**Status: DONE (code/parse) — 2026-12-08.** Appended `ButtonPressed`/`ButtonReleased` (`TriggerTypes.cs`); `Triggers.cs` classifies `when <thing> is pressed`/`is released` before the generic key shape when the subject is not a key per `KeyNames.TryNormalize` (`W`/`Space`/`1` stay key presses); `EventRuntime.WireButtonTriggers` wires `Button.onClick` for named and `me`/`my` buttons and broadcasts ButtonPressed → Clicked → ButtonReleased to every sheet, with `Matches` filtering by name/`Other` (so `when <thing> is clicked` now answers UI buttons too; the 3D raycast poll is unchanged). Misty has no pressed state, so press and release are raised together on the completed click — there is no held form — and a disabled button never fires `onClick`. Verified headlessly: 11 classification checks pass (keys stay keys, `RestartButton`/`me` are buttons, player/control-group forms unchanged) and `SheetSweep` is clean (64 sheets, 0 unreadable). **Play acceptance passed 2026-12-08:** the log showed `ButtonsTest: Restart pressed` → `Restart clicked` → `Restart released` in order (the `EventManager.SceneName` warning belongs to the sheet's own `restart scene` body, not the click path). `ButtonsTest.events` gained pressed/released blocks.

- [x] Correct the shape to Flax's `when <thing> is pressed` / `is released`; do **not** add a numeric `button <n>` form.
- [x] `TriggerTypes.cs` — `TriggerKind.ButtonPressed`, `TriggerKind.ButtonReleased`.
- [x] `Triggers.cs` — parse both **before** the generic key shape, using the same "not a key name" test Flax uses (`Triggers.cs:605–617`).
- [x] `EventRuntime.cs` — wire `Button.onClick` for every button named by a sheet. On click: raise `ButtonPressed`; then raise `ButtonReleased` on the same frame or latch it to the next mouse-up. This approximates Flax's press/release because Misty's `Button` exposes no `IsPressed` (`MistyEngine.cs:1692–1699`).
- [x] Also route `when <thing> is clicked` through the same UI `onClick`; today `Clicked` is a 3D raycast only (`EventRuntime.cs:1470`, `1635`), so a UI Button answers neither `clicked` nor `pressed`.
- [x] **Gate:** `AddListener` passed in Play 2026-12-08 (`onClick listener added`, `LMB down (input works)`, `BUTTON CLICKED`); this subtask can use UI `onClick`.
- [x] Acceptance (only if listeners fire): `RestartButton is pressed` fires once per click; `is released` fires once; a disabled button stays silent. **Passed in Play 2026-12-08** (pressed → clicked → released logged in order).

##### 32c-3 — Row / slot clicks (generalize `GridSlotClicked`)

**Status: DONE (code/parse) — 2026-12-08.** Added `TriggerKind.RowClicked` with `List`/`Row` on the descriptor and push signal (`TriggerTypes.cs`); `Triggers.cs` classifies `when row <n> of list <thing> is clicked` beside the slot form; `EventRuntime` wires each authored row’s Button (`WireRowButtons`), refuses a blank row from the runtime list, matches `List`/`Row`, and writes `my ClickedRow` before the body alongside `my ClickedSlot`. **Still needs:** an authored `Button` on each row actor — the list rows in `Adventure_test.scene` are Text-only today. The 32.0 `AddListener` Play test passed 2026-12-08, so the mouse path is open. Child `Icon`/`Text` clicks count through the row Button; no raycast walk-up is involved. `GameFiles/RowClickTest.events` added.
- [x] Add the matching `RowClicked` kind beside `GridSlotClicked` (the task’s "matching kinds" option) instead of rewriting the slot path to `ClickedCell`.
- [x] `Triggers.cs` — parse the row form before the generic `is clicked` / `changes` shapes; the slot form was already classified.
- [x] `EventRuntime.Matches` — filter `List`/`Row` and `Grid`/`Slot`; child `Icon`/`Text` clicks reach the row/slot Button in the UI, so no actor walk-up is needed for the Button path (a future 3D pick would need it).
- [x] Refuse a blank row/slot from the runtime model; write `my ClickedRow` / `my ClickedSlot` before the body.
- [x] `PaintList` / `PaintGrid` / `WireSlotButtons` / `WireRowButtons` — Flax naming (`<Thing>Row<n>` / `<Thing>Slot<n>`, legacy `<Thing><n>` fallback).
- [x] Rows/slots need an authored `Button` (or child Button); `PaintList` still writes `Text` only, so the row Button is scene authoring.
- [ ] Acceptance in Play — `RowClickTest.events` + a two-row list with Buttons: clicking a non-empty row fires once and `my ClickedRow` matches; an empty row never fires; `BagTest.events` covers the slot.

##### 32c-4 — Submit (partial)

- [x] `TriggerTypes.cs` — `TriggerKind.Submitted`. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `Triggers.cs` — `when <thing> submits` before the generic shapes. — **code landed (62b/62c/62d); only the Play check is open.**
- [x] `EventRuntime.cs` — `InputField.onEndEdit` if listeners fire; gate on `Input.GetKeyDown(Return)` to exclude a plain blur if the event timing allows. If listeners do not fire, use `Input.GetKeyDown(Return)` plus the last field that emitted a change as a documented heuristic. — **Landed with a deviation (62b):** the trigger is `Return` while the field holds the selection, so a blur never fires it. **Only the Play check is open.**
- [x] Document that `onEndEdit` also fires on focus loss (`MistyEngine.cs:1739`) and there is no `IsFocused` to tell them apart. — **Documented** in the registry row and the porting doc; the `Return` gate is why a blur does not fire. No code left.
- [x] Acceptance: Enter in a focused field fires once; a blur alone either does not fire (if gated) or is documented. — **Code done (62b); only the Play check is open.**

#### Deferred / blocked (do not implement as if faithful)

- [ ] `set tooltip of <thing> to <value>` — no tooltip API; keep the warning and correct the registry row unless a runtime tooltip panel is designed.
- [ ] Real keyboard focus for `focus`/`navigate` — blocked on `InputField` exposing focus/select/activate.
- [ ] UI hover (`when <thing> is hovered`) — currently a 3D raycast (`EventRuntime.cs:1586`); no UI hover API.
- [ ] `when button <n> …` — not a Flax shape; do not add it.

**Files**
- `Actions.cs`, `EventRuntime.cs`, `Conditions.cs`, `TriggerTypes.cs`, `Triggers.cs`, `IEventWorld.cs`, `MistyWorld.cs`, `Parser/WordRegistry.cs`
- new `FocusNavigation.cs`, optional `UiGroups.cs` / `UiFocusable.cs`
- `Inventory.cs` (32.0 bug fixes)
- `GameFiles/UiExtrasTest.events` (acceptance sheet)

**Order**
1. 32.0 bug fixes (Inventory, painting/naming, ClickedSlot, child component lookup, tooltip warning, registry corrections).
2. 32b (cheap, isolates parser-preemption).
3. 32a-1 groups.
4. 32c-1 text changes.
5. 32a-2/32a-3 focus/navigate (logical, documented).
6. 32c-2/32c-3/32c-4 (listener-dependent; re-test first).

**Acceptance (in-editor Play)**
- `UiExtrasTest.events` exercises every shipped shape; `Tools/SheetSweep` reports 0 unknown actions/conditions.
- `Button.onClick.AddListener`, `InputField.onValueChanged` and `InputField.onEndEdit` are explicitly verified in Play. If only `onClick` works, record which 32c parts shipped and which were deferred.
- No Task 32 word falls through to a silent generic parse or the generic "action not supported yet: <Node>" warning.

### 33. Tween

**Status: DONE (code)** — the transform-animation fallback is `animate`, and 62a added the general `tween` (position/alpha/scale/color, every easing) with `when tween <thing> ends`. **Only the Play check is open:** no tween has been watched.
- [x] `animate <thing> rotate|move <axis> <value> over <s> [easing linear|ease in|ease out|ease in out]` — one-shot eased transform animation that **holds the final value** (rotate via `transform.Rotate`, move via `transform.position`); a new `animate` on the same subject replaces the old one. Uses the scaled clock.
- [x] `WordRegistry.cs` — registered the `animate` action word (2 example rows)
- [x] `tween <thing> to <x> <y> <z> over <s> [easing …]` (position/alpha/scale/color) + `when tween <thing> ends` (`TriggerKind.TweenEnd`) — **code landed (62a):** `Tweens.cs` holds the rules, `tween` parses all four properties with every easing, and `when tween <thing> ends` is a real trigger that fires on the tweened actor's sheet. **Only the Play check is open** — no tween has been watched on screen.

**Notes**
- `animate` covers the common "open a door / slide a platform once and hold" case without an Animator Controller; `moveplatform` (Task 34) is the ping-pong variant.
- Files: `Actions.cs`, `EventRuntime.cs` (`AnimState` + `TickAnimations`), `Parser/WordRegistry.cs`, `GameFiles/DoorTest.events`.

### 34. Moving platforms

**Status: DONE** — `moveplatform <thing> <axis> <distance> in <time> [easing linear|ease in|ease out|ease in out]` starts a ping-pong sweep along a world axis (x/y/z) by the signed distance, advanced each tick. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — `ActionVerb.MovePlatform` + `Easing` field on `ActionSpec`; parse `moveplatform <thing> <axis> <distance> in <time> [easing …]`
- [x] `EventRuntime.cs` — `PlatformState` list + `TickPlatforms` (ping-pong `Phase` in legs, `Ease` per leg) + `MovePlatform` execute (retargets same subject); `Tick` computes `delta` from the scaled clock
- [x] `PlatformTest.events`

**Notes**
- Ping-pong: leg 0 sweeps start→start+distance, leg 1 sweeps back, repeating; easing is applied per leg. A new `moveplatform` on the same subject replaces the old sweep.
- Uses the scaled clock (`TimeScale`), so platforms freeze when `set time scale to 0`.
- `moveplatform` moves `transform.position` directly (no Rigidbody/physics coupling in the preview).

**Files**
- `My project\Assets\EventManager\Actions.cs`, `EventRuntime.cs`
- `My project\Assets\EventManager\GameFiles\PlatformTest.events`

**Acceptance** (a `Plat1` cube, `EventSheet` `EventFile = PlatformTest`): `M` → `Plat1` ping-pongs +x by 5 over 2 s (linear); `E` → ping-pongs +y by 3 over 1.5 s (ease in out).

### 35. Time scale

**Status: DONE** — `set time scale to <n>` drives a runtime-level scaled clock (`0` = pause, `1` = normal, `2` = double). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — new `ActionVerb.SetTimeScale`; the `set time scale to <n>` parse now produces it (previously mis-routed to `Scale`/`localScale`)
- [x] `EventRuntime.cs` — `public double TimeScale` (default 1); `SetTimeScale` execute sets it (clamped ≥ 0, warns once if no number)
- [x] `EventManager.cs` — maintains `scaledTime += Time.unscaledDeltaTime * Runtime.TimeScale` and feeds it to `Tick` (hot-reload poll stays on engine `Time.time`)
- [x] `Rotator.cs` — spins with `Time.unscaledDeltaTime * Runtime.TimeScale` so the test cube pauses
- [x] `TimeScaleTest.events` + `ManagerProbe` logs `my ts`/`timeScale`

**Notes / deviations**
- **The engine clock cannot be set from scripts:** `Misty.Time.timeScale` has an `internal` setter and the native engine calls `Time.SetTime(...)` every frame, overwriting any script write. So `set time scale` does **not** touch `Misty.Time.timeScale`; it drives our own `EventRuntime.TimeScale` instead.
- Scaled: event timers (`when every … seconds`, `wait`), the `EventManager` tick clock, and the `Rotator` test cube. `Update`/key-poll stay unscaled, so key triggers still fire while paused (press `Y` to resume after `T`).
- **Not scaled (engine-driven):** particles, physics/Rigidbody, engine `Animator`, and `Misty.Time.time`/`deltaTime` keep running at `timeScale = 0` — the preview exposes no per-system time-scale flag. Use the `Rotator` cube to see the pause; `Test.scene` has a `Cube` with `Rotator` + `EventSheet`.

**Files**
- `My project\Assets\EventManager\Actions.cs`, `EventRuntime.cs`, `EventManager.cs`
- `My project\Assets\Scripts\Rotator.cs`
- `My project\Assets\EventManager\GameFiles\TimeScaleTest.events`

**Acceptance** (actor with `EventSheet` `EventFile = TimeScaleTest`): `T` → `timeScale=0` (paused, `1s tick` stops); `Y` → `timeScale=1` (resumes); `ManagerProbe` logs `timeScale`.

### 36. Prefab / scene spawning

**Status: DONE** — `spawn prefab "<name>" at <thing>` (template-actor clone), `spawn scene "<name>"` / `add scene "<name>"` (additive `SceneManager.LoadScene`), `unload scene "<name>"` (`UnloadSceneAsync`). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — `SpawnScene`/`AddScene`/`UnloadScene` verbs; `spawn scene "<name>" [at <thing>]` split out of `spawn`; new `add scene` and `unload scene` cases
- [x] `EventRuntime.cs` — `SpawnScene`/`AddScene` → `SceneManager.LoadScene(name, Additive)`; `UnloadScene` → `SceneManager.UnloadSceneAsync(name)` (warns once if no name)
- [x] `SpawnTest.events` + `ManagerProbe` logs `my spawned`

**Notes / limitations**
- **No prefab asset system in the Misty C# preview:** `spawn prefab "<name>"` / `spawn <thing>` clones a **template GameObject already in the scene** named `<name>` via `Object.Instantiate` (place it inactive or far away). There is no `.prefab` file loader.
- `spawn scene` and `add scene` are both **additive** loads (the preview has no per-spawn object placement); `spawn scene "X" at <thing>` ignores the `at` target. The scene must exist and be in `ProjectSettings/BuildSettings.json` (File ▸ Build) or the load fails.
- `unload scene` is async (`UnloadSceneAsync`); the scene must have been loaded additively.

**Files**
- `My project\Assets\EventManager\Actions.cs`, `EventRuntime.cs`
- `My project\Assets\EventManager\GameFiles\SpawnTest.events`

**Acceptance** (template `Bullet` GameObject + a `HUD` scene in Build Settings, `EventSheet` `EventFile = SpawnTest`): `P` → clones `Bullet` at the actor; `S`/`A` → `HUD` loads additively; `U` → `HUD` unloads; `ManagerProbe` logs `my spawned`.

### 37. Quit

**Status: DONE** — `quit` / `quit game` calls `Misty.Application.Quit()` (stops Play in the editor / exits the build). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Actions.cs` — new `ActionVerb.Quit`; `case "quit"` parses both `quit` and `quit game`
- [x] `EventRuntime.cs` — `Quit` execute → `Misty.Application.Quit()`
- [x] `QuitTest.events` + `ManagerProbe` logs `my q`

**Files**
- `My project\Assets\EventManager\Actions.cs`, `EventRuntime.cs`
- `My project\Assets\EventManager\GameFiles\QuitTest.events`

**Acceptance** (actor with `EventSheet` `EventFile = QuitTest`): press `Q` → `QuitTest: Q -> quit game` prints and Play stops (editor) / the app quits (build).

### 38. Combat (split into sub-tasks)

**Source of truth.** These sub-tasks are ports of the Flax runtime files linked in each part. Re-read the linked file before writing any part — the words, the rules and the data-file shapes come from it, not from this list:

| Area | Flax source |
|---|---|
| Damage, aim, typed hits | [Runtime/CombatHit.cs](../New/EventManager/EventManager/Source/Game/Runtime/CombatHit.cs), [Runtime/DamageTypes.cs](../New/EventManager/EventManager/Source/Game/Runtime/DamageTypes.cs), [Runtime/Targeting.cs](../New/EventManager/EventManager/Source/Game/Runtime/Targeting.cs), [Runtime/DamageNumbers.cs](../New/EventManager/EventManager/Source/Game/Runtime/DamageNumbers.cs) |
| Buffs & debuffs | [Runtime/Buffs.cs](../New/EventManager/EventManager/Source/Game/Runtime/Buffs.cs) |
| Cooldowns | [Runtime/Cooldowns.cs](../New/EventManager/EventManager/Source/Game/Runtime/Cooldowns.cs) |
| Spells & cast | [Runtime/Spells.cs](../New/EventManager/EventManager/Source/Game/Runtime/Spells.cs), [Runtime/SpellCasting.cs](../New/EventManager/EventManager/Source/Game/Runtime/SpellCasting.cs), [Bridge/FlaxActions/FlaxActions.Spells.cs](../New/EventManager/EventManager/Source/Game/Bridge/FlaxActions/FlaxActions.Spells.cs), [GameFiles/SpellData.events](../New/EventManager/EventManager/Source/Game/GameFiles/SpellData.events) |
| Per-player tech | [Runtime/Tech.cs](../New/EventManager/EventManager/Source/Game/Runtime/Tech.cs), [Runtime/Weapons.cs](../New/EventManager/EventManager/Source/Game/Runtime/Weapons.cs) |
| Skills | [Runtime/SkillData.cs](../New/EventManager/EventManager/Source/Game/Runtime/SkillData.cs), [Runtime/SkillTree.cs](../New/EventManager/EventManager/Source/Game/Runtime/SkillTree.cs), [Runtime/SkillEffects.cs](../New/EventManager/EventManager/Source/Game/Runtime/SkillEffects.cs), [GameFiles/SkillTree.events](../New/EventManager/EventManager/Source/Game/GameFiles/SkillTree.events) |
| Research | [Runtime/ResearchManager.cs](../New/EventManager/EventManager/Source/Game/Runtime/ResearchManager.cs), [GameFiles/Upgrades.events](../New/EventManager/EventManager/Source/Game/GameFiles/Upgrades.events) |
| Words, triggers, conditions | [Runtime/ActionWords.cs](../New/EventManager/EventManager/Source/Game/Runtime/ActionWords.cs), [Runtime/Triggers.cs](../New/EventManager/EventManager/Source/Game/Runtime/Triggers.cs), [Runtime/Conditions.cs](../New/EventManager/EventManager/Source/Game/Runtime/Conditions.cs) |

The word list the port already ships (`Parser/WordRegistry.cs`) was copied from the source, so its rows for `add buff`, `cast`, `put … on cooldown`, `spend skill point`, `reset skills` and the skill / cooldown / buff / tech values already describe the intended behaviour. They are promises the runtime does not keep yet: implement to those rows and do not rewrite them. Anything in an older version of this list that the source does not have (for example a `has buff` condition) is not a task — the source has no such word.

**38a — Damage & aim**: `damage <target> by <n> [<type>]`, `damage area around <spot> by <n> [for radius <r>]`, `aim "<ability>" [at <thing>]` / `cancel aim`, `when aim picks`, `when <thing> health low`.
- Files: `Actions.cs`, `EventRuntime.cs`, `TriggerTypes.cs` (AimPicked/HealthLow).
- Source: [Runtime/CombatHit.cs](../New/EventManager/EventManager/Source/Game/Runtime/CombatHit.cs) (the typed hit), [Runtime/Targeting.cs](../New/EventManager/EventManager/Source/Game/Runtime/Targeting.cs) (`aim` / `cancel aim` / `when my aim picks`), [Runtime/DamageTypes.cs](../New/EventManager/EventManager/Source/Game/Runtime/DamageTypes.cs) (resistances).

**38b — Weapons, ammo & reload**

**Status: DONE** — new `Weapons.cs` (`WeaponStats`/`WeaponData`/`BulletMath`) on top of a new shared `Parser/DataTable.cs`; `set weapon to "<name>"` / `weapon "<name>"` / `set ammo <weapon> to <n>` / `add <n> to ammo <weapon>` / `reload [<weapon>]` execute (the parser already emitted those nodes — the runtime only had to act on them); conditions `weapon is <name>` / `ammo <weapon> is <n>` (incl. `ammo my Weapon`) / `reloading` / `me is reloading`; `when reload completes`; `spawn Bullet` is weapon-aware (bullet type, pellet fan, stamped numbers). Verified by compiling every source with `MistyEngine.cs` — 0 errors; plus a throwaway headless harness — 38/38 checks (built-ins, data-only weapon, global override, all six statement shapes, all five condition shapes, the trigger, `WeaponTest.events` parsing, and the spread/reflect/blast geometry).
- [x] `Parser/DataTable.cs` — new: the one `<Row><Field>` loader (`LoadData`/`TrySplit`/`CanonicalFor`/`TryRead`/`MergeWith`) + `DataFile.ForEachLiteral`; live globals beat the file, fields match longest-first
- [x] `Weapons.cs` — new: `WeaponStats` (17 fields), `WeaponData` (5 built-ins + data overlay + `ForActor`/`ReadAmmo`/`WriteAmmo` on a per-actor `<Weapon>Ammo`), `BulletMath` (`SpreadAngles`/`Reflect`/`WithinBlast`)
- [x] `EventRuntime.cs` — `Cooldowns` table ticked on the **scaled** clock; `SetWeaponNode`/`SetAmmoNode`/`AddAmmoNode`/`ReloadNode` handlers (they previously fell through to "action not supported yet"); `my Ammo` and `my "<timer>" cooldown` reads; `SpawnAction` (weapon resolution, pellet fan, `offset`, stamping, shot sound)
- [x] `Conditions.cs` — `WeaponIs`/`AmmoIs`/`Reloading` parse + eval (before the generic `<var> is <value>` shape, so `weapon`/`ammo` are never read as variables)
- [x] `TriggerTypes.cs` / `Triggers.cs` — `ReloadComplete`; classify `when reload completes`
- [x] `SheetInstance.cs` — `ReloadSeen` (one fire per finished reload)
- [x] `Actions.cs` — `spawn … offset <n>`
- [x] `EventManager.cs` — loads `WeaponData.events` at startup and on hot reload
- [x] `GameFiles/WeaponData.events` (data-only `Flamer`) + `GameFiles/WeaponTest.events` (1/2/3 weapon, 4 held-weapon check, R reload, Space fire, out-of-ammo poll)

**Notes / deviations**
- **Metres, not centimetres.** `Speed`, `Knockback`, `Blast` and `spawn … offset` all use the port's units: pistol bullet 4 m/s, shotgun 3.6, uzi 4.6, rocket 1.8, rocket blast 3.2 m, grenade 4 m, knockback ~1 m. A ported TK sheet's `offset 30` must become `offset 0.3`. Damage/rate/spread/reload/ammo are unitless and copied from Flax unchanged.
- **No per-player tech on weapons yet.** Flax layered `base × Player<N><Weapon><Field>BonusMultiplier + <Field>` on every numeric field (`Tech.Scale`); the port has `Tech.cs` since 13.7d (levels only) but `Weapons.ForActor` still returns the shared numbers, so `Player2 PistolDamage` does nothing. Task 38g closes this.
- **Bullet templates must exist in the scene.** `spawn Bullet` clones a scene object named after the held weapon's bullet type — `Bullet` (Pistol), `ShotgunPellet`, `UziBullet`, `Rocket`, `Grenade` — found with `GameObject.Find`, so the template has to be active and placed away from the action. Only `Bullet` exists (`Main.scene`); the other four need authoring before those weapons visibly fire. A missing template logs once (`spawn template not found`), not per frame.
- **No wall impact yet.** Flax's `TK_Bullet.events` reacts with `when me touches wall`; the port has the polled `me is touching <thing>` condition but no `touches` trigger, so bullet sheets can stop at a named actor only. Adding `TriggerKind.Touches` is the follow-on.
- **Per-sheet variable stores.** The port keeps one `EventVariables` per sheet, so stamped bullet variables (`BulletSpeed`, `Life`/`TimeLeft`, `damage`, `knockback`, `blast`, `Bounce`/`Explosive`/`Pierce`, `fromSpread`, `shooter`) are written into the clone's own store via `SheetFor(clone)`; a clone without a sheet falls back to the shooter's store.
- `reload` is a named timer in the shared `Cooldowns` table (`Cooldowns.ReloadTimer`), so `reloading`, `when reload completes`, `my "reload" cooldown` and `set time scale` all agree; switching weapons drops a reload in progress.
- `DataTable` is deliberately general — `EnemyTypes`, `ItemData` and `AffixData` (not ported yet) are meant to read through the same walk — and it keeps the file's row order (`RowNames`), so a weighted table's tie-breaks and a "first entry" test are stable across runs.

**Files**
- `My project\Assets\EventManager\Weapons.cs` (new), `Parser\DataTable.cs` (new)
- `EventRuntime.cs`, `Conditions.cs`, `EventManager.cs`, `SheetInstance.cs`, `TriggerTypes.cs`, `Triggers.cs`, `Actions.cs`
- `GameFiles\WeaponData.events`, `GameFiles\WeaponTest.events`

**Acceptance** (actor with `EventSheet` `EventFile = WeaponTest`, plus a `Bullet` template in the scene): `1`/`2`/`3` → `weapon: Pistol`/`Shotgun`/`Flamer`; `4` while holding the pistol → `still holding the pistol`; `R` → `reloading…` then `reload complete` after the weapon's reload time; `Space` → a clone at 0.6 m with `my BulletSpeed`/`my damage` stamped and one round spent (`ammo my Weapon` down by 1), silent while `reloading` or empty; every 2 s on an empty weapon → `out of ammo - press R`. Shotgun entry fires six pellets across 12°; a data-only `Flamer` resolves from `WeaponData.events`.

**38c — Buffs & debuffs** (Flax Task 27 Part C)

**Status: DONE (code) 2026-12-09.** New `Buffs.cs` ports `Runtime/Buffs.cs` (the rule, the instance, the aggregate and the read-backs), and `EventRuntime.Buffs.cs` runs the word: `add buff` / `remove buff` resolve the target, evaluate the modifiers, apply the rule and raise `BuffStarts` only for a fresh copy, `BuffEnds` on removal and on expiry. The time used is the scaled event clock (`TickBuffs` right after `cooldowns.Tick`), so `set time scale` slows a buff too. The wrong `Buffs` stub in `Parser/SystemStubs.cs` is deleted, so `my "stim" time left` now builds `buff stim time left` and `EventContext.ReadMy` answers it from the manager. **Play not run:** no sheet actor has a buff test scene, so the numbers are arithmetic-verified only.

**Port notes**
- The words parse in `Parser/EventParser.ParseBuff` into a `BuffNode` (name, target, rule, duration value, modifiers), not in `Actions.cs`, so a missing `for <n> seconds` is a load error — the source requires the duration and this port now says so at parse time. `adding`/`multiplying` values may be any value the language reads (`40`, `my Reach`).
- **One store per sheet.** `Buffs` records the `EventVariables` an actor's buff was added with and writes every stat through it, because Flax's single game-wide store does not exist here. `Clear(actor)` runs in `EventRuntime.Remove` (death/despawn), and `Reset()` is the scene-restart hook.
- `Buffs.Remove(actor, name)` and `Tick(dt)` take no store (they use the recorded one), unlike the source's `(variables, …)` parameters; the rest of the manager matches the source.
- Health stats are captured and written through `HealthManager` (`Exists` / `ExistingSpelling` are the two small additions), so a buff that names `MaxHealth` changes a sheet's `my Max Health` and puts the same spelling back afterwards.
- Harness: 15 checks (time-left name and read-back, default duration, base capture, refresh/stack/ignore, `base × multiplier + amount`, canonical stat, expiry restore, sheet's own `BaseSpeed` restored, remove, permanent, both parse shapes, missing-duration error). `SheetSweep`: 77 sheets, 497 action lines, 0 unreadable.
- Not ported: nothing from `Runtime/Buffs.cs` is left out; `Permanent` and `Source` are kept for 39's skill passives and for `other` in `when buff … starts`.

What the source does (read `Runtime/Buffs.cs` before writing this):
- `BuffRule` — `Refresh` (default; the running copy takes the newest numbers on a fresh timer and no start is reported), `Stack` (a second copy runs alongside, so its modifiers add up), `Ignore` (refused while one is running; `Add` returns false).
- `BuffInstance` — name, `Duration`, `Remaining`, `Permanent` (a skill passive: infinite, only `remove buff` / `reset skills` ends it), rule, source actor (handed to `when buff … starts` as `other`), and a list of `BuffModifier` (`Stat` + `Amount` or `Multiplier`; `HasAmount` / `HasMultiplier` say which).
- `Buffs.DefaultDuration` = 8 s when a line gives no duration; a non-positive duration falls back to it.
- **The manager owns the aggregate.** The first buff on a stat records the actor's current value as the base and writes it as `my Base<Stat>`; a sheet's own `Base<Stat>` is saved and put back at the end. Every change rewrites the stat as `base × Π multipliers + Σ amounts`, and when the last buff on that stat ends the base is written back, `Base<Stat>` is dropped (or the sheet's own restored), and a stat the actor never had is removed again. Health stats are canonicalised through `HealthManager.TryStat`, so `my Max Health` and `my MaxHealth` are one stat. A sheet that never adds a buff stores nothing and keeps hand-writing its stats.
- `Tick(dt)` returns the `(actor, name, source)` ends so the runtime can raise `when buff … ends` **before** its push drain — the event runs in the tick the timer ran out. `Clear(actor)` on death/despawn; `Reset` on a scene restart.
- Read-backs: `IsActive` / `CountOf` / `TimeLeft` (the longest remaining copy) / `ActiveNames` / `ActiveActors`.
- `my "<name>" time left` is one variable the parser builds (`Buffs.TimeLeftName`) and `EventContext.ReadMy` answers from the manager before ordinary locals.

Words (source `ActionWords.AddBuff` / `RemoveBuff`, rows already in `WordRegistry.cs`):
| Line | Shape |
|---|---|
| `add buff "<name>" [to <target>] for <n> seconds [refresh\|stack\|ignore]` | the duration is required (a missing `for <n> seconds` is a parse error, not a default); target defaults to `me` |
| `… adding <n> to my <stat>` | an amount modifier; `<n>` may be an expression |
| `… multiplying my <stat> by <n>` | a multiplier modifier |
| `remove buff "<name>" [from <target>]` | ends every copy and puts the stats back |

Clauses chain with `and`. `BuffCommands.ExecuteAdd` / `ExecuteRemove` resolve the target (`me` / `other` / a named actor), evaluate the modifiers, apply the rule, and raise `BuffStarts` only when a fresh copy began (a refresh does not re-fire) or `BuffEnds` on a removal.

Triggers: `when buff "<name>" starts` / `when buff "<name>" ends`, pushed to the **buffed** actor's sheet with the buff name matched and the applier in `other`. There is **no** `has buff` condition in the source — do not add one. `Buffs.IsActive` is the manager's answer if a condition is ever wanted.

Misty deviation: globals and locals live per sheet (`SheetInstance.Variables`), so the manager must write through the buffed actor's own store (`VariablesFor`, as 13.7d research does) — Flax had one store for the whole game.

- Files: new `Buffs.cs` (manager) and `EventRuntime.Buffs.cs` (the word, the tick, the push), `Parser/Ast.cs` (`BuffNode`), `Parser/EventParser.cs` (`ParseBuff` for both shapes), `Parser/SystemStubs.cs` (the wrong stub is deleted), `EventRuntime.cs` (`Buffs` read by `ReadMy`, the tick, `Remove`), `TriggerTypes.cs` / `Triggers.cs` / `EventRuntime.Matches` (`BuffStarts`, `BuffEnds`), `HealthManager.cs` (`Exists`, `ExistingSpelling`), `GameFiles/BuffTest.events`, harness checks.
- Acceptance (`BuffTest.events`): press a key → `add buff "stim" to me for 8 seconds adding 40 to my Speed`; print shows `my Speed` at base + 40 and `my BaseSpeed` at the base; a second press under `refresh` restarts the timer without a second start print; `multiplying my Speed by 1.5 and adding 10 to my Speed` gives `base × 1.5 + 10`; when the timer runs out `my Speed` is back and `my BaseSpeed` is gone; `when buff "stim" ends` prints once.

---

**38d — Cooldowns** (Flax Task 27 Part E)

**Status: DONE (code) 2026-12-09.** `Parser/Cooldowns.cs` already matched the source; this change adds the words around it: `put "<name>" on cooldown for <n> [seconds]` (`ActionVerb.PutOnCooldown`), the condition `my "<name>" is ready` / `is not ready` (`ConditionKind.CooldownReady`), the trigger `when "<name>" is ready` / `when my "<name>" is ready` (polled on `Completion`, so it fires once per expiry), and the value reads `my "<name>" cooldown` (already there) and `my <Spell>Cooldown`. Only the spell's own timer entry is left, and that is 38e. **Play not run:** the acceptance sheet needs a scene actor with `CooldownTest`.

**Port notes**
- `put` is an ordinary raw action, so it parses in `Actions.Parse`; a missing `for` leaves the verb Unknown and warns once at run time instead of failing at load. A negative duration is clamped to 0 in the executor, which clears the timer and counts one completion (the source's rule).
- `put` on a global sheet (no actor) warns once and times nothing, as Flax did.
- `my <Spell>Cooldown` falls back to the timer named `<Spell>` only when the sheet has no local of that name, so a sheet may still keep its own variable. `bind` rounding already goes through `Cooldowns.IsReadout`.
- The `when "<name>" is ready` poll keeps its own seen count per event (`SheetInstance.CooldownSeen`), the same shape `when reload completes` uses; a timer that was never started never fires it.
- Harness: 9 checks (never-started ready, start, tick, expiry counts one completion, ready does not count again, `for 0 seconds`, the `put` parse, both condition forms, both trigger forms). `SheetSweep`: 78 sheets, 504 action lines, 79 conditions, 0 unreadable.

What the source does (`Runtime/Cooldowns.cs`):
- Seconds remaining per actor per name, names case-insensitive, so two abilities on one sheet and one ability on two units cool down independently.
- `Start(actor, name, seconds)` refreshes rather than stacks; `seconds <= 0` clears the timer instead and counts one completion, so `for 0 seconds` reads ready at once.
- `Ready` = `Remaining <= 0`; `Remaining`, `Count`, `Forget(actor, name)`, `Clear(actor)` on death, `Reset()` per session.
- `Tick(dt)` walks every timer once and drops the expired ones.
- `Completion(actor, name)` counts expiries, which is what makes `when "<name>" is ready` a **one-shot edge**: the sheet compares the count with the last one it saw, the same rule the old weapon clock used for `when reload completes`. A bare `Ready` poll would fire every tick.
- `DisplaySeconds(remaining)` = whole seconds rounded up, for a label only; gates and progress binds keep the exact number. `IsReadout(variable)` says whether a bind's text is a countdown, so only that text is rounded.

Words:
| Line | Kind | Shape |
|---|---|---|
| `put "<name>" on cooldown for <n> [seconds]` | action | `ActionWords` `put` case; the name is quoted so a two-word timer stays one name; duration clamped at 0 |
| `my "<name>" is ready` / `is not ready` | condition | `ConditionKind.CooldownReady` with `Negated`, checked **before** the generic `<var> is <value>` shape so the quoted name is never a variable |
| `my "<name>" cooldown` | value | the parser joins it to `cooldown <name>`; `ReadMy` answers live seconds |
| `when "<name>" is ready` / `when my "<name>" is ready` | trigger | the expiry edge from `Completion`; sits before the generic `is <value>` triggers |
| `my <Spell>Cooldown` | value | a spell's own timer, without the quotes (`IsReadout` also rounds it) |

Misty notes: `put … on cooldown` needs a body — run it on the global sheet and warn once, as Flax did. The tick already exists; keep the one-second hitch clamp the other timers use, so a long pause cannot drain every ability at once. The old `when every 1 seconds` polling keeps working (nothing is taken away).

- Files: `Actions.cs` (`PutOnCooldown` + parse), `Conditions.cs` (`CooldownReady` parse + eval), `TriggerTypes.cs` / `Triggers.cs` / `SheetInstance.cs` / `EventRuntime.cs` (the polled edge and the execute case), `EventRuntime.cs` (`ReadMy` for `my "<name>" cooldown` and `my <Spell>Cooldown`), `GameFiles/CooldownTest.events`, harness checks.
- Acceptance (`CooldownTest.events`): a key gated on `my "stim" is ready` does its work, then `put "stim" on cooldown for 10 seconds`; `my "stim" cooldown` counts down and a second press is refused; `when "stim" is ready` prints once at the expiry (not every tick); a destroyed actor comes back ready.

---

**38e — Spells & cast** (Flax Task 9 E3 + Task 37 F7/F8)

**Status: DONE (code) 2026-12-09.** New `Spells.cs` ports `Runtime/Spells.cs`, `Runtime/SpellCasting.cs` and `CastFeedback` (`SpellStats`, `SpellData` over the shared `DataTable`, `CastOutcome` / `CastDecision`, `SpellCasting.Decide`). `EventRuntime.Spells.cs` carries out the verdict: an unknown spell warns once with the known names, a refusal is silent on screen and raises `when cast fails "<spell>"`, a cast plays the spell's sound and either sends the message `"cast <Spell>"` or clones the bullet with its numbers stamped. `SpellData.events` loads at load and on hot reload. **Play not run** and **no `Locked`:** the skill table is 39, so `CastOutcome.Locked` exists but nothing produces it, and no scene has a `SpellTest` actor.

**Port notes**
- The bullets are stamped as the Flax bridge spelled them: `BulletSpeed`, `Life`, `TimeLeft`, `damage`, `blast`, `Element`, `Spell`, `shooter`; the clone's own sheet receives them through `SetCloneVariable`, the same rule `spawn Bullet` uses.
- **Metres:** `SpellData.events` ships `FireballSpeed` 4.2 m/s and `FireballBlast` 1.8 m, not Flax's 420 and 180. A ported sheet's `Speed 400` must become `4`.
- `cast` on a sheet with no actor warns once; a missing bullet template warns once per spell, not per press.
- `my <Spell>Cooldown` is a computed read only when `SpellData.IsKnown` says the spell exists, and a local of that name still wins.
- `when cast fails "<name>"` and `when my cast fails "<name>"` are both read, and an `and` clause gates them like any other trigger.
- Harness: 9 checks (row read-back, ported defaults in metres, a live-global spell, unknown spell spends nothing, a cast spends mana and starts the timer, a second cast is refused, a short purse starts no timer, no pool refused, both parse shapes, both trigger shapes). `SheetSweep`: 80 sheets, 511 action lines, 0 unreadable.

Data (`Runtime/Spells.cs`, `GameFiles/SpellData.events`): a spell is a row of globals `<Spell><Field>` — `Mana` 10, `Cooldown` 1, `Damage` 10, `Blast` 0, `Element` "", `Bullet` "", `Speed` 400, `Life` 3, `Sound` "" (defaults). `SpellData.LoadData(file)` reads the file at load and on hot reload through the shared `DataTable`; `CanonicalFor` accepts a file row (any casing) or a spell that exists only as live `<Spell><Field>` globals; `TryGet` fills the stats; `KnownNames` is the help text. Load it before any `when me appears` runs, and give the port's units in metres (speed 4 m/s, blast 1.8 m) — the Flax numbers are cm.

The rule (`Runtime/SpellCasting.cs`, `SpellCasting.Decide`) — five outcomes in this order, and the order matters:
1. `UnknownSpell` — nothing defines the name.
2. `Locked` — a skill node names this spell and the caster has not learned it (38g/39); a spell no skill names is unlocked, so a project without skills casts exactly as before.
3. `CoolingDown` — `Cooldowns.Ready(caster, spell.Name)` is false. A refusal happens **before** the purse is touched.
4. `NoMana` — the caster has no `my Mana` or less than `Mana`; a short purse starts **no** timer.
5. `Cast` — the mana is already spent (bounded, through the health/pool path) and the timer already started when `Decide` returns, so asking twice in one tick spends once.

The bridge (`Bridge/FlaxActions/FlaxActions.Spells.cs` `CastSpell`) only executes the verdict:
- `UnknownSpell` → one warning that lists `SpellData.KnownNames`.
- Any refusal → **silent on screen**; raise `when cast fails "<spell>"` on the caster's own sheet (`CastFeedback.RaiseFailed`), carrying the spell in `Name`.
- `Cast` → play the spell's `Sound`; then, if `Bullet` is empty, raise the message `"cast <Spell>"` on the target (or the caster for a self spell) so the events decide what happens (heal, buff, teleport); otherwise clone the `Bullet` template at `me` / the target, look at an actor target, and stamp `BulletSpeed`, `Life`, `TimeLeft`, `damage` (lowercase — what `other's damage` reads), `blast`, `Element`, `Spell`, `shooter`, then attach the clone's sheet.

Words: `cast "<spell>"` / `cast "<spell>" at <thing>` (quoted, so `Heal` is never mistaken for a target); `when cast fails "<name>"` (also `when my cast fails …`, with `and <condition>` as an extra condition after the name — the `and` is never part of the name); the readout `my <Spell>Cooldown`.

Misty limits: the template must exist in the scene (same rule as `spawn Bullet`; a missing one warns once), sounds use the named-`AudioSource` bank (Task 17), and the mana pool must clamp through `HealthManager` (13.7f) so a heal or a spend cannot go negative.

- Files: new `Spells.cs` (`SpellStats`, `SpellData`, `CastOutcome`/`CastDecision`, `SpellCasting`, `CastFeedback`) and `EventRuntime.Spells.cs` (the executor and the stamping), `Actions.cs` (`Cast` verb + parse), `TriggerTypes.cs` / `Triggers.cs` / `EventRuntime.cs` (`CastFailed`, the execute case, the `ReadMy` spell cooldown), `EventManager.cs` (load `SpellData.events` at load and on hot reload), `GameFiles/SpellData.events`, `GameFiles/SpellTest.events`, harness checks.
- Acceptance (`SpellTest.events`): `cast "Fireball"` spends mana, plays the sound and spawns the bullet with its numbers stamped; a second press during the cooldown is refused and prints from `when cast fails "Fireball"`; `cast "Heal"` (empty `Bullet`) sends `"cast Heal"`, which the target's `when message "cast Heal" arrives` turns into `add 30 to my health`; `cast "Banana"` warns once and lists the known spells.

---

**38f — Loot tables**: `spawn item from "<table>" at <spot>`, `roll "<rarity>" from "<table>"` (weighted drops).
- Files: `Actions.cs`, `EventRuntime.cs`, new `LootTable.cs`.
- Source: [Runtime/Loot.cs](../New/EventManager/EventManager/Source/Game/Runtime/Loot.cs), [GameFiles/Loot.events](../New/EventManager/EventManager/Source/Game/GameFiles/Loot.events).

---

**38g — Per-player tech** (Flax Task 27 Part B) — **the port has no task for this, and 38b depends on it.**

**Status: DONE (code) 2026-12-09.** `Tech.cs` gains `PlayerVariable`, `MultiplierSuffix`, `WeaponBonusName`, `WeaponMultiplierName`, `PlayerIndexOf`, `Scale`, `TryOverride` and a case-insensitive `FindGlobal`; `Weapons.cs` gains `ApplyTech` (the per-player formula over one weapon) and `Effective` (the held weapon with the actor's player tech). The two call sites that need it use it: `spawn Bullet` (so a bullet carries the shooter's damage) and `reload` (the holder's reload time). `ForActor` and `TryGet` stay base-only. **Play not run:** no scene has two players' guns to compare, so the split is arithmetic-verified only.

**Port notes**
- `PlayerIndexOf` reads the fog grid first (`Runtime.Fog.TryGetActor`), then `my Player` on the actor's own store, then 0 — the minimap's rule.
- Numeric fields take `base × multiplier + bonus`: `Damage`, `FireRate`, `Spread`, `Multiplier`, `Reload`, `AmmoPerShot`, `Ammo`, `Speed`, `Knockback`, `Life`, `Blast`. `Bullet`, `Sound`, `Smoke`, `Bounce`, `Explosive` and `Pierce` take a per-player override or the base, because they cannot be scaled.
- The bonus and multiplier globals are named from the weapon and the field without a space (`Player2 PistolDamage`, `Player2 PistolDamageBonusMultiplier`), matched case-insensitively through `EventVariables.FindGlobalName`.
- `ApplyTech` returns a copy, so a base table read is never changed by one player's upgrades.
- Harness: 9 checks (the two global spellings, no-upgrade base, bonus, multiplier before bonus, the other player untouched, a text override, the base pistol, player 2's numbers only, an unscaled field, and the level half unchanged). `SheetSweep`: 81 sheets, 514 action lines, 0 unreadable.

What is missing (`Runtime/Tech.cs` + `WeaponData.Effective`):
- `WeaponBonusName(player, weapon, field)` = `Player2 PistolDamage`; `WeaponMultiplierName(...)` = `Player2 PistolDamageBonusMultiplier`.
- `Scale(variables, player, name, base)` = `base × multiplier + bonus`, a missing multiplier 1 and a missing bonus 0, so a player with no upgrades reads the base number.
- `TryOverride(...)` for text and flag fields (`Player2 PistolBullet`).
- `PlayerIndexOf(context)` — the acting unit's player: the fog entry first, then `my Player`, then 0 (the same rule the minimap and the banks use), so tech never depends on who reads it.
- `Weapons.ForActor` applies that scope: numeric fields (`Damage`, `FireRate`, `Spread`, `Multiplier`, `Reload`, `AmmoPerShot`, `Ammo`, `Speed`, `Knockback`, `Life`, `Blast`) take the formula, `Bullet` / `Sound` / `Smoke` / `Bounce` / `Explosive` / `Pierce` take a per-player override or the base. `TryGet` stays base-only, so table reads and the unknown-weapon help do not change. `spawn Bullet` then stamps the shooter's own damage and `reload` uses the holder's reload.
- Unit-local stats (speed, armour, range, shields) stay per unit — tech that touches them is a `set` line in the upgrade's own event, not this table.
- Files: `Tech.cs` (the weapon half and `PlayerIndexOf`), `Weapons.cs` (`ApplyTech` / `Effective`), `EventRuntime.cs` (`spawn Bullet` and `reload` use `Effective` / `ApplyTech`), `GameFiles/TechTest.events`, harness checks.
- Acceptance: give player 2 `Player2 PistolDamage 5` and confirm its bullets hit for base + 5 while player 1's hit for the base number.

---

**Shared files:** `Actions.cs`, `EventRuntime.cs`, `Conditions.cs`, `TriggerTypes.cs`/`Triggers.cs`, `Parser/WordRegistry.cs`, `GameFiles/`.

### 39. Skills (Flax Task 54 Parts A–E)

**Status: DONE (code) 2026-12-09.** New `SkillData.cs`, `SkillTree.cs`, `SkillEffects.cs` port the three Flax files, and `EventRuntime.Skills.cs` runs `spend skill point on "<skill>"` (learn, apply, raise `when skill learned`) and `reset skills` (refund, revert, raise `when skills reset`). `my skill points`, `my "<skill>" level`, `my "<skill>" is learned` / `is maxed`, and the cast lock (`CastOutcome.Locked`) all read the tree. `SkillTree.events` loads at load and on hot reload. **Play not run:** no scene has a `SkillTest` actor.

**Port notes**
- `SkillData.FileName` is `SkillTree`, and the table matches a written name against a run-together row (`"Fire Mastery"` finds `FireMastery`), the rule the port's `DataTable.CanonicalRow` already had. Levels are stored as `<Row>Level` (`FireMasteryLevel`), the pool as `SkillPoints`.
- `BuffAmount`: the source read it and never used it. This port uses it as one `adding <BuffAmount> to my <Stat>` modifier on the node's permanent buff, so the field is wired. A level therefore gives `+1` from `Stat` and `BuffAmount` from its passive; `SkillTest.events` shows both.
- **Deviation from the source in `reset skills`:** the source reverted each level in turn (buff first, then the stat add), which subtracted from a stat its own buff had already removed and could leave a negative. This port reverts all the recorded stat adds first, then ends all the recorded buffs, and matches a record's skill name with or without spaces.
- `spend` refuses silently (`UnknownSkill`, `NoPoints`, `AtMaxLevel`, `MissingPrerequisite`, in that order) so a button gates itself with `my skill points` / `my "<skill>" is maxed`.
- Harness: 13 checks (row read-back and defaults, unknown skill, no points, a spend that applies stat + permanent buff, `BuffAmount` on the buff, no double apply, missing prerequisite, the second level, maxed, the spell lock and its release, reset refunds and reverts, a hand-set level, both action shapes, both conditions, both triggers). `SheetSweep`: 83 sheets, 524 action lines, 0 unreadable.

Split into three, in this order. Each one is a port of the linked file — do not invent words the source does not have.

#### 39a — Skill data & levels (Flax `Runtime/SkillData.cs`, `Runtime/SkillTree.cs`)
- Data: `SkillTree.events`, a `DataTable` of `<Skill><Field>` globals. Fields and defaults: `Cost` 1, `MaxLevel` 5, `Prereq` "", `PrereqLevel` 0, `Buff` "", `BuffAmount` 1, `Stat` "", `Spell` "". `CanonicalFor` accepts a file row (any casing) or a skill that exists only as live `<Skill><Field>` globals; `KnownSkills` merges both and sorts.
- Level and pool: the level is a per-actor local `<Skill>Level` (`FireMasteryLevel`), the pool is `my skill points` (`SkillPoints`), both default 0. `my skill points` and `my "<skill>" level` are values the parser builds; `ReadLevel` / `ReadPoints` / `AwardPoints` read and award them.
- `Spend(variables, actor, skill)` returns `SkillSpendResult` in this order: `UnknownSkill`, `NoPoints` (pool below `Cost`), `AtMaxLevel`, `MissingPrerequisite` (the `Prereq` skill below `PrereqLevel`). On `Success` it has already deducted **one** point and raised the level by one.
- `IsMaxed` is true only for a defined skill with a positive `MaxLevel`, so `my "Banana" is maxed` is never true.
- Conditions: `my "<skill>" is learned` (level ≥ 1), `my "<skill>" is maxed`, each with `is not`. They sit before the cooldown and generic `is <value>` shapes so the quoted name is never a variable.
- Files: new `SkillData.cs` / `SkillTree.cs`, `EventManager.cs` (load `SkillTree.events`), `Conditions.cs`, `GameFiles/SkillTree.events`.

#### 39b — Effects, spend & reset (Flax `Runtime/SkillEffects.cs`)
- A learned level does up to three things, all from its row: `Stat` raised by `StatPerLevel` = 1 per level (a plain per-actor add, no clamping); `Buff` applied as a **permanent** buff (38c's `Permanent`: no clock, `when buff "<name>" starts` still fires); `Spell` unlocked by the level itself (nothing is written — `IsSpellUnlocked` reads the level, so a reset locks it again for free).
- Every applied level is recorded per `(actor, skill, level)`; a second `Apply` for the same level is a no-op, never a double stack.
- `spend skill point on "<skill>"` → `SkillTree.Learn`, which spends, applies the effect, then raises `when skill learned "<skill>"` **once per level** on the actor's own sheet; a fresh permanent buff also raises `BuffStarts`. A refusal (no points, at cap, missing prerequisite) is silent — the sheet gates itself with `my skill points` / `my "<skill>" is maxed`.
- `reset skills` → `SkillTree.Reset`: clears each learned level, takes back exactly what the records added (the stat adds subtracted, the permanent buffs ended), and refunds **one point per level actually bought**. A level a sheet wrote by hand or an item added has no record: it is cleared but refunds nothing. Raises `when skills reset` once on the actor's sheet.
- Source quirk to keep or fix deliberately: `SkillStats.BuffAmount` is read but no code uses it — a skill's buff is applied with no modifiers. Either use it (one `adding <BuffAmount> to my <Stat>` modifier per level) or say so in the registry; do not leave the field looking wired.
- Files: new `SkillEffects.cs`, `Actions.cs` (`SpendSkillPoint`, `ResetSkills` + the two parse shapes; `reset skills` must not be read as `reset scene`), `EventRuntime.cs` (execute + the buff/skill pushes), `TriggerTypes.cs` / `Triggers.cs` (`SkillLearned`, `SkillsReset`).
- Acceptance (`GameFiles/SkillTest.events`): `add 5 to my skill points`, `spend skill point on "Fire Mastery"` → `my "Fire Mastery" level` 1, the `Stat` up by 1, `when skill learned "Fire Mastery"` prints; a second level prints again; at `MaxLevel` a spend is refused and `my "Fire Mastery" is maxed` is true; a prerequisite node is refused until its requirement is met; `reset skills` refunds the points with a clean `my skill points`, takes back the stat and ends the passive buff.

#### 39c — Skill x spell (the only cross-part rule)
`SkillTree.IsSpellUnlocked(variables, actor, spell)` is true when no known skill names the spell, and true when at least one node that names it is at level ≥ 1 — so a `Spell` field locks the cast (38e's `Locked` outcome) until the node is learned and locks it again on reset. `SkillTree.events` ships the worked tree (`Fire Mastery` → `Fireball`, `Ice Mastery` → `Ice Armor`, cross-linked `Lightning Mastery` and `Storm Bolt`); `SpellData.events` carries the rows those nodes name (`StormBolt`).
- Files: `SkillTree.cs` (the rule), `SpellCasting.cs` (already calls it), `GameFiles/SkillTree.events`, `GameFiles/SpellData.events`.

### 40. Save / load (Flax Task 30 Parts A–E, Task 36 Part F)

**Status: PORTED IN CODE — 40a–40e are done 2026-12-10. Play was not run: no save has been written or restored in the editor.** Reviewed against the Flax source on 2026-12-10 and split into five parts. The words are already in `Parser/WordRegistry.cs` (save game 261, autosave 262, load game 263, delete save 264, both triggers 265–266, the value 267, `save checkpoint` 290, respawn 291); **only `save checkpoint` and `respawn at` have code (40a) — nothing answers the save/load words yet**. The old brief named seven shapes, missed `autosave` and `delete save`, and did not say that they sit on a save system of about 1,940 lines in seven Flax files, so the task is now five parts. This is also the port's first file I/O: nothing under `My project/Assets` reads or writes a file today. **Play was not run:** no save has been written or restored in the editor.

**What the source has (port in this order)**

| Flax file | Lines | What it owns |
| --- | --- | --- |
| `Runtime/Checkpoints.cs` | 77 | `save checkpoint` → four per-actor variables; `TryRead` is dead code in Flax, kept in the port as the tested read side (see 40a) |
| `Runtime/SaveFile.cs` | 678 | the slot file: JSON shape, normalization, read/write/delete, status, friendly message |
| `Runtime/SaveSnapshot.cs` | 257 | capture + the load order (scene, globals, spawns, actors, items) |
| `Runtime/SaveActors.cs` | 237 | one record per sheet: variables, bag, equipment, state, transform |
| `Runtime/SaveSpawns.cs` | 195 | the prefab/clone roots a run created, recreated before the actors |
| `Runtime/SaveItems.cs` | 231 | a rolled item instance and its roll, reattached after the actors |
| `Runtime/SaveGames.cs` | 265 | the coordinator: slot, delegates, result, `when game saves` / `when game loads` |
| `Runtime/ActionWords.cs` 459–492, 1194–1217; `Runtime/Conditions.cs` 199–205, 1219 | — | the exact word shapes and the condition |
| `Runtime/Triggers.cs` 134–137, 569–572 | — | `GameSaves` / `GameLoads`, broadcast after the work |
| `Bridge/FlaxActions/FlaxActions.Execute.cs` 304–350, 849–885; `FlaxActions.Scenes.cs` 88–230 | — | the bridge half: scene, transform, active, parent, spawn factory |

**Decisions this review takes**
- The engine-free half (file, snapshot, actors, spawns, coordinator) goes in `My project/Assets/EventManager/*.cs` in `namespace Game`, so the harness can run it over a temp folder. The engine half (scene list, transform, prefab factory) goes in `EventRuntime.Save.cs`, where `SceneManager.LoadScene` already lives. `Parser/` stays free of the engine, as always.
- **Format: JSON, written by a small reader/writer of our own inside `Parser/`** — the project has no JSON package and no `System.Text.Json`, and the harness must be able to call it. Numbers are written invariantly (`CultureInfo.InvariantCulture`) so a comma-decimal machine writes the same file any other machine reads. If a package is preferred over about 200 lines of code, say so before 40b starts.
- Folder: `<project root>/Saves/<slot>.json`, beside `Assets` and `ProjectSettings`, never under `Assets` (saves are not assets and Unity would import them). The root is `Path.GetFullPath(Application.dataPath + "/..")`, set once by `EventManager` like the source's `Runtime.SaveProjectFolder`.
- Slots: `default` for `save game` / `load game`, `autosave` for `autosave`, everything else lowercased with unsafe characters replaced. A bogus slot never throws; it comes back as a status plus one sentence.
- Schema version 1. A newer version refuses to load; an older one loads with a warning. A file that is not one of ours is refused, not half-read.

#### 40a — Checkpoint and respawn (Flax `Runtime/Checkpoints.cs`, Task 36 Part F)

**Status: DONE (code/parse) 2026-12-10.** New `Checkpoints.cs` ports the engine-free half, `ActionVerb.SaveCheckpoint` / `Respawn` and their parse shapes are in `Actions.cs`, and `EventRuntime.cs` runs both through one new `Warp` helper that `teleport` now shares. **Play not run:** no scene has a `SaveTest` actor or the two markers, so a checkpoint has not been saved or respawned to in the editor.

**Port notes**
- `Checkpoints.TryRead`: decision taken — **port and test it**. Flax never called it, and nothing in this port's words calls it either; a sheet reads `my CheckpointX` itself. It is the read side the harness checks, not a hidden word.
- `Warp`: one helper for `teleport` and `respawn` (Flax `TeleportSubject`). It resets the agent's path, drops the actor's ongoing pushes (`push … for <s>`), a climb, a wander/face tracker, its scripted fall and `JumpsSpent`, lets go of any grabbed body, puts a dynamic body at rest, then writes the position. The old `teleport` body only moved the actor and forgot the grab; it now gets the whole reset.
- **Parse:** `save checkpoint` is matched before a bare `save` (and `save bindings` keeps its verb); `respawn` needs `at <thing>`, read with `ReadQualifiedThing` like every other target, and is `Unknown` otherwise. Both clear `Leftover` on a clean parse.
- Harness: 12 checks (no checkpoint / all four read back / a partial set is not a checkpoint; yaw of identity, +90°, -90° and 180°; both parse shapes; `respawn` without `at` unknown; `save bindings` and bare `save` unchanged), 29 new lines at the end of `Program.cs`. `SheetSweep`: 84 sheets, 531 action lines, 79 conditions, 0 unreadable.

- `save checkpoint` writes four per-actor variables: `CheckpointX`, `CheckpointY`, `CheckpointZ` and `CheckpointYaw` (degrees, -180 to 180). All four are written in one go, so a half-written checkpoint is never read. The pose comes from the bridge: `me.transform.position` and the yaw of `me.transform.rotation`; the source's `YawOf(x, y, z, w)` quaternion rule is ported so it can be tested without an engine.
- A checkpoint is a plain per-actor variable, so 40b's save carries it for free and a new game simply has none. **A sheet reads it back itself** (`my CheckpointX`, as `Platformer.events` does with `bind CheckpointLabel to my CheckpointX`) — no runtime word reads the four.
- `respawn at <thing>` does **not** use the checkpoint variables in the source: it finds the named live actor and moves `me` to its position with the same warp `teleport` uses — cancels movement, pushes, fall speed, the jump flags and any climb, and stops a dynamic body. Health, state and animation stay the sheet's business. A target that is not there warns once.
- **Source dead code to decide on:** `Checkpoints.TryRead` is never called by anything in the source. Port it as the tested read side (it costs nothing and the harness can use it) or leave it out; do not port it silently as if a word used it.
- `save checkpoint` on the global Game sheet has no body, so it warns once and does nothing, as the source does.
- Acceptance (`GameFiles/SaveTest.events`): `save checkpoint`, then `respawn at Checkpoint2` moves the actor to that actor's position; `my CheckpointX` equals the pose; a second actor with no checkpoint keeps its place; `respawn at Nowhere` warns once.
- Files: new `Checkpoints.cs`; `Actions.cs` (new `SaveCheckpoint` and `Respawn` verbs + parse; the registry rows exist already), `EventRuntime.cs` (the warp, shared with `teleport`).

#### 40b — The slot file (Flax `Runtime/SaveFile.cs`)

**Status: DONE (code) 2026-12-10.** New engine-free `SaveFile.cs` (slot API, sections, read/write/delete, statuses) and `Parser/MiniJson.cs` (the JSON reader/writer). **No words call it yet** — 40e wires `save game` / `load game` / `autosave` / `delete save`; nothing has been saved in Play.

**Port notes**
- JSON is written and read by our own `MiniJson` (no package, no `System.Text.Json`), as decided for 40b. Numbers are invariant; whole numbers are written without a decimal point. The reader is strict JSON (no comments, no trailing commas), and a damaged text returns a sentence, never an exception.
- Keys keep the source names and order: `format`, `version`, `slot`, `savedAt`, `scene`, `globals`, `actors`, `spawned`, `items`, `rng`. The sections are filled by 40c/40d; 40b only fixes their shape.
- `NormalizeSlot` lowercases and turns every run of anything else into one `-` (`"My Slot!"` → `my-slot`, `"../slot1"` → `slot1`). The source kept spaces and used `_`; the port's rule is the one `tasks.md` asked for, and it keeps two spellings of one slot from making two files.
- `Serialize` sorts globals by name (case-insensitive, then exact) so the same globals write the same bytes. `Write` stamps the slot and `savedAt`, writes `<slot>.json.tmp`, then replaces the slot in one move, so a crash cannot leave a half-written file.
- Statuses: `Ok`, `Missing`, `Corrupt`, `NewerVersion`, `OlderVersion`. The source's fifth status is kept: an older schema loads with `HasWarning`. A newer one returns no `Data`, so nothing is half-applied.
- Harness: 23 checks (slot normalization and containment, extension, write/read round trip with every section, each variable kind, sorted globals, identical bytes, missing slot, truncated file, version 99, unknown format, version 0, one file per slot, `.tmp` gone, delete twice).

- `SaveData` sections, exactly as the source names them in JSON: `format` (fixed string, so an unrelated JSON file is never loaded), `version`, `slot`, `savedAt` (ISO-8601 UTC), `scene` (name, additive overlays, `levelName`, `levelNumber`), `globals`, `actors`, `spawned`, `items`, `rng` (`seed`). Missing sections are repaired on read, so a hand-edited or partial file never needs a null check.
- `SaveVariable` keeps the value's kind (`number`, `text`, `boolean`, `none`) so a number stays a number through the round trip. Globals are sorted by name, so two runs that set the same globals write byte-identical files.
- Slot API: `SaveFolder`, `PathFor`, `FileNameFor`, `NormalizeSlot`, `Exists` (the condition uses it), `Delete`, `Write`, `TryRead`. Statuses: `Ok`, `Missing`, `Corrupt`, `NewerVersion` (older is `Ok` plus a warning), each with one sentence a player can act on.
- **Port gap:** the source's `levelName` / `levelNumber` come from `Levels`, and this port has only the `Parser/SystemStubs.cs` constant, so both come out empty until task 45 lands. Keep the fields in the file so that save stays readable.
- We control the JSON writer, so the key layout is ours to keep; keep the source's key names (`format`, `version`, `slot`, `savedAt`, `scene`, `globals`, `actors`, `spawned`, `items`, `rng`) so a Flax save can be read by hand against ours.
- Acceptance (harness): a write then a read returns every global with its kind; a missing slot is `Missing`, not `Failed`; a truncated file is `Corrupt`; a `version` of 99 is `NewerVersion` and leaves the data unread; an unknown `format` is `Corrupt`; slot names normalize (`"My Slot!"` → `my-slot`); two files for one slot never coexist.
- Files: new `SaveFile.cs` + the JSON reader/writer in `Parser/` (`MiniJson.cs` or similar).

#### 40c — The snapshot and the load order (Flax `Runtime/SaveSnapshot.cs`)

**Status: DONE (code) 2026-12-10.** New engine-free `SaveSnapshot.cs` (capture, load order, globals restore), a new `ItemAffixes.Clear()`, and 11 harness checks with a stub scene bridge. **No word calls it yet** — 40e wires the words, the project folder and the Misty scene bridge; nothing has been saved or loaded in Play.

**Port notes**
- Two seams, both engine-free and both filled by the bridge: `ISaveSceneBridge` (`LoadScene` answers false when the level is not in the project; `AddScene` puts an overlay back) and `SaveSnapshotHooks` (capture and restore delegates for the spawned roots, the actors and the item rolls). A hook that is not set leaves its section alone and says one sentence when the save has something to put back — so 40c works before 40d lands, and nothing is dropped without a word.
- Load order, as the source: scene → overlays → globals → affixes cleared → spawns → actors → items. A save whose scene cannot be loaded is refused **before any change** and returns false with one sentence. The harness checks this with a stub that answers false (nothing written, order empty).
- Globals are **replaced, not merged** (`WipeGlobals` then `SetGlobal`). The harness checks that a load writes the saved value over the value the reloaded scene's `when scene starts` code just wrote, and that a global the save lacked is gone.
- `LevelName` / `LevelNumber` are copied into the globals when they are non-empty, so a sheet reads the level it was saved in; nothing writes them until task 45, so today they come out empty. The level clock (`Levels.Resume` in the source) waits for task 45 too.
- `ItemAffixes.Clear()` is new: it forgets every roll and every application without handing stats back, because those actors are gone with the old scene and their restored variables already hold the roll's stats. The source's floating damage numbers do not exist in the port, so that half of the clearing waits for the task that adds them.
- **The Misty rule for the scene (62g, 2026-12-12):** Misty has no active-scene query and no build-settings list, and none is needed. **A Misty scene names itself:** the `EventManager` actor in that scene authors its `SceneName`, which is the field `restart scene` already reloads by. A save takes that name, so it always names the scene the game is really in; a scene loaded by a load takes the name the runtime asked for. A scene that leaves the field empty saves no level name, a load then keeps the scene it is in, and the save words say so once. Overlays are the additive scenes this runtime loaded, which is exactly what a load must put back. `Assets/Scenes/MinimapTest.scene` and `Assets/Scenes/RTS_Camera.scene` author their names this way.
- Harness: 11 checks (scene/overlay/level capture with duplicates dropped, sorted globals, hook-filled sections, the exact load order, saved globals beating scene-start writes, globals replaced, affix registry forgotten, a missing scene changing nothing, a save with no scene loading, one sentence per section this build cannot restore).

- `Capture` fills the scene section from the bridge (which scenes are loaded), every global, every real actor sheet (40d), every prefab/clone root (40d) and every rolled item (40d). The RNG section stays empty until the port has a seeded random (today `Misty.Random` is engine-side).
- `Load` order is the point, from the source: reload the saved scene, add its overlays, **then** write the globals, **then** recreate the spawned roots, **then** apply the actor records, **then** reattach the item rolls. A scene reload runs `when scene starts` code and writes globals, so restored globals must come after it. A save whose scene is not in the build list is refused **before anything changes**, with one sentence.
- Also cleared on load, because they belong to the run that was replaced: the affix registry (per actor with `ItemAffixes.ForgetWearer`, or a new `Clear()`), plus any floating damage number — the port has none yet, so that half waits for the task that adds them.
- **Port gap:** `SceneManager.LoadScene` only finds a scene in the build settings, so the acceptance scene must be added there. The bridge's `AddScene` already exists (`load scene ... additive`).
- Acceptance (harness, with a stub bridge): the order is scene → globals → spawns → actors → items; a save with an unknown scene changes nothing; a load writes the saved globals over the ones the sheet wrote on scene start.
- Files: new `SaveSnapshot.cs`; `EventRuntime.Save.cs` for the scene delegates; `EventManager.cs` for the project folder (the port has no settings asset, so the folder is a runtime property like the source's `Runtime.SaveProjectFolder`).

#### 40d — Actors, spawned roots and rolled items (Flax `SaveActors.cs`, `SaveSpawns.cs`, `SaveItems.cs`)

**Status: DONE (code) 2026-12-10.** New engine-free `SaveActors.cs`, `SaveSpawns.cs` and `SaveItems.cs`, the `SpawnedFrom` map in `EventRuntime.cs`, and 14 harness checks. **No word calls them yet** — 40e implements `ISaveActorWorld` in the Misty bridge and wires the words; nothing has been saved or loaded in Play.

**Port notes**
- The engine half is one seam, `ISaveActorWorld`: `Actors()` (the bridge builds a `SaveActorView` per real sheet), `FindActor`, `Place` (transform, active, spawned-from), `WriteSheet` (player, physics flag, state; drops the pushes and waits, writes current and previous state), `RebuildSheet` (from the saved source), `ReplaceBag`, `ReplaceEquipment`. The runtime's own merge rules stay in `SaveActors`, so the harness runs them with plain objects.
- Spawns restore with delegates (`create`, `finish`, `setParent`, `applyTransform`, `applyActive`, `findActor`, `markSpawnedRoot`), as the source does: prefabs first, then clones, then parents once every root exists, then transforms, because a parent can move a child. A scene-kind record is skipped: the scene section already re-adds that scene.
- **Deviation — equipment:** the port keeps gear in per-actor variables (`EquipSlots`, `<Item>Slot`), so the saved variables carry it and `Equipped` is only used when a bridge fills it. `ReplaceEquipment` is the hook for the `EquipSlots` variable; nothing writes it today.
- **Deviation — the grid:** the port's grid is a view of the bag (`Inventory.FillGrid`), so the record stores the bag counts and the bridge rebuilds the grid from them. A hand-arranged grid comes back in bag order, not slot for slot.
- **Bag instances (62g, 2026-12-12):** `SaveBagEntry.Instances` is no longer empty. `Actors()` fills each entry from the runtime's `bagItems` table (bag name → the carried item actors), and `ReplaceBag` re-finds those actors by name in saved order through `BagAdd`, so a rolled ring in a bag is the same instance after a load and the footprint grid re-derives. An instance actor the scene cannot provide is left out and the bag keeps its count.
- `ItemAffixes` gained `AllRolls`, `WearerOf`, `WornNameOf` and `RestoreApplication` (records the worn application **without** writing the stats again, so a load cannot double an affix; the next unequip subtracts exactly the roll). `SaveItems` is engine-free because `ItemAffixes` keys by object and takes a `nameOf` delegate.
- The table itself is engine-free (`SpawnedRoots.cs`), and a **destroyed root leaves it**: `ForgetSpawned` runs on `destroy`, on an explosion's own removal, on a cancelled construction and on a building refused by the terrain, and `EventRuntime.Remove` drops the root of a despawned sheet. `SpawnedRoots()` also prunes whatever the engine reports as gone, so a missed destroy call cannot resurrect a clone. A bullet that hit a wall is not in the next save.
- New in `EventRuntime.cs`: `MarkSpawnedRoot`, `MarkSpawned`, `ForgetSpawned`, `SpawnedFrom`, `SpawnKindOf`, `SpawnedRoots`. They are filled by the `spawn` word, an explosion's clone, a spell projectile and a placed building. The minimap's clones are a view of the world, not run objects, so they are not marked.
- Harness: 17 checks (records sorted by name, identity/state/place kept, variables sorted, a missing actor reported once, a saved value beating an authored default while an authored-only default stays, a bag replaced and its grid rebuilt, state written to both fields with pushes dropped, a sheet rebuilt from its source, the prefab→clone→parent→transform order, a spawned root captured, an item record with its wearer, a load that records the wearer without adding its stats, a missing rolled item reported once).

- One record per real sheet: `source`, actor name, player index, physics flag, active, transform, `state` (`default` when empty), per-object variables, bag entries (thing, count), equipped names, `spawnedFrom`. No record for the global Game host.
- Restore rules from the source: per-object variables **merge** (a saved value wins, an authored default the save never wrote stays); bag and equipment are **replaced**, because "what the actor carried" is not something to merge. A rebuilt sheet does not re-run `when me appears`; the pending pushes and waits are cleared and the saved state is written to both the current and the previous state, so a load is a moment in the run, not a new actor arriving. A saved actor name this scene cannot provide is collected in `Result.Missing` and reported once.
- **Port adaptation:** our equipment is already per-actor variables (`EquipSlots`, `<Item>Slot`), so it comes back with the variables and needs no separate list. The bag is `EventRuntime.InventoryOf(actor)` (`Inventory.Names()`, `CountOf`, `Grid`); bag counts and the grid go in the record. `ItemAffixes` holds `Item` / `Wearer` / `Name` / `Stats`, so a roll record keeps those four and the item is matched by actor name on restore.
- **New hook the port needs:** the source calls `MarkSpawnedRoot` when a spawn word runs, so capture never guesses whether a name was a prefab, a clone or a scene. Our `spawn` (EventRuntime 3912, 5606) and the spell/minimap clones do not record that; add a `SpawnedFrom(actor)` map there, filled by every `Misty.Object.Instantiate` that a sheet asked for. A clone whose template is gone on load is reported, not fatal.
- Acceptance (harness): a sheet's variables, bag counts, grid cells, state and equipment survive a capture/restore; a saved value beats an authored default while an authored-only default stays; a bag is replaced, not merged; a missing actor is reported once; a prefab root comes back before its actor record.
- Files: new `SaveActors.cs`, `SaveSpawns.cs`, `SaveItems.cs`; `EventRuntime.cs` (`SpawnedFrom`), `EventRuntime.Save.cs`.

#### 40e — The words, the condition and the two triggers (Flax `SaveGames.cs` + bridge glue)

**Status: DONE (code) 2026-12-10.** New `SaveGames.cs` (the engine-free slot coordinator), new `EventRuntime.Save.cs` (the Misty bridge and the four words), `GameFiles/SaveTest.events`, and harness checks. Every save word now has code. **Play not run:** the sheet and the project folder compile, but no save was written or loaded in the editor.

**Port notes**
- Words: `save game`, `save game to "<slot>"`, `autosave`, `load game`, `load game from "<slot>"`, `delete save "<slot>"`, the condition `save slot exists "<slot>"`, and the triggers `when game saves` / `when game loads`. A wrong shape is `Unknown` with its `Leftover` set, so a typo is not a silent no-op. `save checkpoint`, `save bindings`, `load bindings` and `load scene` keep their own verbs.
- `SaveGames` owns the slot, the status and the one sentence a failure shows; the runtime raises the two announcements **after** the work is done and carries the normalized slot in `PushSignal.Name`. A failed save or a refused load raises nothing.
- The project folder is `EventManager`'s: three levels above the GameFiles folder, so saves land in `<project root>/Saves`. No folder means every word answers `Failed` with one sentence.
- **Deviation — globals:** the port keeps a copy of the globals per sheet, so a save merges them from every live sheet and a load hands the restored set to every sheet. `SaveSnapshot.ShareGlobals` **wipes each target store first**, so a global the save never had is gone from every sheet — not only from the store the load read through. The source has one store; a name two sheets disagree on takes the later sheet's value.
- **Port gaps, all recorded as warnings at run time:** Misty's `SceneManager` has no active-scene query and no build-settings list, so the scene section is `EventManager.SceneName` with no overlays, and a missing scene is only met when the loader fails — the refusal-before-any-change path is checked in the harness with a bridge that answers false. `RebuildSheet` cannot build a program, because the programs live on `EventManager`, so a saved actor whose sheet is missing keeps its variables, bag and place with one warning. A spawned prefab comes from a scene template (the port has no prefab assets). A transform's scale is not written. `SheetInstance` has no previous-state field, so the saved state goes to `CurrentState` only, with the reload's pushes and waits cleared.
- Harness: 14 checks (six word shapes and three wrong ones, `save checkpoint` / `load bindings` unchanged, the condition, both triggers, a load replacing a stale global on every sheet's store, then the coordinator over a temp folder: save under a normalized name, the condition seeing it, load restoring a global and an actor, a missing slot, a damaged slot, delete then delete again, a refused load, and every word failing without a folder).

- Shapes, exactly as the source parses them: `save checkpoint`; `respawn at <thing>`; `save game` or `save game to "<slot>"`; `autosave` (alone, always the `autosave` slot); `load game` or `load game from "<slot>"`; `delete save "<slot>"`; the condition `save slot exists "<slot>"` (read in `if` / `unless`, as the source parses it); the triggers `when game saves` and `when game loads`.
- Parse care, because these words are already claimed: `save` also serves `save stats` and `save bindings` (statement lines, handled before the action), `delete` already reads `delete <thing>`, and `load` is used by other verbs. Each shape is matched before the generic one, with a friendly "looks like this" error for the wrong shape, as the harness checks for 38/39 already do.
- Both triggers fire **after** the work is done and carry the normalized slot name in `PushSignal.Name`; the sheet cannot filter on it (the source does not either), so a `when game saves` block reads `my SavedSlot` if it needs the name. A save that failed raises nothing. `load game` raises nothing unless every step finished.
- Every failure is a sentence, never an exception: no project folder, no disk permission, a damaged file, a newer file, a scene that is gone. The source's wording is the model.
- Bridge glue in `EventRuntime.Save.cs`: capture the loaded scene and its additive overlays, read/apply `position` + `rotation`, read/apply `activeSelf`, set the parent, find a live actor by name (`World.FindActor`), rebuild a sheet from a saved source, and recreate a prefab clone (`Object.Instantiate`).
- Acceptance (`GameFiles/SaveTest.events`): give a hero a stat and a state, `save game to "slot1"`, change both, `load game from "slot1"` → both come back and `when game loads` prints; `unless save slot exists "slot1"` is false after the save; `autosave` writes the fixed slot and `delete save "autosave"` makes the condition false again; `save slot exists "nope"` is false and does not warn; a save made with a scene that is gone warns and leaves the run alone.
- Files: `Actions.cs` (five verbs + parse), `Conditions.cs` + `ConditionKind.SaveSlotExists`, `TriggerTypes.cs` / `Triggers.cs` (`GameSaves`, `GameLoads`), `EventRuntime.Save.cs` (execute + glue), `GameFiles/SaveTest.events`, `EventHarness/Program.cs`.

**Not in scope here:** `save stats` / `load stats` (the global checkpoint, already in `EventVariables`), quick-save keys (task 46 input extras), and a save browser UI (task 32 UI extras).

### 41. Objectives

**Status: DONE (code) 2026-12-10.** Scope taken from the Flax source (`Runtime/Quests.cs`, 246 lines, and the glue at `Runtime/EventRuntime.cs:3635-3700`). New engine-free `Quests.cs`, new `EventRuntime.Objectives.cs` (the Misty glue), the three trigger kinds and their parse, `GameFiles/ObjectivesTest.events`, and 9 harness checks. **Play not run:** no scene has an `ObjectiveList` tracker, so no objective was staged, completed or seen in the editor.

Four words and three triggers:
- `set objective "<id>" to "<text>"` — stages an objective and its tracker line. **The old entry for this task left this word out; it is required**, because `complete objective` only accepts an id that was staged first.
- `complete objective "<id>"` / `fail objective "<id>"` — the two terminal transitions.
- `when objective "<id>" is completed` / `is failed`, `when all objectives are completed`.

**Rules kept from the source** (write the code to these):
- No manager object and no per-objective C#. Each objective owns two globals, `Objective_<id>_Text` and `Objective_<id>_State` (0 pending, 1 complete, 2 failed), both written lazily. `save game` then keeps the mission with no save section of its own, and a HUD reads `Objective_ReachLab_State is 1`.
- The id is canonical: lower-case letters and digits only, everything else dropped, so `reach lab`, `reach_lab` and `ReachLab` are one objective (`Objective_reachlab_State`).
- Complete and fail are terminal and happen once. A repeat is a quiet no-op, so a door re-entered every tick cannot fire the edge twice. Re-staging an objective keeps its state, so `when scene starts` can set the mission up after a load without resetting what the run already did.
- An id nobody staged warns once, names the staged ids and changes nothing.
- A completion raises the completed edge on every sheet, with the canonical id in `PushSignal.Name`, then `when all objectives are completed` when at least one objective is staged, all are complete and none failed. A failure raises only its own edge, so a "mission complete" banner never hangs off a failure.
- **`when my objective "<id>" is completed` / `is failed` is kept.** The source parses it as the same edge (`EventParser.cs:90-92`), so a Flax sheet with the `my` spelling moves over unchanged. It needs no new trigger kind: one extra shape check maps to the same descriptor.
- **The `ObjectiveList` tracker is kept.** After every set, complete and fail the port repaints the runtime list `ObjectiveList` from the pending objectives' text in id order, through the list paint already in place (`EventRuntime.cs:5526` `FillList`, `ListOf` and `PaintList`; rows are found as `ObjectiveListRow<n>`, `EventRuntime.cs:5666`, and the cap is `MaxCells` = 64). A completed or failed objective leaves the tracker on its own, so no sheet writes rows by hand. A game that never stages an objective never touches the list, so other scenes do not warn about missing row actors.
- The engine-free half lives in `namespace Game` under `Assets/EventManager/`, like `SaveFile.cs` and `SaveGames.cs`: id canonicalisation, the two variables, set / complete / fail, the staged ids, the pending texts and the all-completed gate. The harness runs it with plain `EventVariables`.

**Files:**
- New `My project/Assets/EventManager/Quests.cs` — engine-free (the rules above, no engine types).
- `EventRuntime.Objectives.cs` (new partial class file, the same split as `EventRuntime.Save.cs`) — `ExecuteSetObjective`, `ExecuteObjective`, `RefreshObjectives`, the once-only id warning and the push signals; the dispatch is in `EventRuntime.cs` next to `SetTooltipNode` (`:3322`).
- `TriggerTypes.cs` — `ObjectiveCompleted`, `ObjectiveFailed`, `AllObjectivesCompleted` appended at the end of `TriggerKind`, after `GameLoads`, with the "so no saved enum value moves" note.
- `Triggers.cs` — parse `when objective "<id>" is completed` / `is failed` and `when all objectives are completed`, plus the `my` spelling, before the generic `is` conditions; the name check uses `Quests.SameId(signal.Name, descriptor.RequireName)`, as the source does at `EventRuntime.cs:2745`.
- `Parser/WordRegistry.cs` — rows for the three actions and the three triggers, with the source's `AltShape` text.
- `GameFiles/ObjectivesTest.events` — a stage, a complete, a fail, the three trigger blocks and an unknown id. No comment header (the lexer rejects `//`).
- `Tools/EventHarness/Program.cs` — the checks.

**Acceptance:** `set objective "reach_lab" to "Reach the lab"` writes both globals and one tracker row; `complete objective "reach-lab"` (another spelling) completes it, empties the tracker and fires the completed edge once; a second complete does nothing; `fail objective` on a completed objective changes nothing; a fail raises the failed edge and keeps all-completed from ever firing; all-completed fires only when the last pending one completes; an unstaged id warns once; `Objective_..._State` survives a save and load through 40b's globals at no extra cost.

**Port notes**
- **Deviation — where the state lives:** the source has one global store, so an objective staged by any sheet is visible to all. The port keeps a copy of the globals per sheet (the 40e deviation), so `set objective` writes **the acting sheet's** globals. Consequences: the tracker paints from that store, and `Objective_<id>_State is 1` reads true only on the sheet that staged it — until a save merges the globals of every sheet and a load hands the restored set to every sheet, after which all of them see it.
- The edge is the source's: only a real transition raises it, so a door re-entered every tick cannot fire it twice. Fail raises `ObjectiveFailed` only, never the completed edge. All-completed needs one staged objective, all complete and none failed.
- Unknown id: one warning per id, naming the staged objectives. A `set objective` with no usable character in the id warns once too.
- `Triggers.cs` reads both spellings (`objective` and `my objective`) before the generic `is` shapes, so `objective` is never watched as a variable. `EventRuntime.Matches` filters the push by `Quests.SameId`, so a sheet may write the id however it likes.
- `Parser/WordRegistry.cs` already had all six rows (two triggers, `set objective`, `complete objective`, `fail objective`, all-completed), so it needed no edit.
- Tracker: `RefreshObjectives` refills the runtime list `ObjectiveList` with the pending texts and repaints it through `PaintList`, so the rows are `ObjectiveListRow<n>`, blank when the list is shorter. A scene with no tracker actors paints nothing and warns nothing.
- Harness: 9 checks (the id's canonical form, an unstaged id completing and failing nothing, `set` writing both globals, the tracker order, a single transition, re-staging keeping the state, a failure blocking all-completed, the all-completed gate, and the three trigger shapes including the `my` spelling).
- `SheetSweep`: 85 sheets, 540 action lines, 81 conditions, 0 unreadable, exit 0 (`ObjectivesTest.events` is the new sheet).
- **Not run in Play:** no tracker actors and no key was pressed in the editor.

**Not in scope here:** a mission state variable (`MissionState` is content, set with `set MissionState to "failed"` as the source's sheets do), a HUD bind for the tracker (task 32 UI extras), and per-objective rewards (use `when objective "<id>" is completed` with a reward block).

### 42. Dialogue
`talk to "<name>"`, `show choice "<text>"`, `clear dialogue`, `when dialogue ends` (the parser already has `DialogueFileParser`).
- Files: `Actions.cs`, `EventRuntime.cs`, `TriggerTypes.cs` (DialogueEnds).

### 43. Hearing

**Status: DONE** — `when me hears "<sound>" by <dist>` and `me hears "<sound>" by <dist>` work. `play sound "<clip>" [at "<thing>"]` records the sound (name + emitter position) on a static sound bus; `Hears` is the polled state (a matching sound within range in the last ~1s) and `MeHears` is the edge (each sound fires once per sheet). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `TriggerTypes.cs` — `TriggerKind.MeHears`
- [x] `Triggers.cs` — parse `me hears "<sound>" by <dist>`
- [x] `Conditions.cs` — `ConditionKind.Hears` (parse + eval via `EventRuntime.Heard`)
- [x] `EventRuntime.cs` — sound bus (`RecordSound`/`Heard`/`HeardNew`); `PlaySound` records the clip name + target position
- [x] `HearingTest.events` — self-hear test (`play sound "selfbell"` + `when me hears "selfbell" by 1`)

**Notes**
- The sound name is the clip name in `play sound "<clip>"`; the emitter is the target object (`at "<thing>"`, else the clip-named object, else `me`). Use `at "<thing>"` to place the sound in the world so distance matters.
- A sound is "heard" for ~1s after it plays (no clip-length query); `MeHears` fires once per sound per sheet (edge), `Hears` is the live state.
- Files: `TriggerTypes.cs`, `Triggers.cs`, `Conditions.cs`, `EventRuntime.cs`, `GameFiles/HearingTest.events`.

### 44. Local multiplayer

**Status: DONE** — a player registry (`player <n> joins` / `dies` / `kills player <m>`) drives the edges: `when player <n> joins` / `dies` / `kills player <m>` / `score changes`, `when all players dead`, the `player <n> is near me by <dist>` condition, and `send message "..." to player <n>` / `all` / `nearest`. Verified by compiling every source — 0 errors.
- [x] `TriggerTypes.cs` — `PlayerJoins`/`PlayerDies`/`PlayerKills`/`PlayerScoreChanges`/`AllPlayersDead` + `PlayerId`/`OtherPlayerId`
- [x] `Triggers.cs` — parse the five player triggers
- [x] `Conditions.cs` — `ConditionKind.PlayerNear` (+ `PlayerId`)
- [x] `Actions.cs` — `PlayerJoins`/`PlayerDies`/`PlayerKills` verbs + parse; `send … to player <n>/all/nearest`
- [x] `EventRuntime.cs` — player registry + version edges; `PlayerNear`; `ResolveMessageTarget`
- [x] `Parser/WordRegistry.cs` — `player` action row
- [x] `MultiplayerTest.events`

**Notes**
- Players are numbered; `player <n> joins` registers one, `dies`/`kills` mark dead and bump per-player versions (join/death/kill/score). `when all players dead` is an edge on a global version bumped when every joined player is dead.
- `send message "…" to player <n>` resolves to that player's actor name (so only its sheet receives); `all` = everyone, `nearest` = nearest other player's actor.
- Per-player input bindings are covered by **Task 55** (the player model here is the event/stat layer).
- Files: `TriggerTypes.cs`, `Triggers.cs`, `Conditions.cs`, `Actions.cs`, `EventRuntime.cs`, `Parser/WordRegistry.cs`, `GameFiles/MultiplayerTest.events`.

### 45. Level progression

**Status: DONE** — `when level complete` (edge; `next level` bumps a version), `when all enemies dead` (edge when no other sheet with the same `my Type` is alive), and `enemy type "<name>"` (sets `my Type`, the stat `all enemies dead` reads). Verified by compiling every source — 0 errors.
- [x] `TriggerTypes.cs` — `LevelComplete`, `AllEnemiesDead`
- [x] `Triggers.cs` — parse `level complete`/`level completes`, `all enemies dead`
- [x] `EventParser.cs` — register the `when level complete` shape
- [x] `EventRuntime.cs` — eval (`LevelComplete` version edge, `AllEnemiesDead` type count); `NextLevel` bumps the version; `EnemyType` writes `my Type`
- [x] `Actions.cs` — `EnemyType`/`NextLevel` verbs + parse (`enemy type`, `next level`)
- [x] `LevelProgressTest.events`

**Notes**
- `enemy type "<name>"` (or `enemy type my name`) sets `my Type`; `when all enemies dead` counts *other* live sheets with the same `my Type` and fires on the transition to zero (re-arms if a new one appears). A sheet with no `my Type` never fires it.
- `next level` bumps a global version so every sheet's `when level complete` fires; it does not load a scene (no level-order list yet).
- Files: `TriggerTypes.cs`, `Triggers.cs`, `Parser/EventParser.cs`, `EventRuntime.cs`, `Actions.cs`, `GameFiles/LevelProgressTest.events`.

### 46. Input extras

**Status: DONE** — `when <thing> is right-clicked` (RMB raycast pick), `when <thing> is double-clicked` (two LMB picks within 0.3s), and key rebinding (`rebind <player> <action>` → `capturing a key` true → `bind <player> <action> to <key>` completes → `when binding changes` edge; `save bindings` / `load bindings` persist via `PlayerPrefs`). `when wheel scrolls up/down` was already done. Verified by compiling every source — 0 errors.
- [x] `TriggerTypes.cs` — `RightClicked`, `DoubleClicked`, `BindingsChanged`
- [x] `Triggers.cs` — parse right-clicked / double-clicked / `binding changes`
- [x] `EventRuntime.cs` — eval (RMB pick, double-click window via `WatchState`, `BindingsChanged` edge on `BindingsVersion`); rebinding state + `Rebind`/`Bind`/`SaveBindings`/`LoadBindings`
- [x] `Actions.cs` — `Rebind`/`Bind`/`SaveBindings`/`LoadBindings` verbs + parse
- [x] `Conditions.cs` — `ConditionKind.Capturing` (`capturing a key`)
- [x] `WordRegistry.cs` — `bind` action row
- [x] `InputExtrasTest.events` — RMB / double / F=rebind, G=bind

**Notes**
- Right/double-click use the same `PickActor()` raycast as `Clicked` (LMB = Mouse0, RMB = Mouse1).
- Rebinding is host-completed: `rebind` starts a capture, the host reads the next key and calls `bind <player> <action> to <key>` (the EventManager can't read which key was pressed). `capturing a key` is the prompt state; `when binding changes` fires on each `bind`.
- Files: `TriggerTypes.cs`, `Triggers.cs`, `EventRuntime.cs`, `Actions.cs`, `Conditions.cs`, `Parser/WordRegistry.cs`, `GameFiles/InputExtrasTest.events`.

**Added: `if <key> is pressed` condition** (`ConditionKind.KeyPressed`) — a press-edge key check usable inside any `if`/`unless`, so a key can be AND-ed with other conditions (BGE-style sensor AND). Pairs with the existing `if <key> is held` (KeyHeld). Files: `Conditions.cs` (enum/parse/eval via `KeyNames.TryNormalize` + `Input.GetKeyDown`), `Parser/WordRegistry.cs` (`<key> is pressed` condition row).
- **Caveat:** the edge is true only on the press frame, so it is reliable when the enclosing trigger also fires that frame (e.g. `when E is pressed`); with a slow polling trigger (`when every …`) a quick tap can be missed — use `is held` for polling.

### 47. Self-test (in-game)
The in-game self-test: `expect <condition>` / `pass` / `test "<label>"` / `self test timeout <n> seconds` words, the `SelfTest` static tracker (cases, pass/fail/skip, timeout, captured warnings), and `when self test ends` (raised once when every case has settled). The shipped `SelfTest.events` + `SelfTest.scene` are the acceptance sheet.
- **Parser gap:** the Misty `Parser/` copy is **missing `ExpectNode`** and the `expect` parse (Flax `Ast.cs:474`, `EventParser.cs:626`). `PassNode`/`TestNode`/`TimeoutNode` already exist — add `ExpectNode` + the `expect` branch.
- Files: `Parser/Ast.cs` (ExpectNode), `Parser/EventParser.cs` (expect parse), `EventRuntime.cs` (Expect/Pass/Test/Timeout handling + SelfTest tracker + counter→global sync), `TriggerTypes.cs`/`Triggers.cs` (SelfTestEnds), new `SelfTest.cs`.
- Acceptance: `SelfTest.events` — cases pass/fail/skip; `when self test ends` prints; `TestPassed`/`TestFailed` globals sync.

**Note on `New/EventManager/EventManager/Tests/`** — `Program.cs` + `Domains/*.cs` + `Harness/` + `Fakes/` is the **developer headless test suite** (`Check()` assertions against a `FakeWorld`/`FakeActor`), not a runtime feature. It's a dev tool; porting it is blocked until the runtime is engine-free — see **Task 56**. The in-game self-test (Task 47 above) is the runtime feature it validates, and needs no refactor.

### 48. Point-and-click adventure (MVP)

A data-driven adventure: click to walk, click hotspots to interact, talk/choose, inventory, and simple dialogue. Builds on `goto`/`when <thing> is clicked` (done) and the typewriter (done).

**48a — Walk & hotspots**: `when <hotspot> is clicked` → walk to it, then run a body (use `goto <hotspot>` + `when me is near <hotspot> by <n>` to gate the interaction); `look at <thing>` / `look at there` for examine; cursor/hotspot feedback (`my cursor`, `set cursor`).

**Status: DONE** — `look at there` now resolves the mouse ground point (`World.GroundPoint()`) instead of an actor; the five cursor words (`set/push/pop/hide/show cursor`, plus `lock/unlock/toggle cursor lock`) execute via `CursorNode` → `ApplyCursor`, maintaining a game-wide cursor stack + sheet request + hidden flag and syncing the `cursor` global on every sheet so `my cursor` reads it and `when my cursor changes` watches it. A new `when ground is clicked` trigger fires on LMB whenever the mouse ray hits any collider — the point-and-click walk-to-ground edge, paired with `goto there` (no tag or actor name needed). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `EventRuntime.cs` — `LookAt`/`Face` handle `there` → `World.GroundPoint()`; `RunStatement` routes `CursorNode` → `ApplyCursor`; `cursorStack`/`sheetCursor`/`cursorHidden` fields; `SyncCursorGlobal` writes `Game.EventRuntime.CursorGlobal` on all sheets; `GroundClicked` polled (LMB + `PickActor() != null`)
- [x] `TriggerTypes.cs` / `Triggers.cs` — `TriggerKind.GroundClicked`; classify `when ground is clicked`
- [x] `WordRegistry.cs` / `EventParser.cs` — register `when ground is clicked` shape
- [x] `WalkTest.events` acceptance sheet; `ManagerProbe` logs `my steps` + `my cursor` + position

- Files: `Actions.cs`/`EventRuntime.cs` (mostly done), `Conditions.cs`.

**48b — Inventory (bag)**: `add <thing> to my inventory`, `remove <thing> from my inventory`, `my bag has <thing>`, `my bag count of <thing>`, `my bag items`, `my bag` (value); `when my bag changes`; `fill list <thing> from my bag`; `set row <n> of list <thing> to <value>`; grid slots (`set slot <n> of grid <thing> to/empty`, `when slot <n> of grid <thing> is clicked`).

**Status: DONE** — new `Inventory.cs` (per-actor bag: case-insensitive name→count stacks + a 2-D grid view rebuilt from the bag). `add <thing> to my bag` / `add <thing> to my inventory [at x,y]` / `remove <thing> from my bag` / `remove <thing> from my inventory slot <n>` / `equip` / `drop` execute; `my bag has <thing>` condition; `my bag count of <thing>` reads the live count via `EventContext.ReadMy`; `my bag` value via `BagText()`; `when my bag changes` trigger; `fill list/grid <thing> from my bag`, `set/add/clear list`, `set/clear grid slot`, `hold/move held item`; `when slot <n> of grid <thing> is clicked`. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Inventory.cs` — bag + grid + list backing store
- [x] `EventRuntime.cs` — `InventoryOf` store, bag/grid/list action execution, `NotifyBagChanged`, `ReadMy` bag-count prefix, `BagChanges`/`GridSlotClicked` polls; `GridSlotClicked` wired via UI `Button.onClick.AddListener` (engine handles the UI raycast — slots stay 2D Canvas Buttons, no 3D colliders); `PaintList`/`PaintGrid` use `GetComponentInChildren<Text>` so a Button's child Text label is painted
- [x] `Conditions.cs` — `BagHas` kind + parse `my bag has <thing>` + evaluate
- [x] `TriggerTypes.cs` / `Triggers.cs` — `BagChanges`, `GridSlotClicked` (+ `Slot`/`Grid` fields); classify `when my bag changes`, `when slot <n> of grid <thing> is clicked`
- [x] `EventParser.cs` — register `when my bag changes`, `when slot <n> of grid <thing> is clicked` shapes
- [x] `BagTest.events` + `ManagerProbe` logs `my bag` + `my hasSword`
- **Follow-up (Task 32.0):** this pass left UI debt that Task 32 must clear. `Inventory.CountOf` always reads 0 (the `||` bug at `Inventory.cs:45`); `GridSlotClicked` never writes `my ClickedSlot` and accepts a click on an empty slot; the painted actors are named `<Grid>1` / `<List>1` rather than Flax's `<Grid>Slot1` / `<List>Row1`; and `clear list` leaves stale labels. Task 32.0 and 32c-3 fix these and generalize the one-off `GridSlotClicked` to Flax's `ClickedCell` model.

- Files: new `Inventory.cs`, `Actions.cs`, `Conditions.cs`, `TriggerTypes.cs`/`Triggers.cs`.

**48c — Dialogue & choices**: `talk to "<name>"` (open a `Dialogue_<name>.events`), `show choice "<text>"` (numbered scene buttons `Choice1`/`ChoiceA`), `when choice picked` + `my picked choice`, `clear dialogue`, `when dialogue ends`; `type text "<text>" into <thing> speed <n>` (done) for the line reveal.

**Status: DONE** — new `Dialogue.cs` (`ChoiceManager`: per-actor numbered choice sets, finds the next authored `Choice1`/`ChoiceA` button by name). `talk to <npc>` records `my talkingTo`; `show choice "text"` adds a numbered choice, paints `Choice<n>`'s label (`n. text`) and wires its `Button.onClick`; a click runs `PickChoice` → records `my picked choice`, hides the set's buttons, raises the `choice picked` message; `when choice picked` (sugar for the `choice picked` message) and `when dialogue ends` (raised by `clear dialogue`) both fire; `set speaker`/`play voice`/`add to backlog`/`set portrait of` execute (voice is a no-op — no runtime clip loading). Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Dialogue.cs` — `ChoiceManager` + `ChoiceSet`/`ChoiceOption`
- [x] `EventRuntime.cs` — `choices` store, `ShowChoice`/`PickChoice`/`ClearDialogue`/`SetTextOfActor`, talk/speaker/voice/backlog/portrait actions, `DialogueEnds` match
- [x] `TriggerTypes.cs` / `Triggers.cs` — `DialogueEnds`; classify `when choice picked`, `when dialogue ends`
- [x] `EventParser.cs` — register `when choice picked`, `when dialogue ends` shapes
- [x] `DialogueTest.events` + `ManagerProbe` logs `my picked choice` + `my talkingTo`
- Files: new `Dialogue.cs`, `Actions.cs`, `EventRuntime.cs`, `TriggerTypes.cs`/`Triggers.cs`; the parser already has `DialogueFileParser`.

**48c-v2 — Dialogue tree runner (`.dialog` external files)**: full port of Flax Task 50. `talk to "<name>"` now loads `<name>.dialog` from GameFiles, compiles it to a node tree, and runs it: `== node ==`, `@speaker`/`@portrait`/`@voice`/`@flag`/`@if`/`@label`/`@speed`, spoken lines (typed via the typewriter, advance on finish/skip), `> choice -> target` (numbered buttons, branch on pick), `-> target` / `-> end`. `when dialogue ends` fires once on close; `clear dialogue` cuts voice + hides choices. Voice is one channel (`@voice`), cut on skip/clear/close (no runtime clip loading — `OnPlayVoice`/`OnStopVoice` hooks).

**Status: DONE** — verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Parser/DialogueProgram.cs` — `DialogueTag`/`DialogueTags`/`DialogueLine`/`DialogueChoice`/`DialogueNodeDef`/`DialogueProgram` (pure data)
- [x] `Parser/DialogueFileParser.cs` — `.dialog` grammar → compiled `StatementNode` lists (uses `EventLexer`/`Conditions.Parse`)
- [x] `Parser/DialogueFiles.cs` — recursive `.dialog` file loader (`DialogueFileResult`)
- [x] `DialogueLibrary.cs` — conversation index by name (near-miss + broken-file-keeps-old-tree)
- [x] `VoiceChannel.cs` — one voice-over channel
- [x] `DialogueRunner.cs` — `DialogueConversation` + `DialogueRunner` (node cursor, typewriter sync, choice branch, `-> end`, jump guard)
- [x] `DialogueTalk.cs` — `partial EventRuntime`: `TalkTo`/`EnsureDialogue`/`RunStatements`/`PlayVoice`/`CutVoice`/`IsTypingFor`/`RaisePush`/`OnRuntimeWarning`/`LoadDialogues`; `Runner.Tick` in main loop; `talk to` wired; `EventManager` loads dialogues on startup
- [x] `Innkeeper.dialog` + `Innkeeper.events` copied; `ManagerProbe` logs `my MetInnkeeper` + `my RentedRoom`
- **Note (originally a build limitation; resolved 2026-12-08):** an earlier build did not invoke C# `AddListener` callbacks from `Button.onClick`; re-testing on 2026-12-08 showed it working (`button_test.scene` logged `onClick listener added`, `LMB down (input works)`, `BUTTON CLICKED`). Choice picking still runs through the **keyboard fallback** — press `1`..`9` while choices are showing (`PollChoiceKeys` → `PickChoice`); the labels still show `n. text`. Mouse picking can be restored now that `onClick` fires.

**48d — Use / combine**: `use <thing> [with <other>]`, `use <item> on <hotspot>`, combine two inventory items → a result (data-driven recipe table); gated on `my bag has`.

**Status: DONE** — new `Recipes.cs` (data-driven recipe table: `First + Second -> Output`, built-in examples, `Add` for a future `RecipeData.events` loader). `combine X with Y [into Z]` (`CombineNode`) and `use X with Y` (new `ActionVerb.Use`) look up the table, check `my bag` counts, consume the ingredients and add the output; `use X on <hotspot>` (X in bag, Y an actor) raises a `used X on` message the hotspot's sheet can listen to. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Recipes.cs` — recipe table + `TryFind`/`Add`/`KnownNames`
- [x] `Actions.cs` — `ActionVerb.Use` + parse `use X [with|on Y]`
- [x] `EventRuntime.cs` — `CombineNode` → `DoCombine`; `ActionVerb.Use` → `DoUse`; bag consume/produce + `NotifyBagChanged`
- [x] `UseTest.events` + `ManagerProbe` logs `my bag`
- Files: `Actions.cs`, `EventRuntime.cs`, new `Recipes.cs`; the parser already has `CombineNode`.

**48e — Cursor & feedback**: `set cursor "<name>"` / `push cursor` / `pop cursor` / `hide cursor` / `show cursor`; `set my Cursor fps/hotspot/fallback/image`; hover feedback (`Hand`/`Attack`/`Cross`); `my cursor` value.

**Status: DONE** — the five cursor words (`set/push/pop/hide/show`, plus `lock/unlock/toggle cursor lock`) execute via `CursorNode` → `ApplyCursor` (game-wide stack + sheet request + hidden flag, synced to the `cursor` global on every sheet so `my cursor` reads it and `when my cursor changes` watches it). `set my Cursor fps/hotspot/fallback/image` parse to per-actor variables (`CursorVariables.*`) and store normally (no sprite loading in MVP). Hover feedback is data-driven: `when <thing> is hovered` → `set cursor "hand"`. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `CursorTest.events` acceptance sheet (hover hand, C/A cross/attack, P/O push/pop, H/S hide/show, `set my Cursor fps/hotspot/fallback`)
- [x] `ManagerProbe` logs `my cursor` + `my Cursor fps`
- [x] `EventRuntime.cs` — `ApplyCursor`/`SyncCursorGlobal` (from 48a), `my cursor` global read
- Files: `Actions.cs`, `EventRuntime.cs`, `Conditions.cs`, `CursorTest.events`; cursor art is scene content (`Cursor_<Name>` actors with `Image`).

**48f — Adventure acceptance sheet**: `AdventureTest.events` + a small scene (Player, 2–3 hotspots, a `BagList`/`BagGrid`, a `DialogLabel`, `Choice1`/`Choice2`) exercising walk→look→take→talk→choose→use. **Prereq:** Task 59 (item data + inspect) and the 32 UI gates (32.0 AddListener, 32c-2, 32c-3, 32a-1).

**Notes**
- Reuses `goto` (navmesh or straight-line), `when <thing> is clicked` (raycast), `type text` (reveal), `show choice` (buttons), and the message bus.
- Inventory is a per-actor bag (list of item names + counts) + an optional 2-D grid; the bag is the source of truth, the grid is a view.
- Dialogue files are data (`Dialogue_<name>.events`), parsed by the existing `DialogueFileParser`.

### 49. Nested `if`/`otherwise` blocks (indentation)

**Status: DONE** — nested blocks now work via 2-spaces-per-level indentation (4 spaces = level 2, 6 = level 3; tabs are still rejected by the lexer). A body `if`/`unless`/`otherwise` can carry an indented block, conditions nest, and each level's `otherwise` pairs with its own `if`. Verified by compiling every source with `MistyEngine.cs` — 0 errors.
- [x] `Parser/Ast.cs` — `BodyLineNode.Body` (nested block)
- [x] `Parser/EventParser.cs` — `ParseBody` recurses on `Indent`, attaches the block to the preceding `if`/`unless`/`otherwise` (replaces the old `TooDeep` rejection); `ValidateOtherwise` works per level
- [x] `EventRuntime.cs` — `RunBody` is recursive (body list + `bool` stop) with a per-level `conditionGate`; `RunStatement` threads the body; `PendingRun.Body` so nested `wait`s resume into the right block
- [x] `DialogueTalk.cs` — `RunStatements` builds a body list for the new `RunStatement` signature
- [x] `Door.events` — nested `if Player is near …` → `if my doorOpen is 0` … `otherwise` … `otherwise` (near + state, no drift)

**Notes**
- Indentation is 2 spaces per level (the lexer rejects tabs and non-multiples of 2). A deeper block must sit under an `if`/`unless`/`otherwise` line.
- `when` lines are still top-level (an event never nests inside another event).
- Files: `Parser/Ast.cs`, `Parser/EventParser.cs`, `EventRuntime.cs`, `DialogueTalk.cs`, `GameFiles/Door.events`.

### 55. Per-player input bindings

**Status: DONE** — each player's action maps to a key (via the existing `rebind`/`bind` store), and `when player <n> <action> is pressed` (trigger) / `player <n> <action> is pressed` / `is held` (conditions) read that key through `Input`. Verified by compiling every source — 0 errors.
- [x] `TriggerTypes.cs` — `PlayerPressed`
- [x] `Conditions.cs` — `PlayerPressed`/`PlayerHeld` (+ parse/eval)
- [x] `Triggers.cs` — parse `when player <n> <action> is pressed`
- [x] `EventRuntime.cs` — `PlayerActionDown`/`PlayerActionHeld` (bound key → `Input`); eval
- [x] `Parser/WordRegistry.cs` — trigger row
- [x] `PlayerInputTest.events` — P1 jump=Space, P2 jump=Return

**Notes**
- Bindings come from `bind player <n> <action> to <key>` (or `rebind` + host `bind`); the key is looked up per player+action and read with `Input.GetKeyDown`/`GetKey`.
- Single-word actions in the trigger shape; use the condition form for multi-word actions. Both players share one keyboard, so give them different keys.
- Files: `TriggerTypes.cs`, `Conditions.cs`, `Triggers.cs`, `EventRuntime.cs`, `Parser/WordRegistry.cs`, `GameFiles/PlayerInputTest.events`.

### 56. Engine-free runtime core (re-split `EventRuntime` from the Misty bridge)

**Status: TODO — not started.** Restore the Flax layering so the runtime can run **headless**: an engine-free core that only talks to `IEventWorld`, and a Misty bridge that owns every `Misty.*` / `GameObject` / `Rigidbody` / `AudioSource` call. This is the prerequisite for porting the 25,798-line Flax test suite (`New/EventManager/EventManager/Tests/`) and for any CI regression net over the ported verbs.

**Why (measured, not guessed)**
- In Flax the layering already exists: every file under `Source/Game/Runtime/` and `Source/Game/Events/` has **zero** `using FlaxEngine`, `IEventWorld` lives in `Runtime/EventWorld.cs`, and all engine coupling sits in `Bridge/` (incl. `Bridge/FlaxActions/*`). That is why `Tests/EventManagerTests.csproj` — which compiles **only** `..\Source\Game\Events\*.cs` + `..\Source\Game\Runtime\*.cs` — can drive the real runtime on a `FakeWorld`.
- In this port the layering collapsed: `EventRuntime.cs` is 3,290 lines with **158** engine references (`Me.transform.position`, `GetComponent<Rigidbody>()`, `AudioSource`, `Misty.Object.Instantiate`, …) inline in the runtime, and `IEventWorld` takes `Misty.Vector3` in its signature. A `FakeActor` therefore has nothing to stand in for.
- Already clean (0 engine references), and stay clean: `Parser/**`, `Actions.cs`, `Conditions.cs`, `Weapons.cs`, `Parser/DataTable.cs`, `Parser/Cooldowns.cs`.

**Goal / acceptance**
- `grep -rn "Misty\.\|GameObject\|Transform\b\|Rigidbody\|AudioSource\|Vector3" Core/` returns nothing.
- A `Core`-only `net10.0` console/library project (compiling `Parser/**` + `Core/**`, **no `MistyEngine.cs`**) builds and runs a real `.events` program end-to-end against a test-side `FakeWorld`: spawn, move, a weapon firing with spread, a condition, and a timer — all asserted headlessly.
- The game still compiles against `MistyEngine.cs` with 0 errors and plays unchanged; **no `.events` sheet edits** are needed by the refactor.
- Behaviour is preserved verbatim — this is a move, not a redesign. Do not change semantics to make the split easier.

**Sub-tasks**

**56a — Grow `IEventWorld` to cover what the core needs.** Flax's `Runtime/EventWorld.cs` is the model. Today the port's interface is spatial-only; the core also needs position/orientation set, velocity, active/destroy, template spawn, sound emit, text/UI paint, particle, camera and cursor operations. Add them per subsystem, each with a real implementation in `MistyWorld` **and** a no-op/null one, so the core never reaches for an engine type.
- Files: `IEventWorld.cs`, `MistyWorld.cs`, `NullEventWorld` (in `MistyWorld.cs`).

**56b — Move the bridge into per-subsystem files.** Mirror `Bridge/FlaxActions/*`: `Bridge.Movement.cs`, `Bridge.Spawn.cs`, `Bridge.Audio.cs`, `Bridge.Ui.cs`, `Bridge.Camera.cs`, `Bridge.Particles.cs`, `Bridge.Cursor.cs` (as `partial` `EventRuntime` or a `MistyBridge` the core calls). Rule: these are the **only** files allowed to mention `Misty.*`.
- Files: new `Assets/EventManager/Bridge/*.cs`, shrinking `EventRuntime.cs`.

**56c — Extract the engine-free core.** `Core/EventRuntime.cs` (tick, trigger poll, statement dispatch, variables), `Core/Conditions.cs`, `Core/Actions.cs`, `Core/Cooldowns.cs`, `Core/Weapons.cs`, `Core/DataTable.cs`, `Core/SheetInstance.cs`. Reuse `Parser/**` untouched — it is already engine-free.
- Files: new `Assets/EventManager/Core/*.cs`; the Misty-side `EventManager`/`EventSheet`/`MistyWorld` stay where they are.

**56d — Prove parity headlessly.** Test-side `FakeWorld` (`SetDistance`, `SetTag`, `SetHeld`, … as Flax's `Tests/Fakes/FakeWorld.cs` does), plus a smoke program: `when scene starts → set weapon to "Shotgun" → spawn Bullet at me → add -1 to ammo my Weapon`, asserting the spawned clone's stamped `BulletSpeed`/`damage` and the ammo drop, all with no engine.
- Files: new `Tests/FakeWorld.cs`, `Tests/Smoke.cs`.

**56e — Port the Flax suite.** Copy `Tests/Harness/`, `Tests/Fakes/`, `Tests/Domains/*`, `Tests/Program.cs`; adapt `FakeWorld` to our `IEventWorld` and re-point each `Run*Tests()` at the ported core. Add `Tests/EventManagerTests.csproj` (net10.0, `Compile Include="..\My project\Assets\EventManager\{Parser,Core}\**\*.cs"`, **no** `MistyEngine.cs`). Gate: `dotnet run` green (Flax reports ~1142 checks at its last Task 16 milestone).
- Files: new `Tests/**`, `Tests/EventManagerTests.csproj`.

**Risks / rules**
- This touches a 3,290-line file and nearly every verb. Do it **file-by-file with the compile check after each sub-task**, never in one sweep, and not while another porting task is mid-flight.
- Do **not** fork state: `EventVariables` stays the single store, and the per-sheet store rule (a bullet's stamped variables live in the clone's own sheet) must survive the move.
- Do **not** re-introduce a second `IEventWorld`; the core keeps one interface and `MistyWorld`/`FakeWorld`/`NullEventWorld` are its three implementations.
- `Parser/` is out of scope — it must not gain a single engine reference.

### 57. Enemy states — vocabulary and the three gaps

**Status: DONE (code and content) 2026-12-13 — 57a, 57b and 57c are ported, and `GameFiles/EnemyStatesTest.events` + `Assets/Scenes/EnemyStatesTest.scene` now hold the state machine. The Play run is what remains.** Task 16 already wired `set state <name>`, `when state is <name>` and the `state <name>` gate; none of that changes here. This section settles the *names* a hostile sheet uses, what each one is entered from and gated on with the words that exist today, and the three things that stop the states from closing the loop. It is written to be authored against once the enemy scene and its own `.events` file exist — a new scene and a new sheet, leaving `StateTest.events` and `Test.scene` alone.

**What a state is, and is not.** `set state <name>` takes one word, writes `SheetInstance.CurrentState` and raises `StateIs` (`Parser/EventParser.cs:2080-2090`, `EventRuntime.cs:2292-2296`); `when state is <name>` fires on that edge, and any `when` line can carry `state <name>` as a gate (`Parser/EventParser.cs:219-236`, checked at `EventRuntime.cs:2009`, matched case-insensitively). There is no enum, no declared list and no validation, so these names are a convention every sheet has to spell the same way, and a misspelling is invisible (gap 57b). A name is one word: `attack` works, `attack-move` cannot. State is **per sheet** — only a `set state` in that sheet's own program writes it, and it starts as `""`. `still` / `wander` are actions, not states (`me is still` / `me is wandering`, `WordRegistry.cs:129-130`, `209-210`), so they are used *inside* a state rather than replacing it.

**The vocabulary** (canonical, lowercase; each is set by the sheet and gates its ticks):

- `idle` — no target, guard stance. Set on `when scene starts` and whenever a search fails; pair it with `still` so the body parks. `GameFiles/Enemy.events` shows the bare alternative (`face Player` + `move forward` every 0.5 s) that a state machine replaces.
- `patrol` — walking a route with no target. `goto nearest Waypoint` / `goto random Waypoint` re-issued from a tick, with the arrival edge (`when me arrives at <thing>`, just ported) picking the next leg.
- `suspicious` — heard or half-saw something, not identified yet. Entered from `when me hears "<sound>" by <dist>`; a short `wait` then back to `patrol`, or `alert` when the sight gate passes. There is no `Suspicious`/`Alert` state in code today — only the hearing trigger (`GameFiles/HearingTest.events`).
- `alert` — target known, not committed: turn, bark, warn allies. Entered from `suspicious` on `when me sees Player by <dist>` (line of sight via `World.CanSee`); `alert` → `chase` on a distance gate.
- `chase` — closing the gap. Ticked with `goto nearest player speed my Speed` (or `goto nearest <thing>`); `when me is near Player by <n>` → `attack`. `goto` is a one-shot order, so a chase is a re-issue on a tick, and leaving `chase` on lost sight needs 57a.
- `attack` — in range and striking. `when every <rate> seconds state attack` with `if me is in range of Player` → anim + `damage Player by my damage` (or `spawn Bullet`). Leaves on `when my Health is lower than <n>` → `flee`, or when `me is in range of` stops reading true → `chase`. The order-level `attack` / `attack-move` verbs are 13.7c-2 and not ported; this is the authored per-tick version.
- `flank` — repositioning: circle to another approach, back off to `my attack range`, or take cover. Only point-based today: `goto random AttackPoint` / `goto nearest AttackPoint`, then `still`. No `strafe` / `orbit` / cover word exists, so the circling and the cover pick are new design, not a Flax port (see 57c).
- `flee` — low health or outnumbered. `when my Health is lower than <n>` → `flee`; tick `goto nearest Waypoint` (or `goto there`); call for help with `send message "help" ...` for whichever sheet listens. Recovery has no upward edge trigger, so re-enter `patrol`/`idle` on `when my Health becomes <n>`.
- `staggered` — interrupted. `when message "damage" arrives` (captures `my DamageTaken`) → `staggered`, `still`, hurt anim; leave after `wait` or `when every <n> seconds state staggered`. No stun/knockdown word exists, so a knockdown is `still` + an animation; `push other back strength my knockback` is what throws the body.
- `dead` — `when my Health becomes 0` (a once-per-unit edge, `WordRegistry.cs:56`) → `dead`, `still`, death anim, then `destroy me` after a `wait`. An actor that tracks `my hp` instead of `Health` (as `GameFiles/Enemy.events` does) needs its own edge: `when my hp is lower than 1`.

**Notes**
- None of the ten needs a runtime change — they are strings. The work is the three gaps below plus the sheet that uses them.
- The two reasons a state can look broken without an error: the gate names a state nothing sets (57b), or the state's own exit condition never fires (the missing lost-sight edge, 57a).

#### 57a — The lost-sight edge

**Status: DONE** — verified headlessly (9/9 classification checks; `SheetSweep` still `48 sheets, 267 action lines, 37 conditions, 0 unreadable`); the falling edge itself needs the new scene and a Play run.

`WordRegistry.cs:42` already documented `when me stops seeing <thing> [by <dist>]` with no code behind it: `TriggerKind` had no member and the classifier only looked for the word `sees` (`Triggers.cs`), which `seeing` does not match, so the line fell through to `ValidateTrigger` and failed the sheet at load. The state it needs was already computed — `EventRuntime.cs:1322-1339` keeps the sight test in `sheet.Watch` and fired the rising edge only.

- [x] `TriggerKind.StopsSeeing` appended after `ArrivesAt` (no saved enum value moves).
- [x] Classifier branch ahead of the `Sees` branch (which keys on the exact word `sees`), for base `stops seeing <thing>`, optional `by <n>`, subject taken from the words before it — the same shape as `Sees`.
- [x] Eval folded into the existing `Sees` case: one `sheet.Watch[i]` slot holds the sight flag, `Sees` fires on the rising edge and `StopsSeeing` on the falling one (`fired = !sees && wasSees`), so a sight that was never true cannot have just been lost and the first tick never fires the loss.
- [x] Registry row kept — but its `AltShape` has to stay a **shape** (`when me stops seeing <thing> by <dist>`), not prose: `ValidateTrigger` matches against shapes built from every trigger row (`Parser/EventParser.cs:63-95`, throw at `:207`), so prose in a trigger's `AltShape` silently drops that variant. That is the one thing this part turned up that the plan did not expect.
- Files: `TriggerTypes.cs`, `Triggers.cs`, `EventRuntime.cs` (the registry row is unchanged).
- Behaviour pinned by a throwaway harness: bare `stops seeing <thing>` and `by <n>` both classify to `StopsSeeing` with the right name and radius, an `and …` clause still splits into `ExtraConditions`, `Sees` is unchanged, and `stops seeing` with no name stays a load error. A trailing `by` with no number is ignored and keeps the 8 m default, the same way `sees` / `near` treat it.
- Acceptance (not run — needs the new scene): a guard chases on `when me sees Player by 8`, goes `suspicious` on `when me stops seeing Player`, and a wall between them flips it once while a target that never left does not fire it.

#### 57b — Warn when a sheet gates on a state it never sets

**Status: DONE** — verified headlessly, and `SheetSweep` now fails on a bad sheet.

`SheetInstance.CurrentState` starts empty and only a `set state` in the same sheet's program writes it, so `when state is <name>` or a `state <name>` modifier for a name the sheet never sets can never fire — and nothing said so. The check is static and pure: walk the parsed program once.

- [x] Collect every name the sheet writes — `SetStateNode` statements, walking the lines nested under `if` / `otherwise` / `wait` blocks as well as the top-level body.
- [x] Collect every name it references — `TriggerKind.StateIs` trigger names (classified with the same `TriggerClassifier` the runtime uses) and `EventNode.RequiredState` modifiers.
- [x] One finding per state name, at the line of its first gate, carrying the nearest written state when it is within two edits — the same near-miss rule the parser uses for file and word names.
- [x] Counted in `Tools/SheetSweep`: findings print as `state "chse" -> gated on but never set (did you mean "chase"?)`, the summary line gained an `N unset states` column, and any finding exits 1.
- Files: new `Parser/StateCheck.cs` (engine-free, over `EventNode`s); `EventManager.cs` (`WarnUnsetStates` in `LoadAll` and `CheckHotReload`); `Tools/SheetSweep/Program.cs`.
- **Deviation from the plan:** the warning does not go through `EventSheet` / `OnWarning`. `EventSheet` is a bare `MonoBehaviour` with no load hook, and `OnWarning` is `EventVariables`' runtime variable-read channel; the load point that has the file name and the parsed program is `EventManager`, so it logs `Debug.LogWarning("EventManager: <sheet>:<line> …")` there instead. Hot reload reports too, since a replaced program can introduce the typo.
- The check runs on the program as held, so a `set state` in an included library counts once `ProgramIncludes.Expand` has spliced it in; the `include "…"` placeholder itself is skipped.
- Verified: `SheetSweep` on the shipped `GameFiles` stays `48 sheets, 267 action lines, 37 conditions, 0 unset states, 0 unreadable` (exit 0); a temp sheet with `when state is chse` plus `state idle` on a key trigger reports both, names `chase` as the near miss for `chse`, and exits 1; a temp sheet whose `set state flee` sits inside an `if` block reports nothing and exits 0.
- Acceptance (not run — needs Play): the same warning appears in the Console when a scene actor loads that sheet.

#### 57c — The unported tables that make states data-driven

**Status: DONE** — verified headlessly (39 checks, `ALL OK`; `SheetSweep` `50 sheets, 267 action lines, 37 conditions, 0 unset states, 0 unknown enemy types, 0 unreadable`, exit 0, and a planted `enemy type "Zombi"` exits 1 with the `Zombie` near miss). Play-mode behaviour of a spawned enemy's stats is not observed (no Play mode here).

Before this, `enemy type "Zombie"` only wrote the name into `my Type` (`EventRuntime.cs:2701-2710`), and `my unit type` was a constant in `Parser/SystemStubs.cs` that three registry rows (`me is land` / `me can attack <target>` / `target is air`) described but no code read — the state vocabulary above hardcoded every number and could not tell a ground unit from an aircraft. This is the data half of 13.7f, ported from Flax `Runtime/EnemyTypes.cs`, `UnitTypes.cs`, `Matchups.cs`, `AirTargeting.cs` plus `GameFiles/EnemyTypes.events` and `GameFiles/Matchups.events`.

- [x] `EnemyTypes.cs` — the stat table on the existing `DataTable` loader (`Speed`, `SightDistance`, `Health`, `Weapon`, `Hostile`, `ExplosionDeath`, `Level`, `Type`), built-in Zombie/Turret, `TypeForActorName` (`Pistolboy 2` / `Pistolboy(Clone)` → `Pistolboy`, `Pistolboys` → none), `CanonicalFor`, `AllTypeNames` / `KnownTypeNames`, and `Apply(context, name)` writing each stat as `my <Stat>` then canonical `my Type`. A live `<Type><Stat>` global still beats the file (the `DataTable` rule), and an unknown type writes nothing, as in Flax.
- [x] `enemy type` executes it: `EventRuntime.cs` calls `EnemyTypes.Apply`, and logs once per unknown name — `no enemy type "X" — known types: …` — instead of silently writing a type nobody defines.
- [x] `Tools/SheetSweep` fails on that same typo, the way it fails on an unset state: it loads the swept folder's `EnemyTypes.events` before walking any sheet, then checks every `enemy type "<name>"` through the runtime's own resolution (canonical name, or a clone's prefix like `Pistolboy 2`), reporting `enemy type "Zombi" -> not defined by EnemyTypes (did you mean "Zombie"?)` and exiting 1. The summary gained an `N unknown enemy types` column. `enemy type my name` is the actor's own name and is skipped; a folder without an `EnemyTypes.events` knows only the built-in Zombie and Turret, which is what the runtime would know too. It caught one shipped sheet: `LevelProgressTest.events` said `enemy type "Enemy"`, a name no table defines, so since 57c it had been writing nothing — the sheet now uses `Zombie`.
- [x] `UnitTypes.cs` — `my unit type` land / air / sea, canonical spellings, `TypeOf` defaulting to land, `Is` behind `me is <type>`. Flax's terrain half (`Ground`, `GroundFrom`, `CanCross`) is deliberately absent: it belongs to 22b's terrain map and there is no cell to ask.
- [x] `Matchups.cs` — `<Attacker>CanAttack<Defender>` read from `Matchups.events` at load and on hot reload, a live global of the same name winning, the built-in RTS default (air hits everything; land and sea cannot reach the sky), `Default`, `CanAttackBetween`, `CanAttackTarget`, `Describe`, `TrySplit`.
- [x] `AirTargeting.cs` — the `target` pronoun, `Canonical` (`ground` reads as `land`), `IsType`, `CanAttackType`, `CanEngage`, `Refusal` (names the global that would allow the pair).
- [x] `Conditions.cs` — `ConditionKind.UnitIs` / `TargetIs` / `CanAttack`: `me is land` / `me is not air`, `target is air` / `target is ground` / `target is not air`, `me can attack air` / `ground` / `other` / `target` / `<actor>`. `me can attack …` has no condition mark, so `Parser/EventParser.cs` names the shape in `Classify` before the action words; the other two already carry `is`.
- [x] `EventManager.cs` loads `EnemyTypes` and `Matchups` by name next to `WeaponData`, so the tables are settled before any `when me appears` runs, and reloads them on hot reload.
- [x] `GameFiles/EnemyTypes.events` — the whole TK4 cast (Zombie, Turret, Pistolboy, ShotgunManiac, UziRebel, Commando, BazookaBoy, Civilian, Punisher, Flamer, Punk, Knife, Brute, GrenadeGay, Boss). Flax authored it in centimetres; this file is the same table at ÷100 (the port's unit rule), so the sight radii read short for a metres-scale scene — retune them in the file, not in code.
- [x] `GameFiles/Matchups.events` — the built-in table written out, so retuning it is editing data.
- [x] `Parser/WordRegistry.cs` — the four rows that promised these tables now describe what exists: `me is land` names `my unit type` and its default, `me can attack` splits type words from actor words, `target is air` says which actor `target` is today, and `enemy type` lists the stats, the levels of lookup and the unknown-type warning.
- [x] `Parser/SystemStubs.cs` — the `UnitTypes` stub is gone (the real class is in `UnitTypes.cs`); `AttackTypes`, `Players` and `HealthManager` stubs stay, since 13.7f's remaining work owns them.
- **Deviations from the plan:** (1) `AirTargeting.EffectiveTypeOf` is `my unit type` alone — Flax adds altitude so a lifted-off building counts as air, and lift-off is 27c-4, so the comment marks the seam rather than inventing an altitude read. (2) `AirTargeting.TargetOf` falls back to `context.Other` only — Flax first reads the active order's target, and the order queue is 13.7c-1. (3) `Matchups` keys its authored rows by the variable name (`LandCanAttackAir`) rather than a tuple, so nothing in the port depends on `ValueTuple`. (4) `EnemyTypes.TryStat` is public instead of private, because it is the seam a headless test can drive without a scene.
- Behaviour pinned by a throwaway harness (39 checks): unit-type default/canonical/fallback; built-in Zombie stats and `Level`; data-file override of `ZombieHealth`; a data-only Pistolboy; a live global beating the file; `TypeForActorName` clone/plural rules; matchups defaults in all nine pairs; file rows flipping a pair; a live global beating the file; `TrySplit`; `ground` → `land`; and the six new condition shapes parsing to the right kind, type and negation.
- Done since: `Runtime/Players.cs`, the `Health` clamp and `CombatTest.events` landed with 13.7f itself; what is left there is only the two order-side consumers (13.7c-1's `target`, 13.7c-2's `attack` refusal).

**The sheet and its scene (2026-12-13).** `GameFiles/EnemyStatesTest.events` writes all ten §57 states as one machine on a Pistolboy clone: `idle` → `patrol` (random Waypoint legs, the arrival edge picking the next), `suspicious` (a gunshot heard within 12 m, or a target that left sight — the 57a edge), `alert` (turn, print, then commit), `chase` (re-aim at the player every tick, `attack` inside `my AttackRange`, back to `suspicious` on lost sight), `flank` (an AttackPoint after 5 s of chase, then chase again), `attack` (anim + `damage` once a second, `flee` below 15 health), `staggered` (the `damage` message, half a second, then dead or chase), `flee` (to the nearest Waypoint, then `patrol`) and `dead` (`when my Health becomes 0`, print, `destroy me`). Every stat comes from `enemy type "Pistolboy"` (`my Speed`, `my SightDistance`, `my Health`), and each `wait` is followed by a `my state is "…"` re-check, so a block stops when the state moved on. **One gap closed on the way:** there was no `me sees` **condition**, only the trigger, so a state machine could not branch on sight inside an `if`. **Flax had no such condition either** — its `ConditionKind` list (`Runtime/Conditions.cs`) has `Hears`, `IsVisibleToEnemy` and `IsHidden` and nothing for one actor seeing another; sight was only the `Sees`/`StopsSeeing` triggers. So `me sees <thing> [by <dist>]` is port-added: `ConditionKind.Sees` at the end of the enum, parsed before the `me hears` shape, evaluated with the same `Distance2D` + `World.CanSee` test the trigger watches (8 m default, `by my SightDistance` reads a variable), with `me does not see <thing>` as the negation. Registry row added; harness +6 checks (**1074 `ALL OK`**). The sheet now uses `if me sees Player by my SightDistance` in `idle` and `suspicious`. The demo also tunes the data for its 11 m ground: `set my Speed to 1.4` and `set my SightDistance to 8` after `enemy type "Pistolboy"` (the table is Flax's centimetres ÷ 100, so the Pistolboy walks at 0.7 m/s and sees 2.5 m). `Assets/Scenes/EnemyStatesTest.scene` (listed in `ProjectSettings/BuildSettings.json`) holds the light, ground, camera, `Game` (SceneName `EnemyStatesTest`), the Player (sheet `EnemyStatesPlayer`: Space plays the `gunshot` bank, prints the hit), the Guard with `AnimParamTest.controller` (so `play anim "Attack"` names a real state; it has no `Die` state, so the death beat only prints), three Waypoints, two AttackPoints and the `gunshot` Audio Source. Checks: `SheetSweep` 114 sheets, 789 action lines, 164 conditions, 0 unset states, 0 unreadable, exit 0; harness unchanged `ALL OK` (1068). **No Play run:** the scene has never been opened, so the state walk, the sight/hearing gates and the nav fallback are unverified on screen.

**Earlier ordering:** 57a, 57b and 57c are done (the lost-sight edge, the typo warning, the data tables). 2026-12-11: the two word gaps those sheets needed landed (`wait random … to … seconds` and the `my state` read — see Task 62a), and `GameFiles/GuardTest.events` (patrol/chase/attack, port of Flax `Guard.events`) + `GameFiles/CivilianTest.events` (flee on damage, port of Flax `Civilian.events`) are written and sweep-clean — the scene and the Play run are still open.

`flank` had no `strafe` / `orbit` / cover word anywhere in the repo — **closed 2026-12-12 by composition, no new verb needed:** `GameFiles/FlankTest.events` holds a ranged enemy in a MinRange..MaxRange band (`me is [not] near player by my …` conditions with live distances), strafes around the player (`face nearest player` + relative `move left/right`, direction flipped on a timer), orbits when the flip is locked off (key O/F), and falls back to the nearest `CoverPoint` on the health-low edge (`when my Health is lower than 30`, 38a). Sweep-clean, 0 unset states; scene/Play run still open. The only related item left anywhere is Separation/Steering (Task 62f), which flank does not need.

### 58. Animator parameters (drive the controller, not just force states)

**Status: 58a, 58b and 58c DONE 2026-12-13; the controller half of 58d open, 58e closed as a decision.** A sheet can now write and read a controller parameter (`set anim float|bool|integer|trigger …`, `<actor> anim "<name>" is <value>`), so a parameter-driven blend tree or transition graph is reachable from `.events`. No shipped `.controller` authors a parameter yet, so nothing has been driven in the editor (see 58c/58d).

**What the C# API actually exposes** (the whole surface — nothing else exists):
- Read/write **parameter values by name**: `SetFloat/GetFloat`, `SetInteger/GetInteger`, `SetBool/GetBool`, `SetTrigger/ResetTrigger` → native `animatorParam(id, kind, name, …)`.
- Drive states: `Play`, `CrossFade`, `CrossFadeInFixedTime` → native `animatorPlay(id, op, …)`; `layer -1` searches every layer (a Misty extension, not Unity).
- **Not exposed:** parameter enumeration, state/transition/node/blend-tree introspection, current-state/clip-length (`GetCurrentAnimatorStateInfo`), `speed`, `Stop`, root motion, layer weights, `enabled` (`Animator : Component`, not `Behaviour`). A legacy `Animation`/`AnimationClip` type does not exist. **Re-checked 2026-12-13 against the build the tools compile** (`My project/Library/ScriptAssemblies/build/MistyEngine.cs`): the parameter half is still there as listed above (`SetFloat`/`GetFloat`/`SetInteger`/`GetInteger`/`SetBool`/`GetBool`/`SetTrigger`/`ResetTrigger` on `Param(...)`, plus `Play`/`CrossFade`/`CrossFadeInFixedTime` and an IK partial), and the missing half is still missing. **Upstream PR, open, not merged:** `Aalzard/MistyEngine` PR #25 ("C#: full Animator API, Animation component and animation events", opened 2026-12-07, one commit, waiting on editor tests in PR #26) adds the whole missing half — `speed`, `enabled`, layers and weights, `AnimatorStateInfo` with `normalizedTime`/`length`/`IsName`, `GetCurrentAnimatorStateInfo`/`GetNextAnimatorStateInfo`, `IsInTransition`, `IsPlaying`, `parameters`/`parameterCount`/`GetParameter`/`HasState`, damped `SetFloat`, root motion (`applyRootMotion`, `deltaPosition`, `deltaRotation`, `ApplyBuiltinRootMotion`, `OnAnimatorMove`), `MatchTarget`, the `int` hash overloads, and a legacy `Animation` component whose clip events reach C#. It is not in the build, so nothing may be written against it yet; when it lands, §30's `stop anim`/`set anim speed`/`set root motion`/engine-state `when anim … ends`/`reaches`/`hits`, 58c discovery and 58e become implementable, and §62h shrinks by those rows.

**What the controller asset is** — a node graph (JSON under `My project\Assets\anim\*.controller`): `parameters`, `states` (nodes with `motion`/`blend_tree`/`speed`/`speed_parameter`/`loop`/`tag`/`machine`/`position`), `transitions` (edges), `nodes` (`entry`/`any_state`/`exit`/`up`), `default_state`. **But** `bge dragon.controller`, `New Animator Controller.controller` and `suzane animation Controller.controller` all have `"parameters": []` and `"transitions": []`, so nothing can be driven until they are authored.

- [x] 58a **Parameter verbs.** **Done 2026-12-13.** Four shapes: `set anim float "<name>" to <n>`, `set anim integer "<name>" to <n>`, `set anim bool "<name>" to on|off` (a number also works, 0 = off), `set anim trigger "<name>"`. New `ActionVerb.SetAnimParam` plus `ActionSpec.ParamKind` / `HasBool` / `BoolValue`; `EventParser.ParseSet` routes the line to a `RawActionNode` (like `set visibility to`) so `anim` is never read as a variable, and `Actions.Parse` reads it. Execution is `EventRuntime.WriteAnimParam` (`EventRuntime.Anim.cs`) calling `Animator.SetFloat/SetInteger/SetBool/SetTrigger` on the sheet's own actor. A number may also be `my X` or a global (`ReadAmount`). One deviation: one verb with a kind field instead of four verbs, because the parsing and the warning path are otherwise identical. Registry rows for the four shapes, and the stale `set anim speed` row was corrected (see 58e).
- [x] 58b **Parameter read condition.** **Done 2026-12-13.** `my anim "<name>" is <value>` / `other anim …` / `<actor> anim …`, with the `is not` form, parsed as `ConditionKind.AnimIs` before the production `is <state>` scan and the generic comparison; the subject rides in `ConditionNode.Subject`. `EventRuntime.AnimParamOf` reads the parameter: the wanted value's shape picks the first read (`on`/`off`/`true`/`false` asks `GetBool`), then `GetFloat`, `GetBool`, `GetInteger` are tried in turn. Every call is inside `try/catch`, because `Param(...)` throws `Missing("Animator")` whenever the native call answers 0 — so an unknown name, a missing Animator or a wrong kind warns once and reads as not matching instead of stopping the event. A comparison (`is higher than`) is deliberately not this shape. The engine-free rules (`AnimParams.KindOfWord`, `WantsBoolean`, `Same`) are in the new `AnimParams.cs` so the harness tests the comparison without an `Animator`.
- [x] 58c **Discovery/validation.** **Done 2026-12-13, project-wide, and that limit is the point.** The cheapest honest link: the C# `Animator` has no parameter list *and no way to name its controller asset* (the scene's `Animator.controller` is `null` on every shipped actor), so nothing at run time — or in the sweep — can say which controller an actor uses. The check is therefore the union of every `.controller` under `Assets/anim`: a name passes when some controller declares it. New engine-free `Parser/AnimParamCheck.cs`: `Uses(program)` (every `set anim …` name and `<actor> anim "…"` read, nested blocks included, one entry per name at its first line), `LoadControllers(animFolder)` (the single folder scan: every `.controller` read once, with its file count), `Declared(jsonTexts)` (a tolerant scan of each `"parameters"` array — `"name"` values, or bare strings), and `Missing(program, declared)` with the two-edit near miss — both the runtime and the sweep call `LoadControllers`, so they cannot drift. Two call sites: `EventManager` warns once per sheet+name on load and on hot reload (`58c — no .controller … declares an animator parameter` once when nothing is declared at all), and `Tools/SheetSweep` prints `anim parameter "X" -> in no controller under Assets/anim` as a finding that fails the run, counts `N unknown anim params` in the summary, and prints one note instead when no controller declares anything. **Limits:** it catches a typo and a name no controller declares; it cannot catch a name that belongs to another actor's controller. **Verified end to end:** with `Speed` temporarily declared in `bge dragon.controller` the sweep reported `Grounded`, `AnimLayer` and `Attack` and exited 1; with the file restored it prints the note and exits 0. Harness +9 checks (the use collection, the dedupe line, both declaration shapes, the clean sheet, the typo with its near miss, the empty-controller answer, and the folder scan incl. a missing folder).
- [x] 58d **Acceptance sheet and assets.** **Done (authored) 2026-12-13.** `GameFiles/AnimParamTest.events` (float/bool/integer writes, a trigger, both read shapes) plus the real assets it needs: new `Assets/anim/AnimParamTest.controller` declares `Speed` (Float), `Grounded` (Bool), `AnimLayer` (Int) and `Attack` (Trigger), with a one-dimensional `Speed` blend tree over the dragon idle/walk clips, an `Attack` trigger transition, and `Grounded` Less/Greater 0.5 transitions into a Fly clip; parameter/state/transition JSON copies the shapes the shipped sample project uses. New `Assets/Scenes/AnimParamTest.scene` puts that controller and an `EventSheet` (`EventFile = AnimParamTest`) on a `Dragon` actor, and is listed in `BuildSettings.json`. **Open:** no Play run, so the blend tree and the transitions have not been watched; the actor is a cube with the Animator on it, so nothing is skinned — the parameters and the controller states run, the dragon clips do not show.
- [x] 58e **Revisit `set anim speed to <n>`.** **Closed as a decision 2026-12-13: keep it unsupported.** Misty's `Animator` has no `speed` member, so the line still reaches the generic `action not supported yet` warning; mapping it onto a parameter would guess a controller layout. The registry row now says so and points at `set anim float "speed" to <n>` for a controller that authors one.

**Notes / limitations**
- The engine cannot read back state or clip length, so a parameter-driven state machine is fire-and-forget from the sheet's side; there is no `when anim … ends` from engine state (timer + `length <s>` remains the workaround). **Superseded 2026-12-15:** the current build reports state normalized time/length (`GetCurrentAnimatorStateInfo`) and parameters (`Animator.parameters`), so §30's triggers poll engine state and parameter kinds are checked per actor; legacy `Animation` clips still need a sheet `length` for percentages.
- Prior art: commit `d21c0ff` (reverted in `8bde64b`) added a `CharacterAnimator` that crossfaded Idle/walk/turn from `LateUpdate`; that approach needs no parameters, but a parameter/blend-tree design is the more general route and is what 58 targets.
- Files (expected): `Actions.cs`, `EventRuntime.cs`, `Parser/EventParser.cs`, `Parser/Ast.cs`, `Parser/WordRegistry.cs`, `keywords.html`, `GameFiles/AnimParamTest.events`, plus the `.controller` asset(s).


### 59. Adventure inventory G�� item data, inspect & icons (48g)

**Status: NOT STARTED G�� designed 2026-12-08 from the adventure-demo inventory need and the unported Flax Task_FPS Phase 6 A/B/C.** The port can add/remove/combine and paint a one-item-per-slot grid or list, but it has no per-item data, no description, no icon swap, no clickable rows, and no way to open/close a hidden panel. Real UI hover/tooltip is engine-blocked G�� do not schedule it as work.

**Already working:** 48b bag/grid/list (`add`/`remove`/`my bag`/`fill grid`/`fill list`), 48d `combine`/`use`, 32.0 count fix + Flax naming + `my ClickedSlot` + empty-slot refusal + child `Text`/`InputField` lookup.

**Gates (land before the inventory UI can be tested)**
- [x] 32.0's Play test of `Button.onClick.AddListener` (`button_test.scene` + `Assets/Scripts/ButtonClickBug.cs`) — **passed 2026-12-08** (`onClick listener added`, `LMB down (input works)`, `BUTTON CLICKED`). Grid slot clicks and every action button route through `onClick`; no 3D-collider fallback needed.
- [x] 32c-3 G�� row clicks + `my ClickedRow` (parse + wire landed; Play still gated by 32.0's AddListener, and rows need authored Buttons).
- [x] 32c-2 G�� `when <button> is pressed` / `is released` for Inspect/Use/Drop/Close (code + Play landed 2026-12-08).
- [x] 32a-1 G�� `show group` / `hide group` for the panel (code + Play landed 2026-12-08). Note the real blocker: `World.FindActor` is `GameObject.Find` (active-only), so a hidden panel cannot be found again; 32a-1 retains members and registers revealed sheets.

**Subtasks**
- [x] 59a **ItemData port** (Task_FPS Phase 6 Part A/B): load `ItemData.events` through the shared `DataTable`; fields `<Base>Slot`, `<Base>Damage`, `<Base>Armor`, `<Base>ItemLevel`, `<Base>Width`, `<Base>Height` (default 1+�1), `<Base>MaxStack` (default 1), `<Base>Value` (clamped at 0). `Parser/DataTable.cs:11` already names it; the port had no loader. Without this there is no per-item data to inspect. **Done (code/data) 2026-12-08:** `ItemData.cs` ported from Flax `Runtime/Items.cs` (`ItemBase` + `TryGet`/`Footprint`/`KnownNames`, grid fields clamped at 1, `Value` at 0), shipped `ItemData.events` copied (Ring/Amulet/Sword 1×2/Crate 2×2), loaded by name in `EventManager` at load and hot reload. Verified headlessly (9 checks: fields, canonical casing, unknown-item 1×1×1, live-global override, clamps) and `SheetSweep` clean (66 sheets). No consumer yet by design — Description is 59b, grid placement 59d, equip-slot application a separate slice; Flax's affix generation is not part of this port.
- [x] 59b **Description field + lookup.** Flax's `ItemData` has **no** description or icon field. Add `<Base>Description` (and optionally `<Base>Icon`) to `ItemData.events`, then a read path G�� either `inspect <thing>` / `inspect my clicked slot`, or a value such as `description of <thing>` G�� so the sheet can show it. A few sheet-authored descriptions are an acceptable first pass. **Done (code/data) 2026-12-08:** `<Base>Description` added to `ItemData` (this port's field — Flax has none; `<Base>Icon` skipped, icons stay blocked at 59e) with shipped descriptions for Ring/Amulet/Sword/Crate. Read path chosen: the value `description of <thing>` — bare item name, or `my <var>` dynamic as 59c needs — parsed like `my bag count of` and answered in `EventContext.Read` from `ItemData.TryGet`; no base row or no Description reads empty. Registry value row added. Verified headlessly (shipped descriptions, both parse shapes, friendly missing-operand error, bare context reads; the dynamic-operand read needs the editor — fake GameObjects crash native interop headlessly) and `SheetSweep` clean (67 sheets). **Play acceptance passed 2026-12-09 via 59f** (`InventoryDemo` slot inspect shows `description of my ClickedSlot` on ItemDesc, stacks included; the standalone `DescriptionTest` D/E check was folded into the demo).
- [x] 59c **Inspect panel/verb (text first).** Add `inspect <thing>` (or author it): `when slot <n> of grid BagGrid is clicked` G�� `set text of ItemName to my ClickedSlot` + `set text of ItemDesc to description of my ClickedSlot`. **Done (code/data) 2026-12-08:** inspect is authored, not a verb (Flax has no `inspect` word; the port's `my ClickedSlot` is already written pre-body in `RunEvent` and empty slots never fire). `GameFiles/BagPanel.events` ships the wiring: scene-start `hide group bag`, `I` toggles via `my BagOpen` if/otherwise, Escape and `CloseButton is pressed` hide, and slots 1–8 of BagGrid set ItemName/ItemDesc from `my ClickedSlot` + `description of my ClickedSlot`. One mechanism fix: `description of` now falls back from stack text (`Sword x2`) to the base name. Verified headlessly (suffix reads; BagPanel parse + GridSlotClicked/ButtonPressed classification) and `SheetSweep` clean (68 sheets). BagPanel must attach to an always-active actor — a hidden sheet runs no triggers. **Play acceptance passed 2026-12-09 in button_test** (InventoryDemo: `I` toggles, slot clicks inspect name + description, stacked items included). `look at` only faces an actor; there is no `examine` word today. Text-only is fully testable now.
- [x] 59d **Grid model upgrade (optional).** Port Task_FPS Phase 6 Part B `GridInventory` (footprints, `MaxStack`, `TryPlace`/`TryAutoPlace`, per-cell view) only if the adventure wants a Tetris-style bag; otherwise keep `Inventory`'s one item per slot and correct the registry row that already advertises `<Base>Width`/`<Base>Height`/`<Base>MaxStack` (`WordRegistry.cs:397`) G�� it is currently false. **Done (code) 2026-12-09 — the upgrade was chosen instead:** `GridInventory.cs` ported verbatim from Flax (pure model, refusals via `GridInventory.Describe`); per-actor grid created once at `InventoryWidth`×`InventoryHeight` (8×5 default, read only when set); one bag/grid seam (`BagAdd`/`TakeBagItem`) keeps bag and cells equal across add/remove bag, equip, drop and combine; `add … to my inventory [at x,y]` / `remove … from my inventory slot <n>` execute for real with warn-once refusals that change nothing; hold/move-held rewired onto `GridInventory.Move` (`my HeldCell` mirrored to a local); the `InventoryGrid`-named block paints itself from the grid (name + count on the top-left cell, covered blank; dimming is Part C) and flat `fill grid`/`set slot`/`clear grid` on that block refuse warn-once; slot guard + `my ClickedSlot` read the grid on the 2-D block and the flat stack text on `BagGrid` (the 59f demo is unchanged). Deviations from Flax: grid created on first bag write for any actor; size/block captured at creation from the acting sheet's variables. Registry add/remove-inventory rows are now true (equip row still ahead of its slice). Verified headlessly (19 model checks mirroring Flax's Part B tests) and `SheetSweep` clean (69 sheets). **Play acceptance:** a 2-D block scene (`InventoryGridSlot1..40`) — `add Crate to my inventory` covers four cells, hold/move works, a blocked move refuses and keeps holding. **Play acceptance passed 2026-12-09 in button_test** (`GridTest.events` on the GridPanel `InventoryGridSlot1-8` block: crate/sword auto-placed (Sword top-left at slot 3), slot clicks inspect name + description, hold + blocked move warns `It stays in slot 1` and keeps holding, move-with-nothing-held warns once). Parts D/E/F remain separate slices. **Part C (click-move + dimming) landed 2026-12-09:** blank cells on the 2-D block now answer clicks while an item is held (the move target; `my ClickedSlot` reads empty there), covered cells dim grey in `PaintGrid2D` (restored to white when freed — authored slot tints are not preserved), and `GridTest.events` authors click-then-click per slot as one `if my HeldCell is greater than 0` / `otherwise` block instead of Flax's two gated triggers (equivalent UX, and immune to hold-then-move in one click). **Play acceptance:** hold the crate (click slot 1), click blank slot 5 to move it there, click occupied slot 3 while holding for the refusal; covered cells read dimmed. **Play-verified 2026-12-09** (hold on slot 1, covered-cell slot 2 and occupied slot 3 refusals keep holding, move-to-own-cell clears silently; the successful blank-cell move to slot 5 remains the one click-path not yet shown in a log). Fix found in Play 2026-12-09: the port's condition parser knew `higher than` but not Flax's `greater than`, so the move gates degraded to a true equality and every click took the move branch — `greater than`/`less than` now alias to Higher/Lower in `Conditions.Parse` (headless-verified; Flax's own Conditions lacks the alias and degrades identically, so this is a small port-side fix). **Part D (vendors) landed 2026-12-09:** `VendorData.cs` ported (Buy/Sell/Stock rows over `DataTable`, `Version` restock counter) + shipped `VendorData.events` (Sword 120/55, Crate 150/70 Stock 1, Ring 60/25), loaded by name in `EventManager` at load/hot-reload; `buy`/`sell` execute for real (parser nodes pre-existed, execution did not): price = line `for` → vendor row → `<Base>Value`, money in the `CurrencyName` pool (default `Credits`, unread reads 0), every refusal (no price/stock/money/room, not carried) warn-once before anything changes, stock remembered per runtime and dropped on reload. Deviation: money/stock helpers take the acting sheet's variables (port stores are per-sheet). Verified headlessly (9 price/stock checks) and `SheetSweep` clean (72 sheets); registry buy/sell rows were already accurate. **Play acceptance passed 2026-12-09** (`VendorTest.events` walk in button_test: buy Sword/Crate, sell Sword, buy Amulet for 10, sell Ring refused not-carried, credits tracked on GridItemDesc). **Part E (`RecipeData` loader) landed 2026-12-09:** `RecipeData.cs` ported (rows keyed by first ingredient: `With`/`Count`/`Output`/`OutputCount`, counts clamped ≥1, `DescribeMissing` in the author's words) + shipped `RecipeData.events` (Ring+Amulet→Crate, 2×Sword+Ring→Amulet), loaded by name at load/hot-reload; `combine` (and `use X on Y`'s recipe check) now resolve through `RecipeData.TryFind` with Flax's refusal messages, room still answered on a grid copy. One deviation: pairs the file does not name fall back to the pre-Part-E built-in `Recipes` table (Blade+Hilt→Sword demo row keeps working; data rows and live globals win). Verified headlessly (9 checks: shipped rows, reversed-pair refusal, DescribeMissing text, built-in fallback, clamps) and `SheetSweep` clean (73 sheets). **Play acceptance passed 2026-12-09** (`VendorTest` key 8 reversed pair refuses with the `DescribeMissing` wording; key 7 without an Amulet refuses naming both counts — the successful Ring+Amulet→Crate combine follows the same code path with both ingredients carried, and Blade+Hilt still makes a Sword via the fallback). **Part F (equip slots) landed 2026-12-09:** `EquipSlots.cs` ported (pure `<Base>Slot` → `my <Slot>Slot` naming); `equip` now takes from the bag (index-aware refusal when not carried), displaces a different-named item already in the slot back to the bag with auto-place, and records the worn item in the wearer's slot variable (`my WeaponSlot` for weapons) plus a per-runtime slot map; `drop` clears the slot it held; unworn slots read empty with no read-before-set warning (the Part F fix — `EquippedInSlot` checks `HasLocal` first). Ammo (per-weapon, shipped) and consumables (sheet-authored, shipped demo) needed no change, per the Flax decision. Deferred with F9 remainder: Damage/Armor stat give-and-take and `gets equipped`/`gets unequipped` triggers (needs affix/stat machinery + `MeOverride` pushes the port lacks); the registry `equip` row still advertises those. Verified headlessly (12 slot-naming checks) and `SheetSweep` clean (74 sheets). **Play acceptance:** `EquipTest.events` — buy+equip Sword shows `my WeaponSlot` = Sword, equip Ring leaves it while `my RingSlot` = Ring, re-equip Ring keeps one worn, drop Ring empties RingSlot, equip uncarried Sword refuses. **F9 remainder (equip triggers) landed 2026-12-09:** `Equipped`/`Unequipped`/`Dropped` trigger kinds (appended last) + `when me gets …` parse (unknown gets-words stay a friendly registry-shape error, better than Flax's silent Dropped default); `PushSignal.MeOverride` carries the wearer into the item sheet's body; `equip` raises Equipped on sheets using the item's source after recording the slot, displacement raises Unequipped for the swapped-out item, and `drop` now mirrors Flax order (unequip if worn → take bag copy → Dropped with the item as `me`). No auto stat application, by Flax design: hand-authored items push their own stats in their `gets equipped` block (demo: `Ring.events` on an actor named `Ring`), and rolled-affix stats stay with the unported affix system. Port caveat: variable stores are per-sheet (Flax has one shared store), so cross-sheet stat writes land in the item sheet's store and are not yet readable by the wearer's sheet. Verified headlessly (trigger classification) and `SheetSweep` clean (75 sheets). **Play acceptance:** actor named `Ring` (empty EventFile) + EquipTest keys 2–4 print `RingGear: equipped/unequipped/dropped` in that order. **Play-verified 2026-12-09:** debug lines showed the edge queued on the `Ring` sheet and (after moving the `Matches` cases out of `PollTriggers`, where they had landed by an anchor mistake) fired with the `RingGear` prints in sequence. Follow-up from the same Play log: equip edges now skip rolled-clone sheets (template/hand-authored sheet only, exactly once per edge — clone sheets had multiplied stat writes per spawn), and same-name displacement is identity-aware, so equipping a second Rare Ring swaps instances (first returns to bag, stats taken back) instead of stacking. **Play-verified 2026-12-10** (EquipTest 6,6,4 sequence: queued-on-1 throughout, swap fires one unequipped+equipped pair with the displaced ring back in the bag, drop fires one unequipped+dropped pair). **Affix layer (first slice) landed 2026-12-09:** `AffixData.cs` ported from Flax `Items.cs` (AffixDef/RarityDef, `AffixData` loader over the shared `DataTable` with built-in rarity counts, `ItemGenerator` roll/pool/pick/level-growth/name composition, `ItemStats` spelling guard) + shipped `AffixData.events` copied (4 rarities, 14 affixes), loaded by name at load/hot-reload. Deviation: no `SkillData` in the port yet, so the skill-level channel is omitted and runeword affixes (RuneOfFire) are pool-filtered until it lands. Remaining for full affix play: instance-carrying bag model (port bag is name→count), `spawn … rarity/level` clauses stamping rolls onto spawned actors, equip apply/exact-reverse of recorded stats, loot tables, save/load of rolls. Verified headlessly (16 checks: defs, rarity rows, level/Bases/stat pool gates, roll values incl. level growth and fixed affixes, tier-ladder pick skip, name composition, seeded rolls) and `SheetSweep` clean (76 sheets); no behavior change yet by design. **Instance tracking + apply landed 2026-12-09:** `ItemAffixes` ported (stamp/apply/remove-exactly/forget, save hooks omitted) and instances ride a side table over the unchanged name→count bag (Flax's own shape): `BagAdd` tracks the carried actor per bag name, `TakeBagItem` pops it by index with a scene-actor fallback, `equip` takes the indexed instance, applies its recorded roll to the wearer, and displacement/drop take back exactly what was added; `spawn … rarity "…" level <n>` parses and stamps the clone (roll recorded, stats + `my ItemName` written as its locals). Known limits: rolls/bag instances are not persisted (save/load slice remains), `my bag items` still lists bag names not display names, grid cells-keyed by bag name so rolled displays don't reach cell labels/`ClickedSlot`, and the per-sheet store caveat for item-sheet stat writes stands. Verified headlessly (9 checks: stamp/apply/idempotent/remove/forget + spawn-clause parse) and `SheetSweep` clean (76 sheets). **Play acceptance:** EquipTest key 6 spawns a Rare level-5 Ring, bags and equips it — `RingGear: equipped` prints and `my Damage` rises by the roll; drop returns it. **Save/load of rolls completed 2026-12-09:** the 40d save infrastructure already carried a rolls section (capture/restore hooks, JSON, restore-last ordering); the missing links were instance identity — bag capture now writes each entry's instance actor names, and `ReplaceBag` clears and re-tracks carried instances by name on load (rolls then re-stamp via `RestoreItems`, worn applications record without re-adding stats, exactly once). Verified headlessly (7 round-trip checks: capture shape/sort, worn-by/name, restore attach, no double-apply, single subtract on unequip, missing-actor warnings) and `SheetSweep` clean. Remaining affix-adjacent work: loot tables, `SkillData` (runeword channel), rolled display names in bag/grid text, and the shared variable store. **Shared variable store landed 2026-12-10:** `EventRuntime.Variables` is now the single store assigned to every registered sheet in `Runtime.Add` (mirroring Flax's `Runtime.Variables`); cross-sheet globals/locals and item-sheet stat writes are visible project-wide, `save stats` checkpoints the whole global table, and `SaveGlobals` merging is now a copy of the one store. Sheets constructed outside a runtime keep their own store. Verified headlessly (two sheets share globals/locals; checkpoint spans both) and `SheetSweep` clean. **Play acceptance:** EquipTest key 6 — `RingGear`'s Damage write now reads back on Driver. Load-restore seam + display names landed 2026-12-10: `ReplaceBag` restores through `BagAdd` so the footprint grid re-derives on load (instances re-tracked before rolls re-stamp); `my bag items` now resolves in `ReadMy` (it previously fell through to an unset local and read empty) with per-instance display names collapsed `xN`; 2-D cell labels and `my ClickedSlot` show rolled display names; `description of` falls back through a carried rolled instance to its base row. 59h/59e lines removed by decision (cell generation dropped; dynamic icons dropped, API ask remains in 59i). Icon pool landed 2026-12-10: `PaintGrid2D` clones each parked `Icon<ItemName>` template once and reparents the live instance into the item's top-left cell on every repaint (per-cell authored copies no longer needed; templates park under an active container with their Image disabled, one per item type). Wildcard slot trigger + loop-by-value landed 2026-12-10: `when any slot of grid <Thing> is clicked` (Slot 0 matches any cell, wiring covers every authored slot, `my ClickedSlotIndex` written pre-body) with `hold inventory slot my ClickedSlotIndex` / `move held item to slot my ClickedSlotIndex` value forms — one block replaces per-slot copies, so a demo sheet needs a single inspect/move block for the whole block; merged `InventoryGridDemo.events` ships for the fresh `Inventory_demo` scene (button_test stays the flat regression scene). Verified headlessly (wildcard/numbered classify + hold/move value parse) and `SheetSweep` clean (87 sheets). Combine-panel flow landed 2026-12-10 (port-original demo wiring): slots start empty, Space random-adds from a 7-item pool, and a separate combine panel (`CombineGridSlot1/2` buttons + Add/Remove/Combine) stages ingredients — Add stages `my ClickedBase` (new pre-body local: the clicked cell's bag name, stack suffix stripped) into the first free cell, cell clicks select, Remove clears the selected cell, Combine runs `combine my CombineFirst with my CombineSecond` (new value operands in `ParseCombine`, empty-stage guard warn-once) and clears the stage either way; recipes still decide what matches. Verified headlessly (combine value parse ×3) and `SheetSweep` clean (87 sheets).
- [x] 59f **Acceptance demo** (folds into 48f): `InventoryDemo.events` + a panel with `BagGrid`/`BagList`, `ItemName`/`ItemDesc` labels, and Inspect/Use/Close buttons G�� add items, open/close, click a slot/row, inspect name + description, use/combine. Hover and icon art are explicitly out. **Done + Play-passed 2026-12-09** in `button_test`: `InventoryDemo.events` on the always-active Driver (BagPanel wiring + seed/fill, keys 1–4 add/combine, slot inspect, Use/Inspect/Close buttons); `I` toggles the `bag` panel, slot clicks show name + description (stacks included), CloseButton hides. Prints trace every block in the console.
- [ ] 59i **Pointer drag-and-drop for the 2-D block (engine-API blocked).** Real hold-drag-move (press on a filled cell, drag, release over a destination cell; release outside cancels; Escape while holding tosses) needs pointer-over-cell hit-testing. Misty C# exposes mouse button edges and `Input.mousePosition`, but no `RectTransform` API (rects/anchored positions/world corners), no UI raycast or pointer enter/exit/drag events (`Button` has only `onClick`), and no canvas-scale conversion — so hit-testing and a cursor-following ghost cannot be built reliably today. Click-then-click (`hold inventory slot` + `move held item`, Part C) is the shipped equivalent. Asked of the Misty dev (2026-12-09): (1) `RectTransform` size/position/corner access from C#, (2) UI pointer events or a screen-point UI raycast, (3) an `Image` texture/sprite setter (also unblocks dynamic 59e icons), (4) canvas scale / screen-to-canvas conversion helpers. When (1) or (2) lands: poll-based drag in `EventRuntime` (pickup on pointer-down over a filled 2-D cell reusing `heldCells`, preview tint via the dimming machinery, drop = `GridInventory.Move` on pointer-up, outside-release cancels).

**Limitations to document**
- **UI hover/tooltip is engine-blocked** (Task 32 deferred section): `when <thing> is hovered` is a 3D raycast only, and `set tooltip of` logs one warning. An adventure can fake hover on 3D hotspots or on logical focus (`32a-2`), not on Canvas controls.
- `show`/`hide <actor>` stays one-way for a lone actor (active-only lookup); the group verbs retain members instead (32a-1); a panel authored inactive at start cannot be discovered.
- `ItemData` in Flax carries stats, not prose or art; descriptions/icons are **new data**, not a pure port.
- Inspecting is sheet-driven text until 59b; there is no engine "examine" concept.

**Files (expected):** `Inventory.cs`, new `ItemData.cs`/loader (or a `DataTable` read), `EventRuntime.cs`, `Actions.cs`, `Parser/EventParser.cs`, `Parser/Ast.cs`, `Parser/WordRegistry.cs`, `GameFiles/ItemData.events`, `GameFiles/InventoryDemo.events`, the inventory panel scene, `keywords.html`.

**Order:** 32.0 gate G�� 32c-3 + 32c-2 G�� 32a-1 G�� 59a/59b G�� 59c G�� 59f → 59d (Part B grid model landed 2026-12-09); 59h dropped by decision 2026-12-10, 59i API-blocked.

- Source: `C:\Users\plame\Documents\akira\New\Task_FPS.md` Phase 6 Parts AG��C; `tasks.md` 48b/48d for what the port already has.

### 60. RTS free camera — rig, framing, edge/key pan, wheel zoom (Flax Task 26)

**Status: DONE (60a–60d), ported from the Flax source at `C:/Users/plame/Documents/akira/New/EventManager/EventManager/Source/Game` (`Runtime/CameraRig.cs`, `CameraFraming.cs`, `CameraState.cs`, `CameraFollow.cs`, `CameraRelative.cs`, `Bridge/FlaxActions/FlaxActions.Camera.cs`): the rig and `camera free`, wheel and `zoom camera by` on height/depth, edge and key pan, framing via `CameraHeight`/`CameraDepth`/`CameraPitch`, follow easing, camera-relative movement, the ownership rules and (62g, 2026-12-12) the source's `ShakeState` and `CameraShake` maths. The source's first-person slot landed after that pass (62f, 2026-12-13): a sheet ticked First Person owns the view and the mouse turns the body and tilts its own camera child. Still open: a Play-mode pass.** `RTS_Camera.events` and its acceptance scene `Assets/Scenes/RTS_Camera.scene` now exist (62g, 2026-12-12): `camera free` on the scene start with the authored framing, J follows the scout, K frees and snaps, L/O zoom, P pans, H shakes and G switches camera. Nothing has been watched in Play, so the rig's feel is unchecked on screen.

**What to port** (all pure rules in Flax, no Flax types — they port nearly verbatim):
- `Runtime/CameraRig.cs` — the free-pan state machine: zoom clamps (0.25–4× authored height, `MinHeight` floor), `HeightFor`/`DepthFor` (zoom scales height and depth, **not** FOV), `PanSpeedFor` (pan slows when zoomed in), `EdgeDirection` (mouse within `CameraEdgeThickness` px of a screen edge pans, diagonals normalized), `KeyDirection` (held pan keys), `Step` (normalized pan). State in authorable globals: `CameraZoom`, `CameraFree`, `CameraPanX`/`CameraPanZ`, `CameraEdgePan`, `CameraEdgeThickness`, `CameraPanSpeed`.
- `Runtime/CameraFraming.cs` — `CameraHeight`/`CameraDepth`/`CameraPitch` globals, `ClampPitch` (1–90°), `BackOffset = height / tan(pitch)` so the target centers, 90° straight-down framing.
- `Runtime/CameraState.cs` — the engine-free camera-space point the bridge converts to a real transform.
- `Bridge/FlaxActions/FlaxActions.Camera.cs` — read this for how Flax's bridge applies the rig per tick (mouse, keys, scene camera).

**Misty API (verified against `MistyEngine.cs` v0.5.0)** — everything needed exists:
- `Camera.main`, `Camera.orthographic` + `orthographicSize` (an ortho top-down rig makes zoom = size; else scale the transform's height/depth per `CameraRig`), `Camera.fieldOfView`, `pixelWidth`/`pixelHeight`/`aspect`.
- `transform.position` / `rotation` are writable, `Quaternion.Euler(x, y, z)` builds the pitch — the framing math applies directly.
- `Input.mousePosition` (pixels, bottom-left), `Screen.width`/`height` → edge pan; `Input.mouseScrollDelta.y` → wheel zoom; `Input.GetKey(KeyCode.W/A/S/D/UpArrow/…)` → key pan; `Input.GetMouseButton` for drag-pan if the source has one; `Time.deltaTime` for per-second pan speed; `Cursor.lockState` if the source uses it.
- 13.7's marquee already uses `Camera.WorldToScreenPoint`, so the click/box layer integrates without new seams.

**Slices:**
- [x] 60a — **the rig and its zoom are done, ported from the source.** `CameraRig.cs` matches `Runtime/CameraRig.cs` in metres: zoom 1 is the framing the scene authored and a **larger** zoom comes **closer** (0.25 furthest out, 4 closest in); `ZoomBy` / `ZoomedIn` / `ZoomedOut` add the 0.1 step; `ScaleFor` = 1/zoom divides the height and the signed depth; `HeightFor` keeps the 0.3 m floor but never above the authored height; `DepthFor` scales the depth (negative = behind the focus); `PanSpeedFor` falls back to 6 m/s (the source's 600 cm/s) and divides by the zoom. Globals `CameraZoom` / `CameraFree` / `CameraPanX` / `CameraPanZ` read and write. The bridge `EventRuntime.Camera.cs` places the camera the source's way: position `(focusX, height, focusZ + depth)` and rotation `Euler(pitch, 0, 0)`. It places only when the zoom, the focus or the framing moved (`CameraRig.NeedsApply`), so an idle rig cannot undo `shake` or `look at` — a port decision, since the source rewrites the camera every tick. `zoom camera by` moves height/depth while armed and keeps the old FOV path when not; `pan` moves the focus with `TryDirection` and `Step`, a bare one by `DefaultPanSpeed / 10`; the minimap's click-to-pan moves the focus too; `CameraFree 1` starts the rig and `CameraFree 0` lets go.
- [x] 60b — **edge pan and key pan are done, ported from the source.** `EdgeDirection` returns a unit direction from a pointer in the `CameraEdgeThickness` band (12 px, and a zero thickness falls back to it, as the source does): left -X, right +X, top +Z, bottom -Z. The source reads screen Y growing downward and Misty's `Input.mousePosition` grows upward, so the two Y tests are swapped — the top of the screen pans +Z either way. `KeyDirection` reads WASD or the arrows the same way (forward +Z, opposite keys cancel); `TryDirection` maps a written pan word (`left`, `right`, `forward`/`up`, `backward`/`back`/`down`); `Step` moves the focus and normalises the diagonal; the tick adds both directions and steps by `PanSpeedFor(CameraPanSpeed, zoom) × delta`, so a closer camera pans slower. `CameraEdgePan 0` turns edge pan off. **Port addition:** edge pan skips a pointer over the minimap (`CameraRig.EdgePanDirection` plus `Minimap.IsPanelActor`), so using the map never slides the view. Key direction is world-fixed until 60d's camera-relative work.
- [x] 60c — **framing is done, ported from the source.** `CameraFraming.cs` matches `Runtime/CameraFraming.cs`: `DefaultPitch` 45 (not the 60 guessed earlier), `ClampPitch` 1–90, `StraightDown` at 90, `BackOffset = height / tan(pitch)`, and `CenteredDepth = -BackOffset` because the camera sits behind the target in -Z (forward is +Z). `CameraState.cs` now carries the source's `CameraPoint` — zero, add, scale — and no invented placement type; the source's ownership class belongs with 60d. The bridge uses an authored `CameraHeight` / `CameraDepth` / `CameraPitch` in place of the measured value, measures whatever the scene left alone, takes `CenteredDepth` when a pitch is authored with no depth, and sets the rotation with `Quaternion.Euler(pitch, 0, 0)` — including the straight-down 90° case, so no look call is needed. Authored framing places the camera once at arm and whenever a framing global changes.
- [x] 60d — **follow easing, camera-relative movement and the camera ownership rules are done, ported from the source.** `CameraFollow.cs` (`Runtime/CameraFollow.cs`): `Offset(camera, target)`, `Alpha(damping, delta) = 1 - exp(-damping * delta)`, `DampingFrom` with `CameraFollowDamping` and the 6/s default; 0 snaps, and two half ticks close the same gap as one full tick. `EventRuntime.TickCamera(delta)` eases a follow into `target + offset` (offset Y and Z scaled by the zoom, as the source's `UpdateCameraFollow` does), snaps a `camera at` target with its captured offset, and forgets a subject that left the scene. `CameraRelative.cs` (`Runtime/CameraRelative.cs`): `TryHeading` flattens the view direction (false when straight down), `TryResolve` turns `move forward/back/left/right` into a view-relative walk so A/D strafe; the sheet flag is `set my MoveRelative to 1` (or `Move Relative To Camera`), and up/down keep the actor-relative answer. `CameraState.cs` now carries the source's ownership class: `PositionSource` (None / Follow / At / Free), `PositionFor`, `OwnsPosition`, `FreeOwns`, `Follow` (clears snap and aim), `SnapTo` (keeps a live aim), `LookAt` (clears the follow), `ForgetDead` per slot, `Release`. The runtime uses it: `camera follows` captures the shot and disarms free pan, `camera looks at` tracks and disarms, `camera at` snaps with the authored height/depth/pitch, `camera switch` releases everything, `camera free` releases everything and arms, and a minimap click releases every target. `CameraFree 0` is written when a follow, snap or aim takes the camera back. **Shake (62g, 2026-12-12):** the source's `ShakeState` and `Runtime/CameraShake.cs` are ported — `CameraState.Shake` with a fresh seed per shake, the strength/duration merge (stronger wins, the timer keeps the longer remaining time), the deterministic per-tick offset and the amplitude decaying linearly to zero, so the camera lands on exactly the framing it had. `TickCamera` steps it against the rig's own framing (free-pan mode rebuilds its framing from the pan focus and adds `ShakeOffset`, so a wobble never feeds on itself), and `StartCameraShake` captures the frame underneath. The default strength is **0.06 m** (the source's 6 cm). **Not ported:** the source's first-person slot, because this port has no first-person camera rig; it waits for the FPS cluster (62h). **Note:** `camera free` still places the camera only when something moves, a deliberate difference from the source's rewrite-every-tick.


**Unit conversion:** Flax is cm — `DefaultPanSpeed` 600 cm/s → 6 m/s, `MinHeight` 30 cm → 0.3 m, `DefaultEdgeThickness` (12 px) stays as-is. Re-check every constant in `CameraRig.cs`/`CameraFraming.cs` against the ÷100 rule.

- Files: new `CameraRig.cs`, `CameraFraming.cs`, `CameraState.cs`, `CameraRelative.cs` (namespace `Game`, no `Misty.*`), `CameraFollow.cs`; `EventRuntime.Camera.cs` (bridge: the per-tick apply); `Actions.cs` / `Parser/WordRegistry.cs` (only if new verb shapes come out of the Flax bridge read); `GameFiles/RTS_Camera.events` (Misty copy, cm→m).
- Source: `Runtime/CameraRig.cs`, `Runtime/CameraFraming.cs`, `Runtime/CameraState.cs`, `Runtime/CameraFollow.cs`, `Runtime/CameraRelative.cs`, `Bridge/FlaxActions/FlaxActions.Camera.cs`, `GameFiles/RTS_Camera.events`, `GameFiles/PlayerCamera.events` (essentially empty — confirm and note that).
- Acceptance: `RTS_Camera.events` on a scene camera — `camera free` at start, wheel zooms toward/away from the ground (height, not FOV), mouse at a screen edge pans, WASD pans, zoom-in slows the pan; `CameraZoom`/`CameraPanX` read back from a sheet; a follow scene shows damping (default 6/s) instead of a hard snap.

### 61. Minimap — snapshot + world-space panel (Flax Task 24), plus the TerrainMap it reads

**Status: 61a, 61b, 61c and 61d DONE (data, drawing, click-to-pan, text mode), and the scene actors now AUTHORED in `Assets/Scenes/MinimapTest.scene`.** The data half is `Minimap.cs`; the drawing half, the click and the text write are `EventRuntime.Minimap.cs`. Nothing has been seen on screen yet: the scene is authored and the file is valid JSON, but no Play run has looked at it.

**Misty API reality (verified against `MistyEngine.cs` v0.5.0), correcting the old "no canvas" notes:** UI controls exist (`Text`, `Image`, `Button`, `Toggle`, `Slider`, `InputField` with `color`/`fillAmount`/`raycastTarget`/`onClick`…), but they are **scene-authored only**: there is no `Canvas`/`RectTransform`/anchored-position API, no way to create a UI control from C# (no `new GameObject`, `AddComponent` can't build a UI hierarchy), and `Camera` has **no `targetTexture`/RenderTexture and no viewport rect** — so neither a canvas-drawn panel nor a picture-in-picture camera is possible. What works: `GameObject.Find` for scene-authored controls, `Object.Instantiate` of template actors, `Renderer.material.color` per clone, and a scene-authored `Text` whose `text` a script may rewrite.

**Design (world-space minimap):**
- [x] 61a — `Minimap.cs` ports the pure data: `MinimapCell` (fog + water), `MinimapUnit` (X, Z, `my Player`, selected), `MinimapSnapshot` (grid, center, extent, camera footprint rect), the `Minimap` settings (`Minimap` / `MinimapExtent` / `MinimapSize` / `MinimapGrid`), `WorldToPanel` / `PanelToWorld` / `InPanel` / `DragRect` / `InRect` and `Build` — cm→m on X/Z/extent, so `DefaultExtent` is **20 m**, not Flax's 2000 cm. `Build` reads the `TerrainMap` for `Water` and the `FogOfWarManager` for `Fog`, so a `mark water` cell is water on the panel and unexplored ground stays dark.
- [x] 61b — **the water tint rule and the drawing view are done.** `Minimap.TintOf(MinimapCell)` is Flax's `ColourOf` (`Bridge/MinimapView.cs:160`) as plain numbers: unexplored is solid dark whatever is under it, water is blue (dimmer where only remembered), land is green. The view is `EventRuntime.Minimap.cs`, ticked after the fog tick every 0.2 s:
  - A scene-authored panel actor `Minimap` is a flat quad facing up; its `localScale.x` is its side in metres and its position is the world point it is centred on. `MinimapCell` (one 1 m quad) and `MinimapDot` (one small quad) are templates the clones come from.
  - **Only seen ground is drawn** (`Minimap.IsDrawn`: anything but unexplored), so the pool holds one clone per explored or visible cell, not one per square — a dark 32×32 panel draws nothing. A cell takes a clone the first time the fog shows it and gives it back when the fog forgets it, so the pool reuses clones and never passes one per square. Cells are laid flat on the panel (`Minimap.CellCenter`), sized `side / grid`, coloured from `Minimap.TintOf`; only a changed colour writes to `renderer.material.color` (compared with `Minimap.TintHash`), because each write copies through the native API. A grid change hides every clone and starts the assignment again; a panel resize just resizes the clones.
  - Unit dots: one clone per unit the local player (player 0) can see, placed with the panel mapping and coloured by `Minimap.UnitTint` — blue for the local player, red for anyone else, yellow and bigger when selected.
  - `Minimap 0` hides the drawn cells and dots and leaves the panel actor alone, so turning it back on needs no scene reload. `MinimapSize` is not used by the world panel; the panel's own scale is its size.
  - **The three actors now exist in `Assets/Scenes/MinimapTest.scene`** (authored by hand from the scene JSON, since this engine cannot make them from code): `Minimap` is a thin cube 10 m on a side centred at (0, 0.2, 6), `MinimapCell` and `MinimapDot` are thin 1 m cubes left inactive as templates, the camera looks down at the panel, and `Scout` / `Enemy` carry the `MinimapTest` / `MinimapEnemy` sheets. The panel is a **1 m Cube**, not the 10 m `Plane` mesh, because the view reads `localScale.x` as the panel's side in metres — a Plane of scale 10 would show 100 m while the view believes 10 m, and the cells would tile the wrong square. A scene without the actors still draws nothing, with no error.
  - Still open from 61b's Flax behaviour: a flat `Minimap` actor placed in the world (e.g. a wall plane near the map edge). Fog/terrain cells draw as clones of a small flat-quad template, one per *changed* cell, colored via `renderer.material.color` (unexplored dark, explored mid, visible bright, water blue); unit dots are clones of a dot template colored by `my Player`, bright when `me is selected`; the camera footprint is four clones at the `CameraPanX/PanZ` corners (needs 60a's pan focus) or `WorldToScreenPoint` corners of the ground plane. Pool/reuse clones; only visible+explored cells and units need markers.
- [x] 61c — **the click half is done.** `TickMinimapInput` (in `EventRuntime.Minimap.cs`) runs just before the selection tick and ray-casts the pointer when a button goes down or a panel drag is held. A hit on the panel, a cell clone or a dot (`Minimap.IsPanelActor`) is the map's click: `Minimap.PanelClickTarget` turns the hit into the map point it shows — the panel is `side` metres on screen and the map covers `2 × extent` metres, so the hit is scaled about the panel's centre and kept inside the map square — and the camera moves over that point in XZ, keeping its height and rotation. The click is used up (`minimapAtePointer`), so the selection layer (`TickSelectionMouse`) and the right-click order (`TickOrderRightClick`) skip the same frame; without that, clicking the map would clear the selection or order the ground hidden behind the panel. Flax's drag-to-pan is the held-button pan: hold the button on the panel and the view follows the pointer. A manual pan clears `camera follows`, the way `camera free` does, because the follow would put the camera straight back. The panel must lie flat and face up with no rotation for the mapping to hold.
- [x] 61d — **the cheap text mode is done.** `Minimap.TextGrid(MinimapSnapshot)` builds the whole map as text with no actors at all: one character per snapshot cell, rows joined by newlines, `.` for ground never seen, `#` for seen land, `~` for seen water, and a unit's letter where it stands (`@` local, `x` other, `*` selected — a unit wins over the ground under it). `DrawMinimapText` writes that string into a scene-authored `Text` actor called `MinimapText` from the same 0.2 s tick, and only when the string changed, because a write copies it through the native API. `MinimapText 0` turns the mode off. A scene with no `MinimapText` actor is not an error: the lookup happens once and the panel draws alone.

**TerrainMap sub-slice (Flax Task 22 Part B — feeds both the minimap's water cells and the movement gate 13.7/27c-4 keep deferring):**
- [x] 61e (the map and every gate it named) — `Runtime/TerrainMap.cs`: sparse land/water/air cell grid, `mark water around Mouse by 300` (→ 3 m), `CanStep(unit type)` — ground stopped by water, sea by land, air by neither; wired into `BeginOrderMove`/`StepOrderWalk`/`move` as the terrain gate 13.7d and 27c-4 had comments naming. **The water tint now reads these cells:** `Minimap.Build` samples `TerrainMap.KindAt` per panel cell and `Minimap.TintOf` paints water blue — the drawing view that would put those colours on screen is still open (61b). `mark water` needed the registry row, which now exists.

- **Verified (61a/61b):** 12 new harness checks — the snapshot sampling a marked water cell as water while a far cell stays land, water tinting blue and land green, unexplored staying dark over water, remembered water dimmer than visible, no terrain map meaning no water, the 20 m / 32 / 220 defaults, a world-to-panel round trip, cell layout putting cell 0 at the panel's west and north edge, dot colours, the tint hash, the tint converting to an engine colour, the 0.2 s throttle with the three actor names, that never-seen ground is not drawn while seen ground is, and that a small lit patch draws far fewer cells than the grid holds — **455 checks, `ALL OK`**; `SheetSweep`: 69 sheets, 455 action lines, 72 conditions, 0 unset, 0 unknown, 0 unreadable, exit 0. **Not run in Play:** no panel has been authored or watched, so the clones, the colours and the animation are compile-and-arithmetic verified only; the first thing to check in the editor is that the three actors exist with those names and that the panel quad's scale is the side you want.

- Files: new `Minimap.cs`, `TerrainMap.cs` (namespace `Game`, no `Misty.*`); `EventRuntime.Minimap.cs` (bridge: snapshot each tick, clone pool, click ray); action rows in `Actions.cs` + `Parser/WordRegistry.cs`; `GameFiles/MapTest.events` (Misty copy of `Map.events` semantics: one toggle block, cm→m); a `MinimapCell`/`MinimapDot` template actor pair in the acceptance scene.
- Source: `Runtime/Minimap.cs`, `Bridge/MinimapView.cs` (behaviour to re-express, not port), `Runtime/TerrainMap.cs`, `GameFiles/Map.events`, `Bridge/FlaxActions/FlaxActions.Core.cs` (fog reads).
- Acceptance: `MapTest.events` — fog reveals around a moving unit and the minimap cells recolor; a `mark water around Mouse by 3` cell tints blue on the minimap **and** blocks a ground unit's `goto`; clicking the minimap plane pans the camera there; the `Text` variant (if built) prints a grid a human can read.
- Fidelity limit for `README.md`: no screen-space panel exists; the minimap is a world-space object a scene must place, and it is not visible unless the camera can see the plane.

## RTS parity check against `tasks_RTS.md` (2026-12-09)

[`New/tasks_RTS.md`](../New/tasks_RTS.md) is the Flax RTS task list ([RTS support notes](../New/Docs/rts-event-manager-support.md)). Each of its tasks now has a home here, except the ones below — these have **no task in this file**, so nothing will be built unless they are added:

| `tasks_RTS.md` task | State here |
|---|---|
| Task 25 — Enemy AI: brain loop, economy and workers, AI construction, AI production, army (scouting / attack timing / defence), reactive overrides, difficulty and content, game style | **missing.** The biggest gap. Needs a home as its own numbered task. |
| Task 31 — Pathfinding and unit flow at scale (200+ units): flow fields or steering, separation, formation cost | **Partly done.** `Separation` and `WallSteering` are ported and now run through the `move toward …` chase (:2409); a long route still uses the single-agent NavMesh walk (13.7c), `NavRoute` has no caller, and flow fields and formation cost for 200+ units are still missing. |
| Task 32 — Selection feedback: a visible box around selected units and a visible drag rectangle | **missing.** 13.7a ports the hit test and says so: “Misty has no canvas and no ring art, so the selection boxes are not drawn”. |
| Task 19 — RTS `.events` content: StarCraft-, Red Alert- and Homeworld-style example sheets | **missing.** Only the per-slice acceptance sheets (`SelectTest`, `ResourceTest`, `OrderTest`, `ProdTest`, `ResearchTest`, `FogTest`, `CombatTest`, `TwoPlayerTest`) exist. |
| Task 20 — RTS acceptance and polish: the three demos plus cross-game comparison notes | **missing**, and it is the Play-mode pass every RTS slice still needs. |
| Task 29 Part E — command card content | **open in both files.** `tasks_RTS.md` follow-up 5 says the buttons still train nothing and lift nothing; here 13.7d has the gates (`can train`, `queue has room`, `can research`) but no card content. |
| Task 27 Part A — target-pick mode (`aim` / `cancel aim` / `when my aim picks`) | **missing.** Named only as part of 38a. |
| Task 27 Part F — ability content (`Marine.events` stim, `HighTemplar.events` psi storm, `Barracks.events` research, a `bind` card) | **missing.** It needs 38c–38e and 39 first. |

Already matched, for the record: Task 18 (A–H) → 13.7a–g; Task 21 → 13.7c; Task 22 → 57c + 61e; Task 23 → 57c + 13.7c-4; Task 24 → 61; Task 26 → 60; Task 28 → 27c-4; Task 29 Parts A–D and F → 13.7a / 13.7c-4.

### 62. Remaining Flax port backlog (2026-12-11 audit)

**Status: TODO — not started.** Audit of 2026-12-11: inventoried Flax `Source/Game/Runtime/` (119 files), `Bridge/` (~40 files incl. `FlaxActions/*`), `Events/` and `GameFiles/` against `My project/Assets/EventManager/` (+ `Parser/`), and diffed the vocabularies member-by-member (`ActionVerb` in `Actions.cs:5–172`, Misty `TriggerKind` in `TriggerTypes.cs:4–178` vs Flax `Runtime/Triggers.cs:6–148`, Misty `ConditionKind` in `Conditions.cs:5–86` vs Flax `Runtime/Conditions.cs:6–107`). Core/MVP + RTS 13.7a–g, combat weapons/buffs/spells/skills/tech, save/load (§40), objectives (§41), dialogue (§48c-v2), inventory (§§48b/d, 59a–d/f), camera rig (§60) and minimap/terrain (§61) are in. Everything below is what is still missing. Re-read the linked Flax file before each item (see Open notes); several older section headers are stale (e.g. §27c-4 "NOT STARTED" at :1179 — the code landed under 13.7d/40a; §13.7f "PlayerWatch not ported" at :1038 — overtaken by 13.7g at :1053), so verify against code, not headers.

#### 62a — Words that parse/register but do nothing (implementable now)

**Round 1 done 2026-12-11 (damage / aim / health low).** New `DamageTypes.cs` and `CombatHit.cs` (typed hit: `<Type>Resist` + `AllResist`, then armor → shield → health; the attacker's crit, `<Type>Pierce` and `LifeLeech`, with a self-hit getting neither crit nor leech), new `Targeting.cs` (`TargetingSession` / `TargetingManager`), and `EventRuntime.Combat.cs` (verb execution, the click that resolves an aim, the right-click/Escape cancel, `PollHealthLow`). Words: `damage <target> by <n> [<type>]`, `damage area around <spot> by <n> [<type>] [for radius <r>]` (default radius 1.5 m), `aim "<ability>" [at a point|a unit|me] [for <n> seconds]`, `cancel aim`; triggers `AimPicked` / `HealthLow`; condition `my aim is a unit`; reads `my aim x` / `my aim z` / `my aim target`. A hit still sends the victim a `"damage"` message, as Flax does, **marked as already spent**: `Enemy.events` subtracts health on that message (`add -other's damage to my hp`, and `hp` is a tracked spelling of Health), so on the verb's message `other's damage` reads 0 and the health moves once while the victim's effects still run. A victim with no health stat cannot take the hit itself, so its message carries the remainder (after resist, armour and shield) and its own handler takes it. A bullet's own message is unchanged. The other two §38a pieces are in too: a player death is credited to the last actor that hit it (a `damage`/`hurt` message, a bullet's `my shooter` resolving to its owner), which adds one kill and one score and raises `when player <n> kills player <m>`; and a hit that takes health pops a floating number over the victim when `set DamageNumbers to 1` and `DamageNumberLabels` name scene text labels (`DamageNumberLifetime`, `DamageNumberRise` in metres). The aim's click is used up before the selection and the right-click order (`aimAtePointer`, like the minimap's). Checks: harness **698 `ALL OK`** (59 new: resist/pierce math, crit/leech/self-hit, session range, accepts, timeout and cancel, the runtime's unit rule, every parse and classify shape, and the already-spent `damage` message); `SheetSweep` 87 sheets, 584 action lines, 0 unreadable. **Not done in round 1:** death credit and floating damage numbers (the two `Still open` items in the bullet below). **No Play run:** no aim has been clicked and no hit has landed in the editor.

**Round 2 done 2026-12-11 (loot / message patterns / runewords / step sound / tween / self-test).** Ported verbatim where the model is engine-free: `Loot.cs` (+ `Loot.events`), `MessagePattern.cs`, `Tweens.cs`, `SelfTest.cs`. New `EventRuntime.Extras.cs` runs them: `spawn item from "<table>" at <spot>` / `roll "<rarity>" from "<table>"` (weighted row → base + rarity, item level from the dropper's `my Level`, the drop stamped onto the clone), message templates (`when message "damage <amount>" arrives` captures `my amount` / `my DamageTaken` before the body), runeword affixes (`<Skill>Level` accepted by the pool guard when the skill exists, fixed at its `Min` so +1 never grows), `play step sound "<material>"` (the bank comes from `my <Material>Step`, else the global, else `Step`), `tween <thing> position|alpha|scale|color to <target> in <s> [easing …]` + `when tween <thing> ends` (alpha/color write the renderer's material), and the in-game self-test (`expect <condition>`, `pass`, `test "<label>"`, `self test timeout`, `when self test ends`, `TestPassed`/`TestFailed` globals). `Loot.events` is loaded by name at load and hot reload. Checks: harness +31, **736 `ALL OK`**, `SheetSweep` 88 sheets at the time (adds `Loot.events`), 0 unreadable. **No Play run:** no tween has been watched and no drop has been picked up. Still not copied: `SelfTest.events` and its props (task 62i).

- [x] **§38a Damage & aim** — `damage <target> by <n> [<type>]`, `damage area around <spot> by <n> [for radius <r>]` (typed hit, `<Type>Resist`/`AllResist`, then armor/shield/health), `aim "<ability>" [at <thing>]` / `cancel aim`, `when aim picks`, `when <thing> health low`. Source: `Runtime/CombatHit.cs`, `Runtime/DamageTypes.cs`, `Runtime/Targeting.cs`, `Runtime/DamageNumbers.cs`, `Runtime/ActionWords.cs` (parse), `Bridge/FlaxActions/FlaxActions.Spells.cs:363,423` (`DamageArea`/`DamageTarget`, dispatched in `Bridge/FlaxActions/FlaxActions.Execute.cs:600–603`). **Done (code) 2026-12-11** — verbs, `AimPicked`/`HealthLow`, the `my aim …` reads, `my aim is a unit`, the death-credits-a-kill rule and floating damage numbers; see the round-1 note above.
- [x] **§38f Loot tables** — `spawn item from "<table>" at <spot>`, `roll "<rarity>" from "<table>"` (weighted). Source: `Runtime/Loot.cs`, `GameFiles/Loot.events`. **Done 2026-12-11:** `Loot.cs` + `Loot.events` (loaded by name), `spawn item from "<table>" at <spot>` and `roll "<rarity>" from "<table>"`, with the dropper's `my Level` as the item level. See the round-2 note above.
- [x] **§47 in-game SelfTest** — `expect <condition>`, `pass`, `test "<label>"`, `self test timeout <n> seconds`, `when self test ends`. Source: `Runtime/SelfTest.cs`, `GameFiles/SelfTest.events` (+ `_Coin`/`_Dummy`). **Done 2026-12-11:** `SelfTest.cs` + `ExpectNode`/`expect` parse, `PassNode`/`TestNode`/`TimeoutNode` execution, case discovery per sheet, the timeout and the `when self test ends` edge. See the round-2 note above. The Flax `SelfTest.events` content and its props are still task 62i.
- [x] **§33 general tween** — `tween <thing> to <x> <y> <z> over <s> [easing …]` (position/alpha/scale/color) + `when tween <thing> ends`. Source: `Runtime/Tweens.cs`. **Done 2026-12-11:** `Tweens.cs` ported, `tween` parses all four properties with `in <s>` and every easing, and `when tween <thing> ends` raises on the tweened actor's sheet. Alpha and colour write the renderer's material; an actor with no renderer warns once.
- [x] **Message patterns** — `when message "damage <amount>" arrives` capturing the number into `my amount` / `my DamageTaken`. Source: `Runtime/MessagePattern.cs`, Flax `TriggerDescriptor.MessagePattern`. **Done 2026-12-11:** `MessagePattern.cs` ported; a templated name matches as a pattern, `TriggerDescriptor.MessagePattern` marks it, and the numbers land on the receiving sheet as `my <slot>` and `my DamageTaken` before the body runs.
- [x] **Runeword affixes** — a rolled affix that grants a skill level (`<Skill>Level` written on equip, removed on unequip`). Source: Flax `Runtime/Items.cs` Task 56. **Done 2026-12-11:** `ItemStats.CanonicalSkillLevel` accepts `<Skill>Level` when the skill exists, the pool guard lets it through, and the value is the affix's fixed `Min` so a runeword's +1 never grows. The rows in `GameFiles/AffixData.events` roll now.
- [x] **`play step sound …`** — **Done 2026-12-11:** the node has a runtime case; the material's bank comes from `my <Material>Step` / the global, falling back to `<Material>StepSound`, `StepSound<Material>` and `Step`, and a missing one warns once with that convention. Source: `Runtime/EventRuntime.cs:4594` (`ExecutePlayStepSound`), `Runtime/Sounds.cs`, `Bridge/FlaxActions/FlaxActions.Audio.cs:264` (`PlayStepSound`), authored material→clip map in `Bridge/EventSheet.cs` (`StepSoundMap`, synced in `Bridge/EventsManager.cs:582,606`).

- [x] **`wait random <a> to <b> seconds`** — **Done 2026-12-11 (enemy-actions fix):** `Actions.Parse` keeps the range as a `RandomRangeValue` in the new `ActionSpec.WaitNode` and the wait execution rolls it fresh each run (`ValueEvaluator.Evaluate(..., null)`), as Flax `TryReadWaitSeconds` does; the registry wait row names the shape. Before this the shape read as a plain `wait` of 0 seconds. Source: `Runtime/EventRuntime.cs:4733–4753`; used by Flax `GameFiles/Guard.events:14` and 7 sibling sheets, now exercised by the ported `GameFiles/GuardTest.events`.
- [x] **`my state` read** — **Done 2026-12-11 (enemy-actions fix):** `EventContext.ReadMy` answers `state` with the sheet's live `CurrentState` (`"default"` when unset), mirroring Flax `Runtime/EventRuntime.cs:79–83`, so mid-block re-checks after a `wait` (`my state is "retreat"`, as throughout Flax `GameFiles/Boss.events`) read the live state instead of an unset local; the `state` variable name is shadowed by this read, as in Flax. Enables the ported `GameFiles/GuardTest.events` + `GameFiles/CivilianTest.events` (flee-on-damage); scene/Play run still §57. Checks: harness +7 (`ALL OK`), `SheetSweep` 90 sheets, 0 unreadable. **No Play run.**

#### 62b — Missing triggers (no Misty classifier; several still promised in `WordRegistry.cs`)

Flax refs below are under `New/EventManager/EventManager/Source/Game/`; classify in Flax `Runtime/Triggers.cs`, raise/poll in `Runtime/EventRuntime.cs` + `Bridge/`.

- [x] `when wheel scrolls up` / `when wheel scrolls down` (`WheelScrollUp/Down`) — **Done 2026-12-11:** two kinds appended to `TriggerKind`, classified before the click shapes (`Triggers.cs`), and a per-frame poll of `Input.mouseScrollDelta` in `EventRuntime.cs` (`> 0.0001` up, `< -0.0001` down). It is a global trigger with no actor, and it does not consume the delta: the free camera still zooms on the same notch. Checks: harness +3, **739 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no wheel notch has been watched firing a sheet. Source: `Runtime/Triggers.cs:245` (classify), `Bridge/EventsManager.cs:1398` (raise `WheelScrollUp`).
- [x] `when me overlaps <thing>` (`Overlaps`, registry row 26) — **Done 2026-12-11:** new `TriggerKind.Overlaps`, classified for `me overlaps <thing>` and `me overlaps <thing> by <d>`, and a polled enter edge in `EventRuntime.cs` on the 3-D distance (default 0.5 m, `by <d>` overrides) so a body flying over another does not overlap it, where the 2-D `touches` test counts it. The overlapped actor rides along as `other`, and the push now carries the trigger's own kind instead of always `Touches`. Checks: harness +3, **742 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no overlap has been watched firing a sheet. Source: `Runtime/Triggers.cs:854` (classify), `Runtime/EventRuntime.cs:4784` (distance poll, `PollOverlaps` at :548), contact push in `Bridge/EventsManager.cs:125,218`.
- [x] `when <thing> is middle-clicked` (`MiddleClicked`) — **Done 2026-12-11:** new `TriggerKind.MiddleClicked`, classified beside the right-click shape and polled on `Input.GetKeyDown(KeyCode.Mouse2)` with the same pick test, so the named actor under the pointer must be hit. The registry has a row. Checks: harness +2, **744 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no middle click has been watched firing a sheet. Source: `Runtime/Triggers.cs:589,630` (classify), `Bridge/EventsManager.cs:1492` (`HandleMouseClick(..., MiddleClicked, ...)`), match in `Runtime/EventRuntime.cs:3089`.
- [x] `when <var> becomes not <value>` (`WatchBecomesNot`, registry row 50) — **Done 2026-12-11:** new `TriggerKind.VarBecomesNot`, classified before the plain `becomes` shape (or `not` would be read as the target), with the same owner/name/threshold fields. The poll is the mirror of `becomes`: it fires on the tick the value leaves the target, and its first tick only records the baseline. Both edges now go through one public `EventRuntime.BecomesFires` helper so the rule is tested directly. The registry row explains both edges. Checks: harness +5, **749 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no edge has been watched firing a sheet. Source: `Runtime/Triggers.cs:977–979` (classify), `Runtime/EventRuntime.cs:4789` (poll).
- [x] `when <building> lifts off` / `when <building> lands` (`LiftOff`/`Lands`, registry rows 95–96) — **Done 2026-12-11:** new `TriggerKind.LiftOff` / `TriggerKind.Lands`, both classified as `when <building> lifts off` / `when <building> lands` with `me` for the acting sheet. The two verbs raise the edges with `RaisePushAll`, so the sheet that usually reads them (a HUD or a rival) hears them; the signal carries the building template in `Name` and the actor in `Other`, and a match accepts the template name or the actor's own name. `when me …` requires the sheet's own actor. A refused landing raises nothing here: it stays up and raises `when path blocked` with the name `land`, as before. The registry has a `lands` row. Checks: harness +2, **751 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no building has been lifted or landed in the editor to watch a sheet fire. Source: `Runtime/Triggers.cs:405–417` (classify both, incl. `when me …`), raised in `Runtime/LiftOff.cs:156,207`.
- [x] `when <building> is destroyed` (`BuildingDestroyed`, registry row 102) — **Done 2026-12-11:** new `TriggerKind.BuildingDestroyed`, classified as `when <building> is destroyed` (and `when me is destroyed`), matched by template name, actor name or `me`, on the same push path as `lifts off` / `lands`. `ApplyTypedDamage` calls `DestroyBuildingAtDeath` when a hit takes a victim's health to 0 and its sheet wrote `my Building`, and so do the three sheet-write sites: `set Health to 0`, `add -n to Health` and `set MaxHealth` lowered onto the current health now answer the same edge, because `HealthManager.Set` / `Add` return `TookLastPoint` (health above 0, now 0) instead of nothing. A second write on a body already at 0 raises nothing. `DestroyBuildingAtDeath` now answers whether it removed the actor, and a sheet that killed its own actor with that line stops its block there (the statement returns true, the run stops as a `wait` does), so no later line touches the removed body. **The raise:** it drops a remembered lift-off (`RemoveLiftState`), raises the edge for every sheet, then runs `cancel build`'s tidy-up — construction progress, both queues, grid cells, selection, spawned root — and destroys the actor. `cancel build` still raises nothing, so a cancelled site and a killed building stay different news, and a unit's death is not this edge. The registry has a row. Checks: harness +1, **752 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no building has been killed in the editor to watch the edge fire or the actor go. Source: `Runtime/Triggers.cs:397` (classify), raised only for placed buildings in `Bridge/FlaxActions/FlaxActions.Execute.cs:557–568`; rule noted in `Runtime/ConstructionManager.cs:128`.
- [x] `when anim "<name>" hits "<marker>"` — **Done 2026-12-11 (authored marker time, not engine events):** Misty's Animator exposes no Animation Events, so the marker's moment comes from the play: `play anim "Attack" length 1 hits "impact" at 60%` writes the marker name and its percentage (`ActionSpec.Marker` / `MarkerPercent` / `HasMarker`), the play state keeps them, and `PollAnimHits` fires once per play when the play passes that percentage — the same timing `reaches <n>%` already uses. A play that wrote no marker, or no `length`, warns once with the exact line to write. The rule sits in the public `EventRuntime.MarkerReached`, so the harness tests the timing without an Animator. Registry rows for the trigger, `play anim` and `loop anim` are true now. Checks: harness +4, **756 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no clip has been played to watch a marker fire. Source: `Runtime/Triggers.cs` (`AnimMarker`), `Bridge/MarkerAnimEvent.cs`.
- [x] Task 32 triggers: `when <thing> text changes` (§32c-1 `TextChanged`, poll `InputField.text`), `when <thing> is focused` / `loses focus` (§32a-2), `when <thing> submits` (§32c-4 `Submitted`) — **Done 2026-12-11:** four new kinds (`TextChanged`, `FieldFocused`, `FieldLostFocus`, `FieldSubmitted`), classified as `when <thing> text changes` / `when text of <thing> changes` / `when <thing> is focused` / `when <thing> loses focus` / `when <thing> submits`, ahead of the generic `<var> changes` and `is` shapes. All four poll an `InputField` on the named actor or a child of it. Text reads `field.text` and keeps the last value, so the first tick is only the baseline. Focus is the UI selection (`EventSystem.current.currentSelectedGameObject`), the engine's only focus read, and `loses focus` is its losing edge. Submit is `Input.GetKeyDown(KeyCode.Return)` while the field holds the selection, because `onEndEdit` also fires on a focus loss. The registry's four rows now describe the code. Checks: harness +2, **758 `ALL OK`**; `SheetSweep` 90 sheets, 0 unreadable. **No Play run:** no field has been typed into or submitted in the editor. Source: `Runtime/Triggers.cs` (`TextChanged`/`Focused`/`LostFocus`/`Submitted` kinds + classify), text poll in `Bridge/EventsManager.cs:1956` (`UpdateTextControls`), UI words in `Bridge/FlaxActions/FlaxActions.Ui.cs`.

#### 62c — Missing conditions (no `ConditionKind` member; fall through to generic/`Unknown` = silent false)

Flax parse+evaluate live in `Runtime/Conditions.cs` (kinds at :6–107); actor-side reads go through `Runtime/EventWorld.cs` (`IEventWorld`) implemented by `Bridge/FlaxWorld.cs`.

- [x] **UI (§32b):** `TextIs` (`text of <thing> is <value>` / `is not`), `ProgressIs`, `SliderIs`, `ButtonDisabled` (`<thing> is disabled`), `Focused` (`<thing> is focused`) — **done 2026-12-11.** All five parse before the generic `is` branch, each with the `is not` form; the three value shapes (text, progress, slider) do not catch `is higher than …`. Reads go through new `EventRuntime` helpers on the named actor or a child: `TextOf` (Text, else InputField), `ProgressOf` (`Image.fillAmount`, a write above 1 read as a percentage), `SliderOf` (`Slider.value`), `ButtonDisabled` (`Button.interactable`, a missing Button reads disabled as Flax's world answered) and `UiFocused` (the UI selection, or an InputField on the thing, the same read the `is focused` trigger uses). Harness: the five parses, their negations, the comparison that must not be caught, and the empty-scene answers. No Play run: no widget was read in the editor. Source: `Runtime/Conditions.cs` (kinds at the end, parse/eval), `Runtime/OrderManager.cs` not touched.
- [x] **Button conditions:** `<thing> is pressed` / `is released` as conditions (Flax `ButtonPressed`/`ButtonReleased` condition kinds; Misty has the *triggers* from 32c-2 only) — **done 2026-12-11.** New `ButtonPressState` holds the per-button down state: one click marks the button down for that frame, so `is pressed` answers the click frame and `is released` the frame after — the same one-frame edge the triggers raise. `BroadcastButtonClick` marks it, `EventRuntime.UiButtonPressed` reads it, and the two new kinds parse before the key branch; a word that names a key (`E is pressed`) stays the key read. Both have an `is not` form. Harness: the state's frames, a gap between clicks, the null key, both parses and the `E is pressed` case, and the empty-scene answers. No Play run: no button was clicked in the editor. Source: `Runtime/Conditions.cs` (kinds), `Runtime/EventRuntime.cs`, `ButtonPressState.cs`.
- [x] **Production:** `<building> is under construction` (`UnderConstruction`, registry row 181), `me is idle/producing` (`ProductionIdle`/`ProductionProducing`), `me has build queue` / `me has no build queue` (`HasBuildQueue`, row 189) — **done 2026-12-11.** All parse before the generic `is`/`has` branches, with the `is not` form; the subject is `me`/`my` or a building name, and a two-word `my …` subject stays a variable comparison so `my state is idle` still reads the variable. Reads go through `EventRuntime.Construction` / `EventRuntime.Production` (`IsUnderConstruction`, `IsIdle`, `HasQueue`). Harness: the two parse families, the no-runtime answer and the manager answers (a plain object key — the engine's `Object.Equals` calls native code, so the harness cannot fabricate a `GameObject`). No Play run. Source: `Runtime/ConstructionManager.cs` (`IsUnderConstruction`), `Runtime/ProductionManager.cs` (`HasBuildQueue`/`QueueCount`/`ProductionIdle` answers). (`queue count is <n>` / `my queue count` read the mirror — keep them working through one path, per 13.7c-3 rule.)
- [x] `particle "<name>" is playing` (`ParticlePlaying`, registry row 165) — **done 2026-12-11.** Parses before the generic `<var> is <value>` branch, with `is not playing`; evaluates through the new `EventRuntime.ParticlePlaying`, the same find `play particle` and `when particle … ends` use (a ParticleSystem named on the actor, else a scene actor of that name holding one). Harness: parse, the negated form, that `smoke is playing` stays a comparison, and both answers with no runtime. No Play run. Source: `Runtime/Conditions.cs:43,409,1017–1018`, world seam `Runtime/EventWorld.cs:81` (`IsParticlePlaying`), impl `Bridge/FlaxWorld.cs:213`.
- [x] `my type is <name>` as a real kind (`MyTypeIs`) — **done 2026-12-11.** Parses before the generic comparison, with `my type is not <name>`; only one name token, so `my type is higher than 3` stays a comparison. Reads `EnemyTypes.TypeOf`, which checks both spellings (`my Type` from `enemy type`, `my type` from a sheet's own write) and compares without case. A sheet with no type answers false, so a scene that skipped `enemy type` matches nothing. Harness: the two parses, the string form, the comparison that must not be caught, the empty-sheet answers and the written-type match. No Play run. Source: `Runtime/Conditions.cs` (`MyTypeIs`), stats in `Runtime/EnemyTypes.cs`.
- [x] `me is melee` / `me is ranged` (`AttackTypeIs`, registry row 191) — **done 2026-12-11.** Parses inside the `me is <state>` block after the unit type, with `me is not melee` / `is not ranged`. Evaluates through `OrderManager.IsRanged`, the same read the ranged 3 m default uses, so a sheet that never wrote `my attack type` is melee. No `AttackTypes` table was needed. Harness: the parse, the negation, a melee default and a ranged sheet. No Play run. Source: `Runtime/Conditions.cs` (`AttackTypeIs`), `Runtime/OrderManager.cs`.
- [x] `player <n> exists` / `player <n> has tag "…"` (`PlayerExists`/`PlayerHasTag`) and `all players dead` *as a condition* — **done 2026-12-11.** `player <n> exists` no longer goes through the generic `exists` branch, which passed the literal `player 1` to `GameObject.Find` while scenes name that actor `Player1`; it asks the player slot (`EventRuntime.PlayerActor(n)`, the binding `send message … to player n` uses), with `player <n> does not exist` and `player <n> has no tag` as the negated forms. `all players dead` reads `AllJoinedPlayersDead` (now `internal`), the same rule the trigger raises from, so the two cannot disagree. Harness: the two parse families and their negations, `all players dead` with no joined slot is false, and the empty-scene answers. No Play run. Source: `Runtime/Conditions.cs:91–96` (kinds), `Runtime/Players.cs`.

The registry rows for every shape still open above now say "not shipped yet (62c)", so no row promises code that does not exist.

#### 62d — Task 32 remainder (UI extras)

**Closed (code) 2026-12-13:** 32a-2 focus and 32a-3 navigate landed; 32b and 32c-1/32c-4 were already done in 62c/62b. What remains here is Play verification, which 62i tracks. Done earlier: 32.0, 32a-1 groups, 32c-2 button pressed/released, 32c-3 row clicks (Play acceptance for row clicks still open, :1376).

- [x] **32a-2 Focus (logical model):** **Done (code) 2026-12-13.** `focus <thing>` / `unfocus <thing>` are real verbs (`ActionVerb.Focus`/`Unfocus`, parsed like every other thing so `nearest Button` works). New engine-free `UiFocus.cs` holds the one logical focus name: `Focus` / `Unfocus` / `IsFocused` / `SelectionMoved` / `Clear`, compared without case, and `unfocus` clears only the actor that holds it. The runtime (`EventRuntime.Ui.cs`) writes it, and when the actor (or a child) holds an Input Field, Button or Slider, the same line takes the engine's **real** selection through `EventSystem.SetSelectedGameObject`, so typing and keyboard navigation work on it; `unfocus` clears that selection only when it belongs to the actor. `TickUiFocus` drops the logical name when the engine's selection **moves** to another actor, so a click cannot leave two controls focused — a selection that was already there when `focus` ran does not count, which is what keeps `focus PausePanel` (an actor with no selectable control) from being cleared on the next tick (`UiFocus.SelectionWhenFocused` remembers it; the harness pins all four cases). The two trigger kinds and the condition already existed (62b/62c) and now answer this name first, so `when <thing> is focused` / `loses focus` fire for an actor the engine cannot select at all. Registry rows for both verbs, both triggers and the condition rewritten. **Not the Flax `Control.Focus()`:** Misty still has no per-control focus read (`Control.IsFocused`) and no `ActivateInputField`, so a control that is not selectable is focused logically only — that half stays in 62h. Checks: harness +23, **1059 `ALL OK`**; `SheetSweep` 108 sheets, 0 unreadable. **No Play run:** no control has been focused in the editor. The shipped words are exercised by `GameFiles/FocusTest.events` (with 32a-3).
  - **Deviation:** Flax's `SetControlFocus` also activated the UIControl (`ui.IsActive = true`); this port does not force an actor active, because in Misty a panel is an ordinary actor whose visibility is the scene's business.
- [x] **32a-3 Navigate:** **Done (code) 2026-12-13.** `FocusNavigation.cs` is the Flax file ported verbatim (`FocusDirection`, `FocusCandidate`, `ParseDirection`/`DirectionName`, `First`, `Choose`, `Gap`), engine-free and harness-checked. New `EventRuntime.Focus.cs` builds the screen boxes and steps: `navigate up|down|left|right` is a real verb (`ActionVerb.Navigate`, `spec.Dir`), and the chosen actor goes through `FocusActor`, the same write `focus` uses, so a selectable control takes the engine's selection. Focusable = an active actor (or a child) with an Input Field, Button or Slider — Flax's `AutoFocus` flag has no counterpart. With nothing focused the step takes the topmost then leftmost control; nothing in that direction uses the press and keeps the focus; no camera or nothing focusable warns once. Registry's four placeholder rows became one accurate row. **Deviation, in the file's header:** (1) no per-frame poll — Misty has no action map, so a sheet calls the step (`when Up is pressed` → `navigate up`); (2) the box is the actor's projected centre plus its half scale along the camera's right/up axes, because a Misty UI control has no layout rectangle. **Acceptance sheet:** `GameFiles/FocusTest.events` is the SheetSweep coverage for both focus slices — `focus NameBox` / `focus PlayButton` / `unfocus PlayButton`, all four `navigate` steps, `when NameBox is focused`, `when NameBox loses focus`, `when PlayButton is focused` / `loses focus`, and the `Volume is focused` / `NameBox is not focused` conditions. It runs in `Assets/Scenes/FocusTest.scene` (listed in `ProjectSettings/BuildSettings.json`): a MainCamera, a World Space Canvas, and the four controls — NameBox with an Input Field, PlayButton and BackButton as Buttons, Volume as a Slider. Every control carries its own small EventSheet (`FocusNameBox`, `FocusPlayButton`, `FocusBackButton`, `FocusVolume`: each reacts to its own focus and never repeats an arrow trigger or a `navigate` step). The arrow keys and the four `navigate` lines are `FocusTest`, on the Canvas alone, because a copy on each control would step the focus once per control per press. The controls are laid out so every direction has a target (NameBox top; Play left of Volume; Back under Play). Their Transforms carry matching world positions and scales, because the runtime ranks by `Camera.WorldToScreenPoint(transform.position)` and `navigate` cannot read a Rect Transform (no C# API for it). Checks: harness +9, **1068 `ALL OK`**; `SheetSweep` 112 sheets, 761 action lines, 154 conditions, 0 unreadable. **No Play run:** no menu has been navigated in the editor.
- [x] **32b widget conditions** — done in 62c (`TextIs`, `ProgressIs`, `SliderIs`, `ButtonDisabled`, `Focused`, `ButtonPressed`/`ButtonReleased`). Source: `Runtime/EventWorld.cs:69–77`, `Bridge/FlaxWorld.cs`, `Runtime/Conditions.cs:1019–1066`.
- [x] **32c-1 Text changes** and **32c-4 Submit** — done in 62b (`TextChanged`, `FieldSubmitted`). The Play check that `InputField.onEndEdit` fires is part of 62i's Play debt. Source: `Bridge/EventsManager.cs:1956` (`UpdateTextControls` poll), `Bridge/FlaxActions/FlaxActions.Ui.cs`.

#### 62e — Animator parameters (§58) and animation leftovers

**No Flax equivalent for the parameter verbs** — verified 2026-12-11: no `SetFloat`/`SetBool`/`SetInteger`/`SetTrigger`/`GetFloat` anywhere under Flax `Source/Game/`; §58 is new port design on top of Misty's `Animator.Set*` API (§58 text at :2186–2206). Flax anim words themselves live in `Runtime/AnimPlayback.cs` + `Bridge/FlaxActions/FlaxActions.Anim.cs` (port those shapes' semantics; params are additive).

- [x] **58a Parameter verbs:** **Done 2026-12-13.** `set anim float "<name>" to <n>`, `set anim integer "<name>" to <n>`, `set anim bool "<name>" to on|off` and `set anim trigger "<name>"` parse (new `ActionVerb.SetAnimParam` + `ActionSpec.ParamKind`/`HasBool`/`BoolValue`; `EventParser.ParseSet` routes them to a `RawActionNode`) and run (`EventRuntime.WriteAnimParam` → `Animator.Set*` on the sheet's own actor). One verb with a kind field instead of four verbs. A parameter the controller does not have warns once instead of throwing. Registry rows added; the stale `set anim speed` row corrected. Harness +17 checks, **1032 `ALL OK`**; `SheetSweep` 107 sheets, 0 unreadable. **No Play run:** no controller authors a parameter yet.
- [x] **58b Parameter read:** **Done 2026-12-13.** `my anim "<name>" is <value>` / `other anim …` / `<actor> anim …`, with `is not`, as `ConditionKind.AnimIs`. The wanted value picks the first read (`on`/`off` asks the bool), then float, bool and integer are tried; every native call is caught, so the unknown-parameter throw (§58 note) warns once and reads as not matching. Engine-free rules in new `AnimParams.cs` (`KindOfWord`, `WantsBoolean`, `Same`) are harness-checked; the Animator read itself is unverified in Play. A comparison (`is higher than`) is not this shape.
- [x] **58c Discovery:** **Done 2026-12-13 as a project-wide check, because no per-actor link exists.** New `Parser/AnimParamCheck.cs` collects the names a sheet writes and reads and compares them with the `"parameters"` of every `.controller` under `Assets/anim`. `EventManager` warns once per sheet+name on load and hot reload; `SheetSweep` reports `anim parameter "X" -> in no controller under Assets/anim` and fails. **Limit, stated in both places:** a name passes when *any* controller declares it, since the C# `Animator` cannot name its controller and every shipped scene has `controller: null`. With no parameter declared anywhere, the sweep/runtime say so once instead of one warning per name; the shipped project now has declarations (`Assets/anim/AnimParamTest.controller`), so the per-name path runs. Verified end to end twice: with only `Speed` declared the sweep reported the other three names and exited 1, and with `AnimLayer` temporarily misspelt it reported `AnimLayer` with `AnimLayerX` as the near miss — both files restored. Harness +9, **1041 `ALL OK`**; sweep 107 sheets, 0 unknown anim params, 0 unreadable.
- [x] **58d Acceptance sheet:** **Done (authored) 2026-12-13.** `GameFiles/AnimParamTest.events` plus `Assets/anim/AnimParamTest.controller` (declares `Speed` Float, `Grounded` Bool, `AnimLayer` Int, `Attack` Trigger; a `Speed` blend tree, an `Attack` trigger transition, `Grounded` transitions) and `Assets/Scenes/AnimParamTest.scene` with a `Dragon` actor carrying that controller and the sheet. **Open:** Play — the actor is a cube, so the parameters and states run but no skin is drawn.
- [x] **58e `set anim speed to <n>`:** **closed as a decision 2026-12-13 — stays unsupported** (no `Animator.speed`; mapping it onto a parameter would guess a controller layout). The registry row now says so and points at `set anim float "speed" to <n>`. Still open for engine reasons: `stop anim` / `set root motion` (§30, :1225 — no `Animator.Stop`/root-motion members in the preview). Source: `Bridge/FlaxActions/FlaxActions.Anim.cs`, `Runtime/AnimPlayback.cs`, `Runtime/RootMotion.cs`. **Reopened and landed 2026-12-15:** the current build has `Animator.speed`/`applyRootMotion` (and legacy `Animation.speed`), so `set anim speed`, `stop anim`, and `set root motion on/off` all run; see §30. The `set anim float "speed"` parameter form still works as a distinct word.
- [x] §30 anim triggers stay timer-*approximated* — **closed as a decision 2026-12-13, no code change needed.** `when anim "<name>" ends`/`reaches <n>%` need the sheet-supplied `length <s>`; `starts` is a play-push, and `hits "<marker>"` times the authored `hits "…" at <n>%` on the play. Audited so that nothing claims engine-state timing: the four `TriggerKind` comments (`TriggerTypes.cs`), the classifier comment (`Triggers.cs`), the marker field, the four registry rows (`WordRegistry.cs:63–66`, plus `play anim`/`loop anim`), `README.md` ("No animation events") and `misty-eventmanager-porting.md` all say timer. The three comments that still described a clip's Animation Event track were corrected; §30's own checkbox now says the same. Harness and `SheetSweep` unchanged and green. Real engine-state timing stays in 62h. **Superseded 2026-12-15:** with `GetCurrentAnimatorStateInfo` in the build, `ends`/`reaches`/`hits` now poll engine normalized progress (timer fallback kept; legacy clips still need `length <s>`), and the registry/TriggerKind comments say so. Source: `Runtime/Triggers.cs` (`AnimStart`/`AnimEnd`/`AnimReaches`), `Runtime/AnimPlayback.cs`, `Bridge/FlaxActions/FlaxActions.Anim.cs`.

#### 62f — Whole Flax subsystems with no Misty counterpart

Runtime files under `Source/Game/Runtime/` with no Misty file and no folded equivalent (verify each by re-reading before scheduling):

- [x] **First-person look (§60 leftover, Flax `Task_FPS` Phase 1):** **Done (code) 2026-12-13.** `MouseLook.cs` is the source file ported whole — yaw wraps, pitch clamps at ±89°, the mouse delta scales by `LookSensitivity` (0.12° a pixel by default) and `LookInvertX` / `LookInvertY`; a zero or negative sensitivity falls back to the default, and a still mouse is exactly a no-op. `CameraState` gained the source's first-person slot: a `FirstPerson` position source with the subject and the look angles, `EnterFirstPerson` (wraps yaw, clamps pitch, releases the follow / snap / aim), `SetLook`, `EndFirstPerson`, one `ForgetDead` slot and `Release`; `FreeOwns` is false while it is on. New `EventSheet.FirstPerson` flag (copied into `SheetInstance` at register) marks the one player per scene. New `EventRuntime.FirstPerson.cs` runs before `TickCamera`: it finds the flagged sheet, switches free-pan off, steps the look from `Input.mouseDelta` (Misty's Y grows up, so it passes -Y and `MouseLook` keeps the source's convention), writes yaw on the body and pitch on the player's own `Camera` child, warns once when a second sheet is also ticked and once when the player has no camera. The follow, snap, free-pan and shake rigs keep quiet while a first-person player owns the view. **Deviations:** no pointer-recentre delta is dropped, because `CursorView` is not ported (the `lock cursor` / `unlock cursor` words are); a sheet that wants the pointer captured writes them. **Acceptance:** `GameFiles/FPSLookTest.events` (sensitivity and invert writes, `lock` / `unlock cursor`, `set my MoveRelative to 1`, WASD move, `toggle crouch`) runs in `Assets/Scenes/FPSLookTest.scene` (Directional Light, Ground, `Game`, a capsule `Player` whose EventSheet is ticked First Person, and its `Player Camera` child at 0.6 m), listed in `ProjectSettings/BuildSettings.json`. Harness +20 (**1094 `ALL OK`**); `SheetSweep` 115 sheets, 797 action lines, 0 unreadable. **No Play run:** the look has never been used with a mouse in the editor, so its feel and the camera child's height are unchecked on screen. Source: `Runtime/MouseLook.cs`, `Runtime/CameraState.cs`, `Bridge/EventsManager.cs:1158` (`UpdateFirstPersonCamera`).
- [x] **Augs (Flax `Task_FPS` Phase 2):** **Done (code) 2026-12-13.** `AugManager.cs` is `Runtime/AugManager.cs` ported whole: the variable convention (`Aug_<Name>` level, `_Active`, `_Cooldown`, `_Drain`, `_Speed`, `_Hide`; `AugEnergy` / `AugEnergyMax` / `AugEnergyRegen`; `Praxis`), the 100 / 10 / 4 / 10 defaults, the 10-energy activation floor, the per-aug drain, the refill with nothing on, the exhaustion switch-off, the cooldown tick with its `Ready` report, the speed product clamped to 0.1–10, `TrySpendPraxis` / `TryUnlock` (a refused price leaves the level alone) and the names-only discovery, so no aug name is written in C#. New `EventRuntime.Augs.cs` is the source's `StepAugs` / `ApplyAugLook`: one manager per actor, ticked from `Tick` after the stamina (so a sheet needs no drain loop), `_Speed` multiplied into `PaceSpeedFactor` (crouch × sprint × augs), `_Hide` switching the actor's `Renderer` components off and back on, and destroyed actors dropped from both tables. **Deviation:** the source hid a body by draw pass (`DrawModes = None`); this engine has no draw passes, so renderers are disabled and their prior state remembered. **Name trap, kept from the source:** the suffix test ignores case, so `Aug_Speed` ends in `_Speed` and is read as a knob, never a level — the sheet's speed aug is called `Aug_Haste` for that reason, and the class doc says so. **Acceptance:** `GameFiles/Player_Augs.events` (12 Praxis, Cloak with `_Hide` and a 12/s drain, Haste on the sheet's `my Pace` route, Legs on the bridge's `_Speed` route, Jump raising `my JumpPower`; keys 1–5 buy, F/G/H toggle; Flax's centimetres are metres here — 2.4 m/s walk, 3.5 m/s jump). Harness +40 (**1134 `ALL OK`**); `SheetSweep` 116 sheets, 809 action lines, 0 unreadable. **No Play run:** no aug has been switched on in the editor, so the cloak's look and the speed multiplier are unchecked on screen. Source: `Runtime/AugManager.cs`, `Bridge/FlaxActions/FlaxActions.Aug.cs`, `GameFiles/Player_Augs.events`.
- [x] **Stealth (Flax `Task_FPS` Phase 3 Parts A and C):** **Done (code) 2026-12-13.** `StealthSystem.cs` is `Runtime/StealthSystem.cs` ported whole: the 0.35 shadow and 0.7 crouch factors (each clamped to 0..1, so a typo cannot widen a sight line), `SightRadius`, the `InShadow` circle test with its edge-inclusive rule, and `ZoneDistance`. The default shadow radius is <b>1.5 m</b> (Flax's 150 cm), because this port counts metres. `Awareness.cs` is `Runtime/AwarenessRegistry.cs` ported whole: the four mode ranks plus `down`, `RankOf` / `ModeOf`, `ReportSighting` / `Tick` (30 s memory, 0 keeps forever, a backwards clock never ages negative), `Forget`, and the zone table where a lower report never lowers a zone. New `EventRuntime.Stealth.cs` is the source's `AwarenessRegistry` bridge: it reads each opted-in guard's `my mode` / `my Zone`, reports the sighting while any guard is alarmed or hostile, writes the globals `LastKnownPlayerX/Y/Z`, `LastKnownPlayerAge`, `ZoneAlert` and `ZoneAlert_<Zone>`, moves the beacon actor to the sighting (so a sheet says `goto LastKnown`), and writes the player's `my InShadow` and each guard's `my SightDistance` from a base cached once. **Deviations:** the source was a scene component with inspector fields; this port has no component, so the switch is a `Stealth Aware` tick box on the EventSheet (copied into `SheetInstance` at register) and the settings are globals — `StealthMemorySeconds`, `StealthShadowTag`, `StealthShadowFactor`, `StealthCrouchFactor`, `StealthShadowRadius`, `StealthDefaultSight` (9 m) and `StealthPoint` (`LastKnown`). The beacon is found by name, so it needs no assigned actor field. **Acceptance:** `GameFiles/StealthTest.events` (settings on the scene start, C crouch / V stand, prints on `my InShadow` and on each `ZoneAlert` level) for the player, and `GameFiles/StealthGuard.events` (normal / suspicious / alarmed / hostile, a `shout` broadcast, `goto LastKnown`, the takedown message) for a guard with the tick box on. Harness +26 (**1160 `ALL OK`**); `SheetSweep` 118 sheets, 824 action lines, 0 unreadable. **No Play run:** no guard has walked a shadow or a sighting in the editor, so the narrowing is unchecked on screen. Source: `Runtime/StealthSystem.cs`, `Runtime/AwarenessRegistry.cs`, `Bridge/AwarenessRegistry.cs`, `GameFiles/Player_Stealth_fps.events`, `GameFiles/Guard_fps.events`.
- [x] **Security cone (Flax `Task_FPS` Phase 5 Part C):** **Done (code) 2026-12-13.** `SecurityCone.cs` is `Runtime/SecurityCone.cs` ported whole: the 70° × 9 m default cone (Flax's 900 cm), the 2.5 s fill / 4 s drain, the 0..100 meter with its zero-tick and zero-time rules, the clamp, and `Seen` = cone AND clear wall, so a scene with no physics still has a working cone. **Metres:** the range is 9 m and the watch height is 0.9 m where Flax used 900 cm and 90 cm. New `EventRuntime.Security.cs` is `Bridge/SecurityCamera.cs`: **no scene component**, so the switch is a `Security Camera` tick box on the EventSheet (copied into `SheetInstance` at register) and every number is the lens actor's own local — `my CameraFOV`, `my CameraRange`, `my CameraFillSeconds`, `my CameraDrainSeconds`, `my CameraTargetHeight`, `my CameraWalls` (1 = a wall blocks the sight, the default) and `my CameraMeter` (empty = the shared `CameraDetection`). Each tick it measures the cone around the actor's own forward from the nearest player's chest, asks the world for the wall (`World.CanSee`), steps the meter on the same scaled clock as every other tick and writes the global only when the number moved, so a camera that watches nothing does not wake a `changes` block sixty times a second. `CamerasLive` at 0 stops every camera seeing and drains what it had; unset counts as live. **Acceptance:** `GameFiles/SecurityConeTest.events` (the lens's numbers, Q/E pan, keys 1/2 to give the lens its own meter) and `GameFiles/SecurityAlarm.events` (the player: `when CameraDetection becomes 100` raises the alarm once per fill, K/L cut and restore the feed, R clears it). Harness +12 (**1172 `ALL OK`**); `SheetSweep` 120 sheets, 835 action lines, 208 conditions, 0 unreadable. **No Play run:** no cone has been watched on screen. Source: `Runtime/SecurityCone.cs`, `Bridge/SecurityCamera.cs`, `GameFiles/Security.events`.
- [x] **Vent crawl (Flax `Task_FPS` Phase 9 Part A):** **Done (code) 2026-12-13.** `VentCrawl.cs` is `Runtime/VentCrawl.cs` ported whole: `Inside` (the walls and ends count), `Clamp` (brought inside by the body's radius, so a diagonal crawl cannot leave through a corner), and `Axis` (a duct thinner than the body centres that axis instead of inverting the limit). **Metres:** the default duct is 1.1 × 0.9 × 5 m where Flax used 110 × 90 × 500 cm, the default crawl radius is 0.25 m, and a correction must pass 0.005 m (Flax's 0.5 cm) before it is written. New `EventRuntime.Vent.cs` is `Bridge/VentVolume.cs`: **no scene component**, so the switch is a `Vent Volume` tick box on the EventSheet (copied into `SheetInstance` at register) and the box is the volume actor's own, scaled by it — `my VentWidth`, `my VentHeight`, `my VentLength` (all optional, the defaults above) and `my VentForceCrouch` (1 by default, so 0 rails movement only). Each tick it puts a body's position into the duct's own space with `InverseTransformPoint`, asks `VentCrawl.Inside`, clamps a body that poked through a wall, the roof or an end back by its crawl radius (`my CrawlRadius`, else the `VentRadius` global, else 0.25 m) and puts the answer back with `TransformPoint`; on entering a force-crouch duct it holds the posture, and on leaving it stands the body again. `SetCrouch` now refuses `stand` while a duct holds the body and says so once, so a sheet cannot pop the player through the roof. **Deviation:** the source tested for a CharacterController and used its radius; Misty's colliders carry no size, so this port reads the body's radius from `my CrawlRadius` instead of the controller, and a body is crawlable when it has a collider. **Acceptance:** `GameFiles/VentCrawlTest.events` (the player: `my CrawlRadius`, C crouch / V stand, prints on `my Stance`) and `GameFiles/VentDuct.events` (the duct: the four numbers, +Z down the shaft). Harness +12 (**1184 `ALL OK`**); `SheetSweep` 122 sheets, 841 action lines, 208 conditions, 0 unreadable. **No Play run:** no duct has been crawled on screen. Source: `Runtime/VentCrawl.cs`, `Bridge/VentVolume.cs`, `Bridge/FlaxActions/FlaxActions.Body.cs` (the stance lock).
- [x] **Stance body (Flax `Runtime/Stance.cs`):** **Done (code) 2026-12-14.** `CrouchStance.cs` is the pure geometry: a crouch keeps 55% of the standing height (`Height`), the shortened capsule's centre moves down until the feet are back on the floor (`Centre`), and the body and eye drop by half the lost height (`Sink`, `Eye`). Metres: a 1.8 m body crouches to 0.99 m and drops its eye by 0.405 m; the floor is 20 cm and a body with no controller uses the 1.8 m fallback, so it still lowers its head. New `EventRuntime.Stance.cs` reads `SheetInstance.Crouched` every tick, so the words, a duct holding the crawl and a loaded state all get the same body: it shortens the actor's own `CharacterController` (height and centre) and lowers its `Camera` child, remembering the authored numbers once and writing them back on `stand`; a destroyed actor is dropped from the record. Misty's `CapsuleCollider` carries no size, so an actor with only a capsule keeps its shape and still gets the lower eye, as Flax treats a body without a controller. `FPSLookTest.events` now crouches with Ctrl (toggle) and toggles the pointer with Tab instead of C, Escape and R. Harness +6 (**1190 `ALL OK`**); `SheetSweep` 122 sheets, 841 action lines, 208 conditions, 0 unreadable. **No Play run:** the shortness and the lowered eye have not been seen on screen.
- [x] **Jump on a CharacterController body and the pointer toggle (Flax `PhysicsMovement`):** **Done (code) 2026-12-14.** `AirMotion.cs` is the pure half of the air a jump uses: gravity 9.81 m/s² (Flax's 981 cm/s²), `VelocityAfter` (one tick of fall, and a zero or broken tick changes nothing), `ProbeLength` (half the body plus a 0.15 m margin, for the ground probe) and `TouchesDown` (a fall ends only on the ground and on the way down). `EventRuntime.Body.cs` gained the CharacterController branch of `TickAir`: the controller carries no gravity of its own, so the tick steps the take-off speed and calls `controller.Move` with the vertical motion, which stops the rise on a ceiling and the fall on a floor, and lands the body when the controller reports grounded; the take-off height is the safety net for a scene with no collider ground, so a jump can never sink the player through the map. `AirGravity` now reads its number from `AirMotion`, so one place owns it. `MistyWorld.IsOnGround` probes a CharacterController body from its own centre down half its height plus the margin, so `me is on ground` and the `jump` gate are right whatever the pivot is; a body without a controller keeps the old 0.1 m ray. **The pointer fix:** `EventRuntime.Items.cs` now keeps the lock state in the runtime (`SetCursorLock`) instead of reading the engine's `Cursor.lockState` back, which answered with the old value, so `toggle cursor lock` only worked once per scene; `lock`, `unlock` and `toggle` all go through it. `FPSLookTest.events` jumps on Space and prints the new key list. Harness +4 (**1194 `ALL OK`**); `SheetSweep` 122 sheets, 842 action lines, 208 conditions, 0 unreadable. **No Play run:** the arc and the second Tab press have not been seen on screen.
- [x] **Walking and falling through the CharacterController (62f):** **Done (code) 2026-12-14.** The `move` verb wrote `transform.position`, so a player walked through walls, and nothing pulled it down, so a ledge left it standing in the air. `EventRuntime.Body.cs` now has `StepBody`, the one place a body is stepped: a `CharacterController` takes the displacement as `controller.Move`, so a wall stops the walk and a floor holds the feet, and a body with no controller keeps the plain transform write Flax uses — the `move` verb calls it and no longer writes the position itself. New `TickFalls` runs after the climb, the duct and the grab on every tick, so it reads their answer for the frame: a controller body that a take-off, a flight height or physics does not already own falls at `AirMotion`'s 9.81 m/s², capped at the 20 m/s terminal speed Flax uses, and the speed restarts from rest once the same ground probe `me is on ground` reads finds a floor. The fall speed lives on `SheetInstance.FallVelocity`. `AirMotion.MoveOwnsY` is the rule: a climb, a duct or a grab drives the body's height itself, so the fall stands down for that body and its speed restarts from rest (a `teleport` clears it too), so letting go of a ladder or crawling out of a duct never slams the body down. Harness +4 (**1200 `ALL OK`**); `SheetSweep` 122 sheets, 842 action lines, 208 conditions, 0 unreadable. **No Play run:** no wall has been walked into and no ledge stepped off in the editor, so the feel and the fall speed are unchecked on screen.
- [x] **Sight overlay (Flax `Runtime/SightDebug.cs` + `DrawSightDebug`, §21 leftovers):** **Done (code) 2026-12-14.** `SightDebug.cs` is the source file ported whole: the per-actor overlay (`SightRadius`, `Post`, `PostRadius`, `ShowsSight`, `ShowsPost` and `ShowsRayTo` with its edge-inclusive rule), `Set` (both parts off clears the entry, and every call replaces the whole overlay), `TryGet` / `IsShowing` / `Clear` / `ClearAll` / `ActiveActors`, plus `Count` and `Fill` for the per-tick caller, and the two engine-free helpers the drawing half needs — `RingPoint` (one point of a ground ring, index `segments` landing back on index 0) and `RingBars`. **Metres:** Flax's 50 cm ray height is 0.5 m and its 2 cm ring lift is 0.02 m, and a sheet's radius is metres now (`debug sight 2.6` is 2.6 m). `Actions.cs` gained `ActionVerb.DebugSight` / `DebugOff` and `SightRadius` / `PostRadius` with their `Has…` flags: `debug sight <n>`, `debug sight <n> post <thing> by <n>`, `debug post <thing> by <n>` and `debug off` parse, an overlay that lost a number is refused, and `debug <text>` stays the print alias. New `EventRuntime.Sight.cs` holds the table and draws, after the camera settles, a cyan ground ring at the sight radius, a flat ribbon to the nearest player while that player is inside the ring (green while `World.CanSee` is clear, red while it is blocked) and an amber ring at the post's leash radius; the post is resolved by name and a missing one warns once. **Deviation:** Misty has no `DebugDraw`, so every shape is a thin quad cloned from an authored 1 m plate named `SightDebugBar` (the selection boxes' stamp), the ray is a flat ribbon at eye height that reads from a raised or top-down view but not edge-on, and Flax's `#if FLAX_EDITOR` guard is gone because this engine has no such switch — a sheet that never writes the words pays one empty-table read. The tick reads `Count` and stops when nothing asked for an overlay, and a drawn frame fills one reused list with `Fill`, so neither path builds a new list per frame. Harness +13 (**1213 `ALL OK`**); `SheetSweep` 122 sheets, 842 action lines, 208 conditions, 0 unreadable. **No Play run:** no ring or ray has been seen on screen, and no shipped scene holds a `SightDebugBar` plate yet.
- [x] **Playstyle label (Flax `Runtime/Playstyle.cs`, `Task_FPS` Phase 10):** **Done (code) 2026-12-14.** `Playstyle.cs` is the source file ported whole: the `Playstyle` global name, the four labels (`clean`, `stealth`, `lethal`, `mixed`), the zero default bias, `Derive` with its clamps (a negative counter or bias counts as 0, so a sheet that subtracts too much cannot produce a fifth label) and the no-margin overload, plus `IsLabel` for a sheet that compares against one of the four. The rule: nothing on either side is `clean`; a lead wider than the bias names that side; otherwise the run is `mixed`. **Runtime half:** Flax had no caller, because its sheets derived the label in words. This port keeps the global a sheet can gate on up to date, **but only when the scene asks for it**: `Playstyle.AutoWrites` reads the `PlaystyleAuto` global, and without it the tick returns before it touches anything, so a sheet that derives the label in words keeps its own `Playstyle` value. An opted-in scene writes `PlaystyleAuto` as 1 plus the globals `LethalCount` and `StealthCount` (0 when a scene keeps neither, and no warning for a name it never wrote) and `PlaystyleBias` (absent = the 0 default); the tick then writes `Playstyle` only when the label changed, so a `when Playstyle changes` block does not wake sixty times a second. It runs with the other per-tick managers, before the pushes are drained, so a mission-end gate reads this tick's answer. Harness +6 (**1219 `ALL OK`**); `SheetSweep` 122 sheets, 842 action lines, 208 conditions, 0 unreadable. **No Play run:** no scene writes `PlaystyleAuto`, `LethalCount` or `StealthCount` yet, so nothing has watched the label change on screen.
- [x] **Axis constraints x / y / z (Flax `Runtime/AxisConstraint.cs`, `Task_FPS` Phase 5 Part D):** **Done (code) 2026-12-14.** `AxisConstraint.cs` is the source file ported whole: the `AxisFreeze` flags (`None`, `X`, `Y`, `Z`, `All`), `Of` from three boxes, `IsFrozen` (a letter that is not an axis is never frozen, and the case does not matter), `Heading` (the frozen parts of a move heading are dropped and the rest is not re-normalised, so a diagonal keeps its old speed) and `StopsMove` (a heading that pointed only along a frozen axis leaves nothing to walk). Added `OfNumbers` for this port: the flag comes from the walking body's own `my ConstraintX` / `my ConstraintY` / `my ConstraintZ`, a value above 0.5 is on, and a name a sheet never wrote is free. **Runtime half:** Flax read three tick boxes and mirrored them; Misty has no inspector field, so the variables are the flag. New `EventRuntime.Axis.cs` reads the freeze of the body that walks (`FrozenAxes`) and returns the step through `WalkHeading`, which is false when nothing survives. The `move` verb and a `wander` leg use it: a frozen `move` stands still instead of sliding, a diagonal slides on the axis it may still walk, and `my ConstraintY is 1` stops a scripted rise but not a fall, because gravity is not a walk — the same answer Flax's engine gravity gave a box. A `NavMeshAgent` walk (`goto`, an order walk) is steered by the engine and has no axis filter, and a warp (`teleport`, `spawn`, a `goto` snap) is not walking, which is the source's own rule. Harness +9 (**1228 `ALL OK`**); `SheetSweep` 122 sheets, 842 action lines, 208 conditions, 0 unreadable. **No Play run:** no scene writes a `Constraint…` variable, so no frozen walk has been watched on screen.
- [x] **A walk shoves the crates it runs into (62f fix):** **Done (code) 2026-12-14.** The switch to `CharacterController.Move` stopped the player pushing boxes with rigid bodies: Misty's controller casts skip dynamic bodies, so the walk passed through a crate and the physics solver never got the overlap that used to push it. New `BodyPush.cs` is the engine-free rule: `CanShove` (a walk under 0.02 m/s shoves nothing), `ShoveSpeed` (a body takes the walker's pace along the walk, capped at a 3 m/s `MaxSpeed`, so a hard walk or a sprint leans the crate on instead of flinging it, and one already faster that way is not slowed) and `Shove`, which keeps the drift across the walk. `EventRuntime.Body.cs` `StepBody` now calls `ShoveTouchedBodies` after the controller move: it overlaps the controller's own capsule (its radius plus 0.08 m, its height) and every non-kinematic Rigidbody inside it that the walk is heading into (`IsAhead`) takes the walker's velocity along the walk, so a crate rides ahead of the player while a crate beside or behind it is left alone. `FPSLookTest.events` gained Shift = sprint on a 100-point `my Stamina` pool (`my SprintSpeed` 1.6), plus Q / E strafe on the same pace as A / D. Harness +7 (**1235 `ALL OK`**); `SheetSweep` 122 sheets, 846 action lines, 208 conditions, 0 unreadable. **No Play run:** no crate has been pushed and Shift has not been held in the editor.
- [x] **A jump is one fixed hop, and a held key no longer cancels it (62f fix):** **Done (code) 2026-12-14.** Two bugs had one cause: the `move` verb kept stepping a body that was mid-jump. Misty's controller sets rapier's `snap_to_ground` (its step offset is above 0), so a sideways `controller.Move` during a rise pulled the body back to the floor — that is why holding W and then pressing jump often did no jump at all — and on the ticks the snap did not catch it, the held key walked the body forward at the walk pace, so a jump's length was ``speed × how long the key stayed down``. New `AirMotion.Carry` is the engine-free rule: a take-off keeps the walk's own heading at the walk's pace, capped at the new `CarryMax` of 3 m/s, and a walk with no length or no pace carries nothing, so a jump from a standstill goes straight up. `TakeOff` stores that carry in the sheet's `AirDrift`, `TickAir` steps the rise, the fall and the carry in one `controller.Move` (a pure sideways step would still snap), and the `move` verb now stands down while the walking sheet's own jump is in flight. The take-off keeps a fixed hop: about 2.1 m at the 3.5 m/s default jump, whatever the key does. `FPSLookTest.events` says so in its jump comment. Harness +3 (**1238 `ALL OK`**); `SheetSweep` 122 sheets, 846 action lines, 208 conditions, 0 unreadable. **No Play run:** no jump has been watched on screen, in the air or on the ground.
- [x] **A jump no longer drifts the way of the last key (62f fix):** **Done (code) 2026-12-15.** Found in Play: press A (or any direction key), then jump, and the player flies left every jump. The carry `AirCarryX` / `AirCarryZ` was kept from the last walk that ran and never dropped when the key came up, so a jump after the key was released still used the old walk. New `AirMotion.CarryFresh` is the engine-free rule: a walk carries only while it is the walk the body is doing now (it ran this frame or the one before, so the jump and the held-key move can be read in either order in one tick); a stale walk carries nothing and the hop goes straight up. `SheetInstance.AirCarryFrame` records that frame, the `move` verb stamps it, `TakeOff` keeps the carry only when it is fresh and clears it after use, and a second take-off in the air keeps the drift the first one has; `Warp` clears the frame too. Harness +1 (**1413 `ALL OK`**); `SheetSweep` 123 sheets, 859 action lines, 210 conditions, 0 unreadable. **No Play run after the fix:** the jump was not watched on screen again. **To try it:** in `FPSLookTest.scene` hold A and jump (the hop keeps the left heading for that one hop), then release A and jump again (straight up).
- [x] **Jump and air numbers as `my` variables (62f tuning):** **Done (code) 2026-12-15.** The jump numbers were code constants, so testing a different hop meant a code edit. Each actor can now set its own: `my JumpStrength` (plain `jump` speed, default 3.5 m/s), `my JumpMin` (slowest take-off, default 0.2), `my WallJumpPush` (sideways wall-jump speed, default 2.2), `my JumpCarryMax` (top sideways hop speed, default 3), `my JumpCarryWindow` (frames a walk still counts for the hop, default 1), `my Gravity` (arc and fall gravity, default 9.81 m/s²). The fallbacks and the pure reads are in `AirMotion` (`Setting`, `WindowSetting`, `JumpStrength`, and the new overloads of `Carry`, `CarryFresh`, `VelocityAfter`, `FallSpeed`); a zero, negative or broken value falls back to the default, so a typo cannot zero gravity or the cap. `EventRuntime.Body.cs` and `EventRuntime.Execute.cs` read the variables; `FPSLookTest.events` sets all six to their defaults with comments so they can be changed in the sheet. Word registry rows for `jump`, `move` and `wall jump` and the generated `doc/actions.html` updated. Harness +3 (**1430 `ALL OK`**); `SheetSweep` 124 sheets, 869 action lines, 213 conditions, 0 unreadable. **No Play run:** the variable-driven values were not watched on screen.
- [x] **FPS/stealth/hacking cluster (the rest):** **Done (code) 2026-12-14.** Five engine-free classes, each ported whole from `Source/Game/Runtime/`, with the runtime half where this engine lets it fit. **`AssetNames.cs`** is `Key` (folder, `.flax` wrapper, audio extension and case drop out, so `"sounds/hurt.wav"`, `"Content\Hurt.WAV"` and `"hurt"` are one name) and `Suffixes` (the key plus every space-boundary suffix, so a verbose imported name answers to its last words). The runtime half is `FindNamedActor` in `EventRuntime.Extras.cs`: `play sound`, `play music`, `@voice` and a weapon's shot sound try the written word, then its key, then each suffix, so a bank actor called `hurt` plays for `play sound "sounds/hurt.wav"`. The exact name is tried first, so an existing bank is not shadowed. **`DistanceValue.cs`** is the `by …` qualifier as `Reading` (a literal, `my <name>` or a bare global) plus `Resolve`, which reads live each time. Conditions now use it for `player <n> is near me by …`, `me hears "…" by …` and `me sees … by …` through a new `Reach` helper, so `by my Reach` follows the weapon the actor equipped instead of needing the number copied into every block. **Triggers** still read a fixed number (a trigger's reach is polled without an event context), which is the one limit left on this rule. **`SpawnNames.cs`** is `Unique` (`Hero`, `Hero 2`, … instead of a colliding name; an empty name is `Spawned`). The rule is ported and harness-checked but **nothing calls it**: renaming every fresh clone changes how every name lookup in the runtime finds an actor, and no sheet asked for it, so the rename was left out rather than guessed at. A task that needs numbered spawns wires it where that sheet needs the distinction — the same state `UiHitTest` is in. **`GameFile.cs`** replaces the parser stub: `GameFile` global, the `Game` default, the optional `.events` suffix, `NameFrom`, `IsGlobalSheet`, `IsGlobalActorName` and `IsVariableName`. `set game file to "rpg_game"` parsed into a node nothing ran; `ExecuteSetGameFile` now writes the normalised name on every live sheet, and a blank name falls back to `Game` with one warning. **`KeyboardFile.cs`** and **`KeyboardDefaults.cs`**: this engine has no writable project folder in a build, so the player's key store lives in `PlayerPrefs` under the key `save bindings` already used, written in Flax's `[player1]` section shape, and an older one-line `player 2 shoot=F` row still reads. `KeyboardDefaults.Load` reads `GameFiles/Keyboard.events` and `Apply` runs only its `when game starts` `PlayerN <Action>Key` writes, so a stray `set` cannot touch gameplay globals. `EventManager.Start` now reads that sheet, and the first tick applies Flax's startup order — factory globals, then the globals into the per-player map, then the player's store over them — before any `when game starts` block, so a sheet's own `set` still wins and a rebind survives a relaunch. `save bindings` writes the store and keeps the loose `bind` rows in their own key; `load bindings` reads the globals first and the store over them. A setting name with no spaces (`Player2 MoveForwardKey`) now finds its action, which is the spelling a Flax `Keyboard.events` uses. Harness +43 (**1322 `ALL OK`**); `SheetSweep` 122 sheets, 846 action lines, 208 conditions, 0 unreadable. **No Play run:** no sound has been played from a path name, no `set game file` has been written and no rebind has been saved. `RootMotion.cs` and `AnimPlayback.cs` stay in 62h (the animator has no members for them).
- [x] **Bridge views — selection feedback (drawing halves):** `Bridge/SelectionBoxesView.cs`, `Bridge/SelectionView.cs`, `Bridge/HoverBoxView.cs`, `Bridge/MarqueeView.cs`, `Runtime/SelectionBoxes.cs` — **Done (code) 2026-12-11.** `SelectionBoxes.cs` ports the box rules (minimum 18 px, 6 px building margin, viewport clamp) and adds the two engine-free helpers the view needs: `Bars` (a box as four edge rectangles) and `WorldPerPixel`. New `EventRuntime.SelectionBoxes.cs` draws, every tick after the camera settles: cyan boxes around the selected units (only the selected ones are projected), the drag rectangle while `selectionDragging`, an amber box around the sheet actor under the pointer (skipped when the pointer is over UI), and switches an optional `SelectionRing` child with its unit. The tick is free at idle: with nothing selected and no drag it reads no camera, casts no ray and allocates nothing, and a tick with a selection reuses a candidate pool instead of new lists. The hover box is part of the selected view and its ray is cast only when the pointer moves. Screen boxes are four quads cloned from one authored 1 m plate named `SelectionBoxBar`, placed twice the camera's near clip distance in front of it (never a fixed depth, so a camera with a large near plane still shows them), turned with it and scaled by `WorldPerPixel`; without the plate the selection still works and one warning says what to add. A `Default-Material` template cannot take the colour, so it keeps its own. Not drawn: the marquee's translucent fill (an opaque quad would hide the units being chosen) and the control-group labels (scene content). No Play run: no box, drag or hover has been watched on screen. Harness +25, **861 `ALL OK`** (the depth rule is checked: twice the near clip plane, always past it, fallback when a camera reports none). Source: `Runtime/SelectionBoxes.cs`, `Bridge/SelectionBoxesView.cs`, `Bridge/MarqueeView.cs`, `Bridge/HoverBoxView.cs`, `Bridge/SelectionView.cs`.
- [x] **Bridge views — remaining drawing halves:** **Done (code) 2026-12-14**, four items ported or closed, one blocked. **Cursor art (`Bridge/CursorView.cs` + `Bridge/CursorCatalog.cs`, Task 48 Parts B and C).** New engine-free `CursorArt.cs` owns the rules: `ActorName` (`Cursor_<Name>`, nothing for a blank name or `hidden`), `FrameIndexAt` (frames loop at an fps, a still cursor or a zero/negative fps holds frame 0, no frames means no art, a negative time wraps), `TryHotspot` (Flax's `4, 4`, a space between the numbers, or one square number; an unreadable text reads as no hotspot) and `FallbackName` (the six words, case ignored). New `EventRuntime.CursorArt.cs` draws it: the resolved name comes from one new `ResolvedCursorName` (the top of the cursor stack, else `set cursor`, else `default`; `hidden` while `hide cursor`), the actor `Cursor_<Name>` is shown with only its frame child active and moved to the point under the pointer at twice the near clip plane, turned with the camera; `my Cursor fps` (12 by default) and `my Cursor hotspot` come from the cursor actor's own variables. **Deviations:** the OS pointer is not hidden while the art shows (this engine's pointer visibility is one flag the cursor words own, so `hide cursor` stays the control), `my Cursor fallback` is read and reported once instead of applied (there is no pointer type or image API), and the frame's anchor is the actor's own origin because an actor has no control rectangle. An old tick in `EventRuntime.Items.cs` put each `Cursor_<Name>` actor at the pointer's screen pixels *as world coordinates* and drew one actor per name it had ever seen; it is gone. **Camera peek (`Bridge/CoverCamera.cs`, Phase 3 Part D).** New engine-free `CoverPeek.cs` is `Target` (a peek clamped to -1..1 times the distance, 0 out of cover or with a negative distance) and `Step` (a move of at most speed × tick that lands exactly on the target). New `EventRuntime.Cover.cs` runs it for every sheet that writes `my Peek` or `my InCover`: it reads `my PeekDistance` (0.4 m, Flax's 40 cm) and `my PeekSpeed` (1.2 m/s, Flax's 120 cm) with those defaults, and slides the camera child along the eye's own right axis so a rotated pivot still peeks sideways. The slide is **added** to the eye's current position each tick (only that tick's travel), never written as a whole position from a remembered centre, so a rule that moved the same eye keeps its change — the crouch stance lowers that camera child, and a whole-position write would have lifted it back up. In `EventRuntime.Tick` the peek (`TickCoverCameras`) runs before the camera rigs and the stance (`TickStances`) runs later in the same tick, so within one tick the crouch has the last word on the eye's height and the peek only adds its lateral slide. The stance's saved eye position keeps the peek out of it: `crouch` saves the eye minus `PeekSlide` and `stand` adds the slide of that moment back, so a peek that was active at the crouch leaves no side offset behind and a peek made while crouched survives the stand. A sheet that stops writing `my Peek` / `my InCover` while slid is put back too: the runtime takes the peek's slide out of the eye (`TakeBackSlide`) before it drops that sheet's peek state, so the camera is not left off centre and the stance's saved rest never holds a slide. A sheet that writes neither number costs two dictionary reads. **Closed, no port needed — `Bridge/ICosmeticControl.cs`:** it existed only to opt a Flax control out of Flax's screen-rectangle hit test; this engine has no control rectangles and no control-tree walk, and the hover path is a `Physics.Raycast` plus `EventSystem.IsPointerOverGameObject`, so there is no list to exclude a control from. **Already done — `Runtime/FocusNavigation.cs`:** it is `FocusNavigation.cs` here, harness-checked and wired by `navigate up/down/left/right` (`EventRuntime.Focus.cs`, 32a-3), so this bullet's line was stale. **Moved to 62h — `Bridge/MarkerAnimEvent.cs`:** it needs engine Animation Events on a clip asset, which this engine does not expose; the trigger the registry promises already works through the authored data path (`play anim "…" length <s> hits "<marker>" at <n>%`, 62b). Harness +26 (**1348 `ALL OK`**); `SheetSweep` 122 sheets, 846 action lines, 208 conditions, 0 unreadable. **No Play run:** no cursor art has been watched following the pointer, no frame animation has been seen, and no peek has been slid — a scene needs a `Cursor_<Name>` actor and a player camera before either can show. Source: `Bridge/CursorView.cs`, `Bridge/CursorCatalog.cs`, `Bridge/CoverCamera.cs`, `Bridge/MarkerAnimEvent.cs`, `Bridge/ICosmeticControl.cs`, `Runtime/FocusNavigation.cs`.
- [ ] **UI hit-test and tooltip rules:** `Runtime/UiHitTest.cs` and `Runtime/UiTooltipTargets.cs` are ported verbatim, engine-free and harness-checked, but **no runtime calls them**: the engine's `Image` and `Text` expose no layout rectangles, so there is no clipping list to feed and no control tree to walk. Kept ready for a scene-side panel rather than claimed as working UI hit-testing.
- [x] **Scale pathfinding (the rules):** **Done (code) 2026-12-15**, three engine-free rules ported whole from `Source/Game/Runtime/`; **two of them now have their caller** — the new `move toward …` chase — and `NavRoute` still waits for a query the engine does not give (below). **`Separation.cs`** is `Push` (a neighbour inside both collider radii plus a 0.06 m gap — Flax's 6 cm — pushes with a weight that grows as the bodies close; only the part of "away" that is perpendicular to the chase heading is kept, so the actor sidesteps instead of backing up; a neighbour behind the actor produces nothing; two bodies on one spot still separate to the actor's right) and `BlendHeading` (bends the heading by weight × 0.8 and normalizes; a zero push leaves the heading exact). **`WallSteering.cs`** is the corner fan behind `move toward … around walls`: a clear direct probe costs one ray and samples nothing; a blocked one tries ±15°, ±30°, ±45° in ascending order and keeps the first clear ray; the tick spends at most 7 rays including the probe; a chosen side holds for 0.3 s so the chase cannot vibrate left/right; an actor that moved less than a quarter of its expected step for 0.4 s is "stuck" and samples the fan anyway; with no clear ray the wall tangent of the blocked probe's normal is driven. Metres: 0.8 m lookahead and 0.4 m probe (Flax's 80 / 40 cm). `FanCandidates`, `TieBreakSide`, `WallTangent`, `Heading`, `Bearing` and `DeviationDegrees` (degrees, 0 = +Z) are checked directly. **`NavRoute.cs`** is the three-answer table — `Found`, `Blocked` (the only answer that stops a unit and fires `when path blocked`) and `Unavailable` (nothing built, still building, a point off the mesh: the walk takes the straight line and no trigger fires) — plus `WalksStraight`, `Stops`, `OffMesh` and the 0.01 m on-mesh tolerance (Flax's 1 cm). **Their caller — `move toward <thing> [speed <n>] [around walls] [facing forward]`:** the word the registry promised, now a real verb. New `EventRuntime.Chase.cs` and `ActionVerb.MoveToward` (plus `ActionSpec.AroundWalls`, and the `Facing` field `goto` already had), parsed after the target's name so `speed` can follow it. Each tick it takes the flat bearing to the target and stops one 0.05 m short; the pace is `speed` (a number or a variable), else `my Speed`, else 1 m/s, scaled by the stance and the sprint exactly as `move` is. With `around walls` it casts the direct probe (0.4 m plus the body's own controller radius) and hands the answer to `WallSteering.Step`, whose fan rays run at 0.8 m plus that radius; both probes skip the chaser itself, the target and every other walking body (a collider with a `CharacterController` on it or a parent), so only world geometry steers. Without the word the wall memory is cleared, so a later `around walls` starts fresh. Then it gathers the walking bodies around it (`Physics.OverlapSphere`, itself and the target left out) into `Separation.Push` and `BlendHeading`, so two chasers sidestep instead of stacking. The step goes through the same gates as `move` — the terrain marks, `my ConstraintX/Y/Z` and `StepBody`, so a `CharacterController` stops at a wall and the floor holds the feet — and `facing forward` turns the body onto the heading it walks. A take-off still owns the body. It is a chase, not an order: nothing is queued and no arrival trigger fires. **`NavRoute` still has no caller:** it needs a snap query, a path query between the snapped points and a "still building" flag; this engine's navmesh gives an agent one `pathStatus`, which reads `PathInvalid` both for "no way through" and for "no mesh under me", so the three answers cannot be told apart from it — `when path blocked` keeps its one-status rule until the engine offers that query. The single-agent `NavMeshAgent` walk is unchanged, and RTS Task 31's flow fields and formation cost for 200+ units are still open. The verb is also in the action list a selection runs (`SelectionInfo.AllowsOrderScope`), so `selected units move toward Player` chases with every selected actor instead of being refused with "not an order this port runs". A small `GameFiles/ChaseTest.events` is the scene case and makes `SheetSweep` read the verb: keys G / H / J start a chase with `around walls`, a straight chase and a stop, on a 2 m/s enemy, with a print when it reaches the player. Harness +47 (**1395 `ALL OK`**) — six checks read the chase's parse (verb, target, speed, `around walls`, `facing forward`, a variable speed, and a plain `move` unchanged), and two read the selection (`AllowsOrderScope(MoveToward)`, and `selected units move toward Player speed 2 around walls facing forward` keeping its target, speed and both words for each selected actor); `SheetSweep` 123 sheets, 853 action lines, 210 conditions, 0 unreadable. **No Play run:** no chase has been watched, and neither the wall fan nor the separation push has been seen on screen — the parse and the rules are harness-checked, the scene behaviour is not. **To try it:** put `ChaseTest.events` on an enemy actor in a level whose walls have colliders, add a Player, then press G and walk around a corner. Source: `Runtime/Separation.cs`, `Runtime/Steering.cs`, `Runtime/NavRoute.cs`.
- [x] **FPS Phase 4 — aim down sights + gunplay (Flax `Task_FPS.md` Phase 4, which Flax never built):** **Done (code) 2026-12-15** for Misty. New engine-free `AimDownSights.cs`: `FieldOfView` (the hip view times the zoom factor, 0.75 by default = a quarter narrower, clamped 0.05..1; a zero or negative zoom reads as the default) and `Spread` (the weapon's spread times the factor, 0.5 by default, clamped 0..1; 0 = a tight shot). New `EventRuntime.Aim.cs` holds the verbs and their state: `aim down sights` raises `my Aiming` (a true/false flag, so `my Aiming is true` reads it), captures the actor's own camera child's hip field of view and narrows it to `my AimZoom`; `stop aiming` puts that view back and lowers the flag; `TickAim` restores the view for an aiming actor whose `my Aiming` went false or was dropped without `stop aiming` (the sheet cleared it or removed the line), and for one that left the scene, so the view is never left at the aimed width. **Not harness-checked:** `TickAim` needs a real Camera in Misty, which the engine-free harness has no stand-in for; the field of view restore is code-reviewed only and needs one Play check (aim, then `set my Aiming to 0` without `stop aiming`). An actor with no camera still raises the flag and narrows spread, and warns once. `SpawnAction` narrows every bullet of an aiming shooter to `my AimSpread` of the weapon's own spread, so hip and aimed shots differ. Parser: `ActionVerb.AimDownSights` / `StopAiming` for `aim down sights` and `stop aiming`; the ability `aim "…"` and the other `stop` words are unchanged. Registry (`aim`, `stop`) and `keywords.html` updated. `GameFiles/FPSLookTest.events` gained Right Mouse held → `aim down sights` / released → `stop aiming`, Left Mouse → `spawn Bullet at me offset 0.3`, `set weapon to "Pistol"`, `my AimZoom` 0.75 and `my AimSpread` 0.5. **Deviations:** the shot leaves the body along the way the player faces, not from the tilted camera, because `spawn` fires along an actor's own forward (a `Bullet` template must exist in the scene), and the weapon's own shot sound already plays on `spawn Bullet`, so the sheet does not add `play sound "shot"`. Harness +10 (**1405 `ALL OK`**); `SheetSweep` 123 sheets, 856 action lines, 210 conditions, 0 unreadable. **No Play run:** no aim has been zoomed and no shot fired. **To try it:** open `FPSLookTest.scene` with a `Bullet` template and a target, hold Right Mouse, press Left Mouse.
- [x] **FPS Phase 1–3 look words (Flax `Task_FPS.md`):** **Done (code) 2026-12-15** for Misty. `set look sensitivity to <n>` writes `LookSensitivity` (degrees of turn per pixel, 0.12 by default; a zero or negative number falls back to the default instead of freezing the look), and `set look invert x|y to true|false` writes `LookInvertX` / `LookInvertY` as 1 or 0 (`1` / `0` and `on` / `off` also read, and a missing value turns the invert on). Both write into the store the first-person tick reads (the first live sheet's globals) and into the acting sheet's own store, so `set look …` on any sheet changes the view and the sheet reads back what it wrote; the older `set LookSensitivity to <n>` / `set LookInvertY to 1` variable writes still work, and the sensitivity value may be a number, `my <name>` or a bare global. New `MouseLook.Sensitivity` is that floor as a checked rule. Parser: `ActionVerb.SetLookSensitivity` / `SetLookInvert`, recognised in `EventParser` beside `set time scale` so the ordinary `set <name> to <value>` variable write is untouched. Registry (`set look …`) and `keywords.html` updated; `FPSLookTest.events` now starts with `set look sensitivity to 0.12` and uses `set look invert y to true` / `false` on Y / U. **Already present, no work needed:** `hide cursor` / `show cursor` / `lock cursor` / `unlock cursor` / `toggle cursor lock`, the cursor art, `my Stance`, the sprint and jump words. Harness +7 (**1412 `ALL OK`**) — the sensitivity floor and the parse of both words (axis, on/off, `1`/`0`/`on`/`off`, a variable value, and a plain `set` unchanged); `SheetSweep` 123 sheets, 859 action lines, 210 conditions, 0 unreadable. **No Play run:** the look feel was not tried on screen. **To try it:** run `FPSLookTest.scene` and press Y / U for the pitch invert, or write `set look sensitivity to 0.2`.
- [x] **`Levels`** — **Done (code) 2026-12-11.** `Levels.cs` ports the class whole (order, current name/number, `Kills Total`, `Kills <type>`, `Shots`, `Hits`, `Accuracy`, `Time Elapsed`, Start/Resume/SetNumber/NextName/Count*/Tick/Reseed, `TryReadStatName`, `IsStatName`, `DefaultFor`). New `EventRuntime.Levels.cs` gives it a store and wires the three counting moments: a landed hit on an enemy feeds `accuracy` (`ApplyTypedDamage`), its death counts one kill (`NoteLevelKill`), and a `spawn Bullet` on a player's sheet counts one shot. `add 1 to kills <type>` now runs (the parser built `AddKillNode` and nothing executed it), `set level to <n>` is a real verb (`ActionVerb.SetLevel`), and `next level` says why it cannot travel (this engine has no scene list). On the first tick with a sheet the run starts: `LevelName` from `EventManager.SceneName`, `LevelNumber`, and a zeroed clock; the clock and `Accuracy` refresh every tick. Engine globals are per sheet, so every level global is copied into each live sheet after a change, and `EventContext.ReadGlobal` answers a statistic's zero before anything wrote it. **One death, one kill:** Flax content sheets already write `add 1 to kills my Type` in their death block, and the runtime counts a death too, so the same kill could be counted twice. The runtime now records the death it counted (`Levels.NoteAutoKill`), and the victim's own line with the same actor, type and amount of 1 is absorbed once by `Levels.AbsorbsAuthoredKill`; a line from another actor, for another type, for another amount, or with no death before it counts normally. **Not wired:** `load game` does not rebase the level clock yet (`SaveSnapshot` still leaves that to task 45), and the level order stays empty because the engine has no build-settings list, so `LevelNumber` is 0 and `next level` cannot name a scene. The mirror copies only a name whose value really changed (`ValueBox.Same`), remembers which sheets already have them, gives a newly registered sheet every global once, and drops the stamps of dead sheets. A tick with no changed statistic writes nothing; the running level clock is one value that does change each tick. The last stub in this item, `PlayerInput`, is done below; harness total **909 `ALL OK`**. Source: `Runtime/Levels.cs`.
- [x] **`AttackTypes`** — **Done (code) 2026-12-11.** `AttackTypes.cs` ports the two types, their spellings, `Canonical`/`IsKnown`/`IsVariableName`, `TypeOf` (default melee) and `IsRanged`. `OrderManager.IsRanged` now asks it, so the ranged reach fallbacks and `me is ranged` share one answer. Source: `Runtime/AttackTypes.cs`.
- [x] **`PlayerInput`** — **Done (code) 2026-12-11.** `PlayerInput.cs` ports the class whole: the ten-action catalogue, the short-form aliases, player + action → key, gamepad defaults and captured buttons, `SettingName` / `TryReadSettingName` (`Player1 ShootKey`), `Resolve` / `TryActionFor` / `OwnerOf` (so `D4` and `4` are one key), `SaveTo` / `LoadFrom` and `Reset`. The §55 store moved onto it: `bind` now writes a player action into the map and anything else into a small loose-binding table, `save bindings` writes one `player <n> <action>=<key>` line per bound action plus the loose ones, and `load bindings` clears both and reads them back. `BindingFor` / `PlayerActionDown` / `PlayerActionHeld` answer through the map.
  - **The gamepad path reads out.** `PlayerActionDown` / `PlayerActionHeld` now answer true when the bound key is down **or** the action's gamepad button is down. The shipped read (`DefaultGamepadButton`, reachable through the replaceable `GamepadRead` hook) takes player 1's pad as the first connected one and player 2's as the second, falling back to the most recently used pad; it reads the catalogue defaults and captured buttons (`A`, `DPadUp`) plus both sticks' four directions past half way (`PlayerInput.ButtonOf` names the reading, engine-free), and an unmapped name or a missing pad answers false, so a keyboard-only game is unaffected. A button has an engine edge; a stick direction does not, so `PadEdgeTracker` remembers the last tick's reading per pad and direction and makes the first tick past half way the edge (`is held` still reads the raw state).
  - **Two trigger shapes use it.** `when player <n> <action> is pressed` fires from key or pad. `when <action> is pressed` / `is held` (new: `PlayerHeld`) names no player, so it answers for the sheet's own slot from its actor name (`Player2`), player 1 when the actor has no number. A word that names a key (`Space is pressed`) stays a key press, and any other subject stays the UI button shape; both registry rows say so.
  - **Limits:** the alias table is asked by `TryReadAction` (`when fire is pressed`, `Resolve`), not by `SetBinding`, which takes a catalogue name or id as Flax did. Harness +26, **920 `ALL OK`**. Source: `Runtime/PlayerInput.cs`.
- [x] **`DataLookup`** — **Confirmed, no port needed.** `Runtime/DataLookup.cs` is folded into the `field "…" of "…" in "…"` read; nothing under the port references a `DataLookup` class, so porting the file would add a second path to the same data.

#### 62g — Partial ports: fidelity gaps inside "done" tasks

- [x] **Fog drawing (§13.7e):** **Done (code) 2026-12-12.** Flax blended fog in its renderer; Misty cannot blend, so the port draws over the ground. New engine-free `FogDraw.cs` plans the seen box — the smallest cell rectangle holding every cell the local player knows — and merges neighbouring cells of one state into row rectangles: unexplored dark, explored dimmer, live vision not drawn at all. The count is capped at 600 rectangles a frame, so a huge map loses its far fog rather than its frame time. New `EventRuntime.FogDraw.cs` runs right after `TickFog`, clones an authored flat `FogCell` quad per rectangle (pooled, one material wrapper each, a colour written only when the quad's state changed), scales it to the row and puts it 2 cm above y = 0, and hides the rest. A step of 62g is its own limit: the quad needs a **transparent** material, because the engine cannot change a blend mode — with an opaque one the fog hides the ground instead of dimming it; the plates sit at y = 0, so a map whose ground is higher needs them lifted; and the fog ends at the seen box, not at the map edge. A scene without the quad keeps the fog undrawn with one warning. Harness +7, **927 `ALL OK`**. Source: `Runtime/FogOfWarManager.cs` (ported; `TryState` / `TryBounds` added for the drawing), `Bridge/FlaxActions/FlaxActions.Core.cs:19` (what Flax switched).
- [x] **Selection feedback (RTS Task 32):** **Done (code) 2026-12-11** with the 62f view port: boxes around selected units, the drag rectangle, an amber hover box and the optional `SelectionRing` child all exist and run every tick. They need one authored `SelectionBoxBar` plate to draw anything; without it the selection is silent once (warning) and works. No Play run. Source: `Runtime/SelectionBoxes.cs`, `Bridge/SelectionBoxesView.cs`, `Bridge/SelectionView.cs`, `Bridge/MarqueeView.cs`, `Bridge/HoverBoxView.cs`.
- [x] **Minimap scene authoring (§61b):** **Done (scene written) 2026-12-12.** New `Assets/Scenes/MinimapTest.scene` holds the whole acceptance setup: a light, a 110 m ground plane, the `Game` actor with `EventManager`, a camera looking down at the panel, the `Minimap` panel (a 10 m thin cube centred at (0, 0.2, 6)), the hidden `MinimapCell` and `MinimapDot` templates (thin 1 m cubes), and two sheet actors — `Scout` (player 0, `my VisionRadius` 6) and `Enemy` (player 1, 5) — with `GameFiles/MinimapTest.events` and `GameFiles/MinimapEnemy.events`. The templates reuse `ground.mat`, so a clone can take a colour; the panel carries a box collider, so the click-to-pan ray can hit it. **Limit:** the file is valid JSON and every component block is copied from a scene that loads, but nothing has been opened in the editor or run in Play, so the panel's look, the camera framing and the cell tiling are unchecked on screen.
- [x] **Camera leftovers (§60):** **Done (code) 2026-12-12, except the first-person slot.** (1) **The shake is ported.** New engine-free `CameraShake.cs` (the amplitude decay, the deterministic seed/tick offset, the merge rule) and the source's `CameraState.ShakeState` with `IsShaking` / `ShakeOffset` / `NextShakeSeed` / `ClearShake`; `shake camera` now starts or refreshes through `StartCameraShake`, `TickCamera` steps the wobble against the rig's own framing, free-pan mode re-adds `ShakeOffset` after placing the camera, and `Release` / `camera free` stop it. The default is 0.06 m (the source's 6 cm) and the second call keeps the stronger pull and the longer remaining time. (2) **`GameFiles/RTS_Camera.events` and `Assets/Scenes/RTS_Camera.scene` are written:** the sheet sets the framing and `camera free` on the scene start, J follows the scout, K frees and snaps, L/O zoom, P pans left, H shakes and G switches camera; the scene holds the light, ground, `Game`, the camera, a scout and a sheet actor. (3) **The first-person slot stayed out here** (it needed a rig, `MouseLook` and the sheet's First Person flag) and **landed afterwards in 62f** (2026-12-13) with all three. **Limits:** nothing has been run in Play, so the feel of the pan, the zoom and the wobble is unchecked; the shake's axis is world X/Y/Z (the source also used its own axes), so a pitched view wobbles in world space. Harness +7, **934 `ALL OK`**; SheetSweep 93 sheets, 610 action lines, 0 unreadable.
- [x] **Audio:** **Done (code) 2026-12-12, with the engine's clip limit left.** (1) **The mix is ported.** New engine-free `AudioMix.cs` (from the source's `Runtime/AudioMix.cs`, kept verbatim in shape) holds the master, music and sound levels, the fade ramp, the duck's attack/hold/release, the music setting, the track name/loop/playhead, and `SplitChoices`/`PickChoice` for `play music random from`. `EventRuntime.Audio` is that mix; `fade music`, `duck music` and the three `set … volume to <n>` lines drive it instead of the old per-field, hard-dip code, and `UpdateAudio` applies `EffectiveMusicVolume` to the one music source every tick. (2) **The fade-out → fade-in hand-off works:** `fade music to 0 in 2` keeps the authored level, and the next `play music` ramps back up over 0.35 s instead of popping to full; a fade or duck now also works before a track starts. (3) **`@voice` plays.** It used to reach an empty delegate, so a dialogue line's clip was named and never played; the runtime now binds `OnPlayVoice`/`OnStopVoice` to one voice channel that plays a bank actor of the clip's name at the sound level, cuts the previous clip, and puts the noise on the sound bus so `when me hears` answers it (the channel's `VoiceChannel` rules are unchanged). (4) **What stays out, and why:** the engine has **no runtime clip loading** (`play sound`, `play music` and `@voice` all need a pre-authored `AudioSource` actor or a sound bank named after the clip; a missing one warns once) and **no mixer asset / audio bus**, so `set master volume` is a multiplier the runtime applies to the sources it plays, not a bus setting. Registry rows for `play sound`, `play music`, `fade`, `duck` and the three volume lines now say exactly that. Harness +10 checks for the mix, then **1015 `ALL OK`** (the working copy carries more sheets than the last run, so the count rose by more than ten); `SheetSweep` clean on 106 sheets / 741 action lines. Source: `Runtime/AudioMix.cs`, `Runtime/Sounds.cs`, `Bridge/FlaxActions/FlaxActions.Audio.cs`.
- [x] **Save/load gaps (§40e):** **Done (code) 2026-12-12, with one engine limit left.** (1) **Transform scale** is written by `ReadTransform` and put back by `ApplyTransform` (used for actors and for recreated spawned roots), so a stretched barrier or shrunk prop comes back its saved size. (2) **Bag instances** are filled from the runtime's `bagItems` table and re-found by name in `RestoreBag` order, so a carried instance is the same actor after a load. (3) **A missing sheet is rebuilt:** `EventManager.TryGetProgram` returns the cached program for a source or parses its `.events` file on demand, and `RebuildSheet` attaches it to the actor's sheet (or makes a sheet), after which `WriteSheet` drops the pushes the new sheet would start. (4) **The scene section follows the Misty rule instead of Flax's query:** a scene names itself in the `EventManager.SceneName` field (the field `restart scene` already uses), a save takes that name plus every additive overlay the runtime added, and a load reloads by that name through `SceneManager` — no build list is read, and a save with no name simply keeps the current scene. (5) **A load of a named level waits for the reload.** A Misty scene load finishes between frames, so applying the save in the same tick put the state on the actors the reload was about to replace — they were destroyed and the loaded game came up as the authored scene. `LoadGameWord` now starts `LoadSceneAsync`, keeps the save, and `TickPendingLoad` (first thing in `Tick`) applies it one tick after the load reports done, so the reloaded actors have registered their sheets. A level that never finishes is dropped after 10 seconds with one sentence; a save with no level name applies at once. The deferred path never goes through `LoadScene`, so it sets the runtime's `SceneName` itself when it applies (`SceneNaming.AfterLoad`), and the synchronous bridge path sets it too — a save after a load into another level names the new level, and `restart scene` reloads it. Harness +7, **941 `ALL OK`**. Source: `Runtime/SaveFile.cs`, `Runtime/SaveSnapshot.cs`, `Runtime/SaveActors.cs`, `Runtime/SaveSpawns.cs`, `Runtime/SaveItems.cs`, `Runtime/SaveGames.cs`, bridge in `Bridge/FlaxActions/FlaxActions.Scenes.cs` (+ `FlaxActions.Execute.cs` save/load).
- [x] **UI gaps:** **Done (code) 2026-12-12 for the art half; the rest stays in 62h.** (1) **`set image of <thing> to "<sprite>"` now runs.** Misty's `Image` has a colour and a fill amount but no sprite, no `Sprite` type and no asset loader, so the art is scene content — the same rule `set cursor` already follows: a hidden child actor of that box named `Sprite_<name>`, and the line shows it and hides the box's other `Sprite_*` children (case ignored; an empty name clears the art; a name with no child warns once). New engine-free `UiSprites.cs` owns the naming, and `SetImageOf` in `EventRuntime.Ui.cs` does the switching. (2) **`set portrait of` draws art now.** It used to write the sprite name into the portrait box's `Text`; it goes through the same `SetImageOf`, so a dialogue `@portrait` really changes the picture. (3) **What stays out, and why:** `when <thing> is hovered` is still a 3D raycast only, and dynamic icons (59e) and pointer drag-and-drop (59i) still need a UI hover/pointer API the engine does not have (62h). Harness +3, **944 `ALL OK`**. Source: `Bridge/FlaxActions/FlaxActions.Ui.cs`, `Runtime/UiHitTest.cs`, `Runtime/UiTooltipTargets.cs`.
- [ ] **Per-sheet globals (architecture):** economy/objectives/fog/cursor globals live per sheet, so cross-sheet reads see 0 until a save-merge (:877,1877). A shared-globals task is optional new design, not a port. Source (what Flax had): one shared store in `Runtime/EventVariables.cs` + `Runtime/EventRuntime.cs`.
- [x] **Stale docs:** **Done 2026-12-12.** `misty-eventmanager-porting.md` is rewritten from this section: the API mapping gained the rows the MVP table lacked (prefab path, run-time clips, mixer, sprite, Canvas, animation events), word coverage now states the real numbers (132 action verbs, 103 trigger kinds, 71 condition kinds, 480 registry rows) and points at `WordRegistry.cs`/`keywords.html` for the caveats, the architecture describes the 40-file partial runtime, the engine-free `Game` classes and the two checks, the caveats are the engine limits, and "what is still open" is §62d/§62e/§62f/§62h/§62i. The old "Deferred (not in MVP)" list is gone. `README.md` was checked against it: the title and intro no longer call the port an MVP subset, the word tables are titled a quick look with the registry as the full list, the layout gains the partial-file and engine-free-class note, and **Known gaps** is rewritten from the same section — no asset loading at run time, no mixer, no Canvas/RectTransform (image art is a `Sprite_<name>` child), Canvas hover/tooltips/focus/drag-and-drop absent, no animation events, the FPS/stealth/hacking cluster and scale pathfinding not ported, the world-space-only minimap, the Play-mode debt, and the path/key limits. Two stale rows were fixed on the way: `stop moving` is a real halt that keeps the queue (not a no-op), `when <thing> is hovered` says it is a 3-D raycast only, and the old "bullet is a static clone" gap is deleted (`Bullet.events` moves at `my BulletSpeed`). No code changed, so the harness and `SheetSweep` stay at 1015 `ALL OK` / 106 sheets, 0 unreadable.

#### 62h — Engine-API-blocked (do not schedule as work; revisit when Misty grows the API)

- [ ] A per-control focus read and text-field activation (no `Control.IsFocused`, no `ActivateInputField`). `focus <thing>` now takes the engine's `EventSystem` selection when the actor holds an Input Field, Button or Slider and is otherwise the logical focus (32a-2); what is missing is reading a control's own focus and asking a field to start editing. Flax source: `Bridge/FlaxActions/FlaxActions.Ui.cs` (+ `Runtime/FocusNavigation.cs`).
- [ ] UI hover / tooltips on Canvas controls (`when <thing> is hovered`, `set tooltip of …` warn-only, `WordRegistry.cs:466`). Flax source: `Runtime/UiHitTest.cs`, `Runtime/UiTooltipTargets.cs`, `Bridge/HoverBoxView.cs`.
- [ ] Pointer drag-and-drop for the 2-D grid (§59i, :2227) — needs `RectTransform` rects/corner access or a UI raycast; asked of the Misty dev 2026-12-09. Click-then-click (`hold inventory slot` + `move held item`) is the shipped equivalent. Flax source: `Runtime/GridInventory.cs` (model, ported) + `../New/Task_FPS.md` Phase 6 Part C (drag design).
- [ ] Dynamic item icons (§59e) — needs an `Image` texture/sprite setter; scene-template icons (`Icon<base>`) are the current route. Flax source: `Runtime/Items.cs` (note: Flax `ItemData` has no icon field — icons are port-added data, :2223).
- [x] ~~`when anim "<name>" hits "<marker>"` — no Animation Events / clip-state query in the preview.~~ **Closed 2026-12-11:** the trigger no longer needs engine events. The sheet writes the marker's time on the play (`hits "<marker>" at <n>%`), and the poll times it like `reaches <n>%`; see the 62b entry. Not a real Marker Anim Event, but every promise the registry makes is code. Flax source: `Bridge/MarkerAnimEvent.cs`, `Runtime/Triggers.cs` (`AnimMarker`).
- [x] ~~`stop anim` / `set anim speed` / root motion / parameter enumeration — no such `Animator` members.~~ **Landed 2026-12-15 with the full Animator API:** `stop anim`, `set anim speed`, `set root motion on/off` (plus `EventSheet.OnAnimatorMove` root-motion forwarding) and `Animator.parameters` kind checks in `WriteAnimParam`/`AnimParamOf` all run; see §30. Flax source: `Bridge/FlaxActions/FlaxActions.Anim.cs`, `Runtime/AnimPlayback.cs`, `Runtime/RootMotion.cs`.
- [ ] Screen-space minimap panel (no Canvas creation, no `targetTexture`/viewport rect) — world-space panel is the design (§61). Flax source: `Bridge/MinimapView.cs`, `Runtime/Minimap.cs`.
- [ ] Animation Events on a clip (`Bridge/MarkerAnimEvent.cs`), moved here from 62f on 2026-12-14 — a clip asset's event list is editor-only in Flax and has no counterpart here; `play anim "<name>" length <s> hits "<marker>" at <n>%` is the shipped path for `when anim "…" hits "…"`. **Narrowed 2026-12-15:** the legacy `Animation` component's clip events now reach C# methods by name, but the Animator API still exposes no clip-event list and no sheet-trigger bridge exists, so authored-percentage `hits` (timed against engine normalized progress) remains the shipped path.

#### 62i — Content sheets, RTS parity, tests and verification debt

- [ ] **Flax `GameFiles/` content sheets not copied** — source dir `../New/EventManager/EventManager/Source/Game/GameFiles/` (~100+ sheets; Misty ships ~85 mostly `*Test.events` + data files + `Player`/`Enemy`/`Bullet`/`Door`/`Innkeeper`/`InventoryDemo`). Notably: `FPS_Player`/`FPS_Controls`/`FPS_Security`, `Platformer(+_Controls)`, `TK_Player`/`TK_Gunner`/`TK_Enemy`/`TK_Bullet`, `Marine`, `HighTemplar`, `Barracks`, `CommandCard`, `Vendor`, `Hacking`, `Lockpick`, `Security`, `Guard`/`Guard_fps`, `Zombie`/`Turret`/`Boss`/`Civilian`, `hero_rpg`/`enemy_rpg`/`wizard_rpg`/`skeleton_rpg`/`orc_rpg`/`RPG_Duel`/`Progression`/`Give_exp`, `Arcade_Enemy`/`Arcade_Spawner`, `Player_Augs`, `Player_Stealth_fps`, `SelfTest*`, `RTS_Camera`, `Map`, `Loot`, `Upgrades`, `Consequences`, `Environment*`, `Melee*`, `MuzzleFlash`/`Blood`/`Explosion`/`Fireball`, `test/*`. Many are blocked on 62a (`damage`/`aim`/`loot`) — port the verbs first, then the sheets (cm→m).
- [ ] **RTS parity items with no task home** (:2304–2311): Task 25 enemy AI (brain loop, economy/workers, AI construction/production, army, difficulty/style) — biggest gap; Task 19 example RTS sheets (StarCraft/Red Alert/Homeworld style); Task 20 acceptance/polish pass; Task 29E command-card *content* (gates exist: `can train`, `queue has room`, `can research`); Task 27F ability content (`Marine` stim, `HighTemplar` psi storm, `Barracks` research, `bind` card). Source: `../New/tasks_RTS.md` (+ `../New/Docs/rts-event-manager-support.md`); Flax content models in `GameFiles/Marine.events`, `GameFiles/HighTemplar.events`, `GameFiles/Barracks.events`, `GameFiles/CommandCard.events`.
- [ ] **§56 engine-free core + Flax test suite:** TODO (:2071). Grow `IEventWorld` (56a), move bridge files (56b), extract `Core/` (56c), `FakeWorld` smoke (56d), then port `New/EventManager/EventManager/Tests/` (Flax layering being restored: `Source/Game/Runtime/` + `Source/Game/Events/` compile with zero `FlaxEngine` refs and drive the real runtime on `Tests/Fakes/FakeWorld.cs`, :2074) (`Program.cs`, `Harness/`, `Fakes/`, `Domains/*` — incl. `AugTests`, `HackingTests`, `StealthTests`, `SecurityTests`, `AxisConstraintTests`, `SelfTestTests`, `WordAuditTests`) (56e). Until then the net is `My project/Tools/EventHarness` + `Tools/SheetSweep`.
- [ ] **§48f `AdventureTest.events`** + scene (walk→look→take→talk→choose→use) — prereqs (Task 59, 32 gates) have landed; `InventoryDemo` folds part of it (:2226). Flax content models: `GameFiles/Adventure_player.events`, `GameFiles/Adventure_game.events`, `GameFiles/Hotspot.events`, `GameFiles/Hotspot_door.events`, `GameFiles/Innkeeper.events` (+ `.dialog`, already ported).
- [ ] **§57 Play run:** the sheet (`GameFiles/EnemyStatesTest.events`, all ten states) and the scene (`Assets/Scenes/EnemyStatesTest.scene`) are authored and sweep-clean (:2109); what remains is watching the state walk in Play. Flax content models: `GameFiles/TK_Enemy.events`, `GameFiles/Enemy.events`, `GameFiles/Guard.events`, `GameFiles/Zombie.events` (stats via ported `Runtime/EnemyTypes.cs`). `flank` still has no `strafe`/`orbit`/cover word anywhere — new design, not a port (:2184).
- [ ] **Play-mode verification debt:** many slices are "verified headlessly; not run in Play" — selection click/drag (:861), resources (:879), orders (:929,940,956), production/research (:991,1010), fog (:1023), combat (:1044), two-player (:1056), save/load (:1720). §14 DoD Play items still unchecked (:1065–1067): acceptance probes, sample game end-to-end, hot reload in editor.
- [ ] **Parked bugs already noted:** bag panel sometimes visible at Play start after editor scene reloads (suspected `DontDestroyOnLoad` late registration; candidate fix: fire scene-starts for late sheets or re-hide groups on registration) — see Open notes 2026-12-11; covered-cell presentation rethink (Open notes 2026-12-11); `Ring` actor in `Inventory_demo.scene` has empty `EventFile` (set to `Ring` to demo F9 equip edges there).

#### 62j — Dialogue leftovers (§42/§48c/§48c-v2 done; three pieces missing)

Dialogue is otherwise ported near-verbatim: `Events/DialogueFileParser.cs` + `Events/DialogueFiles.cs` → `Parser/`, `Runtime/DialogueProgram.cs` → `Parser/DialogueProgram.cs`, `Runtime/DialogueLibrary.cs` → `DialogueLibrary.cs` (near-miss intact), `Runtime/DialogueRunner.cs` → `DialogueRunner.cs` (incl. the 16-hop guard), `Runtime/DialogueTalk.cs` → `DialogueTalk.cs`, `Runtime/VoiceChannel.cs` → `VoiceChannel.cs`, `Runtime/Choices.cs` → `Dialogue.cs` (`ChoiceManager` — note Misty's `Dialogue.cs` is Flax's `Choices.cs`, not Flax's `Dialogue.cs`). `Innkeeper.dialog` + `Innkeeper.events` are ported. Still missing:

- [x] **Backlog** — port `Runtime/Backlog.cs` (`BacklogManager`: history that survives a scene change, `BacklogLimit` global, default cap 100, bridge paints the newest lines into `BacklogRow<n>` labels). Today there is no `BacklogManager` and the `AddBacklogNode` handler only logs (`EventRuntime.cs:3303–3306`), while `Parser/WordRegistry.cs:471` promises the history/rows/cap and `GameFiles/Innkeeper.events` relies on it (4 lines). Painting can reuse the list machinery (`PaintList`/`SetTextOfActor`). **Done 2026-12-12:** `Backlog.cs` copied verbatim; the handler appends (blank lines skipped, Flax-style) and repaints through `PaintBacklog` — the newest `Recent(rowCount)` lines into `BacklogRow1..n` via `PaintList`, anchored newest-last like Flax, with Flax's warn-once when no rows exist; unfilled rows blank rather than hide (Misty finds rows among active actors only). History also repaints when a sheet registers, as Flax's scene-start repaint. Harness +9 checks, `ALL OK`; sweep clean.
- [x] **`DialogueState` / complete `clear dialogue`** — port `Runtime/Dialogue.cs` (per-sheet record of the labels a dialogue typed into + who set the speaker, so `clear dialogue` takes back exactly what that sheet wrote). Misty has no `DialogueState`; `ClearDialogue` (`EventRuntime.cs:5683–5703`) cuts voice, hides choice buttons and raises `DialogueEnds`, but never clears the typed label or `SpeakerLabel`/`Speaker` — despite registry row 474 promising the speaker is dismissed. Because `-> end` closes compile to the same `ClearDialogueNode` (`Parser/DialogueFileParser.cs:230`), conversations also leave the last line and speaker on screen. **Done 2026-12-12:** `DialogueState.cs` copied verbatim (Flax's `Runtime/Dialogue.cs`; named apart from Misty's `Dialogue.cs`, which is Flax's `Choices.cs`). Hooks: `RunTypeText` remembers its label, `set speaker` marks the speaker, `ClearDialogue` now cancels the sheet's typing without `text finishes`, empties remembered labels, clears `Speaker`/`SpeakerLabel` only when this sheet wrote them, and forgets the sheet (also on `Remove`); like Flax, a manual clear does not raise `DialogueEnds` — only the runner's close does, once. Harness +7 checks, `ALL OK`; sweep clean.
- [x] **`DialogueAudit`** — port `Runtime/DialogueAudit.cs` (183 lines: load-time warnings for unreachable nodes and jump-only circles, plus gate-variable collection for typo checks; `DialogueLibrary` calls it at play time). Misty has no audit class and `DialogueLibrary` calls none — a dead node or jump circle in a `.dialog` file loads silently (the runner's hop guard still closes the conversation instead of hanging, so this is a warnings gap, not a hang). Engine-free, port is mechanical; wire the warnings into `DialogueLibrary` load + `Tools/SheetSweep` like the 57b state check. **Done 2026-12-12:** `DialogueAudit.cs` copied (`AddGateName` remapped to Misty's `ConditionNode.Target.Owner/Name`); the audit call restored in `DialogueLibrary.Load` (file now identical to Flax); `SheetSweep` walks shipped `.dialog` files and fails on audit warnings/parse errors and on gates over a `my` value no shipped sheet/`@flag` sets. Harness +11 checks, `ALL OK`; sweep clean (1 dialogue, 0 findings).

Already covered elsewhere, no new work filed here: `set portrait of` and `@voice` (the clip channel plays a bank actor and warns once when none exists) are both in 62g; Flax content sheets `GameFiles/ChoiceA.events`/`ChoiceB.events` not copied and the `Tests/Domains/Dialogue*Tests.cs` suites unported (both in 62i / §56).

**Suggested order:** 1) §38a damage/aim (+`HealthLow`/`AimPicked`) — unblocks most combat content. 2) §32b + 32c-1 and the small missing triggers in 62b. 3) §38f loot → content sheets. 4) §47 SelfTest — pays off for all later porting. 4b) Dialogue leftovers (62j) — backlog + `DialogueState` are small and unblock the `Innkeeper` panel. 5) §58 animator parameters (API exists; needs authored controllers). 6) §56 then the Flax test suite. Blocked items (62h) stay warn-once until the Misty API grows.

**Acceptance for this task:** every unchecked box above is either implemented (with harness checks + `SheetSweep` clean + a `*Test.events` sheet where the section names one) or explicitly closed as engine-blocked with the registry row saying so; no word in `WordRegistry.cs` promises behaviour no code has.

### 63 — Maintenance: split `EventRuntime.cs`

**Status: in progress.** Reviewed 2026-12-11. **Step 1 done 2026-12-11:** player members moved to `EventRuntime.Players.cs` (292 lines, body byte-identical), harness 836 `ALL OK`, sweep clean. **Step 2 done 2026-12-11:** audio, actor and spawn members moved to `EventRuntime.Audio.cs` (124), `EventRuntime.Actors.cs` (213) and `EventRuntime.Spawn.cs` (202), bodies byte-identical; core 6,929 lines; harness 836 `ALL OK`, sweep clean. **Step 3 done 2026-12-11:** body, trigger poll and matching members moved to `EventRuntime.Body.cs` (687), `EventRuntime.TriggerPoll.cs` (921) and `EventRuntime.Matching.cs` (375), bodies byte-identical; core 4,976 lines; harness 836 `ALL OK`, sweep clean. **Step 4 done 2026-12-11:** `RunEvent`/`RunBody`/`RunStatement` moved to `EventRuntime.Statements.cs` (713) and `Execute` to `EventRuntime.Execute.cs` (1,415), bodies byte-identical; core 2,868 lines; harness 836 `ALL OK`, sweep clean. **Step 5 done 2026-12-11:** items, lists and UI members moved to `EventRuntime.Items.cs` (777), `EventRuntime.Lists.cs` (290) and `EventRuntime.Ui.cs` (680), bodies byte-identical; core 1,151 lines; harness 836 `ALL OK`, sweep clean.

**Step 6 done 2026-12-11 — section complete.** Anim members moved to `EventRuntime.Anim.cs` (232), `TickCamera`/`MoveRelative` added to the existing `EventRuntime.Camera.cs` (431), seven unused `using` lines removed (checked one by one with the harness build), bodies byte-identical. Final sizes: `EventRuntime.cs` 869 lines, largest file `EventRuntime.Execute.cs` 1,414 (the action switch, kept whole by the plan's rule), all others under 1,000. Harness 836 `ALL OK`, sweep clean. Follow-up left as its own task: split `Execute`'s switch into per-verb-family helpers.

`My project/Assets/EventManager/EventRuntime.cs` is **7,716 lines and 335 members**. Nineteen partial files already hold the newer systems (`Orders`, `Production`, `Combat`, `Camera`, `Save`, `Selection`, `Minimap`, …), so the pattern exists — the main file is the older core that kept growing. A member is hard to find, and a change is hard to review.

**Goal:** move code, do not change it. Same class (`public partial class EventRuntime`), same names, comments and access. Each step is a pure cut-and-paste into a new `EventRuntime.<Name>.cs`, one step per round, with a local commit. Any real fix found on the way is a separate commit.

**Checks after every step:** `dotnet run --project Tools/EventHarness` → **836 `ALL OK`**; `dotnet run --project Tools/SheetSweep` → 90 sheets, 0 unreadable; both exit 0. The harness compiles `Assets/**/*.cs`, so no csproj change. Unity writes the `.meta` file on import.

**Planned files** (line numbers are today's; they move as steps land). The ranges are inclusive and disjoint: every member goes to one file, and the doc comment above a member moves with it.

| File | Moves | Now |
|---|---|---|
| `EventRuntime.Players.cs` | player bindings (`keyBindings`, `capturing`, `captureTarget`, `bindingsVersion`), player slots (`PlayerState`, `players`, `playerWatches`, `AllJoinedPlayersDead`, `Player`, `PlayerActor`, `BindPlayerActors`, `TickPlayers`, `PlayerNumberOf`, `PlayerKillVersion`), damage attribution (`AttackerOf`…`CreditKillFor`), `PlayerNear`, binding words | 557–836 |
| `EventRuntime.Body.cs` | push physics, crouch/pace, stamina, climb, grab, warp, nearest/face/wall, wander/still, air/jump/land constants and verbs | 1301–1838, 1901–2039 |
| `EventRuntime.Audio.cs` | heard-sound memory (`RecordSound`, `Heard`, `HeardNew`), `UpdateAudio`, `EmitShotSound` | 500–556, 1875–1899, 6802–6819 |
| `EventRuntime.Actors.cs` | spawned roots, `SheetForActor`, `ResolveThing`, `NameIs`, `ResolveActor`, `FindLight`, particle reads | 393–430, 6880–7034 |
| `EventRuntime.TriggerPoll.cs` | `WireSlotButtons`/`WireRowButtons`/`WireButtonTriggers`/`BroadcastButtonClick`, `PollTriggers`, pick and UI-trigger helpers, arrival, resource changes, `PollWatch`, `BecomesFires`, `keysDown`, `PollKeyEdges`, `EnqueueKey` | 1069–1208, 2040–2553, 2690–2882, 3248–3308 |
| `EventRuntime.Matching.cs` | `Matches`, building-edge match, `ExtraConditionsPass`, `SendMessage`, `TryResolveMessageTarget` | 2883–3246 |
| `EventRuntime.Statements.cs` | `RunEvent`, `RunBody`, `RunStatement` | 3309–4011 |
| `EventRuntime.Execute.cs` | `Execute` | 4012–5416 |
| `EventRuntime.Items.cs` | cursor, inventory, bag add/take/room, equip, vendor, buy/sell, `TickCursorArt` | 5417–6157, 7340–7364 |
| `EventRuntime.Ui.cs` | UI reads (`FindInputField`…`PollSliderValue`), dialogue choice (`ShowChoice`/`PickChoice`/`ClearDialogue`), combine/use, `SetTextOfActor`, `SetText`/`SetButtonEnabled`/`SetGroupVisible`/`SetSlider`/`SetProgress`/`SetControlColor`, type-on text (`RunTypeText`/`TickTyping`), `PollChoiceKeys` | 2555–2688, 6158–6387, 7035–7338 |
| `EventRuntime.Lists.cs` | list and grid painting, icon pools, row/slot lookups | 6388–6673 |
| `EventRuntime.Spawn.cs` | `SpawnAction`, item/bullet stamps, clone variables, `ExecuteSetWeapon`, `ExecuteReload`, `ResolveWeaponName` | 6674–6801, 6820–6879 |
| `EventRuntime.Anim.cs` | animation ticks, anim marker polls, `FindPlay`, `TickPlatforms`, `Ease` | 7428–7646 |
| `EventRuntime.Camera.cs` (exists) | `TickCamera`, `MoveRelative` | 7366–7426 |

`EventRuntime.cs` keeps the rest: state fields, constructor, `Add`/`Remove`/`Tick`, `RaisePush*`, `Normalize`/`Read*`/`Write`/`Resolve`, `EnsureBuilt`, `Alive`, `SwapSheetProgram`, `WarnUnknownTrigger`, `ResumeWaits`, mirror writes, `DrainPushes`, the warning sets, and the shared static helpers at the end (`TryParseColor`…`ApplyOp`, 7648–7716).

**Rules for the moves:**
- `Execute` (1,405 lines) moves first as one file. A later step may split its switch into per-family helpers (movement, orders, items, dialogue, camera, stats) — that changes code, so it is its own task with its own checks.
- Do not rename or merge the partial files that already exist. Do not touch `Triggers.cs` / `TriggerTypes.cs` (the classifier is separate from polling).
- A private field moves with its methods only when one or two files use it; a field used by 3+ files stays in `EventRuntime.cs`. The same rule for the shared warning sets and caches.
- `using` lines go to the file that needs them; remove the ones the core no longer uses in the last step.

**Steps:**
1. `Players` (smallest, about 280 lines) — proves the move and the checks.
2. `Audio`, `Actors`, `Spawn`.
3. `Body`, `TriggerPoll`, `Matching`.
4. `Statements`, `Execute`.
5. `Items`, `Lists`, `Ui`.
6. `Anim`, and `TickCamera`/`MoveRelative` into the existing `EventRuntime.Camera.cs`.
7. Final pass: unused `using` lines, every file under ~1,200 lines, harness and sweep still pass.

**Acceptance:** the 13 new files plus the added camera members hold everything listed, moved unchanged; `EventRuntime.cs` is under ~1,500 lines; the harness reports `ALL OK` at the same check count; `SheetSweep` is clean; no port bullet and no registry row changes; `git log` shows one move per commit, with no behaviour change.

### 64. Arcade foundations — tile movement, collider-event triggers, gone-edges, dynamic ticks

**Status: DONE 2026-12-12 (64a–64d implemented; acceptance sheets shipped, Play pass pending scene authoring).** Review of what the arcade classics need (Pacman, Bomberman, Snake, Pong) found all four buildable today: bomberman via `place — on grid`, `wait`, `explode radius <r>` / `damage area — for radius`; snake via `every <n> seconds` + per-segment `teleport` chains; pacman via 4-direction `move` + `touches` pellets + `add buff` frightened timers; pong via Rigidbody paddles/ball or `push` + `bounce`. These sub-tasks close the four gaps that now need authored workarounds:
- [x] 64a **Tile/grid movement.** `step <n> cells [forward|left|right|back]` — snap onto the nearest cell of a shared grid (cell size from the `GridSize`/`my CellSize` global, default 1 m; reuse 13.7d's `BuildGridSize` machinery where it fits), facing the step direction; `snap to grid` as a standalone verb; refuse the step when a `wall`-tagged actor occupies the target cell. Kills the continuous-movement authoring Pacman and Snake lean on today. **Done 2026-12-12:** new `EventRuntime.Arcade.cs` partial. `step` hops facing-relative (dominant axis), lands on the target cell centre, faces the step direction, and refuses (warn-once, no move/turn) when a `wall`-tagged actor is in the target cell; `snap to grid` settles in place. Cell size resolves `my CellSize` → `GridSize` → `BuildGridSize` → 1 m in its own resolver — `ResolveGridSize` and building placement untouched. Registry rows are bare `step`/`snap` (the parser dispatches on the bare first word). Harness +9 checks (parses, resolver order, cell indexing), `ALL OK`; sweep clean. Step movement itself is Play-visible only.
- [x] 64b **Collider-event triggers.** The engine exposes `OnCollisionEnter/Exit` and `OnTriggerEnter/Exit` (3D and 2D) to C# scripts but EventManager never subscribes — `touches`/`overlaps` are distance polls. Bridge the callbacks and classify `when me collides with <thing>` (enter edge) and `when me stops colliding with <thing>` (exit), keeping the distance polls as fallback so existing sheets do not change meaning. **Done 2026-12-12:** new `ColliderRelay.cs` MonoBehaviour forwards all eight contact callbacks (solid + trigger, 3D + 2D) to `EventRuntime.RaiseColliderContact`, which pushes `Collides`/`StopsColliding` on the owner's sheet; the relay attaches in `Add` only to actors whose sheets use the new triggers, so other scenes are untouched. `with any` takes every contact; `with wall` takes wall-tagged geometry. `touches`/`overlaps` polls unchanged. Harness +4 classify checks, `ALL OK`; sweep clean. The edges fire only with authored colliders in Play — headless verification is classify-only.
- [x] 64c **Gone-edges.** `when <thing> is destroyed` for arbitrary actors (today only buildings have it) and `when all <thing> are gone` / `when no <thing> is left`, replacing the `enemy type` + `when all enemies dead` workaround pellet-clear and snake-tail logic use. **Done 2026-12-12:** single-word names keep the building push edge (unchanged classify), and the `destroy` verb now raises that same push for any actor it removes, so `when Pellet is destroyed` hears verb kills; multiword names poll (`ThingDestroyed`, existed→gone, re-arms on respawn); `all <thing> are gone` / `no <thing> is left` share one poll edge (`AllGone`, count-by-name incl. numbered clones reaching zero, never fires on a scene that starts empty). Edge rules extracted as public statics for the harness (+6 checks, `ALL OK`); sweep clean.
- [x] 64d **Dynamic tick interval.** `every my Tick seconds` re-reading the interval on each re-arm (or `set every interval to <n>` inside the block), so snake speed-ups and pacman ramps stay in-language instead of the buff/time-scale workaround. **Done 2026-12-12:** the variable form only (no `set every interval` alias). Classify accepts a value between `every` and `seconds` (`my Tick`, bare name = global, or a number) and stores it as `WatchTarget`; the poll re-evaluates it every check, so shrinking fires sooner and growing delays. An unset value reads 0 = fires every tick, like `every 0 seconds`. Literal intervals unchanged. Parser shape `when every <thing> seconds` registered alongside. Harness +3 checks, `ALL OK`; sweep clean.
- Files: `Actions.cs` (step/snap), `Triggers.cs` / `TriggerTypes.cs` (collider + gone kinds), `Conditions.cs`, `Parser/WordRegistry.cs`, `EventRuntime.cs` + a new partial for the callback subscription, `GameFiles/SnakeDemo.events`, `GameFiles/PacmanDemo.events`, `GameFiles/PongDemo.events`.
- Source: engine message list in `My project\Library\ScriptAssemblies\build\MistyEngine.cs` (`OnCollisionEnter` naming table) and the porting-fidelity note under Open notes: there is no arcade task doc in the Flax tree — this is port-native work, so document each verb's semantics in `keywords.html` rather than citing a Flax file.
- Acceptance: `SnakeDemo.events` ticks, steps cell to cell, grows on food touch, dies on self/wall touch, and speeds up through a variable interval; `PacmanDemo.events` moves in four directions on key edges, eats pellets with `touches` + `destroy` + `add`, frightens ghosts with a timed buff, and clears the level on the gone-edge; `PongDemo.events` moves two paddles on per-player binds and scores + respawns the ball on a goal-zone touch. **Sheets shipped 2026-12-12** (`SnakeDemo`/`PacmanDemo`/`PongDemo` + `PongPaddleL`/`PongPaddleR` — key binds can't be told apart by actor name from one sheet, so paddles got their own small files; each header lists its scene contract: actor names, colliders/tags, facings). Sweep clean (99 sheets). **Play acceptance pending:** author the contract actors and watch each demo — Snake's segment follow-chain is scene-side authoring, noted in its header. `keywords.html` rows added for every new word (step/snap, collides edges, all-gone, variable every). Bomberman set added at the same sitting (`BomberDemo` player + `BomberBomb` fuse/`explode cross 2` + `BomberEnemy` hunt + `BomberCrate`, sweep clean at 103 sheets; its level-clear edge is `when no Enemy is left`). The bomb uses `explode cross <n>`, the port-native Bomberman variant of `explode`: flame cells on the grid stopped by `wall`-tagged cells and after the first crate, 1 stamped damage per flame cell (the radius form reaches through walls and stamps no number); `Explosion` template clones once per flame cell.

### 65 Engine gaps for arcade/board games (Tetris, Mario, Flappy Bird, Chess)

## 1. Grid/board queries (unblocks Tetris + Chess)
- [ ] Add value reads for a piece's grid cell: `my cell x`, `my cell z` (cell index, not metre position), resolving through the same `ArcadeCellSize` chain (`my CellSize` -> `GridSize` -> `BuildGridSize` -> 1 m).
- [ ] Add condition: `cell <x>,<z> is occupied [by <thing|any>]` — true when any actor (optionally tag/name-filtered) stands on that grid cell, matching the occupancy test `step` already uses.
- [ ] Add condition: `cell <x>,<z> is free` (negation form of the above).
- [ ] Add value: `count of <thing>` (e.g. `count of Block`), so a sheet can ask how many actors of a name exist right now — needed for row-fullness tests and inventories of pieces.
- [ ] Add value: `count of <thing> in row <n>` (and `in column <n>`) — the row-scan that Tetris line clears and chess rank/file checks need.
- [ ] Add action: `move <thing> to cell <x>,<z>` — teleport a named actor to a cell centre, not just `me` (`step` only moves the acting actor, by facing).

## 2. Loops in the sheet language (unblocks Tetris line clears, general authoring)
- [x] Support `repeat <n> [times]` / `end repeat` blocks in `EventParser` + `EventRuntime.RunBody`, with a per-sheet repeat cursor so nested triggers can't corrupt it.
- [x] Support `repeat for each <thing>` — iterate the actors with that name/tag, binding each as `me` (or as `other`) for the block body; used by clear-row and settle-columns logic.
- [x] Support `repeat while <condition>` with a tick-bounded iteration cap (like the dialogue runner's 16-hop cap) so a bad sheet warns instead of hanging the frame.
- [x] Expose the loop counter as `my repeat index` inside the block so sheets can compute cell coordinates (`set X to my repeat index`). **Done 2026-12-13:** indent-closed blocks (no `end repeat` needed — dedent closes, like `if`). `repeat for each` binds as `other` (never `me`, so `my` locals keep meaning this sheet), snapshot at entry, name-or-tag match. `repeat while` re-reads its condition per pass, capped at 1000 with a warn-once. `my repeat index` is saved/restored around nested loops. Suspension: a `wait` inside a loop rides the usual `PendingRun` with a `RepeatFrame` chain (innermost first) and resumes mid-loop, then unwinds outward through the enclosing bodies; `stop` aborts frame-less as before. Harness +9 checks (parser attach/shapes/refusals + spec reads), `ALL OK`; sweep clean. Loop execution over live actors is Play-verified.

## 3. Piece rotation (Tetris)
- [ ] Extend `turn` with grid-snapped rotation: `turn by 90 [on grid]` — rotate `me` and its parented children by exact quarter turns, then `snap to grid` every child so blocks stay cell-aligned.
- [ ] Add condition `me fits [at cell <x>,<z>]` — footprint trial like `GridInventory.TryPlace` but against world grid occupancy, so rotation/kick logic can be authored in sheets instead of C#.

## 4. Falling pieces (Tetris)
- [ ] Add action `fall <n> cells [speed <n>]` or extend `step` with a `down` direction that ignores facing, so gravity descent is cell-quantised rather than continuous movement.
- [ ] Add trigger `when me lands` — fires the tick a cell-below test first refuses (block or floor), the lock event a falling piece needs.
- [ ] Add action `lock to grid` — freeze the acting piece: clear its fall state, tag its blocks so occupancy queries see them as settled board cells.

## 5. Line clear / board mutation (Tetris)
- [ ] Add action `clear row <n>` — destroy every actor occupying that row (reuse the actor scan from the Bomberman blast) and raise a `RowCleared` push carrying the row number in `PushSignal.Name`/slot.
- [ ] Add action `settle column <n>` — move each actor above a cleared row down by one cell; composable with `repeat for each` if preferred, but a verb keeps sheets short.
- [ ] Add trigger `when row <n> is full` — enter-edge of the row's occupancy count reaching `GridWidth` (or the global the sheet declares).

## 6. Turn manager (Chess + any board/turn game)
- [ ] Add action `end turn` — advance a `CurrentPlayer` global (1 -> 2 -> 1, or over `PlayerCount`), and raise a `TurnStarts` push to every sheet carrying the new player number.
- [ ] Add trigger `when my turn starts` / condition `my turn` — per-actor gate reading the actor's `my Player` against `CurrentPlayer`, so only the mover's sheet runs.
- [ ] Add trigger `when turn <n> starts` — the global form, for HUD/clock sheets.
- [ ] Add condition `me belongs to player <n>` if not already readable via `my Player`, so capture rules can compare sides.

## 7. Move legality helpers (Chess)
- [ ] Add condition `path from <thing> to cell <x>,<z> is clear` — straight-line (orthogonal/diagonal) occupancy scan between the two cells, the rook/bishop/queen test.
- [ ] Add condition `cell <x>,<z> is occupied by friend|enemy [of me]` — side-aware occupancy for capture vs. blocked moves.
- [ ] Leave piece move-pattern legality (knight L, pawn rules, check/checkmate) to authored sheets on top of the above primitives; do not bake chess rules into the engine.

## 8. Already covered — verify with a smoke scene, no new verbs needed
- [ ] Mario: confirm `jump` / `jump again` / wall jump / bounce / moving platform / checkpoint / respawn / camera follow / `next level` chain end-to-end in one test scene.
- [x] Flappy: confirm gravity fall + `jump`, `spawn` on `every <n> seconds`, `when me collides with` death, `PlayerScoreChanges` scoring in one test scene. **Sheet shipped 2026-12-12, Play confirmation pending scene authoring:** `FlappyDemo.events` (bird — `jump again` flaps under authored Rigidbody gravity, dies on `collides with Pipe`/`Ground`, scores `Player1 Score` via the `ScoreGate` trigger child + prints on `when player 1 score changes`), `FlappySpawner.events` (2.2 s `spawn PipePair` cycling gap heights via marker teleports), `FlappyPipe.events` (tick-crawl left + timed self-destroy). Sweep clean (106 sheets). In-scene confirmation still owed: author Bird/PipePair/Ground/markers per the headers and fly it.
- [ ] Chess input: confirm click-select (`Clicked`, `select`), `move to cell`, `destroy` capture, and `when all <thing> are gone` win edge once tasks 1 and 6 land.

# Engine additions — round 2 (language, gameplay, tooling, data)

## 9. Language / authoring
- [x] Add `stop repeating` — early-exit verb for loop bodies (leaves the innermost `repeat`, continues the enclosing event), sibling to the existing `stop event`. **Done 2026-12-14:** sheet-held flag + repeat depth (survives `wait` suspension, cleared at fresh loop entry); takes effect mid-pass at the verb line, distinguishes from a genuine stop when the pass unwinds with no wait taken; resume chain treats it as innermost-frame-done. Outside any loop: no-op. Harness +1 check, `ALL OK`; sweep clean.
- [x] Add local scratch variables: `set local <name> to <value>` — scoped to the running event body, dropped when the block ends, so loop intermediates (`R`, `C`, `X`) stop leaking into actor/global variable space. **Done 2026-12-14:** scratch table lives on the run's `EventContext` (fresh per event run, carried across `wait` on the `PendingRun`); `my <name>` reads scratch first (spacing/case-insensitive keys), plain `set my`/`add` writes through while the slot lives, so loop code keeps one spelling. Parser raw-escape like `set visibility to` (multiword names OK). Harness +4 checks (parse ×2, read precedence, write-through), `ALL OK`; sweep clean.
- [x] Add arithmetic in value positions: `set X to X + 1`, `set Score to Rows * Columns`, `set Half to my Health / 2` — two-variable expressions parsed by `Expressions.cs`, with `add`/`set` kept as the plain forms. **Done (set/add landed earlier; remainder 2026-12-14):** standalone `+ - * /` tails now fold into one `ExpressionValue` in the three remaining positions — generic condition right sides (`my Health is higher than my MaxHealth / 2`), every action amount (`jump strength my Power + 2`, via `ReadAmount` — plain amounts keep their exact shape), and the `every … seconds` interval (`every 20 - my level seconds`, re-read per poll). Symbol operators only (no word `minus`); each operand segment keeps multiword names. Harness +7 checks incl. plain-shape regressions, `ALL OK`; sweep clean.
- [x] Add named blocks: `run "<name>"` jumps to a labelled body so several triggers share one block; reuse the dialogue jump-cycle audit to report infinite `run` chains at load. **Done 2026-12-14:** `== name ==` top-level labels (case-insensitive, duplicates fail load) + `run "<name>"` executing the block inline in the current context (depth cap 64, warn-once; missing block warns once, no-op). `NamedBlockAudit` reports cycles and unreachable blocks: load warnings in `EventManager` (load + reload) and failing SheetSweep findings — which also closes §11.1's unreachable-blocks sub-item. Harness +5 checks, `ALL OK`; sweep clean (0 run findings).
- [x] Add list verbs/values for grid boards: `add <thing> to list <thing>`, `remove <thing> from list <thing>`, value `row <n> of list <thing>` — a sheet-visible mirror of the existing `Row<n>` UI lists. **Done 2026-12-14:** value-first add (alias of `add row to list … with …`, same `AddListRowNode`), `remove <value> from list <thing>` (first case-insensitive match out, absent = silent no-op, repaint), and `row <n> of list <thing>` as a carried plain variable name answered live in `EventContext.Read`/`ReadMy` (parser special case like `description of`; amount positions too; outside the list reads empty). Harness +7 checks, `ALL OK`; sweep clean.

## 10. Gameplay
- [ ] Extend `end turn` with an order source: `set turn order to "Player1, Player2, AI1"` — more than two sides and skip-dead-player rules become data, not verbs.
- [ ] Add an AI pacing verb: `think for <n> seconds then end turn` — chess-bot and enemy-turn delays without per-frame polling.
- [x] Add high-score support: `set best score to <var>` gated on `Score is higher than BestScore`, plus trigger `when new high score` — Flappy/Tetris finish line. **Done 2026-12-14:** `set best score to <var>` (parser raw-escape like `set visibility to`, gated write to the `BestScore` global — first write always records) + `when new high score` poll enter-edge on the global rising (baseline on first poll, like `PlayerScoreChanges`). Harness +3 checks, `ALL OK`; sweep clean.
- [x] Expose `my level` as a readable value (the `set level to <n>` chain already writes it) so sheets scale difficulty: fall speed (`every 20 minus my level seconds`), pipe gaps, spawn rates. **Done 2026-12-14:** live special read beside `my state` — returns the `LevelNumber` global (0 silently when unwritten; a literal `my level` local is shadowed, as with `state`). Arithmetic inside `every … seconds` still awaits the §9.3 positions extension; `my level` works today in conditions and `set` values. Harness +3 checks, `ALL OK`.
- [x] Add parameterised camera follow: `camera follow me at height <n> depth <n>` — side-scroller vs. top-down framing becomes a sheet choice through the existing rig. **Done 2026-12-14:** `at height <n>` / `depth <n>` qualifiers (either order; `follow`/`follows` both spell) override just their offset axis over the captured-or-xyz offset — height metres above the target, depth metres behind. Existing `by <x> <y> <z>` and capture behaviours unchanged. Harness +3 checks (incl. xyz regression), `ALL OK`; sweep clean.

## 11. Tooling / trust
- [x] Add a load-time lint pass for event sheets (model on `DialogueAudit`): report triggers whose conditions can never pass, two triggers writing the same global, `bind`s pointing at variables nothing sets, unreachable named blocks. **Done 2026-12-14, in part:** the unset-watch check landed in SheetSweep — every `when <var> changes` (binds expand into these, so bind-to-unset lands here too) whose variable no sheet in the folder writes (`set`/`add`/`deduct` targets + `var`/`const` declarations count) is a failing finding; shipped folder clean (0), negative-tested on watch and bind forms. The duplicate-global-write check was implemented, measured against the shipped sheets (12 findings, every one the normal reset-at-start/bump-by-events pattern, incl. two of this session's demo sheets), and dropped as noise. Never-pass-condition analysis was not built: beyond trivial self-compares it needs world state a static pass does not have. Unreachable named blocks landed with §9.4 (SheetSweep `run findings`).
- [ ] Add sheet hot-reload in play mode: rebuild one actor's `SheetInstance` when its `.events` file changes, preserving variable state where possible — the parser/runtime split already allows rebuilding one sheet.
- [x] Add a `watch <expression>` debug verb that logs the value only when it changes — quieter than `print` inside loops. **Done 2026-12-14:** `watch <value>` (one value via the amount reader: number, `my X`, `other's X`, bare name) logs `watch <words> = <value>` on first sight and on every change (`ValueBox.Same` compare, per-sheet table keyed by the written words). Harness +2 checks, `ALL OK`; sweep clean. (Found while here and fixed the same day: `print "x " + my Var` logged only the literal string — a top-level `+` now splits the line into live parts concatenated as text, plain prints unchanged; harness +3 checks.)
- [ ] Ship a self-test case per new primitive (loop counters, grid queries, turn manager, expressions) using the existing `expect` block machinery in `SelfTest.cs` — e.g. `repeat 3 times` + expect the counter to read 3.

## 12. Data / content
- [x] Support per-sheet declarations at the top of a file (`var <name> = <value>`, `const <name> = <value>`) — initialisation stops living in `when game starts`, and save/load can snapshot declared game-state variables without guessing at ad-hoc globals. **Done 2026-12-14:** parsed at top level in file order (multiword names allowed; missing `=`/name/value fail at load). `var` initialises the registering actor's local once (each clone afresh; hot reload never re-applies it); `const` writes the shared global at registration and again on swap. Values read once when applied, in file order. Saves already snapshot all globals/locals generically, so declared names needed no save change. Harness +4 checks, `ALL OK`; sweep clean.
- [ ] Add a `Movement.events` data table (rows like `Knight Shape L`, `Rook Slide 8`) — keeps chess move patterns out of both the engine and per-trigger condition chains.

## 13. Priority slice if only three land
- [ ] Arithmetic expressions (9, third item) — removes most future pressure for narrow verbs.
- [ ] Sheet hot-reload (11, second item) — makes every existing sheet cheaper to iterate.
- [ ] Event-sheet lint pass (11, first item) — catches authoring mistakes before play mode.


### 66. Oni-style TPS — third-person camera, combos, grabs/throws, range-based enemy AI

**Status: IN PROGRESS (2026-12-15) — 66a only.** `GameFiles/CameraRig.events`, `GameFiles/Crosshair.events`, `Assets/Scripts/ThirdPersonCamera.cs` and `Assets/Scripts/Crosshair.cs` are written; SheetSweep is clean, EventHarness is ALL OK, and the scripts compile with 0 errors. The runtime condition `… is in range of my aim target` (subject's own sheet supplies the reach) is added in `Conditions.cs` + `WordRegistry.cs`. The tps_ scene wiring waits for the scene name, and nothing is Play-tested yet. A Bungie-Oni-style third-person action game built on the existing EventManager vocabulary, now that the Misty 0.53 build carries the full C# Animator API (PR #25: `AnimatorStateInfo`/`GetCurrentAnimatorStateInfo` at `My project/Library/ScriptAssemblies/build/MistyEngine.cs:5380`/:5520, `IsPlaying`:5526, root motion `deltaPosition`/`ApplyBuiltinRootMotion`:5488-5494, `OnAnimatorMove` callback:4049, plus the long-present `CharacterController`:1345 and `NavMeshAgent`:1885). The EventManager integration already landed: `EventRuntime.Anim.cs` (`TickAnimPlays`/`RefreshAnimPlay` polling real normalized time per layer, `PollAnimReaches`/`PollAnimHits`, `AnimPercent01` engine-progress-with-timer-fallback, `ApplyRootMotion` via `EventSheet.OnAnimatorMove`), `AnimParams.cs` (parameter kinds, `FractionalTime`/`LoopIndex`), and the four triggers `when anim "<name>" starts|ends|reaches <n>%|hits "<marker>"` (`TriggerTypes.cs` AnimStarts/AnimEnds/AnimReaches/AnimHits). So combos and grabs are now **animation-driven** (hit frames from engine progress), not `wait`-guessed timers. Two caveats to design around: the `hits` marker's moment is the percentage authored on the play (`play anim "Attack" hits "impact" at 60%`) because the Animator API exposes no clip-event list to the sheet runtime (`EventRuntime.Anim.cs:239-245`) — Misty's clip animation events calling C# methods exist at engine level but are not surfaced as sheet words; and a legacy `Animation` clip play still needs `length <s>` for `reaches`/`hits`/`ends` (an `Animator` state reports its own length). Reference behaviour is Oni itself, now readable in the decompiled source at `https://github.com/hogsy/OniFoxed/blob/main/OniProj/OniGameSource/Oni_AI/`: `Oni_AI2_Combat.c` (range Long/Medium/Short/+Retreat with a behaviour table per range — Stare, HoldAndFire, FiringCharge, Melee, RunForAlarm, boss specials), `Oni_AI2_Melee.c` + `Oni_AI2_MeleeProfile.h` (move types Attack/Position/Maneuver/Evade/Throw, the combo table `AI2gMeleeAttackTable` — "P", "P P P", "K K K", "P P K", heavy/super moves, throws from front/behind/running + pistol/rifle disarms, blockstun/stagger flags), `Oni_AI2_Knowledge.c` (contact strength dead/forgotten/weak/strong/definite, sight definite-vs-peripheral cones, sound contacts, degradation), `Oni_AI2_Fight.c` (multi-attacker spacing), `Oni_AI2_Patrol.c`/`Oni_AI2_Pursuit.c`/`Oni_AI2_Movement.c`.

#### 66a. TPS camera

- [x] Locked follow first (works today): `GameFiles/CameraRig.events` on the scene camera — `when me appears` → `camera follows Player by 0 1.8 -3.5`; tune the `CameraFollowDamping` global (`CameraFollow.cs`, default 6).
- [x] Mouse-orbit shoulder camera in C# (`Assets/Scripts/ThirdPersonCamera.cs`): yaw/pitch around the player from `Input.GetAxis("Mouse X"/"Mouse Y")`, pitch clamped (-30..60), offset `(1.2, 1.0, -3.0)`, wall-clip pull-in via `Physics.Raycast` player→camera, FOV zoom from the scroll wheel.
- [x] Crosshair: world-space actor at screen centre pinned by `Crosshair.cs` (`Camera.main.ViewportToWorldPoint`), and `GameFiles/Crosshair.events` rescales/recolours it when `Player is in range of my aim target` — the Player's own `my AttackRange` over the enemy the last `aim` pick landed on — no Canvas in Misty, so no screen-space UI.

#### 66b. Player movement and combat

- [ ] `CharacterController` on Player (`height 1.8`, `radius 0.4`, `slopeLimit 45`, `stepOffset 0.3`) driven by a small C# mover (`SimpleMove`/`Move`, `isGrounded` jump, gravity off-controller) or by existing `move`/`jump` when the actor's sheet uses them — decide one owner for Y, do not run both.
- [ ] `GameFiles/Player.events`: WASD via `move forward/back/left/right speed my Speed` gated on state, camera-relative via the `Move Relative To Camera` flag (`CameraRelative.cs`); `jump strength my JumpStrength` on `me is on ground`; sprint/crouch from 27b with the stamina pool drained on a polled tick (sprint already drains at 50/s while moving — no new verb needed).
- [ ] Shooting: `play anim "Shoot" length 0.4 hits "impact" at 50%` + named-bank `play sound "Pistol"`; target pick via the existing `aim` session (`EventRuntime.Combat.cs`) ending in `damage my aim target by <n>`. Note the pick is a pull-based edge (`when my aim picks a target` is a top-level trigger — never nest it inside another block).
- [ ] Health: `my Health`/`my MaxHealth` through `HealthManager` (armor → shield → health); receive via `when message "damage" arrives` reading `other's damage`; `when my Health becomes 0` → `play anim "Die"` → `respawn at <Checkpoint>` (`save checkpoint` at level start).

#### 66c. Combos (animation-driven)

- [ ] `GameFiles/PlayerCombat.events`: combo counter + state gates (`idle`/`combo1`/`combo2`/`combo3`), each strike `play anim "Punch1" length 0.5 hits "impact" at 60%`.
- [ ] Damage at the hit frame only: top-level `when anim "Punch1" hits "impact"` → `if me is in range of <target> by my AttackRange` → `damage <target> by my AttackDamage` (no `wait` anywhere in the chain). `nearest <thing>` resolves through `ResolveThing` (`EventRuntime.Actors.cs:66`), so `nearest Enemy` is fine in `damage`/`goto`/`face`, but verify multi-enemy scenes pick the intended actor.
- [ ] Chain on the real end: `when anim "Punch1" ends` → if the attack key is held, play the next strike, else reset `my Combo`/`my State`. This replaces the old timer-window approximation entirely; delete the `ComboTimer` polled decay.
- [ ] Verify in Play that `ends` fires once per play for a non-looping Animator state (normalized time reaching 1 / state left, `EventRuntime.Anim.cs:124-129`) and that a looping state does not false-end.

#### 66d. Grab and throw

- [ ] Fix `parent`/`unparent` parse to read multiword thing/target: `Actions.cs:2375-2397` currently keeps only `words[1]`/`words[3]`, so `parent nearest Enemy to me` binds thing=`nearest`, target=`Enemy`, and `unparent my GrabbedEnemy` binds thing=`my`. Join the words like the other verbs, or restrict v1 sheets to single-word actor names and say so in the sheet header. Harness parse checks + `SheetSweep` clean.
- [ ] Grab sheet: on grab key + `me is near <enemy> by 1.6` → `play anim "Grab" hits "connect" at 50%` on me and `play anim "Grabbed" on <enemy>` in the same tick; the `when anim "Grab" hits "connect"` block does `parent <enemy> to me` (engine-progress timed, not a guessed wait). Release (`unparent`, both back to `Idle`) on key release or when the grabber takes damage (`when message "damage" arrives` → drop the held enemy before the hurt state).
- [ ] **New C# verb `throw <dir> <force> on <thing>`** (confirmed absent: no `ActionVerb.Throw`/`ExecuteThrow` in the tree). Parse in `Actions.cs`, execute in `EventRuntime.Execute.cs`: resolve the target, require a non-kinematic `Rigidbody`, `WakeUp()`, then `AddForce(dir * force, ForceMode.Impulse)` (direction from the thrower's facing, or `camera` facing — pick one and document it), plus the landed-hit damage the sheet wants. Wire from the animation: `when anim "Throw" hits "release"` → `unparent <enemy>` → `throw forward 18 on <enemy>`.
- [ ] Enemy-side reaction sheet fragment: grabbed (`Grabbed` anim while parented), thrown (`Thrown` on release), landing hurt via `when me collides with <wall|ground>` or the damage message — decide which edge carries throw damage and keep it in one place.
- [ ] Decide grab physics vs parenting per case: `parent` moves the enemy with the hand through `CharacterController` movement (`UsePhysicsMovement` off); the spring `grab` verb (27c-1) is for physics bodies. Do not run both on one enemy.

#### 66e. Block / parry

- [ ] `my Block` flag while the block key is held (+ `play anim "Block"`); the damage-message block checks it first and plays blockstun instead of subtracting health — the Oni `HasBlockStun` flag in sheet form.
- [ ] Parry window stays timer-free: an enemy strike is only blockable while its attack play is running; gate the check on `when anim "Attack" starts` state, and upgrade later with an Animator parameter (`<actor> anim "<name>" is <value>`, 58b) once the controller authors one.

#### 66f. Enemy AI (range-based, Oni AI2 shape)

- [ ] Types first: add `Enforcer`/`Bruiser`/`Flamer` rows to `GameFiles/EnemyTypes.events` (`<Type>Speed/SightDistance/Health/Weapon/Hostile/ExplosionDeath/Level`); sheets read them via `enemy type "<name>"` and override only tuning.
- [ ] `GameFiles/OniEnemy.events` state machine: `idle` (look every 1.5 s via `me sees Player by my SightDistance`) → `patrol` (`goto random Waypoint speed my Speed facing forward`, pause on `when me arrives at Waypoint`) → `alert` (face, `play sound "alert"`, commit after a wait) → `chase` → `attack`; hearing (`when me hears "gunshot" by 12` → suspicious) and `when me stops seeing Player by my SightDistance` (lost contact → patrol) as the knowledge inputs.
- [ ] Range table every 0.2 s in combat (`me is near Player by my MeleeRange` / `my GunRange`): Short → melee state, Medium/Long → hold-and-fire (`aim` + `damage my aim target`), matching `Oni_AI2_Combat.c`'s behaviour-per-range table; keep the table in the sheet, not C#.
- [ ] Attack with real hit frames: `play anim "Attack" length <s> hits "impact" at 60%`, damage only in the top-level `when anim "Attack" hits "impact"` block gated on `me is in range of Player`; next decision in `when anim "Attack" ends` (flee below `my FleeHealth`, else re-chase). No `wait 0.6 seconds` hit guess anymore.
- [ ] Hurt/death: `when message "damage" arrives` → `hurt` (`still`, `play anim "Hurt"`, `my StaggerTime`) → recover/flee/dead by health; `ExplosionDeath` types spawn their blast on the `dead` entry.
- [ ] Bosses later, as data + two extra states each (Barabbas regen loop, Super Ninja teleport/fireball) — do not build boss C# until the grunt loop plays well.

#### 66g. C# additions (the only engine-side work)

- [ ] `throw` verb (66d) — the one new runtime verb this task needs.
- [ ] `parent` multiword parse fix (66d).
- [ ] Third-person shoulder camera script (66a) — plain `MonoBehaviour`, no EventManager change.
- [ ] Fight spacing (Oni `Oni_AI2_Fight.c`): multiple attackers should not stack on one target — a runtime pass that offsets each attacker's approach point, or sheet-side `AttackPoint` actors per attacker slot. Decide after the single-enemy loop works in Play.
- [ ] Knowledge table with degradation (Oni `Oni_AI2_Knowledge.c`): `me sees`/`me hears` already raise alert/LKP (`Awareness.cs`); a persistent contact-strength table with target switching is a stretch goal, not a prerequisite.

#### 66h. Content and polish

- [ ] Animator controllers: Player (`Idle/Walk/Run/Jump/Punch1/Punch2/Punch3/Shoot/Grab/Throw/Block/Hurt/Die`), Enemy (`Idle/Walk/Run/Grabbed/Thrown/Attack/Block/Hurt/Die/Alert`); `hits "impact" at <n>%` percentages measured from the actual clips, not guessed.
- [ ] Root motion: `set root motion on` only where the clip should move the body (throws, lunges); verify `EventSheet.OnAnimatorMove` → `ApplyRootMotion` against a `CharacterController` actor in Play (the builtin step is skipped when a controller is present, `EventRuntime.Anim.cs:726-728` — movement ownership must be one system).
- [ ] Audio banks: `footstep` (polled while `me is moving`), `attack`, `pain`, `death`, `alert`, gun names — pre-authored `AudioSource` actors, no runtime clip loading.
- [ ] HUD without Canvas: health `Image.fillAmount` from `my Health / my MaxHealth`, combo `Text` from `my Combo`, world-space crosshair (66a).

#### 66i. Acceptance

- [ ] `Tools/SheetSweep` clean over all new sheets (0 unknown actions/triggers/conditions — every word above checked against `Parser/WordRegistry.cs` before writing the sheet, not after).
- [ ] `Tools/EventHarness` `ALL OK` including new checks for the `throw` parse/execute seam and the `parent` parse fix.
- [ ] Play pass in one scene: player moves (WASD/jump/sprint) under the orbit camera; shoots and combos with damage landing at the animation marker; grabs (enemy parented, both anims in sync), throws (enemy launches at the `release` hit, lands hurt); enemy patrols, spots, chases, fires at range, melees in Short range, blocks, flees at low health, dies; player blocks, takes damage, respawns.
- [ ] Files: new `GameFiles/Player.events`, `GameFiles/PlayerCombat.events`, `GameFiles/OniEnemy.events`, `GameFiles/CameraRig.events`; rows in `GameFiles/EnemyTypes.events`; `Actions.cs` (throw verb + parent parse), `EventRuntime.Execute.cs` (throw), `Parser/WordRegistry.cs` (throw row); `Assets/Scripts/ThirdPersonCamera.cs`; test scene wiring (Player/Enemy `CharacterController` + colliders + Animators, Waypoints, Checkpoint, sound banks).

## Open notes

- **Porting fidelity (read the source first):** these are ports of the Flax EventManager. Before implementing a verb/trigger/condition, read the original source under `C:\Users\plame\Documents\akira\New\EventManager\EventManager\Source\Game\` (esp. `Runtime\*.cs` and `Bridge\FlaxActions\*.cs`) **and** the originating task doc so the semantics match the original, not a guess:
  - `C:\Users\plame\Documents\akira\New\Tasks_2.md` — general/event tasks
  - `C:\Users\plame\Documents\akira\New\tasks_RTS.md` — RTS (lift off/land, economy, combat)
  - `C:\Users\plame\Documents\akira\New\Task_FPS.md` — FPS
  - `C:\Users\plame\Documents\akira\New\Task 16 — TK4 Feature Parity.md` — TK (top-down action): wander/still, combat
  - The arcade beat-'em-up (jump, wall jump) has no name/task doc — treat it as its own genre.
  - Example: `lift off`/`land` are RTS (buildings); `wander`/`still` are TK (top-down action); `jump`/`wall jump` are the arcade beat-'em-up — implement each from its source, not a generic guess.

- Misty C# scripts are compiled into one `Assembly-CSharp.dll` (~0.2 s, recompiled on save). Play won't start while there are compile errors.
- `namespace Game` classes (parser) compile fine; only MonoBehaviour scripts need file-name == class-name.
- C# is *not* sandboxed like Misty Lua, so `System.IO.File.ReadAllText` for `.events` files works; `FileSystemWatcher` / polling works too.
- v0.5.0 C# API **does** have physics: `Rigidbody` (+ `Rigidbody2D`), `Collider`/`BoxCollider`/`SphereCollider`/`CapsuleCollider` (+ 2D), `NavMeshAgent`, and static `Physics`/`Physics2D` (`Raycast`, `gravity`). There is **no `CharacterController` class** (use `Rigidbody` + `CapsuleCollider`) and **no `SpriteRenderer`** (use `MeshRenderer`). Movement verbs use the `Rigidbody` when the actor has one, else a transform fallback.
- **Unit convention:** the Flax source uses centimetres; Misty's guides use metres.
- Random icon items (2026-12-10): `add random icon item to my bag` draws uniformly from the ItemData bases that have a live `Icon<base>` template actor (warn-once + nothing added when none do). `ItemData.events` also rows Axe (1x2, weapon), Shield (1x1, off hand), Potion (1x1, MaxStack 5), so all five demo templates are real bases; `InventoryGridDemo` Space uses the verb instead of a hand-rolled random chain.
- Full-bag refusal (2026-12-10): `BagAdd` trial-places on `grid.Copy()` before adding — a full grid refuses the whole add (warn-once, nothing added) for scripted adds (`refuseWhenFull`, default true). Load restore and equip-displace pass false so saved/swapped items are carried, never lost. The random-icon verb shuffles its pool and takes the first item that fits. Sheets can pre-check with the new `my bag has room for <thing>` condition (ConditionKind.BagRoom, matched ahead of BagHas in Conditions.cs) or the same read as a value.
- Bag size + generic room (2026-12-10): the grid model defaults to 8x5 unless the sheet sets the `InventoryWidth`/`InventoryHeight` globals — the demo authored 8 scene slots but never set them, so fit checks measured 40 cells and overflow stayed invisible. `InventoryGridDemo` now sets 4x2 at scene start. The thing-less `my bag has room` condition/read (BagRoom with empty Thing → `BagHasRoomAny`: stack headroom or a probe 1x1 placement) replaced the Potion-probe in the demo Space block.
- Covered-cell icons (2026-12-11): Flax's dimmed-picture read for footprint-covered cells was never really finished there, so the port does it properly — `PaintGrid2D` collects covered cells into a second pool (`liveCoveredIcons`); clones of the same `Icon<base>` templates are parented there tinted `CoveredCellColor`, reconciled by `ReconcileIconPool`. A Sword/Axe now visibly spans both its cells instead of leaving a blank grey hole.
- Key edge tracking (2026-12-11): Misty's native `GetKeyDown` edge can span two polls, so `PollKeyEdges` enqueued `KeyPressed` twice for one physical Space tap (two items from one press, intermittent). The runtime now derives edges itself from `GetKey` level reads (`keysDown` transition set, pruned to live trigger keys each poll) — one press is one event regardless of native edge quirks.
- TASK (parked 2026-12-11): rethink covered-cell presentation. Multi-cell items (Sword/Axe 1x2, Crate 2x2) currently paint anchor icon+name, covered cells grey-tinted slot + dimmed icon copy (`liveCoveredIcons`) — the grey slot + duplicate picture reads as a glitch to the user. Options when revisited: (1) drop the grey slot tint, dimmed icon only, grey solely as the no-template fallback — recommended; (2) one stretched icon spanning the footprint (`localScale` + midpoint positioning; no rect API, needs Play-test iteration); (3) keep current; (4) plain grey slot, no icon. Revisit when footprints get more demo use.
- Side note (2026-12-11): the `Ring` actor in `Inventory_demo.scene` carries an EventSheet with an empty EventFile, so `GameFiles/Ring.events` (gets equipped/unequipped test) never loads there. Set its EventFile to `Ring` if F9 equip edges should demo in that scene.
- Combine panel labels + Akira test (2026-12-11): demo sheet wrote staged names to `CombineSlot1/2` but scene cells are `CombineGridSlot1/2` — `SetTextOfActor` exact-match missed silently, so staging looked dead (variables were fine). Renamed 6 lines. Added `ReturnButton` block (unstage both; staging never leaves the bag, names only). Test recipe `Potion + Shield -> Akira` in RecipeData.events (Akira row-less in ItemData on purpose: 1x1 default, IconAkira template, excluded from random-icon pool).
- Foreign-grid click guard (2026-12-11): `RunEvent` wrote `ClickedSlot/ClickedBase/ClickedSlotIndex` for every grid-slot click, flat-falling-back to `bag.SlotText(slot)` — clicking a CombineGrid staging cell stomped the bag selection with flat slot N's name, so AddButton staged the wrong item. Writes now happen only for bag-owned grids (2-D block or `BagGrid`); foreign grid triggers still fire.
- Selection-driven AddButton (2026-12-11): demo AddButton ignored `CombineSel` and filled the first empty cell, so clicking a combine cell then Add staged the same bag item twice into both cells. AddButton now stages into the selected cell (occupied = refusal print), auto-advances selection after a successful stage; `CombineSel` initialized to 1 at scene start.
- Combine cell icons + clear-on-stage (2026-12-11): `PaintGrid2D` also appends `CombineGridSlot1/2` cells (from the owner's `CombineFirst`/`CombineSecond` locals) to the icon reconcile needed-list, so staged items show pictures beside labels. Demo Add/Remove/Return/Combine blocks end with `fill grid InventoryGrid from my bag` to repaint after staging changes (CombineButton's trailing fill hides stale icons post-combine). AddButton clears `ClickedBase` on successful stage so a repeat press prints the hint instead of duplicating the item into both cells. Open: one user report of an Add press apparently needing a second press (Ring after Remove) — needs a timestamped log to classify (eaten press vs missed label vs stale Play state).
- Hybrid AddButton (2026-12-11): strict selection-driven staging refused when the selected cell was occupied even though the other was free (user log 02:29). AddButton now falls back to the other empty cell, refusing only when both are full. Same log showed locals (`CombineSel`) surviving across editor Play sessions — covered by the panel-visibility todo above; cold editor restart is the clean test.
- TASK (2026-12-11): bag panel sometimes visible at Play start (before first `I`). Repro: editor-menu scene reload a few times, then Play — panel that `hide group bag` should hide at scene start stays visible; full editor restart clears it. Suspected: the `DontDestroyOnLoad` manager survives editor scene reloads (new Awake destroys the old instance, deferred to frame end), and/or a sheet registers after the scene-starts broadcast already passed, so its scene-starts hide never runs. Display-state only — bag data unaffected; `BagOpen` can desync cosmetically until toggled twice. Candidate fixes when picked up: fire scene-starts blocks for late-registered sheets, or re-hide registered groups on registration. Workaround today: cold editor restart. Author `.events` speed values for Misty (Flax cm ÷ 100), e.g. `move forward speed 400` ≈ `move forward speed 4`. Review teleport distances, `near ... by N` thresholds, and gravity accordingly. Document the conversion in `README.md`.
- Unused rule — `SpawnNames.Unique` (2026-12-14): ported from Flax `Runtime/SpawnNames.cs` and harness-checked, but nothing calls it. It is needed the day two clones of one template must be told apart: `MarkSpawnedRoot` (called by `SpawnAction`, `Production`, `Spells`, the arcade blast and a rolled item) is the one place a fresh clone passes through, so that is where the numbered name goes; `NameIs` / `ResolveActor` in `EventRuntime.Actors.cs` then need the same number rule, or `nearest Bullet` stops finding "Bullet 2", and `SpawnedFrom` keeps the template so a save still restores it. The save path (`SaveSpawns` with `CreateSavedSpawn` / `FinishSavedSpawn` in `EventRuntime.Save.cs`) already writes and restores the name each record has, so it only needs the rule when two records share one name. Left out today because a rename changes how every lookup in the runtime finds an actor (`GameObject.Find` and `NameIs` are exact), no sheet asked for numbered spawns, and no Play run has checked that a lookup still matches after it.
