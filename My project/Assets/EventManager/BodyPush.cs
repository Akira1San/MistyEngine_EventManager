using System;

/// <summary>
/// The shove a walking body gives a dynamic body it runs into. Misty's <c>CharacterController</c>
/// casts skip dynamic bodies, so a player who walks into a crate passes through it and the physics
/// solver never sees the overlap that used to push the crate. This rule supplies the missing push:
/// the walker's own pace, along the walk, is the least speed the crate is left with.
///
/// <code>
/// BodyPush.CanShove(0)      == false            // standing still leaves a crate alone
/// BodyPush.Shove(1, 0, 3, 0, 0, out x, out z)   // x = 3, z = 0 — the crate takes the pace
/// BodyPush.Shove(1, 0, 3, 8, 0, out x, out z)   // x = 8, z = 0 — a faster crate is not slowed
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

    /// <summary>True when a walk is fast enough to shove, so a body at rest pushes nothing.</summary>
    public static bool CanShove(double walkSpeed)
    {
        return walkSpeed >= MinSpeed;
    }

    /// <summary>
    /// The speed to leave a shoved body with along the walk: the walker's own pace, or the speed
    /// the body already has along the walk when that is faster. A crate that is already flying
    /// away is never slowed down.
    /// </summary>
    public static double ShoveSpeed(double bodyAlongWalk, double walkSpeed)
    {
        return bodyAlongWalk >= walkSpeed ? bodyAlongWalk : walkSpeed;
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
