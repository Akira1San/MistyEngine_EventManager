using System.Collections.Generic;
using Game;

public static class TriggerClassifier
{
    private static string[] Words(List<Token> tokens, int from, int toExclusive)
    {
        var words = new string[toExclusive - from];
        for (int i = 0; i < words.Length; i++)
            words[i] = tokens[from + i].Text;
        return words;
    }

    private static bool Is(string[] words, int index, string text)
    {
        return index < words.Length && words[index] == text;
    }

    private static int IndexOf(string[] words, string text)
    {
        for (int i = 0; i < words.Length; i++)
            if (words[i] == text)
                return i;
        return -1;
    }

    private static VariableValue ReadVariable(List<Token> tokens, int from, int toExclusive)
    {
        var variable = new VariableValue();
        int i = from;
        if (i < toExclusive && (tokens[i].Text == "my" || tokens[i].Text == "me"))
        {
            variable.Owner = "my";
            i++;
        }
        else if (i < toExclusive && tokens[i].Text == "global")
        {
            variable.Owner = "global";
            i++;
        }
        if (i < toExclusive)
        {
            // Every remaining word is the name: `count of Block`, `my cell x` and
            // `Player1 Score` are multiword reads, and taking only the first word made
            // `print "x " + count of Block` read an unset variable called `count`.
            var parts = new List<string>();
            for (int k = i; k < toExclusive; k++)
                parts.Add(tokens[k].Text);
            variable.Name = string.Join(" ", parts);
        }
        return variable;
    }

    /// <summary>A token list as one value with an optional arithmetic tail (round 2 §9.3
    /// remainder): segments split on standalone operator tokens fold into an
    /// <see cref="ExpressionValue"/>; without operators this is exactly <see cref="ReadValue"/>.</summary>
    internal static ValueNode ReadExpressionTokens(List<Token> tokens)
    {
        var parts = new List<ValueNode>();
        var ops = new List<char>();
        int segmentStart = 0;
        int depth = 0;
        for (int i = 0; i <= tokens.Count; i++)
        {
            // Glued tokens can carry `(` or `)` (the lexer is whitespace-only), so count
            // them from the text: operators inside a helper call stay with that call.
            if (i < tokens.Count && tokens[i].Type == TokenType.Word && tokens[i].Text != null)
            {
                for (int c = 0; c < tokens[i].Text.Length; c++)
                {
                    if (tokens[i].Text[c] == '(') depth++;
                    else if (tokens[i].Text[c] == ')') { depth--; if (depth < 0) depth = 0; }
                }
            }
            bool atOp = i < tokens.Count && depth == 0 && tokens[i].Type == TokenType.Word &&
                        tokens[i].Text.Length == 1 && "+-*/".IndexOf(tokens[i].Text[0]) >= 0;
            if (i == tokens.Count || atOp)
            {
                if (i > segmentStart)
                {
                    var segment = tokens.GetRange(segmentStart, i - segmentStart);
                    parts.Add(ReadValue(segment, 0));
                }
                if (atOp)
                    ops.Add(tokens[i].Text[0]);
                segmentStart = i + 1;
            }
        }
        if (ops.Count == 0)
            return parts.Count > 0 ? parts[0] : new NumberValue();
        return new ExpressionValue { Parts = parts, Ops = ops };
    }

    internal static ValueNode ReadValue(List<Token> tokens, int from)
    {
        if (from >= tokens.Count)
            return new NumberValue();
        // Bracket sugar `Respect["Zaibatsu"]` (GTA2 language upgrade 1 follow-up): split `[` and
        // `]` off adjacent tokens in a copy, like the event and condition value readers.
        if (TableValues.NeedsBracketSplit(tokens, from))
            return ReadValue(TableValues.SplitBrackets(tokens, from), 0);
        Token t = tokens[from];
        if (t.Type == TokenType.Number)
            return new NumberValue { Line = t.Line, Value = t.Number };
        if (t.Type == TokenType.Str)
            return new TextValue { Line = t.Line, Text = t.Text };
        if (t.Text == "true")
            return new BooleanValue { Line = t.Line, Value = true };
        if (t.Text == "false")
            return new BooleanValue { Line = t.Line, Value = false };
        // `random key of [my] <table>` and `[my] <table> key <key>` (GTA2 language upgrade 1);
        // a malformed shape falls through to the variable read.
        if (t.Type == TokenType.Word)
        {
            // `get variable named <name>` / `variable named <name>` / `my variable named <name>`
            // (GTA2 language upgrade 8).
            int namedFrom = from;
            if (DynamicNames.TryReadPrefix(tokens, ref namedFrom, tokens.Count, out string namedOwner))
            {
                ValueNode namedName = namedFrom < tokens.Count
                    ? ReadValue(tokens, namedFrom)
                    : new TextValue();
                return new VariableNamedValue { Line = t.Line, Owner = namedOwner, Name = namedName };
            }
            if (TableValues.TryParseRandomKey(tokens, from, tokens.Count, out RandomTableKeyValue randomKeyNode,
                    out int randomKeyNext, out _) && randomKeyNext == tokens.Count)
                return randomKeyNode;
            if (TableValues.TryParseKeyRead(tokens, from, tokens.Count, out TableKeyValue tableKeyNode,
                    out int tableKeyNext, out _) && tableKeyNext == tokens.Count)
                return tableKeyNode;
        }
        // `random from "a, b"` / `random row in "<table>" [weighted by "<field>"]`
        // (GTA2 language upgrade 6); a malformed shape falls through to the variable read.
        if (t.Type == TokenType.Word && t.Text == "random" &&
            RandomValues.TryParse(tokens, from, tokens.Count, out ValueNode pick, out _))
            return pick;
        // `run "<name>" [with <v1> and <v2>]` as a value (GTA2 language upgrade 5); a malformed
        // shape falls through to the variable read.
        if (t.Type == TokenType.Word && t.Text == "run" &&
            RunValues.TryParseCall(tokens, from, tokens.Count, out string runName, out List<ValueNode> runArgs, out _))
            return new RunValue { Line = t.Line, Name = runName, Args = runArgs };
        // `field "<field>" of "<row>" in "<table>"` (Task 29 Part C fix): accepted when it fills
        // the value range; a malformed shape falls through to the variable read.
        if (t.Type == TokenType.Word && t.Text == "field" &&
            FieldValues.TryParse(tokens, from, tokens.Count, out FieldValue fieldNode, out int fieldNext, out _) &&
            fieldNext == tokens.Count)
            return fieldNode;
        // Helper calls in a trigger value: `atan2(my dz, my dx)`, `sqrt(my A * my A)`.
        if (t.Type == TokenType.Word && HelperCalls.TryParse(tokens, from, tokens.Count,
                (w, a, b) => ReadExpressionTokens(w.GetRange(a, b - a)), out ValueNode helperNode))
            return helperNode;
        return ReadVariable(tokens, from, tokens.Count);
    }

    /// <summary>
    /// Reads an optional `by <n>` / `by my <var>` / `by <global>` reach into the descriptor
    /// (<see cref="DistanceValue"/>): a literal is stored now, a variable is stored by owner and
    /// name and read live on every poll. Leaves the descriptor with no distance when the words
    /// after `by` are neither.
    /// </summary>
    private static void ReadTriggerDistance(List<Token> trigger, int byIndex, int baseEnd,
        TriggerDescriptor descriptor)
    {
        if (byIndex < 0 || byIndex + 1 >= baseEnd)
            return;
        DistanceValue.Reading reading = DistanceValue.Read(trigger, byIndex);
        if (!reading.IsVariable && trigger[byIndex + 1].Type != TokenType.Number)
            return;
        descriptor.HasDistance = true;
        descriptor.Distance = reading.Number;
        descriptor.DistanceOwner = reading.Owner;
        descriptor.DistanceName = reading.Name;
    }

    /// <summary>
    /// Finds a threshold-crossing keyword in <paramref name="trigger"/> between
    /// <paramref name="start"/> and <paramref name="end"/>: `rises above`, `falls below` or
    /// `crosses`. True with the kind and variable range when one is found, and reads the bound
    /// after it into <paramref name="bound"/> (or sets <paramref name="error"/> for a malformed
    /// percent bound). <paramref name="start"/> is 0 for classifier tokens and 1 when the list
    /// starts with the `when` token.
    /// </summary>
    internal static bool TryReadThreshold(List<Token> trigger, int start, int end,
        out TriggerKind kind, out int varStart, out int varEnd, out ValueNode bound,
        out double literal, out string error)
    {
        kind = TriggerKind.Unknown;
        varStart = start;
        varEnd = start;
        bound = null;
        literal = 0;
        error = null;
        if (trigger == null)
            return false;
        for (int i = start + 1; i < end; i++)
        {
            if (trigger[i].Type != TokenType.Word)
                continue;
            int boundStart;
            if (trigger[i].Text == "rises" && i + 2 < end &&
                trigger[i + 1].Type == TokenType.Word && trigger[i + 1].Text == "above")
            {
                kind = TriggerKind.RisesAbove;
                boundStart = i + 2;
            }
            else if (trigger[i].Text == "falls" && i + 2 < end &&
                     trigger[i + 1].Type == TokenType.Word && trigger[i + 1].Text == "below")
            {
                kind = TriggerKind.FallsBelow;
                boundStart = i + 2;
            }
            else if (trigger[i].Text == "crosses" && i + 1 < end)
            {
                kind = TriggerKind.Crosses;
                boundStart = i + 1;
            }
            else
            {
                continue;
            }
            varEnd = i;
            TryReadThresholdBound(trigger, boundStart, end, out bound, out literal, out error);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Reads a threshold bound from <paramref name="start"/> to <paramref name="end"/>: a value
    /// expression, or `<number>% of <value expression>` (percent / 100 times the denominator,
    /// evaluated live as a <see cref="MathValue"/>). Returns false with a message for a malformed
    /// percent bound.
    /// </summary>
    internal static bool TryReadThresholdBound(List<Token> trigger, int start, int end,
        out ValueNode bound, out double literal, out string error)
    {
        bound = null;
        literal = 0;
        error = null;
        if (start >= end)
        {
            error = "a threshold trigger needs a bound after it \u2014 like `rises above 5`";
            return false;
        }
        Token first = trigger[start];
        double percent;
        if (first.Type == TokenType.Word && first.Text.EndsWith("%", System.StringComparison.Ordinal))
        {
            if (!TryPercent(first.Text, out percent))
            {
                error = "\u201C" + first.Text + "\u201D is not a percent bound \u2014 use a number with `%`, like `25% of my MaxHealth`";
                return false;
            }
            if (start + 1 >= end || trigger[start + 1].Type != TokenType.Word || trigger[start + 1].Text != "of")
            {
                error = "a percent bound joins the percent and the value with `of` \u2014 like `25% of my MaxHealth`";
                return false;
            }
            int denomStart = start + 2;
            if (denomStart >= end)
            {
                error = "a percent bound needs a value after `of` \u2014 like `25% of my MaxHealth`";
                return false;
            }
            for (int i = denomStart; i < end; i++)
            {
                double nested;
                if (trigger[i].Type == TokenType.Word && trigger[i].Text.EndsWith("%", System.StringComparison.Ordinal) &&
                    TryPercent(trigger[i].Text, out nested))
                {
                    error = "a percent bound takes one plain value after `of` \u2014 like `25% of my MaxHealth`";
                    return false;
                }
            }
            ValueNode denominator = ReadExpressionTokens(trigger.GetRange(denomStart, end - denomStart));
            bound = new MathValue
            {
                Line = first.Line,
                Left = new NumberValue { Line = first.Line, Value = percent / 100.0 },
                Op = '*',
                Right = denominator,
            };
            return true;
        }
        bound = ReadExpressionTokens(trigger.GetRange(start, end - start));
        literal = bound is NumberValue number ? number.Value : 0;
        return true;
    }

    /// <summary>
    /// Reads a dwell trigger ending in `for <number> seconds` (GTA2 gameplay trigger upgrade,
    /// dwell): `me stays near <thing> [by <dist>]`, `me stays away from <thing> [by <dist>]` or
    /// any `&lt;condition&gt; [stays true]`. &lt;paramref name="trigger"/&gt; is the token list,
    /// with `when` at &lt;paramref name="start"/> - 1 when it is there. Returns false when the
    /// words are not a dwell shape (no `for &lt;n&gt; seconds` tail, or the `state is` dwell
    /// that has its own kind); true with an error message when the shape is a dwell but the
    /// number or the condition is wrong.
    /// </summary>
    internal static bool TryReadDwell(List<Token> trigger, int start, int end,
        out TriggerDescriptor descriptor, out string error, out List<Token> conditionTokens)
    {
        descriptor = null;
        error = null;
        conditionTokens = null;
        if (trigger == null || end - start < 4)
            return false;
        List<Token> body = trigger.GetRange(start, end - start);
        int n = body.Count;
        if (body[n - 1].Type != TokenType.Word || body[n - 1].Text != "seconds")
            return false;
        int forIndex = -1;
        for (int i = n - 2; i >= 1; i--)
        {
            if (body[i].Type == TokenType.Word && body[i].Text == "for")
            {
                forIndex = i;
                break;
            }
        }
        if (forIndex < 0)
            return false;
        if (forIndex != n - 3)
            return false;
        // `when state is <name> for <n> seconds` has its own kind and its own error message.
        if (body[0].Type == TokenType.Word && body[0].Text == "state" &&
            body.Count > 1 && body[1].Type == TokenType.Word && body[1].Text == "is")
            return false;
        if (body[n - 2].Type != TokenType.Number)
        {
            error = "a dwell trigger needs a number of seconds \u2014 like `when WantedLevel is 0 for 10 seconds`";
            return true;
        }
        double seconds = body[n - 2].Number;
        int cEnd = forIndex;
        if (cEnd >= 3 && body[cEnd - 1].Type == TokenType.Word && body[cEnd - 1].Text == "true" &&
            body[cEnd - 2].Type == TokenType.Word && body[cEnd - 2].Text == "stays")
            cEnd -= 2;
        string[] words = Words(body, 0, cEnd);
        bool staysNear = cEnd >= 4 && Is(words, 0, "me") && Is(words, 1, "stays") && Is(words, 2, "near");
        bool staysAway = cEnd >= 5 && Is(words, 0, "me") && Is(words, 1, "stays") &&
                         Is(words, 2, "away") && Is(words, 3, "from");
        if (staysNear || staysAway)
        {
            int targetStart = staysNear ? 3 : 4;
            int byIndex = -1;
            for (int i = targetStart; i < cEnd; i++)
            {
                if (Is(words, i, "by"))
                {
                    byIndex = i;
                    break;
                }
            }
            int thingEnd = byIndex >= 0 ? byIndex : cEnd;
            if (thingEnd <= targetStart)
            {
                error = "`stays near` needs a thing after it \u2014 like `when me stays near Player for 3 seconds`";
                return true;
            }
            descriptor = new TriggerDescriptor
            {
                Kind = staysNear ? TriggerKind.StaysNear : TriggerKind.StaysAwayFrom,
                RequireName = Join(words, targetStart, thingEnd),
                Subject = "me",
                Seconds = seconds,
            };
            ReadTriggerDistance(body, byIndex, cEnd, descriptor);
            return true;
        }
        if (cEnd < 1)
        {
            error = "a dwell trigger needs a condition before `for` \u2014 like `when WantedLevel is 0 for 10 seconds`";
            return true;
        }
        ConditionNode condition = Conditions.Parse(body, 0, cEnd);
        if (condition == null || Conditions.HasUnknown(condition))
        {
            error = "I don't know that dwell condition \u2014 `when <condition> for <n> seconds` needs a condition like `WantedLevel is 0`";
            return true;
        }
        conditionTokens = body.GetRange(0, cEnd);
        descriptor = new TriggerDescriptor
        {
            Kind = TriggerKind.ConditionStays,
            Seconds = seconds,
            DwellCondition = condition,
        };
        return true;
    }

    public static TriggerDescriptor Classify(List<Token> trigger)
    {
        // A condition dwell may carry `and`/`or` inside its condition, so a trigger that ends in
        // `for <n> seconds` is kept whole for TryReadDwell (GTA2 gameplay trigger upgrade, dwell).
        bool dwellTail = trigger.Count >= 4 &&
            trigger[trigger.Count - 1].Type == TokenType.Word &&
            trigger[trigger.Count - 1].Text == "seconds" &&
            trigger[trigger.Count - 2].Type == TokenType.Number &&
            trigger[trigger.Count - 3].Type == TokenType.Word &&
            trigger[trigger.Count - 3].Text == "for";
        int andIndex = -1;
        if (!dwellTail)
        {
            for (int i = 0; i < trigger.Count; i++)
            {
                if (trigger[i].Type == TokenType.Word && trigger[i].Text == "and")
                {
                    andIndex = i;
                    break;
                }
            }
        }
        int baseEnd = andIndex < 0 ? trigger.Count : andIndex;

        var descriptor = ClassifyBase(trigger, baseEnd);

        if (andIndex >= 0)
        {
            // Everything after the trigger's first `and` is one condition (GTA2 language upgrade 2):
            // it may carry its own `and`, `or` and parentheses, like `and A or B` or `and (A or B)`.
            int start = andIndex + 1;
            if (start < trigger.Count)
                descriptor.ExtraConditions.Add(Conditions.Parse(trigger, start, trigger.Count));
        }
        return descriptor;
    }

    private static TriggerDescriptor ClassifyBase(List<Token> trigger, int baseEnd)
    {
        var words = Words(trigger, 0, baseEnd);

        if (baseEnd == 2 && Is(words, 0, "scene") && Is(words, 1, "starts"))
            return new TriggerDescriptor { Kind = TriggerKind.SceneStart };
        if (baseEnd == 2 && Is(words, 0, "game") && Is(words, 1, "starts"))
            return new TriggerDescriptor { Kind = TriggerKind.GameStart };
        if (baseEnd == 2 && Is(words, 0, "me") && Is(words, 1, "appears"))
            return new TriggerDescriptor { Kind = TriggerKind.Appears };

        // `when me gets equipped` / `gets unequipped` / `gets dropped` — item-sheet edges
        // (F9 remainder; Flax's shape: any other `gets <word>` reads as Dropped).
        if (baseEnd >= 3 && Is(words, 1, "gets"))
        {
            if (Is(words, 2, "equipped"))
                return new TriggerDescriptor { Kind = TriggerKind.Equipped };
            if (Is(words, 2, "unequipped"))
                return new TriggerDescriptor { Kind = TriggerKind.Unequipped };
            return new TriggerDescriptor { Kind = TriggerKind.Dropped };
        }

        // ---- RTS selection (13.7a) ----
        // `when selection changes` — checked before the generic `<var> changes` shape below, or
        // "selection" would be watched as a variable that nothing ever writes.
        if (baseEnd == 2 && Is(words, 0, "selection") && Is(words, 1, "changes"))
            return new TriggerDescriptor { Kind = TriggerKind.SelectionChanged };

        // `when control group 1 is pressed` / `... is held` — the 1-0 keys. Pressed is the enter
        // edge the selection set raises; held is polled through the same key name.
        if (baseEnd == 5 && Is(words, 0, "control") && Is(words, 1, "group") &&
            trigger[2].Type == TokenType.Number && Is(words, 3, "is"))
        {
            string edge = words[4];
            if (edge == "pressed")
                return new TriggerDescriptor { Kind = TriggerKind.ControlGroupPressed, RequireName = trigger[2].Text };
            if (edge == "held")
                return new TriggerDescriptor { Kind = TriggerKind.ControlGroupHeld, RequireName = trigger[2].Text };
        }

        // `when my aim picks a target` / `when aim picks a target` (38a) — the click that
        // resolved `aim`. Checked before the generic `<var> ...` shapes so `aim` is never read as a
        // variable that nothing writes.
        int picksIndex = IndexOf(words, "picks");
        if (picksIndex >= 1 && Is(words, picksIndex - 1, "aim") && picksIndex + 2 < baseEnd &&
            Is(words, picksIndex + 1, "a") && Is(words, picksIndex + 2, "target"))
            return new TriggerDescriptor { Kind = TriggerKind.AimPicked };

        // `when my Health is lower than <n>` / `when <thing> Health is lower than <n>` (38a) — a
        // polled downward edge on a per-unit health stat, before the generic comparison shapes so
        // the stat is never watched as a global.
        int lowerIndex = IndexOf(words, "lower");
        if (lowerIndex >= 2 && Is(words, lowerIndex - 1, "is") && lowerIndex + 2 < baseEnd &&
            Is(words, lowerIndex + 1, "than") && trigger[lowerIndex + 2].Type == TokenType.Number)
        {
            int subjectFrom = Is(words, 0, "my") ? 1 : 0;
            string subject = Join(words, subjectFrom, lowerIndex - 1);
            if (HealthManager.TryStat(subject, out string healthStat))
                return new TriggerDescriptor
                {
                    Kind = TriggerKind.HealthLow,
                    WatchOwner = "my",
                    WatchName = healthStat,
                    Threshold = trigger[lowerIndex + 2].Number,
                };
        }

        // `when me is selected` / `when Marine 2 is selected` and the deselected pair. `me`/`my`
        // mean this sheet's own actor, anything else names an actor.
        if (baseEnd == 3 && Is(words, 1, "is") && (Is(words, 2, "selected") || Is(words, 2, "deselected")))
            return new TriggerDescriptor
            {
                Kind = Is(words, 2, "selected") ? TriggerKind.Selected : TriggerKind.Deselected,
                RequireName = words[0],
            };

        // `when me arrives at Waypoint` / `... at nearest player` / `... at there` — what a
        // patrol loop waits on after its `goto` (Flax's `Arrives`).
        if (baseEnd >= 4 && Is(words, 0, "me") && Is(words, 1, "arrives") && Is(words, 2, "at"))
            return new TriggerDescriptor { Kind = TriggerKind.ArrivesAt, RequireName = Join(words, 3, baseEnd) };

        // `when me hears "<name>" from <thing> [by <dist>]` (GTA2 gameplay trigger upgrade):
        // the sound must have been made by that actor, which rides along as `other`. Read
        // before the plain `me hears … by <dist>` shape below.
        if (baseEnd >= 5 && Is(words, 0, "me") && Is(words, 1, "hears") && trigger[2].Type == TokenType.Str &&
            Is(words, 3, "from"))
        {
            int fromBy = -1;
            for (int i = 4; i < baseEnd; i++)
            {
                if (Is(words, i, "by"))
                {
                    fromBy = i;
                    break;
                }
            }
            int sourceEnd = fromBy >= 0 ? fromBy : baseEnd;
            string source = Join(words, 4, sourceEnd);
            if (!string.IsNullOrEmpty(source))
            {
                var heardFrom = new TriggerDescriptor
                {
                    Kind = TriggerKind.MeHears,
                    RequireName = trigger[2].Text,
                    RequireSource = source,
                };
                ReadTriggerDistance(trigger, fromBy, baseEnd, heardFrom);
                return heardFrom;
            }
        }

        if (baseEnd >= 5 && Is(words, 0, "me") && Is(words, 1, "hears") && trigger[2].Type == TokenType.Str &&
            Is(words, 3, "by"))
        {
            var heard = new TriggerDescriptor { Kind = TriggerKind.MeHears, RequireName = trigger[2].Text };
            ReadTriggerDistance(trigger, 3, baseEnd, heard);
            if (heard.HasDistance)
                return heard;
        }

        // `when me makes noise` (GTA2 gameplay trigger upgrade): the polled rising edge of
        // this actor's `my noise level`.
        if (baseEnd == 3 && Is(words, 0, "me") && Is(words, 1, "makes") && Is(words, 2, "noise"))
            return new TriggerDescriptor { Kind = TriggerKind.MakesNoise };

        // `when me is in shadow` / `when me is in light` (GTA2 gameplay trigger upgrade): the
        // enter edges of the shadow state the `me is in shadow` condition asks about.
        if (baseEnd == 4 && Is(words, 0, "me") && Is(words, 1, "is") && Is(words, 2, "in") &&
            (Is(words, 3, "shadow") || Is(words, 3, "light")))
            return new TriggerDescriptor
            {
                Kind = Is(words, 3, "shadow") ? TriggerKind.InShadow : TriggerKind.InLight,
            };

        // `when think` (optimization task 4): one AI decision trigger per sheet, driven by the
        // same `LastFire[i]` timer as `when every`, with `my ThinkRate` (local, then global) as the
        // rate. Read before the generic shapes so `think` is never taken as a variable name.
        if (baseEnd == 1 && Is(words, 0, "think"))
            return new TriggerDescriptor { Kind = TriggerKind.Think };

        if (baseEnd >= 3 && Is(words, 0, "every") && trigger[1].Type == TokenType.Number && Is(words, 2, "seconds"))
            return new TriggerDescriptor { Kind = TriggerKind.EverySeconds, Seconds = trigger[1].Number };

        // `when every my Tick seconds` (64d): the interval is a value the poll re-reads on every
        // check, so a sheet can speed its own tick up or down (`set my Tick to …` inside the
        // block). The middle tokens are bounded to a sublist because ReadValue reads a variable
        // to the end of the list it is given — here that end is the `seconds` word.
        if (baseEnd >= 3 && Is(words, 0, "every") && Is(words, baseEnd - 1, "seconds"))
        {
            List<Token> middle = trigger.GetRange(1, baseEnd - 2);
            return new TriggerDescriptor { Kind = TriggerKind.EverySeconds, WatchTarget = ReadExpressionTokens(middle) };
        }

        if (baseEnd >= 3 && Is(words, 0, "message") && trigger[1].Type == TokenType.Str && Is(words, baseEnd - 1, "arrives"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.MessageArrives,
                RequireName = trigger[1].Text,
                // `"damage <amount>"` is a template: `<name>` / `<name:number>` capture a
                // number and `<name:text>` one word of text on the sheet (38a, upgrade 4).
                MessagePattern = MessagePattern.IsPattern(trigger[1].Text),
            };

        // `when event "respect" arrives` (GTA2 language upgrade 4, typed form): the signal
        // carries typed fields that the body reads as `my event_<field>`.
        if (baseEnd >= 3 && Is(words, 0, "event") && trigger[1].Type == TokenType.Str && Is(words, baseEnd - 1, "arrives"))
            return new TriggerDescriptor { Kind = TriggerKind.EventArrives, RequireName = trigger[1].Text };

        // `when self test ends` (47) — one summary edge after every case settled.
        if (baseEnd == 3 && Is(words, 0, "self") && Is(words, 1, "test") && Is(words, 2, "ends"))
            return new TriggerDescriptor { Kind = TriggerKind.SelfTestEnds };

        // `when tween <thing> ends` (33) — a `tween` reached its last frame.
        if (baseEnd >= 3 && Is(words, 0, "tween") && Is(words, baseEnd - 1, "ends"))
            return new TriggerDescriptor { Kind = TriggerKind.TweenEnds, RequireName = Join(words, 1, baseEnd - 1) };

        // State exit and timing (GTA2 gameplay trigger upgrade): `when state changes`,
        // `when state leaves <name>` and `when state is <name> for <n> seconds`. Read before
        // the plain `when state is <name>` shape, which would otherwise take the whole tail as
        // the state name.
        if (baseEnd == 2 && Is(words, 0, "state") && Is(words, 1, "changes"))
            return new TriggerDescriptor { Kind = TriggerKind.StateChanges };
        if (baseEnd >= 3 && Is(words, 0, "state") && Is(words, 1, "leaves"))
            return new TriggerDescriptor { Kind = TriggerKind.StateLeaves, RequireName = Join(words, 2, baseEnd) };
        if (baseEnd >= 6 && Is(words, 0, "state") && Is(words, 1, "is") &&
            Is(words, baseEnd - 3, "for") && trigger[baseEnd - 2].Type == TokenType.Number &&
            Is(words, baseEnd - 1, "seconds"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StateIsFor,
                RequireName = Join(words, 2, baseEnd - 3),
                Seconds = trigger[baseEnd - 2].Number,
            };
        if (baseEnd >= 3 && Is(words, 0, "state") && Is(words, 1, "is"))
            return new TriggerDescriptor { Kind = TriggerKind.StateIs, RequireName = Join(words, 2, baseEnd) };

        // Dwell triggers (GTA2 gameplay trigger upgrade, dwell): `when me stays near <thing> [by
        // <dist>] for <s> seconds`, `when me stays away from <thing> [by <dist>] for <s> seconds`
        // and `when <condition> [stays true] for <s> seconds`. Read after the `state is` dwell,
        // which keeps its own kind, and before the generic near shapes.
        if (TryReadDwell(trigger, 0, baseEnd, out TriggerDescriptor dwell, out _, out _))
            return dwell ?? new TriggerDescriptor { Kind = TriggerKind.Unknown };

        int pIs = -1;
        for (int i = 2; i < baseEnd; i++)
        {
            if (Is(words, i, "is"))
            {
                pIs = i;
                break;
            }
        }
        if (pIs > 2 && Is(words, 0, "player") && trigger[1].Type == TokenType.Number && Is(words, baseEnd - 1, "pressed"))
            return new TriggerDescriptor { Kind = TriggerKind.PlayerPressed, PlayerId = (int)trigger[1].Number, RequireName = Join(words, 2, pIs) };
        if (pIs > 2 && Is(words, 0, "player") && trigger[1].Type == TokenType.Number && Is(words, baseEnd - 1, "held"))
            return new TriggerDescriptor { Kind = TriggerKind.PlayerHeld, PlayerId = (int)trigger[1].Number, RequireName = Join(words, 2, pIs) };

        // `when shoot is pressed` / `when turn left is held` (62f): an action name or alias from the
        // player input catalogue is a player action, not a UI button on an actor called "shoot".
        // Player 0 means "the sheet's own player slot", read when the trigger polls.
        if (baseEnd >= 3 && Is(words, baseEnd - 2, "is"))
        {
            string actionSubject = Join(words, 0, baseEnd - 2);
            bool actionPressed = Is(words, baseEnd - 1, "pressed");
            bool actionHeld = Is(words, baseEnd - 1, "held");
            if ((actionPressed || actionHeld) && !IsKeyName(actionSubject) &&
                PlayerInput.TryReadAction(actionSubject, out string actionName))
                return new TriggerDescriptor
                {
                    Kind = actionPressed ? TriggerKind.PlayerPressed : TriggerKind.PlayerHeld,
                    PlayerId = 0,
                    RequireName = actionName,
                };
        }

        // `when <thing> is pressed` / `when <thing> is released` — button edge triggers
        // (Task 32c-2). Read before the generic key shape below, but only when the subject is
        // NOT a key name: `when W is pressed` stays a key press. `me`/`my` mean this sheet's
        // own button. There is no held form: Misty exposes no pressed state to poll.
        if (baseEnd >= 3 && Is(words, baseEnd - 2, "is") &&
            (Is(words, baseEnd - 1, "pressed") || Is(words, baseEnd - 1, "released")))
        {
            string subject = Join(words, 0, baseEnd - 2);
            if (!IsKeyName(subject))
                return new TriggerDescriptor
                {
                    Kind = Is(words, baseEnd - 1, "pressed") ? TriggerKind.ButtonPressed : TriggerKind.ButtonReleased,
                    RequireName = subject,
                };
        }

        if (baseEnd >= 3 && Is(words, baseEnd - 2, "is"))
        {
            string edge = words[baseEnd - 1];
            if (edge == "pressed")
                return new TriggerDescriptor { Kind = TriggerKind.KeyPressed, Key = Join(words, 0, baseEnd - 2) };
            if (edge == "released")
                return new TriggerDescriptor { Kind = TriggerKind.KeyReleased, Key = Join(words, 0, baseEnd - 2) };
            if (edge == "held")
                return new TriggerDescriptor { Kind = TriggerKind.KeyHeld, Key = Join(words, 0, baseEnd - 2) };
        }

        // Task 32's UI-field edges (62b): `when <thing> text changes`, `text of <thing> changes`,
        // `when <thing> is focused`, `when <thing> loses focus`, `when <thing> submits`. Read
        // before the generic `<var> changes` shape, or "NameBox text" would be watched as a
        // variable nothing writes, and before the generic `is` shapes.
        if (baseEnd == 3 && Is(words, 1, "text") && Is(words, 2, "changes"))
            return new TriggerDescriptor { Kind = TriggerKind.TextChanged, RequireName = Join(words, 0, 1) };
        if (baseEnd == 4 && Is(words, 0, "text") && Is(words, 1, "of") && Is(words, 3, "changes"))
            return new TriggerDescriptor { Kind = TriggerKind.TextChanged, RequireName = Join(words, 2, 3) };
        if (baseEnd == 3 && Is(words, 1, "is") && Is(words, 2, "focused"))
            return new TriggerDescriptor { Kind = TriggerKind.FieldFocused, RequireName = Join(words, 0, 1) };
        if (baseEnd == 3 && Is(words, 1, "loses") && Is(words, 2, "focus"))
            return new TriggerDescriptor { Kind = TriggerKind.FieldLostFocus, RequireName = Join(words, 0, 1) };
        if (baseEnd == 2 && Is(words, 1, "submits"))
            return new TriggerDescriptor { Kind = TriggerKind.FieldSubmitted, RequireName = Join(words, 0, 1) };

        if (baseEnd >= 3 && Is(words, 0, "slider") && Is(words, baseEnd - 1, "changes"))
        {
            return new TriggerDescriptor
            {
                Kind = TriggerKind.SliderChanged,
                RequireName = Join(words, 1, baseEnd - 1),
            };
        }

        // `when any slot of grid <Thing> is clicked` — one block for every cell (wildcard
        // slice): Slot 0 matches any cell, and RunEvent still writes the clicked cell's
        // index as `my ClickedSlotIndex` for hold/move-by-value.
        if (baseEnd == 7 && Is(words, 0, "any") && Is(words, 1, "slot") &&
            Is(words, 2, "of") && Is(words, 3, "grid") && Is(words, 5, "is") && Is(words, 6, "clicked"))
        {
            return new TriggerDescriptor
            {
                Kind = TriggerKind.GridSlotClicked,
                Slot = 0,
                Grid = Join(words, 4, 5),
            };
        }

        if (baseEnd == 7 && Is(words, 0, "slot") && trigger[1].Type == TokenType.Number &&
            Is(words, 2, "of") && Is(words, 3, "grid") && Is(words, 5, "is") && Is(words, 6, "clicked"))
        {
            return new TriggerDescriptor
            {
                Kind = TriggerKind.GridSlotClicked,
                Slot = (int)trigger[1].Number,
                Grid = Join(words, 4, 5),
            };
        }

        // `when [any] slot <n> of grid <X> starts being dragged` (Task 68): the drag's pickup
        // edge. Slot 0 is the wildcard, like the click above.
        if (baseEnd == 8 &&
            ((Is(words, 0, "slot") && trigger[1].Type == TokenType.Number) ||
             (Is(words, 0, "any") && Is(words, 1, "slot"))) &&
            Is(words, 2, "of") && Is(words, 3, "grid") &&
            Is(words, 5, "starts") && Is(words, 6, "being") && Is(words, 7, "dragged"))
        {
            return new TriggerDescriptor
            {
                Kind = TriggerKind.SlotDragStarted,
                Slot = Is(words, 0, "any") ? 0 : (int)trigger[1].Number,
                Grid = Join(words, 4, 5),
            };
        }

        // `when [any] slot <n> of grid <X> is dropped on slot <m> of grid <Y>` (Task 68): the
        // drag's landing edge, naming the source and the destination cell.
        if (baseEnd == 13 &&
            ((Is(words, 0, "slot") && trigger[1].Type == TokenType.Number) ||
             (Is(words, 0, "any") && Is(words, 1, "slot"))) &&
            Is(words, 2, "of") && Is(words, 3, "grid") &&
            Is(words, 5, "is") && Is(words, 6, "dropped") && Is(words, 7, "on") &&
            Is(words, 8, "slot") && trigger[9].Type == TokenType.Number &&
            Is(words, 10, "of") && Is(words, 11, "grid"))
        {
            return new TriggerDescriptor
            {
                Kind = TriggerKind.SlotDropped,
                Slot = Is(words, 0, "any") ? 0 : (int)trigger[1].Number,
                Grid = Join(words, 4, 5),
                TargetSlot = (int)trigger[9].Number,
                TargetGrid = Join(words, 12, 13),
            };
        }

        // `when any slot of grid <X> is dropped` (Task 68): any source cell, any target cell.
        if (baseEnd == 7 && Is(words, 0, "any") && Is(words, 1, "slot") &&
            Is(words, 2, "of") && Is(words, 3, "grid") &&
            Is(words, 5, "is") && Is(words, 6, "dropped"))
        {
            return new TriggerDescriptor
            {
                Kind = TriggerKind.SlotDropped,
                Slot = 0,
                Grid = Join(words, 4, 5),
                TargetSlot = 0,
                TargetGrid = "",
            };
        }

        // `when row 2 of list QuestList is clicked` — the list sibling of the slot click (Task
        // 32c-3). Read beside the slot form, before the generic `is clicked` shape below.
        if (baseEnd == 7 && Is(words, 0, "row") && trigger[1].Type == TokenType.Number &&
            Is(words, 2, "of") && Is(words, 3, "list") && Is(words, 5, "is") && Is(words, 6, "clicked"))
        {
            return new TriggerDescriptor
            {
                Kind = TriggerKind.RowClicked,
                Row = (int)trigger[1].Number,
                List = Join(words, 4, 5),
            };
        }

        // `when wheel scrolls up` / `when wheel scrolls down` (62b). Read before the click shapes
        // so `wheel` is never a thing name.
        if (baseEnd == 3 && Is(words, 0, "wheel") && Is(words, 1, "scrolls"))
        {
            if (Is(words, 2, "up"))
                return new TriggerDescriptor { Kind = TriggerKind.WheelScrollUp };
            if (Is(words, 2, "down"))
                return new TriggerDescriptor { Kind = TriggerKind.WheelScrollDown };
        }

        // `when mouse moves` (input / session extras): polled from the pointer delta the
        // `mouse delta x|y` values read. Read before the click shapes so `mouse` is never a thing.
        if (baseEnd == 2 && Is(words, 0, "mouse") && Is(words, 1, "moves"))
            return new TriggerDescriptor { Kind = TriggerKind.MouseMoved };

        if (baseEnd == 3 && Is(words, 1, "is") && Is(words, 2, "clicked"))
        {
            if (Is(words, 0, "ground"))
                return new TriggerDescriptor { Kind = TriggerKind.GroundClicked };
            return new TriggerDescriptor { Kind = TriggerKind.Clicked, RequireName = Join(words, 0, 1) };
        }

        if (baseEnd == 3 && Is(words, 1, "is") && Is(words, 2, "right-clicked"))
            return new TriggerDescriptor { Kind = TriggerKind.RightClicked, RequireName = Join(words, 0, 1) };

        if (baseEnd == 3 && Is(words, 1, "is") && Is(words, 2, "double-clicked"))
            return new TriggerDescriptor { Kind = TriggerKind.DoubleClicked, RequireName = Join(words, 0, 1) };

        // `when <thing> is middle-clicked` (62b) — the third button, the sibling of the right
        // click above. Read before the generic shapes so `middle-clicked` is never a key.
        if (baseEnd == 3 && Is(words, 1, "is") && Is(words, 2, "middle-clicked"))
            return new TriggerDescriptor { Kind = TriggerKind.MiddleClicked, RequireName = Join(words, 0, 1) };

        if (baseEnd == 2 && Is(words, 0, "binding") && Is(words, 1, "changes"))
            return new TriggerDescriptor { Kind = TriggerKind.BindingsChanged };
        if (baseEnd == 2 && Is(words, 0, "bindings") && Is(words, 1, "change"))
            return new TriggerDescriptor { Kind = TriggerKind.BindingsChanged };

        if (baseEnd == 2 && Is(words, 0, "level") && (Is(words, 1, "complete") || Is(words, 1, "completes")))
            return new TriggerDescriptor { Kind = TriggerKind.LevelComplete };

        // `when skill learned "Fire Mastery"` / `when skills reset` / `when my skills reset`
        // (39b). Read before the generic shapes so `skill` is never a variable or a key.
        if (baseEnd == 3 && Is(words, 0, "skill") && Is(words, 1, "learned") && trigger[2].Type == TokenType.Str)
            return new TriggerDescriptor { Kind = TriggerKind.SkillLearned, RequireName = trigger[2].Text };
        if (baseEnd == 2 && Is(words, 0, "skills") && Is(words, 1, "reset"))
            return new TriggerDescriptor { Kind = TriggerKind.SkillsReset };
        if (baseEnd == 3 && Is(words, 0, "my") && Is(words, 1, "skills") && Is(words, 2, "reset"))
            return new TriggerDescriptor { Kind = TriggerKind.SkillsReset };

        // `when cast fails "Fireball"` / `when my cast fails "Fireball"` (38e) — pushed to the
        // caster's own sheet on a refusal. Read before the generic shapes so `cast` is never a key.
        if (baseEnd == 3 && Is(words, 0, "cast") && Is(words, 1, "fails") && trigger[2].Type == TokenType.Str)
            return new TriggerDescriptor { Kind = TriggerKind.CastFailed, RequireName = trigger[2].Text };
        if (baseEnd == 4 && Is(words, 0, "my") && Is(words, 1, "cast") && Is(words, 2, "fails") &&
            trigger[3].Type == TokenType.Str)
            return new TriggerDescriptor { Kind = TriggerKind.CastFailed, RequireName = trigger[3].Text };

        // `when "stim" is ready` / `when my "stim" is ready` (38d) — the expiry edge of a shared
        // named timer. Read before the generic `is` shapes so the quoted name is never a variable
        // and `ready` is never read as a key.
        if (baseEnd == 3 && trigger[0].Type == TokenType.Str && Is(words, 1, "is") && Is(words, 2, "ready"))
            return new TriggerDescriptor { Kind = TriggerKind.CooldownReady, RequireName = trigger[0].Text };
        if (baseEnd == 4 && Is(words, 0, "my") && trigger[1].Type == TokenType.Str &&
            Is(words, 2, "is") && Is(words, 3, "ready"))
            return new TriggerDescriptor { Kind = TriggerKind.CooldownReady, RequireName = trigger[1].Text };

        // `when reload completes` — the held weapon's reload timer ran out (Task 38b). Read
        // before the generic shapes so `reload` is never taken for a variable.
        if (baseEnd == 2 && Is(words, 0, "reload") && Is(words, 1, "completes"))
            return new TriggerDescriptor { Kind = TriggerKind.ReloadComplete };

        // ---- RTS fog of war (13.7e, Flax Triggers.cs:505) ----
        // `when area becomes revealed` / `when area becomes hidden` are the local player's vision
        // edges; `when <unit> enters fog` names the unit that just left that vision. Read before
        // the generic shapes so "area" and "fog" are never variables.
        if (baseEnd == 3 && Is(words, 0, "area") && Is(words, 1, "becomes") &&
            (Is(words, 2, "revealed") || Is(words, 2, "hidden")))
            return new TriggerDescriptor
            {
                Kind = Is(words, 2, "revealed") ? TriggerKind.AreaRevealed : TriggerKind.AreaHidden,
            };
        if (baseEnd >= 3 && Is(words, baseEnd - 2, "enters") && Is(words, baseEnd - 1, "fog"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.EntersFog,
                RequireName = Join(words, 0, baseEnd - 2),
            };

        // `when Barracks is placed` (13.7d's last piece, Flax Task 18 Part C) — the moment `place`
        // put a clone down. Read before the generic key shapes so `placed` is never a key, and
        // before the `is <value>` comparison so it is never a variable called `Barracks`.
        if (baseEnd >= 3 && Is(words, baseEnd - 2, "is") && Is(words, baseEnd - 1, "placed"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.BuildingPlaced,
                RequireName = Join(words, 0, baseEnd - 2),
            };

        // ---- RTS construction and production (13.7d) ----
        // `when construction completes` / `when Barracks construction completes`;
        // `when Barracks finishes training Marine`; `when Barracks starts producing Marine`;
        // `when production queue is empty` / `when Barracks production queue is empty`. Read
        // before the generic key shapes so "construction" and "production" are never keys.
        if (baseEnd >= 2 && Is(words, baseEnd - 2, "construction") && Is(words, baseEnd - 1, "completes"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.ConstructionCompleted,
                RequireName = Join(words, 0, baseEnd - 2),
            };
        if (baseEnd >= 4 && Is(words, baseEnd - 4, "production") && Is(words, baseEnd - 3, "queue") &&
            Is(words, baseEnd - 2, "is") && Is(words, baseEnd - 1, "empty"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.ProductionQueueEmpty,
                RequireName = Join(words, 0, baseEnd - 4),
            };
        int trainingEnds = IndexOf(words, "finishes");
        if (trainingEnds > 0 && trainingEnds + 2 < baseEnd && Is(words, trainingEnds + 1, "training"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.TrainingFinished,
                RequireName = Join(words, 0, trainingEnds),
                RequireUnit = Join(words, trainingEnds + 2, baseEnd),
            };
        // `when Barracks finishes researching "Stim Pack"` / `when research starts|finishes` /
        // `when research queue is empty` (13.7d research). Read with the training edges so
        // `researching` is never taken for a key.
        int researchFinishes = IndexOf(words, "finishes");
        if (researchFinishes > 0 && researchFinishes + 2 < baseEnd && Is(words, researchFinishes + 1, "researching"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.ResearchFinished,
                RequireName = Join(words, 0, researchFinishes),
                RequireUnit = Join(words, researchFinishes + 2, baseEnd),
            };
        int researchStarts = IndexOf(words, "starts");
        if (researchStarts > 0 && researchStarts + 2 < baseEnd && Is(words, researchStarts + 1, "researching"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.ResearchStarted,
                RequireName = Join(words, 0, researchStarts),
                RequireUnit = Join(words, researchStarts + 2, baseEnd),
            };
        if (baseEnd == 2 && Is(words, 0, "research") && (Is(words, 1, "starts") || Is(words, 1, "finishes")))
            return new TriggerDescriptor
            {
                Kind = Is(words, 1, "starts") ? TriggerKind.ResearchStarted : TriggerKind.ResearchFinished,
            };
        if (baseEnd >= 4 && Is(words, baseEnd - 4, "research") && Is(words, baseEnd - 3, "queue") &&
            Is(words, baseEnd - 2, "is") && Is(words, baseEnd - 1, "empty"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.ResearchQueueEmpty,
                RequireName = Join(words, 0, baseEnd - 4),
            };
        int trainingStarts = IndexOf(words, "starts");
        if (trainingStarts > 0 && trainingStarts + 2 < baseEnd &&
            (Is(words, trainingStarts + 1, "producing") || Is(words, trainingStarts + 1, "training")))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.TrainingStarted,
                RequireName = Join(words, 0, trainingStarts),
                RequireUnit = Join(words, trainingStarts + 2, baseEnd),
            };

        // Exit edges for contact, overlap and near (GTA2 gameplay trigger upgrade): the polled
        // falling edges of `touches`, `overlaps` and `near`, with the same reach rules as their
        // enter forms. A first tick only records the baseline.
        if (baseEnd == 4 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "touching") &&
            Is(words, 3, "wall"))
            return new TriggerDescriptor { Kind = TriggerKind.StopsTouching, RequireWall = true };
        if (baseEnd == 6 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "touching") &&
            Is(words, 3, "wall") && Is(words, 4, "by") && trigger[5].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StopsTouching,
                RequireWall = true,
                Distance = trigger[5].Number,
                HasDistance = true,
            };
        if (baseEnd == 5 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "touching") &&
            Is(words, 3, "any"))
            return new TriggerDescriptor { Kind = TriggerKind.StopsTouching, RequireTag = trigger[4].Text };
        if (baseEnd == 7 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "touching") &&
            Is(words, 3, "any") && Is(words, 5, "by") && trigger[6].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StopsTouching,
                RequireTag = trigger[4].Text,
                Distance = trigger[6].Number,
                HasDistance = true,
            };
        if (baseEnd == 4 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "touching"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StopsTouching,
                RequireName = trigger[3].Text,
                RequireMaterial = trigger[3].Text,
            };
        if (baseEnd == 6 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "touching") &&
            Is(words, 4, "by") && trigger[5].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StopsTouching,
                RequireName = trigger[3].Text,
                RequireMaterial = trigger[3].Text,
                Distance = trigger[5].Number,
                HasDistance = true,
            };
        if (baseEnd == 4 && Is(words, 0, "me") && Is(words, 1, "leaves") && Is(words, 2, "any"))
            return new TriggerDescriptor { Kind = TriggerKind.StopsTouching, RequireTag = trigger[3].Text };
        if (baseEnd == 6 && Is(words, 0, "me") && Is(words, 1, "leaves") && Is(words, 2, "any") &&
            Is(words, 4, "by") && trigger[5].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StopsTouching,
                RequireTag = trigger[3].Text,
                Distance = trigger[5].Number,
                HasDistance = true,
            };
        if (baseEnd == 4 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "overlapping"))
            return new TriggerDescriptor { Kind = TriggerKind.StopsOverlapping, RequireName = trigger[3].Text };
        if (baseEnd == 5 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "overlapping") &&
            Is(words, 3, "any"))
            return new TriggerDescriptor { Kind = TriggerKind.StopsOverlapping, RequireTag = trigger[4].Text };
        if (baseEnd == 6 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "overlapping") &&
            Is(words, 4, "by") && trigger[5].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StopsOverlapping,
                RequireName = trigger[3].Text,
                Distance = trigger[5].Number,
                HasDistance = true,
            };
        if (baseEnd == 7 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "overlapping") &&
            Is(words, 3, "any") && Is(words, 5, "by") && trigger[6].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.StopsOverlapping,
                RequireTag = trigger[4].Text,
                Distance = trigger[6].Number,
                HasDistance = true,
            };

        // `when other touches me` — the mirror of `when me touches <thing>` on a sheet that
        // belongs to the thing touched (a token pickup, a zone), as GTA_Token.events uses it:
        // polled like `touches`, fires once when any other actor comes into contact with this
        // actor, and hands the toucher along as `other`.
        if (baseEnd == 3 && Is(words, 0, "other") && Is(words, 1, "touches") && Is(words, 2, "me"))
            return new TriggerDescriptor { Kind = TriggerKind.OtherTouchesMe };

        // `when me touches <thing>` — the moment this actor comes into contact with an actor of
        // that name or a collider carrying that physics material (Flax's material contact; Misty
        // 0.5.4 exposes Collider.sharedPhysicMaterial). Contact is the same 0.5 m the
        // `me is touching` condition uses.
        // `when me touches wall` — a wall is not an actor, so it gets its own descriptor: Flax
        // keyed this off a physics material named "wall"; the port answers from the side probes
        // `me is touching wall` and `wall jump` already read, because not every wall carries one.
        // Checked before the plain thing form below, which would look for an actor called "wall".
        if (baseEnd == 3 && Is(words, 0, "me") && Is(words, 1, "touches") && Is(words, 2, "wall"))
            return new TriggerDescriptor { Kind = TriggerKind.Touches, RequireWall = true };
        // `when me touches wall by <d>` — how far from the body's own surface still counts. Without
        // it the reach is the event runtime's small default, which suits a projectile; a tank or a
        // swept probe can ask for more.
        if (baseEnd == 5 && Is(words, 0, "me") && Is(words, 1, "touches") && Is(words, 2, "wall") &&
            Is(words, 3, "by") && trigger[4].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.Touches,
                RequireWall = true,
                Distance = trigger[4].Number,
                HasDistance = true,
            };

        // `when me collides with <thing>` / `when me stops colliding with <thing>` (64b): the
        // physics-callback siblings of `touches` above. `touches` stays a distance poll (its
        // sheets keep their meaning); these are the enter/exit edges the engine's own contact
        // callbacks raise, pushed by `ColliderRelay`. `with any` takes every contact (empty
        // name); `with wall` takes wall-tagged geometry (see the matching rule).
        if (baseEnd >= 4 && Is(words, 0, "me") && Is(words, 1, "collides") && Is(words, 2, "with"))
            return ReadCollideContact(false, words, trigger, baseEnd);
        if (baseEnd >= 5 && Is(words, 0, "me") && Is(words, 1, "stops") && Is(words, 2, "colliding") && Is(words, 3, "with"))
            return ReadCollideContact(true, words, trigger, baseEnd);

        if (baseEnd == 3 && Is(words, 0, "me") && Is(words, 1, "touches"))
            return new TriggerDescriptor
            {
                Kind = TriggerKind.Touches,
                RequireName = trigger[2].Text,
                RequireMaterial = trigger[2].Text,
            };
        if (baseEnd == 5 && Is(words, 0, "me") && Is(words, 1, "touches") && Is(words, 3, "by") &&
            trigger[4].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.Touches,
                RequireName = trigger[2].Text,
                RequireMaterial = trigger[2].Text,
                Distance = trigger[4].Number,
                HasDistance = true,
            };

        // `when me overlaps <thing>` / `when me overlaps <thing> by <d>` (62b) — a polled
        // enter edge, not a physics contact (Flax `PollOverlaps`), so a sheet that asks both
        // `touches` and `overlaps` get the contact and the deeper coincidence separately.
        // `when me overlaps any <tag>` / `... by <d>` uses the same first-in / last-out contact
        // set rule as `enters trigger any <tag>`, polled over tagged actors within the 3-D reach.
        if (baseEnd == 3 && Is(words, 0, "me") && Is(words, 1, "overlaps"))
            return new TriggerDescriptor { Kind = TriggerKind.Overlaps, RequireName = trigger[2].Text };
        if (baseEnd == 4 && Is(words, 0, "me") && Is(words, 1, "overlaps") && Is(words, 2, "any"))
            return new TriggerDescriptor { Kind = TriggerKind.Overlaps, RequireTag = trigger[3].Text };
        if (baseEnd == 5 && Is(words, 0, "me") && Is(words, 1, "overlaps") && Is(words, 3, "by") &&
            trigger[4].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.Overlaps,
                RequireName = trigger[2].Text,
                Distance = trigger[4].Number,
                HasDistance = true,
            };
        if (baseEnd == 6 && Is(words, 0, "me") && Is(words, 1, "overlaps") && Is(words, 2, "any") &&
            Is(words, 4, "by") && trigger[5].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.Overlaps,
                RequireTag = trigger[3].Text,
                Distance = trigger[5].Number,
                HasDistance = true,
            };

        // `when me touches any <tag>` — any actor carrying that tag, so a bullet reacts to every
        // enemy instead of one hardcoded name (Task 38g). The plain `when me touches <material>`
        // form above reads a collider's physics material instead.
        if (baseEnd == 4 && Is(words, 0, "me") && Is(words, 1, "touches") && Is(words, 2, "any"))
            return new TriggerDescriptor { Kind = TriggerKind.Touches, RequireTag = trigger[3].Text };
        if (baseEnd == 6 && Is(words, 0, "me") && Is(words, 1, "touches") && Is(words, 2, "any") &&
            Is(words, 4, "by") && trigger[5].Type == TokenType.Number)
            return new TriggerDescriptor
            {
                Kind = TriggerKind.Touches,
                RequireTag = trigger[3].Text,
                Distance = trigger[5].Number,
                HasDistance = true,
            };

        if (baseEnd == 3 && Is(words, 0, "all") && Is(words, 1, "enemies") && Is(words, 2, "dead"))
            return new TriggerDescriptor { Kind = TriggerKind.AllEnemiesDead };

        if (baseEnd == 3 && Is(words, 0, "player") && trigger[1].Type == TokenType.Number && Is(words, 2, "joins"))
            return new TriggerDescriptor { Kind = TriggerKind.PlayerJoins, PlayerId = (int)trigger[1].Number };
        if (baseEnd == 3 && Is(words, 0, "player") && trigger[1].Type == TokenType.Number && Is(words, 2, "dies"))
            return new TriggerDescriptor { Kind = TriggerKind.PlayerDies, PlayerId = (int)trigger[1].Number };
        if (baseEnd == 3 && Is(words, 0, "player") && trigger[1].Type == TokenType.Number && Is(words, 2, "leaves"))
            return new TriggerDescriptor { Kind = TriggerKind.PlayerLeaves, PlayerId = (int)trigger[1].Number };
        if (baseEnd == 4 && Is(words, 0, "player") && trigger[1].Type == TokenType.Number && Is(words, 2, "score") && Is(words, 3, "changes"))
            return new TriggerDescriptor { Kind = TriggerKind.PlayerScoreChanges, PlayerId = (int)trigger[1].Number };
        // `when new high score` (round 2 §10.3): the `BestScore` global rose since last poll.
        if (baseEnd == 3 && Is(words, 0, "new") && Is(words, 1, "high") && Is(words, 2, "score"))
            return new TriggerDescriptor { Kind = TriggerKind.NewHighScore };
        if (baseEnd == 5 && Is(words, 0, "player") && trigger[1].Type == TokenType.Number && Is(words, 2, "kills") && Is(words, 3, "player") && trigger[4].Type == TokenType.Number)
            return new TriggerDescriptor { Kind = TriggerKind.PlayerKills, PlayerId = (int)trigger[1].Number, OtherPlayerId = (int)trigger[4].Number };
        if (baseEnd == 3 && Is(words, 0, "all") && Is(words, 1, "players") && Is(words, 2, "dead"))
            return new TriggerDescriptor { Kind = TriggerKind.AllPlayersDead };

        if (baseEnd == 3 && Is(words, 1, "is") && Is(words, 2, "hovered"))
            return new TriggerDescriptor { Kind = TriggerKind.Hovered, RequireName = Join(words, 0, 1) };

        if (baseEnd == 3 && trigger[0].Type == TokenType.Str && Is(words, 1, "is") && Is(words, 2, "done"))
            return new TriggerDescriptor { Kind = TriggerKind.SoundDone, RequireName = trigger[0].Text };

        if (baseEnd == 2 && Is(words, 0, "music") && Is(words, 1, "ends"))
            return new TriggerDescriptor { Kind = TriggerKind.MusicEnd };
        if (baseEnd == 3 && Is(words, 0, "music") && trigger[1].Type == TokenType.Str && Is(words, 2, "ends"))
            return new TriggerDescriptor { Kind = TriggerKind.MusicEnd, RequireName = trigger[1].Text };

        if (baseEnd == 3 && Is(words, 0, "particle") && trigger[1].Type == TokenType.Str && Is(words, 2, "ends"))
            return new TriggerDescriptor { Kind = TriggerKind.ParticleEnd, RequireName = trigger[1].Text };

        // `when anim "<name>" starts` / `... ends` / `... reaches <n>%` / `... hits "<marker>"` —
        // the clip edges a sheet times an attack against (Task 33). The name is a state in the
        // actor's Animator Controller. All four time a play from the `length` the sheet wrote
        // (and, for `hits`, the marker's percentage); none reads engine state, because Misty's
        // Animator exposes no state or length. Checked
        // before the generic `<var> changes` / `becomes` shapes so `anim` is never read as a
        // variable, and before the key `is` shape so a clip called "is" is not a key edge.
        if (baseEnd >= 3 && Is(words, 0, "anim") && trigger[1].Type == TokenType.Str)
        {
            string animName = trigger[1].Text;
            if (baseEnd == 3 && Is(words, 2, "starts"))
                return new TriggerDescriptor { Kind = TriggerKind.AnimStarts, RequireName = animName };
            if (baseEnd == 3 && Is(words, 2, "ends"))
                return new TriggerDescriptor { Kind = TriggerKind.AnimEnds, RequireName = animName };
            if (baseEnd == 4 && Is(words, 2, "reaches") && TryPercent(trigger[3].Text, out double percent))
                return new TriggerDescriptor { Kind = TriggerKind.AnimReaches, RequireName = animName, Threshold = percent };
            if (baseEnd == 4 && Is(words, 2, "hits") && trigger[3].Type == TokenType.Str)
                return new TriggerDescriptor { Kind = TriggerKind.AnimHits, RequireName = animName, Marker = trigger[3].Text };
        }

        // `when buff "<name>" starts` / `... ends` (38c) — the push goes only to the buffed
        // actor's sheet, so the buff name is all that is matched. Read before the generic
        // `<var> changes` / `becomes` shapes so `buff` is never taken for a variable.
        if (baseEnd == 3 && Is(words, 0, "buff") && trigger[1].Type == TokenType.Str &&
            (Is(words, 2, "starts") || Is(words, 2, "ends")))
            return new TriggerDescriptor
            {
                Kind = Is(words, 2, "starts") ? TriggerKind.BuffStarts : TriggerKind.BuffEnds,
                RequireName = trigger[1].Text,
            };

        // ---- The order queue's edges (13.7c-3) ----
        // `when order completes` answers every order; `when attack-move order completes` names one,
        // because the push `OrderManager` raises carries the order's canonical name. `when queued
        // order starts` is the promoted edge: the order that becomes current when the one before it
        // completes. Checked before the generic `<var> changes` / `becomes` shapes below, or `order`
        // would be watched as a variable nothing ever writes.
        if (baseEnd == 2 && Is(words, 0, "order") && Is(words, 1, "completes"))
            return new TriggerDescriptor { Kind = TriggerKind.OrderCompletes };
        if (baseEnd == 3 && Is(words, 1, "order") && Is(words, 2, "completes") &&
            !string.Equals(words[0], "queued", System.StringComparison.OrdinalIgnoreCase))
            return new TriggerDescriptor { Kind = TriggerKind.OrderCompletes, RequireName = Join(words, 0, 1) };
        if (baseEnd == 3 && Is(words, 0, "queued") && Is(words, 1, "order") && Is(words, 2, "starts"))
            return new TriggerDescriptor { Kind = TriggerKind.OrderStarts };

        if (baseEnd == 2 && Is(words, 0, "path") && Is(words, 1, "blocked"))
            return new TriggerDescriptor { Kind = TriggerKind.PathBlocked };

        if (baseEnd >= 2 && Is(words, 0, "text") && Is(words, baseEnd - 1, "finishes"))
        {
            string name = "";
            if (baseEnd >= 4 && Is(words, 1, "of"))
                name = Join(words, 2, baseEnd - 1);
            return new TriggerDescriptor { Kind = TriggerKind.TextFinishes, RequireName = name };
        }

        // `when me stops seeing Player [by <dist>]` — the falling edge of the same sight test the
        // `sees` branch below builds. Checked first because `stops seeing` is not the word `sees`;
        // a trigger that falls through to the end of this method fails the sheet at load.
        // `when me is seen by <thing> [by <dist>]` (GTA2 gameplay trigger upgrade): the
        // observer-side sight edge — <thing> sees this sheet's actor, and the observer rides
        // along as `other`. Read before the `sees` scan, which would otherwise take `is` as
        // the subject.
        if (baseEnd >= 5 && Is(words, 0, "me") && Is(words, 1, "is") && Is(words, 2, "seen") &&
            Is(words, 3, "by"))
        {
            int seenBy = -1;
            for (int i = 4; i < baseEnd; i++)
            {
                if (Is(words, i, "by"))
                {
                    seenBy = i;
                    break;
                }
            }
            int observerEnd = seenBy >= 0 ? seenBy : baseEnd;
            string observer = Join(words, 4, observerEnd);
            if (!string.IsNullOrEmpty(observer))
            {
                var seen = new TriggerDescriptor
                {
                    Kind = TriggerKind.SeenBy,
                    RequireName = observer,
                    Subject = "me",
                };
                ReadTriggerDistance(trigger, seenBy, baseEnd, seen);
                return seen;
            }
        }

        int stopsIndex = -1;
        for (int i = 1; i < baseEnd - 1; i++)
        {
            if (Is(words, i, "stops") && Is(words, i + 1, "seeing"))
            {
                stopsIndex = i;
                break;
            }
        }
        if (stopsIndex >= 1 && stopsIndex + 2 < baseEnd)
        {
            string subject = Join(words, 0, stopsIndex);
            int byIndex = -1;
            for (int i = stopsIndex + 2; i < baseEnd; i++)
            {
                if (Is(words, i, "by"))
                {
                    byIndex = i;
                    break;
                }
            }
            int thingEnd = byIndex >= 0 ? byIndex : baseEnd;
            var descriptor = new TriggerDescriptor
            {
                Kind = TriggerKind.StopsSeeing,
                RequireName = Join(words, stopsIndex + 2, thingEnd),
                Subject = string.IsNullOrEmpty(subject) ? "me" : subject,
            };
            ReadTriggerDistance(trigger, byIndex, baseEnd, descriptor);
            return descriptor;
        }

        int seesIndex = IndexOf(words, "sees");
        if (seesIndex >= 1)
        {
            string subject = Join(words, 0, seesIndex);
            int byIndex = -1;
            for (int i = seesIndex + 1; i < baseEnd; i++)
            {
                if (Is(words, i, "by"))
                {
                    byIndex = i;
                    break;
                }
            }
            int thingEnd = byIndex >= 0 ? byIndex : baseEnd;
            var descriptor = new TriggerDescriptor
            {
                Kind = TriggerKind.Sees,
                RequireName = Join(words, seesIndex + 1, thingEnd),
                Subject = string.IsNullOrEmpty(subject) ? "me" : subject,
            };
            ReadTriggerDistance(trigger, byIndex, baseEnd, descriptor);
            return descriptor;
        }

        int nearIndex = IndexOf(words, "near");
        // `when <subject> is no longer near <thing> [by <dist>]` — the exit edge of `is near`.
        if (nearIndex >= 3 && Is(words, nearIndex - 1, "longer") && Is(words, nearIndex - 2, "no") &&
            Is(words, nearIndex - 3, "is"))
        {
            string subject = Join(words, 0, nearIndex - 3);
            int byIndex = -1;
            for (int i = nearIndex + 1; i < baseEnd; i++)
            {
                if (Is(words, i, "by"))
                {
                    byIndex = i;
                    break;
                }
            }
            int thingEnd = byIndex >= 0 ? byIndex : baseEnd;
            var descriptor = new TriggerDescriptor
            {
                Kind = TriggerKind.NoLongerNear,
                RequireName = Join(words, nearIndex + 1, thingEnd),
                Subject = string.IsNullOrEmpty(subject) ? "me" : subject,
            };
            ReadTriggerDistance(trigger, byIndex, baseEnd, descriptor);
            return descriptor;
        }
        if (nearIndex >= 2 && Is(words, nearIndex - 1, "is"))
        {
            string subject = Join(words, 0, nearIndex - 1);
            int byIndex = -1;
            for (int i = nearIndex + 1; i < baseEnd; i++)
            {
                if (Is(words, i, "by"))
                {
                    byIndex = i;
                    break;
                }
            }
            int thingEnd = byIndex >= 0 ? byIndex : baseEnd;
            var descriptor = new TriggerDescriptor
            {
                Kind = TriggerKind.Near,
                RequireName = Join(words, nearIndex + 1, thingEnd),
                Subject = string.IsNullOrEmpty(subject) ? "me" : subject,
            };
            ReadTriggerDistance(trigger, byIndex, baseEnd, descriptor);
            return descriptor;
        }

        if (baseEnd == 2 && Is(words, 0, "choice") && Is(words, 1, "picked"))
            return new TriggerDescriptor { Kind = TriggerKind.MessageArrives, RequireName = ChoiceManager.PickedMessage };

        if (baseEnd == 2 && Is(words, 0, "dialogue") && Is(words, 1, "ends"))
            return new TriggerDescriptor { Kind = TriggerKind.DialogueEnds };

        // `when team "<name>" scores` (GTA2 gameplay trigger upgrade, team / faction relations):
        // polled rising edge of the `Team_<id>_Score` global. Read before the generic `when <var>
        // changes` shapes so `team` is never watched as a variable.
        if (baseEnd == 3 && Is(words, 0, "team") && trigger[1].Type == TokenType.Str && Is(words, 2, "scores"))
            return new TriggerDescriptor { Kind = TriggerKind.TeamScores, RequireName = trigger[1].Text };

        // `when objective "<id>" is completed` / `... is failed` and the `my` spelling (task 41,
        // Flax's `ObjectiveCompleted` / `ObjectiveFailed`). Read before the generic `is` shapes so
        // `objective` is never watched as a variable; the id matches ignoring case, spaces and
        // punctuation. `when all objectives are completed` is the success gate, with no id.
        int objectiveAt = Is(words, 0, "objective") ? 0 :
            (Is(words, 0, "my") && Is(words, 1, "objective") ? 1 : -1);
        if (objectiveAt >= 0 && baseEnd == objectiveAt + 4 &&
            trigger[objectiveAt + 1].Type == TokenType.Str && Is(words, objectiveAt + 2, "is"))
        {
            string edge = words[objectiveAt + 3];
            if (edge == "completed" || edge == "complete")
                return new TriggerDescriptor
                {
                    Kind = TriggerKind.ObjectiveCompleted,
                    RequireName = trigger[objectiveAt + 1].Text,
                };
            if (edge == "staged")
                return new TriggerDescriptor
                {
                    Kind = TriggerKind.ObjectiveStaged,
                    RequireName = trigger[objectiveAt + 1].Text,
                };
            if (edge == "failed" || edge == "fails")
                return new TriggerDescriptor
                {
                    Kind = TriggerKind.ObjectiveFailed,
                    RequireName = trigger[objectiveAt + 1].Text,
                };
        }
        if (baseEnd == 4 && Is(words, 0, "all") && Is(words, 1, "objectives") && Is(words, 2, "are") &&
            (Is(words, 3, "completed") || Is(words, 3, "complete")))
            return new TriggerDescriptor { Kind = TriggerKind.AllObjectivesCompleted };

        // `when game saves` / `when game loads` (40e): raised on every sheet after the work is
        // done, with the slot name on the signal.
        // `when game pauses` / `when game resumes` (input / session extras): polled on the
        // runtime's own `TimeScale`, the value `set time scale` writes. Read before the generic
        // shapes so `game` is never taken for a variable.
        if (baseEnd == 2 && Is(words, 0, "game") && Is(words, 1, "pauses"))
            return new TriggerDescriptor { Kind = TriggerKind.GamePauses };
        if (baseEnd == 2 && Is(words, 0, "game") && Is(words, 1, "resumes"))
            return new TriggerDescriptor { Kind = TriggerKind.GameResumes };
        if (baseEnd == 2 && Is(words, 0, "game") && Is(words, 1, "saves"))
            return new TriggerDescriptor { Kind = TriggerKind.GameSaves };
        if (baseEnd == 2 && Is(words, 0, "game") && Is(words, 1, "loads"))
            return new TriggerDescriptor { Kind = TriggerKind.GameLoads };

        if (baseEnd == 3 && Is(words, 0, "my") && Is(words, 1, "bag") && Is(words, 2, "changes"))
            return new TriggerDescriptor { Kind = TriggerKind.BagChanges };

        // `when resources change` / `when ResourcesChange` (13.7b) — before the generic
        // `<var> changes` shape, or "resources" would be watched as a variable nothing writes.
        if (baseEnd >= 2 && (Is(words, 0, "resources") || Is(words, 0, "resource")) &&
            (Is(words, baseEnd - 1, "change") || Is(words, baseEnd - 1, "changes")))
            return new TriggerDescriptor { Kind = TriggerKind.ResourceChanges };
        if (baseEnd == 1 && string.Equals(words[0], "ResourcesChange", System.StringComparison.OrdinalIgnoreCase))
            return new TriggerDescriptor { Kind = TriggerKind.ResourceChanges };

        // `when <var> rises above <bound>` / `falls below <bound>` / `crosses <bound>` (GTA2
        // gameplay trigger upgrade). Read before the generic changes/becomes shapes. The bound
        // is a live value expression or `<number>% of <denominator>`.
        if (TryReadThreshold(trigger, 0, baseEnd, out TriggerKind thresholdKind, out int thresholdStart,
                out int thresholdEnd, out ValueNode thresholdBound, out double thresholdLiteral,
                out string thresholdError))
        {
            if (thresholdError != null || thresholdBound == null)
                return new TriggerDescriptor { Kind = TriggerKind.Unknown };
            VariableValue variable = ReadVariable(trigger, thresholdStart, thresholdEnd);
            return new TriggerDescriptor
            {
                Kind = thresholdKind,
                WatchOwner = variable.Owner,
                WatchName = variable.Name,
                WatchTarget = thresholdBound,
                Threshold = thresholdLiteral,
            };
        }

        if (baseEnd >= 2 && Is(words, baseEnd - 1, "changes"))
        {
            VariableValue variable = ReadVariable(trigger, 0, baseEnd - 1);
            return new TriggerDescriptor
            {
                Kind = TriggerKind.VarChanges,
                WatchOwner = variable.Owner,
                WatchName = variable.Name,
            };
        }

        // `when <var> becomes not <value>` (62b, Flax `WatchBecomesNot`) — the mirror edge. Read
        // before the plain `becomes` shape below, or `not` would be taken as the target value.
        if (baseEnd >= 4 && Is(words, baseEnd - 3, "becomes") && Is(words, baseEnd - 2, "not"))
        {
            VariableValue variable = ReadVariable(trigger, 0, baseEnd - 3);
            ValueNode target = ReadValue(trigger, baseEnd - 1);
            return new TriggerDescriptor
            {
                Kind = TriggerKind.VarBecomesNot,
                WatchOwner = variable.Owner,
                WatchName = variable.Name,
                WatchTarget = target,
                Threshold = target is NumberValue number ? number.Value : 0,
            };
        }

        if (baseEnd >= 3 && Is(words, baseEnd - 2, "becomes"))
        {
            VariableValue variable = ReadVariable(trigger, 0, baseEnd - 2);
            ValueNode target = ReadValue(trigger, baseEnd - 1);
            return new TriggerDescriptor
            {
                Kind = TriggerKind.VarBecomes,
                WatchOwner = variable.Owner,
                WatchName = variable.Name,
                WatchTarget = target,
                Threshold = target is NumberValue number ? number.Value : 0,
            };
        }

        // ---- Trigger-volume edges (optimization 1) ----
        // `when me enters trigger <thing>` / `when me enters trigger any <tag>` and the `exits`
        // pair: pushed by `ColliderRelay` from the engine's trigger callbacks. Checked before the
        // vehicle forms below, which take any `when me enters <words>`. The named form matches an
        // actor name or a collider physics material, the tag form matches Misty's tag field.
        if (baseEnd >= 4 && Is(words, 0, "me") && Is(words, 1, "enters") && Is(words, 2, "trigger"))
            return ReadTriggerContact(true, words, trigger, baseEnd);
        if (baseEnd >= 4 && Is(words, 0, "me") && Is(words, 1, "exits") && Is(words, 2, "trigger"))
            return ReadTriggerContact(false, words, trigger, baseEnd);

        // ---- Vehicle occupancy (GTA2 gameplay trigger upgrade, item 7) ----
        // `when me enters vehicle` / `when me enters <thing>` and the `exits` pair: pushes raised
        // by `enter <thing>` / `exit vehicle`. `vehicle` (or `me` / `my`) takes any vehicle.
        if (baseEnd >= 3 && Is(words, 0, "me") && Is(words, 1, "enters"))
        {
            string entered = Join(words, 2, baseEnd);
            bool anyEntered = string.Equals(entered, "vehicle", System.StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(entered, "me", System.StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(entered, "my", System.StringComparison.OrdinalIgnoreCase);
            return new TriggerDescriptor
            {
                Kind = TriggerKind.EntersVehicle,
                RequireName = anyEntered ? "" : entered,
            };
        }
        if (baseEnd >= 3 && Is(words, 0, "me") && Is(words, 1, "exits"))
        {
            string exited = Join(words, 2, baseEnd);
            bool anyExited = string.Equals(exited, "vehicle", System.StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(exited, "me", System.StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(exited, "my", System.StringComparison.OrdinalIgnoreCase);
            return new TriggerDescriptor
            {
                Kind = TriggerKind.ExitsVehicle,
                RequireName = anyExited ? "" : exited,
            };
        }
        // `when my vehicle is destroyed` — the occupant's poll edge; read before the generic
        // `<thing> is destroyed` shape, which would take "my vehicle" for an actor name.
        if (baseEnd == 4 && Is(words, 0, "my") && Is(words, 1, "vehicle") &&
            Is(words, 2, "is") && Is(words, 3, "destroyed"))
            return new TriggerDescriptor { Kind = TriggerKind.VehicleDestroyed };
        // `when driver is <actor>` — polled on the vehicle's own sheet.
        if (baseEnd >= 3 && Is(words, 0, "driver") && Is(words, 1, "is"))
            return new TriggerDescriptor { Kind = TriggerKind.DriverIs, RequireName = Join(words, 2, baseEnd) };

        // `when <building> lifts off` / `when <building> lands` (62b, Flax `LiftOff` / `Lands`):
        // pushed by the two verbs, named by the building template, or `me` for the acting sheet.
        if (baseEnd == 3 && Is(words, 1, "lifts") && Is(words, 2, "off"))
            return new TriggerDescriptor { Kind = TriggerKind.LiftOff, RequireName = Join(words, 0, 1) };
        if (baseEnd == 2 && Is(words, 1, "lands"))
            return new TriggerDescriptor { Kind = TriggerKind.Lands, RequireName = Join(words, 0, 1) };

        // `when <building> is destroyed` (62b, Flax `BuildingDestroyed`): raised when a building's
        // health reaches 0; `cancel build` stays silent, so the two are different edges.
        if (baseEnd == 3 && Is(words, 1, "is") && Is(words, 2, "destroyed"))
            return new TriggerDescriptor { Kind = TriggerKind.BuildingDestroyed, RequireName = Join(words, 0, 1) };

        // `when <thing> is destroyed` for a multiword actor name (64c): the single-word shape
        // above is the building push (and the `destroy` verb now raises that same push for any
        // actor), so the generic poll edge covers the names the push shape cannot spell.
        if (baseEnd >= 4 && Is(words, baseEnd - 2, "is") && Is(words, baseEnd - 1, "destroyed"))
            return new TriggerDescriptor { Kind = TriggerKind.ThingDestroyed, RequireName = Join(words, 0, baseEnd - 2) };

        // `when all <thing> are gone` / `when no <thing> is left` (64c): one poll edge — the
        // count of actors with that name (numbered clones included) reaching zero.
        if (baseEnd >= 4 && Is(words, 0, "all") && Is(words, baseEnd - 2, "are") && Is(words, baseEnd - 1, "gone"))
            return new TriggerDescriptor { Kind = TriggerKind.AllGone, RequireName = Join(words, 1, baseEnd - 2) };
        if (baseEnd >= 4 && Is(words, 0, "no") && Is(words, baseEnd - 2, "is") && Is(words, baseEnd - 1, "left"))
            return new TriggerDescriptor { Kind = TriggerKind.AllGone, RequireName = Join(words, 1, baseEnd - 2) };

        return new TriggerDescriptor { Kind = TriggerKind.Unknown };
    }

    /// <summary>True when <paramref name="name"/> is a key the input scan can poll (W, Space,
    /// 1/D1, Mouse 0, ...), so `&lt;name&gt; is pressed` stays a key press rather than a button
    /// press (Task 32c-2; Flax's IsKeyName over its scan list, here the port's KeyNames).</summary>
    private static bool IsKeyName(string name)
    {
        return KeyNames.TryNormalize(name, out _);
    }

    /// <summary>Reads the trigger-volume forms after `me enters trigger` / `me exits trigger`:
    /// `any &lt;tag&gt;` is the tagged form, `any` alone takes every trigger, and anything else is
    /// an actor name (also matched against a collider physics material, like `touches`).</summary>
    private static TriggerDescriptor ReadTriggerContact(bool entered, string[] words, List<Token> trigger, int baseEnd)
    {
        TriggerKind kind = entered ? TriggerKind.EntersTrigger : TriggerKind.ExitsTrigger;
        if (baseEnd >= 5 && Is(words, 3, "any"))
            return new TriggerDescriptor { Kind = kind, RequireTag = trigger[4].Text };
        string thing = Join(words, 3, baseEnd);
        if (string.Equals(thing, "any", System.StringComparison.OrdinalIgnoreCase))
            return new TriggerDescriptor { Kind = kind };
        return new TriggerDescriptor { Kind = kind, RequireName = thing, RequireMaterial = thing };
    }

    /// <summary>Reads the forms after `me collides with` / `me stops colliding with`: `any` alone
    /// takes every solid contact, `any &lt;tag&gt;` matches the other actor's tag, and anything
    /// else is an actor name (also matched against a collider physics material, like `touches`).
    /// `wall` matches the wall tag or an actor named that (see <see cref="EventRuntime.ContactMatches"/>).</summary>
    private static TriggerDescriptor ReadCollideContact(bool stop, string[] words, List<Token> trigger, int baseEnd)
    {
        int with = stop ? 3 : 2;
        TriggerKind kind = stop ? TriggerKind.StopsColliding : TriggerKind.Collides;
        int thingFrom = with + 1;
        if (baseEnd >= thingFrom + 2 && Is(words, thingFrom, "any"))
            return new TriggerDescriptor { Kind = kind, RequireTag = trigger[thingFrom + 1].Text };
        string thing = Join(words, thingFrom, baseEnd);
        if (string.Equals(thing, "any", System.StringComparison.OrdinalIgnoreCase))
            return new TriggerDescriptor { Kind = kind };
        return new TriggerDescriptor { Kind = kind, RequireName = thing, RequireMaterial = thing };
    }

    private static string Join(string[] words, int from, int toExclusive)
    {
        var parts = new List<string>();
        for (int i = from; i < toExclusive; i++)
            parts.Add(words[i]);
        return string.Join(" ", parts);
    }

    /// <summary>Reads a `60%` word token (the lexer keeps the percent sign) as the number 60.</summary>
    private static bool TryPercent(string text, out double percent)
    {
        percent = 0;
        if (string.IsNullOrEmpty(text) || !text.EndsWith("%", System.StringComparison.Ordinal))
            return false;
        return double.TryParse(text.Substring(0, text.Length - 1),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out percent);
    }
}