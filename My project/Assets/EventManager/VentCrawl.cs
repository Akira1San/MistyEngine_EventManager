using System;

/// <summary>
/// The pure half of the duct crawl (Flax <c>Task_FPS</c> Phase 9 Part A), ported from
/// <c>Runtime/VentCrawl.cs</c>: where a duct's box is, and where a crawling body is allowed to be
/// inside it.
///
/// A duct is a box in the volume actor's own space, with its local <b>+Z</b> running down the duct
/// and its origin at the duct's centre. <see cref="Inside"/> answers the question a trigger would,
/// and <see cref="Clamp"/> is the rail: it brings a body that poked through a wall, the roof or an
/// end back inside by the body's radius, so a diagonal crawl cannot slide out through a corner.
/// Nothing here knows about the engine, colliders or actors — <c>EventRuntime.Vent.cs</c> shares out
/// the transform and the numbers, and these rules stay checkable without a scene.
///
/// A duct thinner than the body (a 0.4 m shaft, a 0.25 m radius) centres that axis instead of
/// inverting the limit, so a badly authored volume squeezes the crawler into the middle rather than
/// throwing it to the far side.
///
/// <b>Units:</b> this port counts metres, so the default duct is <b>1.1 × 0.9 × 5 m</b> where Flax
/// used 110 × 90 × 500 cm, and a correction has to pass <b>0.005 m</b> (Flax's 0.5 cm) before it is
/// written.
/// </summary>
public static class VentCrawl
{
    /// <summary>
    /// How far a correction has to be before it is worth writing onto the body. A crawler resting
    /// against the rail sits a hair outside it, and nudging it every tick would fight the movement
    /// for a distance nobody can see.
    /// </summary>
    public const double MoveEpsilon = 0.005;

    /// <summary>A duct's default full size along its own axes, in metres.</summary>
    public const double DefaultWidth = 1.1;
    public const double DefaultHeight = 0.9;
    public const double DefaultLength = 5.0;

    /// <summary>The body's default crawl radius when its sheet never writes <c>my CrawlRadius</c>.</summary>
    public const double DefaultRadius = 0.25;

    /// <summary>True when the point is inside the box (the walls and ends count as inside).</summary>
    public static bool Inside(double x, double y, double z,
        double halfX, double halfY, double halfZ)
    {
        return Math.Abs(x) <= Math.Max(0.0, halfX)
            && Math.Abs(y) <= Math.Max(0.0, halfY)
            && Math.Abs(z) <= Math.Max(0.0, halfZ);
    }

    /// <summary>
    /// The point, brought inside the box by <paramref name="radius"/> on every inset axis. True
    /// when the correction is bigger than <see cref="MoveEpsilon"/> and should be written; the
    /// out values are the clamped point either way. A point already inside comes back unchanged
    /// and false, so calling this every tick is free.
    /// </summary>
    public static bool Clamp(double x, double y, double z,
        double halfX, double halfY, double halfZ, double radius,
        out double clampedX, out double clampedY, out double clampedZ)
    {
        clampedX = Axis(x, halfX, radius);
        clampedY = Axis(y, halfY, radius);
        clampedZ = Axis(z, halfZ, radius);
        return Math.Abs(clampedX - x) > MoveEpsilon
            || Math.Abs(clampedY - y) > MoveEpsilon
            || Math.Abs(clampedZ - z) > MoveEpsilon;
    }

    /// <summary>
    /// One axis: the value held between the walls less the body's radius. A box no wider than the
    /// body has no room to hold anything, so that axis reads the centre.
    /// </summary>
    public static double Axis(double value, double half, double inset)
    {
        double limit = Math.Max(0.0, Math.Max(0.0, half) - Math.Max(0.0, inset));
        if (limit <= 0.0)
            return 0.0;
        if (value > limit)
            return limit;
        if (value < -limit)
            return -limit;
        return value;
    }
}
