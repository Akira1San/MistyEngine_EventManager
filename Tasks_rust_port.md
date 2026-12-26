## Task — Rewrite EventManager (`.events` parser + runtime) in Rust

**Goal:** move the EventManager from project-level C# scripts (`Assets/EventManager/*.cs`) into Misty Engine's Rust workspace so:
- the `.events` language has a single Rust source of truth (lexer, parser, WordRegistry, diagnostics)
- the Misty Code Editor gets native coloring, folding, completion, hover docs and parse errors from it
- the runtime runs natively against `misty_engine` (ECS/scene, transforms, physics, input, audio, UI)
- `.events` ships in builds without the C# `GameFilesEmbedder` / `GameFilesEmbedded.cs` step

**Current state (C#):** `My project/Assets/EventManager/` — 100+ `.cs` files:
- `Parser/`: `EventLexer.cs` (2-space indent, tabs rejected, `#` comments), `EventParser.cs` (~4,260 lines),
  `WordRegistry.cs` (triggers/conditions/actions/values/structural/directives), AST, includes, data tables
- `EventRuntime*.cs`: partial runtime class (movement, body/physics, animation, camera, audio, UI, combat,
  inventory, RTS orders/production/research, dialogue, fog, saves, skills, vehicles, …)
- `IEventWorld.cs` (world abstraction, ~30 methods) + `MistyWorld.cs` (~850 lines) + `NullEventWorld`
- `EventManager.cs` (loads `Assets/EventManager/GameFiles/*.events`, hot reload, data tables, warnings),
  `EventSheet.cs` (MonoBehaviour fields: `EventFile`, `UsePhysicsMovement`, `FirstPerson`, `StealthAware`,
  `SecurityCamera`, `VentVolume`), `GameFilesEmbedded.cs`
- Tools in `My project/Tools/`: `SheetSweep` (headless validator), `KeywordsGenerator`, `EventHarness`,
  `GameFilesEmbedder`
- `.events` files live in `My project/Assets/EventManager/GameFiles/*.events`

**Non-goals for the first phase:** deleting or freezing the C# runtime; full runtime parity on day one.

### Decision to make before coding
- [ ] Fork `Misty_engine_git` (local/own build) or upstream the crate + components via PR? (GPL applies to
      engine changes; built games stay under the runtime exception.)
- [ ] Keep the C# runtime alive as the reference during the port, or cut over a feature subset at a time?

### Phase 1 — Rust parser crate (best first step; also fixes editor support)
- [ ] New workspace crate (e.g. `crates/misty_events` or `misty_engine::events`): tokens, AST, lexer,
      parser, `WordRegistry`, includes, named blocks, `var`/`const`, `bind`, data-table readers.
      Port 1:1 from `EventLexer.cs` / `EventParser.cs` / `WordRegistry.cs`.
- [ ] Diagnostics with line + column + message (tab in indent, indent not a multiple of 2, indent jump > 1,
      unterminated string, unknown word, bad shape).
- [ ] Tests: parse every shipped `.events` file with zero errors; port the `SheetSweep` and `EventHarness`
      cases as Rust tests (or compare against C# output).
- [ ] Expose the word table for tooling: `kind`, `word` template, `example`, `doc` (from `AltShape`).
- [ ] Editor integration in `crates/misty_editor/src/panels/code_editor/`:
      - new `events.rs` (or call the crate directly): tokenize, indentation structure/folds, completion,
        hover (`quick_info` in `view.rs:663` currently Lua-only)
      - `mod.rs`: `Document::new` (`comment = "#"`, `tab_size = 2`), `analysis`, `check_syntax`
      - `project.rs:285`: route `.events` to the Code Editor
      - `ui.rs:897` language label; `input.rs` completion branch; `find.rs` include `.events`;
        `diagnostics.rs` recognize `File.events:<line>`; `commands.rs` Enter auto-indent/format

### Phase 2 — Rust world bridge
- [ ] Define `EventWorld` trait from `IEventWorld.cs` (keys, distances, tags, material, near actors,
      touch/collide, sight, path/move, ground point, pose/yaw, parent/descendants, wall probes, …).
- [ ] Implement it over `misty_engine` (world + transform + colliders + physics + input + animation +
      audio + UI). Keep a `NullEventWorld` for tests.
- [ ] Pick actor identity: `Entity` vs stable handle; map script/components lookup (`EventSheet`) onto it.

### Phase 3 — Core runtime
- [ ] Port the runtime loop: sheet registration, `when` trigger polling/edges, queues, timers,
      `if`/`otherwise`/`elif`, `repeat`, `run`/named blocks, `state` gates, user values (`my …`),
      globals, messages/events, save/load hooks.
- [ ] Port core statements and the most-used triggers/conditions/actions first (movement/body, anim,
      audio, UI, damage, spawn/destroy, print).
- [ ] Behaviour parity check against C# on the shipped `.events` scenes (Door, Player, BomberDemo, …).

### Phase 4 — Feature parity modules
- [ ] Port remaining runtime areas in slices, each with its existing `.events` sheets as acceptance tests:
      camera, combat/hit, inventory/grid/equipment, buffs/skills/spells, dialogue, objectives,
      RTS orders/production/research, vehicles/altitude/flight, stealth/fog/fog-draw, cursor art,
      minimap, damage numbers, save, selection/control groups, arcade, etc.
- [ ] Port data-table loaders (`Resources`, `WeaponData`, `SpellData`, `SkillData`, `EnemyTypes`,
      `Matchups`, `Upgrades`, `ItemData`, `VendorData`, `RecipeData`, `AffixData`, `Loot`, …).

### Phase 5 — Native host integration
- [ ] Engine components/systems replacing `EventManager.cs` + `EventSheet.cs`:
      `EventSheet` component fields matching the C# ones, `EventManager` system loading `.events`
      from the project (and embedded in builds), hot reload, warnings parity.
- [ ] Scene/prefab migration or a compatibility mapping for existing `EventManager`/`EventSheet`
      components; update sample `Main.scene`.
- [ ] Build pipeline: include `.events` in game builds; retire `GameFilesEmbedder` / `GameFilesEmbedded.cs`.
- [ ] C# interop: bridge for C# scripts that referenced `EventRuntime`/`EventManager`/`EventSheet`
      (or document the break).
- [ ] Editor Play mode and built player both run the Rust runtime; remove/disable the C# runtime.

### Acceptance criteria
- [ ] All shipped `.events` files parse in Rust with the same acceptance as C# (`SheetSweep` clean).
- [ ] Rust runtime reproduces C# behaviour on the existing test scenes/harness checks.
- [ ] Misty Code Editor opens `.events` with coloring, folding, 2-space indent, completion from
      `WordRegistry`, hover docs and parser diagnostics; Find in Files includes `.events`.
- [ ] Built game runs `.events` with no C# EventManager scripts attached and no embedded C# snapshot.

### Risks / notes
- Runtime is large and actively developed; avoid parallel C#/Rust feature work for long.
- Scene/prefab migration and C# interop are easy to underestimate.
- Keep the word table in one place; do not duplicate it between runtime and editor.
- If only editor tooling is wanted, stop after Phase 1 and keep the C# runtime.