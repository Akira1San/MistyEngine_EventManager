using System;

/// <summary>
/// The field-of-view half of `sees` (GTA2 port, task 16): is a target inside the horizontal
/// cone an actor looks along? The `sees` trigger and the `me sees` condition both read the
/// subject's own <c>my SightFOV</c> (degrees, default 360) and ask this rule before the raycast,
/// so a sheet that never writes one keeps the full-circle sight it always had.
///
/// The angle is measured on the XZ plane, the same plane <c>World.Distance2D</c> measures the
/// reach on. A guard looking along its local +Z with <c>set my SightFOV to 180</c> sees the half
/// circle in front of it; 90 is a narrow cone, 0 sees only its own spot.
/// </summary>
public static class SightCone
{
    /// <summary>The actor's local that sets the width of its `sees` cone, in degrees.</summary>
    public const string Variable = "SightFOV";

    /// <summary>No authored `my SightFOV` means the full circle, so existing sheets do not change.</summary>
    public const double DefaultFieldOfView = 360.0;

    /// <summary>
    /// True when the offset from the watcher to the target lies inside the horizontal cone
    /// <paramref name="fieldOfView"/> degrees wide around the forward vector. The edge counts as
    /// inside. A width of 360 (or more) sees every direction; a width of 0 sees only a target
    /// standing on the watcher, which keeps the angle well defined at the one distance where it
    /// has no meaning. A zero forward vector sees only that same spot, because an actor with no
    /// facing has no cone to stand in.
    /// </summary>
    public static bool InFieldOfView(double offsetX, double offsetZ,
        double forwardX, double forwardZ, double fieldOfView)
    {
        double width = Math.Max(0.0, Math.Min(360.0, fieldOfView));
        if (width >= 360.0)
            return true;

        double distance = Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ);
        if (distance <= 1e-9)
            return true;
        if (width <= 0.0)
            return false;

        double length = Math.Sqrt(forwardX * forwardX + forwardZ * forwardZ);
        if (length <= 1e-9)
            return false;

        double cosine = (offsetX * forwardX + offsetZ * forwardZ) / (distance * length);
        if (cosine < -1.0)
            cosine = -1.0;
        else if (cosine > 1.0)
            cosine = 1.0;

        double angle = Math.Acos(cosine) * 180.0 / Math.PI;
        return angle <= width * 0.5 + 1e-9;
    }
}
