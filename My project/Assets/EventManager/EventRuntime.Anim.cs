using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Animation and platform ticks (section 63 step 6): `TickAnimations`, `TickAnimPlays`, the
/// `reaches` / `hits` polls and their markers, `TickPlatforms` and `Ease`. Moved unchanged from
/// EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    private void TickAnimations(double delta)
    {
        for (int i = animStates.Count - 1; i >= 0; i--)
        {
            AnimState a = animStates[i];
            if (a.Subject == null || a.Duration <= 0)
            {
                animStates.RemoveAt(i);
                continue;
            }
            a.Elapsed += delta;
            double t = a.Elapsed / a.Duration;
            if (t > 1.0)
                t = 1.0;
            double eased = Ease(t, a.Easing);
            if (a.Rotate)
            {
                float step = (float)(a.Value * (eased - a.PrevEased));
                if (a.Axis == "x")
                    a.Subject.transform.Rotate(step, 0f, 0f);
                else if (a.Axis == "z")
                    a.Subject.transform.Rotate(0f, 0f, step);
                else
                    a.Subject.transform.Rotate(0f, step, 0f);
                a.PrevEased = eased;
            }
            else
            {
                Vector3 pos = a.StartPos;
                float d = (float)(a.Value * eased);
                if (a.Axis == "x")
                    pos.x += d;
                else if (a.Axis == "z")
                    pos.z += d;
                else
                    pos.y += d;
                a.Subject.transform.position = pos;
            }
            if (t >= 1.0)
                animStates.RemoveAt(i);
        }
    }

    /// <summary>Advance every sheet's running `play anim` / `loop anim` clips and drop the ones
    /// that ended a grace period ago, so `when anim "&lt;name&gt;" ends` / `reaches` / `hits` can
    /// be polled against the latest play (Flax's per-actor anim poll).</summary>
    private void TickAnimPlays(List<SheetInstance> snapshot, double delta)
    {
        for (int s = 0; s < snapshot.Count; s++)
        {
            SheetInstance sheet = snapshot[s];
            if (sheet == null || sheet.AnimPlays == null)
                continue;
            for (int i = sheet.AnimPlays.Count - 1; i >= 0; i--)
            {
                AnimPlayState play = sheet.AnimPlays[i];
                play.Elapsed += delta;
                if (play.Length > 0 && !play.EndFired && play.Elapsed >= play.Length)
                    play.EndFired = true;
                // Keep the play around for a grace period past its end so the `ends` / `reaches
                // 100%` poll can fire, then drop it. A play with no known length is dropped after a
                // short while so it cannot accumulate.
                if (play.Length > 0 && play.Elapsed > play.Length + 0.5)
                    sheet.AnimPlays.RemoveAt(i);
                else if (play.Length <= 0 && play.Elapsed > 2.0)
                    sheet.AnimPlays.RemoveAt(i);
            }
        }
    }

    /// <summary>`when anim "&lt;name&gt;" ends` — true once the latest play of that clip has run to
    /// its length, then answered once for that trigger. The length comes from the sheet's
    /// `length &lt;s&gt;` qualifier, since Misty's Animator cannot report it.</summary>
    private bool PollAnimEnd(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null)
            return false;
        if (play.Length <= 0)
        {
            if (warnedActions.Add("anim-length:" + trigger.RequireName))
                Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" ends needs a length — write `play anim \"" + trigger.RequireName + "\" length <s>`");
            return false;
        }
        if (!play.EndFired || play.EndTriggers.Contains(index))
            return false;
        play.EndTriggers.Add(index);
        return true;
    }

    /// <summary>`when anim "&lt;name&gt;" reaches &lt;n&gt;%` — true when the latest play has
    /// crossed that normalised time, then answered once for that trigger.</summary>
    private bool PollAnimReaches(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null)
            return false;
        if (play.Length <= 0)
        {
            if (warnedActions.Add("anim-length:" + trigger.RequireName))
                Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" reaches needs a length — write `play anim \"" + trigger.RequireName + "\" length <s>`");
            return false;
        }
        if (play.ReachedTriggers.Contains(index))
            return false;
        double percent = play.Elapsed / play.Length * 100.0;
        if (percent < trigger.Threshold)
            return false;
        play.ReachedTriggers.Add(index);
        return true;
    }

    /// <summary>
    /// `when anim "&lt;name&gt;" hits "&lt;marker&gt;"` — Misty's Animator exposes no Animation
    /// Events, so the moment comes from the play itself: `play anim "Attack" length 1 hits
    /// "impact" at 60%` writes the marker's time as a percentage of the clip, and this poll fires
    /// when the latest play of that clip passes it. Once per play, like `ends` / `reaches`. A play
    /// that wrote no marker (or no length) warns once instead of guessing.
    /// </summary>
    private bool PollAnimHits(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null)
            return false;
        if (!MarkerReached(play.Marker, trigger.Marker, play.MarkerPercent, play.Length, play.Elapsed))
        {
            if (play.Length <= 0 || play.MarkerPercent < 0)
                WarnAnimMarker(trigger);
            return false;
        }
        if (play.HitTriggers.Contains(index))
            return false;
        play.HitTriggers.Add(index);
        return true;
    }

    private void WarnAnimMarker(TriggerDescriptor trigger)
    {
        if (warnedActions.Add("anim-hits:" + trigger.RequireName + ":" + trigger.Marker))
            Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" hits \"" + trigger.Marker +
                      "\" needs the marker's time — write `play anim \"" + trigger.RequireName +
                      "\" length <s> hits \"" + trigger.Marker + "\" at <n>%`");
    }

    /// <summary>
    /// The `hits` rule, kept public so the harness can test the timing without an Animator: the
    /// play knows its length and the marker's percentage, and the marker must be the one the
    /// trigger names.
    /// </summary>
    public static bool MarkerReached(string playMarker, string wantedMarker, double markerPercent,
        double length, double elapsed)
    {
        if (length <= 0 || markerPercent < 0)
            return false;
        if (!string.Equals(playMarker, wantedMarker, System.StringComparison.OrdinalIgnoreCase))
            return false;
        return elapsed / length * 100.0 >= markerPercent;
    }

    /// <summary>The latest running play of the named clip on this sheet, or null.</summary>
    private static AnimPlayState FindPlay(SheetInstance sheet, string name)
    {
        if (sheet == null || sheet.AnimPlays == null)
            return null;
        for (int i = 0; i < sheet.AnimPlays.Count; i++)
        {
            if (string.Equals(sheet.AnimPlays[i].Name, name, System.StringComparison.OrdinalIgnoreCase))
                return sheet.AnimPlays[i];
        }
        return null;
    }

    /// <summary>
    /// `&lt;actor&gt; anim "&lt;name&gt;" is &lt;value&gt;` (58b) — reads one controller parameter by name.
    /// The line names no kind, so the wanted value picks the first read (`on`/`off` tries
    /// <c>GetBool</c> first, otherwise <c>GetFloat</c>) and the other kinds are tried after it.
    /// Misty's <c>Param</c> throws <c>Missing("Animator")</c> whenever the native call fails, which
    /// an unknown parameter name is expected to do, so every read is caught: a name that answers
    /// no kind warns once and reads as not matching instead of crashing the sheet.
    /// </summary>
    internal static bool AnimParamOf(EventContext context, string subject, string name, bool preferBool,
        out ValueBox value)
    {
        value = null;
        if (context == null)
            return false;
        GameObject target = context.Me;
        string subjectName = subject ?? "me";
        if (subjectName != "me" && subjectName != "my" && subjectName.Length > 0)
            target = ResolveActor(context, subjectName);
        if (target == null)
            return false;
        Animator animator = target.GetComponent<Animator>();
        if (animator == null)
        {
            if (context.Runtime != null && context.Runtime.warnedActions.Add("anim-param-noanimator:" + target.name))
                Debug.Log("EventRuntime: anim \"" + name + "\" needs an Animator on \"" + target.name + "\"");
            return false;
        }

        if (preferBool && TryAnimRead(animator, AnimParamKind.Bool, name, out value))
            return true;
        if (TryAnimRead(animator, AnimParamKind.Float, name, out value))
            return true;
        if (TryAnimRead(animator, AnimParamKind.Bool, name, out value))
            return true;
        if (TryAnimRead(animator, AnimParamKind.Integer, name, out value))
            return true;

        string key = "anim-param:" + target.name + ":" + name;
        if (context.Runtime != null && context.Runtime.warnedActions.Add(key))
            Debug.Log("EventRuntime: no animator parameter \"" + name + "\" on \"" + target.name +
                      "\" — the controller has no such float, integer or bool parameter");
        return false;
    }

    private static bool TryAnimRead(Animator animator, AnimParamKind kind, string name, out ValueBox value)
    {
        value = null;
        try
        {
            switch (kind)
            {
                case AnimParamKind.Float:
                    value = ValueBox.OfNumber(animator.GetFloat(name));
                    return true;
                case AnimParamKind.Integer:
                    value = ValueBox.OfNumber(animator.GetInteger(name));
                    return true;
                case AnimParamKind.Bool:
                    value = ValueBox.OfBoolean(animator.GetBool(name));
                    return true;
                default:
                    return false;
            }
        }
        catch (Exception)
        {
            // The native call answered 0, which `Param` reports as a missing Animator. The next
            // kind is tried, and the caller warns once when none of them answers.
            return false;
        }
    }

    /// <summary>
    /// `set anim float|bool|integer "&lt;name&gt;" to &lt;value&gt;` / `set anim trigger "&lt;name&gt;"`
    /// (58a) — writes one controller parameter on the acting sheet's own actor. Same catch rule as
    /// the read: an unknown name throws inside <c>Param</c>, so it warns once instead of stopping
    /// the event.
    /// </summary>
    internal void WriteAnimParam(EventContext context, ActionSpec spec)
    {
        GameObject target = context.Me;
        if (target == null)
        {
            if (warnedActions.Add("anim-param-nome"))
                Debug.Log("EventRuntime: set anim needs an actor's sheet — the global Game sheet has no body to drive");
            return;
        }
        Animator animator = target.GetComponent<Animator>();
        if (animator == null)
        {
            if (warnedActions.Add("anim-param-nowrite:" + target.name))
                Debug.Log("EventRuntime: set anim needs an Animator on \"" + target.name + "\"");
            return;
        }
        double amount = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.HasNumber ? spec.Number : 0;
        try
        {
            switch (spec.ParamKind)
            {
                case AnimParamKind.Float:
                    animator.SetFloat(spec.Thing, (float)amount);
                    break;
                case AnimParamKind.Integer:
                    animator.SetInteger(spec.Thing, (int)Math.Round(amount));
                    break;
                case AnimParamKind.Bool:
                    animator.SetBool(spec.Thing, spec.HasBool ? spec.BoolValue : amount != 0);
                    break;
                case AnimParamKind.Trigger:
                    animator.SetTrigger(spec.Thing);
                    break;
                default:
                    return;
            }
        }
        catch (Exception)
        {
            if (warnedActions.Add("anim-param-write:" + target.name + ":" + spec.Thing))
                Debug.Log("EventRuntime: no " + AnimParams.NameOf(spec.ParamKind) + " animator parameter \"" +
                          spec.Thing + "\" on \"" + target.name + "\"");
        }
    }

    private void TickPlatforms(double delta)
    {
        for (int i = platforms.Count - 1; i >= 0; i--)
        {
            PlatformState p = platforms[i];
            if (p.Subject == null || p.Duration <= 0)
            {
                platforms.RemoveAt(i);
                continue;
            }
            p.Phase += delta / p.Duration;
            if (p.Phase >= 2.0)
                p.Phase %= 2.0;
            int leg = (int)p.Phase;
            double frac = p.Phase - leg;
            double eased = Ease(frac, p.Easing);
            double offset = (leg % 2 == 0) ? eased : 1.0 - eased;
            Vector3 pos = p.Start;
            float d = (float)(p.Distance * offset);
            if (p.Axis == "x")
                pos.x += d;
            else if (p.Axis == "y")
                pos.y += d;
            else
                pos.z += d;
            p.Subject.transform.position = pos;
        }
    }

    private static double Ease(double t, string mode)
    {
        if (t < 0)
            t = 0;
        if (t > 1)
            t = 1;
        switch (mode)
        {
            case "ease in":
                return t * t;
            case "ease out":
                return 1.0 - (1.0 - t) * (1.0 - t);
            case "ease in out":
                return t < 0.5 ? 2.0 * t * t : 1.0 - 2.0 * (1.0 - t) * (1.0 - t);
            default:
                return t;
        }
    }
}
