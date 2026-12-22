using Game;
using Misty;

/// <summary>
/// Direct transform writes from event values (`set my position x to ...`, `set my rotation y to ...`,
/// `set my scale z to ...`). This is an extra path next to `move`, `look at`, `tween` and `face`; no
/// existing word changes. Writing position or rotation is last-writer-wins: it drops the actor's
/// ongoing author-driven motion (wander, `still`/`face` tracker, NavMesh path, vehicle throttle,
/// climb) so a tick controller cannot overwrite the value on the next tick. A hidden or destroyed
/// actor ignores the write. A dynamic Rigidbody gets a one-time warning and the transform write
/// still happens, matching the plain-transform path of `move`.
/// </summary>
public partial class EventRuntime
{
    /// <summary>
    /// Drops the ongoing motion trackers a direct transform write ends. A rotation write also
    /// drops the `turn toward` tracker, the same as `face` owning the rotation. A position write
    /// keeps it, so a homing tick can set `my position …` and still keep turning toward its target.
    /// </summary>
    public static void ClearMotionForTransformWrite(SheetInstance sheet, TransformField field)
    {
        if (sheet == null)
            return;
        GameObject turnTarget = field == TransformField.Position ? sheet.TurnTarget : null;
        double turnRate = sheet.TurnRate;
        ClearWander(sheet);
        // ReferenceEquals keeps the restore off the engine's alive check; the slot held a live
        // target when it was read and needs no second native call.
        if (!object.ReferenceEquals(turnTarget, null))
        {
            sheet.TurnTarget = turnTarget;
            sheet.TurnRate = turnRate;
        }
    }

    public void WriteTransform(GameObject actor, TransformField field, int axis, double value, string sourceName)
    {
        if (actor == null || !actor.activeInHierarchy)
            return;
        if (field == TransformField.Position || field == TransformField.Rotation)
        {
            SheetInstance sheet = SheetFor(actor);
            if (sheet != null)
            {
                StopAgent(actor, false);
                ClearMotionForTransformWrite(sheet, field);
                ClearVehicle(sheet);
                StopClimb(sheet);
            }
            Rigidbody body = actor.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
                WarnOnce("transform-rigidbody:" + (sourceName ?? ""),
                    "EventRuntime: writing " + TransformValues.Label(field, axis) + " on \"" + sourceName +
                    "\" while it has a dynamic Rigidbody — the physics step can overwrite it; make the body kinematic or use `move`");
        }
        TransformValues.Write(actor, field, axis, value);
        // Writing height directly ends the altitude pin: the next tick captures the new Y as the ground.
        if (field == TransformField.Position && axis == 1)
            altitudeGrounds.Remove(actor);
    }
}
