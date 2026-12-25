using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>The set family of statements: ParseSet and its special forms (build time, text, tooltip, state).</summary>
    public partial class EventParser
    {
        private StatementNode ParseSet(BodyLineNode line)
        {
            var words = line.Words;
            // `set objective "<id>" to "<text>"` — a mission objective (Task_FPS Phase 7), not a
            // global variable called "objective". The id is quoted like every other named thing,
            // so `set objective "reach lab" to "Reach the lab"` keeps the space in the text but
            // not in the variable name (see Quests.Canonical).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "objective")
            {
                if (words.Count < 5 || words[2].Type != TokenType.Str ||
                    words[3].Type != TokenType.Word || words[3].Text != "to")
                    throw new ParseException("`set objective` reads `set objective \"<id>\" to \"<text>\"` — the id in quotes, like `set objective \"reach_lab\" to \"Reach the lab\"`", line.Line);
                var objectiveNode = new SetObjectiveNode { Line = line.Line, Id = words[2].Text };
                int objectiveIndex = 4;
                objectiveNode.Value = ReadValue(words, ref objectiveIndex, line.Line);
                CheckEndOfLine(words, objectiveIndex, line.Line, "set objective \"<id>\" to \"<text>\"");
                return objectiveNode;
            }
            // `set game file to "<name>"` — the scene-wide global sheet (Task 23): an action word,
            // not a global variable called "game".
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "game" &&
                words[2].Type == TokenType.Word && words[2].Text == "file")
            {
                if (words.Count < 5 || words[3].Type != TokenType.Word || words[3].Text != "to")
                    throw new ParseException("`set game file` looks like this: `set game file to \"rpg_game\"`", line.Line);
                var gameFileNode = new SetGameFileNode { Line = line.Line };
                int gameFileIndex = 4;
                gameFileNode.Value = ReadValue(words, ref gameFileIndex, line.Line);
                CheckEndOfLine(words, gameFileIndex, line.Line, "set game file to \"rpg_game\"");
                return gameFileNode;
            }
            // `set row <n> of list <thing> to <value>` — a runtime list row (Task 34 Part A),
            // not a global variable called "row".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "row")
                return ParseSetListRow(line);
            // `set slot <n> of grid <thing> to <value>` / `… empty` — a runtime grid slot
            // (Task 34 Part B), not a global variable called "slot".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "slot")
                return ParseSetGridSlot(line);
            // `set root motion on` / `off` — the actor's root-motion switch (Task 33 Part D). Another
            // action word, not a global called "root motion", so it goes to the action parser (which
            // also owns the friendly warning for a bare `set root motion`).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "root" &&
                words[2].Type == TokenType.Word && words[2].Text == "motion")
            {
                var rootMotionRaw = new RawActionNode { Line = line.Line };
                rootMotionRaw.Words.AddRange(words);
                return rootMotionRaw;
            }
            // `set anim speed to <n>` — animation playback speed (Task 33 Part A). An action word,
            // not a global variable called "anim speed", so it goes to the action parser.
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "anim" &&
                words[2].Type == TokenType.Word && words[2].Text == "speed")
            {
                var animSpeedRaw = new RawActionNode { Line = line.Line };
                animSpeedRaw.Words.AddRange(words);
                return animSpeedRaw;
            }
            // `set music volume to 0.4`, `set sound volume to 0.7`, `set master volume to 0.8`
            // — the audio volume groups (Task 31). They are action words, not a global called
            // "music volume", so they go to the raw action parser.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[2].Type == TokenType.Word &&
                words[2].Text == "volume" &&
                (words[1].Text == "music" || words[1].Text == "sound" || words[1].Text == "master"))
            {
                var volumeRaw = new RawActionNode { Line = line.Line };
                volumeRaw.Words.AddRange(words);
                return volumeRaw;
            }
            if (words.Count > 2 && words[1].Type == TokenType.Word && words[1].Text == "text" &&
                words[2].Type == TokenType.Word && words[2].Text == "of")
                return ParseSetText(line);
            if (words.Count > 2 && words[1].Type == TokenType.Word && words[1].Text == "tooltip" &&
                words[2].Type == TokenType.Word && words[2].Text == "of")
                return ParseSetTooltip(line);
            // `set build progress to <n>` / `set build progress of <building> to <n>`
            // — RTS construction progress (Task 18 Part C).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "build" &&
                words[2].Type == TokenType.Word && words[2].Text == "time")
                return ParseSetBuildTime(line);
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "build" &&
                words[2].Type == TokenType.Word && words[2].Text == "progress")
            {
                if (words.Count >= 5 && words[3].Type == TokenType.Word && words[3].Text == "to")
                {
                    var buildNode = new SetBuildProgressNode { Line = line.Line };
                    int idx = 4;
                    buildNode.Value = ReadValue(words, ref idx, line.Line);
                    CheckEndOfLine(words, idx, line.Line, "set build progress to <n>");
                    return buildNode;
                }
                if (words.Count >= 7 && words[3].Type == TokenType.Word && words[3].Text == "of")
                {
                    int progressToIndex = -1;
                    for (int i = 4; i < words.Count; i++)
                    {
                        if (words[i].Type == TokenType.Word && words[i].Text == "to")
                        {
                            progressToIndex = i;
                            break;
                        }
                    }
                    if (progressToIndex > 4)
                    {
                        var buildNode = new SetBuildProgressNode
                        {
                            Line = line.Line,
                            Thing = JoinWords(words, 4, progressToIndex),
                        };
                        int idx = progressToIndex + 1;
                        buildNode.Value = ReadValue(words, ref idx, line.Line);
                        CheckEndOfLine(words, idx, line.Line, "set build progress of <building> to <n>");
                        return buildNode;
                    }
                }
                throw new ParseException(
                    "`set build progress` looks like this: `set build progress to 0` or `set build progress of Barracks to 0`",
                    line.Line);
            }
            // `set my control group to <n>` — RTS control group assignment (Task 18 Part A).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "my" &&
                words[2].Type == TokenType.Word && words[2].Text == "control")
            {
                if (words.Count >= 6 && words[3].Text == "group" && words[4].Text == "to" &&
                    words[5].Type == TokenType.Number)
                {
                    var groupNode = new SetControlGroupNode { Line = line.Line, Group = (int)words[5].Number };
                    if (groupNode.Group < 0 || groupNode.Group > 9)
                        throw new ParseException("control groups are 1 to 0 (ten groups) — `set my control group to 1`", line.Line);
                    CheckEndOfLine(words, 6, line.Line, "set my control group to 1");
                    return groupNode;
                }
                // `set my control "vehicle"` / `set my control "normal"` (GTA2 §7, Part F), with an
                // optional `to` before the quoted control name.
                int modeIndex = 3;
                if (modeIndex < words.Count && words[modeIndex].Type == TokenType.Word &&
                    words[modeIndex].Text == "to")
                    modeIndex++;
                if (modeIndex < words.Count && words[modeIndex].Type == TokenType.Str)
                {
                    string rawMode = words[modeIndex].Text.Trim();
                    if (!string.Equals(rawMode, VehicleControlRule.Vehicle, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(rawMode, VehicleControlRule.Normal, StringComparison.OrdinalIgnoreCase))
                        throw new ParseException("`set my control` takes \"vehicle\" or \"normal\" — like `set my control \"vehicle\"`", line.Line);
                    CheckEndOfLine(words, modeIndex + 1, line.Line, "set my control \"vehicle\"");
                    return new SetControlModeNode { Line = line.Line, Mode = VehicleControlRule.Normalize(rawMode) };
                }
                throw new ParseException("`set my control` looks like this: `set my control \"vehicle\"`, `set my control \"normal\"` or `set my control group to 1`", line.Line);
            }
            // `set weapon to "Pistol"` — Task 16 Part C. This is the current weapon, not a
            // global variable called "weapon", so it gets its own statement.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "weapon")
            {
                if (words.Count < 4 || words[2].Type != TokenType.Word || words[2].Text != "to")
                    throw new ParseException("`set weapon` looks like this: `set weapon to \"Pistol\"`", line.Line);
                var weaponNode = new SetWeaponNode { Line = line.Line };
                int weaponIndex = 3;
                weaponNode.Value = ReadValue(words, ref weaponIndex, line.Line);
                CheckEndOfLine(words, weaponIndex, line.Line, "set weapon to \"Pistol\"");
                return weaponNode;
            }
            // `set ammo Pistol to 12` — that weapon's ammo count on the acting actor.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "ammo")
            {
                var ammoNode = new SetAmmoNode { Line = line.Line };
                int ammoIndex = 2;
                if (!TryReadWeaponName(words, ref ammoIndex, out string ammoWeapon, out string ammoVariable) ||
                    ammoIndex >= words.Count || words[ammoIndex].Type != TokenType.Word ||
                    words[ammoIndex].Text != "to")
                    throw new ParseException("`set ammo` looks like this: `set ammo Pistol to 12`", line.Line);
                ammoNode.Weapon = ammoWeapon;
                ammoNode.WeaponVariable = ammoVariable;
                ammoIndex++;
                ammoNode.Value = ReadValue(words, ref ammoIndex, line.Line);
                CheckEndOfLine(words, ammoIndex, line.Line, "set ammo Pistol to 12");
                return ammoNode;
            }
            // `set level to <n>` — level progression (Task 16 Part G). The current level is
            // runtime state, not a global variable called "level".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "level")
            {
                var levelRaw = new RawActionNode { Line = line.Line };
                levelRaw.Words.AddRange(words);
                return levelRaw;
            }
            // `set light intensity/color/range to <value>` — handled as a raw action word.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "light")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set button <thing> enabled/disabled`.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "button" &&
                words[2].Type == TokenType.Word)
            {
                string buttonThing = words[2].Text;
                if (words[3].Text == "enabled")
                {
                    CheckEndOfLine(words, 4, line.Line, "set button <thing> enabled");
                    return new SetButtonEnabledNode { Line = line.Line, Thing = buttonThing, Enabled = true };
                }
                if (words[3].Text == "disabled")
                {
                    CheckEndOfLine(words, 4, line.Line, "set button <thing> disabled");
                    return new SetButtonEnabledNode { Line = line.Line, Thing = buttonThing, Enabled = false };
                }
            }
            // `set button <thing> text to <value>` — a Button is a Label, so this reuses SetTextNode.
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "button" &&
                words[2].Type == TokenType.Word &&
                words[3].Type == TokenType.Word && words[3].Text == "text" &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var textNode = new SetTextNode { Line = line.Line, Target = words[2].Text };
                int idx = 5;
                textNode.Value = ReadValue(words, ref idx, line.Line);
                CheckEndOfLine(words, idx, line.Line, $"set button {textNode.Target} text to <value>");
                return textNode;
            }
            // `set image of <thing> to <sprite>`.
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "image" &&
                words[2].Type == TokenType.Word && words[2].Text == "of" &&
                words[3].Type == TokenType.Word &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var imgNode = new SetImageBrushNode { Line = line.Line, Thing = words[3].Text };
                int idx = 5;
                var value = ReadValue(words, ref idx, line.Line);
                imgNode.Sprite = value is TextValue tv ? tv.Text : Values.Describe(value);
                CheckEndOfLine(words, idx, line.Line, $"set image of {imgNode.Thing} to <sprite>");
                return imgNode;
            }
            // `set portrait of <thing> to "<sprite>"` — dialogue portrait (Task 35 Part B). It goes
            // to its own node so the sprite keeps the `set image` resolver and the speaker label
            // stays a separate word.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "portrait")
                return ParseSetPortrait(line);
            // `set speaker to "<name>"` — the name goes into its own label (Task 35 Part B).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "speaker")
            {
                var speakerNode = new SetSpeakerNode { Line = line.Line };
                if (words.Count < 4 || words[2].Type != TokenType.Word || words[2].Text != "to")
                    throw new ParseException("a `set speaker` line joins the name with `to` — `set speaker to \"Innkeeper\"`", line.Line);
                int speakerIndex = 3;
                speakerNode.Value = ReadValue(words, ref speakerIndex, line.Line);
                CheckEndOfLine(words, speakerIndex, line.Line, "set speaker to \"<name>\"");
                return speakerNode;
            }
            // `set color of <thing> to <color>`.
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "color" &&
                words[2].Type == TokenType.Word && words[2].Text == "of" &&
                words[3].Type == TokenType.Word &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var colorNode = new SetControlColorNode { Line = line.Line, Thing = words[3].Text };
                int idx = 5;
                var value = ReadValue(words, ref idx, line.Line);
                colorNode.Color = value is TextValue cv ? cv.Text : Values.Describe(value);
                CheckEndOfLine(words, idx, line.Line, $"set color of {colorNode.Thing} to <color>");
                return colorNode;
            }
            // `set progress of <thing> to <value>` (0-1 or 0-100).
            if (words.Count >= 6 && words[1].Type == TokenType.Word && words[1].Text == "progress" &&
                words[2].Type == TokenType.Word && words[2].Text == "of" &&
                words[3].Type == TokenType.Word &&
                words[4].Type == TokenType.Word && words[4].Text == "to")
            {
                var progressNode = new SetProgressNode { Line = line.Line, Thing = words[3].Text };
                int idx = 5;
                progressNode.Value = ReadValue(words, ref idx, line.Line);
                CheckEndOfLine(words, idx, line.Line, $"set progress of {progressNode.Thing} to <value>");
                return progressNode;
            }
            // `set slider <thing> to <value>` (0-1 or 0-100).
            if (words.Count >= 5 && words[1].Type == TokenType.Word && words[1].Text == "slider" &&
                words[2].Type == TokenType.Word &&
                words[3].Type == TokenType.Word && words[3].Text == "to")
            {
                var sliderNode = new SetSliderNode { Line = line.Line, Thing = words[2].Text };
                int idx = 4;
                sliderNode.Value = ReadValue(words, ref idx, line.Line);
                CheckEndOfLine(words, idx, line.Line, $"set slider {sliderNode.Thing} to <value>");
                return sliderNode;
            }
            // `set time scale to <value>` — handled as a raw action word.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "time" &&
                words[2].Type == TokenType.Word && words[2].Text == "scale")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set look sensitivity to <n>` / `set look invert x|y to true|false` — the first-person
            // look feel words (FPS Phase 1, 62f), handled as raw action words like `set time scale`
            // so the ordinary `set <name> to <value>` variable write below stays untouched.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "look" &&
                words[2].Type == TokenType.Word &&
                (words[2].Text == "sensitivity" || words[2].Text == "invert"))
            {
                var lookRaw = new RawActionNode { Line = line.Line };
                lookRaw.Words.AddRange(words);
                return lookRaw;
            }
            // `set rally point to <target>` — an RTS order action (Task 18 Part E), parsed by
            // ActionWords rather than as a variable called "rally".
            if (words.Count >= 5 && words[1].Type == TokenType.Word && words[1].Text == "rally" &&
                words[2].Type == TokenType.Word && words[2].Text == "point" &&
                words[3].Type == TokenType.Word && words[3].Text == "to")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set visibility to <radius>` — RTS fog of war (Task 18 Part F), also parsed by
            // ActionWords rather than as a variable called "visibility".
            // `set anim float|bool|integer|trigger "<name>" …` (58a) is an action word too: the
            // runtime parses its own shapes, so `anim` must not be read as a variable name.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "anim" &&
                words[2].Type == TokenType.Word && AnimParams.KindOfWord(words[2].Text) != AnimParamKind.Unknown)
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `set local <name> to <value>` (round 2 §9.2) — the event-scoped scratch write, parsed
            // by ActionWords rather than as a variable called "local <name>". The name may be
            // several words, so the escape only needs a `to` somewhere after `local`.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "local")
            {
                bool hasTo = false;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Text == "to")
                    {
                        hasTo = true;
                        break;
                    }
                }
                if (hasTo)
                {
                    var raw = new RawActionNode { Line = line.Line };
                    raw.Words.AddRange(words);
                    return raw;
                }
            }
            // `set best score to <var>` (round 2 §10.3) — the gated high-score write, parsed by
            // ActionWords rather than as a variable called "best score".
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "best" &&
                words[2].Type == TokenType.Word && words[2].Text == "score" &&
                words[3].Type == TokenType.Word && words[3].Text == "to")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "visibility" &&
                words[2].Type == TokenType.Word && words[2].Text == "to")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            var node = new SetNode { Line = line.Line };
            int index = 1;
            // Split value punctuation first so a bracketed table target like `Respect["Zaibatsu"]`
            // has its `[` and `]` as separate tokens (GTA2 language upgrade 1 follow-up).
            SplitValuePunctuation(words, index);
            // `set variable named <name> to <value>` / `set my variable named <name> to <value>`
            // — write a variable whose name comes from text (GTA2 language upgrade 8).
            if (DynamicNames.TryReadPrefix(words, ref index, words.Count, out string namedSetOwner))
            {
                if (index >= words.Count)
                    throw new ParseException("`set variable named` needs a name after it \u2014 like `set variable named my StatName to 5`", line.Line);
                ValueNode setNamedName = ReadValue(words, ref index, line.Line);
                if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                    throw new ParseException("a `set variable named` line joins the name and the value with `to` \u2014 `set variable named my StatName to 5`", line.Line);
                index++;
                var setNamedNode = new SetVariableNamedNode { Line = line.Line, Owner = namedSetOwner, Name = setNamedName };
                setNamedNode.Value = ReadExpressionValue(words, ref index, line.Line);
                CheckEndOfLine(words, index, line.Line,
                    namedSetOwner == "my" ? "set my variable named <name> to <value>" : "set variable named <name> to <value>");
                return setNamedNode;
            }
            // `set Respect["Zaibatsu"] to 10` / `set my Respect[...] to ...` — bracket sugar for a
            // keyed table write (GTA2 language upgrade 1 follow-up).
            {
                int bracketIndex = index;
                if (TableValues.TryReadTableRef(words, ref bracketIndex, words.Count,
                        out VariableValue bracketTable, out string bracketTableError) &&
                    bracketIndex < words.Count && words[bracketIndex].Type == TokenType.Word &&
                    words[bracketIndex].Text == "[")
                {
                    if (!TableValues.TryReadBracketKey(words, ref bracketIndex, words.Count,
                            out ValueNode bracketKey, out string bracketKeyError))
                        throw new ParseException(bracketKeyError, line.Line);
                    if (bracketIndex >= words.Count || words[bracketIndex].Type != TokenType.Word ||
                        words[bracketIndex].Text != "to")
                        throw new ParseException("a bracketed table write joins the key and the value with `to` — `set Respect[\"Zaibatsu\"] to 10`", line.Line);
                    bracketIndex++;
                    var bracketNode = new SetTableKeyNode { Line = line.Line, Target = bracketTable, Key = bracketKey };
                    bracketNode.Value = ReadExpressionValue(words, ref bracketIndex, line.Line);
                    CheckEndOfLine(words, bracketIndex, line.Line, bracketTable.Owner.Length == 0
                        ? $"set {bracketTable.Name}[\"<key>\"] to <value>"
                        : $"set my {bracketTable.Name}[\"<key>\"] to <value>");
                    return bracketNode;
                }
                if (bracketTableError != null)
                {
                    int scanBracket = index;
                    if (scanBracket < words.Count && words[scanBracket].Type == TokenType.Word &&
                        (words[scanBracket].Text == "my" || words[scanBracket].Text == "me" ||
                         words[scanBracket].Text == "global" || words[scanBracket].Text == "other's"))
                        scanBracket++;
                    if (scanBracket + 1 < words.Count && words[scanBracket + 1].Type == TokenType.Word &&
                        words[scanBracket + 1].Text == "[")
                        throw new ParseException(bracketTableError, line.Line);
                }
            }
            // `set Supply Used to 5` / `set Minerals to 500`: resources may be multiword.
            if (TryReadResourcePrefix(words, index, "to", out VariableValue resourceTarget, out int toIndex))
            {
                node.Target = resourceTarget;
                index = toIndex;
            }
            else
            {
                node.Target = ReadVariable(words, ref index, line.Line, "`set`");
            }
            // `set <var> key <key> to <value>` — a keyed table write (GTA2 language upgrade 1).
            if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "key")
            {
                index++;
                if (!TableValues.TryReadKeyOperand(words, ref index, words.Count, out ValueNode tableKey, out string tableKeyError))
                    throw new ParseException(tableKeyError, line.Line);
                if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                    throw new ParseException("a `set … key` line joins the key and the value with `to` — `set Respect key \"Zaibatsu\" to 10`", line.Line);
                index++;
                var tableNode = new SetTableKeyNode { Line = line.Line, Target = node.Target, Key = tableKey };
                tableNode.Value = ReadExpressionValue(words, ref index, line.Line);
                CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                    ? $"set {node.Target.Name} key <key> to <value>"
                    : $"set my {node.Target.Name} key <key> to <value>");
                return tableNode;
            }
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("a `set` line joins a variable and a value with `to` — `set Score to 0`", line.Line);
            index++;
            node.Value = ReadValue(words, ref index, line.Line);
            // Task 29 Part A: up to three operators on one `set` line. One operator keeps the
            // older SetNode.Op/Right shape, so every sheet written before this already reads
            // exactly as it did; two or three collect into an ExpressionValue, which the
            // runtime folds with `* /` before `+ -` (see Expressions.Fold).
            var extraOps = new List<char>();
            var extraValues = new List<ValueNode>();
            while (index < words.Count && words[index].Type == TokenType.Word &&
                   words[index].Text.Length == 1 && Array.IndexOf(MathOps, words[index].Text) >= 0)
            {
                if (extraOps.Count >= MaxSetOperators)
                {
                    string firstPart = Values.Describe(node.Value) + " " + extraOps[0] + " " +
                                       Values.Describe(extraValues[0]);
                    throw new ParseException(
                        $"this line does {extraOps.Count + 1} calculations and I can read " +
                        $"{MaxSetOperators} — split it in two: work out the first part on the " +
                        $"line above, like `set running to {firstPart}`, then use `running` here",
                        words[index].Line);
                }
                extraOps.Add(words[index].Text[0]);
                index++;
                extraValues.Add(ReadValue(words, ref index, line.Line));
            }
            if (extraOps.Count == 1)
            {
                node.Op = extraOps[0];
                node.Right = extraValues[0];
            }
            else if (extraOps.Count > 1)
            {
                var expression = new ExpressionValue { Line = line.Line };
                expression.Parts.Add(node.Value);
                expression.Parts.AddRange(extraValues);
                expression.Ops.AddRange(extraOps);
                node.Value = expression;
            }
            CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                ? $"set {node.Target.Name} to <value>"
                : $"set my {node.Target.Name} to <value>");
            return node;
        }

        /// <summary><c>set build time to &lt;n&gt; [seconds]</c> and the optional
        /// <c>set build time of &lt;building&gt; to &lt;n&gt; [seconds]</c> — RTS
        /// production timing (Task 18 Part D).</summary>
        private StatementNode ParseSetBuildTime(BodyLineNode line)
        {
            var words = line.Words;
            int toIndex = -1;
            for (int i = 3; i < words.Count; i++)
            {
                if (words[i].Type == TokenType.Word && words[i].Text == "to")
                {
                    toIndex = i;
                    break;
                }
            }
            if (toIndex < 3 || toIndex == 4 || toIndex + 1 >= words.Count)
                throw new ParseException(
                    "`set build time` looks like this: `set build time to 10 seconds` or `set build time of Barracks to 10 seconds`",
                    line.Line);

            var node = new SetBuildTimeNode { Line = line.Line };
            if (toIndex > 4)
            {
                if (words[3].Type != TokenType.Word || words[3].Text != "of")
                    throw new ParseException(
                        "`set build time` looks like this: `set build time to 10 seconds` or `set build time of Barracks to 10 seconds`",
                        line.Line);
                node.Thing = JoinWords(words, 4, toIndex);
            }

            int index = toIndex + 1;
            node.Value = ReadValue(words, ref index, line.Line);
            if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "seconds")
                index++;
            CheckEndOfLine(words, index, line.Line, node.Thing.Length == 0
                ? "set build time to 10 seconds"
                : $"set build time of {node.Thing} to 10 seconds");
            return node;
        }

        private SetTextNode ParseSetText(BodyLineNode line)
        {
            var words = line.Words;
            var node = new SetTextNode { Line = line.Line };
            int index = 3;
            if (index >= words.Count || words[index].Type != TokenType.Word)
                throw new ParseException("after `set text of` comes the name of the thing — `set text of ScoreLabel to Score`", line.Line);
            node.Target = words[index].Text;
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("a `set text of` line joins the thing and the value with `to` — `set text of ScoreLabel to Score`", line.Line);
            index++;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set text of {node.Target} to <value>");
            return node;
        }

        /// <summary>
        /// <c>set tooltip of &lt;thing&gt; to &lt;value&gt;</c> — hover text on a UI control
        /// (Task 34 Part D). The value is evaluated like any other, so a tooltip can come from a
        /// variable; an empty text clears the tip.
        /// </summary>
        private SetTooltipNode ParseSetTooltip(BodyLineNode line)
        {
            var words = line.Words;
            var node = new SetTooltipNode { Line = line.Line };
            int index = 3;
            if (index >= words.Count || words[index].Type != TokenType.Word)
                throw new ParseException("after `set tooltip of` comes the name of the thing — `set tooltip of SwordSlot to \"12 damage\"`", line.Line);
            node.Thing = words[index].Text;
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("a `set tooltip of` line joins the thing and the text with `to` — `set tooltip of SwordSlot to \"12 damage\"`", line.Line);
            index++;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set tooltip of {node.Thing} to <value>");
            return node;
        }

        private StatementNode ParseSetState(BodyLineNode line)
        {
            var words = line.Words;
            // `set state chase` — changes the sheet's current state
            if (words.Count < 3 || words[2].Type != TokenType.Word)
                throw new ParseException("`set state` needs a state name, like `set state patrol`", line.Line);
            var node = new SetStateNode { Line = line.Line, State = words[2].Text };
            CheckEndOfLine(words, 3, line.Line, "set state <name>");
            return node;
        }

        private StatementNode ParseChangeState(BodyLineNode line)
        {
            var words = line.Words;
            // `change state chase` — sets the state only when it is different
            if (words.Count < 3 || words[2].Type != TokenType.Word)
                throw new ParseException("`change state` needs a state name, like `change state patrol`", line.Line);
            var node = new SetStateNode { Line = line.Line, State = words[2].Text, OnlyIfDifferent = true };
            CheckEndOfLine(words, 3, line.Line, "change state <name>");
            return node;
        }
    }
}
