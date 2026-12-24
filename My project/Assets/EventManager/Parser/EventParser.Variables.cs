using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>ReadVariable: resolves one variable reference, including owners (my / other's / global) and field syntax.</summary>
    public partial class EventParser
    {
        private VariableValue ReadVariable(List<Token> words, ref int index, int flagLine, string afterWhat)
        {
            if (index >= words.Count)
                throw new ParseException($"after {afterWhat} there must come a variable name — like `Score` or `my health`", flagLine);
            var t = words[index];
            if (t.Type != TokenType.Word)
            {
                string kind = t.Type == TokenType.Number ? "a number" : t.Type == TokenType.Str ? "quoted text" : DescribeWord(t);
                throw new ParseException($"{kind} can't be a variable — variables are named things, like `Score` or `my health`", t.Line);
            }
            if (t.Text == "my")
            {
                // `my position x` / `my rotation y` / `my scale z` / `my pitch` / `my yaw` /
                // `my roll` — direct transform read and write targets.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    TransformValues.IsFieldWord(words[index + 1].Text) &&
                    TransformValues.IsAxisWord(words[index + 2].Text))
                {
                    string transformName = words[index + 1].Text.ToLowerInvariant() + " " +
                                           words[index + 2].Text.ToLowerInvariant();
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = transformName };
                }
                if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                    TransformValues.IsAngleAlias(words[index + 1].Text))
                {
                    string angleName = words[index + 1].Text.ToLowerInvariant();
                    index += 2;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = angleName };
                }
                // `my "stim" time left` — the seconds a buff still has (Task 27 Part C).
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Str &&
                    words[index + 2].Text == "time" && words[index + 3].Text == "left")
                {
                    string buffName = words[index + 1].Text;
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = Buffs.TimeLeftName(buffName) };
                }
                // `my "stim" cooldown` — the seconds left on a shared timer (Task 27 Part E).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Str &&
                    words[index + 2].Text == "cooldown")
                {
                    string timerName = words[index + 1].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = Cooldowns.VariableName(timerName) };
                }
                // `my "Fire Mastery" level` — this actor's level in a skill tree node (Task 54 Part B).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Str &&
                    words[index + 2].Text == "level")
                {
                    string skillName = words[index + 1].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "skill level " + skillName };
                }
                // `my game file` — the active scene-wide global sheet name (Task 23). It is one
                // project-wide setting, so the read answers the global the bridge keeps in sync.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "game" && words[index + 2].Text == "file")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Name = GameFile.Variable };
                }
                // `my cursor` — the cursor in effect right now (Task 48 Part E). It reads the
                // global the bridge keeps in sync each frame, so a condition can compare it and
                // `when my cursor changes` can watch it with the ordinary changes trigger.
                if (index + 1 < words.Count && words[index].Type == TokenType.Word &&
                    words[index].Text == "my" && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "cursor")
                {
                    index += 2;
                    return new VariableValue { Line = t.Line, Owner = "", Name = EventRuntime.CursorGlobal };
                }
                // `my Cursor fps` / `my Cursor hotspot` / `my Cursor fallback` / `my Cursor image`
                // — the settings a cursor actor carries for its own art (Task 48 Part C). They
                // are one variable each, so `set my Cursor fps to 12` lands on that actor.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word && words[index + 1].Text == "Cursor")
                {
                    string cursorVariable = null;
                    switch (words[index + 2].Text)
                    {
                        case "fps": cursorVariable = CursorVariables.FpsVariable; break;
                        case "hotspot": cursorVariable = CursorVariables.HotspotVariable; break;
                        case "fallback": cursorVariable = CursorVariables.FallbackVariable; break;
                        case "image": cursorVariable = CursorVariables.ImageVariable; break;
                    }
                    if (cursorVariable != null)
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = cursorVariable };
                    }
                }
                // `my bag count of <thing>` — how many of that item the bag holds (Task_FPS
                // Phase 6 Part A), the number `my bag` shows as `x2`. It is stored as one read
                // (the prefix plus the item name) and answered by `EventContext.ReadMy`, the same
                // way `my "Fire Mastery" level` carries its skill in the name.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "bag" &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "count" &&
                    words[index + 3].Type == TokenType.Word && words[index + 3].Text == "of")
                {
                    if (index + 4 >= words.Count || words[index + 4].Type != TokenType.Word)
                        throw new ParseException(
                            "`my bag count of` needs an item name \u2014 like `my bag count of Sword`", t.Line);
                    string countedItem = words[index + 4].Text;
                    index += 5;
                    return new VariableValue
                    {
                        Line = t.Line,
                        Owner = "my",
                        Name = EventRuntime.BagCountPrefix + countedItem,
                    };
                }
                // `my bag has room` — the thing-less form: 1 when anything at all would fit.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "bag" &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "has" &&
                    words[index + 3].Type == TokenType.Word && words[index + 3].Text == "room" &&
                    !(index + 4 < words.Count && words[index + 4].Type == TokenType.Word && words[index + 4].Text == "for"))
                {
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "bag room" };
                }
                // `my bag has room for <thing>` — 1 when one more of that item would fit the
                // grid (footprint and stacking trial-placed on a copy), else 0. Same
                // prefix-read shape as `bag count of`, answered by `ReadMy`.
                if (index + 4 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 1].Text == "bag" &&
                    words[index + 2].Type == TokenType.Word && words[index + 2].Text == "has" &&
                    words[index + 3].Type == TokenType.Word && words[index + 3].Text == "room" &&
                    words[index + 4].Type == TokenType.Word && words[index + 4].Text == "for")
                {
                    if (index + 5 >= words.Count || words[index + 5].Type != TokenType.Word)
                        throw new ParseException(
                            "`my bag has room for` needs an item name — like `my bag has room for Sword`", t.Line);
                    string roomItem = words[index + 5].Text;
                    index += 6;
                    return new VariableValue
                    {
                        Line = t.Line,
                        Owner = "my",
                        Name = EventRuntime.BagRoomPrefix + roomItem,
                    };
                }
                // `my mouse delta x` / `my mouse delta y` — pointer movement this tick in pixels
                // (input / session extras), the same read as the bare spelling.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word && words[index + 3].Type == TokenType.Word &&
                    words[index + 1].Text == "mouse" && words[index + 2].Text == "delta" &&
                    (words[index + 3].Text == "x" || words[index + 3].Text == "y"))
                {
                    string mouseAxis = words[index + 3].Text;
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "mouse delta " + mouseAxis };
                }
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word)
                {
                    string pair = words[index + 1].Text + " " + words[index + 2].Text;
                    // `my aim x` / `my aim z` / `my aim target` — the target-pick result
                    // (Task 27 Part A), read as one variable like the order state.
                    // `my selected unit` / `my selected building` / `my selected kind` /
                    // `my selected count` — the selection as a value (Task 29 Part D), read like
                    // the order state so an expression and a condition see the same thing.
                    // `my train time` / `my queue cap` — the production read-outs a command card
                    // shows (Task 29 Part E).
                    if (pair == "train time" || pair == "queue cap" ||
                        pair == "queue count" || pair == "train left")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = pair };
                    }
                    // `my skill points` — this actor's unspent skill points (Task 54 Part B).
                    if (pair == "skill points")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = "SkillPoints" };
                    }
                    // `my bag items` — the carried instances by their display names (Task 37 F11).
                    if (pair == "bag items")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = pair };
                    }
                    // `my state time` / `my old state` / `my previous state` — state timing and
                    // the state just left (GTA2 gameplay trigger upgrade), read as one variable.
                    if (pair == "current order" || pair == "order target" || pair == "order queue" ||
                        pair == "aim x" || pair == "aim z" || pair == "aim target" ||
                        pair == "selected unit" || pair == "selected building" ||
                        pair == "selected kind" || pair == "selected count" ||
                        pair == "cell x" || pair == "cell z" ||
                        pair == "state time" || pair == "old state" || pair == "previous state" ||
                        pair == "noise level" || pair == "vehicle speed" || pair == "vehicle health" ||
                        pair == "selection count")
                    {
                        index += 3;
                        return new VariableValue { Line = t.Line, Owner = "my", Name = pair };
                    }
                }
                // `my vehicle max health` (GTA2 §7, Part B): the bound vehicle's MaxHealth stat.
                if (index + 3 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word && words[index + 3].Type == TokenType.Word &&
                    words[index + 1].Text == "vehicle" && words[index + 2].Text == "max" &&
                    words[index + 3].Text == "health")
                {
                    index += 4;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "vehicle max health" };
                }
                // `my camera zoom` / `my camera position` — the RTS camera state (Task 26
                // Part D), read as one variable like `my attack range`.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "camera" &&
                    (words[index + 2].Text == "zoom" || words[index + 2].Text == "position"))
                {
                    string cameraName = "camera " + words[index + 2].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = cameraName };
                }
                // `my attack type` — RTS melee/ranged (Task 23 Part A).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "attack" && words[index + 2].Text == "type")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = AttackTypes.Variable };
                }
                // `my unit type` — RTS land/air/sea (Task 22 Part A).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "unit" && words[index + 2].Text == "type")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = UnitTypes.Variable };
                }
                // `my picked choice` — the dialogue branch index (Task 35 Part C). One variable
                // with a space, so a sheet may write it by hand as well as read it.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "picked" && words[index + 2].Text == "choice")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = ChoiceManager.PickedVariable };
                }
                // `my attack range` — the distance an attack stops at (Task 21 Part A).
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    words[index + 1].Text == "attack" && words[index + 2].Text == "range")
                {
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = "attack range" };
                }
                // `my Max Health` / `my Max Shield` — a multiword health stat is one variable
                // (Task 18 Part G), so it is joined before the single-word rule takes `Max`.
                if (index + 2 < words.Count && words[index + 1].Type == TokenType.Word &&
                    words[index + 2].Type == TokenType.Word &&
                    HealthManager.TryStat(words[index + 1].Text + " " + words[index + 2].Text, out _))
                {
                    string pairName = words[index + 1].Text + " " + words[index + 2].Text;
                    index += 3;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = pairName };
                }
                if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word)
                {
                    var name = words[index + 1];
                    index += 2;
                    return new VariableValue { Line = t.Line, Owner = "my", Name = name.Text };
                }
                throw new ParseException("`my` needs a variable name right after it — like `my health`", t.Line);
            }
            // `count of <thing> [in row <n> | in column <n>]` (Task 65.1) — how many live actors
            // match that name (numbered clones included) or tag now, optionally on one grid row
            // (cell Z == n) or column (cell X == n). Carried in the variable name after the
            // prefix and answered by `EventContext.Read`. The line index may be a number,
            // `my <var>`, a global, or arithmetic over them, read live on every use.
            if (t.Text == "count" && index + 1 < words.Count &&
                words[index + 1].Type == TokenType.Word && words[index + 1].Text == "of")
            {
                int scan = index + 2;
                var thingParts = new List<string>();
                while (scan < words.Count && words[scan].Type == TokenType.Word &&
                       !global::EventRuntime.IsCountStopWord(words[scan].Text) &&
                       !global::EventRuntime.IsCellOperator(words[scan]))
                {
                    thingParts.Add(words[scan].Text);
                    scan++;
                }
                if (thingParts.Count == 0)
                    throw new ParseException("`count of` needs a thing name — like `count of Block`", t.Line);
                string countName = global::EventRuntime.CountPrefix + string.Join(" ", thingParts);
                if (scan < words.Count && words[scan].Type == TokenType.Word && words[scan].Text == "in")
                {
                    if (scan + 2 >= words.Count || words[scan + 1].Type != TokenType.Word ||
                        (words[scan + 1].Text != "row" && words[scan + 1].Text != "column"))
                        throw new ParseException(
                            "`count of` takes `in row <n>` or `in column <n>` — like `count of Block in row 2`",
                            words[scan].Line);
                    bool column = words[scan + 1].Text == "column";
                    int exprStart = scan + 2;
                    int exprEnd = exprStart;
                    while (exprEnd < words.Count && !global::EventRuntime.IsCellOperator(words[exprEnd]))
                        exprEnd++;
                    var exprTokens = words.GetRange(exprStart, exprEnd - exprStart);
                    if (exprTokens.Count == 0 || !global::EventRuntime.TryReadCellSide(exprTokens, out _))
                        throw new ParseException(
                            "`in " + (column ? "column" : "row") +
                            "` needs a cell number or variable — like `in row my R`",
                            words[scan].Line);
                    var exprParts = new List<string>();
                    for (int k = 0; k < exprTokens.Count; k++)
                        exprParts.Add(exprTokens[k].Text);
                    countName += (column ? " in column " : " in row ") + string.Join(" ", exprParts);
                    scan = exprEnd;
                }
                index = scan;
                return new VariableValue { Line = t.Line, Name = countName };
            }
            // `description of <thing>` — an item base's Description (Task 59b), read as one
            // value like `my bag count of <thing>`: a bare item name, or `my <var>` for a
            // dynamic name (inspect-on-click reads `description of my ClickedSlot`). The
            // operand rides in the variable name after the prefix; EventContext.Read answers it.
            // `row <n> of list <thing>` (round 2 §9.5) — one runtime list row read as a value,
            // carried in the variable name like `description of …` and answered by
            // EventContext.Read. The list name may be several words; it ends at an operator.
            if (t.Text == "row" && index + 4 < words.Count &&
                words[index + 1].Type == TokenType.Number &&
                words[index + 2].Text == "of" && words[index + 3].Text == "list" &&
                words[index + 4].Type == TokenType.Word)
            {
                string rowName = "row " + words[index + 1].Text + " of list";
                int nameIndex = index + 4;
                while (nameIndex < words.Count && words[nameIndex].Type == TokenType.Word &&
                       !(words[nameIndex].Text.Length == 1 && "+-*/".IndexOf(words[nameIndex].Text[0]) >= 0))
                {
                    rowName += " " + words[nameIndex].Text;
                    nameIndex++;
                }
                index = nameIndex;
                return new VariableValue { Line = t.Line, Name = rowName };
            }
            if (t.Text == "description" && index + 1 < words.Count &&
                words[index + 1].Type == TokenType.Word && words[index + 1].Text == "of")
            {
                if (index + 2 < words.Count && words[index + 2].Type == TokenType.Word &&
                    words[index + 2].Text == "my")
                {
                    if (index + 3 >= words.Count || words[index + 3].Type != TokenType.Word)
                        throw new ParseException(
                            "`description of my` needs a variable name — like `description of my ClickedSlot`", t.Line);
                    string operand = "my " + words[index + 3].Text;
                    index += 4;
                    return new VariableValue { Line = t.Line, Name = EventRuntime.DescriptionPrefix + operand };
                }
                if (index + 2 >= words.Count || words[index + 2].Type != TokenType.Word)
                    throw new ParseException(
                        "`description of` needs an item name — like `description of Sword`", t.Line);
                string item = words[index + 2].Text;
                index += 3;
                return new VariableValue { Line = t.Line, Name = EventRuntime.DescriptionPrefix + item };
            }
            // `Player1 Score` / `Player2 Kills` — a per-player counter is written as two words
            // (Task 16 Part F). Only a player name plus a known counter (Score/Lives/Kills)
            // joins, so an ordinary `set Foo Bar` is untouched.
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                Players.TryReadVariableName(t.Text, words[index + 1].Text, out string playerVariable))
            {
                index += 2;
                return new VariableValue { Line = t.Line, Name = playerVariable };
            }
            // `Player2 ShootKey` / `Player2 ForwardButton` — a saved input binding (key or pad
            // button), so a label can show what a player presses (Task 16 input follow-ups).
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                PlayerInput.TryReadSettingName(t.Text, words[index + 1].Text, out int bindPlayer, out string bindAction, out bool bindIsButton))
            {
                string setting = bindIsButton
                    ? PlayerInput.ButtonSettingName(bindPlayer, bindAction)
                    : PlayerInput.SettingName(bindPlayer, bindAction);
                index += 2;
                return new VariableValue { Line = t.Line, Name = setting };
            }
            // `Player2 UpgradeStim` / `Player2 PistolDamage` — per-player tech and weapon values
            // (Task 27 Part B). A player name plus a capitalised name is one global, so research
            // can raise one side's levels and an upgrade can buff one side's guns.
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                Tech.TryReadVariableName(t.Text, words[index + 1].Text, out string techVariable))
            {
                index += 2;
                return new VariableValue { Line = t.Line, Name = techVariable };
            }
            // `mouse delta x` / `mouse delta y` — pointer movement this tick in pixels, x right
            // and y down positive (input / session extras).
            if (index + 2 < words.Count && t.Type == TokenType.Word && t.Text == "mouse" &&
                words[index + 1].Type == TokenType.Word && words[index + 2].Type == TokenType.Word &&
                words[index + 1].Text == "delta" &&
                (words[index + 2].Text == "x" || words[index + 2].Text == "y"))
            {
                string mouseAxis = words[index + 2].Text;
                index += 3;
                return new VariableValue { Line = t.Line, Name = "mouse delta " + mouseAxis };
            }
            // `delta time` — the scaled event clock step for this tick (same clock as timers).
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                t.Text == "delta" && words[index + 1].Text == "time")
            {
                index += 2;
                return new VariableValue { Line = t.Line, Name = "delta time" };
            }
            // Level statistics (Task 16 Part G): `kills total`, `kills Zombie`, `accuracy`,
            // `time elapsed`, `level number` and `level name`. These are lowercase words, so
            // they must be recognised before the capital-letter variable rule below.
            if (Levels.TryReadStatName(words, index, out string statName, out int statUsed))
            {
                index += statUsed;
                return new VariableValue { Line = t.Line, Name = statName };
            }
            // `Max Health` / `Max Shield` — a multiword health stat used without `my` on a
            // unit's own sheet (Task 18 Part G).
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                HealthManager.TryStat(t.Text + " " + words[index + 1].Text, out _))
            {
                string statPair = t.Text + " " + words[index + 1].Text;
                index += 2;
                return new VariableValue { Line = t.Line, Name = statPair };
            }
            // The run-together spelling `Player1Score` reads as the same variable.
            if (Players.TryReadVariableName(t.Text, out string runTogetherVariable))
            {
                index++;
                return new VariableValue { Line = t.Line, Name = runTogetherVariable };
            }
            // ... and so does `Player2UpgradeStim` / `Player2PistolDamage` (Task 27 Part B).
            if (Tech.TryReadVariableName(t.Text, out string runTogetherTech))
            {
                index++;
                return new VariableValue { Line = t.Line, Name = runTogetherTech };
            }
            // `TankHeavy SightDistance` / `Fire Mastery Cost` — a shared data-table row and field
            // written as separate words (`<Row> <Field>`). Only a run of capitalised words whose
            // last word is a table field joins, so ordinary globals are untouched and the legacy
            // run-together spelling (`TankHeavySightDistance`) keeps parsing as one word.
            if (index + 1 < words.Count && words[index + 1].Type == TokenType.Word &&
                words[index + 1].Text.Length > 0 && char.IsUpper(words[index + 1].Text[0]))
            {
                int end = index;
                int fieldEnd = -1;
                while (end + 1 < words.Count && words[end + 1].Type == TokenType.Word &&
                       words[end + 1].Text.Length > 0 && char.IsUpper(words[end + 1].Text[0]))
                {
                    end++;
                    if (DataTable.IsTableField(words[end].Text))
                        fieldEnd = end;
                }
                if (fieldEnd > index)
                {
                    var parts = new List<string>();
                    for (int i = index; i <= fieldEnd; i++)
                        parts.Add(words[i].Text);
                    index = fieldEnd + 1;
                    return new VariableValue { Line = t.Line, Name = string.Join(" ", parts) };
                }
            }
            if (!char.IsLetter(t.Text[0]) || !char.IsUpper(t.Text[0]))
                throw new ParseException($@"I can't use {DescribeWord(t)} as a variable — variables start with a capital letter, or use `my` for a per-object one (like `Score` or `my health`)", t.Line);
            index++;
            return new VariableValue { Line = t.Line, Name = t.Text };
        }
    }
}
