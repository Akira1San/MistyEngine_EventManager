using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The tick half of 27c-4's flight height (Flax <c>FlaxActions.StepAltitude</c>,
/// <c>Bridge/FlaxActions/FlaxActions.Navigation.cs:291</c>): a body whose sheet wrote
/// `my altitude` is held at that height above the ground it was over, and an altitude written back
/// to 0 puts it down on that ground. `fly to … at …` and `lift off` only write the number, so this
/// is what makes them more than a mirror.
///
/// Nothing here touches an actor that never wrote an altitude, which is exactly how `jump`,
/// `platform` and physics keep the vertical axis of every other actor: the rule is opt-in per
/// sheet, as it was in Flax. A body dropped from the table (altitude reaching 0) is not pinned
/// again until its sheet writes a new height.
///
/// The ground is captured the first time a flying body is seen (its Y minus its altitude) and kept
/// while it stays up, so a body that hovers over moving ground does not drift with it — Flax's
/// <c>AltitudeGrounds</c> table.
/// </summary>
public partial class EventRuntime
{
    private readonly Dictionary<GameObject, double> altitudeGrounds = new Dictionary<GameObject, double>();

    /// <summary>True while the runtime is holding this body at an altitude (its Y is being pinned).</summary>
    public bool IsAltitudePinned(GameObject actor)
    {
        return actor != null && altitudeGrounds.ContainsKey(actor);
    }

    /// <summary>
    /// An air chase (Flax <c>FlaxActions.Navigation.cs:227</c>): climb to the target's altitude when
    /// that target flies, otherwise keep the height this unit already holds. The ground under it is
    /// captured first when it was not already tracked, so the climb does not drag the ground with
    /// it.
    /// </summary>
    public void ChaseAltitude(SheetInstance sheet, GameObject me, GameObject target)
    {
        if (me == null || target == null)
            return;
        EventVariables variables = sheet != null ? sheet.Variables : null;
        if (variables == null)
            return;
        double mine = Altitude.Of(variables, me);
        double chase = AirPath.ChaseAltitudeFor(variables, me, target);
        if (chase <= 0 || System.Math.Abs(chase - mine) <= 0.0001)
            return;
        if (!IsAltitudePinned(me))
            altitudeGrounds[me] = Altitude.GroundY(me.transform.position.y, mine);
        variables.SetLocal(me, AltitudeVariable, ValueBox.OfNumber(chase));
    }

    /// <summary>
    /// One tick of flight height: pin every body whose sheet wrote an altitude, put down any whose
    /// altitude reached 0, and forget bodies that left the scene.
    /// </summary>
    private void TickAltitude()
    {
        if (altitudeGrounds.Count > 0)
        {
            var gone = new List<GameObject>();
            foreach (KeyValuePair<GameObject, double> pair in altitudeGrounds)
                if (pair.Key == null)
                    gone.Add(pair.Key);
            for (int i = 0; i < gone.Count; i++)
                altitudeGrounds.Remove(gone[i]);
        }

        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || !Alive(sheet) || sheet.Actor == null)
                continue;
            GameObject actor = sheet.Actor;
            double? altitude = Altitude.HeightOf(sheet.Variables, actor);
            if (altitude == null)
                continue;

            bool tracked = altitudeGrounds.TryGetValue(actor, out double ground);
            double y = actor.transform.position.y;
            AltitudeStep step = Altitude.Step(tracked, ground, y, altitude, out double newY, out double newGround);
            if (step == AltitudeStep.Idle)
                continue;
            if (step == AltitudeStep.Landed)
            {
                altitudeGrounds.Remove(actor);
                actor.transform.position = new Vector3(actor.transform.position.x, (float)newY, actor.transform.position.z);
                continue;
            }
            altitudeGrounds[actor] = newGround;
            if (!tracked || System.Math.Abs(newY - y) > 1e-4)
                actor.transform.position = new Vector3(actor.transform.position.x, (float)newY, actor.transform.position.z);
        }
    }
}
