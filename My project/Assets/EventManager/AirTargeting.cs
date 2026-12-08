using System;
using Game;
using Misty;

/// <summary>
/// Air targeting (port of Flax <c>Runtime/AirTargeting.cs</c>, Task 28 Part D): what <c>target</c>
/// means while a fight is running, and whether this unit may hit a written unit type at all.
///
/// <c>target</c> is the thing a unit is engaging: Flax reads the actor in its active order and,
/// when it has none — an idle sheet, or an event that is only starting the order — the actor whose
/// event is running (<c>other</c>). Misty has no order queue yet (13.7c-1), so the <c>other</c>
/// half is all that exists; both resolve to a scene actor, so <c>target is air</c> and
/// <c>me can attack target</c> work in an event body.
///
/// <c>me can attack air</c> / <c>me can attack ground</c> ask the matchup table about a type
/// instead of a named actor, and <see cref="Refusal"/> is the same answer phrased for an
/// <c>attack</c> order that cannot possibly land.
/// </summary>
public static class AirTargeting
{
    /// <summary>The pronoun a sheet writes for "the thing this unit is engaging".</summary>
    public const string Pronoun = "target";

    /// <summary>The word that means the land unit type on an attack gate.</summary>
    public const string Ground = "ground";

    /// <summary>
    /// The canonical unit type a written type names, with <c>ground</c> read as <c>land</c> so the
    /// RTS wording <c>can attack ground</c> works. Null when the word is an actor name instead.
    /// </summary>
    public static string Canonical(string written)
    {
        if (!string.IsNullOrWhiteSpace(written) &&
            string.Equals(written.Trim(), Ground, StringComparison.OrdinalIgnoreCase))
            return UnitTypes.Land;
        return UnitTypes.Canonical(written);
    }

    /// <summary>
    /// The actor <c>target</c> points at: the active order's target while there is one, otherwise
    /// the actor whose event is running. Null when neither exists.
    /// </summary>
    public static object TargetOf(EventContext context)
    {
        if (context == null)
            return null;
        return OrderTargetOf(context) ?? context.Other;
    }

    /// <summary>
    /// The active order's target actor, or null for an idle/stopped unit and for an order that
    /// points at a clicked position instead of an actor.
    /// </summary>
    private static object OrderTargetOf(EventContext context)
    {
        // Flax reads `context.Runtime.Orders.CurrentOrderOf(me).Target`: an `attack Enemy` order
        // makes `target` mean that Enemy, which is what `me is in range of target` asks about.
        // An order pointing at a clicked position has no actor, and reads as target-less.
        if (context.Runtime == null || context.Me == null)
            return null;
        UnitOrder order = context.Runtime.Orders.CurrentOrderOf(context.Me);
        return order != null ? order.Target : null;
    }

    /// <summary>
    /// The type a unit counts as for the air gate: anything holding an altitude above 0 is air,
    /// whatever <c>my unit type</c> says, because a building lifted with `lift off`
    /// (<see cref="EventRuntime.IsLifted"/>) is up in the sky rather than standing where a land
    /// unit could reach it. Flax read the same thing through <c>Altitude.IsAirborne</c>.
    /// </summary>
    public static string EffectiveTypeOf(EventVariables variables, object unit)
    {
        return IsAirborne(variables, unit) ? UnitTypes.Air : UnitTypes.TypeOf(variables, unit);
    }

    /// <summary>
    /// The runtime-aware form: a building the session lifted counts as air even before its
    /// `my altitude` mirror is readable from the store asking the question, because lift-off state
    /// lives on the runtime rather than in one sheet's table (Misty keeps a store per sheet).
    /// </summary>
    public static string EffectiveTypeOf(global::EventRuntime runtime, EventVariables variables, object unit)
    {
        if (runtime != null && unit is GameObject actor && runtime.IsLifted(actor))
            return UnitTypes.Air;
        return EffectiveTypeOf(variables, unit);
    }

    /// <summary>True when the unit is off the ground: a `lift off` mirror above 0 (`my altitude`).</summary>
    public static bool IsAirborne(EventVariables variables, object unit)
    {
        if (variables == null || unit == null)
            return false;
        return variables.HasLocal(unit, EventRuntime.AltitudeVariable) &&
               variables.GetLocal(unit, EventRuntime.AltitudeVariable).AsNumber() > 0;
    }

    /// <summary>`target is air` / `target is land` — the pointed-at unit's type.</summary>
    public static bool IsType(EventContext context, object target, string written)
    {
        string wanted = Canonical(written);
        EventVariables variables = context != null && context.Sheet != null ? context.Sheet.Variables : null;
        if (wanted == null || target == null)
            return false;
        return string.Equals(EffectiveTypeOf(context.Runtime, variables, target), wanted,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// `me can attack air` / `me can attack ground`: this unit's type against the written one,
    /// through the matchup table (so a scene's authored rows apply).
    /// </summary>
    public static bool CanAttackType(EventContext context, string written)
    {
        string defender = Canonical(written);
        EventVariables variables = context != null && context.Sheet != null ? context.Sheet.Variables : null;
        if (context == null || defender == null)
            return false;
        return Matchups.CanAttack(variables, EffectiveTypeOf(context.Runtime, variables, context.Me), defender);
    }

    /// <summary>Whether an `attack` on this actor can land at all, per the table.</summary>
    public static bool CanEngage(EventContext context, object target)
    {
        return Matchups.CanAttackTarget(context, target);
    }

    /// <summary>
    /// The single warning an <c>attack</c> order writes for a pair the table forbids, or null when
    /// the attack may start. Names the global that would allow the pair, so the line points at the
    /// fix instead of silently doing nothing.
    /// </summary>
    public static string Refusal(EventContext context, object target)
    {
        if (context == null || target == null || CanEngage(context, target))
            return null;
        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : null;
        string mine = EffectiveTypeOf(context.Runtime, variables, context.Me);
        string theirs = EffectiveTypeOf(context.Runtime, variables, target);
        return "`attack` can't hit that target: a " + mine + " unit cannot attack a " + theirs +
               " unit. Set " + Matchups.VariableFor(mine, theirs) + " to true if it should be able to.";
    }
}
