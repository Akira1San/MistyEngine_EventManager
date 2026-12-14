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
}
