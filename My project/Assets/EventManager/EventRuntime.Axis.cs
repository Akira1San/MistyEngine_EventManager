using System;
using Game;
using Misty;

/// <summary>
/// The runtime half of <see cref="AxisConstraint"/> (Flax <c>Runtime/AxisConstraint.cs</c>,
/// <c>Task_FPS</c> Phase 5 Part D). Flax read the freeze from three tick boxes on the actor's
/// <c>EventSheet</c> and mirrored them into `my ConstraintX/Y/Z`. Misty has no inspector field, so
/// the sheet's own variables are the flag: a scene writes `my ConstraintY` as 1 and its walking
/// stops travelling along Y.
///
/// <b>What it covers:</b> the walks this script drives — the `move` verb and a `wander` leg. Both
/// read the freeze of the body that walks, drop the frozen part of the heading and stand still when
/// nothing is left. A body a <c>NavMeshAgent</c> paths (a `goto`, an order walk) is steered by the
/// engine, which has no axis filter; a warp (<c>teleport</c>, <c>spawn</c>, a <c>goto</c> snap) is
/// not a walk and is never filtered, the same rule Flax keeps. Gravity is not a walk either, so a
/// Y freeze holds a walk at its height but does not stop a fall.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The variable that freezes travel along X: <see cref="AxisConstraint.VariableName"/>.</summary>
    public static string AxisXVariable => AxisConstraint.VariableName('x');

    /// <summary>The variable that freezes travel along Y.</summary>
    public static string AxisYVariable => AxisConstraint.VariableName('y');

    /// <summary>The variable that freezes travel along Z.</summary>
    public static string AxisZVariable => AxisConstraint.VariableName('z');

    /// <summary>
    /// The freeze the walking body's own sheet asks for, read from its three variables. A sheet that
    /// wrote none of them is free, and a sheet-less body keeps every axis.
    /// </summary>
    internal AxisFreeze FrozenAxes(SheetInstance sheet)
    {
        if (sheet == null || sheet.Variables == null || sheet.Actor == null)
            return AxisFreeze.None;
        EventVariables variables = sheet.Variables;
        GameObject actor = sheet.Actor;
        return AxisConstraint.OfNumbers(
            AxisNumber(variables, actor, AxisXVariable),
            AxisNumber(variables, actor, AxisYVariable),
            AxisNumber(variables, actor, AxisZVariable));
    }

    /// <summary>
    /// The step a walking body gets after the freeze: the frozen components are dropped, and false
    /// means nothing is left, so the caller stands still instead of sliding. Not re-normalised, so a
    /// diagonal that crosses a frozen axis keeps its old speed on the axis it may still walk.
    /// </summary>
    internal static bool WalkHeading(AxisFreeze frozen, Vector3 step, out Vector3 walked)
    {
        walked = step;
        if (frozen == AxisFreeze.None)
            return true;
        AxisConstraint.Heading(frozen, step.x, step.y, step.z,
            out double x, out double y, out double z);
        if (AxisConstraint.StopsMove(x, y, z))
        {
            walked = Vector3.zero;
            return false;
        }
        walked = new Vector3((float)x, (float)y, (float)z);
        return true;
    }

    /// <summary>The step a walking body gets, with the freeze of its own sheet applied.</summary>
    internal bool WalkHeading(SheetInstance sheet, Vector3 step, out Vector3 walked)
    {
        return WalkHeading(FrozenAxes(sheet), step, out walked);
    }

    /// <summary>A `my Constraint…` variable as a number, 0 when the sheet never wrote it — no
    /// warning for an axis a scene does not keep.</summary>
    private static double AxisNumber(EventVariables variables, GameObject actor, string name)
    {
        return variables.HasLocal(actor, name) ? variables.GetLocal(actor, name).AsNumber() : 0.0;
    }
}
