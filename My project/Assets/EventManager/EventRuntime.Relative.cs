using Game;

/// <summary>
/// Facing / relative geometry values (GTA2 gameplay trigger upgrade): `distance to &lt;thing&gt;`,
/// `angle to &lt;thing&gt;`, `height above ground` and `position x|y|z of &lt;thing&gt;` read the
/// acting sheet's actor against a live target. The target resolves like the target of
/// `me is near &lt;thing&gt;` (`me`, `other`, an aim target, `nearest Enemy`, `random Guard` or a
/// scene actor name). The pure rules live in <see cref="FacingGeometry"/>.
/// </summary>
public partial class EventRuntime
{
    public ValueBox ReadRelativeValue(EventContext context, RelativeValueKind kind, int axis,
        string thing)
    {
        if (context == null)
            return new ValueBox();
        IEventWorld world = World;
        if (kind == RelativeValueKind.HeightAboveGround)
        {
            if (ReferenceEquals(context.Me, null) || world == null)
                return ValueBox.OfNumber(0);
            return ValueBox.OfNumber(world.HeightAboveGround(context.Me));
        }
        object target = Conditions.ResolveRangeTarget(context, thing);
        if (target == null)
        {
            WarnOnce("relative-missing:" + (thing ?? "").ToLowerInvariant(),
                "EventRuntime: no actor \"" + thing + "\" in the scene for `distance to` / " +
                "`angle to` / `position … of` \u2014 it reads " +
                (kind == RelativeValueKind.DistanceTo ? "a very large distance" : "0"));
            return kind == RelativeValueKind.DistanceTo
                ? ValueBox.OfNumber(FacingGeometry.MissingDistance)
                : ValueBox.OfNumber(0);
        }
        if (kind == RelativeValueKind.DistanceTo)
        {
            if (ReferenceEquals(context.Me, null) || world == null)
                return ValueBox.OfNumber(FacingGeometry.MissingDistance);
            return ValueBox.OfNumber(world.Distance2D(context.Me, target));
        }
        if (world == null)
            return ValueBox.OfNumber(0);
        if (kind == RelativeValueKind.AngleTo)
        {
            if (ReferenceEquals(context.Me, null) ||
                !world.TryPose(context.Me, out double sx, out _, out double sz, out double syaw) ||
                !world.TryPose(target, out double tx, out _, out double tz, out _))
                return ValueBox.OfNumber(0);
            return ValueBox.OfNumber(FacingGeometry.AngleTo(sx, sz, syaw, tx, tz));
        }
        if (kind == RelativeValueKind.PositionOf)
        {
            if (!world.TryPose(target, out double tx, out double ty, out double tz, out _))
                return ValueBox.OfNumber(0);
            return ValueBox.OfNumber(axis == 0 ? tx : axis == 1 ? ty : tz);
        }
        return new ValueBox();
    }
}
