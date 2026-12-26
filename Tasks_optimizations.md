# EventManager optimizations: todo

## 1. Unity-style trigger events (enter / exit)

**Goal:** first-class trigger-volume edges with Unity-like semantics, authored with clear words instead of overloading `touches`/`overlaps`.

**What exists today**
- `when me touches <thing>` / `touches any <tag>` / `stops touching` / `leaves any`: polled each tick, surface-to-surface within 0.5 m. Single bool per event; `other` is not reliable with multiple tagged actors.
- `when me overlaps <thing>` / `stops overlapping`: polled 3D centre distance (0.5 m). Named actor only, no tag/material form, single bool.
- `when me collides with <thing>` / `stops colliding`: pushed from `ColliderRelay` (`OnCollisionEnter/Exit` + `OnTriggerEnter/Exit`), per-pair, with `other`. Matches exact name, `any`, `wall` only. Trigger volumes (`is_trigger: true`) already fire here (see `FPSLookTest.scene`).
- `when other touches me` is listed in `WordRegistry.cs` but has no classifier in `Triggers.cs`.
- Misty's `Collider` API has no `isTrigger` getter or bounds; real overlap must come from the engine callbacks or `Physics.Overlap*`.

**Todo**
- [x] Split trigger callbacks from collision callbacks: `ColliderRelay` raises distinct `OnTriggerEnter/Exit` vs `OnCollisionEnter/Exit` signals; add `EntersTrigger` / `ExitsTrigger` trigger kinds (keep `Collides` / `StopsColliding` for solid contacts).
- [x] Add words: `when me enters trigger <thing>` / `when me enters trigger any <tag>`, and `when me exits trigger <thing>` / `... any <tag>` (mirror form). Keep existing `touches`/`overlaps`/`collides` sheets unchanged. (`PongDemo.events` goals moved from `collides with` to `enters trigger`, because goals are trigger colliders.)
- [x] Add `RequireTag` / `RequireMaterial` matching for trigger and collide signals (match the other collider's actor tag or physics material, not only its name).
- [x] Track a contact set per trigger index on `SheetInstance` (runtime-only, not saved) for `any <tag>`: enter fires on first member, exit only when the last member leaves, `other` = the actor that entered/left.
- [x] Add `when me overlaps any <tag>` / `stops overlapping any <tag>` on the same contact-set rule (or alias to the trigger form).
- [x] Relay placement: attach `ColliderRelay` to the sheet actor and to trigger-zone colliders (walk the subtree). Warn once when a sheet uses trigger words but its actor has no `Collider`/`Rigidbody`.
- [ ] Verify in Play whether Misty needs a kinematic `Rigidbody` on one side for `OnTriggerEnter` to fire; document the requirement. (Documented in registry + optimizations.html: assume yes, kinematic is enough; not watched in Play.)
- [x] Authoring convention: trigger zone = actor named or tagged `Zone_A` / `DangerZone` / `SafeZone` with Box/Sphere Collider `is_trigger: true`; register tags in Project Settings. (Acceptance scene uses `DangerZone` and two overlapping `Enemy`-tagged zones `EnemyA` / `EnemyB`.)
- [x] Add acceptance scene + sheet (e.g. `TriggerZones.events`): set/print a flag on enter and exit, plus two overlapping enemies for the `any` case.
- [ ] Tests: EventHarness checks for new + legacy forms, tag/material filter, aggregate enter/exit rule; `SheetSweep` over all sheets; Play check for the callback path. (Harness + sweep done; Play check still open.)
- [ ] Optional (decide): `when other touches me` classifier, or remove the dead registry row; zone-side sheets (`when someone enters me`). (Phase 1 decision: mover-side only, left open.)

**Open decisions**
- Keep new `enters trigger` / `exits trigger` words, or just extend `collides with`?
- `any <tag>` = first-in / last-out aggregate (default) vs per-actor enter/exit?
- Phase 1 mover-side only (`me`), or zone-side sheets too?

---

## 2. Skip sheets when their actor is away from the camera (BGE-style state gate) - Done [X]

**Goal:** stop polling/executing event sheets for actors the camera cannot see (or far away), like Blender Game Engine states, with a settings toggle in the UI.

**Todo**
- [x] Decide the gate: renderer visibility (`Renderer.isVisible` / on-screen bounds), frustum test with margin, or distance threshold; per-sheet opt-out. (Misty has no `isVisible` or bounds, so the rule is `Camera.main.WorldToViewportPoint` of the actor position with `CameraGateMargin`, plus optional `CameraGateDistance`; per-sheet opt-out = `Always Active` check box, per-sheet limit = `Gate Distance`.)
- [x] Settings button/toggle in the UI to enable/disable visibility gating globally (and optionally per sheet). (Global settings follow the stealth convention: `CameraGate` 0/1, `CameraGateMargin`, `CameraGateDistance`, read from globals; an options-panel button is documented in `optimizations.html`, none added to the Tanks options panel yet.)
- [x] Runtime: a `SheetInstance` gate that skips `PollTriggers` (and optionally pending-while-visible triggers) when hidden, without losing watch baselines or contact sets — or explicitly define what resets on re-entry. (`CameraGated` skips `PollTriggers` and `DrainPushes`; pushes stay queued, watch baselines and contact sets stay; dwell holds of `StaysNear` / `StaysAwayFrom` / `ConditionStays` reset on return.)
- [x] Always-active sheets (UI, game controller) must never be gated; default them to always active. (Opt-out: `AlwaysActive` check box, default off; the gate itself is off by default.)
- [x] Handle actors with no renderer (logic actors) — gate only by distance or never. (Never gated when the actor and its children have no `Renderer`, or the scene has no `Camera.main`.)
- [x] Document which actions/waits still resume while gated. (In `doc/optimizations.html` section 4.)
- [ ] Acceptance test scene + harness checks for the gate rule. (Harness rule + reflection checks done and passing; no acceptance scene yet; not yet watched in Play.)

---

## 3. Single `when` per enemy with `if` conditions instead of repeated triggers

**Goal:** let an enemy sheet use one entry trigger plus internal conditions (state machine style) rather than many separate `when` blocks.

**Todo**
- [ ] Audit an enemy sheet (e.g. `EnemyStatesTest.events` / `OniEnemy.events`) and list repeated `when` triggers that differ only by condition.
- [ ] Confirm/implement condition (`if`/`otherwise`) evaluation inside a single trigger body, including edge vs level checks (e.g. `when me sees Player` then `if my Health is lower than ...`).
- [ ] Ensure sheet `state` gates (`state <name>` blocks) and `when state is`/`state leaves` cover transitions cleanly without extra triggers.
- [ ] Add a reference enemy sheet showing the single-`when` + condition pattern; keep old sheets working.
- [ ] SheetSweep + EventHarness checks; note any parser gaps.

---

## 4. `when think` — single AI decision trigger

**Goal:** let an enemy (or any sheet) run all its AI decisions in one priority-ordered block driven by a per-actor think clock, instead of many staggered `when every <n> seconds state <name>` triggers.

Prototype works today with existing words:

```events
when me appears
  set my ThinkRate to 0.2

when every my ThinkRate seconds state active
  if my Health is lower than 10
    set state flee
  elif me sees Player by 15
    set state attack
  elif me hears "gunshot" by 15
    set state investigate
  otherwise
    set state patrol
```

`when think` is sugar over this with a safe default rate (an unset `my ThinkRate` currently reads 0 and fires every tick).

**Todo**
- [x] Add `TriggerKind.Think` + `when think` classification. Per-event timer reuses `LastFire[i]`; rate = `my ThinkRate` when set and > 0, else default (0.2 s).
- [x] Works with the existing trailing `state <name>` gate (`when think state active`).
- [ ] Optional later: named clocks (`when think strategy`, driven by `my StrategyThinkRate`).
- [x] Add `change state <name>` action: sets state only when different. Keep `set state` as-is (`set state` re-fires `StateIs` even when unchanged, which would re-trigger `when state is X` every think and reset `my state time` / state-dwell triggers).
- [x] Document the pattern split:
  - think block = decisions only (`if` / `elif` / `otherwise`, `set state`)
  - continuous body = `when every <rate> seconds state <name>` (e.g. move/shoot)
  - one-shot body = `when state is <name>` (entry actions: sound, face, spawn)
- [ ] Note unsupported things in example drafts: `return` (only valid as `return <value>` inside named blocks), and conditions as values like `set X to (me sees Player)`. Sensory cache is optional: evaluate `me sees ...` directly inside think at 5 Hz, or cache target + last known position with expiry; avoid stale bool flags.
- [ ] Rewrite `Tanks_Enemy.events` as the reference single-brain sheet and compare behavior with the old multi-timer version.
- [ ] Tests: EventHarness classification (think, think + state gate, rate default/zero), `SheetSweep`; Play check with an enemy in a scene.

**Review notes (2026-12-25, checked against the code)**
- The task claims match the code: an unset `my ThinkRate` reads 0 and fires every poll (`EventRuntime.TriggerPoll.cs` ~207, `WordRegistry.cs` line 89); `when every my ThinkRate seconds state active` parses today (`ParseEvent` takes out the `state` gate, `when every <thing> seconds` shape at `EventParser.Triggers.cs` line 57); `set state` always queues `StateIs` and resets `StateSince` (`EventRuntime.Statements.cs` 738–766); `return` needs a value and only works in named blocks; conditions are not values.
- Enum position: put `TriggerKind.Think` at the end of the enum, because saved files store enum numbers.
- Word registry: `think` is not a word yet. Add a `when think` row to `WordRegistry.cs` and a classifier branch in `Triggers.cs`. A named clock (`when think strategy`) needs one trigger shape that takes an optional name.
- Rate rule: read `my ThinkRate` from the actor local, then the global. Use the default for a value of 0, below 0, or NaN, not only for a missing value.
- State-gate timing: the `state` gate is checked after the poll (`RunEvent`, `EventRuntime.Statements.cs` line 28). A gated think still moves `LastFire` while the sheet is in another state. When the state returns, think fires within one rate, not at once. Document this.
- `change state`: `change` is not an action word now. Add it to `WordRegistry.ActionWords` and classify `change state <name>` next to `set state` (`EventParser.Classify.cs` ~356).
- `Tanks_Enemy.events` rewrite scope: it is more than moving `set state`. Firing uses `when every 1.5 / 0.8 seconds` (chase, attack), and clear rotates and fires on its own timers (0.5 / 0.7 s). Keep firing on a timer (the `"Cannon"` cooldown already limits it) and move only the state choices into think. The `print` lines in `when state is X` stay as entry actions.
- Doc items: the `WordRegistry` row, an example in the docs, and an acceptance scene if a Play check is wanted.

**Fit:** Task 25 (Enemy AI brain loop) currently only a placeholder.

---

## 5. Missing engine C# API: spawn from a `.prefab` file

**Goal:** let `spawn prefab "Name"` load a `.prefab` file by path, without a copy of the object in the scene.

- Today `spawn` calls `GameObject.Find(name)` and clones a scene actor. `spawn prefab "Name"` does the same, so a scene actor named `Name` must exist.
- `Misty.Object.Instantiate` only takes an existing object. `NativeApi.instantiate` takes a `ulong` id. There is no C# call that takes a prefab path.
- Need from the dev: `Misty.Object.Instantiate(string prefabPath, Vector3 position, Quaternion rotation)` (returns the new `GameObject`, or null). The path is the project path, for example `"Assets/Tanks/Prefabs/humvee.prefab"`.
- When the dev adds it: in `EventRuntime.Spawn.cs` (`SpawnAction`), when the line is `spawn prefab "Name"` (or no scene actor has that name), find `Assets/…/Name.prefab` (a file under a `Prefabs` folder wins) and call the new API. Keep `GameObject.Find` for plain `spawn Name` so old sheets do not change.
- Do not use a Lua bridge for this. The Lua `Instantiate(path, position)` works only from a Lua script on a scene actor, and the event code cannot call Lua directly.

---

The Rust port has its own task file: `Tasks_rust_port.md`.
