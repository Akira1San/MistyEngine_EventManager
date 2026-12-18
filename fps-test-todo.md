# FPS test todo list

One place to check every FPS feature in Play, one item at a time.
Tick an item when you try it in the editor and it does what the "expect" line says.
If it fails, write a short note under the item.

Status: almost every FPS item below has **no Play run yet**. The code and the headless
checks pass; the on-screen feel is unchecked.

## How to test

- Main scene: `My project/Assets/Scenes/FPSLookTest.scene`.
- The `Player` actor carries an `EventSheet` with `EventFile = FPSLookTest`.
- The `Player` owns a `Camera` child (the view), a `CharacterController` (walk, fall, jump)
  and a `Rigidbody` is not needed for the player.
- Needed scene actors (already in `FPSLookTest.scene` unless noted):
  - `Bullet` (bullet template; fire needs it).
  - `Ground` and four `GrassPatch` actors, tagged `Grass` (step sounds).
  - `GrassStepSound` (AudioSource with a clip, to hear steps).
  - Dynamic crate actors with a `Rigidbody` (the `Cube` actors) to test the shove.
  - `SightDebugBar` (one thin quad) only for the sight overlay test.
- Keys in `FPSLookTest.events`: mouse = look, WASD = walk, Q / E = strafe,
  Space = jump, Ctrl = crouch on/off, Shift = sprint, Tab = pointer lock on/off,
  Y / U = invert pitch on/off, Right Mouse = aim, Left Mouse = fire.
- Console should show no errors on scene start.

## 1. First-person look

- [ ] **Yaw and pitch**: move the mouse. The body turns left and right (yaw). The camera tilts up and down (pitch).
- [ ] **Walk where you look**: hold W. You walk where the view points. Turn the mouse while walking; the path turns.
- [ ] **Pitch up and down on Y / U**: press Y. The pitch is inverted. Press U. The pitch is normal again. Console prints a line for each.
- [ ] **Look sensitivity**: change `set look sensitivity to 0.12` in `FPSLookTest.events` to `0.2`. Save. In Play, the look is faster. Hot reload must reload the sheet without a restart.
- [ ] **Sensitivity floor**: set it to `0` (or a negative number). The look does not freeze; it uses the default 0.12.
- [ ] **Invert X**: add `set look invert x to true` in the sheet. Left and right swap. Remove it after the test.
- [ ] **RTS camera words are quiet**: no RTS camera input moves the view while First Person is on.

## 2. Walking, falling and step sounds

- [ ] **WASD walk**: W walks forward, S back, A left, D right. Speeds: 10 forward, 3 for the rest.
- [ ] **Strafe Q / E**: Q steps left, E steps right. Same pace as A / D.
- [ ] **Walls stop the walk**: walk into a wall. The player stops at the wall, not through it.
- [ ] **Fall off a ledge**: walk off an edge. The player falls to the floor and lands. No sink through the floor.
- [ ] **Fall speed**: the fall starts at rest and speeds up to the 20 m/s cap. It does not slam down after a climb, duct or grab.
- [ ] **Grass entry sound**: walk onto a `GrassPatch`. Console prints `step sound: grass`. It prints once per entry.
- [ ] **Stride sound**: walk on `Ground`. The step sound plays on a 0.35 s timer while moving.
- [ ] **Step bank names**: `play step sound "Grass"` finds `GrassStepSound` (or the actor named by `my GrassStep`).

## 3. Crouch and stance

- [ ] **Crouch toggle (Ctrl)**: press Ctrl. The body gets shorter and the eye drops. Press Ctrl again. The body and eye come back.
- [ ] **`me is crouched`**: a sheet condition sees the crouch state while crouched and not after standing.
- [ ] **Crouch keeps the feet on the floor**: the body's centre moves down so the feet stay on the ground.
- [ ] **Body without a controller**: a capsule-only actor still lowers its eye (no controller height change).

## 4. Sprint and stamina

- [ ] **Sprint (Shift held)**: hold Shift and walk. The pace is `my SprintSpeed` (1.6) times the walk.
- [ ] **Stamina drain**: `my Stamina` drops at 50 per second while Shift is held and the body really moves. Standing still with Shift held drains nothing.
- [ ] **Empty pool**: the sprint drops by itself at 0. Holding Shift then does nothing.
- [ ] **Refill**: with Shift up, the pool refills. The sprint works again when it has some.
- [ ] **Shift release**: let Shift up. The walk is back to normal.

## 5. Jump and air (`FPSLookTest.events` tuning variables)

- [ ] **Plain jump (Space)**: the hop is about 2.1 m and has a fixed length, whatever the key does.
- [ ] **Jump gate**: hold Space on the ground. You do not chain jumps.
- [ ] **Held key cannot cancel the rise**: hold W, then press Space. The player rises; the held key does not pull the body back to the floor.
- [ ] **Carry from a moving walk**: hold W and press Space. The hop keeps the forward heading at up to 3 m/s.
- [ ] **Jump from a standstill**: press Space with no key held. The hop goes straight up.
- [ ] **Carry freshness**: hold A and press Space (the hop keeps the left heading for that one hop). Release A, wait, then press Space again. The hop goes straight up, not left.
- [ ] **Carry cap**: `my JumpCarryMax` (3) caps the sideways hop speed. Set it to `1` in the sheet. A running hop is slower sideways.
- [ ] **Carry window**: `my JumpCarryWindow` (1) is how many frames a walk still counts for the hop. Set it to `0` and jump while walking; the carry drops to zero.
- [ ] **Jump strength**: change `my JumpStrength` (3.5). Higher is a higher hop. A zero, negative or broken value falls back to 3.5.
- [ ] **Minimum take-off**: `my JumpMin` (0.2) is the slowest take-off. Set it to `1` and the hop is softer.
- [ ] **Gravity**: change `my Gravity` (9.81). The jump arc and the fall use the new value together. A zero or negative value falls back to 9.81.
- [ ] **Wall jump**: press Space near a wall with `wall jump` in a sheet (or use `JumpTest.events`). The body pushes sideways at `my WallJumpPush` (2.2) and rises.
- [ ] **Double jump and wall jump words**: use `JumpTest.events` with `my Jumps 2` on a body: Space jumps, Left Shift jumps again, W wall-jumps.
- [ ] **Air control is off**: while in the air, W / A / S / D do not change the hop.

## 6. Pointer lock and cursor

- [ ] **Tab toggles the pointer**: press Tab. The pointer locks (hidden). Press Tab again. The pointer is free. A second Tab press must work (the old bug did it once only).
- [ ] **Cursor art while locked**: no `Cursor_<Name>` art shows while the pointer is locked.
- [ ] **Lock / unlock / toggle words**: each of the three words changes the lock state through the runtime state, not the engine read-back.
- [ ] **Cursor art frames**: a `Cursor_<Name>` actor with child frames loops at `my Cursor fps` (12) and follows `my Cursor hotspot` (4, 4).
- [ ] **`hide cursor` / `show cursor`**: the OS pointer is hidden and shown by these words. `my Cursor fallback` is reported once, not applied.

## 7. Aim down sights and fire (FPS Phase 4)

- [ ] **Aim (Right Mouse held)**: the view narrows to `my AimZoom` (0.75) of its hip width. The zoom is about a quarter narrower.
- [ ] **Release aim**: let Right Mouse up. The view goes back to the hip width.
- [ ] **Up while aiming (again)**: hold Right Mouse, then press Right Mouse again while still held. There must be no bad side effect; the view stays aimed.
- [ ] **Aim flag**: `my Aiming` is true while aiming and false after `stop aiming`.
- [ ] **TickAim restore**: in Play, hold Right Mouse and clear the flag without `stop aiming` (e.g. add a test key that runs `set my Aiming to 0`). The view goes back to the hip width.
- [ ] **Leaving the scene while aiming**: aim, then leave the scene (or destroy the player). No camera is left narrow.
- [ ] **Actor with no camera**: `aim down sights` raises `my Aiming`, narrows spread, and warns once that nothing zooms.
- [ ] **Fire (Left Mouse)**: one `Bullet` spawns at the player with offset 0.3. It flies along the way the player faces.
- [ ] **Aimed shot leaves along the body**: tilt the view up while aiming and fire. The bullet goes along the player's forward, not along the tilted camera (known deviation).
- [ ] **Spread narrows while aiming**: `my AimSpread` (0.5) halves the weapon's spread in the aimed state. A value of `0` gives a tight shot. Compare hip and aimed shots.
- [ ] **Weapon set**: `set weapon to "Pistol"` loads the pistol for the shots.

## 8. Walk shoves crates

- [ ] **Walk into a crate**: walk into a `Cube` with a `Rigidbody`. The crate moves ahead of the player; it does not pass through.
- [ ] **Slow walk does not shove**: a walk under 0.02 m/s pushes nothing.
- [ ] **Shove cap**: the crate gets the walk pace along the walk, capped at 3 m/s. A sprint leans the crate; it does not fling it.
- [ ] **Side and rear crates stay**: a crate beside or behind the player is not pushed.

## 9. Axis constraints

- [ ] **Freeze X**: set `my ConstraintX` to `1` on the player. The player cannot walk along X but still walks along Z.
- [ ] **Freeze Y**: set `my ConstraintY` to `1`. A scripted rise stops; a fall still works (gravity is not a walk).
- [ ] **Diagonal slide**: freeze one axis and walk diagonally. The player slides on the free axis; the speed is not re-normalized.
- [ ] **Walk only on a frozen axis**: the move stands still instead of sliding.

## 10. Sight overlay

- [ ] **Overlay needs `SightDebugBar`**: add one thin quad named `SightDebugBar` to the scene.
- [ ] **`debug sight 2.6`**: a cyan ring shows on the ground at 2.6 m.
- [ ] **Sight ray**: walk inside the ring. A flat ribbon shows to the nearest player: green with a clear path, red when a wall blocks it.
- [ ] **`debug sight 2.6 post Guard by 4`**: an amber ring shows at the post's leash radius.
- [ ] **`debug off`**: the overlay clears.
- [ ] **Bad numbers**: a `debug sight` line with no number is refused.

## 11. Stealth (needs a small test scene)

Setup: put `StealthTest.events` on the player's sheet, `StealthGuard.events` on each guard's
sheet with the `Stealth Aware` tick box on, tag shadow actors `shadow` (or `StealthShadowTag`)
with `my ShadowRadius`, and set the globals on scene start (see the header of `StealthTest.events`).

- [ ] **`my InShadow`**: stand in a shadow circle. `my InShadow` reads 1. Step out. It reads 0.
- [ ] **Crouch factor**: crouch in a shadow. The guard's `my <guard> SightDistance` drops by the 0.7 crouch factor.
- [ ] **Shadow factor**: the circle narrows the sight by 0.35. A value outside 0..1 clamps.
- [ ] **Guard modes**: a guard moves normal → suspicious → alarmed → hostile. Console prints on each.
- [ ] **Sighting report**: while a guard is alarmed or hostile, the globals `LastKnownPlayerX/Y/Z`, `LastKnownPlayerAge`, `ZoneAlert` and `ZoneAlert_<Zone>` change.
- [ ] **Beacon**: the `StealthPoint` actor (default `LastKnown`) moves to the sighting, and the guard sheet `goto LastKnown` walks to it.
- [ ] **Calm level writes nothing**: with no guard alarmed or hostile, no sighting is written.
- [ ] **Memory**: a sighting ages out after `StealthMemorySeconds` (30 s default). `0` keeps it forever; a backwards clock does not age it negative.

## 12. Security cone (needs a small test scene)

Setup: put `SecurityConeTest.events` on the camera actor's sheet with the `Security Camera` tick
box on, point the actor's forward at the corridor, put `SecurityAlarm.events` on the player.

- [ ] **Meter fill**: stand in the cone with a clear path. `CameraDetection` goes 0 → 100 over `my CameraFillSeconds` (2.5 s).
- [ ] **Meter drain**: leave the cone. The meter drains over `my CameraDrainSeconds` (4 s).
- [ ] **Cone size**: 70° across by 9 m deep by default. `my CameraFOV` and `my CameraRange` change it.
- [ ] **Walls block the cone**: with `my CameraWalls` at 1, a wall between the lens and the player stops the fill.
- [ ] **Pan Q / E**: the lens pans. The cone moves with the actor's forward.
- [ ] **Own meter (keys 1 / 2)**: `my CameraMeter` names a separate meter. `CameraDetection` stays clean.
- [ ] **Cut the feed (K)** and **restore (L)**: `CamerasLive` 0 drains the meter and stops all cameras; 1 brings them back.
- [ ] **Clear the alarm (R)**: `AlarmRaised` goes back to 0.
- [ ] **No wake at idle**: a camera that watches nothing does not write `CameraDetection` every tick.
- [ ] **Alarm edge**: `when CameraDetection becomes 100` raises the alarm once per fill.

## 13. Vent crawl (needs a small test scene)

Setup: `VentCrawlTest.events` on the player's sheet, `VentDuct.events` on a box actor sized to
the shaft, with the `Vent Volume` tick box on that actor's sheet.

- [ ] **Crawl in crouched**: crouch and walk into the duct. The body stays on the duct's axis.
- [ ] **Clamp**: push against a wall, the roof or an end. The body is pushed back inside by `my CrawlRadius` (0.25 m default). A diagonal crawl does not slip out through a corner.
- [ ] **Held crouch**: `my VentForceCrouch` (1) holds the crouch inside the duct. `stand` is refused inside, and warns once.
- [ ] **Crawl out**: walk out the far end. The body stands again.
- [ ] **Rails only**: set `my VentForceCrouch` to `0`. The duct rails movement but does not hold the crouch.
- [ ] **Thin duct**: a duct thinner than the body centres that axis instead of flipping the limit.
- [ ] **Small corrections ignored**: a correction under 0.005 m is not written.

## 14. Augs (Flax Phase 2)

Setup: put `Player_Augs.events` on the player's sheet.

- [ ] **Pool start**: `my AugEnergy` 100, `my AugEnergyMax` 100, `my AugEnergyRegen` 4 per second, `my Praxis` 12.
- [ ] **Buy (keys 1–5)**: spending Praxis raises an aug level. A price you cannot pay leaves the level alone.
- [ ] **Toggle (F / G / H)**: an aug switches on and off.
- [ ] **Activation floor**: an aug does not start below 10 energy.
- [ ] **Drain**: an on aug drains energy at its `_Drain` rate (10 per second by default). With nothing on, the pool refills.
- [ ] **Exhaustion**: energy at 0 switches the aug off and starts its `_Cooldown`.
- [ ] **Cloak look**: `Aug_Cloak` on with `_Hide` turns the player's renderer off. Off turns it back on.
- [ ] **Speed augs**: a `_Speed` aug and a Haste aug on `my Pace` multiply the walk pace (clamped 0.1–10) and stack with crouch and sprint.
- [ ] **Jump aug**: the Jump aug raises `my JumpPower`; the hop gets higher.
- [ ] **Name trap**: `Aug_Speed` is read as the `_Speed` knob, never as a level. Use `Aug_Haste` for a speed aug.
- [ ] **Destroyed actor**: an aug on a destroyed actor does not cause an error.

## 15. Playstyle label (Flax Phase 10)

- [ ] **Auto off by default**: no `PlaystyleAuto` global means the tick writes nothing.
- [ ] **Auto on**: set `PlaystyleAuto` to `1` and write the `LethalCount` / `StealthCount` globals. `Playstyle` becomes `clean`, `stealth`, `lethal` or `mixed` as the counts change.
- [ ] **No spam**: `Playstyle` is written only when the label changes.
- [ ] **Bias**: set `PlaystyleBias`. A lead wider than the bias names that side; otherwise the label is `mixed`.
- [ ] **Bad counts**: a negative count or bias counts as 0. No fifth label appears.

## 16. Mission and objectives (FPS Phase 7)

- [ ] **Stage and complete**: use `LabMission.events` or `ObjectivesTest.events`. `complete objective "<id>"` moves the objective once; a second call does nothing.
- [ ] **Fail edge**: `fail objective "<id>"` raises `when objective "<id>" is failed` once, separate from the complete edge.
- [ ] **Success gate**: `when all objectives are completed` fires once when the last pending objective completes, and only when at least one objective was staged and none failed.
- [ ] **Re-arm**: stage a new objective after the gate. The gate fires again when that one completes.
- [ ] **Tracker rows**: `ObjectiveListRow1`, `ObjectiveListRow2`, ... paint the pending rows. A row leaves the list the moment it is no longer pending.
- [ ] **Tracker print (Z)**: prints each objective's state (0 pending, 1 complete, 2 failed).

## 17. Other FPS-linked checks

- [ ] **Player input bindings**: use `PlayerInputTest.events`: `bind player 1 jump to Space` / `bind player 2 jump to Return`. Player 1 and Player 2 jump fires on their own keys.
- [ ] **Player actions**: `when shoot is pressed`, `when sprint is pressed` and the other action names from the input catalogue fire on their bound key.
- [ ] **Sound bank names**: `play sound "sounds/hurt.wav"` finds a bank actor called `hurt` (exact name first, then key, then suffixes).
- [ ] **Reach value**: `me is near player by my Reach` and `me sees player by my Reach` follow the live `my Reach` value.
- [ ] **Distance value**: `player 1 is near me by my Reach` follows the live value too.

## Open items after this pass

- No FPS scene has been through a full Play run.
- `TickAim` field-of-view restore is code-reviewed only; it needs the Play check in section 7.
- `VentCrawl`, `Stealth` and `SecurityCone` have no acceptance scene yet; build one small scene each or reuse `FPSLookTest.scene` for the Play pass.
- `FPS_Player`, `FPS_Controls`, `FPS_Security`, `Player_Stealth_fps` and the other Flax FPS game sheets are not copied yet (see `tasks.md`).
