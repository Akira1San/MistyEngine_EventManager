using System;

/// <summary>
/// The pure half of the security camera (Flax <c>Task_FPS</c> Phase 5 Part C), ported from
/// <c>Runtime/SecurityCone.cs</c>: is a body inside the cone, and how far does one tick fill or drain
/// the meter.
///
/// <c>sees</c> is a distance plus a raycast with no angle, so a cone is not expressible in the
/// language — <c>when me sees player by 9</c> would watch the half of the room <i>behind</i> the camera
/// too. The angle, the range and the meter therefore live here as arithmetic, and
/// <c>EventRuntime.Security.cs</c> is the thin half that shares out a transform, asks the world about
/// walls and writes the answer to a global.
///
/// The meter is a plain number 0..100 written to <see cref="DetectionVariable"/>, and the sheet owns
/// what it means: <c>when CameraDetection becomes 100</c> is the alarm, so the alarm fires once per
/// fill and a camera that keeps looking does not raise it every tick. Nothing here knows about the
/// stealth alert registry — a camera is a sensor with a meter, and the sheet that reads the meter
/// decides who cares.
///
/// <b>Units:</b> this port counts metres, so the camera reaches <b>9 m</b> where Flax reached 900 cm,
/// and a body is watched <b>0.9 m</b> above its feet where Flax watched 90 cm.
/// </summary>
public static class SecurityCone
{
    /// <summary>The global a camera ticks up while a body is in its cone (0..100).</summary>
    public const string DetectionVariable = "CameraDetection";

    /// <summary>The global the kill switch writes; a camera ignores bodies while it reads 0.</summary>
    public const string LiveVariable = "CamerasLive";

    /// <summary>The global a security sheet raises; the alarm is one state, not a queue.</summary>
    public const string AlarmVariable = "AlarmRaised";

    /// <summary>A wall camera's default cone: 70 degrees wide, 9 metres deep.</summary>
    public const double DefaultFieldOfView = 70.0;
    public const double DefaultRange = 9.0;

    /// <summary>2.5 seconds in the beam trips it, and 4 seconds out of it forgets.</summary>
    public const double DefaultFillSeconds = 2.5;
    public const double DefaultDrainSeconds = 4.0;

    /// <summary>The meter's top, and the value <c>when CameraDetection becomes 100</c> watches.</summary>
    public const double Full = 100.0;

    /// <summary>How far above the body's feet the lens watches: roughly a standing player's chest.</summary>
    public const double DefaultTargetHeight = 0.9;

    /// <summary>
    /// True when the point offset from the lens lies inside the cone: within
    /// <paramref name="range"/> (the edge counts as inside) and within half of
    /// <paramref name="fieldOfView"/> of the forward vector. The vectors need not be
    /// unit length — the angle is measured between them — and a zero forward sees nothing,
    /// because a camera with no direction is a camera nobody armed. A body standing on the lens
    /// is inside every cone, which saves a division by zero at the one distance where the angle
    /// has no meaning.
    /// </summary>
    public static bool InCone(double offsetX, double offsetY, double offsetZ,
        double forwardX, double forwardY, double forwardZ, double fieldOfView, double range)
    {
        if (!(range > 0))
            return false;

        double distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY + offsetZ * offsetZ);
        if (distance > range)
            return false;

        double length = Math.Sqrt(forwardX * forwardX + forwardY * forwardY + forwardZ * forwardZ);
        if (length <= 1e-9)
            return false;
        if (distance <= 1e-9)
            return true;

        double cosine = (offsetX * forwardX + offsetY * forwardY + offsetZ * forwardZ) /
                        (distance * length);
        if (cosine < -1.0)
            cosine = -1.0;
        else if (cosine > 1.0)
            cosine = 1.0;

        // A negative or absurd width reads as a closed (0 degree) or a full (360 degree) cone
        // rather than as an angle that wraps and sees backwards.
        double width = Math.Max(0.0, Math.Min(360.0, fieldOfView));
        double angle = Math.Acos(cosine) * 180.0 / Math.PI;
        return angle <= width * 0.5 + 1e-9;
    }

    /// <summary>
    /// Inside the cone and not behind a wall. The two are separate questions on purpose: the
    /// cone is arithmetic this file owns and the wall is a raycast the runtime asks the world
    /// for, so a scene with no physics still has a working cone.
    /// </summary>
    public static bool Seen(bool inCone, bool hasLineOfSight)
    {
        return inCone && hasLineOfSight;
    }

    /// <summary>
    /// One tick of the meter: while <paramref name="seen"/> it climbs so that a full bar takes
    /// <paramref name="fillSeconds"/>; while not it falls so that an empty bar takes
    /// <paramref name="drainSeconds"/>. It never leaves 0..100, so a long stare cannot overflow
    /// the threshold the sheet watches, and a zero-length tick changes nothing. A fill or drain
    /// time of zero is a step, not a division: the bar is full (or empty) on the next tick.
    /// </summary>
    public static double Meter(double value, bool seen, double deltaSeconds,
        double fillSeconds, double drainSeconds)
    {
        if (!(deltaSeconds > 0))
            return Clamp(value);

        double change = seen
            ? Full * (fillSeconds > 0 ? deltaSeconds / fillSeconds : 1.0)
            : Full * (drainSeconds > 0 ? deltaSeconds / drainSeconds : 1.0);
        return Clamp(seen ? value + change : value - change);
    }

    /// <summary>The meter's own bounds.</summary>
    public static double Clamp(double value)
    {
        if (value < 0)
            return 0;
        return value > Full ? Full : value;
    }
}
