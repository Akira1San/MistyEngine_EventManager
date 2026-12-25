using System;
using System.Collections.Generic;
using Game;
using Misty;

public enum ConditionKind
{
    Unknown,
    Equal,
    NotEqual,
    Higher,
    Lower,
    ThingExists,
    ThingMissing,
    Chance,
    KeyHeld,
    KeyPressed,
    Moving,
    OnGround,
    HasTag,
    /// <summary>`[my] &lt;table&gt; has key &lt;key&gt;` — one key of a keyed table is set
    /// (GTA2 language upgrade 1). `does not have key` is the negation.</summary>
    TableHasKey,
    Near,
    Above,
    Touching,
    InRange,
    BagHas,
    BagRoom,
    Hears,
    Capturing,
    /// <summary>`save slot exists "&lt;slot&gt;"` (40e) — a file on disk, not an actor.
    SaveSlotExists,
    PlayerNear,
    PlayerPressed,
    PlayerHeld,
    Airborne,
    TouchingWall,
    Crouched,
    Sprinting,
    Climbing,
    Wandering,
    Still,
    WeaponIs,
    AmmoIs,
    Reloading,
    /// <summary>`me is land` / `me is air` / `me is sea` — the actor's own unit type.</summary>
    UnitIs,
    /// <summary>`target is air` / `target is ground` — the type of the actor this one engages.</summary>
    TargetIs,
    /// <summary>`me can attack other` / `me can attack air` — the matchup table.</summary>
    CanAttack,
    /// <summary>`me is selected` / `&lt;thing&gt; is selected` / `... is not selected` (13.7a).</summary>
    Selected,
    /// <summary>`selection count is &lt;n&gt;` — how many actors are selected.</summary>
    SelectionCountIs,
    /// <summary>`my control group &lt;n&gt; is assigned` — the group holds at least one actor.</summary>
    ControlGroupAssigned,
    /// <summary>`selection is all units` / `... all buildings` / `... all Marine` — the card test.</summary>
    SelectionShape,
    /// <summary>`my selected kind is Marine` / `my selected unit is Marine` / `my selected
    /// building is Barracks` — the written kind compared to the selection's (13.7a part C).</summary>
    SelectionKindIs,
    /// <summary>`can afford &lt;building&gt;` — every `<Building>&lt;Resource&gt;Cost` global is
    /// covered by the stockpile, supply included (13.7b).</summary>
    CanAfford,
    /// <summary>`enough Minerals for &lt;building&gt;` — one declared resource against that
    /// building's cost (13.7b).</summary>
    EnoughFor,
    /// <summary>`me is hidden` — no other player can see this actor (13.7e).</summary>
    IsHidden,
    /// <summary>`me is visible to enemy` — at least one other player can see this actor (13.7e).</summary>
    IsVisibleToEnemy,
    /// <summary>`can train &lt;unit&gt;` — the acting building's player bank already covers the
    /// unit's declared cost, which is the answer `train` charges with (13.7d).</summary>
    CanTrainUnit,
    /// <summary>`queue has room` — the acting building's training queue is below its cap
    /// (13.7d), the other half of a card's Train button gate.</summary>
    QueueHasRoom,
    /// <summary>`can research "&lt;name&gt;"` — the acting building could start that upgrade right
    /// now, which is the answer `research` refuses with (13.7d).</summary>
    CanResearchUpgrade,
    /// <summary>`my "&lt;name&gt;" is ready` / `... is not ready` — a shared named timer has run
    /// out, or was never started (38d).</summary>
    CooldownReady,
    /// <summary>`my "&lt;skill&gt;" is learned` — the node is at level 1 or more (39a).</summary>
    SkillLearned,
    /// <summary>`my "&lt;skill&gt;" is maxed` — the node sits at its `MaxLevel` (39a).</summary>
    SkillMaxed,
    /// <summary>`my aim is a unit` / `... is not a unit` (38a) — the last `aim` pick was a unit
    /// rather than bare ground.</summary>
    AimIsUnit,
    /// <summary>`particle "&lt;name&gt;" is playing` (62c) — that named ParticleSystem is live on the
    /// acting actor, or on a scene actor of that name. Same find `play particle` uses, so the
    /// word a sheet starts and the word it reads name one system.</summary>
    ParticlePlaying,
    /// <summary>`&lt;building&gt; is under construction` (62c) — the construction layer holds progress
    /// for it and that progress is below complete.</summary>
    UnderConstruction,
    /// <summary>`me is idle` / `&lt;building&gt; is idle` (62c) — its training queue holds no order.</summary>
    ProductionIdle,
    /// <summary>`me is producing` (62c) — its training queue holds an order.</summary>
    ProductionProducing,
    /// <summary>`me has build queue` (62c) — this building has held a training queue.</summary>
    HasBuildQueue,
    /// <summary>`player &lt;n&gt; exists` (62c) — player slot n has a live body, the same slot
    /// `send message … to player n` resolves.</summary>
    PlayerExists,
    /// <summary>`player &lt;n&gt; has tag "…"` (62c) — that slot's body carries the tag.</summary>
    PlayerHasTag,
    /// <summary>`all players dead` (62c) — every joined player slot is dead, and at least one
    /// joined. The state behind the `when all players dead` edge.</summary>
    AllPlayersDead,
    /// <summary>`me is melee` / `me is ranged` (62c) — the attack type `my attack type` names,
    /// the same read the range default uses.</summary>
    AttackTypeIs,
    /// <summary>`my type is &lt;name&gt;` (62c) — the type `enemy type` gave this actor.</summary>
    MyTypeIs,
    /// <summary>`text of &lt;thing&gt; is &lt;value&gt;` (62c) — a label's text, else an Input Field's.</summary>
    TextIs,
    /// <summary>`progress of &lt;thing&gt; is &lt;value&gt;` (62c) — the filled Image's fill amount (0–1).</summary>
    ProgressIs,
    /// <summary>`slider &lt;thing&gt; is &lt;value&gt;` (62c) — the Slider's own value (0–100).</summary>
    SliderIs,
    /// <summary>`&lt;thing&gt; is disabled` (62c) — its Button is not interactable, and a missing
    /// Button reads as disabled, as Flax's world did.</summary>
    ButtonDisabled,
    /// <summary>`&lt;thing&gt; is focused` (62c) — the thing holds the UI selection.</summary>
    Focused,
    /// <summary>`&lt;thing&gt; is pressed` (62c) — the button's one-frame down state.</summary>
    ButtonPressed,
    /// <summary>`&lt;thing&gt; is released` (62c) — the frame after that click.</summary>
    ButtonReleased,
    /// <summary>`&lt;actor&gt; anim "&lt;name&gt;" is &lt;value&gt;` (58b) — a controller parameter read by
    /// name, the same parameter `set anim …` writes.</summary>
    AnimIs,
    /// <summary>`me sees &lt;thing&gt; [by &lt;dist&gt;]` — the distance plus line-of-sight test the
    /// `when me sees` trigger watches, asked as a state instead of an edge, so a state machine
    /// can branch on sight inside an `if`. `me does not see &lt;thing&gt;` is the negation.
    /// Port-added 2026-12-13: Flax had the trigger and `me is visible to enemy` (fog only),
    /// never a "does this actor see that one" condition.</summary>
    Sees,
    /// <summary>`cell &lt;x&gt;,&lt;z&gt; is occupied [by &lt;thing|any&gt;]` / `cell &lt;x&gt;,&lt;z&gt; is free`
    /// (Task 65.1) — a grid-cell occupancy query; `is free` is the negated form.
    CellOccupied,
    /// <summary>`me fits [at cell &lt;x&gt;,&lt;z&gt;]` (Task 65.3) — footprint trial of this actor
    /// and its parented children against the world grid occupancy; `me does not fit …` is
    /// the negation.</summary>
    Fits,
    /// <summary>`me is touching any &lt;tag&gt;` / `&lt;subject&gt; is touching any &lt;tag&gt;` — any actor
    /// carrying the tag is in contact, the condition half of `when me touches any &lt;tag&gt;`.
    /// `me is not touching any &lt;tag&gt;` is the negation; `by &lt;dist&gt;` overrides the 0.5 m reach.</summary>
    TouchingAny,
    /// <summary>`A or B`, `A and B`, `(A or B) and C` — a grouped condition (GTA2 language upgrade 2).
    /// The parts live in <see cref="ConditionNode.Children"/>; <see cref="ConditionNode.IsAny"/> picks `or` over `and`.</summary>
    Group,
    /// <summary>`me is in shadow` (GTA2 gameplay trigger upgrade) — the actor stands inside a
    /// tagged shadow zone, or its `my InShadow` is more than 0.</summary>
    InShadow,
    /// <summary>`me is in light` — the actor is not in shadow; `me is not in light` inverts it.</summary>
    InLight,
    /// <summary>`me is in vehicle` (GTA2 gameplay trigger upgrade, item 7) — the actor is an
    /// occupant (driver or passenger) of a vehicle.</summary>
    InVehicle,
    /// <summary>`me is driving` — the actor is the driver of the vehicle it is in.</summary>
    Driving,
    /// <summary>`&lt;subject&gt; is behind &lt;thing&gt;` (GTA2 gameplay trigger upgrade, facing /
    /// relative geometry) — the subject lies in the back half-space of the target's facing on the
    /// ground plane. `is not behind` and `unless` negate it.</summary>
    Behind,
    /// <summary>`&lt;subject&gt; is in front of &lt;thing&gt;` — the subject lies in the forward
    /// half-space of the target's facing on the ground plane.</summary>
    InFrontOf,
    /// <summary>`&lt;subject&gt; is facing &lt;thing&gt;` — the subject's own forward points at
    /// the target (the target lies in the subject's forward half-space).</summary>
    Facing,
    /// <summary>`&lt;subject&gt; is facing away from &lt;thing&gt;` — the subject's own forward
    /// points away from the target (the target lies in the subject's back half-space).</summary>
    FacingAway,
    /// <summary>`[my] objective "&lt;id&gt;" is [not] pending|completed|failed` (GTA2 gameplay
    /// trigger upgrade, objective sugar): reads the same `Objective_&lt;id&gt;_State` global the
    /// objective words write (0 pending, 1 complete, 2 failed). An objective nobody staged reads
    /// false for all three states.</summary>
    ObjectiveState,
    /// <summary>`&lt;subject&gt; is allied with &lt;thing&gt;` (GTA2 gameplay trigger upgrade, team /
    /// faction relations): both actors carry a `my Team` local and the teams are the same
    /// ignoring case, spaces and punctuation. `is not allied with` negates it; an actor with no
    /// team, or a missing target, reads false.</summary>
    Allied,
    /// <summary>`&lt;subject&gt; is hostile to &lt;thing&gt;` — both actors carry a `my Team` local and
    /// the teams differ. `is not hostile to` negates it; an actor with no team reads false.</summary>
    Hostile,
    /// <summary>`player &lt;n&gt; is on team "&lt;name&gt;"` — slot n has a body whose `my Team` local
    /// is that team. `is not on team` negates it; a slot with no body reads false.</summary>
    PlayerOnTeam,
}

public class ConditionNode
{
    public ConditionKind Kind = ConditionKind.Unknown;
        public VariableValue Target = new VariableValue();
    public ValueNode Right = new NumberValue();
    /// <summary>For a comparison whose left side is not a fixed variable name —
    /// `get variable named my StatName is higher than 3` (GTA2 language upgrade 8). When set,
    /// <see cref="Compare"/> reads this instead of <see cref="Target"/>.</summary>
    public ValueNode LeftValue;
    public string Thing = "";
    public double Percent;
    public string Key = "";
    public string Tag = "";
    public string Subject = "me";
    public double Distance;
    public bool HasDistance;
    public int PlayerId;
    /// <summary>The control group number a selection condition asks about (13.7a).</summary>
    public int Group = -1;
    /// <summary>The declared resource `enough Minerals for Barracks` prices (13.7b).</summary>
    public string Resource = "";
    public bool Negated;
    /// <summary>`cell &lt;x&gt;,&lt;z&gt; is occupied|free` (Task 65.1): the cell's two value
    /// reads; the optional `by &lt;thing&gt;` filter rides in <see cref="Thing"/> (empty = any).</summary>
    public ValueNode CellX = new NumberValue();
    public ValueNode CellZ = new NumberValue();
    /// <summary>`me fits at cell &lt;x&gt;,&lt;z&gt;` (Task 65.3): true when the condition names a
    /// target cell; false tests the piece where it stands.</summary>
    public bool HasTargetCell;
    /// <summary>For <see cref="ConditionKind.Group"/> (GTA2 language upgrade 2): the `or` terms or
    /// `and` parts in written order. Null for an ordinary leaf condition.</summary>
    public List<ConditionNode> Children;
    /// <summary>For a group: true for `or` (any part true), false for `and` (all parts true).</summary>
    public bool IsAny;
}

public static class Conditions
{
    private static string Join(List<Token> words, int from, int toExclusive)
    {
        var parts = new List<string>();
        for (int i = from; i < toExclusive; i++)
            parts.Add(words[i].Text);
        return string.Join(" ", parts);
    }

    /// <summary>
    /// The state words that answer `me is &lt;state&gt;` without naming a variable — the shapes a sheet
    /// reads about its own body. Shared by the positive and the negated form, so `me is not
    /// climbing` can never disagree with `me is climbing`.
    /// </summary>
    private static ConditionKind StateKind(List<Token> words, int from, int toExclusive)
    {
        int count = toExclusive - from;
        if (count == 1)
        {
            switch (words[from].Text)
            {
                case "moving": return ConditionKind.Moving;
                case "airborne": return ConditionKind.Airborne;
                case "crouched": return ConditionKind.Crouched;
                case "sprinting": return ConditionKind.Sprinting;
                case "climbing": return ConditionKind.Climbing;
                case "wandering": return ConditionKind.Wandering;
                case "still": return ConditionKind.Still;
                case "reloading": return ConditionKind.Reloading;
                case "hidden": return ConditionKind.IsHidden;
                case "driving": return ConditionKind.Driving;
                default: return ConditionKind.Unknown;
            }
        }
        if (count == 2 && words[from].Text == "on" && words[from + 1].Text == "ground")
            return ConditionKind.OnGround;
        if (count == 2 && words[from].Text == "touching" && words[from + 1].Text == "wall")
            return ConditionKind.TouchingWall;
        if (count == 3 && words[from].Text == "visible" && words[from + 1].Text == "to" &&
            words[from + 2].Text == "enemy")
            return ConditionKind.IsVisibleToEnemy;
        if (count == 2 && words[from].Text == "in" && words[from + 1].Text == "shadow")
            return ConditionKind.InShadow;
        if (count == 2 && words[from].Text == "in" && words[from + 1].Text == "light")
            return ConditionKind.InLight;
        if (count == 2 && words[from].Text == "in" && words[from + 1].Text == "vehicle")
            return ConditionKind.InVehicle;
        return ConditionKind.Unknown;
    }

    private static VariableValue ReadVariable(List<Token> words, int from, int toExclusive)
    {
        var variable = new VariableValue();
        int i = from;
        if (i < toExclusive && (words[i].Text == "my" || words[i].Text == "me"))
        {
            variable.Owner = "my";
            i++;
        }
        else if (i < toExclusive && words[i].Text == "global")
        {
            variable.Owner = "global";
            i++;
        }
        // The name is every word up to `is` / `has`, not just the first: this language's RTS
        // mirrors are multi-word (`current order`, `order target`, `rally target`, `build
        // progress`), and reading only `build` compared an unrelated local, so a documented
        // condition could never be true. One word is unchanged (`health`, `Health`).
        if (i < toExclusive)
            variable.Name = Join(words, i, toExclusive);
        return variable;
    }

    /// <summary>The index of a word, or -1. Used by the UI shapes, which read a name and a value
    /// on either side of `is`.</summary>
    private static int FindToken(List<Token> words, string text, int from, int toExclusive)
    {
        for (int i = from; i < toExclusive; i++)
            if (words[i].Text == text)
                return i;
        return -1;
    }

    /// <summary>A comparison word, which means the line is not the `is &lt;value&gt;` UI shape.</summary>
    private static bool IsComparisonWord(string text)
    {
        return text == "higher" || text == "lower" || text == "greater" || text == "less";
    }

    /// <summary>One value with an optional arithmetic tail (round 2 §9.3 remainder):
    /// `my MaxHealth / 2` folds into an <see cref="ExpressionValue"/> the way a `set` line
    /// does. Splitting on the operator tokens first keeps multiword variable names intact
    /// inside each segment; without operators this is exactly <see cref="ReadValue"/>.</summary>
    private static ValueNode ReadExpression(List<Token> words, int from, int toExclusive)
    {
        var parts = new List<ValueNode>();
        var ops = new List<char>();
        int segmentStart = from;
        int depth = 0;
        for (int i = from; i <= toExclusive; i++)
        {
            // Operators inside a helper call's parentheses belong to that call:
            // `atan2(my dz, my dx * 2)` stays one segment.
            if (i < toExclusive && words[i].Type == TokenType.Word &&
                (words[i].Text == "(" || words[i].Text == ")"))
            {
                depth += words[i].Text == "(" ? 1 : -1;
                if (depth < 0)
                    depth = 0;
            }
            bool atOp = i < toExclusive && depth == 0 && words[i].Type == TokenType.Word &&
                        words[i].Text.Length == 1 && "+-*/".IndexOf(words[i].Text[0]) >= 0;
            if (i == toExclusive || atOp)
            {
                if (i > segmentStart)
                {
                    var segment = words.GetRange(segmentStart, i - segmentStart);
                    parts.Add(ReadValue(segment, 0, segment.Count));
                }
                if (atOp)
                    ops.Add(words[i].Text[0]);
                segmentStart = i + 1;
            }
        }
        if (ops.Count == 0)
            return parts.Count > 0 ? parts[0] : new NumberValue();
        return new ExpressionValue { Parts = parts, Ops = ops };
    }

    private static ValueNode ReadValue(List<Token> words, int from)
    {
        return ReadValue(words, from, words.Count);
    }

    private static ValueNode ReadValue(List<Token> words, int from, int toExclusive)
    {
        if (from >= toExclusive)
            return new NumberValue();
        Token t = words[from];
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
            if (DynamicNames.TryReadPrefix(words, ref namedFrom, toExclusive, out string namedOwner))
            {
                ValueNode namedName = namedFrom < toExclusive
                    ? ReadValue(words, namedFrom, toExclusive)
                    : new TextValue();
                return new VariableNamedValue { Line = t.Line, Owner = namedOwner, Name = namedName };
            }
            if (TableValues.TryParseRandomKey(words, from, toExclusive, out RandomTableKeyValue randomKeyNode,
                    out int randomKeyNext, out _) && randomKeyNext == toExclusive)
                return randomKeyNode;
            if (TableValues.TryParseKeyRead(words, from, toExclusive, out TableKeyValue tableKeyNode,
                    out int tableKeyNext, out _) && tableKeyNext == toExclusive)
                return tableKeyNode;
        }
        // `random from "a, b"` / `random row in "<table>" [weighted by "<field>"]`
        // (GTA2 language upgrade 6); a malformed shape falls through to the variable read.
        if (t.Type == TokenType.Word && t.Text == "random" &&
            RandomValues.TryParse(words, from, toExclusive, out ValueNode pick, out _))
            return pick;
        // `run "<name>" [with <v1> and <v2>]` as a value (GTA2 language upgrade 5); a malformed
        // shape falls through to the variable read.
        if (t.Type == TokenType.Word && t.Text == "run" &&
            RunValues.TryParseCall(words, from, toExclusive, out string runName, out List<ValueNode> runArgs, out _))
            return new RunValue { Line = t.Line, Name = runName, Args = runArgs };
        // `field "<field>" of "<row>" in "<table>"` (Task 29 Part C fix): accepted when it fills
        // the value range; a malformed shape falls through to the variable read.
        if (t.Type == TokenType.Word && t.Text == "field" &&
            FieldValues.TryParse(words, from, toExclusive, out FieldValue fieldNode, out int fieldNext, out _) &&
            fieldNext == toExclusive)
            return fieldNode;
        // Helper calls in a condition value: `atan2(my dz, my dx)`, `sqrt(my A * my A)`.
        if (t.Type == TokenType.Word && HelperCalls.TryParse(words, from, toExclusive,
                (w, a, b) => ReadExpression(w, a, b), out ValueNode helperNode))
            return helperNode;
        return ReadVariable(words, from, toExclusive);
    }

    public static ConditionNode Parse(List<Token> words)
    {
        // A condition line carries its mark only sometimes: `if <condition>` and `unless
        // <condition>` put one first, but a bare condition line (`weapon is Pistol`, `all players
        // dead`) starts at its own first word. Dropping index 0 unconditionally ate the variable
        // name of every bare line, so those conditions compared an empty name and were quietly
        // false — and it would have hidden the `me is <state>` words below.
        int first = words.Count > 0 && (words[0].Text == "if" || words[0].Text == "unless" ||
                                        words[0].Text == "elif") ? 1 : 0;
        return ParseCondition(words, first, words.Count, false);
    }

    public static ConditionNode Parse(List<Token> words, int from, int toExclusive)
    {
        return ParseCondition(words, from, toExclusive, false);
    }

    /// <summary>
    /// Checks only the grouping of a condition (parentheses, `and`, `or`) at load time
    /// (GTA2 language upgrade 2). Leaf shapes are left alone, so unknown leaves still warn at
    /// run time as before. Throws <see cref="ParseException"/> on a missing or unmatched
    /// parenthesis, empty parentheses, or an empty side of `and`/`or`.
    /// </summary>
    public static void ValidateGrouping(List<Token> words)
    {
        int first = words.Count > 0 && (words[0].Text == "if" || words[0].Text == "unless" ||
                                        words[0].Text == "elif") ? 1 : 0;
        ValidateGrouping(words, first, words.Count);
    }

    public static void ValidateGrouping(List<Token> words, int from, int toExclusive)
    {
        if (toExclusive <= from)
            return;
        ParseCondition(words, from, toExclusive, true);
    }

    /// <summary>Walks every leaf condition: a group passes its children, a leaf passes itself.</summary>
    public static void ForEachLeaf(ConditionNode node, Action<ConditionNode> action)
    {
        if (node == null)
            return;
        if (node.Kind == ConditionKind.Group && node.Children != null)
        {
            for (int i = 0; i < node.Children.Count; i++)
                ForEachLeaf(node.Children[i], action);
            return;
        }
        action(node);
    }

    /// <summary>True when the condition or any leaf inside a group is unknown.</summary>
    public static bool HasUnknown(ConditionNode node)
    {
        bool unknown = false;
        ForEachLeaf(node, leaf =>
        {
            if (leaf.Kind == ConditionKind.Unknown)
                unknown = true;
        });
        return unknown;
    }

    // ---- `and` / `or` / parentheses (GTA2 language upgrade 2) --------------------------------
    // `and` binds tighter than `or`; parentheses group. The condition is read in a copy of the
    // words with `(` and `)` split off adjacent tokens, so the lexer stays a plain whitespace
    // splitter and quoted text is untouched.

    private static ConditionNode ParseCondition(List<Token> words, int from, int toExclusive, bool structureOnly)
    {
        List<Token> copy = SplitConditionTokens(words, from, toExclusive);
        return ParseOr(copy, 0, copy.Count, structureOnly);
    }

    private static List<Token> SplitConditionTokens(List<Token> words, int from, int toExclusive)
    {
        var result = new List<Token>();
        for (int i = from; i < toExclusive; i++)
        {
            Token t = words[i];
            if ((t.Type != TokenType.Word && t.Type != TokenType.Number) || string.IsNullOrEmpty(t.Text) ||
                (t.Text.IndexOf('(') < 0 && t.Text.IndexOf(')') < 0 &&
                 t.Text.IndexOf('[') < 0 && t.Text.IndexOf(']') < 0))
            {
                result.Add(t);
                continue;
            }
            var buffer = new System.Text.StringBuilder();
            for (int c = 0; c < t.Text.Length; c++)
            {
                char ch = t.Text[c];
                if (ch == '(' || ch == ')' || ch == '[' || ch == ']')
                {
                    AddConditionPiece(result, buffer, t.Line);
                    result.Add(new Token { Type = TokenType.Word, Text = ch.ToString(), Line = t.Line });
                }
                else
                {
                    buffer.Append(ch);
                }
            }
            AddConditionPiece(result, buffer, t.Line);
        }
        return result;
    }

    private static void AddConditionPiece(List<Token> pieces, System.Text.StringBuilder buffer, int line)
    {
        if (buffer.Length == 0)
            return;
        string text = buffer.ToString();
        buffer.Length = 0;
        if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double number))
            pieces.Add(new Token { Type = TokenType.Number, Number = number, Text = text, Line = line });
        else
            pieces.Add(new Token { Type = TokenType.Word, Text = text, Line = line });
    }

    private static bool IsConditionWord(Token token, string word)
    {
        return token.Type == TokenType.Word && token.Text == word;
    }

    /// <summary>Reads top-level `or` terms: `A or B and C` is `A or (B and C)`.</summary>
    private static ConditionNode ParseOr(List<Token> words, int from, int toExclusive, bool structureOnly)
    {
        var starts = new List<int>();
        var ends = new List<int>();
        var separatorLines = new List<int>();
        int start = from;
        int depth = 0;
        for (int i = from; i < toExclusive; i++)
        {
            Token t = words[i];
            if (IsConditionWord(t, "("))
            {
                depth++;
                continue;
            }
            if (IsConditionWord(t, ")"))
            {
                depth--;
                if (depth < 0)
                    throw new ParseException("there is a `)` with no `(` before it in this condition", t.Line);
                continue;
            }
            if (depth == 0 && IsConditionWord(t, "run"))
            {
                int runEnd = RunCallEnd(words, i, toExclusive);
                if (runEnd > i + 1)
                {
                    i = runEnd - 1;
                    continue;
                }
            }
            if (depth == 0 && IsConditionWord(t, "or"))
            {
                starts.Add(start);
                ends.Add(i);
                separatorLines.Add(t.Line);
                start = i + 1;
            }
        }
        if (depth != 0)
        {
            Token at = words[toExclusive - 1];
            throw new ParseException("a `(` needs a matching `)` in this condition", at.Line);
        }
        starts.Add(start);
        ends.Add(toExclusive);
        if (starts.Count == 1)
            return ParseAnd(words, from, toExclusive, structureOnly);
        var group = new ConditionNode { Kind = ConditionKind.Group, IsAny = true, Children = new List<ConditionNode>() };
        for (int p = 0; p < starts.Count; p++)
        {
            if (starts[p] >= ends[p])
            {
                int lineAt = separatorLines[p < separatorLines.Count ? p : separatorLines.Count - 1];
                throw new ParseException("`or` needs a condition on both sides — like `if A is 1 or B is 2`", lineAt);
            }
            if (structureOnly)
            {
                ParseAnd(words, starts[p], ends[p], true);
                group.Children.Add(new ConditionNode());
            }
            else
            {
                group.Children.Add(ParseAnd(words, starts[p], ends[p], false));
            }
        }
        return group;
    }

    private static ConditionNode ParseAnd(List<Token> words, int from, int toExclusive, bool structureOnly)
    {
        if (from >= toExclusive)
            return new ConditionNode();
        if (IsConditionWord(words[from], "("))
        {
            // A fully wrapped term: `(A or B)`. `ParseOr` already checked the parentheses balance,
            // so a `(` here is either this whole term or a malformed shape like `(A) (B)`.
            int match = MatchingClose(words, from, toExclusive);
            if (match == toExclusive - 1)
            {
                if (from + 1 >= match)
                    throw new ParseException("`()` is empty — put a condition inside the parentheses", words[from].Line);
                return ParseOr(words, from + 1, match, structureOnly);
            }
        }
        var starts = new List<int>();
        var ends = new List<int>();
        var separatorLines = new List<int>();
        int start = from;
        int depth = 0;
        for (int i = from; i < toExclusive; i++)
        {
            Token t = words[i];
            if (IsConditionWord(t, "("))
            {
                depth++;
                continue;
            }
            if (IsConditionWord(t, ")"))
            {
                depth--;
                continue;
            }
            if (depth == 0 && IsConditionWord(t, "run"))
            {
                int runEnd = RunCallEnd(words, i, toExclusive);
                if (runEnd > i + 1)
                {
                    i = runEnd - 1;
                    continue;
                }
            }
            if (depth == 0 && IsConditionWord(t, "and"))
            {
                starts.Add(start);
                ends.Add(i);
                separatorLines.Add(t.Line);
                start = i + 1;
            }
        }
        starts.Add(start);
        ends.Add(toExclusive);
        if (starts.Count == 1)
        {
            if (structureOnly)
                return new ConditionNode();
            return ParseRange(words, from, toExclusive);
        }
        var group = new ConditionNode { Kind = ConditionKind.Group, IsAny = false, Children = new List<ConditionNode>() };
        for (int p = 0; p < starts.Count; p++)
        {
            if (starts[p] >= ends[p])
            {
                int lineAt = separatorLines[p < separatorLines.Count ? p : separatorLines.Count - 1];
                throw new ParseException("`and` needs a condition on both sides — like `if A is 1 and B is 2`", lineAt);
            }
            if (structureOnly)
            {
                ParseAnd(words, starts[p], ends[p], true);
                group.Children.Add(new ConditionNode());
            }
            else
            {
                group.Children.Add(ParseAnd(words, starts[p], ends[p], false));
            }
        }
        return group;
    }

    private static int MatchingClose(List<Token> words, int openIndex, int toExclusive)
    {
        int depth = 0;
        for (int i = openIndex; i < toExclusive; i++)
        {
            if (IsConditionWord(words[i], "("))
                depth++;
            else if (IsConditionWord(words[i], ")"))
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// The index just after a top-level value-form `run "<name>" [with ...]` that starts at
    /// <paramref name="runIndex"/>, or 0 when the word does not start a run call with arguments.
    /// The `and` between two arguments belongs to the run call, not to the condition
    /// (GTA2 language upgrade 2 fix): the call ends at the first `or`, at the first `and` whose
    /// next part looks like a condition (`is`, `has`, ...), or at the end of the range.
    /// </summary>
    private static int RunCallEnd(List<Token> words, int runIndex, int toExclusive)
    {
        if (words[runIndex].Type != TokenType.Word || words[runIndex].Text != "run")
            return 0;
        int depth = 0;
        int withAt = -1;
        for (int i = runIndex + 1; i < toExclusive; i++)
        {
            Token t = words[i];
            if (IsConditionWord(t, "("))
            {
                depth++;
                continue;
            }
            if (IsConditionWord(t, ")"))
            {
                depth--;
                continue;
            }
            if (depth != 0)
                continue;
            if (IsConditionWord(t, "with"))
            {
                withAt = i;
                break;
            }
            if (IsConditionWord(t, "and") || IsConditionWord(t, "or") || IsConditionWord(t, "is"))
                break;
        }
        if (withAt < 0)
            return 0;
        int lastValid = 0;
        for (int i = withAt + 1; i <= toExclusive; i++)
        {
            bool atEnd = i == toExclusive;
            bool atAnd = i < toExclusive && IsConditionWord(words[i], "and");
            bool atOr = i < toExclusive && IsConditionWord(words[i], "or");
            if (!atEnd && !atAnd && !atOr)
                continue;
            if (!RunValues.TryParseCall(words, runIndex, i, out _, out _, out _))
                continue;
            lastValid = i;
            if (atOr)
                return i;
            if (atAnd && NextPartLooksLikeCondition(words, i + 1, toExclusive))
                return i;
        }
        return lastValid;
    }

    /// <summary>
    /// True when the part after a run call's `and` reads like the next condition, not another
    /// argument: the tokens up to the next top-level `and`/`or` carry a condition mark like `is`.
    /// </summary>
    private static bool NextPartLooksLikeCondition(List<Token> words, int from, int toExclusive)
    {
        int depth = 0;
        for (int i = from; i < toExclusive; i++)
        {
            Token t = words[i];
            if (IsConditionWord(t, "("))
            {
                depth++;
                continue;
            }
            if (IsConditionWord(t, ")"))
            {
                depth--;
                continue;
            }
            if (depth == 0 && (IsConditionWord(t, "and") || IsConditionWord(t, "or")))
                break;
            if (t.Type == TokenType.Word && Array.IndexOf(WordRegistry.ConditionMarks, t.Text) >= 0)
                return true;
        }
        return false;
    }

    private static ConditionNode ParseRange(List<Token> words, int first, int toExclusive)
    {
        var node = new ConditionNode();
        if (toExclusive - first < 1)
            return node;

        // `[my] <table> has key <key>` / `... does not have key <key>` (GTA2 language upgrade 1).
        {
            int tableIndex = first;
            string tableOwner = "";
            if (tableIndex < toExclusive && words[tableIndex].Type == TokenType.Word &&
                (words[tableIndex].Text == "my" || words[tableIndex].Text == "me" ||
                 words[tableIndex].Text == "global" || words[tableIndex].Text == "other's"))
            {
                tableOwner = words[tableIndex].Text == "my" || words[tableIndex].Text == "me" ? "my" :
                             words[tableIndex].Text == "other's" ? "other" : "";
                tableIndex++;
            }
            if (tableIndex + 2 < toExclusive && words[tableIndex].Type == TokenType.Word)
            {
                string tableName = words[tableIndex].Text;
                bool tableNameOk = tableName.Length > 0 && tableName != "key" && tableName != "of" &&
                                   (tableOwner.Length > 0 || char.IsUpper(tableName[0]));
                bool affirmative = tableNameOk && words[tableIndex + 1].Type == TokenType.Word &&
                                   words[tableIndex + 1].Text == "has" &&
                                   words[tableIndex + 2].Type == TokenType.Word &&
                                   words[tableIndex + 2].Text == "key";
                bool negative = tableNameOk && tableIndex + 4 < toExclusive &&
                                words[tableIndex + 1].Text == "does" &&
                                words[tableIndex + 2].Text == "not" &&
                                words[tableIndex + 3].Text == "have" &&
                                words[tableIndex + 4].Type == TokenType.Word &&
                                words[tableIndex + 4].Text == "key";
                if (affirmative || negative)
                {
                    int keyFrom = tableIndex + (affirmative ? 3 : 5);
                    if (keyFrom >= toExclusive)
                        throw new ParseException("`has key` needs a key after it — like `if Respect has key \"Zaibatsu\"`", words[tableIndex].Line);
                    node.Kind = ConditionKind.TableHasKey;
                    node.Target = new VariableValue { Line = words[tableIndex].Line, Owner = tableOwner, Name = tableName };
                    node.Right = ReadValue(words, keyFrom, toExclusive);
                    node.Negated = negative;
                    return node;
                }
            }
        }

        // `[my] objective "<id>" is [not] pending|completed|failed` (GTA2 gameplay trigger
        // upgrade, objective sugar): the state words the objective actions write, asked as a
        // condition instead of reading `Objective_<id>_State` by hand.
        {
            int objectiveAt = first;
            if (objectiveAt + 1 < toExclusive && words[objectiveAt].Type == TokenType.Word &&
                words[objectiveAt].Text == "my" && words[objectiveAt + 1].Type == TokenType.Word &&
                words[objectiveAt + 1].Text == "objective")
                objectiveAt++;
            if (objectiveAt + 3 < toExclusive && words[objectiveAt].Type == TokenType.Word &&
                words[objectiveAt].Text == "objective" && words[objectiveAt + 1].Type == TokenType.Str &&
                words[objectiveAt + 2].Type == TokenType.Word && words[objectiveAt + 2].Text == "is")
            {
                int stateAt = objectiveAt + 3;
                bool objectiveNegated = words[stateAt].Type == TokenType.Word && words[stateAt].Text == "not";
                if (objectiveNegated)
                    stateAt++;
                if (stateAt + 1 == toExclusive && words[stateAt].Type == TokenType.Word)
                {
                    string stateWord = words[stateAt].Text;
                    string state = stateWord == "pending" ? "pending" :
                        (stateWord == "completed" || stateWord == "complete") ? "completed" :
                        (stateWord == "failed" || stateWord == "fails") ? "failed" : "";
                    if (state.Length > 0)
                    {
                        node.Kind = ConditionKind.ObjectiveState;
                        node.Thing = words[objectiveAt + 1].Text;
                        node.Key = state;
                        node.Negated = objectiveNegated;
                        return node;
                    }
                }
            }
        }

        if (words[first].Text == "chance" && first + 1 < toExclusive)
        {
            string token = words[first + 1].Text;
            if (token.EndsWith("%", System.StringComparison.Ordinal))
                token = token.Substring(0, token.Length - 1);
            double percent;
            if (double.TryParse(token, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out percent))
            {
                node.Kind = ConditionKind.Chance;
                node.Percent = percent;
            }
            return node;
        }

        // `save slot exists "slot1"` (40e). Read before the generic `<thing> exists` shape, which
        // would take "save slot" for an actor name.
        if (toExclusive - first == 4 && words[first].Text == "save" &&
            words[first + 1].Text == "slot" && words[first + 2].Text == "exists" &&
            words[first + 3].Type == TokenType.Str)
        {
            node.Kind = ConditionKind.SaveSlotExists;
            node.Thing = words[first + 3].Text;
            return node;
        }

        // `cell <x>,<z> is occupied [by <thing|any>]` / `cell <x>,<z> is free` (Task 65.1):
        // a grid-cell occupancy query, read before the generic `is` comparison. Each coordinate
        // is a number or a variable (`cell my X, my Z`), and the comma may carry a space.
        if (words[first].Text == "cell")
        {
            if (EventRuntime.TryReadCellPairUntilIs(words, first + 1, toExclusive,
                    out ValueNode cellX, out ValueNode cellZ, out int cellIs) &&
                cellIs + 1 < toExclusive)
            {
                int after = cellIs + 1;
                if (after + 1 == toExclusive && words[after].Text == "free")
                {
                    node.Kind = ConditionKind.CellOccupied;
                    node.CellX = cellX;
                    node.CellZ = cellZ;
                    node.Negated = true;
                    return node;
                }
                if (words[after].Text == "occupied")
                {
                    if (after + 1 == toExclusive)
                    {
                        node.Kind = ConditionKind.CellOccupied;
                        node.CellX = cellX;
                        node.CellZ = cellZ;
                        return node;
                    }
                    if (after + 2 < toExclusive && words[after + 1].Text == "by")
                    {
                        string by = Join(words, after + 2, toExclusive);
                        node.Kind = ConditionKind.CellOccupied;
                        node.CellX = cellX;
                        node.CellZ = cellZ;
                        node.Thing = string.Equals(by, "any", System.StringComparison.OrdinalIgnoreCase)
                            ? ""
                            : by;
                        return node;
                    }
                }
                // A cell pair that did read, followed by something else: unknown, so the
                // loader names the line instead of comparing a variable called `cell 0,3`.
                return new ConditionNode();
            }
            // `cell 0 3 is occupied` (no comma) is a malformed cell cell, not a variable read;
            // `cell is 3` stays an ordinary variable comparison.
            if (first + 1 < toExclusive &&
                (words[first + 1].Type == TokenType.Number || words[first + 1].Text.Contains(",") ||
                 words[first + 1].Text == "my"))
                return new ConditionNode();
        }

        // `me fits [at cell <x>,<z>]` (Task 65.3): footprint trial of this actor and its
        // parented children against the world grid occupancy, read before the generic `is`
        // comparison. `me does not fit …` / `me doesn't fit …` is the negation.
        if (words[first].Text == "me" && first + 1 < toExclusive)
        {
            int afterFit = -1;
            bool fitNegated = false;
            if (words[first + 1].Text == "fits")
                afterFit = first + 2;
            else if (first + 3 < toExclusive && words[first + 1].Text == "does" &&
                     words[first + 2].Text == "not" && words[first + 3].Text == "fit")
            {
                afterFit = first + 4;
                fitNegated = true;
            }
            else if (first + 2 < toExclusive && words[first + 1].Text == "doesn't" &&
                     words[first + 2].Text == "fit")
            {
                afterFit = first + 3;
                fitNegated = true;
            }
            if (afterFit > 0)
            {
                node.Negated = fitNegated;
                if (afterFit == toExclusive)
                {
                    node.Kind = ConditionKind.Fits;
                    return node;
                }
                if (toExclusive - afterFit >= 3 && words[afterFit].Text == "at" &&
                    words[afterFit + 1].Text == "cell" &&
                    EventRuntime.TryReadCellPairToEnd(words, afterFit + 2,
                        out ValueNode fitX, out ValueNode fitZ))
                {
                    node.Kind = ConditionKind.Fits;
                    node.CellX = fitX;
                    node.CellZ = fitZ;
                    node.HasTargetCell = true;
                    return node;
                }
                // `me fits somewhere` / `me fits at cell 2` (no pair) is malformed, not a
                // variable comparison: unknown, so the loader names the line.
                return new ConditionNode();
            }
        }

        if (words[first].Text == "capturing")
        {
            node.Kind = ConditionKind.Capturing;
            return node;
        }

        // `particle "smoke" is playing` / `is not playing` (62c) — a state read of the system the
        // `play particle` verb starts. Sits here, before the generic `<var> is <value>` shape, so
        // `particle` is never read as a variable name.
        if (toExclusive - first >= 4 && words[first].Text == "particle" &&
            words[first + 1].Type == TokenType.Str)
        {
            int isAt = first + 2;
            bool particleNegated = isAt + 1 < toExclusive && words[isAt + 1].Text == "not";
            int playingAt = particleNegated ? isAt + 2 : isAt + 1;
            if (words[isAt].Text == "is" && playingAt == toExclusive - 1 &&
                words[playingAt].Text == "playing")
            {
                node.Kind = ConditionKind.ParticlePlaying;
                node.Thing = words[first + 1].Text;
                node.Negated = particleNegated;
                return node;
            }
        }

        // `<actor> anim "<name>" is <value>` / `is not <value>` (58b) — a controller parameter,
        // read before the production `is <state>` scan and the generic comparison, or `anim`
        // would be taken for a variable name. The kind is not in the line: the read tries the
        // kinds and the wanted value's shape picks the first one (`on`/`off` asks a bool).
        if (toExclusive - first >= 5)
        {
            int animAt = FindToken(words, "anim", first, toExclusive);
            if (animAt > first && animAt + 2 < toExclusive && words[animAt + 1].Type == TokenType.Str &&
                words[animAt + 2].Text == "is")
            {
                bool animNegated = animAt + 3 < toExclusive && words[animAt + 3].Text == "not";
                int animValueAt = animNegated ? animAt + 4 : animAt + 3;
                if (animValueAt < toExclusive && !IsComparisonWord(words[animValueAt].Text))
                {
                    node.Kind = ConditionKind.AnimIs;
                    node.Subject = Join(words, first, animAt);
                    node.Thing = words[animAt + 1].Text;
                    node.Right = ReadValue(words, animValueAt, toExclusive);
                    node.Negated = animNegated;
                    return node;
                }
            }
        }

        // ---- 62c production reads ----
        // `<building> is under construction` / `is idle` / `is producing`, with `me` / `my` as the
        // subject and the negated `is not` form. Read before the generic `is` comparison, or the
        // building name is taken for a variable. A subject of two or more words that starts with
        // `my` is left to the generic path, so `my state is idle` keeps comparing the variable.
        if (toExclusive - first >= 3)
        {
            int stateIs = -1;
            for (int i = first + 1; i < toExclusive; i++)
            {
                if (words[i].Text == "is")
                {
                    stateIs = i;
                    break;
                }
            }
            if (stateIs > first)
            {
                bool skip = words[first].Text == "my" && stateIs > first + 1;
                bool stateNegated = stateIs + 1 < toExclusive && words[stateIs + 1].Text == "not";
                int stateAt = stateNegated ? stateIs + 2 : stateIs + 1;
                string state = Join(words, stateAt, toExclusive);
                if (!skip && (state == "under construction" || state == "idle" || state == "producing"))
                {
                    node.Kind = state == "under construction" ? ConditionKind.UnderConstruction
                        : state == "producing" ? ConditionKind.ProductionProducing
                        : ConditionKind.ProductionIdle;
                    node.Negated = stateNegated;
                    node.Subject = words[first].Text == "me" || words[first].Text == "my"
                        ? "me"
                        : Join(words, first, stateIs);
                    return node;
                }
            }
        }

        // `me has build queue` / `me has no build queue` — whether this building ever held a
        // training queue (62c). Sits before the `me has tag` and generic `has` shapes.
        if (toExclusive - first >= 4 && (words[first].Text == "me" || words[first].Text == "my") &&
            words[first + 1].Text == "has")
        {
            bool queueNegated = words[first + 2].Text == "no";
            int queueAt = queueNegated ? first + 3 : first + 2;
            if (queueAt + 2 == toExclusive && words[queueAt].Text == "build" &&
                words[queueAt + 1].Text == "queue")
            {
                node.Kind = ConditionKind.HasBuildQueue;
                node.Negated = queueNegated;
                node.Subject = "me";
                return node;
            }
        }

        // ---- RTS selection (13.7a) ----
        // `selection count is 2` — before the generic comparison, or "selection" would be read as
        // a variable name and the line would quietly compare nothing.
        if (toExclusive - first >= 4 && words[first].Text == "selection" &&
            words[first + 1].Text == "count" && words[first + 2].Text == "is")
        {
            node.Kind = ConditionKind.SelectionCountIs;
            node.Right = ReadValue(words, first + 3, toExclusive);
            return node;
        }

        // `my control group 1 is assigned` — the group has at least one actor in it.
        if (toExclusive - first == 6 && words[first].Text == "my" && words[first + 1].Text == "control" &&
            words[first + 2].Text == "group" && words[first + 3].Type == TokenType.Number &&
            words[first + 4].Text == "is" && words[first + 5].Text == "assigned")
        {
            node.Kind = ConditionKind.ControlGroupAssigned;
            node.Group = (int)words[first + 3].Number;
            return node;
        }

        // `selection is all units` / `... all buildings` / `... all Marine` — the shape the command
        // card branches on (13.7a part C).
        if (toExclusive - first >= 4 && words[first].Text == "selection" &&
            words[first + 1].Text == "is" && words[first + 2].Text == "all")
        {
            node.Kind = ConditionKind.SelectionShape;
            node.Thing = Join(words, first + 3, toExclusive);
            return node;
        }

        // `my selected count is 2` / `my selected kind is Marine` / `my selected unit is Marine` /
        // `my selected building is Barracks` (13.7a part C). The two-word name `selected count` is
        // joined here, and a written kind stays a written word — exactly how `weapon is Pistol`
        // reads — so `Marine` is never looked up as a global.
        if (toExclusive - first >= 5 && words[first].Text == "my" && words[first + 1].Text == "selected" &&
            words[first + 3].Text == "is")
        {
            string what = words[first + 2].Text;
            bool negated = words[first + 4].Text == "not";
            int valueAt = negated ? first + 5 : first + 4;
            if (valueAt < toExclusive)
            {
                if (what == "count")
                {
                    node.Target = new VariableValue
                    {
                        Line = words[first].Line,
                        Owner = "my",
                        Name = "selected count",
                    };
                    node.Kind = negated ? ConditionKind.NotEqual : ConditionKind.Equal;
                    node.Right = ReadValue(words, valueAt, toExclusive);
                    return node;
                }
                if (what == "kind" || what == "unit" || what == "building")
                {
                    node.Kind = ConditionKind.SelectionKindIs;
                    node.Subject = what;
                    node.Thing = Join(words, valueAt, toExclusive);
                    node.Negated = negated;
                    return node;
                }
            }
        }

        // `me is selected` / `Marine 2 is selected` / `me is not selected`. Any subject works
        // because `me` is an actor like any other here; the negation is carried on the node.
        if (toExclusive - first >= 3)
        {
            int selectIs = -1;
            for (int i = first + 1; i < toExclusive - 1; i++)
            {
                if (words[i].Text == "is")
                {
                    selectIs = i;
                    break;
                }
            }
            if (selectIs > first)
            {
                bool negated = words[selectIs + 1].Text == "not";
                int edgeIndex = negated ? selectIs + 2 : selectIs + 1;
                if (edgeIndex == toExclusive - 1 &&
                    (words[edgeIndex].Text == "selected" || words[edgeIndex].Text == "deselected"))
                {
                    node.Kind = ConditionKind.Selected;
                    node.Subject = Join(words, first, selectIs);
                    node.Negated = negated || words[edgeIndex].Text == "deselected";
                    return node;
                }
            }
        }

        // ---- weapons & ammo (Task 38b) ----
        // `reloading` / `me is reloading`: true until the held weapon's reload timer runs out.
        if (toExclusive - first == 1 && words[first].Text == "reloading")
        {
            node.Kind = ConditionKind.Reloading;
            return node;
        }
        if (toExclusive - first == 3 && words[first].Text == "me" && words[first + 1].Text == "is" &&
            words[first + 2].Text == "reloading")
        {
            node.Kind = ConditionKind.Reloading;
            return node;
        }
        // `weapon is Pistol` — reads `my Weapon`, which `set weapon to` wrote. Sits before the
        // generic `<var> is <value>` shape so `weapon` is never read as a global variable.
        if (toExclusive - first >= 3 && words[first].Text == "weapon" && words[first + 1].Text == "is")
        {
            bool negated = words[first + 2].Text == "not";
            node.Kind = ConditionKind.WeaponIs;
            node.Negated = negated;
            node.Thing = Join(words, first + (negated ? 3 : 2), toExclusive);
            return node;
        }
        // `ammo Pistol is 0` / `ammo my Weapon is 0` — that weapon's ammo count on the acting
        // actor; `my Weapon` reads the name from the held weapon instead of a literal.
        if (words[first].Text == "ammo" && toExclusive - first >= 3)
        {
            int ammoIs = -1;
            for (int i = first + 2; i < toExclusive; i++)
            {
                if (words[i].Text == "is")
                {
                    ammoIs = i;
                    break;
                }
            }
            if (ammoIs > first + 1)
            {
                node.Kind = ConditionKind.AmmoIs;
                node.Thing = Join(words, first + 1, ammoIs);
                node.Right = ReadValue(words, ammoIs + 1, toExclusive);
                return node;
            }
        }

        // `my "Fire Mastery" is learned` / `my "Fire Mastery" is maxed` (39a). Read before the
        // generic `<var> is <value>` shape so the quoted skill is never a variable.
        if (toExclusive - first >= 4 && words[first].Text == "my" && words[first + 1].Type == TokenType.Str &&
            words[first + 2].Text == "is")
        {
            int skillAt = first + 3;
            bool skillNegated = skillAt < toExclusive && words[skillAt].Text == "not";
            if (skillNegated)
                skillAt++;
            if (skillAt == toExclusive - 1 &&
                (words[skillAt].Text == "learned" || words[skillAt].Text == "maxed"))
            {
                node.Kind = words[skillAt].Text == "learned" ? ConditionKind.SkillLearned : ConditionKind.SkillMaxed;
                node.Thing = words[first + 1].Text;
                node.Negated = skillNegated;
                return node;
            }
        }

        // `my "stim" is ready` / `my "stim" is not ready` — a shared named timer (38d). Read
        // before the generic `<var> is <value>` shape, so the quoted name is never a variable.
        if (toExclusive - first >= 4 && words[first].Text == "my" &&
            words[first + 1].Type == TokenType.Str && words[first + 2].Text == "is")
        {
            int at = first + 3;
            bool readyNegated = at < toExclusive && words[at].Text == "not";
            if (readyNegated)
                at++;
            if (at == toExclusive - 1 && words[at].Text == "ready")
            {
                node.Kind = ConditionKind.CooldownReady;
                node.Thing = words[first + 1].Text;
                node.Negated = readyNegated;
                return node;
            }
        }

        // `my aim is a unit` / `my aim is not a unit` (38a) — the last pick was a unit rather than
        // bare ground. Read before the generic `<var> is <value>` shape, so `aim` is never a
        // variable.
        if (toExclusive - first >= 4 && words[first].Text == "my" && words[first + 1].Text == "aim" &&
            words[first + 2].Text == "is")
        {
            int aimAt = first + 3;
            bool aimNegated = aimAt < toExclusive && words[aimAt].Text == "not";
            if (aimNegated)
                aimAt++;
            if (aimAt + 2 == toExclusive && words[aimAt].Text == "a" && words[aimAt + 1].Text == "unit")
            {
                node.Kind = ConditionKind.AimIsUnit;
                node.Negated = aimNegated;
                return node;
            }
        }

        // `player 1 is near me by 5` / `… by my Reach` / `… by Reach` — the qualifier is read
        // through DistanceValue (62f), so a live variable can set the reach.
        if (toExclusive - first >= 7 && words[first].Text == "player" && words[first + 1].Type == TokenType.Number &&
            words[first + 2].Text == "is" && words[first + 3].Text == "near" && words[first + 4].Text == "me" &&
            words[first + 5].Text == "by")
        {
            DistanceValue.Reading reading = DistanceValue.Read(words, first + 5);
            if (!reading.IsVariable && reading.Number <= 0 && words[first + 6].Type != TokenType.Number)
                return node;
            node.Kind = ConditionKind.PlayerNear;
            int.TryParse(words[first + 1].Text, out node.PlayerId);
            node.HasDistance = true;
            if (reading.IsVariable)
                node.Right = new VariableValue
                {
                    Line = words[first].Line,
                    Owner = reading.Owner == "my" ? "my" : "",
                    Name = reading.Name,
                };
            else
                node.Distance = reading.Number;
            return node;
        }

        // `player <n> exists` / `player <n> does not exist` (62c) — the player slot's body, not a
        // scene object called "player 1". Read before the generic `<thing> exists` shape, which
        // would look for an actor with that literal name and never find `Player1`.
        if (toExclusive - first >= 3 && words[first].Text == "player" &&
            words[first + 1].Type == TokenType.Number)
        {
            int.TryParse(words[first + 1].Text, out int slot);
            string tail = Join(words, first + 2, toExclusive);
            if (tail == "exists" || tail == "does not exist" || tail == "does not exists")
            {
                node.Kind = ConditionKind.PlayerExists;
                node.PlayerId = slot;
                node.Negated = tail != "exists";
                return node;
            }
            // `has tag "Player"` / `has no tag "Player"` — the tag word is read here, not
            // through the joined tail, because the joined text drops the quotes.
            bool tagNegated = first + 3 < toExclusive && words[first + 3].Text == "no";
            int tagAt = tagNegated ? first + 4 : first + 3;
            if (tagAt + 2 == toExclusive && words[first + 2].Text == "has" &&
                words[tagAt].Text == "tag" && words[tagAt + 1].Type == TokenType.Str)
            {
                node.Kind = ConditionKind.PlayerHasTag;
                node.PlayerId = slot;
                node.Tag = words[tagAt + 1].Text;
                node.Negated = tagNegated;
                return node;
            }
            // `player <n> is on team "<name>"` / `is not on team "<name>"` — the slot body's
            // `my Team` local, compared ignoring case, spaces and punctuation.
            int teamNot = first + 3 < toExclusive && words[first + 3].Text == "not" ? 1 : 0;
            int teamAt = first + 3 + teamNot;
            if (first + 2 < toExclusive && words[first + 2].Text == "is" &&
                teamAt + 3 == toExclusive && words[teamAt].Text == "on" &&
                words[teamAt + 1].Text == "team" && words[teamAt + 2].Type == TokenType.Str)
            {
                node.Kind = ConditionKind.PlayerOnTeam;
                node.PlayerId = slot;
                node.Tag = words[teamAt + 2].Text;
                node.Negated = teamNot == 1;
                return node;
            }
        }

        // `all players dead` (62c) — the state the `when all players dead` trigger watches.
        if (toExclusive - first == 3 && words[first].Text == "all" &&
            words[first + 1].Text == "players" && words[first + 2].Text == "dead")
        {
            node.Kind = ConditionKind.AllPlayersDead;
            return node;
        }

        // `my type is <name>` / `my type is not <name>` (62c) — the type `enemy type` wrote as
        // `my Type`. Read before the generic comparison, which looks for a local called `type`
        // and misses the capital T. One name token only, so `my type is higher than 3` stays a
        // comparison.
        if (toExclusive - first >= 4 && words[first].Text == "my" &&
            (words[first + 1].Text == "type" || words[first + 1].Text == "Type") &&
            words[first + 2].Text == "is")
        {
            bool typeNegated = words[first + 3].Text == "not";
            int nameAt = typeNegated ? first + 4 : first + 3;
            if (nameAt + 1 == toExclusive &&
                (words[nameAt].Type == TokenType.Word || words[nameAt].Type == TokenType.Str))
            {
                node.Kind = ConditionKind.MyTypeIs;
                node.Thing = words[nameAt].Text;
                node.Negated = typeNegated;
                return node;
            }
        }

        // `text of <thing> is <value>` / `is not <value>` (62c) — a label's text, else an Input
        // Field's. Read before the generic comparison, which would look for a variable named
        // `text`.
        if (toExclusive - first >= 5 && words[first].Text == "text" && words[first + 1].Text == "of")
        {
            int textIs = FindToken(words, "is", first + 2, toExclusive);
            if (textIs > first + 2)
            {
                bool textNegated = textIs + 1 < toExclusive && words[textIs + 1].Text == "not";
                int valueAt = textNegated ? textIs + 2 : textIs + 1;
                if (valueAt < toExclusive && !IsComparisonWord(words[valueAt].Text))
                {
                    node.Kind = ConditionKind.TextIs;
                    node.Thing = Join(words, first + 2, textIs);
                    node.Right = ReadValue(words, valueAt, toExclusive);
                    node.Negated = textNegated;
                    return node;
                }
            }
        }

        // `progress of <thing> is <value>` (62c) — the filled Image's fill amount.
        if (toExclusive - first >= 5 && words[first].Text == "progress" && words[first + 1].Text == "of")
        {
            int progressIs = FindToken(words, "is", first + 2, toExclusive);
            if (progressIs > first + 2)
            {
                bool progressNegated = progressIs + 1 < toExclusive && words[progressIs + 1].Text == "not";
                int valueAt = progressNegated ? progressIs + 2 : progressIs + 1;
                if (valueAt < toExclusive && !IsComparisonWord(words[valueAt].Text))
                {
                    node.Kind = ConditionKind.ProgressIs;
                    node.Thing = Join(words, first + 2, progressIs);
                    node.Right = ReadValue(words, valueAt, toExclusive);
                    node.Negated = progressNegated;
                    return node;
                }
            }
        }

        // `slider <thing> is <value>` (62c) — the Slider's own 0–100 value.
        if (toExclusive - first >= 4 && words[first].Text == "slider")
        {
            int sliderIs = FindToken(words, "is", first + 2, toExclusive);
            if (sliderIs > first + 1)
            {
                bool sliderNegated = sliderIs + 1 < toExclusive && words[sliderIs + 1].Text == "not";
                int valueAt = sliderNegated ? sliderIs + 2 : sliderIs + 1;
                if (valueAt < toExclusive && !IsComparisonWord(words[valueAt].Text))
                {
                    node.Kind = ConditionKind.SliderIs;
                    node.Thing = Join(words, first + 1, sliderIs);
                    node.Right = ReadValue(words, valueAt, toExclusive);
                    node.Negated = sliderNegated;
                    return node;
                }
            }
        }

        // `<thing> is disabled` / `<thing> is focused` (62c) and their `is not` forms — a UI
        // control's state, read from its Button or the UI selection.
        int uiLast = toExclusive - 1;
        if (uiLast > first &&
            (words[uiLast].Text == "disabled" || words[uiLast].Text == "focused"))
        {
            bool uiNegated = words[uiLast - 1].Text == "not";
            int isAt = uiNegated ? uiLast - 2 : uiLast - 1;
            if (isAt >= first && words[isAt].Text == "is" && isAt > first)
            {
                node.Kind = words[uiLast].Text == "disabled"
                    ? ConditionKind.ButtonDisabled
                    : ConditionKind.Focused;
                node.Thing = Join(words, first, isAt);
                node.Negated = uiNegated;
                return node;
            }
        }

        int pIs = -1;
        for (int i = first + 2; i < toExclusive; i++)
        {
            if (words[i].Text == "is")
            {
                pIs = i;
                break;
            }
        }
        if (pIs > first + 2 && words[first].Text == "player" && words[first + 1].Type == TokenType.Number)
        {
            string edge = words[toExclusive - 1].Text;
            if (edge == "pressed" || edge == "held")
            {
                node.Kind = (edge == "pressed") ? ConditionKind.PlayerPressed : ConditionKind.PlayerHeld;
                int.TryParse(words[first + 1].Text, out node.PlayerId);
                node.Thing = Join(words, first + 2, pIs);
                return node;
            }
        }

        // `<thing> is pressed` / `is released` as conditions (62c) — a UI button's one-frame
        // down state. A word that names a key is left to the key read below, so `E is pressed`
        // keeps working; a name that names no key is a button.
        int pressLast = toExclusive - 1;
        if (pressLast > first &&
            (words[pressLast].Text == "pressed" || words[pressLast].Text == "released"))
        {
            bool pressNegated = words[pressLast - 1].Text == "not";
            int pressIs = pressNegated ? pressLast - 2 : pressLast - 1;
            if (pressIs >= first && pressIs > first && words[pressIs].Text == "is")
            {
                string pressedThing = Join(words, first, pressIs);
                if (!KeyNames.TryNormalize(pressedThing, out _))
                {
                    node.Kind = words[pressLast].Text == "pressed"
                        ? ConditionKind.ButtonPressed
                        : ConditionKind.ButtonReleased;
                    node.Thing = pressedThing;
                    node.Negated = pressNegated;
                    return node;
                }
            }
        }

        int last = toExclusive - 1;
        if (words[last].Text == "held" && last - 1 >= first && words[last - 1].Text == "is")
        {
            node.Kind = ConditionKind.KeyHeld;
            node.Key = Join(words, first, last - 1);
            return node;
        }

        if (words[last].Text == "pressed" && last - 1 >= first && words[last - 1].Text == "is")
        {
            node.Kind = ConditionKind.KeyPressed;
            node.Key = Join(words, first, last - 1);
            return node;
        }

        if (words[last].Text == "exists")
        {
            bool negated = last - 1 >= first && words[last - 1].Text == "not";
            node.Kind = negated ? ConditionKind.ThingMissing : ConditionKind.ThingExists;
            node.Thing = Join(words, first, negated ? last - 2 : last - 1);
            return node;
        }

        // `me can attack other` / `me can attack air` / `me can attack ground` — the matchup table
        // (Flax AirTargeting.CanAttackType + Matchups.CanAttackBetween). A type word asks about a
        // type; anything else (`other`, `target`, an actor name) asks about that actor's type.
        if (toExclusive - first >= 4 && words[first].Text == "me" &&
            words[first + 1].Text == "can" && words[first + 2].Text == "attack")
        {
            node.Kind = ConditionKind.CanAttack;
            node.Thing = Join(words, first + 3, toExclusive);
            return node;
        }

        // ---- RTS resource economy (13.7b) ----
        // `can afford Barracks` — every cost variable the building declares, one per resource.
        if (toExclusive - first >= 3 && words[first].Text == "can" && words[first + 1].Text == "afford")
        {
            node.Kind = ConditionKind.CanAfford;
            node.Thing = Join(words, first + 2, toExclusive);
            return node;
        }

        // `can train Marine` / `can not train Marine` — the bank's answer for a unit's cost, the
        // same gate the `train` verb asks before it queues (13.7d), so a card's Train button and
        // its hotkey grey out together. `queue has room` is the cap half of the same button.
        if (toExclusive - first >= 3 && words[first].Text == "can" &&
            (words[first + 1].Text == "train" ||
             (words[first + 1].Text == "not" && toExclusive - first >= 4 && words[first + 2].Text == "train")))
        {
            bool trainNegated = words[first + 1].Text == "not";
            node.Kind = ConditionKind.CanTrainUnit;
            node.Negated = trainNegated;
            node.Thing = Join(words, first + (trainNegated ? 3 : 2), toExclusive);
            return node;
        }

        // `can research "Stim Pack"` / `can not research "Stim Pack"` — the bank's and the
        // building's answer for that upgrade, the same four refusals the `research` verb gives, so
        // a card's Research button cannot disagree with it the way `can afford` (stockpile
        // globals) does. Quoted name, like the verb.
        if (toExclusive - first >= 3 && words[first].Text == "can" &&
            (words[first + 1].Text == "research" ||
             (words[first + 1].Text == "not" && toExclusive - first >= 4 && words[first + 2].Text == "research")) &&
            words[toExclusive - 1].Type == TokenType.Str)
        {
            node.Kind = ConditionKind.CanResearchUpgrade;
            node.Negated = words[first + 1].Text == "not";
            node.Thing = words[toExclusive - 1].Text;
            return node;
        }

        // `queue has room` — the acting building's training queue is below its cap. The registry
        // documented this shape from the production slice; the condition itself is what makes a
        // card's Train button agree with the `train` verb's cap refusal.
        if (toExclusive - first == 3 && words[first].Text == "queue" &&
            words[first + 1].Text == "has" && words[first + 2].Text == "room")
        {
            node.Kind = ConditionKind.QueueHasRoom;
            return node;
        }

        // `enough Minerals for Barracks` — one resource against that building's cost, spelled with
        // any alias of the resource (`Supply Used`, `mineral`, …).
        if (toExclusive - first >= 4 && words[first].Text == "enough")
        {
            int forIndex = -1;
            for (int i = first + 1; i < toExclusive; i++)
            {
                if (words[i].Text == "for")
                {
                    forIndex = i;
                    break;
                }
            }
            if (forIndex > first + 1 && forIndex + 1 < toExclusive)
            {
                node.Kind = ConditionKind.EnoughFor;
                node.Resource = ResourceManager.CanonicalOrName(Join(words, first + 1, forIndex));
                node.Thing = Join(words, forIndex + 1, toExclusive);
                return node;
            }
        }

        // `target is air` / `target is ground` — the unit this one is engaging (Flax
        // AirTargeting.IsType). Sits before the generic `is` comparison so `target` is never read
        // as a variable name.
        if (toExclusive - first >= 3 && words[first].Text == "target" && words[first + 1].Text == "is")
        {
            bool targetNegated = words[first + 2].Text == "not";
            string written = Join(words, first + (targetNegated ? 3 : 2), toExclusive);
            string type = AirTargeting.Canonical(written);
            if (type != null)
            {
                node.Kind = ConditionKind.TargetIs;
                node.Thing = type;
                node.Negated = targetNegated;
                return node;
            }
        }

        // `me is <state>` and its negation `me is not <state>` — the words that read the actor's own
        // body instead of a variable. One table answers both, so the negated form cannot drift from
        // the positive one; the negation is carried on the node and applied when it is read.
        // `me is touching wall` lives here too, ahead of the generic `touching <thing>` comparison,
        // or the word "wall" would be taken for an actor's name.
        if (toExclusive - first >= 3 && words[first].Text == "me" && words[first + 1].Text == "is")
        {
            bool negated = words[first + 2].Text == "not";
            ConditionKind state = StateKind(words, negated ? first + 3 : first + 2, toExclusive);
            if (state != ConditionKind.Unknown)
            {
                node.Kind = state;
                node.Negated = negated;
                return node;
            }
            // `me is land` / `me is air` / `me is sea` — the RTS unit type (Flax UnitTypes.Is), read
            // from `my unit type` and defaulting to land.
            string unitType = UnitTypes.Canonical(Join(words, negated ? first + 3 : first + 2, toExclusive));
            if (unitType != null)
            {
                node.Kind = ConditionKind.UnitIs;
                node.Thing = unitType;
                node.Negated = negated;
                return node;
            }
            // `me is melee` / `me is ranged` — the attack type, read through the same IsRanged
            // the range default uses, so the condition and the reach cannot disagree.
            string attackType = Join(words, negated ? first + 3 : first + 2, toExclusive);
            if (attackType == "melee" || attackType == "ranged")
            {
                node.Kind = ConditionKind.AttackTypeIs;
                node.Thing = attackType;
                node.Negated = negated;
                return node;
            }
        }

        // `my bag has room for <thing>`, and the thing-less `my bag has room` — ahead of
        // `my bag has <thing>` below, which would otherwise take "room for Sword" as the
        // item name.
        if (toExclusive - first >= 4 && words[first].Text == "my" && words[first + 1].Text == "bag" &&
            words[first + 2].Text == "has" && words[first + 3].Text == "room" &&
            (toExclusive - first == 4 ||
             (toExclusive - first >= 6 && words[first + 4].Text == "for")))
        {
            node.Kind = ConditionKind.BagRoom;
            node.Thing = toExclusive - first >= 6 ? Join(words, first + 5, toExclusive) : "";
            return node;
        }

        if (toExclusive - first >= 4 && words[first].Text == "my" && words[first + 1].Text == "bag" &&
            words[first + 2].Text == "has")
        {
            node.Kind = ConditionKind.BagHas;
            node.Thing = Join(words, first + 3, toExclusive);
            return node;
        }

        if (toExclusive - first == 4 && words[first].Text == "me" && words[first + 1].Text == "has" &&
            words[first + 2].Text == "tag" && words[first + 3].Type == TokenType.Str)
        {
            node.Kind = ConditionKind.HasTag;
            node.Tag = words[first + 3].Text;
            return node;
        }

        // `me sees <thing> [by <dist>]` — the same distance plus line-of-sight test the
        // `when me sees` trigger watches, asked as a state instead of an edge, so a state machine
        // can branch on sight inside an `if` (`if me sees Player by my SightDistance`).
        // `me does not see <thing>` is the negation. Port-added: Flax had the trigger and
        // `me is visible to enemy` (fog), never a "does this actor see that one" condition.
        if (toExclusive - first >= 3 && words[first].Text == "me")
        {
            int seesFrom = -1;
            bool seesNegated = false;
            if (words[first + 1].Text == "sees")
                seesFrom = first + 2;
            else if (toExclusive - first >= 5 && words[first + 1].Text == "does" &&
                     words[first + 2].Text == "not" && words[first + 3].Text == "see")
            {
                seesFrom = first + 4;
                seesNegated = true;
            }
            if (seesFrom > 0)
            {
                int byIndex = -1;
                for (int i = seesFrom; i < toExclusive; i++)
                {
                    if (words[i].Text == "by")
                    {
                        byIndex = i;
                        break;
                    }
                }
                int thingEnd = byIndex >= 0 ? byIndex : toExclusive;
                string thing = Join(words, seesFrom, thingEnd);
                if (thing.Length > 0)
                {
                    node.Kind = ConditionKind.Sees;
                    node.Thing = thing;
                    node.Negated = seesNegated;
                    if (byIndex >= 0 && byIndex + 1 < toExclusive)
                    {
                        node.HasDistance = true;
                        node.Right = ReadValue(words, byIndex + 1, toExclusive);
                    }
                    return node;
                }
            }
        }

        // `me hears "shot" by 12` / `… by my EarShot` — the qualifier is the DistanceValue rule
        // (62f), so a variable can set the hearing range.
        if (first + 4 < toExclusive && words[first].Text == "me" && words[first + 1].Text == "hears" &&
            words[first + 2].Type == TokenType.Str && words[first + 3].Text == "by" &&
            (words[first + 4].Type == TokenType.Number || words[first + 4].Type == TokenType.Word))
        {
            DistanceValue.Reading reading = DistanceValue.Read(words, first + 3);
            node.Kind = ConditionKind.Hears;
            node.Thing = words[first + 2].Text;
            node.HasDistance = true;
            if (reading.IsVariable)
                node.Right = new VariableValue
                {
                    Line = words[first].Line,
                    Owner = reading.Owner == "my" ? "my" : "",
                    Name = reading.Name,
                };
            else
                node.Distance = reading.Number;
            return node;
        }

        int isIndex = -1;
        for (int i = first; i < toExclusive; i++)
        {
            if (words[i].Text == "is")
            {
                isIndex = i;
                break;
            }
        }
        if (isIndex < 0)
            return node;

        // `Player1 Score is 3` — a per-player counter is two words naming one variable (13.7f),
        // so it is joined here; the single-word reader would take `Player1` alone and compare the
        // actor's name to a number.
        // `get variable named my StatName is higher than 3` (GTA2 language upgrade 8): the
        // left side is a value read by text name rather than a fixed variable name.
        bool dynamicLeft = false;
        {
            int namedLeft = first;
            if (DynamicNames.TryReadPrefix(words, ref namedLeft, isIndex, out string leftOwner) && namedLeft < isIndex)
            {
                node.LeftValue = new VariableNamedValue
                {
                    Line = words[first].Line,
                    Owner = leftOwner,
                    Name = ReadValue(words, namedLeft, isIndex),
                };
                node.Target = new VariableValue { Line = words[first].Line };
                dynamicLeft = true;
            }
        }
        if (dynamicLeft)
        {
            // The target is a value node now; Compare reads it instead of the empty target.
        }
        else if (TableValues.TryParseKeyRead(words, first, isIndex, out TableKeyValue leftBracket,
                     out int leftBracketNext, out _) && leftBracketNext == isIndex)
        {
            // `Respect["Zaibatsu"] is higher than 5` — bracket table read on the left side
            // (GTA2 language upgrade 1 follow-up).
            node.LeftValue = leftBracket;
            node.Target = new VariableValue { Line = words[first].Line };
            dynamicLeft = true;
        }
        else if (isIndex == first + 2 && words[first].Type == TokenType.Word &&
            Players.TryReadVariableName(words[first].Text, words[first + 1].Text, out string playerVariable))
            node.Target = new VariableValue { Line = words[first].Line, Name = playerVariable };
        else
            node.Target = ReadVariable(words, first, isIndex);
        int valueIndex = isIndex + 1;
        bool neg = valueIndex < toExclusive && words[valueIndex].Text == "not";
        int opIndex = neg ? valueIndex + 1 : valueIndex;
        if (opIndex + 2 < toExclusive && words[opIndex].Text == "in" && words[opIndex + 1].Text == "range" && words[opIndex + 2].Text == "of")
        {
            node.Subject = Join(words, first, isIndex);
            node.Negated = neg;
            // `me is in range of Enemy by my AttackRange` (66c): the optional `by <n>` overrides
            // the reach the subject's own sheet supplies, for a strike with its own reach.
            int thingIndex = opIndex + 3;
            int byIndex = -1;
            for (int i = thingIndex; i < toExclusive; i++)
            {
                if (words[i].Text == "by")
                {
                    byIndex = i;
                    break;
                }
            }
            node.Thing = Join(words, thingIndex, byIndex >= 0 ? byIndex : toExclusive);
            if (byIndex >= 0 && byIndex + 1 < toExclusive)
            {
                node.HasDistance = true;
                node.Right = ReadValue(words, byIndex + 1, toExclusive);
            }
            node.Kind = ConditionKind.InRange;
            return node;
        }
        // `me is touching any <tag>` — any actor carrying the tag is in contact, the condition half
        // of `when me touches any <tag>`. Before the generic `touching <thing>` branch, which would
        // look for an actor literally named "any <tag>".
        if (opIndex + 2 < toExclusive && words[opIndex].Text == "touching" &&
            words[opIndex + 1].Text == "any")
        {
            int tagIndex = opIndex + 2;
            int anyByIndex = -1;
            for (int i = tagIndex + 1; i < toExclusive; i++)
            {
                if (words[i].Text == "by")
                {
                    anyByIndex = i;
                    break;
                }
            }
            string tag = Join(words, tagIndex, anyByIndex >= 0 ? anyByIndex : toExclusive);
            if (tag.Length > 0)
            {
                node.Kind = ConditionKind.TouchingAny;
                node.Subject = Join(words, first, isIndex);
                node.Negated = neg;
                node.Tag = tag;
                if (anyByIndex >= 0 && anyByIndex + 1 < toExclusive)
                {
                    node.HasDistance = true;
                    node.Right = ReadValue(words, anyByIndex + 1, toExclusive);
                }
                return node;
            }
        }
        // Team / faction relations (GTA2 gameplay trigger upgrade): `<subject> is allied with
        // <thing>` and `<subject> is hostile to <thing>`. Read before the geometry relations so
        // the relation word is never taken for a thing name. A team is the actor's `my Team` local.
        if (opIndex + 2 < toExclusive &&
            ((words[opIndex].Text == "allied" && words[opIndex + 1].Text == "with") ||
             (words[opIndex].Text == "hostile" && words[opIndex + 1].Text == "to")))
        {
            string relationThing = Join(words, opIndex + 2, toExclusive);
            if (relationThing.Length > 0)
            {
                node.Kind = words[opIndex].Text == "allied" ? ConditionKind.Allied : ConditionKind.Hostile;
                node.Subject = Join(words, first, isIndex);
                node.Thing = relationThing;
                node.Negated = neg;
                return node;
            }
        }
        // Facing / relative geometry (GTA2 gameplay trigger upgrade): `<subject> is behind
        // <thing>`, `<subject> is in front of <thing>`, `<subject> is facing <thing>` and
        // `<subject> is facing away from <thing>`. Read before `near` / `above` / `touching` so
        // `facing` is never taken for a thing name. `is not` negates the whole test.
        if (opIndex < toExclusive && (words[opIndex].Text == "behind" || words[opIndex].Text == "facing" ||
            (words[opIndex].Text == "in" && opIndex + 2 < toExclusive &&
             words[opIndex + 1].Text == "front" && words[opIndex + 2].Text == "of")))
        {
            ConditionKind sideKind;
            int sideThing;
            if (words[opIndex].Text == "behind")
            {
                sideKind = ConditionKind.Behind;
                sideThing = opIndex + 1;
            }
            else if (words[opIndex].Text == "facing")
            {
                if (opIndex + 2 < toExclusive && words[opIndex + 1].Text == "away" &&
                    words[opIndex + 2].Text == "from")
                {
                    sideKind = ConditionKind.FacingAway;
                    sideThing = opIndex + 3;
                }
                else
                {
                    sideKind = ConditionKind.Facing;
                    sideThing = opIndex + 1;
                }
            }
            else
            {
                sideKind = ConditionKind.InFrontOf;
                sideThing = opIndex + 3;
            }
            string sideThingText = Join(words, sideThing, toExclusive);
            if (sideThingText.Length > 0)
            {
                node.Kind = sideKind;
                node.Subject = Join(words, first, isIndex);
                node.Thing = sideThingText;
                node.Negated = neg;
                return node;
            }
        }
        if (opIndex < toExclusive && (words[opIndex].Text == "near" || words[opIndex].Text == "above" || words[opIndex].Text == "touching"))
        {
            node.Subject = Join(words, first, isIndex);
            node.Negated = neg;
            string op = words[opIndex].Text;
            int thingIndex = opIndex + 1;
            int byIndex = -1;
            for (int i = thingIndex; i < toExclusive; i++)
            {
                if (words[i].Text == "by")
                {
                    byIndex = i;
                    break;
                }
            }
            int thingEnd = byIndex >= 0 ? byIndex : toExclusive;
            node.Thing = Join(words, thingIndex, thingEnd);
            if (byIndex >= 0 && byIndex + 1 < toExclusive)
            {
                node.HasDistance = true;
                node.Right = ReadValue(words, byIndex + 1, toExclusive);
            }
            node.Kind = op == "near" ? ConditionKind.Near : op == "above" ? ConditionKind.Above : ConditionKind.Touching;
            return node;
        }
        // `<me|my> is <value>` with no variable name between them — `me is climbing`, `me is
        // wandering` — is not a comparison of anything. `me` names the actor, so the target name
        // comes out empty and the gate would quietly read false forever, with nothing in the log.
        // Refuse it as unknown instead, so the loader's "not supported yet" warning names the line.
        // Everything that does read `<me> is <state>` (moving, airborne, crouched, sprinting, on
        // ground, touching wall) has already returned above.
        if (node.LeftValue == null && string.IsNullOrEmpty(node.Target.Name))
            return new ConditionNode();

        if (valueIndex < toExclusive && words[valueIndex].Text == "not")
        {
            node.Kind = ConditionKind.NotEqual;
            node.Right = ReadExpression(words, valueIndex + 1, toExclusive);
            return node;
        }
        if (valueIndex + 1 < toExclusive && words[valueIndex].Text == "higher" && words[valueIndex + 1].Text == "than")
        {
            node.Kind = ConditionKind.Higher;
            node.Right = ReadExpression(words, valueIndex + 2, toExclusive);
            return node;
        }
        if (valueIndex + 1 < toExclusive && words[valueIndex].Text == "lower" && words[valueIndex + 1].Text == "than")
        {
            node.Kind = ConditionKind.Lower;
            node.Right = ReadExpression(words, valueIndex + 2, toExclusive);
            return node;
        }
        // `greater than` / `less than` — the same comparisons in Flax's other words (its
        // shipped Inventory.events gates on `HeldCell is greater than 0`). Without the alias
        // the line degrades to an equality against the value `greater` reads as (0), which is
        // always true against an unset variable — the gate silently never gates.
        if (valueIndex + 1 < toExclusive && words[valueIndex].Text == "greater" && words[valueIndex + 1].Text == "than")
        {
            node.Kind = ConditionKind.Higher;
            node.Right = ReadExpression(words, valueIndex + 2, toExclusive);
            return node;
        }
        if (valueIndex + 1 < toExclusive && words[valueIndex].Text == "less" && words[valueIndex + 1].Text == "than")
        {
            node.Kind = ConditionKind.Lower;
            node.Right = ReadExpression(words, valueIndex + 2, toExclusive);
            return node;
        }
        node.Kind = ConditionKind.Equal;
        node.Right = ReadExpression(words, valueIndex, toExclusive);
        return node;
    }

    /// <summary>
    /// The live reach of a `by …` qualifier (62f <see cref="DistanceValue"/>): a variable is read
    /// each time the condition runs, so `me is near Enemy by my Reach` follows the weapon the actor
    /// equipped; a literal is the number the parse stored.
    /// </summary>
    private static double Reach(ConditionNode node, EventContext context)
    {
        return node.Right != null
            ? context.Evaluate(node.Right).AsNumber()
            : node.Distance;
    }

    public static bool Evaluate(ConditionNode node, EventContext context)
    {
        if (node == null)
            return false;
        if (node.Kind == ConditionKind.Group && node.Children != null)
        {
            if (node.IsAny)
            {
                for (int i = 0; i < node.Children.Count; i++)
                    if (Evaluate(node.Children[i], context))
                        return true;
                return false;
            }
            for (int i = 0; i < node.Children.Count; i++)
                if (!Evaluate(node.Children[i], context))
                    return false;
            return true;
        }
        switch (node.Kind)
        {
            case ConditionKind.Equal:
                return Compare(node, context, 0);
            case ConditionKind.NotEqual:
                return !Compare(node, context, 0);
            case ConditionKind.Higher:
                return Compare(node, context, 1);
            case ConditionKind.Lower:
                return Compare(node, context, -1);
            case ConditionKind.ThingExists:
                return context.Runtime.World.FindActor(node.Thing) != null;
            case ConditionKind.ThingMissing:
                return context.Runtime.World.FindActor(node.Thing) == null;
            case ConditionKind.Chance:
                return Rng.NextDouble() * 100.0 < node.Percent;
            case ConditionKind.KeyHeld:
                return context.Runtime.World.IsKeyHeld(node.Key);
            case ConditionKind.KeyPressed:
            {
                KeyCode code;
                return KeyNames.TryNormalize(node.Key, out code) && Input.GetKeyDown(code);
            }
            case ConditionKind.Moving:
            {
                bool moving = context.Runtime.World.IsMoving(context.Me);
                return node.Negated ? !moving : moving;
            }
            case ConditionKind.OnGround:
            {
                // The exact negation of `me is airborne`, so the pair can never both read true —
                // a plain ground ray stays "on ground" for the first frames of a take-off.
                bool onGround = !EventRuntime.IsAirborne(context);
                return node.Negated ? !onGround : onGround;
            }
            case ConditionKind.HasTag:
                return context.Runtime.World.HasTag(context.Me, node.Tag);
            case ConditionKind.TableHasKey:
            {
                bool hasKey = context.HasTableKey(node.Target, context.Evaluate(node.Right));
                return node.Negated ? !hasKey : hasKey;
            }
            case ConditionKind.Behind:
            case ConditionKind.InFrontOf:
            case ConditionKind.Facing:
            case ConditionKind.FacingAway:
            {
                object sideSubject = ResolveSubject(node.Subject, context);
                object sideTarget = ResolveRangeTarget(context, node.Thing);
                bool sideAnswer = false;
                if (sideSubject != null && sideTarget != null && !ReferenceEquals(sideSubject, sideTarget) &&
                    context.Runtime != null && context.Runtime.World != null &&
                    context.Runtime.World.TryPose(sideSubject, out double sx, out _, out double sz, out double syaw) &&
                    context.Runtime.World.TryPose(sideTarget, out double tx, out _, out double tz, out double tyaw))
                {
                    switch (node.Kind)
                    {
                        case ConditionKind.Behind:
                            sideAnswer = FacingGeometry.IsBehind(sx, sz, tx, tz, tyaw);
                            break;
                        case ConditionKind.InFrontOf:
                            sideAnswer = FacingGeometry.IsInFrontOf(sx, sz, tx, tz, tyaw);
                            break;
                        case ConditionKind.Facing:
                            sideAnswer = FacingGeometry.IsFacing(sx, sz, syaw, tx, tz);
                            break;
                        case ConditionKind.FacingAway:
                            sideAnswer = FacingGeometry.IsFacingAway(sx, sz, syaw, tx, tz);
                            break;
                    }
                }
                return node.Negated ? !sideAnswer : sideAnswer;
            }
            case ConditionKind.ObjectiveState:
            {
                EventVariables objectiveVars = context.Variables ??
                    (context.Runtime != null ? context.Runtime.Variables : null);
                bool holds = ObjectiveStateHolds(objectiveVars, node.Thing, node.Key);
                return node.Negated ? !holds : holds;
            }
            case ConditionKind.Allied:
            case ConditionKind.Hostile:
            {
                string subjectTeam = TeamFor(context, ResolveSubject(node.Subject, context));
                string targetTeam = TeamFor(context, ResolveRangeTarget(context, node.Thing));
                bool related = node.Kind == ConditionKind.Allied
                    ? Teams.Allied(subjectTeam, targetTeam)
                    : Teams.Hostile(subjectTeam, targetTeam);
                return node.Negated ? !related : related;
            }
            case ConditionKind.PlayerOnTeam:
            {
                object playerActor = EventRuntime.PlayerActor(node.PlayerId);
                bool onTeam = playerActor != null &&
                              Teams.IsOnTeam(TeamVariables(context), playerActor, node.Tag);
                return node.Negated ? !onTeam : onTeam;
            }
            case ConditionKind.Near:
            {
                object subject = ResolveSubject(node.Subject, context);
                // `nearest <thing>` / `random <thing>` (66d) pick like `in range of` does, so
                // `me is near nearest Enemy by 1.6` tests the same enemy the grab takes hold of.
                object target = ResolveRangeTarget(context, node.Thing);
                double dist = node.HasDistance ? context.Evaluate(node.Right).AsNumber() : 2.0;
                bool near = context.Runtime.World.Distance2D(subject, target) <= dist;
                return node.Negated ? !near : near;
            }
            case ConditionKind.Above:
            {
                object subject = ResolveSubject(node.Subject, context);
                object target = ResolveRangeTarget(context, node.Thing);
                double dist = node.HasDistance ? context.Evaluate(node.Right).AsNumber() : 0.0;
                bool above = subject != null && target != null &&
                             context.Runtime.World.Height(subject) - context.Runtime.World.Height(target) >= dist;
                return node.Negated ? !above : above;
            }
            case ConditionKind.InRange:
            {
                object subject = ResolveSubject(node.Subject, context);
                object target = ResolveRangeTarget(context, node.Thing);
                // One range rule for the condition and for the `attack` order (13.7c-1): the
                // declared `my attack range`, else this unit's attack type's default (melee 0.5 m,
                // ranged 3 m). Reading it here instead of hard-coding 0.5 is what stops `me is in
                // range of …` and `OrderManager.StopDistanceFor` from disagreeing about a ranged
                // unit — the attack would close to 3 m while the condition still asked for 0.5.
                // When the subject names another actor (`Player is in range of my aim target`),
                // the reach is that actor's own sheet, not the asking sheet's: the crosshair
                // asks about the Player's attack range, so the Player's `my AttackRange` decides.
                double range = node.HasDistance
                    ? context.Evaluate(node.Right).AsNumber()
                    : ReferenceEquals(subject, context.Me)
                        ? OrderManager.AttackRangeOf(context)
                        : OrderManager.AttackRangeOf(VariablesOf(context, subject), subject);
                bool inRange = subject != null && target != null &&
                               context.Runtime.World.Distance2D(subject, target) <= range;
                return node.Negated ? !inRange : inRange;
            }
            case ConditionKind.Touching:
            {
                object subject = ResolveSubject(node.Subject, context);
                // `other`, `me`, `nearest <thing>` and tags resolve like the subject side, so
                // `me is touching other` works inside blocks that push `other`.
                object target = ResolveRangeTarget(context, node.Thing);
                IEventWorld world = context.Runtime != null ? context.Runtime.World : null;
                bool touching = world != null && subject != null && target != null &&
                                world.IsTouching(subject, target);
                // `me is touching <material>`: the same word also matches a collider whose
                // physics material carries that name, the way `when me touches <material>`
                // does, even when no actor is named it (a bare ground plane with Grass).
                if (!touching && world != null && subject != null && !string.IsNullOrEmpty(node.Thing))
                {
                    double reach = node.HasDistance
                        ? context.Evaluate(node.Right).AsNumber()
                        : 0.5;
                    touching = ActorRefs.TryMaterialContact(world, subject, node.Thing, reach + 2.0,
                        candidate => node.HasDistance
                            ? world.Distance2D(subject, candidate) <= reach
                            : world.IsTouching(subject, candidate), out _);
                }
                return node.Negated ? !touching : touching;
            }
            case ConditionKind.TouchingAny:
            {
                object subject = ResolveSubject(node.Subject, context);
                bool touching = false;
                if (subject != null && context.Runtime != null && context.Runtime.World != null)
                {
                    double reach = node.HasDistance
                        ? context.Evaluate(node.Right).AsNumber()
                        : 0.0;
                    IEventWorld world = context.Runtime.World;
                    // A prefab may tag its own child parts; touching yourself is not contact.
                    touching = ActorRefs.TryTagContact(world, node.Tag, subject,
                        candidate => node.HasDistance
                            ? world.Distance2D(subject, candidate) <= reach
                            : world.IsTouching(subject, candidate), out _);
                }
                return node.Negated ? !touching : touching;
            }
            case ConditionKind.BagHas:
            {
                Inventory bag = context.Runtime.InventoryOf(context.Me);
                return bag != null && bag.Has(node.Thing);
            }
            case ConditionKind.BagRoom:
            {
                bool room = string.IsNullOrEmpty(node.Thing)
                    ? context.Runtime.BagHasRoomAny(context.Me,
                        context.Sheet != null ? context.Sheet.Variables : null)
                    : context.Runtime.BagHasRoom(context.Me,
                        context.Sheet != null ? context.Sheet.Variables : null, node.Thing);
                return node.Negated ? !room : room;
            }
            case ConditionKind.Sees:
            {
                if (context.Me == null)
                    return false;
                object seen = ResolveRangeTarget(context, node.Thing);
                double reach = node.HasDistance ? context.Evaluate(node.Right).AsNumber() : 8.0;
                bool sees = seen != null &&
                            context.Runtime.World.Distance2D(context.Me, seen) <= reach &&
                            EventRuntime.WithinSightFieldOfView(
                                context.Variables ?? context.Runtime.Variables, context.Me, seen) &&
                            context.Runtime.World.CanSee(context.Me, seen);
                return node.Negated ? !sees : sees;
            }
            case ConditionKind.Hears:
            {
                if (context.Me == null)
                    return false;
                float dist = node.HasDistance ? (float)Reach(node, context) : float.MaxValue;
                bool heard = EventRuntime.Heard(node.Thing, context.Me.transform.position, dist);
                return node.Negated ? !heard : heard;
            }
            case ConditionKind.CellOccupied:
            {
                if (context.Runtime == null || context.Runtime.World == null)
                    return false;
                EventVariables gridVars = context.Variables ?? context.Runtime.Variables;
                double size = EventRuntime.ArcadeCellSize(gridVars, context.Me);
                long cx = EventRuntime.CellCoordinate(node.CellX, context);
                long cz = EventRuntime.CellCoordinate(node.CellZ, context);
                bool occupied = context.Runtime.CellOccupiedAt(cx, cz, node.Thing, context.Me, size);
                return node.Negated ? !occupied : occupied;
            }
            case ConditionKind.Fits:
            {
                if (context.Runtime == null || context.Runtime.World == null || context.Me == null)
                    return false;
                EventVariables fitVars = context.Variables ?? context.Runtime.Variables;
                double size = EventRuntime.ArcadeCellSize(fitVars, context.Me);
                long cx = node.HasTargetCell
                    ? EventRuntime.CellCoordinate(node.CellX, context)
                    : EventRuntime.CellIndexOf(context.Me.transform.position.x, size);
                long cz = node.HasTargetCell
                    ? EventRuntime.CellCoordinate(node.CellZ, context)
                    : EventRuntime.CellIndexOf(context.Me.transform.position.z, size);
                bool fits = context.Runtime.FitsAt(fitVars, context.Me, cx, cz, size);
                return node.Negated ? !fits : fits;
            }
            case ConditionKind.Capturing:
                return EventRuntime.Capturing;
            case ConditionKind.SaveSlotExists:
                return SaveGames.SlotExists(node.Thing);
            case ConditionKind.PlayerNear:
            {
                if (context.Me == null)
                    return false;
                float dist = node.HasDistance ? (float)Reach(node, context) : float.MaxValue;
                bool near = EventRuntime.PlayerNear(node.PlayerId, context.Me.transform.position, dist);
                return node.Negated ? !near : near;
            }
            case ConditionKind.PlayerPressed:
                return EventRuntime.PlayerActionDown(node.PlayerId, node.Thing);
            case ConditionKind.PlayerHeld:
                return EventRuntime.PlayerActionHeld(node.PlayerId, node.Thing);
            case ConditionKind.Airborne:
            {
                // A take-off in flight, or nothing solid underfoot (Flax's Altitude/ground pair),
                // so walking off a ledge reads airborne too.
                bool airborne = EventRuntime.IsAirborne(context);
                return node.Negated ? !airborne : airborne;
            }
            case ConditionKind.TouchingWall:
            {
                double headingX, headingZ;
                bool touching = context.Runtime != null &&
                       context.Runtime.World.IsTouchingWall(context.Me, out headingX, out headingZ);
                return node.Negated ? !touching : touching;
            }
            case ConditionKind.Crouched:
            {
                bool crouched = context.Sheet != null && context.Sheet.Crouched;
                return node.Negated ? !crouched : crouched;
            }
            case ConditionKind.Sprinting:
            {
                bool sprinting = context.Sheet != null && context.Sheet.Sprinting;
                return node.Negated ? !sprinting : sprinting;
            }
            case ConditionKind.Climbing:
            {
                bool climbing = context.Sheet != null && context.Sheet.Climb != null;
                return node.Negated ? !climbing : climbing;
            }
            case ConditionKind.Wandering:
            {
                bool wandering = context.Sheet != null && context.Sheet.Wander != null;
                return node.Negated ? !wandering : wandering;
            }
            case ConditionKind.Still:
            {
                bool still = context.Sheet != null && context.Sheet.Still;
                return node.Negated ? !still : still;
            }
            case ConditionKind.WeaponIs:
            {
                bool same = string.Equals(context.ReadMy(WeaponData.CurrentWeaponVariable).AsText(), node.Thing,
                    System.StringComparison.OrdinalIgnoreCase);
                return node.Negated ? !same : same;
            }
            case ConditionKind.AmmoIs:
            {
                string weapon = node.Thing;
                if (weapon.StartsWith("my ", System.StringComparison.OrdinalIgnoreCase))
                    weapon = context.ReadMy(weapon.Substring(3)).AsText();
                double held = WeaponData.ReadAmmo(context, weapon);
                double wanted = context.Evaluate(node.Right).AsNumber();
                bool same = System.Math.Abs(held - wanted) < 0.0001;
                return node.Negated ? !same : same;
            }
            case ConditionKind.Reloading:
            {
                bool reloading = context.Runtime != null && context.Runtime.Timers != null &&
                                 context.Runtime.Timers.Remaining(context.Me, Game.Cooldowns.ReloadTimer) > 0;
                return node.Negated ? !reloading : reloading;
            }
            case ConditionKind.SkillLearned:
            {
                bool learned = context.Sheet != null &&
                               SkillTree.ReadLevel(context.Variables, context.Me, node.Thing) > 0;
                return node.Negated ? !learned : learned;
            }
            case ConditionKind.SkillMaxed:
            {
                bool maxed = context.Sheet != null &&
                             SkillTree.IsMaxed(context.Variables, context.Me, node.Thing);
                return node.Negated ? !maxed : maxed;
            }
            case ConditionKind.AimIsUnit:
            {
                TargetingSession session = context.Runtime != null
                    ? context.Runtime.AimSessionOf(context.Me)
                    : null;
                bool unit = session != null && session.HasPick && session.PickIsUnit;
                return node.Negated ? !unit : unit;
            }
            case ConditionKind.CooldownReady:
            {
                // A timer that was never started is ready, so a sheet needs no setup line.
                bool ready = context.Runtime == null || context.Runtime.Timers == null ||
                             context.Runtime.Timers.Ready(context.Me, node.Thing);
                return node.Negated ? !ready : ready;
            }
            case ConditionKind.UnitIs:
            {
                bool same = UnitTypes.Is(context, node.Thing);
                return node.Negated ? !same : same;
            }
            case ConditionKind.AttackTypeIs:
            {
                // Melee is the answer for a sheet that never wrote `my attack type`, exactly as
                // `OrderManager.AttackRangeOf` treats it.
                EventVariables attackVars = context.Sheet != null ? context.Sheet.Variables : null;
                bool ranged = OrderManager.IsRanged(attackVars, context.Me);
                bool isType = node.Thing == "ranged" ? ranged : !ranged;
                return node.Negated ? !isType : isType;
            }
            case ConditionKind.MyTypeIs:
            {
                EventVariables typeVars = context.Sheet != null ? context.Sheet.Variables : null;
                string actual = EnemyTypes.TypeOf(typeVars, context.Me);
                bool same = !string.IsNullOrEmpty(actual) &&
                            string.Equals(actual, node.Thing, System.StringComparison.OrdinalIgnoreCase);
                return node.Negated ? !same : same;
            }
            case ConditionKind.TextIs:
            {
                string actual = EventRuntime.TextOf(context, node.Thing);
                bool same = actual != null && string.Equals(actual,
                    context.Evaluate(node.Right).AsText(),
                    System.StringComparison.Ordinal);
                return node.Negated ? !same : same;
            }
            case ConditionKind.ProgressIs:
            {
                double progress;
                if (!EventRuntime.ProgressOf(context, node.Thing, out progress))
                    return false;
                double wanted = context.Evaluate(node.Right).AsNumber();
                // `set progress of` reads a value above 1 as a percentage, so the condition does
                // the same and the write and the read cannot disagree.
                if (wanted > 1)
                    wanted /= 100.0;
                bool same = System.Math.Abs(progress - wanted) <= 0.0001;
                return node.Negated ? !same : same;
            }
            case ConditionKind.SliderIs:
            {
                double value;
                if (!EventRuntime.SliderOf(context, node.Thing, out value))
                    return false;
                double wanted = context.Evaluate(node.Right).AsNumber();
                bool same = System.Math.Abs(value - wanted) <= 0.0001;
                return node.Negated ? !same : same;
            }
            case ConditionKind.AnimIs:
            {
                ValueBox wanted = context.Evaluate(node.Right);
                ValueBox actual;
                if (!EventRuntime.AnimParamOf(context, node.Subject, node.Thing, AnimParams.WantsBoolean(wanted), out actual))
                    return false;
                bool same = AnimParams.Same(actual, wanted);
                return node.Negated ? !same : same;
            }
            case ConditionKind.ButtonDisabled:
            {
                bool disabled = EventRuntime.ButtonDisabled(context, node.Thing);
                return node.Negated ? !disabled : disabled;
            }
            case ConditionKind.Focused:
            {
                bool focused = EventRuntime.UiFocused(context, node.Thing);
                return node.Negated ? !focused : focused;
            }
            case ConditionKind.ButtonPressed:
            {
                bool pressed = EventRuntime.UiButtonPressed(context, node.Thing, false);
                return node.Negated ? !pressed : pressed;
            }
            case ConditionKind.ButtonReleased:
            {
                bool released = EventRuntime.UiButtonPressed(context, node.Thing, true);
                return node.Negated ? !released : released;
            }
            case ConditionKind.ParticlePlaying:
            {
                bool playing = context.Runtime != null && EventRuntime.ParticlePlaying(context, node.Thing);
                return node.Negated ? !playing : playing;
            }
            case ConditionKind.TargetIs:
            {
                bool same = AirTargeting.IsType(context, AirTargeting.TargetOf(context), node.Thing);
                return node.Negated ? !same : same;
            }
            case ConditionKind.Selected:
            {
                object subject = ResolveSubject(node.Subject, context);
                bool selectedHere = context.Runtime != null && context.Runtime.Selection.IsSelected(subject);
                return node.Negated ? !selectedHere : selectedHere;
            }
            case ConditionKind.SelectionCountIs:
            {
                if (context.Runtime == null)
                    return false;
                double wanted = context.Evaluate(node.Right).AsNumber();
                return context.Runtime.Selection.Count == (int)wanted;
            }
            case ConditionKind.ControlGroupAssigned:
                return context.Runtime != null &&
                       context.Runtime.Selection.IsControlGroupAssigned(node.Group);
            case ConditionKind.SelectionShape:
            {
                if (context.Runtime == null)
                    return false;
                IReadOnlyList<object> selected = context.Runtime.Selection.Selected;
                bool all;
                if (string.Equals(node.Thing, "units", System.StringComparison.OrdinalIgnoreCase))
                    all = SelectionInfo.AllUnits(selected, context.Runtime.IsBuildingActor);
                else if (string.Equals(node.Thing, "buildings", System.StringComparison.OrdinalIgnoreCase))
                    all = SelectionInfo.AllBuildings(selected, context.Runtime.IsBuildingActor);
                else
                    all = SelectionInfo.AllKind(selected, context.Runtime.KindOfActor, node.Thing);
                return node.Negated ? !all : all;
            }
            case ConditionKind.SelectionKindIs:
            {
                if (context.Runtime == null)
                    return false;
                IReadOnlyList<object> selected = context.Runtime.Selection.Selected;
                object first = node.Subject == "building"
                    ? SelectionInfo.FirstBuilding(selected, context.Runtime.IsBuildingActor)
                    : SelectionInfo.FirstUnit(selected, context.Runtime.IsBuildingActor);
                string kind = first != null ? context.Runtime.KindOfActor(first) : "";
                bool same = SelectionInfo.SameKind(kind, node.Thing);
                return node.Negated ? !same : same;
            }
            case ConditionKind.CanAttack:
            {
                string type = AirTargeting.Canonical(node.Thing);
                bool can;
                if (type != null)
                    can = AirTargeting.CanAttackType(context, type);
                else
                {
                    object target = node.Thing == AirTargeting.Pronoun
                        ? AirTargeting.TargetOf(context)
                        : ResolveSubject(node.Thing, context);
                    can = Matchups.CanAttackTarget(context, target);
                }
                return node.Negated ? !can : can;
            }
            case ConditionKind.CanAfford:
            {
                EventVariables economy = context.Sheet != null ? context.Sheet.Variables : null;
                bool affordable = ResourceManager.CanAfford(economy, node.Thing);
                return node.Negated ? !affordable : affordable;
            }
            case ConditionKind.CanTrainUnit:
            {
                // Exactly the manager's own answer for both refusal reasons — the queue cap and the
                // bank — so the button and the verb cannot disagree. Without a runtime or an acting
                // building there is no queue to ask about, so the card stays greyed.
                EventVariables economy = context.Sheet != null ? context.Sheet.Variables : null;
                int player = (int)RightClickOrders.PlayerOf(economy, context.Me);
                ProductionManager production = context.Runtime != null ? context.Runtime.Production : null;
                bool canTrain = production != null && context.Me != null && production.CanStart(economy,
                    context.Me, context.Runtime.BuildingNameOf(context.Me), node.Thing, player);
                return node.Negated ? !canTrain : canTrain;
            }
            case ConditionKind.CanResearchUpgrade:
            {
                // The manager's own four refusals, so the button and the verb cannot disagree.
                EventVariables economy = context.Sheet != null ? context.Sheet.Variables : null;
                int player = (int)RightClickOrders.PlayerOf(economy, context.Me);
                ResearchManager research = context.Runtime != null ? context.Runtime.Research : null;
                bool canResearch = research != null && context.Me != null && research.CanResearch(economy,
                    context.Me, context.Runtime.BuildingNameOf(context.Me), node.Thing, player);
                return node.Negated ? !canResearch : canResearch;
            }
            case ConditionKind.QueueHasRoom:
            {
                EventVariables economy = context.Sheet != null ? context.Sheet.Variables : null;
                ProductionManager production = context.Runtime != null ? context.Runtime.Production : null;
                bool room = production != null && context.Me != null &&
                            production.CanEnqueue(economy, context.Me);
                return node.Negated ? !room : room;
            }
            case ConditionKind.UnderConstruction:
            {
                object subject = ResolveSubject(node.Subject, context);
                ConstructionManager construction = context.Runtime != null ? context.Runtime.Construction : null;
                bool answer = construction != null && construction.IsUnderConstruction(subject);
                return node.Negated ? !answer : answer;
            }
            case ConditionKind.ProductionIdle:
            case ConditionKind.ProductionProducing:
            {
                object subject = ResolveSubject(node.Subject, context);
                ProductionManager production = context.Runtime != null ? context.Runtime.Production : null;
                bool idle = production != null && production.IsIdle(subject);
                bool answer = node.Kind == ConditionKind.ProductionIdle ? idle : production != null && !idle;
                return node.Negated ? !answer : answer;
            }
            case ConditionKind.HasBuildQueue:
            {
                object subject = ResolveSubject(node.Subject, context);
                ProductionManager production = context.Runtime != null ? context.Runtime.Production : null;
                bool answer = production != null && production.HasQueue(subject);
                return node.Negated ? !answer : answer;
            }
            case ConditionKind.PlayerExists:
            {
                // The slot's body, bound once per tick from a live sheet named `Player<n>` — the
                // same lookup `send message … to player n` uses, so the two cannot disagree.
                bool exists = EventRuntime.PlayerActor(node.PlayerId) != null;
                return node.Negated ? !exists : exists;
            }
            case ConditionKind.PlayerHasTag:
            {
                object actor = EventRuntime.PlayerActor(node.PlayerId);
                bool has = actor != null && context.Runtime != null &&
                           context.Runtime.World != null && context.Runtime.World.HasTag(actor, node.Tag);
                return node.Negated ? !has : has;
            }
            case ConditionKind.AllPlayersDead:
            {
                bool dead = EventRuntime.AllJoinedPlayersDead();
                return node.Negated ? !dead : dead;
            }
            case ConditionKind.InVehicle:
            case ConditionKind.Driving:
            {
                bool answer = context.Runtime != null && context.Me != null &&
                              (node.Kind == ConditionKind.InVehicle
                                  ? context.Runtime.IsInVehicle(context.Me)
                                  : context.Runtime.IsDriving(context.Me));
                return node.Negated ? !answer : answer;
            }
            case ConditionKind.InShadow:
            case ConditionKind.InLight:
            {
                bool shadow = context.Runtime != null && context.Me != null &&
                              context.Runtime.ActorInShadow(context.Me);
                bool answer = node.Kind == ConditionKind.InShadow ? shadow : !shadow;
                return node.Negated ? !answer : answer;
            }
            case ConditionKind.IsHidden:
            case ConditionKind.IsVisibleToEnemy:
            {
                FogOfWarManager fog = context.Runtime != null ? context.Runtime.Fog : null;
                object subject = ResolveSubject(node.Subject, context);
                bool answer = fog != null && (node.Kind == ConditionKind.IsHidden
                    ? fog.IsHidden(subject)
                    : fog.IsVisibleToEnemy(subject));
                return node.Negated ? !answer : answer;
            }
            case ConditionKind.EnoughFor:
            {
                // A building with no cost variable is always covered.
                EventVariables economy = context.Sheet != null ? context.Sheet.Variables : null;
                if (!ResourceManager.TryCost(economy, node.Thing, node.Resource, out double cost))
                    return true;
                return ResourceManager.ReadNumber(economy, node.Resource) >= cost;
            }
            default:
                return false;
        }
    }

    /// <summary>`objective "<id>" is pending|completed|failed`: true only for a staged objective
    /// whose `Objective_<id>_State` global is that state (0 pending, 1 complete, 2 failed). An
    /// objective nobody staged reads false for all three.</summary>
    internal static bool ObjectiveStateHolds(EventVariables variables, string id, string state)
    {
        if (!Quests.Exists(variables, id))
            return false;
        int value = Quests.StateOf(variables, id);
        switch (state)
        {
            case "pending": return value == Quests.StatePending;
            case "completed": return value == Quests.StateComplete;
            case "failed": return value == Quests.StateFailed;
            default: return false;
        }
    }

    internal static object ResolveSubject(string subject, EventContext context)
    {
        return ActorRefs.ResolveSubject(context.Runtime != null ? context.Runtime.World : null,
            context.Me, context.Other, subject,
            // A block parameter holding an actor (`run ... with target`) stands for that actor.
            name => EventRuntime.ScratchActorBox(context, name));
    }

    /// <summary>
    /// The target side of `… is in range of &lt;target&gt;` (66a): `my aim target` / `my aim` /
    /// `aim target` / `aim` is the unit the last `aim` pick landed on — the same session
    /// `my aim target` reads, so a crosshair sheet with no aim of its own sees the Player's pick —
    /// and anything else is a scene actor name.
    /// </summary>
    internal static object ResolveRangeTarget(EventContext context, string thing)
    {
        if (thing == "my aim target" || thing == "my aim" || thing == "aim target" || thing == "aim")
        {
            TargetingSession session = context.Runtime != null ? context.Runtime.AimSessionOf(context.Me) : null;
            return session != null && session.HasPick ? session.PickActor : null;
        }
        // `nearest <thing>` / `random <thing>` (66c) picks among the actors carrying that name or
        // tag, the same rule `damage` and `goto` use; anything else is a plain actor name, or
        // `me` / `other`.
        EventRuntime runtime = context.Runtime;
        IEventWorld world = runtime != null ? runtime.World : null;
        return ActorRefs.ResolveConditionTarget(world, context.Me, context.Other, thing,
            name => EventRuntime.ScratchActorBox(context, name),
            owner => runtime != null ? runtime.NearestPlayer(owner as GameObject) : null,
            (resolvedName, random) => EventRuntime.WarnNoThing(runtime, resolvedName, random));
    }

    /// <summary>The variables of the sheet driving <paramref name="actor"/> (its own `my …`
    /// store), for a condition whose subject is another actor. Null when that actor has no sheet,
    /// which the attack-range read treats as the melee default. An actor that is not an engine
    /// object (a headless test) reads the run's shared store, where every live sheet's locals are.
    /// </summary>
    private static EventVariables VariablesOf(EventContext context, object actor)
    {
        if (context == null || actor == null)
            return null;
        if (!(actor is GameObject))
            return context.Runtime != null ? context.Runtime.Variables : null;
        GameObject go = actor as GameObject;
        SheetInstance sheet = !ReferenceEquals(go, null) && context.Runtime != null
            ? context.Runtime.SheetForActor(go)
            : null;
        return sheet != null ? sheet.Variables : null;
    }

    /// <summary>The variable store team reads use: the acting sheet's, else the shared
    /// runtime store, the same pair the objective conditions read.</summary>
    private static EventVariables TeamVariables(EventContext context)
    {
        return context.Variables ?? (context.Runtime != null ? context.Runtime.Variables : null);
    }

    /// <summary>An actor's team from its `my Team` local. A scene actor whose own sheet keeps a
    /// separate store is asked as a fallback, so a team set on that sheet is still found.</summary>
    private static string TeamFor(EventContext context, object actor)
    {
        if (actor == null)
            return "";
        EventVariables vars = TeamVariables(context);
        string team = Teams.TeamOf(vars, actor);
        if (team.Length == 0 && context.Runtime != null && actor is GameObject go)
        {
            SheetInstance sheet = context.Runtime.SheetForActor(go);
            if (sheet != null && !ReferenceEquals(sheet.Variables, vars))
                team = Teams.TeamOf(sheet.Variables, actor);
        }
        return team;
    }

    private static bool Compare(ConditionNode node, EventContext context, int mode)
    {
        ValueBox left = node.LeftValue != null ? context.Evaluate(node.LeftValue) : context.Read(node.Target);
        ValueBox right = context.Evaluate(node.Right);
        if (left.Kind == ValueKind.Text || right.Kind == ValueKind.Text)
        {
            bool equal = string.Equals(left.AsText(), right.AsText(), System.StringComparison.Ordinal);
            return mode == 0 ? equal : !equal;
        }
        double a = left.AsNumber();
        double b = right.AsNumber();
        if (mode == 0)
            return a == b;
        if (mode == 1)
            return a > b;
        return a < b;
    }
}