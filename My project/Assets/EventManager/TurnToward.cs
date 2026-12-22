using System;
using Game;
using Misty;

/// <summary>
/// `turn toward &lt;thing&gt; [at &lt;deg/s&gt;]` (optional convenience from the transform task,
/// 2026-12-22): a pure step rule that turns an actor toward a point, yaw and pitch together, at a
/// capped rate. It builds on the same rotation convention as the transform writer
/// (<see cref="TransformValues"/>): degrees, yaw 0 = +Z and positive yaw turns right
/// (`atan2(x, z) * 180 / PI`), positive pitch looks down (`TransformValues` writes `rotation x`).
///
/// The runtime keeps the actor pointed at the target every tick through <see cref="Step"/>, so an
/// author does not have to spell out `atan2`, `sqrt` and `clamp` by hand. No engine call lives
/// here, so the math can be checked headlessly.
/// </summary>
public static class TurnToward
{
    /// <summary>Degrees per second when `at` is not written: one full turn a second.</summary>
    public const double DefaultRate = 360.0;

    /// <summary>Pitch stops just short of straight up or straight down, as the first-person look does.</summary>
    public const double MaxPitch = 89.0;

    /// <summary>
    /// One tick of the turn from <paramref name="from"/> toward <paramref name="to"/>. Yaw and pitch
    /// each move by at most <paramref name="rateDegrees"/> * <paramref name="deltaSeconds"/>, taking
    /// the short way around for yaw. Pitch stays inside [-<see cref="MaxPitch"/>, <see cref="MaxPitch"/>].
    /// A rate of 0 or a zero step leaves the angles unchanged. False when the two points are the
    /// same place (or the step is empty), so the caller keeps the current rotation.
    /// </summary>
    public static bool Step(Vector3 from, Vector3 to, double currentYaw, double currentPitch,
        double rateDegrees, double deltaSeconds, out double newYaw, out double newPitch)
    {
        newYaw = currentYaw;
        newPitch = currentPitch;
        double dx = to.x - from.x;
        double dy = to.y - from.y;
        double dz = to.z - from.z;
        double flat = Math.Sqrt(dx * dx + dz * dz);
        if (flat < 1e-6 && Math.Abs(dy) < 1e-6)
            return false;

        // Yaw: the same heading convention as `my yaw` / `atan2(x, z)`. A point straight above or
        // below keeps the current yaw and only pitches.
        double desiredYaw = flat < 1e-6 ? currentYaw : Math.Atan2(dx, dz) * 180.0 / Math.PI;
        // Pitch: a positive X Euler looks down, so a target above the actor gives a negative pitch.
        double desiredPitch = flat < 1e-6
            ? (dy > 0 ? -MaxPitch : MaxPitch)
            : -Math.Atan2(dy, flat) * 180.0 / Math.PI;

        double maxStep = Math.Max(0.0, rateDegrees) * Math.Max(0.0, deltaSeconds);
        double dYaw = ShortestAngle(desiredYaw - currentYaw);
        double dPitch = desiredPitch - currentPitch;
        newYaw = ShortestAngle(currentYaw + Clamp(dYaw, maxStep));
        newPitch = ClampPitch(currentPitch + Clamp(dPitch, maxStep));
        return true;
    }

    /// <summary>Wraps an angle in degrees to (-180, 180].</summary>
    public static double ShortestAngle(double degrees)
    {
        double a = degrees % 360.0;
        if (a > 180.0)
            a -= 360.0;
        else if (a <= -180.0)
            a += 360.0;
        return a;
    }

    private static double Clamp(double value, double limit)
    {
        if (value > limit)
            return limit;
        if (value < -limit)
            return -limit;
        return value;
    }

    private static double ClampPitch(double pitch)
    {
        if (pitch > MaxPitch)
            return MaxPitch;
        if (pitch < -MaxPitch)
            return -MaxPitch;
        return pitch;
    }
}
