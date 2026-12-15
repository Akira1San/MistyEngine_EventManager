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

    /// <summary>Advance every sheet's running `play anim` / `loop anim` plays and drop the ones
    /// that ended a grace period ago, so `when anim "&lt;name&gt;" ends` / `reaches` / `hits` can
    /// be polled against the latest play (Flax's per-actor anim poll). Each tick also refreshes
    /// the play from its engine backend (Animator state info / Animation clip state); the sheet
    /// timer stays as a fallback for plays the engine cannot describe any more.</summary>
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
                bool playing = RefreshAnimPlay(play);
                if (play.Length > 0 && !play.EndFired && play.Elapsed >= play.Length)
                    play.EndFired = true;
                if (playing)
                    continue;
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

    /// <summary>Refreshes one play from its backend and returns true while that state/clip is
    /// still the one playing. An Animator play scans every layer for its state (plays start with
    /// layer -1, searching all layers) and learns the state's length and loop flag; a state that
    /// was seen playing and is now gone has ended (a transition out of a non-looping state is
    /// its end). A legacy Animation play follows `IsPlaying(name)`: seen playing, then gone,
    /// has ended. A stopped or target-less play refreshes to not-playing.</summary>
    private bool RefreshAnimPlay(AnimPlayState play)
    {
        if (play == null || play.Stopped || play.Target == null)
            return false;
        try
        {
            if (play.Backend == AnimBackend.Animator)
            {
                Animator animator = play.Target.GetComponent<Animator>();
                if (animator == null)
                    return false;
                int layers = 1;
                try { layers = Math.Max(1, animator.layerCount); }
                catch (Exception) { }
                for (int layer = 0; layer < layers; layer++)
                {
                    AnimatorStateInfo info;
                    try { info = animator.GetCurrentAnimatorStateInfo(layer); }
                    catch (Exception) { continue; }
                    if (!info.IsName(play.Name))
                        continue;
                    play.Layer = layer;
                    play.WasPlaying = true;
                    play.LastLooping = info.loop;
                    play.LastNormalized = info.normalizedTime;
                    int loopIndex = AnimParams.LoopIndex(info.normalizedTime);
                    if (loopIndex > play.LastLoop)
                        play.LastLoop = loopIndex;
                    if (play.Length <= 0 && info.length > 0)
                        play.Length = info.length;
                    if (!info.loop && info.normalizedTime >= 1f)
                        play.EndFired = true;
                    return true;
                }
                if (play.WasPlaying && !play.LastLooping)
                    play.EndFired = true;
                return false;
            }
            if (play.Backend == AnimBackend.Animation)
            {
                Animation animation = play.Target.GetComponent<Animation>();
                if (animation == null)
                    return false;
                bool playing = false;
                try { playing = animation.IsPlaying(play.Name); }
                catch (Exception) { }
                if (playing)
                {
                    play.WasPlaying = true;
                    if (play.Length > 0)
                    {
                        try { play.LastNormalized = (double)(animation.time / play.Length); }
                        catch (Exception) { }
                    }
                    return true;
                }
                if (play.WasPlaying)
                    play.EndFired = true;
                return false;
            }
        }
        catch (Exception)
        {
            // A dead or half-built actor answers nothing this tick; the timer fallback and the
            // grace-period drop in TickAnimPlays still bound the play's lifetime.
        }
        return false;
    }

    /// <summary>The play's current progress as a fraction (0..1) for `reaches` / `hits`: the
    /// engine's normalized progress when the backend can report it, otherwise the sheet timer
    /// (`Elapsed / Length`). -1 means neither source knows yet. The two are combined with
    /// whichever is further along, so a state that transitions away on the frame it reaches
    /// 100% still answers a `reaches 100%` poll from the timer.</summary>
    private double AnimPercent01(AnimPlayState play)
    {
        double best = -1;
        if (play == null)
            return best;
        if (play.Backend == AnimBackend.Animator && play.LastNormalized >= 0)
            best = AnimParams.FractionalTime(play.LastNormalized, play.LastLooping);
        else if (play.Backend == AnimBackend.Animation && play.LastNormalized >= 0)
            best = play.LastNormalized;
        if (play.Length > 0)
        {
            double timed = play.Elapsed / play.Length;
            if (timed > best)
                best = timed;
        }
        if (best < 0)
            return -1;
        return best > 1.0 ? 1.0 : best;
    }

    /// <summary>`when anim "&lt;name&gt;" ends` — true once the latest play has ended, then
    /// answered once for that trigger. The end comes from the engine (Animator normalized time
    /// reaching 1 / the state leaving, or a legacy clip stopping) with the sheet timer as the
    /// fallback; an Animator state reports its own length, so only a legacy clip play with no
    /// engine end and no `length &lt;s&gt;` warns and never ends.</summary>
    private bool PollAnimEnd(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null || play.Stopped)
            return false;
        RefreshAnimPlay(play);
        if (play.Length > 0 && !play.EndFired && play.Elapsed >= play.Length)
            play.EndFired = true;
        if (!play.EndFired)
        {
            if (play.Length <= 0 && play.Backend == AnimBackend.Animation &&
                warnedActions.Add("anim-length:" + trigger.RequireName))
                Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" ends needs a length on a legacy Animation clip — write `play anim \"" + trigger.RequireName + "\" length <s>`");
            return false;
        }
        if (play.EndTriggers.Contains(index))
            return false;
        play.EndTriggers.Add(index);
        return true;
    }

    /// <summary>`when anim "&lt;name&gt;" reaches &lt;n&gt;%` — true when the latest play has
    /// crossed that normalised time (engine progress, timer fallback), then answered once for
    /// that trigger.</summary>
    private bool PollAnimReaches(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null || play.Stopped)
            return false;
        if (play.ReachedTriggers.Contains(index))
            return false;
        RefreshAnimPlay(play);
        double fraction = AnimPercent01(play);
        if (fraction < 0)
        {
            if (play.Backend == AnimBackend.Animation &&
                warnedActions.Add("anim-length:" + trigger.RequireName))
                Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" reaches needs a length on a legacy Animation clip — write `play anim \"" + trigger.RequireName + "\" length <s>`");
            return false;
        }
        if (fraction * 100.0 < trigger.Threshold)
            return false;
        play.ReachedTriggers.Add(index);
        return true;
    }

    /// <summary>
    /// `when anim "&lt;name&gt;" hits "&lt;marker&gt;"` — the Animator API exposes no clip-event
    /// list, so the moment comes from the play itself: `play anim "Attack" length 1 hits
    /// "impact" at 60%` writes the marker's time as a percentage of the state/clip, and this
    /// poll fires when the latest play's progress passes it (engine normalized progress, timer
    /// fallback). Once per play, like `ends` / `reaches`. A play that wrote no marker warns
    /// once instead of guessing.
    /// </summary>
    private bool PollAnimHits(SheetInstance sheet, int index, TriggerDescriptor trigger)
    {
        AnimPlayState play = FindPlay(sheet, trigger.RequireName);
        if (play == null || play.Stopped)
            return false;
        if (play.HitTriggers.Contains(index))
            return false;
        RefreshAnimPlay(play);
        double fraction = AnimPercent01(play);
        bool reached = fraction >= 0 && play.MarkerPercent >= 0 && fraction * 100.0 >= play.MarkerPercent &&
                       string.Equals(play.Marker, trigger.Marker, StringComparison.OrdinalIgnoreCase);
        if (!reached)
        {
            if (play.MarkerPercent < 0 || fraction < 0)
                WarnAnimMarker(trigger);
            return false;
        }
        play.HitTriggers.Add(index);
        return true;
    }

    private void WarnAnimMarker(TriggerDescriptor trigger)
    {
        if (warnedActions.Add("anim-hits:" + trigger.RequireName + ":" + trigger.Marker))
            Debug.Log("EventRuntime: when anim \"" + trigger.RequireName + "\" hits \"" + trigger.Marker +
                      "\" needs the marker's time — write `play anim \"" + trigger.RequireName +
                      "\" hits \"" + trigger.Marker + "\" at <n>%` (a legacy Animation clip also needs `length <s>`)");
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
            if (!sheet.AnimPlays[i].Stopped &&
                string.Equals(sheet.AnimPlays[i].Name, name, System.StringComparison.OrdinalIgnoreCase))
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

        // The current API can enumerate the controller's parameters, so a declared name reads
        // as its real kind only. An undeclared name (or a controller that cannot be enumerated
        // here) keeps the try-each-kind sequence below and the once-only warning.
        if (TryAnimParameterKind(animator, name, out AnimParamKind declared))
        {
            if (declared == AnimParamKind.Trigger)
            {
                string triggerKey = "anim-param-trigger:" + target.name + ":" + name;
                if (context.Runtime != null && context.Runtime.warnedActions.Add(triggerKey))
                    Debug.Log("EventRuntime: animator trigger \"" + name + "\" on \"" + target.name + "\" cannot be read back");
                return false;
            }
            if (TryAnimRead(animator, declared, name, out value))
                return true;
        }
        else
        {
            if (preferBool && TryAnimRead(animator, AnimParamKind.Bool, name, out value))
                return true;
            if (TryAnimRead(animator, AnimParamKind.Float, name, out value))
                return true;
            if (TryAnimRead(animator, AnimParamKind.Bool, name, out value))
                return true;
            if (TryAnimRead(animator, AnimParamKind.Integer, name, out value))
                return true;
        }

        string key = "anim-param:" + target.name + ":" + name;
        if (context.Runtime != null && context.Runtime.warnedActions.Add(key))
            Debug.Log("EventRuntime: no animator parameter \"" + name + "\" on \"" + target.name +
                      "\" — the controller has no such float, integer or bool parameter");
        return false;
    }

    /// <summary>The declared kind of one controller parameter, from `Animator.parameters`, or
    /// false when no parameter answers to the name (or enumeration itself fails on a dead
    /// Animator). Callers keep their try-each-kind / catch-all behavior for the false case.</summary>
    private static bool TryAnimParameterKind(Animator animator, string name, out AnimParamKind kind)
    {
        kind = AnimParamKind.Unknown;
        if (animator == null || string.IsNullOrEmpty(name))
            return false;
        try
        {
            AnimatorControllerParameter[] parameters = animator.parameters;
            if (parameters == null)
                return false;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (string.Equals(parameters[i].name, name, StringComparison.OrdinalIgnoreCase))
                {
                    kind = AnimParams.KindOfTypeCode((int)parameters[i].type);
                    return kind != AnimParamKind.Unknown;
                }
            }
        }
        catch (Exception)
        {
            // Enumeration answered nothing usable; the caller falls back to its older path.
        }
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
        // When the controller declares this name with another kind, say so once instead of
        // writing through the wrong setter (which would warn about a missing parameter).
        if (TryAnimParameterKind(animator, spec.Thing, out AnimParamKind declared) &&
            declared != spec.ParamKind)
        {
            string kindKey = "anim-param-kind:" + target.name + ":" + spec.Thing + ":" + spec.ParamKind;
            if (warnedActions.Add(kindKey))
                Debug.Log("EventRuntime: animator parameter \"" + spec.Thing + "\" on \"" + target.name +
                          "\" is a " + AnimParams.NameOf(declared) + " parameter, not " +
                          AnimParams.NameOf(spec.ParamKind) + " — write `set anim " +
                          AnimParams.NameOf(declared) + " \"" + spec.Thing + "\" ...`");
            return;
        }
        double amount = AnimAmount(context, spec);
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

    /// <summary>The amount a `set anim ...` line writes: its evaluated value node, else its
    /// literal number, else 0 (the `ReadAmount` forms `set anim float` already took).</summary>
    private static double AnimAmount(EventContext context, ActionSpec spec)
    {
        return spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.HasNumber ? spec.Number : 0;
    }

    /// <summary>True when any layer of the Animator has a state answering to the name. String
    /// `Play` on a missing state is silent while the Animator lives, so the play checks this
    /// first and can warn once; a check that itself fails answers true and keeps the old path.</summary>
    private static bool AnimatorHasState(Animator animator, string name)
    {
        if (animator == null || string.IsNullOrEmpty(name))
            return false;
        try
        {
            int layers = Math.Max(1, animator.layerCount);
            int hash = Animator.StringToHash(name);
            for (int layer = 0; layer < layers; layer++)
            {
                if (animator.HasState(layer, hash))
                    return true;
            }
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>Records one started play on the acting sheet (replacing the same name on the
    /// same target and backend) and raises its `starts` edge.</summary>
    private void RecordAnimPlay(EventContext context, ActionSpec spec, GameObject target, AnimBackend backend)
    {
        SheetInstance sheet = context.Sheet;
        if (sheet == null || sheet.AnimPlays == null)
            return;
        for (int p = sheet.AnimPlays.Count - 1; p >= 0; p--)
        {
            AnimPlayState old = sheet.AnimPlays[p];
            if (old.Backend == backend && old.Target != null && target != null &&
                string.Equals(old.Target.name, target.name, StringComparison.Ordinal) &&
                string.Equals(old.Name, spec.Thing, StringComparison.OrdinalIgnoreCase))
                sheet.AnimPlays.RemoveAt(p);
        }
        sheet.AnimPlays.Add(new AnimPlayState
        {
            Name = spec.Thing,
            Backend = backend,
            Target = target,
            Length = spec.HasLength ? spec.Length : 0,
            // An Animator state reports its length on the first refresh; a legacy clip has no
            // length API, so the sheet's `length <s>` above is its only source.
            Marker = spec.Marker ?? "",
            MarkerPercent = spec.HasMarker ? spec.MarkerPercent : -1,
        });
        sheet.PushQueue.Enqueue(new PushSignal
        {
            Kind = TriggerKind.AnimStarts,
            Name = spec.Thing,
            Other = target,
        });
    }

    /// <summary>`play anim "<name>"` / `loop anim "<name>"` — starts the named Animator state
    /// on the target when it has an Animator, else the named legacy Animation clip (simple
    /// actors with no state machine). The name is a state on the first backend and a clip file
    /// name (without `.anim`) on the second; `Animator` wins when an actor somehow has both.</summary>
    internal void ExecutePlayAnimation(EventContext context, ActionSpec spec)
    {
        GameObject target = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
        if (target == null)
        {
            if (warnedActions.Add("animtarget:" + spec.To))
                Debug.Log("EventRuntime: play anim target not found: \"" + spec.To + "\"");
            return;
        }
        Animator animator = target.GetComponent<Animator>();
        Animation animation = target.GetComponent<Animation>();
        AnimBackend backend = AnimParams.Choose(animator != null, animation != null);
        if (backend == AnimBackend.Animator)
        {
            if (!AnimatorHasState(animator, spec.Thing))
            {
                if (warnedActions.Add("anim-state:" + target.name + ":" + spec.Thing))
                    Debug.Log("EventRuntime: no Animator state \"" + spec.Thing + "\" on \"" + target.name +
                              "\" — add that state to its controller");
                return;
            }
            try { animator.enabled = true; }
            catch (Exception) { }
            animator.Play(spec.Thing, -1, 0f);
            Debug.Log("EventRuntime: play anim \"" + spec.Thing + "\" on " + target.name);
            RecordAnimPlay(context, spec, target, backend);
        }
        else if (backend == AnimBackend.Animation)
        {
            bool started = false;
            try { started = animation.Play(spec.Thing); }
            catch (Exception) { }
            if (!started)
            {
                if (warnedActions.Add("anim-clip:" + target.name + ":" + spec.Thing))
                    Debug.Log("EventRuntime: no Animation clip \"" + spec.Thing + "\" on \"" + target.name +
                              "\" — add a clip with that file name (without .anim) to its Animation component");
                return;
            }
            Debug.Log("EventRuntime: play anim \"" + spec.Thing + "\" on " + target.name);
            RecordAnimPlay(context, spec, target, backend);
        }
        else if (warnedActions.Add("anim:" + spec.Thing))
            Debug.Log("EventRuntime: no Animator or Animation on \"" + target.name + "\" for play anim \"" +
                      spec.Thing + "\" — add an Animator with that state or an Animation with that clip");
    }

    /// <summary>`stop anim` — halts playback on the target's chosen backend (Animator first,
    /// like `play anim`): a legacy clip stops outright, an Animator is disabled with its pose
    /// kept until the next play re-enables it. This sheet's plays on that target/backend are
    /// dropped, so no `ends` / `reaches` poll answers after the halt.</summary>
    internal void ExecuteStopAnimation(EventContext context, ActionSpec spec)
    {
        GameObject target = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
        if (target == null)
        {
            if (warnedActions.Add("anim-stop-notarget"))
                Debug.Log("EventRuntime: stop anim target not found: \"" + spec.To + "\"");
            return;
        }
        Animator animator = target.GetComponent<Animator>();
        Animation animation = target.GetComponent<Animation>();
        AnimBackend backend = AnimParams.Choose(animator != null, animation != null);
        if (backend == AnimBackend.Unknown)
        {
            if (warnedActions.Add("anim-stop:" + target.name))
                Debug.Log("EventRuntime: stop anim needs an Animator or Animation on \"" + target.name + "\"");
            return;
        }
        try
        {
            if (backend == AnimBackend.Animator)
                animator.enabled = false;
            else
                animation.Stop();
        }
        catch (Exception)
        {
            if (warnedActions.Add("anim-stop-write:" + target.name))
                Debug.Log("EventRuntime: could not stop animation on \"" + target.name + "\"");
            return;
        }
        SheetInstance sheet = context.Sheet;
        if (sheet != null && sheet.AnimPlays != null)
        {
            for (int i = sheet.AnimPlays.Count - 1; i >= 0; i--)
            {
                AnimPlayState play = sheet.AnimPlays[i];
                if (play.Backend == backend && play.Target != null &&
                    string.Equals(play.Target.name, target.name, StringComparison.Ordinal))
                    sheet.AnimPlays.RemoveAt(i);
            }
        }
    }

    /// <summary>`set anim speed to <n>` — playback speed of this sheet actor's chosen backend
    /// (`Animator.speed`, else legacy `Animation.speed`; 1 is normal, 0 pauses).</summary>
    internal void ExecuteSetAnimSpeed(EventContext context, ActionSpec spec)
    {
        GameObject target = context.Me;
        if (target == null)
        {
            if (warnedActions.Add("anim-speed-nome"))
                Debug.Log("EventRuntime: set anim speed needs an actor's sheet — the global Game sheet has no body to drive");
            return;
        }
        Animator animator = target.GetComponent<Animator>();
        Animation animation = target.GetComponent<Animation>();
        AnimBackend backend = AnimParams.Choose(animator != null, animation != null);
        double amount = AnimAmount(context, spec);
        try
        {
            if (backend == AnimBackend.Animator)
                animator.speed = (float)amount;
            else if (backend == AnimBackend.Animation)
                animation.speed = (float)amount;
            else
            {
                if (warnedActions.Add("anim-speed:" + target.name))
                    Debug.Log("EventRuntime: set anim speed needs an Animator or Animation on \"" + target.name + "\"");
                return;
            }
        }
        catch (Exception)
        {
            if (warnedActions.Add("anim-speed-write:" + target.name))
                Debug.Log("EventRuntime: could not set animation speed on \"" + target.name + "\"");
        }
    }

    /// <summary>`set root motion on|off` — whether this sheet actor's Animator root motion
    /// moves it. The legacy Animation component has no root motion.</summary>
    internal void ExecuteSetRootMotion(EventContext context, ActionSpec spec)
    {
        GameObject target = context.Me;
        if (target == null)
        {
            if (warnedActions.Add("anim-root-nome"))
                Debug.Log("EventRuntime: set root motion needs an actor's sheet — the global Game sheet has no body to drive");
            return;
        }
        Animator animator = target.GetComponent<Animator>();
        if (animator == null)
        {
            if (warnedActions.Add("anim-root:" + target.name))
                Debug.Log("EventRuntime: set root motion needs an Animator on \"" + target.name + "\"");
            return;
        }
        try { animator.applyRootMotion = spec.BoolValue; }
        catch (Exception)
        {
            if (warnedActions.Add("anim-root-write:" + target.name))
                Debug.Log("EventRuntime: could not set root motion on \"" + target.name + "\"");
        }
    }

    /// <summary>Applies one frame of root motion for an actor, called from its sheet's
    /// `OnAnimatorMove` (the engine's root-motion callback, delivered per object). Actors with
    /// a Character Controller get their root movement through it, so the builtin step is only
    /// applied manually when there is none.</summary>
    internal void ApplyRootMotion(GameObject actor)
    {
        if (actor == null)
            return;
        try
        {
            Animator animator = actor.GetComponent<Animator>();
            if (animator != null && animator.applyRootMotion &&
                actor.GetComponent<CharacterController>() == null)
                animator.ApplyBuiltinRootMotion();
        }
        catch (Exception)
        {
            // A dead Animator answers nothing; the next frame retries.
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
