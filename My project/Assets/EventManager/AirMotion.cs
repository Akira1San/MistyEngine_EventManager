using System;

/// <summary>
/// The pure half of the air motion a jump uses (Flax <c>PhysicsMovement</c>'s gravity step): how
/// fast a take-off slows, how far below the body the ground probe looks, and when a fall is over.
///
/// <b>Units:</b> metres and seconds, so Flax's 981 cm/s² is <b>9.81 m/s²</b>.
///
/// <c>EventRuntime.Body.cs</c> steps the <c>CharacterController</c> arc with these numbers, and
/// <c>MistyWorld</c> uses the probe length for `me is on ground`.
/// </summary>
public static class AirMotion
{
    /// <summary>Gravity for a take-off arc, m/s² — Flax's 981 cm/s².</summary>
    public const double Gravity = 9.81;

    /// <summary>How far past the body's own bottom the ground probe reaches (m), so a body that
    /// stands on a surface reads as grounded instead of half a millimetre short of it.</summary>
    public const double GroundMargin = 0.15;

    /// <summary>The speed one tick later: the old speed less gravity × time. A zero or missing
    /// tick changes nothing, so a paused frame cannot drop a body.</summary>
    public static double VelocityAfter(double velocity, double deltaTime)
    {
        if (deltaTime <= 0 || double.IsNaN(deltaTime))
            return velocity;
        return velocity - Gravity * deltaTime;
    }

    /// <summary>How far down from the body's centre the ground probe looks: half the height plus
    /// the margin, never negative.</summary>
    public static double ProbeLength(double height, double margin)
    {
        return Math.Max(0.0, Math.Max(0.0, height) * 0.5) + Math.Max(0.0, margin);
    }

    /// <summary>A fall ends on the tick the body is on the ground and no longer rising.</summary>
    public static bool TouchesDown(double velocity, bool grounded)
    {
        return grounded && velocity <= 0.0;
    }

    /// <summary>The fastest a fall may go, m/s — Flax's 2000 cm/s terminal fall.</summary>
    public const double FallMax = 20.0;

    /// <summary>
    /// The fastest forward carry a take-off keeps, m/s. A jump is one fixed hop: the walk's own
    /// heading at the moment of take-off, at that pace, but never above this, so a 10 m/s walk or a
    /// sprint does not turn one press of jump into a long leap.
    /// </summary>
    public const double CarryMax = 3.0;

    /// <summary>
    /// The drift a take-off keeps from the walk that launched it: the walk's heading at the walk's
    /// own pace, kept at or below <see cref="CarryMax"/>. A walk with no length, or no pace at all,
    /// carries nothing, so a jump from a standstill is a jump straight up.
    /// </summary>
    public static void Carry(double walkX, double walkZ, double walkSpeed, out double x, out double z)
    {
        x = 0.0;
        z = 0.0;
        double length = Math.Sqrt(walkX * walkX + walkZ * walkZ);
        if (length < 1e-9 || walkSpeed <= 0.0)
            return;
        double pace = Math.Min(walkSpeed, CarryMax);
        x = walkX / length * pace;
        z = walkZ / length * pace;
    }

    /// <summary>How many ticks an old walk still counts at take-off: the tick it ran and the one
    /// after, so the jump and the held-key move can be read in either order in one tick.</summary>
    public const int CarryWindow = 1;

    /// <summary>
    /// True when a walk recorded at <paramref name="lastWalkFrame"/> is still the walk the body is
    /// doing now, so a jump keeps its heading. A walk whose key came up many ticks ago no longer
    /// counts: pressing A, letting go and then jumping goes straight up instead of drifting left
    /// every jump. No walk yet (<c>int.MinValue</c>) is never fresh.
    /// </summary>
    public static bool CarryFresh(int nowFrame, int lastWalkFrame)
    {
        if (lastWalkFrame == int.MinValue)
            return false;
        int age = nowFrame - lastWalkFrame;
        return age >= 0 && age <= CarryWindow;
    }

    /// <summary>
    /// True when an ongoing move already drives the body's height, so a fall must stand down: a
    /// <c>climb</c> holds the climber on the ladder's axis, a duct clamps the crawling body, and a
    /// <c>grab</c> pulls the held body to the hold point. Two moves that write the same Y fight,
    /// and the one that loses drags the body down, so only one of them may run.
    /// </summary>
    public static bool MoveOwnsY(bool climbing, bool inDuct, bool held)
    {
        return climbing || inDuct || held;
    }

    /// <summary>
    /// One tick of a fall: gravity pulls the body down and the speed stops growing at the terminal
    /// value. A rising number is treated as a fall from rest, because the take-off arc owns a rise.
    /// </summary>
    public static double FallSpeed(double velocity, double deltaTime)
    {
        if (velocity > 0)
            velocity = 0;
        return Math.Max(-FallMax, VelocityAfter(velocity, deltaTime));
    }
}
