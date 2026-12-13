using System;

/// <summary>
/// The pure half of the stealth system (Flax <c>Task_FPS</c> Phase 3 Part C), ported from
/// <c>Runtime/StealthSystem.cs</c>: how much shorter a guard's sight gets when the player stands in an
/// authored shadow zone, and when the player is crouched.
///
/// This is not a light probe. The engine exposes no lighting sample to the runtime, so a shadow is a
/// <b>tagged zone actor</b> with its own <c>my ShadowRadius</c> (1.5 m by default — Flax's 150 cm),
/// and "is the player in shadow" is the union of those authored circles.
/// <c>EventRuntime.Stealth.cs</c> is the thin half: it asks the scene and writes the answer into the
/// ordinary variables the sheets already read — the player's <c>my InShadow</c> and each guard's
/// <c>my SightDistance</c>, which <c>sees … by my SightDistance</c> reads live every poll.
///
/// The two factors can only narrow a sight line: a factor above 1 is treated as 1, so a typo cannot
/// turn a shadow into a telescope. A base distance of zero or less stays zero, which is how a guard
/// can be authored blind without a second flag.
/// </summary>
public static class StealthSystem
{
    /// <summary>What a shadow keeps of a guard's sight: 35%.</summary>
    public const double DefaultShadowFactor = 0.35;

    /// <summary>What a crouched player keeps of a guard's sight: 70%.</summary>
    public const double DefaultCrouchFactor = 0.7;

    /// <summary>A shadow zone's radius when its actor never set <c>my ShadowRadius</c>. Flax's
    /// 150 cm is <b>1.5 m</b> here, because this port counts metres.</summary>
    public const double DefaultShadowRadius = 1.5;

    /// <summary>
    /// The guard's effective sight distance: the authored base, narrowed by the shadow factor when
    /// the player is in one, then by the crouch factor. Both factors are clamped to 0..1.
    /// </summary>
    public static double SightRadius(double baseDistance, bool inShadow, bool crouched,
        double shadowFactor = DefaultShadowFactor, double crouchFactor = DefaultCrouchFactor)
    {
        if (!(baseDistance > 0))
            return 0;

        double factor = 1.0;
        if (inShadow)
            factor *= Factor(shadowFactor);
        if (crouched)
            factor *= Factor(crouchFactor);
        return baseDistance * factor;
    }

    /// <summary>
    /// True when the point <paramref name="x"/>, <paramref name="z"/> lies inside the authored shadow
    /// circle around <paramref name="zoneX"/>, <paramref name="zoneZ"/>. The edge counts as inside,
    /// and a radius of zero or less covers nothing (a zone nobody sized is not a zone that hides the
    /// whole level).
    /// </summary>
    public static bool InShadow(double x, double z, double zoneX, double zoneZ, double radius)
    {
        if (!(radius > 0))
            return false;
        double dx = x - zoneX;
        double dz = z - zoneZ;
        return dx * dx + dz * dz <= radius * radius;
    }

    /// <summary>How far apart two authored zones are, measured centre to centre.</summary>
    public static double ZoneDistance(double ax, double az, double bx, double bz)
    {
        double dx = ax - bx;
        double dz = az - bz;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    private static double Factor(double value)
    {
        if (value < 0)
            return 0;
        return value > 1 ? 1 : value;
    }
}
