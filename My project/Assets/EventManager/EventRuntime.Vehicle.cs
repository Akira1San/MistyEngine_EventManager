using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The vehicle half of Task 67: the `drive` / `steer` / `coast` / `brake` verbs set a request on the
/// sheet's <see cref="VehicleState"/>, and <see cref="TickVehicle"/> steps the pure model and moves
/// and turns the actor. The step goes through the same terrain, axis and body rules as `move`, so a
/// wall still stops the actor. The old `move` / `turn` words are not changed.
/// </summary>
public partial class EventRuntime
{
    /// <summary>`drive forward|back [speed …] [accel …] [drag …]` — throttle for this tick.</summary>
    private void ExecuteDrive(EventContext context, ActionSpec spec)
    {
        SheetInstance sheet = context.Sheet;
        if (sheet == null || context.Me == null)
            return;
        sheet = DriveTargetSheet(context);
        if (sheet == null)
            return;
        VehicleController controller = ControllerOf(sheet);
        // A drive ends a wander, a still park and a face tracker, as a real move does. The vehicle
        // state itself is kept, so the speed already built up carries into this tick.
        ClearWander(context.Sheet);
        VehicleState vehicle = sheet.Vehicle;
        if (vehicle == null)
        {
            vehicle = NewVehicleState(sheet.Actor);
            sheet.Vehicle = vehicle;
        }
        vehicle.ThrottleRequest = spec.Dir == "back" ? -1.0 : 1.0;
        if (spec.VehicleSpeedNode != null)
            vehicle.MaxSpeed = VehicleSetting(context, spec.VehicleSpeedNode, VehiclePhysics.Tuning(0, controller != null ? controller.MaxSpeed : 0, VehicleMotion.DefaultSpeed));
        if (spec.VehicleAccelNode != null)
            vehicle.Accel = VehicleSetting(context, spec.VehicleAccelNode, VehiclePhysics.Tuning(0, controller != null ? controller.Accel : 0, VehicleMotion.DefaultAccel));
        if (spec.VehicleDragNode != null)
            vehicle.Drag = VehicleSetting(context, spec.VehicleDragNode, VehiclePhysics.Tuning(0, controller != null ? controller.Drag : 0, VehicleMotion.DefaultDrag));
    }

    /// <summary>`steer left|right [speed …] [accel …] [drag …]` — target turn rate for this tick,
    /// in degrees per second, with the turn accel in degrees per second squared.</summary>
    private void ExecuteSteer(EventContext context, ActionSpec spec)
    {
        SheetInstance sheet = context.Sheet;
        if (sheet == null || context.Me == null)
            return;
        ClearWander(context.Sheet);
        VehicleState vehicle = sheet.Vehicle;
        if (vehicle == null)
        {
            vehicle = NewVehicleState(sheet.Actor);
            sheet.Vehicle = vehicle;
        }
        sheet = DriveTargetSheet(context);
        if (sheet == null)
            return;
        vehicle = sheet.Vehicle ?? new VehicleState();
        sheet.Vehicle = vehicle;
        VehicleController controller = ControllerOf(sheet);
        vehicle.SteerRequest = spec.Dir == "left" ? -1.0 : 1.0;
        if (spec.VehicleSpeedNode != null)
            vehicle.TurnSpeed = VehicleSetting(context, spec.VehicleSpeedNode, VehiclePhysics.Tuning(0, controller != null ? controller.TurnSpeed : 0, VehicleMotion.DefaultTurnSpeed));
        if (spec.VehicleAccelNode != null)
            vehicle.TurnAccel = VehicleSetting(context, spec.VehicleAccelNode, VehiclePhysics.Tuning(0, controller != null ? controller.TurnAccel : 0, VehicleMotion.DefaultTurnAccel));
        if (spec.VehicleDragNode != null)
            vehicle.SteerDrag = VehicleSetting(context, spec.VehicleDragNode, VehiclePhysics.Tuning(0, controller != null ? controller.TurnAccel : 0, VehicleMotion.DefaultTurnAccel));
    }

    /// <summary>`coast` — drop the drive and steer requests, so drag brings both rates down.</summary>
    private static void ExecuteCoast(EventContext context)
    {
        SheetInstance sheet = DriveTargetSheet(context);
        VehicleState vehicle = sheet != null ? sheet.Vehicle : null;
        if (vehicle == null)
            return;
        vehicle.ClearRequests();
    }

    /// <summary>`brake` — stop speed and turn at the stronger rate instead of coasting.</summary>
    private static void ExecuteBrake(EventContext context)
    {
        SheetInstance sheet = DriveTargetSheet(context);
        VehicleState vehicle = sheet != null ? sheet.Vehicle : null;
        if (vehicle == null)
            return;
        vehicle.ThrottleRequest = 0;
        vehicle.SteerRequest = 0;
        vehicle.BrakeRequest = true;
    }

    /// <summary>The optional tuning component on a vehicle actor, or null.</summary>
    private static VehicleController ControllerOf(SheetInstance sheet)
    {
        return sheet != null && sheet.Actor != null ? sheet.Actor.GetComponent<VehicleController>() : null;
    }

    /// <summary>A new vehicle state seeded from the actor's VehicleController tuning (else defaults).</summary>
    private static VehicleState NewVehicleState(GameObject actor)
    {
        var state = new VehicleState();
        VehicleController controller = actor != null ? actor.GetComponent<VehicleController>() : null;
        if (controller == null)
            return state;
        state.MaxSpeed = VehiclePhysics.Tuning(0, controller.MaxSpeed, VehicleMotion.DefaultSpeed);
        state.Accel = VehiclePhysics.Tuning(0, controller.Accel, VehicleMotion.DefaultAccel);
        state.Drag = VehiclePhysics.Tuning(0, controller.Drag, VehicleMotion.DefaultDrag);
        state.TurnSpeed = VehiclePhysics.Tuning(0, controller.TurnSpeed, VehicleMotion.DefaultTurnSpeed);
        state.TurnAccel = VehiclePhysics.Tuning(0, controller.TurnAccel, VehicleMotion.DefaultTurnAccel);
        return state;
    }

    private static double VehicleSetting(EventContext context, ValueNode node, double fallback)
    {
        double value = context.Evaluate(node).AsNumber();
        return VehicleMotion.Setting(value, fallback);
    }

    /// <summary>Forget the vehicle state: speed, turn rate and settings go back to rest.</summary>
    private static void ClearVehicle(SheetInstance sheet)
    {
        if (sheet != null)
            sheet.Vehicle = null;
    }

    // ---- Occupancy binding (GTA2 gameplay trigger upgrade, item 7) ----
    // `enter <thing>` / `exit vehicle` record who is in which vehicle. The binding is
    // runtime-only: it moves nothing, hides nothing and does not drive the vehicle, and a load
    // drops it (like the previous state). The vehicle's own sheet keeps using `drive`/`steer`.

    /// <summary>Occupant → vehicle.</summary>
    private readonly Dictionary<object, object> vehicleOf = new Dictionary<object, object>();
    /// <summary>Vehicle → its driver (the first occupant, promoted when the driver leaves).</summary>
    private readonly Dictionary<object, object> driverOf = new Dictionary<object, object>();
    /// <summary>Vehicles whose Health reached 0 (GTA2 §7, Part B): a wreck cannot be entered or driven.</summary>
    private readonly HashSet<object> wrecked = new HashSet<object>();

    /// <summary>The live vehicle this actor is in, or null.</summary>
    public object VehicleOf(object actor)
    {
        return actor != null && vehicleOf.TryGetValue(actor, out object vehicle) ? vehicle : null;
    }

    /// <summary>The driver of that vehicle, or null.</summary>
    public object DriverOf(object vehicle)
    {
        return vehicle != null && driverOf.TryGetValue(vehicle, out object driver) ? driver : null;
    }

    /// <summary>True when this actor is an occupant (driver or passenger) of a vehicle.</summary>
    public bool IsInVehicle(object actor)
    {
        return VehicleOf(actor) != null;
    }

    /// <summary>True when this actor is the driver of the vehicle it is in.</summary>
    public bool IsDriving(object actor)
    {
        object vehicle = VehicleOf(actor);
        return vehicle != null && ReferenceEquals(DriverOf(vehicle), actor);
    }

    /// <summary>
    /// Binds <paramref name="occupant"/> to <paramref name="vehicle"/> and raises `when me enters
    /// vehicle` on the occupant's sheet (vehicle as `other`). The first occupant becomes the
    /// driver; a later one is a passenger. An actor already in a vehicle exits it first.
    /// </summary>
    public bool EnterVehicle(object occupant, object vehicle)
    {
        if (occupant == null || vehicle == null || ReferenceEquals(occupant, vehicle) ||
            wrecked.Contains(vehicle))
            return false;
        if (vehicleOf.TryGetValue(occupant, out object current))
        {
            if (ReferenceEquals(current, vehicle))
                return false;
            ExitVehicle(occupant);
        }
        string vehicleName = NameOfActor(vehicle);
        vehicleOf[occupant] = vehicle;
        RememberColor(vehicle);
        bool driverSeat = !driverOf.TryGetValue(vehicle, out object driver) || driver == null ||
            !vehicleOf.TryGetValue(driver, out object driverVehicle) || !ReferenceEquals(driverVehicle, vehicle);
        if (driverSeat)
            driverOf[vehicle] = occupant;
        SeatOccupant(occupant, vehicle, driverSeat, driverSeat ? -1 : PassengerIndex(vehicle, occupant));
        RaisePush(occupant, new PushSignal
        {
            Kind = TriggerKind.EntersVehicle,
            Name = vehicleName,
            Other = vehicle,
        });
        return true;
    }

    /// <summary>
    /// Unbinds <paramref name="occupant"/> and raises `when me exits vehicle` on its sheet
    /// (vehicle as `other`). When the driver leaves, the first remaining occupant becomes driver.
    /// </summary>
    public bool ExitVehicle(object occupant)
    {
        if (occupant == null || !vehicleOf.TryGetValue(occupant, out object vehicle))
            return false;
        vehicleOf.Remove(occupant);
        controlOf.Remove(occupant);
        if (vehicle != null)
            UnseatOccupant(occupant, vehicle);
        string vehicleName = vehicle != null ? NameOfActor(vehicle) : "";
        if (vehicle != null && driverOf.TryGetValue(vehicle, out object driver) && ReferenceEquals(driver, occupant))
        {
            driverOf.Remove(vehicle);
            foreach (KeyValuePair<object, object> pair in vehicleOf)
            {
                if (ReferenceEquals(pair.Value, vehicle))
                {
                    driverOf[vehicle] = pair.Key;
                    break;
                }
            }
        }
        if (vehicle != null)
            RaisePush(occupant, new PushSignal
            {
                Kind = TriggerKind.ExitsVehicle,
                Name = vehicleName,
                Other = vehicle,
            });
        return true;
    }

    // ---- Control mode (GTA2 §7, Part F) ----
    // `set my control "vehicle"` makes this actor's drive words act on the vehicle it sits in;
    // `set my control "normal"` (the default) makes them act on its own sheet. Runtime-only;
    // exit, a wreck, removal and a load put control back to normal.

    private readonly Dictionary<object, string> controlOf = new Dictionary<object, string>();

    /// <summary>`vehicle` or `normal`; `normal` when nothing was set.</summary>
    public string ControlOf(object actor)
    {
        return actor != null && controlOf.TryGetValue(actor, out string mode) ? mode : VehicleControlRule.Normal;
    }

    /// <summary>Sets the acting actor's control mode; `normal` clears the entry.</summary>
    public void SetControl(object actor, string mode)
    {
        if (actor == null)
            return;
        string normalized = VehicleControlRule.Normalize(mode);
        if (normalized == VehicleControlRule.Vehicle)
            controlOf[actor] = normalized;
        else
            controlOf.Remove(actor);
    }

    /// <summary>True when this actor's drive words act on the vehicle it is in.</summary>
    public bool ControlsVehicle(object actor)
    {
        return ControlOf(actor) == VehicleControlRule.Vehicle;
    }

    /// <summary>The sheet a drive/steer/coast/brake line acts on: own or bound vehicle's.</summary>
    private static SheetInstance DriveTargetSheet(EventContext context)
    {
        if (context == null || context.Sheet == null || context.Me == null)
            return null;
        object vehicle = context.Runtime != null ? context.Runtime.VehicleOf(context.Me) : null;
        SheetInstance vehicleSheet = null;
        if (vehicle is GameObject vehicleGo && vehicleGo != null && context.Runtime != null)
            vehicleSheet = context.Runtime.SheetForActor(vehicleGo);
        string control = context.Runtime != null ? context.Runtime.ControlOf(context.Me) : VehicleControlRule.Normal;
        return VehicleControlRule.DriveSheet(control, vehicle != null, context.Sheet, vehicleSheet);
    }

    /// <summary>The vehicle state for `my current speed` / `my turn speed`: the driven vehicle's under `"vehicle"` control, else the own sheet's.</summary>
    public VehicleState ControlledVehicleState(object actor, SheetInstance ownSheet)
    {
        if (ControlOf(actor) == VehicleControlRule.Vehicle)
        {
            object bound = VehicleOf(actor);
            if (bound is GameObject go && go != null)
            {
                SheetInstance sheet = SheetForActor(go);
                return sheet != null ? sheet.Vehicle : null;
            }
            return null;
        }
        return ownSheet != null ? ownSheet.Vehicle : null;
    }

    // ---- Respray (GTA2 §7, Part A) ----
    // `respray me` restores health on the actor and on its vehicle, stops the vehicle, resets
    // the colour saved for the vehicle (or the actor), and clears the global `WantedLevel`.
    // The original colour is remembered the first time the runtime sees the object.

    /// <summary>The colour an object had when the runtime first saw it, for `respray`.</summary>
    private readonly Dictionary<object, Color> originalColors = new Dictionary<object, Color>();

    /// <summary>
    /// `respray me`: restores `Health` to `MaxHealth` on the actor and on its bound vehicle
    /// (only when both stats exist), stops the vehicle, resets the saved renderer colour and
    /// sets the global `WantedLevel` to 0 when that global exists. Returns true when some
    /// health was restored.
    /// </summary>
    public bool Respray(object actor, SheetInstance ownSheet = null)
    {
        if (actor == null)
            return false;
        object vehicle = VehicleOf(actor);
        wrecked.Remove(actor);
        if (vehicle != null)
            wrecked.Remove(vehicle);
        bool restored = RestoreHealth(actor);
        if (vehicle != null && !ReferenceEquals(vehicle, actor))
            restored |= RestoreHealth(vehicle);
        StopVehicleOf(actor, ownSheet);
        if (vehicle != null)
            StopVehicleOf(vehicle, SheetForActor(vehicle as GameObject));
        ResetColor(actor);
        if (vehicle != null)
            ResetColor(vehicle);
        if (Variables != null && Variables.HasGlobal("WantedLevel"))
            Variables.SetGlobal("WantedLevel", ValueBox.OfNumber(0));
        return restored;
    }

    /// <summary>`Health` to `MaxHealth` on that actor, when both stats exist.</summary>
    private bool RestoreHealth(object target)
    {
        if (target == null || Variables == null)
            return false;
        if (!HealthManager.Exists(Variables, target, HealthManager.Health) ||
            !HealthManager.Exists(Variables, target, HealthManager.MaxHealth))
            return false;
        double max = HealthManager.Read(Variables, target, HealthManager.MaxHealth);
        HealthManager.Set(Variables, target, HealthManager.Health, max);
        return true;
    }

    /// <summary>Zeroes the speed and turn of that sheet's vehicle state, when it has one.</summary>
    private static void StopVehicleOf(object target, SheetInstance sheet)
    {
        // A physics vehicle at rest too (GTA2 §7, Part G): horizontal velocity and spin go to 0.
        GameObject go = target as GameObject;
        if (go != null)
        {
            Rigidbody body = go.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                Vector3 velocity = body.velocity;
                body.velocity = new Vector3(0f, velocity.y, 0f);
                body.angularVelocity = Vector3.zero;
            }
        }
        VehicleState state = sheet != null ? sheet.Vehicle : null;
        if (state == null)
            return;
        state.Speed = 0;
        state.YawSpeed = 0;
        state.ClearRequests();
    }

    /// <summary>Remembers the current colour first time; later calls write the remembered colour.</summary>
    private void RememberColor(object target)
    {
        GameObject go = target as GameObject;
        if (go == null || originalColors.ContainsKey(target))
            return;
        Renderer renderer = RendererOf(go);
        Material material = renderer != null ? renderer.material : null;
        if (material != null)
            originalColors[target] = material.color;
    }

    /// <summary>Writes the remembered colour back, or remembers the current one first.</summary>
    private void ResetColor(object target)
    {
        GameObject go = target as GameObject;
        if (go == null)
            return;
        Renderer renderer = RendererOf(go);
        Material material = renderer != null ? renderer.material : null;
        if (material == null)
            return;
        if (originalColors.TryGetValue(target, out Color original))
            material.color = original;
        else
            originalColors[target] = material.color;
    }

    // ---- Seat placement (GTA2 §7, Part D) ----
    // `enter` parents the occupant to the vehicle at a seat offset; `exit` (and a wreck) takes
    // the parent off and puts the actor 1.2 m out to the vehicle's right. Only scene objects
    // with transforms move; plain objects keep the binding alone.

    /// <summary>How many other passengers are already in the vehicle, zero-based.</summary>
    private int PassengerIndex(object vehicle, object occupant)
    {
        int others = 0;
        foreach (KeyValuePair<object, object> pair in vehicleOf)
        {
            if (ReferenceEquals(pair.Value, vehicle) && !ReferenceEquals(pair.Key, occupant))
                others++;
        }
        return Math.Max(0, others - 1);
    }

    /// <summary>Parents the occupant to the vehicle and puts it on its seat.</summary>
    private static void SeatOccupant(object occupant, object vehicle, bool driver, int passengerIndex)
    {
        GameObject body = occupant as GameObject;
        GameObject car = vehicle as GameObject;
        if (body == null || car == null)
            return;
        Transform seat = body.transform;
        seat.SetParent(car.transform, false);
        seat.localPosition = VehicleSeats.Offset(driver, passengerIndex);
        seat.localRotation = Quaternion.identity;
    }

    /// <summary>Unparents the occupant when it sits under the vehicle and places it at the exit point.</summary>
    private static void UnseatOccupant(object occupant, object vehicle)
    {
        GameObject body = occupant as GameObject;
        GameObject car = vehicle as GameObject;
        if (body == null || car == null)
            return;
        Transform t = body.transform;
        Transform carTransform = car.transform;
        if (t.parent == carTransform)
            t.SetParent(null, true);
        t.position = carTransform.position + carTransform.right * VehicleSeats.ExitSide;
        t.rotation = carTransform.rotation;
    }

    /// <summary>True when this vehicle is a wreck (its Health reached 0 and no respray cleared it).</summary>
    public bool IsWrecked(object vehicle)
    {
        return vehicle != null && wrecked.Contains(vehicle);
    }

    /// <summary>
    /// Turns a vehicle into a wreck (GTA2 §7, Part B): marks it, zeroes its speed and turn,
    /// and makes every occupant exit it (each raises `when me exits vehicle`). A second call
    /// is a no-op. The vehicle actor itself stays in the scene.
    /// </summary>
    public bool Wreck(object vehicle)
    {
        if (vehicle == null || !wrecked.Add(vehicle))
            return false;
        StopVehicleOf(vehicle, SheetForActor(vehicle as GameObject));
        var occupants = new List<object>();
        foreach (KeyValuePair<object, object> pair in vehicleOf)
        {
            if (ReferenceEquals(pair.Value, vehicle))
                occupants.Add(pair.Key);
        }
        for (int i = 0; i < occupants.Count; i++)
            ExitVehicle(occupants[i]);
        driverOf.Remove(vehicle);
        return true;
    }

    /// <summary>
    /// Marks a vehicle as a wreck on the poll when its `Health` stat exists and reads 0. Only
    /// actors known to be vehicles are checked: a vehicle with a `VehicleState`, a driver's
    /// vehicle, or a vehicle someone is in.
    /// </summary>
    private void CheckWreck(SheetInstance sheet)
    {
        object actor = sheet != null ? sheet.Actor : null;
        if (actor == null || wrecked.Contains(actor) || !IsKnownVehicle(actor, sheet))
            return;
        if (actor is GameObject hidden && !hidden.activeInHierarchy)
            return;
        if (!HealthManager.Exists(Variables, actor, HealthManager.Health))
            return;
        if (HealthManager.Read(Variables, actor, HealthManager.Health) > 0)
            return;
        Wreck(actor);
    }

    private bool IsKnownVehicle(object actor, SheetInstance sheet)
    {
        if (sheet != null && sheet.Vehicle != null)
            return true;
        if (driverOf.ContainsKey(actor))
            return true;
        foreach (KeyValuePair<object, object> pair in vehicleOf)
        {
            if (ReferenceEquals(pair.Value, actor))
                return true;
        }
        return false;
    }

    /// <summary>
    /// `my vehicle health` / `my vehicle max health` (GTA2 §7, Part B): the `Health` or
    /// `MaxHealth` stat of the vehicle this actor is in; on a vehicle's own sheet (one with a
    /// `VehicleState`) its own stat; 0 when there is no such stat.
    /// </summary>
    public double VehicleStatOf(object actor, SheetInstance ownSheet, string stat)
    {
        object vehicle = VehicleOf(actor);
        if (vehicle == null && ownSheet != null && ownSheet.Vehicle != null)
            vehicle = actor;
        if (vehicle == null || Variables == null)
            return 0;
        return HealthManager.Exists(Variables, vehicle, stat)
            ? HealthManager.Read(Variables, vehicle, stat)
            : 0;
    }

    /// <summary>Drops every occupancy entry for a removed actor or vehicle, silently (no pushes).</summary>
    private void LeaveVehicleFor(object actor)
    {
        if (actor == null)
            return;
        if (vehicleOf.TryGetValue(actor, out object vehicle))
        {
            vehicleOf.Remove(actor);
            controlOf.Remove(actor);
            if (vehicle != null && driverOf.TryGetValue(vehicle, out object driver) && ReferenceEquals(driver, actor))
            {
                driverOf.Remove(vehicle);
                foreach (KeyValuePair<object, object> pair in vehicleOf)
                {
                    if (ReferenceEquals(pair.Value, vehicle))
                    {
                        driverOf[vehicle] = pair.Key;
                        break;
                    }
                }
            }
        }
        driverOf.Remove(actor);
    }

    /// <summary>True while the bound vehicle still exists and is active.</summary>
    private bool VehicleAlive(object vehicle)
    {
        if (vehicle == null)
            return false;
        var go = vehicle as GameObject;
        if (go != null)
            if (wrecked.Contains(vehicle))
                return false;
            return go != null && go.activeInHierarchy;
        return true;
    }

    /// <summary>The display name of an occupant or vehicle, from the world or the GameObject.</summary>
    private string NameOfActor(object actor)
    {
        if (actor == null)
            return "";
        if (World != null)
        {
            string name = World.NameOf(actor);
            if (!string.IsNullOrEmpty(name))
                return name;
        }
        var go = actor as GameObject;
        return go != null ? go.name : "";
    }

    /// <summary>
    /// `my vehicle speed` (GTA2 gameplay trigger upgrade, item 7): the current speed of the
    /// vehicle this actor is in; on a vehicle's own sheet, its own `VehicleState.Speed`; else 0.
    /// </summary>
    public double VehicleSpeedOf(object actor, SheetInstance ownSheet = null)
    {
        object vehicle = VehicleOf(actor);
        if (vehicle is GameObject vehicleGo && vehicleGo != null)
        {
            SheetInstance vehicleSheet = SheetForActor(vehicleGo);
            if (vehicleSheet != null && vehicleSheet.Vehicle != null)
                return vehicleSheet.Vehicle.Speed;
        }
        if (ownSheet != null && ownSheet.Vehicle != null)
            return ownSheet.Vehicle.Speed;
        if (actor is GameObject ownGo && ownGo != null)
        {
            SheetInstance own = SheetForActor(ownGo);
            if (own != null && own.Vehicle != null)
                return own.Vehicle.Speed;
        }
        return 0;
    }

    /// <summary>
    /// One tick of every vehicle actor: step the pure model, turn the hull by turn rate × dt, and
    /// move it along its facing by speed × dt through the terrain, axis and body rules of `move`.
    /// A step the world refuses (terrain, a wall, a frozen axis) zeroes the speed, so the same wall
    /// keeps stopping the actor and the next tick does not build speed again inside it.
    /// </summary>
    private void TickVehicle(double delta)
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            CheckWreck(sheet);
            if (sheet.Vehicle != null && wrecked.Contains(sheet.Actor))
                StopVehicleOf(sheet.Actor, sheet);
            if (sheet.Vehicle == null || wrecked.Contains(sheet.Actor))
                continue;
            VehicleState vehicle = sheet.Vehicle;
            if (delta <= 0.0)
            {
                vehicle.ClearRequests();
                continue;
            }
            VehicleMotion.Step(vehicle, delta);
            GameObject actor = sheet.Actor;
            double yaw = vehicle.YawSpeed * delta;
            if (Math.Abs(yaw) > 1e-9)
                actor.transform.Rotate(0f, (float)yaw, 0f);
            // Physics path (GTA2 §7, Part G): a non-kinematic Rigidbody vehicle takes velocity
            // along its forward (Y kept from the body) and turns by MoveRotation; walls and
            // collisions are the physics engine's job.
            Rigidbody body = actor.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                Vector3 currentVelocity = body.velocity;
                body.velocity = VehiclePhysics.Velocity(actor.transform.forward, vehicle.Speed, currentVelocity.y);
                body.MoveRotation(VehiclePhysics.Yaw(actor.transform.rotation, yaw));
                continue;
            }
            double distance = vehicle.Speed * delta;
            if (Math.Abs(distance) > 1e-9)
            {
                Vector3 from = actor.transform.position;
                Vector3 next = from + actor.transform.forward * (float)distance;
                if (TerrainBlocksStep(sheet.Variables, actor, next) ||
                    !WalkHeading(sheet, next - from, out Vector3 walked) ||
                    !StepBody(actor, walked))
                    vehicle.Speed = 0.0;
            }
        }
    }
}
