# Porting the Flax EventManager to Misty (MVP)

This document records how the Flax **EventManager** was ported to Misty 0.5.0
for the MVP. It covers the API mapping, word coverage, architecture, caveats,
and next steps.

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
| `GameObject.Find(name)` | `GameObject.Find(name)` |
| `GameObject.FindGameObjectsWithTag` | `GameObject.FindGameObjectsWithTag` |
| `Physics.Raycast` | `Physics.Raycast` |
| `Rigidbody.velocity` | `Rigidbody.velocity` |
| `Input.GetKey(KeyCode)` | `Input.GetKey(KeyCode)` |
| `Object.Instantiate` / `Object.Destroy` | `Misty.Object.Instantiate` / `Misty.Object.Destroy` |
| `Application.persistentDataPath` | **absent** — GameFiles located by walking up from base/CWD/assembly dir |

## 2. Word coverage

### Implemented (MVP)

- **Triggers**: `scene starts`, `game starts`, `me appears`, `<key> is pressed/held/released`, `every <n> seconds`, `message "<name>" arrives`, `<var> becomes <value>`, `<var> changes`, `slider <thing> changes`, `<subject> is near <thing> [by <dist>]`, `<subject> sees <thing> [by <dist>]`, `text [of <thing>] finishes`, `path blocked`, `"<name>" is done`, plus `and <condition>` extras.
- **Conditions**: `is` / `is not` / `higher than` / `lower than`, `<thing> exists` / `does not exist`, `<subject> is [not] near <thing> [by <dist>]`, `<subject> is touching <thing>`, `<subject> is [not] above <thing> [by <dist>]`, `<subject> is [not] in range of <target>`, `chance <n>%`, `<key> is held`, `me is moving`, `me is on ground`, `me has tag "<tag>"`.
- **Actions**: `move`, `stop moving`, `turn`, `look at`, `face`, `goto` (navmesh), `teleport`, `set scale`/`scale`, `spawn` (incl. `prefab "<name>"`), `destroy`, `send message`, `set`, `add`, `hide`, `show`, `toggle`, `set text of <thing> to <value>`, `show text "<value>"` / `hide text`, `set button <thing> enabled/disabled`, `set slider <thing> to <n>`, `set progress of <thing> to <n>`, `set color of <thing> to "r g b [a]"`, `print "<text>"` / `debug "<text>"`, `type text "<text>" into <thing> speed <n>`, `play music "<name>"` / `loop music "<name>"` / `play music random from "a, b"`, `load scene "<name>"` / `restart scene`, `camera follows/looks at/at/switch/free`, `zoom`/`pan`/`shake camera`, `wait`, `stop this event`.
- **Conditions**: `is`, `is not`, `is higher than`, `is lower than`, `exists`, `does not exist`, `chance <n>%`, `<key> is held`, `me is moving`, `me is on ground`, `me has tag "<tag>"`.

### Deferred (not in MVP)

- Collisions, navmesh, RTS, inventory/equipment, objectives, save/load,
  timers/cooldowns, and the full Flax word set. The parser already *recognizes*
  many of these words (they become `RawActionNode`/`Unknown` and log once), so
  they fail safe rather than crash.
- **UI beyond text/button/slider/image** — `set image of`, `set portrait of` (no runtime
  sprite loading), and layout/anchoring (no `Canvas`/`RectTransform` in the C# API).
  `play music` / `loop music` are deferred for the same audio-clip reason.

## 3. Architecture

- **Parser reuse** — the Flax `Parser/` layer (Lexer, `EventParser`,
  `WordRegistry`, AST, `Values`, `ValueBox`, `ValueEvaluator`,
  `EventVariables`, `EventFiles`, `Token`, `Expressions`, `SystemStubs`) is
  copied in unchanged (only `SystemStubs` provides the `System.Math`/`Reflection`
  shims the preview lacks). `.events` files parse to a `ProgramFile`.
- **Slim runtime** — `EventRuntime` owns the tick loop (snapshot → clear
  `FiredThisTick` → resume waits → drain pushes → poll), `RunEvent`/`RunBody`
  with `if`/`unless`/`otherwise` gates, `wait`/`stop this event`, and `Execute`.
  `SheetInstance` holds per-actor state (variables, triggers, push queue, waits,
  watch state).
- **Bridge** — all world access goes through `IEventWorld`; `MistyWorld`
  implements it over `Misty.*`, and `NullEventWorld` gives the parser/tests a
  headless default. `KeyNames` maps Flax sheet key names to Misty `KeyCode`.
- **Loading** — `EventManager` (singleton, `DontDestroyOnLoad`) scans
  `GameFiles/*.events`, binds each `EventSheet` to a program by `EventFile`, and
  hot-reloads changed files (keep variables, reset triggers).

## 4. Caveats

- **C# preview gaps** — no `Application.persistentDataPath`, no
  `KeyCode.CapsLock`, no prefab-path loader. The GameFiles folder is found by
  walking up from `AppContext.BaseDirectory`, CWD, and the assembly directory;
  unknown key names are warned once and read as not-held.
- **Key-name mapping** — Flax sheet names (`left shift`, `space`, `mouse 0`, …)
  are normalized to `KeyCode` via `KeyNames.TryNormalize`; single letters/digits
  map to `KeyCode.A`…/`Alpha0`….
- **Path base** — because `persistentDataPath` is missing, the loader is
  CWD/assembly-relative; run from the project root (the editor does this).
- **Re-Play** — `EventManager` is `DontDestroyOnLoad`; a fresh instance takes
  over from a stale one and the runtime skips destroyed actors, so stop→Play is
  stable.
- **UI** — `Text` / `Image` / `Button` are `UIBehaviour` components on ordinary
  GameObjects (no `Canvas`/`RectTransform` in the C# API). `set text of` /
  `show text` / `hide text` / `set button … enabled` resolve the actor with
  `GameObject.Find` (active objects only) and read/write the component; a
  missing component warns once. `show text` / `hide text` use a `GameText` actor
  by convention, falling back to the sheet's own `Text`.
- **Units** — Flax cm → Misty m (÷100).

## 5. Next steps (v2)

- Collisions + damage, navmesh or steering for chase, a real bullet with velocity.
- Prefab/instantiate loader; UI/HUD beyond text/button (image swap, progress,
  slider, color) once the preview exposes sprite loading and a canvas.
- Flesh out the deferred word set (objectives, inventory, save/load, timers).
- Replace the template-actor spawn and the CWD-relative path base once the
  preview exposes them.