using System;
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
        // A drive ends a wander, a still park and a face tracker, as a real move does. The vehicle
        // state itself is kept, so the speed already built up carries into this tick.
        ClearWander(sheet);
        VehicleState vehicle = sheet.Vehicle;
        if (vehicle == null)
        {
            vehicle = new VehicleState();
            sheet.Vehicle = vehicle;
        }
        vehicle.ThrottleRequest = spec.Dir == "back" ? -1.0 : 1.0;
        if (spec.VehicleSpeedNode != null)
            vehicle.MaxSpeed = VehicleSetting(context, spec.VehicleSpeedNode, VehicleMotion.DefaultSpeed);
        if (spec.VehicleAccelNode != null)
            vehicle.Accel = VehicleSetting(context, spec.VehicleAccelNode, VehicleMotion.DefaultAccel);
        if (spec.VehicleDragNode != null)
            vehicle.Drag = VehicleSetting(context, spec.VehicleDragNode, VehicleMotion.DefaultDrag);
    }

    /// <summary>`steer left|right [speed …] [accel …] [drag …]` — target turn rate for this tick,
    /// in degrees per second, with the turn accel in degrees per second squared.</summary>
    private void ExecuteSteer(EventContext context, ActionSpec spec)
    {
        SheetInstance sheet = context.Sheet;
        if (sheet == null || context.Me == null)
            return;
        ClearWander(sheet);
        VehicleState vehicle = sheet.Vehicle;
        if (vehicle == null)
        {
            vehicle = new VehicleState();
            sheet.Vehicle = vehicle;
        }
        vehicle.SteerRequest = spec.Dir == "left" ? -1.0 : 1.0;
        if (spec.VehicleSpeedNode != null)
            vehicle.TurnSpeed = VehicleSetting(context, spec.VehicleSpeedNode, VehicleMotion.DefaultTurnSpeed);
        if (spec.VehicleAccelNode != null)
            vehicle.TurnAccel = VehicleSetting(context, spec.VehicleAccelNode, VehicleMotion.DefaultTurnAccel);
        if (spec.VehicleDragNode != null)
            vehicle.SteerDrag = VehicleSetting(context, spec.VehicleDragNode, VehicleMotion.DefaultTurnAccel);
    }

    /// <summary>`coast` — drop the drive and steer requests, so drag brings both rates down.</summary>
    private static void ExecuteCoast(EventContext context)
    {
        VehicleState vehicle = context.Sheet != null ? context.Sheet.Vehicle : null;
        if (vehicle == null)
            return;
        vehicle.ClearRequests();
    }

    /// <summary>`brake` — stop speed and turn at the stronger rate instead of coasting.</summary>
    private static void ExecuteBrake(EventContext context)
    {
        VehicleState vehicle = context.Sheet != null ? context.Sheet.Vehicle : null;
        if (vehicle == null)
            return;
        vehicle.ThrottleRequest = 0;
        vehicle.SteerRequest = 0;
        vehicle.BrakeRequest = true;
    }

    private static double VehicleSetting(EventContext context, ValueNode node, double fallback)
    {
        double value = ValueEvaluator.Evaluate(node, context.Resolve).AsNumber();
        return VehicleMotion.Setting(value, fallback);
    }

    /// <summary>Forget the vehicle state: speed, turn rate and settings go back to rest.</summary>
    private static void ClearVehicle(SheetInstance sheet)
    {
        if (sheet != null)
            sheet.Vehicle = null;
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
            if (!Alive(sheet) || sheet.Vehicle == null)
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
