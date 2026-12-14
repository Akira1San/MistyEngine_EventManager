using System;

/// <summary>
/// The pure half of the stance geometry (Flax <c>Runtime/Stance.cs</c>): how short a crouch makes
/// the body, where the capsule's centre has to sit so the feet stay on the floor, and how far the
/// eye comes down with the head.
///
/// <b>Units:</b> metres, like the rest of the port, so Flax's 20 cm floor is <b>0.2 m</b> and a
/// 1.8 m body crouches to <b>0.99 m</b> (Flax's 55%).
///
/// Nothing here knows about the engine: <c>EventRuntime.Stance.cs</c> reads the numbers off the
/// actor's own <c>CharacterController</c> and camera child, writes the answer, and puts the
/// authored values back on <c>stand</c>.
/// </summary>
public static class CrouchStance
{
    /// <summary>Share of the standing height a crouch keeps (Flax
    /// <c>Stance.CrouchHeightFactor</c>): 1.8 m becomes 0.99 m.</summary>
    public const double HeightFactor = 0.55;

    /// <summary>The shortest body a crouch may produce, so a tiny authored body cannot flatten
    /// into the floor (Flax's <c>MinCrouchHeight</c> of 20 cm).</summary>
    public const double MinHeight = 0.2;

    /// <summary>The height used to lower the eye when the actor has no
    /// <c>CharacterController</c>: a doorway-sized body, so the head still comes down.</summary>
    public const double DefaultBodyHeight = 1.8;

    /// <summary>The crouched body height for a standing one.</summary>
    public static double Height(double standHeight)
    {
        return Math.Max(MinHeight, Math.Max(0.0, standHeight) * HeightFactor);
    }

    /// <summary>
    /// The capsule centre that keeps the feet where they were: the body loses height from the top,
    /// so the centre moves down by half the lost height.
    /// </summary>
    public static double Centre(double standHeight, double standCentre, double crouchHeight)
    {
        double feet = standCentre - Math.Max(0.0, standHeight) * 0.5;
        return feet + Math.Max(0.0, crouchHeight) * 0.5;
    }

    /// <summary>
    /// How far the body and its eye drop: half of the height the crouch took away (Flax
    /// <c>Stance.Sink</c>). Never negative, so a body that grew is not lifted.
    /// </summary>
    public static double Sink(double standHeight, double crouchHeight)
    {
        return Math.Max(0.0, Math.Max(0.0, standHeight) - Math.Max(0.0, crouchHeight)) * 0.5;
    }

    /// <summary>The eye height after the sink, never below the floor.</summary>
    public static double Eye(double standEye, double standHeight, double crouchHeight)
    {
        return Math.Max(0.0, standEye - Sink(standHeight, crouchHeight));
    }

    /// <summary>Clearance the head wants over the standing height (m), so a body that just fits
    /// under a lid is not treated as free to stand.</summary>
    public const double HeadroomMargin = 0.05;

    /// <summary>
    /// The free space a standing body needs above the top of its crouched body: the height the
    /// crouch took away, plus the margin. A body that grew needs only the margin.
    /// </summary>
    public static double Headroom(double standHeight, double crouchHeight, double margin)
    {
        return Math.Max(0.0,
            Math.Max(0.0, standHeight) - Math.Max(0.0, crouchHeight)) + Math.Max(0.0, margin);
    }
}
