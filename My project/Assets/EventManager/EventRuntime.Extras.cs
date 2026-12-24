using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The round-two half of 62a: loot tables, general tweens, the step sound and the in-game
/// self-test. Each piece is a small port of its Flax runtime file, and each keeps the same data
/// contract (globals, no new scene requirements) so a project opts in from a sheet.
/// </summary>
public partial class EventRuntime
{
    // ---- Loot (38f) -------------------------------------------------------------------------

    /// <summary>
    /// `spawn item from "<table>" at <spot>` and `roll "<rarity>" from "<table>"` (38f): a weighted
    /// row picks the base and rarity, the dropper's own `my Level` sets the item level, and
    /// <see cref="ItemGenerator.Roll"/> builds the same item a hand-written
    /// `spawn Ring … rarity "Rare"` would. `roll` drops it at the acting actor.
    /// </summary>
    internal void ExecuteLoot(EventContext context, ActionSpec spec, bool atActor)
    {
        double level = Loot.LevelFor(Variables, context.Me);
        LootOutcome outcome = Loot.TryRoll(Variables, spec.Thing, spec.Rarity, level,
            out LootEntry entry, out ItemRoll roll);
        if (outcome != LootOutcome.Rolled)
        {
            WarnOnce("loot:" + spec.Thing + ":" + spec.Rarity,
                Loot.Message(outcome, Variables, spec.Thing, spec.Rarity, entry != null ? entry.Base : ""));
            return;
        }
        GameObject spot = atActor
            ? context.Me
            : ResolveActor(context, string.IsNullOrEmpty(spec.To) ? "me" : spec.To);
        if (spot == null)
            return;
        GameObject template = GameObject.Find(roll.Base);
        if (template == null)
        {
            WarnOnce("loot-template:" + roll.Base,
                "`spawn item from \"" + spec.Thing + "\"` rolled " + roll.Base +
                ", but the scene has no template actor with that name — the drop was not placed.");
            return;
        }
        GameObject clone = Misty.Object.Instantiate(template,
            spot.transform.position + spot.transform.forward * 0.6f, spot.transform.rotation);
        if (clone == null)
            return;
        MarkSpawnedRoot(clone, roll.Base, SaveSpawned.KindClone);
        affixes.Stamp(clone, roll);
        foreach (ItemStat stat in roll.Stats)
            SetCloneVariable(context, clone, stat.Stat, ValueBox.OfNumber(stat.Value));
        SetCloneVariable(context, clone, "ItemName", ValueBox.OfText(roll.DisplayName));
    }

    // ---- Tweens (33) ------------------------------------------------------------------------

    /// <summary>One in-flight tween and the actor it writes.</summary>
    private sealed class LiveTween
    {
        public GameObject Go;
        public TweenTrack Track;
    }

    private readonly List<LiveTween> liveTweens = new List<LiveTween>();

    /// <summary>
    /// `tween <thing> position|alpha|scale|color to <target> in <s> [easing …]` (33). A new tween
    /// of the same property on the same actor replaces the old one, so two events can retarget a
    /// move without fighting over one channel.
    /// </summary>
    internal void StartTween(EventContext context, ActionSpec spec)
    {
        GameObject go = ResolveActor(context, spec.Thing);
        if (go == null)
        {
            WarnOnce("tween:" + spec.Thing, "I couldn't find \"" + spec.Thing + "\" to tween.");
            return;
        }
        double duration = spec.TweenDuration != null
            ? context.Evaluate(spec.TweenDuration).AsNumber()
            : spec.Duration;

        var track = new TweenTrack
        {
            Subject = go,
            Name = go.name,
            Kind = spec.TweenProperty,
            Duration = duration,
            Easing = TweenEasingOf(spec.Easing),
        };

        switch (spec.TweenProperty)
        {
            case TweenKind.Position:
            {
                Vector3 from = go.transform.position;
                Vector3 to = from;
                if (spec.TweenTarget == "there")
                    to = World.GroundPoint();
                else
                {
                    GameObject target = ResolveActor(context, spec.TweenTarget);
                    if (target == null)
                    {
                        WarnOnce("tween-target:" + spec.TweenTarget,
                            "I couldn't find \"" + spec.TweenTarget + "\" as a tween destination.");
                        return;
                    }
                    to = target.transform.position;
                }
                track.FromX = from.x; track.FromY = from.y; track.FromZ = from.z;
                track.ToX = to.x; track.ToY = to.y; track.ToZ = to.z;
                break;
            }
            case TweenKind.Scale:
            {
                Vector3 from = go.transform.localScale;
                double to = spec.TweenValue != null
                    ? context.Evaluate(spec.TweenValue).AsNumber()
                    : 1;
                track.FromX = from.x; track.FromY = from.y; track.FromZ = from.z;
                track.ToX = to; track.ToY = to; track.ToZ = to;
                break;
            }
            case TweenKind.Alpha:
            {
                double to = spec.TweenValue != null
                    ? context.Evaluate(spec.TweenValue).AsNumber()
                    : 0;
                track.FromValue = RendererAlpha(go);
                track.ToValue = Math.Max(0, Math.Min(1, to));
                break;
            }
            case TweenKind.Color:
            {
                Color from = RendererColor(go);
                Color to = ParseTweenColor(spec.TweenColor, from);
                track.FromR = from.r; track.FromG = from.g; track.FromB = from.b; track.FromA = from.a;
                track.ToR = to.r; track.ToG = to.g; track.ToB = to.b; track.ToA = to.a;
                break;
            }
        }

        for (int i = liveTweens.Count - 1; i >= 0; i--)
            if (ReferenceEquals(liveTweens[i].Go, go) && liveTweens[i].Track.Kind == track.Kind)
                liveTweens.RemoveAt(i);

        var live = new LiveTween { Go = go, Track = track };
        if (track.Duration <= 0)
        {
            track.Advance(0);
            ApplyTween(live);
            RaisePush(go, new PushSignal { Kind = TriggerKind.TweenEnds, Name = track.Name, Other = go });
            return;
        }
        liveTweens.Add(live);
    }

    /// <summary>Ages every tween, writes the interpolated value and raises
    /// `when tween <thing> ends` on the tick it finishes.</summary>
    private void TickTweens(double delta)
    {
        if (liveTweens.Count == 0 || delta <= 0)
            return;
        for (int i = liveTweens.Count - 1; i >= 0; i--)
        {
            LiveTween live = liveTweens[i];
            bool done = live.Track.Advance(delta);
            ApplyTween(live);
            if (!done)
                continue;
            liveTweens.RemoveAt(i);
            PageTweenEnd(live);
        }
    }

    private void PageTweenEnd(LiveTween live)
    {
        RaisePush(live.Go, new PushSignal
        {
            Kind = TriggerKind.TweenEnds,
            Name = live.Track.Name,
            Other = live.Go,
        });
    }

    private void ApplyTween(LiveTween live)
    {
        TweenTrack track = live.Track;
        if (live.Go == null)
            return;
        switch (track.Kind)
        {
            case TweenKind.Position:
                live.Go.transform.position = new Vector3((float)track.X, (float)track.Y, (float)track.Z);
                break;
            case TweenKind.Scale:
                live.Go.transform.localScale = new Vector3((float)track.X, (float)track.Y, (float)track.Z);
                break;
            case TweenKind.Alpha:
            {
                Renderer renderer = RendererOf(live.Go);
                if (renderer == null)
                {
                    WarnOnce("tween-alpha-renderer", "`tween … alpha` needs a renderer with a material on the actor — this one has none, so the alpha did nothing.");
                    return;
                }
                Material material = renderer.material;
                Color color = material.color;
                color.a = (float)track.Value;
                material.color = color;
                break;
            }
            case TweenKind.Color:
            {
                Renderer renderer = RendererOf(live.Go);
                if (renderer == null)
                {
                    WarnOnce("tween-color-renderer", "`tween … color` needs a renderer with a material on the actor — this one has none, so the colour did nothing.");
                    return;
                }
                renderer.material.color = new Color((float)track.R, (float)track.G, (float)track.B, (float)track.A);
                break;
            }
        }
    }

    /// <summary>The easing word a `tween` wrote (`linear`, `ease in`, `ease out`, `ease in out`).</summary>
    private static TweenEasing TweenEasingOf(string text)
    {
        switch ((text ?? "").Trim().ToLowerInvariant())
        {
            case "ease in": return TweenEasing.EaseIn;
            case "ease out": return TweenEasing.EaseOut;
            case "ease in out": return TweenEasing.EaseInOut;
            default: return TweenEasing.Linear;
        }
    }

    private static Renderer RendererOf(GameObject go)
    {
        if (go == null)
            return null;
        Renderer renderer = go.GetComponent<Renderer>();
        return renderer != null ? renderer : go.GetComponentInChildren<Renderer>();
    }

    private static double RendererAlpha(GameObject go)
    {
        Renderer renderer = RendererOf(go);
        return renderer != null ? renderer.material.color.a : 1;
    }

    private static Color RendererColor(GameObject go)
    {
        Renderer renderer = RendererOf(go);
        return renderer != null ? renderer.material.color : new Color(1f, 1f, 1f, 1f);
    }

    /// <summary>`"1 0 0"` / `"1 0 0 0.5"` — the quoted colour a `tween color` names.</summary>
    private static Color ParseTweenColor(string text, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;
        string[] parts = text.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
        var values = new float[4];
        int count = Math.Min(parts.Length, 4);
        for (int i = 0; i < count; i++)
        {
            if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out values[i]))
                return fallback;
        }
        return new Color(values[0], values[1], values[2], count > 3 ? values[3] : 1f);
    }

    // ---- Asset names, the game file and the key store (62f) ----------------------------------

    /// <summary>
    /// The actor a written asset name points at, found the loose way Flax's
    /// <see cref="AssetNames"/> allowed: the word itself, then its asset key, then every
    /// space-boundary suffix of that key. So `play sound "sounds/hurt.wav"` plays the bank actor
    /// called <c>hurt</c>, and `"bge dragon 2.07 animation walk"` finds the one called <c>walk</c>.
    /// The exact name is tried first, so a scene that names a bank the long way still wins.
    /// </summary>
    private static GameObject FindNamedActor(string written)
    {
        if (string.IsNullOrEmpty(written))
            return null;
        GameObject found = GameObject.Find(written.Trim());
        if (found != null)
            return found;
        foreach (string candidate in AssetNames.Suffixes(AssetNames.Key(written)))
        {
            found = GameObject.Find(candidate);
            if (found != null)
                return found;
        }
        return null;
    }

    /// <summary>
    /// <c>set game file to "&lt;name&gt;"</c> (62f, Flax <c>Runtime/GameFile.cs</c>): writes the
    /// name as the <c>GameFile</c> global with its optional <c>.events</c> suffix stripped, so
    /// `rpg_game` and `rpg_game.events` are the same sheet. Every live sheet takes the value,
    /// because this port keeps globals per sheet; a blank name falls back to `Game`.
    /// </summary>
    private void ExecuteSetGameFile(EventContext context, SetGameFileNode node)
    {
        string written = context.Evaluate(node.Value).AsText();
        string name = GameFile.Normalize(written);
        if (string.IsNullOrWhiteSpace(written) && warnedActions.Add("gamefile-blank"))
            Debug.Log("EventRuntime: `set game file` was given no name, so the scene-wide sheet is the default `" +
                      GameFile.Default + "`.");
        for (int i = 0; i < Sheets.Count; i++)
        {
            SheetInstance sheet = Sheets[i];
            if (sheet != null && Alive(sheet) && sheet.Variables != null)
                sheet.Variables.SetGlobal(GameFile.Variable, ValueBox.OfText(name));
        }
    }

    /// <summary>
    /// The factory keys, then the player's own saved keys (62f <c>KeyboardDefaults</c> and
    /// <c>KeyboardFile</c>). Flax's startup order, kept: the shipped sheet writes the
    /// <c>PlayerN &lt;Action&gt;Key</c> globals, the globals fill the per-player map, and the
    /// player's store overrides both, so a rebind survives a relaunch.
    /// </summary>
    private void ApplyStartupBindings(List<SheetInstance> live)
    {
        if (keyboardDefaults != null && live.Count > 0)
        {
            int applied = 0;
            for (int i = 0; i < live.Count; i++)
                if (live[i].Variables != null)
                    applied += KeyboardDefaults.Apply(keyboardDefaults, live[i].Variables);
            if (applied == 0 && warnedActions.Add("keyboard-defaults-empty"))
                Debug.Log("EventRuntime: `" + KeyboardDefaults.FileName +
                          ".events` has no `when game starts` player bindings, so player keys start unbound until `rebind` or `save bindings`.");
        }
        EventVariables store = null;
        for (int i = 0; i < live.Count && store == null; i++)
            store = live[i].Variables;
        if (store == null)
            return;
        playerInput.LoadFrom(store);
        var warnings = KeyboardFile.Load(playerInput, store);
        for (int i = 0; i < warnings.Count; i++)
            if (warnedActions.Add("keyboard:" + warnings[i]))
                Debug.Log("EventRuntime: " + warnings[i]);
    }

    // ---- Step sound (62a) -------------------------------------------------------------------

    /// <summary>
    /// `play step sound "<material>"`. This engine has no per-sheet step-sound map, so the material
    /// names its clips through a variable: `my GrassStep` (per actor) or the global `GrassStep`,
    /// with `GrassStepSound`, `StepSoundGrass` and plain `Step` as fallbacks. The value is one clip
    /// name/path, a sound-bank actor name, or a comma/semicolon list of clips. A list picks one at
    /// random (never the previous one twice, 62 audio clips) and plays it with `PlayClipAtPoint`
    /// at the actor, with slight pitch and volume changes; a name with no clip file falls back to
    /// the sound-bank actor rule.
    /// </summary>
    internal void ExecutePlayStepSound(EventContext context, PlayStepSoundNode step)
    {
        string material = step.Material ?? "";
        List<string> choices = AudioClips.Split(StepSoundName(context, material));
        if (choices.Count == 0)
        {
            WarnOnce("step:" + material,
                "`play step sound \"" + material + "\"` found no clip or bank — set my " + material +
                "Step to a clip name or list of clips (or the same global), like `set my GrassStep to \"footstep_grass_01, footstep_grass_02\"`.");
            return;
        }
        string key = (context.Me != null ? context.Me.name : "") + "|" + material;
        int last = lastStepIndex.TryGetValue(key, out int seen) ? seen : -1;
        int pick = AudioClips.Pick(choices.Count, last, Rng.NextDouble());
        lastStepIndex[key] = pick;
        string sound = choices[pick];
        Vector3 at = context.Me != null ? context.Me.transform.position : World.GroundPoint();
        AudioClip clip = LoadClip(sound);
        if (clip != null)
        {
            double volume = AudioClips.VaryVolume(Audio.EffectiveSoundVolume, Rng.NextDouble());
            double pitch = AudioClips.Pitch(Rng.NextDouble());
            if (AudioSource.PlayClipAtPoint(clip.path, at, (float)volume, (float)pitch))
            {
                RecordSound(AssetNames.Key(sound), at, context.Me, context.Me != null ? context.Me.name : null);
                return;
            }
        }
        EmitShotSound(sound, at, context.Me, context.Me != null ? context.Me.name : null);
    }

    private static string StepSoundName(EventContext context, string material)
    {
        if (context.Sheet == null || string.IsNullOrEmpty(material))
            return "";
        string[] candidates =
        {
            material + "Step",
            material + "StepSound",
            "StepSound" + material,
            "Step",
        };
        foreach (string name in candidates)
        {
            if (context.Variables.HasLocal(context.Me, name))
            {
                string local = context.Variables.GetLocal(context.Me, name).AsText();
                if (local.Length > 0)
                    return local;
            }
            if (context.Variables.HasGlobal(name))
            {
                string global = context.Variables.GetGlobal(name).AsText();
                if (global.Length > 0)
                    return global;
            }
        }
        return "";
    }

    // ---- Self-test (47) ---------------------------------------------------------------------

    /// <summary>
    /// Discovers this sheet's self-test cases: every block that carries an `expect`. The label comes
    /// from `test "<label>"` or defaults to `case <n>`; the trigger text is kept as the gate a SKIP
    /// report quotes.
    /// </summary>
    internal void RegisterSelfTestCases(SheetInstance sheet)
    {
        if (sheet.Program == null)
            return;
        sheet.CasesByEvent.Clear();
        int order = 0;
        for (int i = 0; i < sheet.Program.Events.Count; i++)
        {
            CaseRecord record = null;
            List<BodyLineNode> body = sheet.Program.Events[i].Body;
            for (int b = 0; b < body.Count; b++)
            {
                if (body[b].Statement is ExpectNode)
                {
                    record = new CaseRecord { Line = sheet.Program.Events[i].Line };
                    break;
                }
            }
            if (record == null)
                continue;
            order++;
            record.Label = "case " + order;
            for (int b = 0; b < body.Count; b++)
            {
                if (body[b].Statement is TestNode test && test.Label.Length > 0)
                {
                    record.Label = test.Label;
                    break;
                }
            }
            var gate = new List<string>();
            foreach (Token token in sheet.Program.Events[i].Trigger)
                gate.Add(token.Text);
            record.GateText = string.Join(" ", gate);
            sheet.CasesByEvent[i] = record;
            SelfTest.Register(record);
        }
    }

    /// <summary>
    /// Fails a case stuck past the deadline, settles the ones that never ran as SKIP, writes
    /// `TestPassed` / `TestFailed`, and raises `when self test ends` once. Nothing happens on a
    /// scene with no cases.
    /// </summary>
    private void TickSelfTest()
    {
        if (SelfTest.Cases.Count == 0 || SelfTest.SelfTestEndsRaises > 0)
            return;
        for (int i = 0; i < SelfTest.Cases.Count; i++)
        {
            CaseRecord record = SelfTest.Cases[i];
            if (record.State == CaseState.Running && Time - record.StartedAt >= SelfTest.TimeoutSeconds)
                SelfTest.Fail(record, "timed out after " + SelfTest.TimeoutSeconds + "s; stuck on \"" +
                    record.LastStatement + "\"");
            if (record.State == CaseState.Running)
                return;
        }
        for (int i = 0; i < SelfTest.Cases.Count; i++)
            if (SelfTest.Cases[i].State == CaseState.Idle)
                SelfTest.Cases[i].State = CaseState.Skipped;
        Variables.SetGlobal("TestPassed", ValueBox.OfNumber(SelfTest.TestPassed));
        Variables.SetGlobal("TestFailed", ValueBox.OfNumber(SelfTest.TestFailed));
        SelfTest.SelfTestEndsRaises++;
        if (warnedActions.Add("self-test-report"))
            Debug.Log("EventRuntime: self test PASS " + SelfTest.TestPassed + " / FAIL " + SelfTest.TestFailed +
                      " / SKIP " + SelfTest.SkippedCount());
        RaisePushAll(new PushSignal { Kind = TriggerKind.SelfTestEnds });
    }

    /// <summary>
    /// Writes a message template's captures onto the receiving sheet: each `<slot>` becomes
    /// `my <slot>`, and the last number slot also becomes `my DamageTaken` (Task 18 Part G,
    /// GTA2 language upgrade 4). A text slot writes text, a number slot writes a number.
    /// </summary>
    internal void BindMessageCaptures(SheetInstance sheet, TriggerDescriptor descriptor, PushSignal signal)
    {
        if (sheet == null || descriptor == null || signal == null || sheet.Actor == null)
            return;
        if (!MessagePattern.TryMatch(descriptor.RequireName, signal.Name, out List<KeyValuePair<string, ValueBox>> captures) ||
            captures.Count == 0)
            return;
        WriteMessageCaptures(sheet.Variables, sheet.Actor, captures);
    }

    /// <summary>
    /// Writes typed captures as locals: `my <slot>` gets the value it captured (text or number).
    /// `my DamageTaken` gets the last number slot only, so a pattern with no number slot leaves
    /// it alone and a trailing text slot does not overwrite it.
    /// </summary>
    internal static void WriteMessageCaptures(EventVariables variables, object actor, List<KeyValuePair<string, ValueBox>> captures)
    {
        if (variables == null || actor == null || captures == null)
            return;
        ValueBox lastNumber = null;
        for (int i = 0; i < captures.Count; i++)
        {
            ValueBox value = captures[i].Value;
            variables.SetLocal(actor, captures[i].Key, value);
            if (value != null && value.Kind == ValueKind.Number)
                lastNumber = value;
        }
        if (lastNumber != null)
            variables.SetLocal(actor, "DamageTaken", ValueBox.OfNumber(lastNumber.Number));
    }

    /// <summary>
    /// Writes a typed event's fields as locals on the receiving sheet: each field `x` becomes
    /// `my event_x`, keeping its number, text or true/false kind (GTA2 language upgrade 4,
    /// typed form). Does not touch `my DamageTaken`.
    /// </summary>
    internal static void WriteEventFields(EventVariables variables, object actor, List<KeyValuePair<string, ValueBox>> fields)
    {
        if (variables == null || actor == null || fields == null)
            return;
        for (int i = 0; i < fields.Count; i++)
            variables.SetLocal(actor, "event_" + fields[i].Key, fields[i].Value);
    }
}
