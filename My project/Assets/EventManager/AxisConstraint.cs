using System;

/// <summary>
/// Which of an actor's axes its walking moves may not travel along (Flax
/// <c>Runtime/AxisConstraint.cs</c>, <c>Task_FPS</c> Phase 5 Part D), ported whole. A flag set, so
/// "no axis" and "all three" are both ordinary values.
///
/// <code>
/// AxisConstraint.Of(false, false, false) == AxisFreeze.None
/// AxisConstraint.Of(true, false, false) == AxisFreeze.X
/// AxisConstraint.Of(true, true, true)  == AxisFreeze.All
/// AxisConstraint.Heading(AxisFreeze.X, 0.5, 0, 0.5) -> (0, 0, 0.5)   // slides along Z
/// AxisConstraint.Heading(AxisFreeze.X, 1, 0, 0)     -> stands still
/// </code>
///
/// This is not a word and not a physics joint: it only drops the part of a move heading that points
/// along a frozen axis, and the walk does the rest. A heading that pointed entirely along a frozen
/// axis leaves nothing to walk, which is what makes "stay on this rail" a stand-still instead of a
/// slide. Warps (<c>teleport</c>, <c>spawn</c>, a <c>goto</c>'s final snap) are not walking and are
/// not filtered.
/// </summary>
[Flags]
public enum AxisFreeze
{
    /// <summary>Free movement — the default for every actor.</summary>
    None = 0,

    /// <summary>No travel along X (the actor's right/left).</summary>
    X = 1,

    /// <summary>No travel along Y (up/down) — the one that keeps a walk at its own height.</summary>
    Y = 2,

    /// <summary>No travel along Z (forward/back).</summary>
    Z = 4,

    /// <summary>Pinned on every axis, so a walking move is a no-op.</summary>
    All = X | Y | Z,
}

/// <summary>
/// The pure axis-freeze rule (Flax <c>Runtime/AxisConstraint.cs</c>). The flags a sheet asks for
/// live in its own `my ConstraintX` / `my ConstraintY` / `my ConstraintZ` variables, one per axis,
/// written as 1 to freeze that axis.
/// </summary>
public static class AxisConstraint
{
    /// <summary>Prefix of the per-actor variables: <c>ConstraintX</c> is `my ConstraintX`.</summary>
    public const string VariablePrefix = "Constraint";

    /// <summary>A variable counts as on above this, so a rounded or written 1 is on and 0 is off.</summary>
    public const double OnThreshold = 0.5;

    /// <summary>The freeze a sheet's three axis boxes ask for.</summary>
    public static AxisFreeze Of(bool x, bool y, bool z)
    {
        AxisFreeze frozen = AxisFreeze.None;
        if (x)
            frozen |= AxisFreeze.X;
        if (y)
            frozen |= AxisFreeze.Y;
        if (z)
            frozen |= AxisFreeze.Z;
        return frozen;
    }

    /// <summary>
    /// The freeze from the three numbers a sheet keeps, 1 for frozen. A name a sheet never wrote
    /// reads 0, so it is free.
    /// </summary>
    public static AxisFreeze OfNumbers(double x, double y, double z)
    {
        return Of(x > OnThreshold, y > OnThreshold, z > OnThreshold);
    }

    /// <summary>
    /// True when <paramref name="axis"/> is frozen. A letter that is not an axis is never frozen,
    /// so a typo stops nothing instead of stopping everything.
    /// </summary>
    public static bool IsFrozen(AxisFreeze frozen, char axis)
    {
        switch (axis)
        {
            case 'x':
            case 'X':
                return (frozen & AxisFreeze.X) != 0;
            case 'y':
            case 'Y':
                return (frozen & AxisFreeze.Y) != 0;
            case 'z':
            case 'Z':
                return (frozen & AxisFreeze.Z) != 0;
            default:
                return false;
        }
    }

    /// <summary>
    /// The variable name of one axis (<c>x</c> → <c>ConstraintX</c>), so a sheet gates on
    /// `my ConstraintX is 1`.
    /// </summary>
    public static string VariableName(char axis)
    {
        char upper = char.ToUpperInvariant(axis);
        if (upper != 'X' && upper != 'Y' && upper != 'Z')
            return VariablePrefix;
        return VariablePrefix + upper;
    }

    /// <summary>
    /// Drops the frozen part of a move heading. The rest is not re-normalised: a diagonal is
    /// exactly as fast as it always was, and whatever survives is the step the actor still gets.
    /// </summary>
    public static void Heading(AxisFreeze frozen, double x, double y, double z,
        out double outX, out double outY, out double outZ)
    {
        outX = IsFrozen(frozen, 'x') ? 0.0 : x;
        outY = IsFrozen(frozen, 'y') ? 0.0 : y;
        outZ = IsFrozen(frozen, 'z') ? 0.0 : z;
    }

    /// <summary>True when a heading has nothing left to travel along, so the tick is a no-op
    /// rather than a slide somewhere the actor did not ask to go.</summary>
    public static bool StopsMove(double x, double y, double z)
    {
        return Math.Abs(x) < 1e-6 && Math.Abs(y) < 1e-6 && Math.Abs(z) < 1e-6;
    }
}
