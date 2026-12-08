using System;
using Game;

/// <summary>
/// RTS flight height (27c-4, Flax Task 28 Part A): a per-unit `my altitude` — how far above the
/// ground it was over the unit holds itself. The number is an ordinary per-unit variable, so a
/// sheet writes it once (`set my altitude to 120`) and the runtime keeps the body there; writing it
/// back to 0 puts the unit down where it was flying.
///
/// Either spelling is read as the height, the capitalised one first, as in Flax's
/// <c>Runtime/Altitude.cs</c>, so a sheet that wrote `my altitude` and a HUD that reads
/// `my Altitude` are asking about the same number. A unit that never wrote one
/// is on the ground (0) and is not touched at all, which is what leaves `jump`, `platform` and
/// physics owning the vertical axis of every other actor.
///
/// This class is the pure rule; <see cref="EventRuntime.TickAltitude"/> is the tick that applies it
/// to transforms and remembers the ground under each flyer.
/// </summary>
public static class Altitude
{
    /// <summary>One spelling of the per-unit variable (the mirrored one `lift off` writes).</summary>
    public const string Variable = "altitude";

    /// <summary>Every spelling the language accepts, most common first.</summary>
    public static readonly string[] VariableNames = { "Altitude", "altitude" };

    /// <summary>True for any spelling of the per-unit altitude variable.</summary>
    public static bool IsVariableName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;
        foreach (string candidate in VariableNames)
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>
    /// The unit's height above its ground, or 0 when it never wrote one. A negative or unreadable
    /// value reads as 0 rather than pushing the actor underground. `null` when the sheet wrote no
    /// altitude at all, which is how the caller knows to leave the body alone.
    /// </summary>
    public static double? HeightOf(EventVariables variables, object unit)
    {
        if (variables == null || unit == null)
            return null;
        foreach (string name in VariableNames)
        {
            if (!variables.HasLocal(unit, name))
                continue;
            double height = variables.GetLocal(unit, name).AsNumber();
            return height > 0 ? height : 0;
        }
        return null;
    }

    /// <summary>The unit's height above its ground, or 0 when it never wrote one.</summary>
    public static double Of(EventVariables variables, object unit)
    {
        return HeightOf(variables, unit) ?? 0;
    }

    /// <summary>True when the unit is flying (its altitude is above 0).</summary>
    public static bool IsAirborne(EventVariables variables, object unit)
    {
        return Of(variables, unit) > 0;
    }

    /// <summary>The ground height under an actor at <paramref name="positionY"/>.</summary>
    public static double GroundY(double positionY, double altitude)
    {
        return positionY - Math.Max(0, altitude);
    }

    /// <summary>The world Y an actor holds when it flies <paramref name="altitude"/> above
    /// <paramref name="groundY"/>.</summary>
    public static double PinY(double groundY, double altitude)
    {
        return groundY + Math.Max(0, altitude);
    }

    /// <summary>
    /// One tick's decision for a single actor — Flax's <c>StepAltitude</c> rule, without a world.
    /// <paramref name="tracked"/> says whether the ground under it was already captured;
    /// <paramref name="groundY"/> is that ground when it was.
    /// </summary>
    public static AltitudeStep Step(bool tracked, double groundY, double positionY, double? altitude,
                                    out double y, out double newGround)
    {
        y = positionY;
        newGround = groundY;
        if (altitude == null)
            return AltitudeStep.Idle;      // no sheet ever wrote an altitude: jump/physics own Y

        double height = altitude.Value > 0 ? altitude.Value : 0;
        if (height <= 0)
        {
            if (!tracked)
                return AltitudeStep.Idle;
            // The sheet wrote 0 — or `fly … at 0` did: put it down on the ground it flew over.
            y = groundY;
            newGround = groundY;
            return AltitudeStep.Landed;
        }

        if (!tracked)
            newGround = GroundY(positionY, height);
        y = PinY(newGround, height);
        return AltitudeStep.Pinned;
    }
}

/// <summary>What one tick of <see cref="Altitude.Step"/> did to an actor.</summary>
public enum AltitudeStep
{
    /// <summary>It holds no altitude (or never wrote one) and was not touched.</summary>
    Idle,
    /// <summary>It was held at its ground plus its altitude.</summary>
    Pinned,
    /// <summary>Its altitude reached 0, so it was put down on the ground it flew over.</summary>
    Landed,
}
