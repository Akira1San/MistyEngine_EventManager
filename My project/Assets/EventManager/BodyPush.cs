using System;

/// <summary>
/// The shove a walking body gives a dynamic body it runs into. Misty's <c>CharacterController</c>
/// casts skip dynamic bodies, so a player who walks into a crate passes through it and the physics
/// solver never sees the overlap that used to push the crate. This rule supplies the missing push:
/// the walker's own pace, along the walk, is the least speed the crate is left with — up to
/// <see cref="MaxSpeed"/>, so a fast walk or a sprint leans on the crate instead of flinging it away.
///
/// <code>
/// BodyPush.CanShove(0)       == false            // standing still leaves a crate alone
/// BodyPush.Shove(1, 0, 2, 0, 0, out x, out z)    // x = 2, z = 0 — the crate takes the pace
/// BodyPush.Shove(1, 0, 10, 0, 0, out x, out z)   // x = 3, z = 0 — a hard walk is capped
/// BodyPush.Shove(1, 0, 2, 8, 0, out x, out z)    // x = 8, z = 0 — a faster crate is not slowed
/// BodyPush.IsAhead(1, 0, 1, 0)  == true          // the crate is in front of the walk
/// BodyPush.IsAhead(1, 0, -1, 0) == false         // the crate is behind the walker
/// BodyPush.IsAhead(1, 0, 0, 1)  == false         // the crate is beside the walk
/// </code>
///
/// Engine-free, so the rule is checkable without a scene.
/// </summary>
public static class BodyPush
{
    /// <summary>How far past the controller's own radius a body is still shovable, in metres.</summary>
    public const float Reach = 0.08f;

    /// <summary>The slowest walk that shoves anything, in metres per second.</summary>
    public const double MinSpeed = 0.02;

    /// <summary>
    /// The fastest shove a walk gives, in metres per second. A crate is heavy and drags on the
    /// floor, so a 10 m/s walk presses it along at 3 m/s instead of handing it the whole pace.
    /// </summary>
    public const double MaxSpeed = 3.0;

    /// <summary>True when a walk is fast enough to shove, so a body at rest pushes nothing.</summary>
    public static bool CanShove(double walkSpeed)
    {
        return walkSpeed >= MinSpeed;
    }

    /// <summary>
    /// True when a body is in front of the walk, so only the crate the walker is heading into is
    /// shoved. The offset is measured from the walker's own centre, and the walk must have a
    /// length; a body beside the walk (square to it) or behind it is not ahead.
    /// </summary>
    public static bool IsAhead(double walkX, double walkZ, double offsetX, double offsetZ)
    {
        double length = Math.Sqrt(walkX * walkX + walkZ * walkZ);
        if (length < 1e-9)
            return false;
        return (offsetX * walkX + offsetZ * walkZ) / length > 0.0;
    }

    /// <summary>
    /// The speed to leave a shoved body with along the walk: the walker's own pace, kept at or
    /// below <see cref="MaxSpeed"/>, or the speed the body already has along the walk when that is
    /// faster. A crate that is already moving away is never slowed down.
    /// </summary>
    public static double ShoveSpeed(double bodyAlongWalk, double walkSpeed)
    {
        double pushed = Math.Min(walkSpeed, MaxSpeed);
        return bodyAlongWalk >= pushed ? bodyAlongWalk : pushed;
    }

    /// <summary>
    /// The horizontal velocity a shoved body gets. The walk is given as its own step vector
    /// (<paramref name="walkX"/>, <paramref name="walkZ"/>) and <paramref name="walkSpeed"/> is
    /// that step's speed. A walk with no length leaves the body exactly as it was.
    /// </summary>
    public static void Shove(double walkX, double walkZ, double walkSpeed,
        double bodyX, double bodyZ, out double outX, out double outZ)
    {
        outX = bodyX;
        outZ = bodyZ;
        double length = Math.Sqrt(walkX * walkX + walkZ * walkZ);
        if (length < 1e-9 || !CanShove(walkSpeed))
            return;
        double unitX = walkX / length;
        double unitZ = walkZ / length;
        double along = bodyX * unitX + bodyZ * unitZ;
        double add = ShoveSpeed(along, walkSpeed) - along;
        if (add <= 0.0)
            return;
        outX = bodyX + unitX * add;
        outZ = bodyZ + unitZ * add;
    }
}
