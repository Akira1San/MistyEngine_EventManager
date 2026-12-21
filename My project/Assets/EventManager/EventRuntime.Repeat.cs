using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Loops in the sheet language (Task 65.2): `repeat &lt;n&gt; [times]`, `repeat for each
/// &lt;thing&gt;` and `repeat while &lt;condition&gt;` over an indented block — the third
/// block-owning line beside `if`/`otherwise`, closed by dedent like them (no `end repeat`).
/// `my repeat index` counts passes (0-based) inside the body. A `wait` inside the body
/// suspends through the usual <see cref="PendingRun"/>; the live loop rides on it as a
/// <see cref="RepeatFrame"/> chain (innermost first) and resumes mid-loop, then unwinds
/// outward: finish the current pass, run the remaining passes, continue the enclosing
/// body after the repeat line. `stop`/`stop event` inside a body aborts without a frame,
/// exactly as it aborts a plain body.
/// </summary>
public partial class EventRuntime
{
    /// <summary>Pass cap for `repeat while`: a condition that never goes false stops here
    /// (warned once) instead of hanging the frame — the dialogue runner's hop guard, sized
    /// for loops.</summary>
    private const int MaxWhileIterations = 1000;

    /// <summary>One parsed `repeat …` line (see <see cref="ParseRepeat"/>).</summary>
    public class RepeatSpec
    {
        public RepeatKind Kind;
        public ValueNode CountNode;
        public string Thing = "";
        /// <summary>For the for-each-key form: the keyed table to walk.</summary>
        public VariableValue Table;
        public List<Token> ConditionWords;
    }

    /// <summary>Reads one repeat line's words: `repeat for each &lt;thing&gt;` (thing = the
    /// rest of the line), `repeat while &lt;condition&gt;` (condition = the rest), otherwise the
    /// count form — an optional trailing `times` is dropped and the value is read with the
    /// trigger classifier's value reader, so a number, `my Count` and a bare global all count.</summary>
    public static RepeatSpec ParseRepeat(List<Token> words)
    {
        var spec = new RepeatSpec();
        // `repeat for each key in <table>` (GTA2 language upgrade 1 follow-up): one pass per
        // key of a keyed table, the key bound as text in `my repeat key`.
        if (words.Count >= 5 && words[1].Text == "for" && words[2].Text == "each" &&
            words[3].Text == "key" && words[4].Text == "in")
        {
            spec.Kind = RepeatKind.ForEachKey;
            int tableIndex = 5;
            if (TableValues.TryReadTableRef(words, ref tableIndex, words.Count,
                    out VariableValue table, out _))
                spec.Table = table;
            return spec;
        }
        if (words.Count >= 3 && words[1].Text == "for" && words[2].Text == "each")
        {
            spec.Kind = RepeatKind.ForEach;
            for (int i = 3; i < words.Count; i++)
            {
                if (spec.Thing.Length > 0)
                    spec.Thing += " ";
                spec.Thing += words[i].Text;
            }
            return spec;
        }
        if (words.Count >= 2 && words[1].Text == "while")
        {
            spec.Kind = RepeatKind.While;
            spec.ConditionWords = words.GetRange(2, words.Count - 2);
            return spec;
        }
        spec.Kind = RepeatKind.Count;
        int end = words.Count;
        if (end > 2 && words[end - 1].Text == "times")
            end--;
        List<Token> middle = words.GetRange(1, end - 1);
        spec.CountNode = middle.Count > 0 ? TriggerClassifier.ReadValue(middle, 0) : new NumberValue();
        return spec;
    }

    /// <summary>Runs the loop line at `parentBody[parentIndex]`. Returns true when the event
    /// must stop for this tick (suspended on a `wait` or stopped outright) — the caller in
    /// `RunBody` propagates that exactly like a statement-level suspension.</summary>
    private bool RunRepeat(SheetInstance sheet, int eventIndex, List<BodyLineNode> parentBody,
        int parentIndex, BodyLineNode line, bool gate, bool conditionGate, EventContext context)
    {
        if (line.Body == null || line.Body.Count == 0)
            return false;
        RepeatSpec spec = ParseRepeat(line.Words);
        var frame = new RepeatFrame
        {
            Line = line,
            Body = line.Body,
            ParentBody = parentBody,
            ParentIndex = parentIndex,
            Gate = gate,
            ConditionGate = conditionGate,
            Kind = spec.Kind,
            ConditionWords = spec.ConditionWords,
        };
        if (spec.Kind == RepeatKind.Count)
            frame.Total = Math.Max(0, (int)Math.Round(
                context.Evaluate(spec.CountNode).AsNumber()));
        else if (spec.Kind == RepeatKind.ForEach)
            frame.Items = SnapshotThing(spec.Thing);
        else if (spec.Kind == RepeatKind.ForEachKey)
            frame.Keys = spec.Table != null
                ? new List<string>(context.TableKeys(spec.Table))
                : new List<string>();
        // A `stop repeating` taken outside any loop must not break this fresh one.
        sheet.RepeatStop = false;
        return RunRepeatLoop(sheet, eventIndex, frame, context, null);
    }

    /// <summary>The iteration core shared by a fresh loop and a resumed one: run passes until
    /// the frame is done. On suspension the frame (plus any inherited outer frames) rides on
    /// the new <see cref="PendingRun"/>; on a body stop the loop aborts with no frame.</summary>
    private bool RunRepeatLoop(SheetInstance sheet, int eventIndex, RepeatFrame frame,
        EventContext context, List<RepeatFrame> inherited)
    {
        while (!RepeatDone(frame, context))
        {
            SetRepeatBindings(frame, context);
            int waitingBefore = sheet.Waiting.Count;
            sheet.RepeatDepth++;
            bool bodyStopped = RunBody(sheet, eventIndex, frame.Body, 0, true, frame.ConditionGate, context);
            sheet.RepeatDepth--;
            if (bodyStopped)
            {
                if (sheet.Waiting.Count == waitingBefore)
                {
                    // No wait was taken: either `stop repeating` (break this loop, continue
                    // the enclosing event) or a genuine stop, which still ends the event.
                    bool broke = sheet.RepeatStop;
                    sheet.RepeatStop = false;
                    ClearRepeatBindings(frame, context);
                    return !broke;
                }
                AttachFrameChain(sheet.Waiting[sheet.Waiting.Count - 1], frame, inherited);
                return true;
            }
            frame.Iteration++;
        }
        ClearRepeatBindings(frame, context);
        return false;
    }

    /// <summary>Finishes a wait resumed inside one or more loops: completes the current pass,
    /// unwinds each frame (remaining passes, then the enclosing body after its repeat line),
    /// innermost first. A fresh suspension anywhere along the way re-attaches the frames
    /// that are still live and stops; a stop aborts the chain.</summary>
    private void ResumeRepeatChain(SheetInstance sheet, PendingRun run, EventContext context)
    {
        List<RepeatFrame> frames = run.Repeats;
        context.Other = frames[0].CurrentOther;
        int waitingBefore = sheet.Waiting.Count;
        sheet.RepeatDepth += frames.Count;
        bool brokeFirst = false;
        bool firstStopped = RunBody(sheet, run.EventIndex, run.Body, run.LineIndex, run.Gate, run.ConditionGate, context);
        sheet.RepeatDepth -= frames.Count;
        if (firstStopped)
        {
            if (sheet.Waiting.Count == waitingBefore)
            {
                // No wait was taken: `stop repeating` breaks the innermost loop here and the
                // unwind below continues with its enclosing body; a genuine stop aborts all.
                if (!sheet.RepeatStop)
                    return;
                sheet.RepeatStop = false;
                brokeFirst = true;
            }
            else
            {
                AttachFrameChain(sheet.Waiting[sheet.Waiting.Count - 1], frames, 0);
                return;
            }
        }
        for (int f = 0; f < frames.Count; f++)
        {
            RepeatFrame frame = frames[f];
            List<RepeatFrame> inherited = f + 1 < frames.Count
                ? frames.GetRange(f + 1, frames.Count - f - 1)
                : null;
            if (f == 0 && brokeFirst)
            {
                ClearRepeatBindings(frame, context);
            }
            else
            {
                frame.Iteration++;
                if (RunRepeatLoop(sheet, run.EventIndex, frame, context, inherited))
                    return;
            }
            waitingBefore = sheet.Waiting.Count;
            if (RunBody(sheet, run.EventIndex, frame.ParentBody, frame.ParentIndex + 1,
                    frame.Gate, frame.ConditionGate, context))
            {
                if (sheet.Waiting.Count == waitingBefore)
                    return;
                AttachFrameChain(sheet.Waiting[sheet.Waiting.Count - 1], inherited, 0);
                return;
            }
        }
    }

    /// <summary>Whether the frame's passes are spent: count reached, snapshot exhausted, or
    /// (while form) the condition now reads false — or the pass cap fired.</summary>
    private bool RepeatDone(RepeatFrame frame, EventContext context)
    {
        switch (frame.Kind)
        {
            case RepeatKind.Count:
                return frame.Iteration >= frame.Total;
            case RepeatKind.ForEach:
                return frame.Items == null || frame.Iteration >= frame.Items.Count;
            case RepeatKind.ForEachKey:
                return frame.Keys == null || frame.Iteration >= frame.Keys.Count;
            default:
                if (frame.Iteration >= MaxWhileIterations)
                {
                    WarnOnce("repeat-while-cap",
                        "`repeat while` stopped after " + MaxWhileIterations + " passes — its condition never went false");
                    return true;
                }
                return !Conditions.Evaluate(Conditions.Parse(frame.ConditionWords), context);
        }
    }

    /// <summary>The actors `repeat for each &lt;thing&gt;` iterates: every live actor whose
    /// name answers to the thing (numbered clones included) or that carries it as a tag,
    /// snapshotted once at loop entry — spawns and deaths mid-loop do not change the set.</summary>
    private List<object> SnapshotThing(string thing)
    {
        var items = new List<object>();
        foreach (object actor in World.Actors())
        {
            if (actor == null)
                continue;
            if (NameMatchesThing(World.NameOf(actor), thing) || World.HasTag(actor, thing))
                items.Add(actor);
        }
        return items;
    }

    /// <summary>Binds one pass: `my repeat index` to the pass number, and (for-each) `other`
    /// to the snapshot actor — `me` stays this sheet's actor, so `my` locals keep meaning
    /// this sheet. The previous bindings are saved once per frame for nested loops.</summary>
    private void SetRepeatBindings(RepeatFrame frame, EventContext context)
    {
        if (!frame.BindingsSaved)
        {
            frame.SavedOther = context.Other;
            if (context.Me != null && context.Variables != null &&
                context.Variables.HasLocal(context.Me, "repeat index"))
            {
                frame.HadIndex = true;
                frame.SavedIndex = context.Variables.GetLocal(context.Me, "repeat index");
            }
            if (frame.Kind == RepeatKind.ForEachKey && context.Me != null && context.Variables != null &&
                context.Variables.HasLocal(context.Me, "repeat key"))
            {
                frame.HadKey = true;
                frame.SavedKey = context.Variables.GetLocal(context.Me, "repeat key");
            }
            frame.BindingsSaved = true;
        }
        if (context.Me != null && context.Variables != null)
            context.Variables.SetLocal(context.Me, "repeat index", ValueBox.OfNumber(frame.Iteration));
        if (frame.Kind == RepeatKind.ForEach && frame.Items != null &&
            frame.Iteration >= 0 && frame.Iteration < frame.Items.Count)
        {
            context.Other = frame.Items[frame.Iteration];
            frame.CurrentOther = context.Other;
        }
        if (frame.Kind == RepeatKind.ForEachKey && context.Me != null && context.Variables != null &&
            frame.Keys != null && frame.Iteration >= 0 && frame.Iteration < frame.Keys.Count)
            context.Variables.SetLocal(context.Me, "repeat key", ValueBox.OfText(frame.Keys[frame.Iteration]));
    }

    private void ClearRepeatBindings(RepeatFrame frame, EventContext context)
    {
        if (!frame.BindingsSaved)
            return;
        context.Other = frame.SavedOther;
        if (context.Me != null && context.Variables != null)
        {
            if (frame.HadIndex)
                context.Variables.SetLocal(context.Me, "repeat index", frame.SavedIndex);
            else
                context.Variables.RemoveLocal(context.Me, "repeat index");
            if (frame.Kind == RepeatKind.ForEachKey)
            {
                if (frame.HadKey)
                    context.Variables.SetLocal(context.Me, "repeat key", frame.SavedKey);
                else
                    context.Variables.RemoveLocal(context.Me, "repeat key");
            }
        }
        frame.BindingsSaved = false;
    }

    private static void AttachFrameChain(PendingRun pending, RepeatFrame frame, List<RepeatFrame> inherited)
    {
        if (pending.Repeats == null)
            pending.Repeats = new List<RepeatFrame>();
        pending.Repeats.Add(frame);
        if (inherited != null)
            pending.Repeats.AddRange(inherited);
    }

    private static void AttachFrameChain(PendingRun pending, List<RepeatFrame> frames, int from)
    {
        if (frames == null || from >= frames.Count)
            return;
        if (pending.Repeats == null)
            pending.Repeats = new List<RepeatFrame>();
        for (int i = from; i < frames.Count; i++)
            pending.Repeats.Add(frames[i]);
    }
}
