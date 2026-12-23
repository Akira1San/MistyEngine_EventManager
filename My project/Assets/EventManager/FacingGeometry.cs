using System;

/// <summary>Which relative-geometry value a name asks for (`distance to`, `angle to`,
/// `height above ground`, `position x|y|z of`).</summary>
public enum RelativeValueKind
{
    None,
    DistanceTo,
    AngleTo,
    HeightAboveGround,
    PositionOf,
}

/// <summary>
/// Facing / relative geometry (GTA2 gameplay trigger upgrade): pure ground-plane (XZ) rules for
/// `me is behind &lt;thing&gt;`, `me is in front of &lt;thing&gt;`, `me is facing &lt;thing&gt;`,
/// `me is facing away from &lt;thing&gt;` and the supporting values `distance to &lt;thing&gt;`,
/// `angle to &lt;thing&gt;`, `height above ground` and `position x|y|z of &lt;thing&gt;`.
///
/// The heading convention is the project's one rotation rule (<see cref="TransformValues"/>,
/// <see cref="TurnToward"/>): yaw in degrees, 0 = +Z, positive turns right, so the forward vector
/// is (sin yaw, cos yaw) on the XZ plane. "Behind" and "in front of" test the target's own facing;
/// "facing" and "facing away" test the subject's own facing. No engine call lives here, so the
/// math can be checked headlessly.
/// </summary>
public static class FacingGeometry
{
    /// <summary>Below this dot product the two directions count as square-on (neither in front
    /// nor behind), so a target exactly to the side is not reported as either.</summary>
    public const double SideEpsilon = 1e-6;

    /// <summary>What `distance to &lt;thing&gt;` reads when the target is not in the scene: the
    /// same "never near" answer <see cref="IEventWorld.Distance2D"/> gives.</summary>
    public const double MissingDistance = double.MaxValue;

    /// <summary>The actor's forward vector on the XZ plane for a yaw in degrees (0 = +Z,
    /// positive turns right).</summary>
    public static void Forward(double yawDegrees, out double x, out double z)
    {
        double radians = yawDegrees * Math.PI / 180.0;
        x = Math.Sin(radians);
        z = Math.Cos(radians);
    }

    private static double Dot(double ax, double az, double bx, double bz)
    {
        return ax * bx + az * bz;
    }

    /// <summary>True when the subject lies in the back half-space of the target's facing on the
    /// ground plane.</summary>
    public static bool IsBehind(double subjectX, double subjectZ, double targetX, double targetZ,
        double targetYaw)
    {
        Forward(targetYaw, out double fx, out double fz);
        return Dot(fx, fz, subjectX - targetX, subjectZ - targetZ) < -SideEpsilon;
    }

    /// <summary>True when the subject lies in the forward half-space of the target's facing on
    /// the ground plane.</summary>
    public static bool IsInFrontOf(double subjectX, double subjectZ, double targetX, double targetZ,
        double targetYaw)
    {
        Forward(targetYaw, out double fx, out double fz);
        return Dot(fx, fz, subjectX - targetX, subjectZ - targetZ) > SideEpsilon;
    }

    /// <summary>True when the subject's own forward points at the target (the target lies in the
    /// subject's forward half-space on the ground plane).</summary>
    public static bool IsFacing(double subjectX, double subjectZ, double subjectYaw,
        double targetX, double targetZ)
    {
        Forward(subjectYaw, out double fx, out double fz);
        return Dot(fx, fz, targetX - subjectX, targetZ - subjectZ) > SideEpsilon;
    }

    /// <summary>True when the subject's own forward points away from the target (the target lies
    /// in the subject's back half-space on the ground plane).</summary>
    public static bool IsFacingAway(double subjectX, double subjectZ, double subjectYaw,
        double targetX, double targetZ)
    {
        Forward(subjectYaw, out double fx, out double fz);
        return Dot(fx, fz, targetX - subjectX, targetZ - subjectZ) < -SideEpsilon;
    }

    /// <summary>
    /// Signed horizontal bearing from the subject's forward to the target, in degrees inside
    /// (-180, 180]: 0 is dead ahead, positive is to the right (the direction positive yaw turns),
    /// 90 is directly right and -90 directly left. The subject's own spot reads 0, because a
    /// bearing to itself has no direction.
    /// </summary>
    public static double AngleTo(double subjectX, double subjectZ, double subjectYaw,
        double targetX, double targetZ)
    {
        double dx = targetX - subjectX;
        double dz = targetZ - subjectZ;
        if (Math.Abs(dx) <= SideEpsilon && Math.Abs(dz) <= SideEpsilon)
            return 0;
        double bearing = Math.Atan2(dx, dz) * 180.0 / Math.PI;
        return TurnToward.ShortestAngle(bearing - subjectYaw);
    }

    /// <summary>
    /// Reads one relative value name carried in a variable name: `distance to &lt;thing&gt;`,
    /// `angle to &lt;thing&gt;`, `height above ground` or `position x|y|z of &lt;thing&gt;`.
    /// Case and repeated spaces are ignored.
    /// </summary>
    public static bool TryParseValueName(string name, out RelativeValueKind kind, out int axis,
        out string thing)
    {
        kind = RelativeValueKind.None;
        axis = 0;
        thing = "";
        if (string.IsNullOrEmpty(name))
            return false;
        string text = name.Trim();
        while (text.Contains("  "))
            text = text.Replace("  ", " ");
        string lower = text.ToLowerInvariant();
        if (lower == "height above ground")
        {
            kind = RelativeValueKind.HeightAboveGround;
            return true;
        }
        if (lower.StartsWith("distance to ", StringComparison.Ordinal))
        {
            thing = text.Substring("distance to ".Length).Trim();
            if (thing.Length == 0)
                return false;
            kind = RelativeValueKind.DistanceTo;
            return true;
        }
        if (lower.StartsWith("angle to ", StringComparison.Ordinal))
        {
            thing = text.Substring("angle to ".Length).Trim();
            if (thing.Length == 0)
                return false;
            kind = RelativeValueKind.AngleTo;
            return true;
        }
        // `position x of <thing>` / `position y of <thing>` / `position z of <thing>`.
        const string positionPrefix = "position ";
        const string ofPart = " of ";
        if (lower.StartsWith(positionPrefix, StringComparison.Ordinal))
        {
            int axisIndex = positionPrefix.Length;
            if (lower.Length > axisIndex + ofPart.Length)
            {
                char axisChar = lower[axisIndex];
                if ((axisChar == 'x' || axisChar == 'y' || axisChar == 'z') &&
                    string.CompareOrdinal(lower, axisIndex + 1, ofPart, 0, ofPart.Length) == 0)
                {
                    thing = text.Substring(axisIndex + 1 + ofPart.Length).Trim();
                    if (thing.Length == 0)
                        return false;
                    axis = axisChar == 'x' ? 0 : axisChar == 'y' ? 1 : 2;
                    kind = RelativeValueKind.PositionOf;
                    return true;
                }
            }
        }
        return false;
    }
}
