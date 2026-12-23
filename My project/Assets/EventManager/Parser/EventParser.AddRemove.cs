using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>The add / deduct / increase statements and their resource, weapon and cell-point helpers.</summary>
    public partial class EventParser
    {
        private StatementNode ParseAdd(BodyLineNode line)
        {
            var words = line.Words;
            // `add to backlog "…"` — dialogue history (Task 35 Part D), not the
            // `add <value> to <variable>` statement (`backlog` is not a variable).
            if (words.Count >= 3 && words[1].Type == TokenType.Word && words[1].Text == "to" &&
                words[2].Type == TokenType.Word && words[2].Text == "backlog")
                return ParseAddBacklog(line);
            // `add row to list <thing> with <value>` — a runtime list row (Task 34 Part A),
            // not `add <value> to <variable>` with a variable called "row".
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "row")
                return ParseAddListRow(line);
            // `add buff "stim" to me for 8 seconds` is a buff word (Task 38c), not the
            // `add <value> to <variable>` statement.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "buff")
                return ParseBuff(line, false);
            // `add order to queue` is an RTS order action (Task 18 Part E), not the
            // `add <value> to <variable>` statement.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "order")
            {
                var orderRaw = new RawActionNode { Line = line.Line };
                orderRaw.Words.AddRange(words);
                return orderRaw;
            }
            // `add scene "HUD"` is an action word (additive scene load), not the
            // `add <value> to <variable>` statement — hand it to the action parser.
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "scene")
            {
                var raw = new RawActionNode { Line = line.Line };
                raw.Words.AddRange(words);
                return raw;
            }
            // `add -1 to ammo Pistol` — the shot cost (Task 16 Part C). Detected before the
            // generic `add` shape so `ammo <weapon>` is not read as a variable called "ammo".
            {
                int ammoTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        ammoTo = i;
                        break;
                    }
                }
                if (ammoTo > 1 && ammoTo + 1 < words.Count && words[ammoTo + 1].Type == TokenType.Word &&
                    words[ammoTo + 1].Text == "ammo")
                {
                    var ammoNode = new AddAmmoNode { Line = line.Line };
                    int ammoIndex = 1;
                    ammoNode.Amount = ReadValue(words, ref ammoIndex, line.Line);
                    if (ammoNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (ammoIndex != ammoTo)
                        throw new ParseException("`add` to ammo looks like this: `add -1 to ammo Pistol`", line.Line);
                    ammoIndex = ammoTo + 2;
                    if (!TryReadWeaponName(words, ref ammoIndex, out string ammoWeapon, out string ammoVariable))
                        throw new ParseException("`add` to ammo names a weapon, like `add -1 to ammo Pistol`", line.Line);
                    ammoNode.Weapon = ammoWeapon;
                    ammoNode.WeaponVariable = ammoVariable;
                    CheckEndOfLine(words, ammoIndex, line.Line, "add -1 to ammo Pistol");
                    return ammoNode;
                }
            }
            // `add 1 to kills <enemyType>` / `add 1 to kills my Type` — level statistics
            // (Task 16 Part G). Detected before the generic `add` shape so `kills` is never
            // read as a variable.
            {
                int killsTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        killsTo = i;
                        break;
                    }
                }
                if (killsTo > 1 && killsTo + 1 < words.Count && words[killsTo + 1].Type == TokenType.Word &&
                    words[killsTo + 1].Text == "kills")
                {
                    var killNode = new AddKillNode { Line = line.Line };
                    int killIndex = 1;
                    killNode.Amount = ReadValue(words, ref killIndex, line.Line);
                    if (killNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (killIndex != killsTo)
                        throw new ParseException("`add` to kills looks like this: `add 1 to kills Zombie`", line.Line);

                    int typeIndex = killsTo + 2;
                    if (typeIndex >= words.Count)
                        throw new ParseException("`add` to kills names an enemy type — `add 1 to kills Zombie` or `add 1 to kills my Type`", line.Line);
                    if (words[typeIndex].Type == TokenType.Word && words[typeIndex].Text == "my")
                    {
                        if (typeIndex + 1 >= words.Count || words[typeIndex + 1].Type != TokenType.Word)
                            throw new ParseException("`add` to kills my Type` needs the variable after `my` — `add 1 to kills my Type`", line.Line);
                        killNode.TypeVariable = words[typeIndex + 1].Text;
                        typeIndex += 2;
                    }
                    else
                    {
                        if (words[typeIndex].Type != TokenType.Word)
                            throw new ParseException("`add` to kills names an enemy type — `add 1 to kills Zombie`", line.Line);
                        killNode.EnemyType = words[typeIndex].Text;
                        typeIndex += 1;
                    }
                    CheckEndOfLine(words, typeIndex, line.Line, "add 1 to kills Zombie");
                    return killNode;
                }
            }
            // `add <value> to list <thing>` (round 2 §9.5) — the value-first spelling of
            // `add row to list <thing> with <value>` above; both append the same row.
            {
                int listTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        listTo = i;
                        break;
                    }
                }
                if (listTo > 1 && listTo + 2 < words.Count && words[listTo + 1].Type == TokenType.Word &&
                    words[listTo + 1].Text == "list" && words[listTo + 2].Type == TokenType.Word)
                {
                    var listNode = new AddListRowNode { Line = line.Line, Thing = words[listTo + 2].Text };
                    int valueIndex = 1;
                    listNode.Value = ReadValue(words, ref valueIndex, line.Line);
                    if (listNode.Value is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (valueIndex != listTo)
                        throw new ParseException("`add` to a list looks like this: `add \"Find the key\" to list QuestList`", line.Line);
                    CheckEndOfLine(words, listTo + 3, line.Line, "add <value> to list QuestList");
                    return listNode;
                }
            }
            // `add <n> to build progress of <building>` — named RTS construction
            // progress (Task 18 Part C follow-up). Detected before the trailing-word
            // form so a building name after `of` is not read as a variable.
            if (words.Count >= 2)
            {
                int namedTo = -1;
                for (int i = 2; i < words.Count; i++)
                {
                    if (words[i].Type == TokenType.Word && words[i].Text == "to")
                    {
                        namedTo = i;
                        break;
                    }
                }
                if (namedTo > 1 && namedTo + 4 < words.Count &&
                    words[namedTo + 1].Type == TokenType.Word && words[namedTo + 1].Text == "build" &&
                    words[namedTo + 2].Type == TokenType.Word && words[namedTo + 2].Text == "progress" &&
                    words[namedTo + 3].Type == TokenType.Word && words[namedTo + 3].Text == "of")
                {
                    var namedNode = new AddBuildProgressNode
                    {
                        Line = line.Line,
                        Thing = JoinWords(words, namedTo + 4, words.Count),
                    };
                    int namedIndex = 1;
                    namedNode.Amount = ReadValue(words, ref namedIndex, line.Line);
                    if (namedNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (namedIndex != namedTo)
                        throw new ParseException(
                            "`add` to build progress looks like this: `add 10 to build progress` or `add 10 to build progress of Barracks`",
                            line.Line);
                    return namedNode;
                }
            }
            // `add <n> to build progress` — RTS construction progress (Task 18 Part C).
            // Only the exact trailing words `build progress` switch modes, so normal
            // `add 1 to Score` / `add 50 to Minerals` stay untouched.
            if (words.Count >= 2 && words[words.Count - 2].Type == TokenType.Word &&
                words[words.Count - 2].Text == "build" &&
                words[words.Count - 1].Type == TokenType.Word && words[words.Count - 1].Text == "progress")
            {
                if (words.Count >= 5 && words[words.Count - 3].Type == TokenType.Word &&
                    words[words.Count - 3].Text == "to")
                {
                    var buildNode = new AddBuildProgressNode { Line = line.Line };
                    int buildIndex = 1;
                    buildNode.Amount = ReadValue(words, ref buildIndex, line.Line);
                    if (buildNode.Amount is MathValue)
                        throw new ParseException("`add` takes one plain value — do the math in a `set` line instead", line.Line);
                    if (buildIndex != words.Count - 3)
                        throw new ParseException("`add` to build progress looks like this: `add 10 to build progress`", line.Line);
                    return buildNode;
                }
                throw new ParseException("`add` to build progress looks like this: `add 10 to build progress`", line.Line);
            }
            // `add random icon item to my bag` — the pool is the ItemData bases that have an
            // `Icon<base>` template actor in this scene, so the random pick always lands on
            // something the bag can draw. Same AddNode, flagged; the runtime picks the name.
            if (words.Count >= 4 && words[1].Type == TokenType.Word && words[1].Text == "random" &&
                words[2].Type == TokenType.Word && words[2].Text == "icon" &&
                words[3].Type == TokenType.Word && words[3].Text == "item")
            {
                var randomNode = new AddNode { Line = line.Line, RandomIconItem = true };
                int randomIndex = 4;
                if (randomIndex >= words.Count || words[randomIndex].Type != TokenType.Word || words[randomIndex].Text != "to")
                    throw new ParseException("`add random icon item` joins the bag with `to` — `add random icon item to my bag`", line.Line);
                randomIndex++;
                randomNode.Target = ReadVariable(words, ref randomIndex, line.Line, "`add`");
                bool toBagTarget = (randomNode.Target.Owner == "my" && randomNode.Target.Name == "bag") ||
                                   (string.IsNullOrEmpty(randomNode.Target.Owner) && randomNode.Target.Name == "my bag");
                if (!toBagTarget)
                    throw new ParseException("`add random icon item` only goes to the bag — `add random icon item to my bag`", line.Line);
                CheckEndOfLine(words, randomIndex, line.Line, "add random icon item to my bag");
                return randomNode;
            }
            var node = new AddNode { Line = line.Line };
            int index = 1;
            node.Amount = ReadValue(words, ref index, line.Line);
            if (node.Amount is MathValue)
                throw new ParseException("`add` takes one plain value — do the math in a `set` line instead, like `set Score to Score + 1`", line.Line);
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException("an `add` line joins a value and a variable with `to` — `add 1 to Score`", line.Line);
            index++;
            // `add 5 to Respect["Zaibatsu"]` — bracket sugar for a keyed table add (GTA2 language
            // upgrade 1 follow-up).
            {
                int bracketIndex = index;
                if (TableValues.TryReadTableRef(words, ref bracketIndex, words.Count,
                        out VariableValue addBracketTable, out string addBracketTableError) &&
                    bracketIndex < words.Count && words[bracketIndex].Type == TokenType.Word &&
                    words[bracketIndex].Text == "[")
                {
                    if (!TableValues.TryReadBracketKey(words, ref bracketIndex, words.Count,
                            out ValueNode addBracketKey, out string addBracketError))
                        throw new ParseException(addBracketError, line.Line);
                    CheckEndOfLine(words, bracketIndex, line.Line, addBracketTable.Owner.Length == 0
                        ? $"add <amount> to {addBracketTable.Name}[\"<key>\"]"
                        : $"add <amount> to my {addBracketTable.Name}[\"<key>\"]");
                    return new AddTableKeyNode { Line = line.Line, Target = addBracketTable, Key = addBracketKey, Amount = node.Amount };
                }
                if (addBracketTableError != null)
                {
                    int scanBracket = index;
                    if (scanBracket < words.Count && words[scanBracket].Type == TokenType.Word &&
                        (words[scanBracket].Text == "my" || words[scanBracket].Text == "me" ||
                         words[scanBracket].Text == "global" || words[scanBracket].Text == "other's"))
                        scanBracket++;
                    if (scanBracket + 1 < words.Count && words[scanBracket + 1].Type == TokenType.Word &&
                        words[scanBracket + 1].Text == "[")
                        throw new ParseException(addBracketTableError, line.Line);
                }
            }
            // `add <amount> to variable named <name>` / `add <amount> to my variable named <name>`
            // — add to a variable whose name comes from text (GTA2 language upgrade 8).
            {
                int addNamedIndex = index;
                if (DynamicNames.TryReadPrefix(words, ref addNamedIndex, words.Count, out string addNamedOwner))
                {
                    if (addNamedIndex >= words.Count)
                        throw new ParseException("`add ... to variable named` needs a name after it \u2014 like `add 1 to variable named my StatName`", line.Line);
                    int addNamedNameIndex = addNamedIndex;
                    ValueNode addNamedName = ReadValue(words, ref addNamedNameIndex, line.Line);
                    CheckEndOfLine(words, addNamedNameIndex, line.Line, "add <amount> to variable named <name>");
                    return new AddVariableNamedNode { Line = line.Line, Owner = addNamedOwner, Name = addNamedName, Amount = node.Amount };
                }
            }
            // `add Sword to my inventory [at 2,3]` — the 2-D grid (Task_FPS Phase 6 Part B). The
            // item name is what the amount slot read as a bare word, exactly like
            // `add Sword to my bag`; the optional point must be a cell, not a variable.
            if (index + 1 < words.Count && words[index].Type == TokenType.Word && words[index].Text == "my" &&
                words[index + 1].Type == TokenType.Word && words[index + 1].Text == "inventory")
            {
                var inventoryNode = new AddInventoryNode { Line = line.Line };
                switch (node.Amount)
                {
                    case VariableValue bare when bare.Owner.Length == 0:
                        inventoryNode.Thing = bare.Name;
                        break;
                    case TextValue text:
                        inventoryNode.Thing = text.Text;
                        break;
                    default:
                        throw new ParseException(
                            "`add` to my inventory takes an item name — `add Sword to my inventory`", line.Line);
                }
                index += 2;
                if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "at")
                {
                    if (!TryReadCellPoint(words, ref index, out int pointX, out int pointY))
                        throw new ParseException(
                            "`at` takes a cell like `at 2,3` — column,row", line.Line);
                    inventoryNode.HasPoint = true;
                    inventoryNode.PointX = pointX;
                    inventoryNode.PointY = pointY;
                }
                CheckEndOfLine(words, index, line.Line,
                    "add Sword to my inventory at 2,3");
                return inventoryNode;
            }
            if (TryReadResourceSuffix(words, index, out VariableValue resourceTarget))
            {
                node.Target = resourceTarget;
                index = words.Count;
            }
            else
            {
                node.Target = ReadVariable(words, ref index, line.Line, "`add`");
            }
            // `add <amount> to <table> key <key>` (GTA2 language upgrade 1).
            if (index < words.Count && words[index].Type == TokenType.Word && words[index].Text == "key")
            {
                index++;
                if (!TableValues.TryReadKeyOperand(words, ref index, words.Count, out ValueNode addKey, out string addKeyError))
                    throw new ParseException(addKeyError, line.Line);
                CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                    ? $"add <amount> to {node.Target.Name} key <key>"
                    : $"add <amount> to my {node.Target.Name} key <key>");
                return new AddTableKeyNode { Line = line.Line, Target = node.Target, Key = addKey, Amount = node.Amount };
            }
            CheckEndOfLine(words, index, line.Line, node.Target.Owner.Length == 0
                ? $"add 1 to {node.Target.Name}"
                : $"add 1 to my {node.Target.Name}");
            return node;
        }

        private StatementNode ParseDeduct(BodyLineNode line)
        {
            var words = line.Words;
            var node = new DeductNode { Line = line.Line };
            int index = 1;
            node.Amount = ReadValue(words, ref index, line.Line);
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "from")
                throw new ParseException("a `deduct` line joins a value and a resource with `from` — `deduct 100 from Minerals`", line.Line);
            index++;
            // `deduct 5 from Respect["Zaibatsu"]` — bracket target (GTA2 language upgrade 1 follow-up).
            if (TableValues.TryReadBracketTarget(words, index, words.Count,
                    out VariableValue deductTable, out ValueNode deductKey, out int deductNext,
                    out string deductBracketError))
            {
                CheckEndOfLine(words, deductNext, line.Line, deductTable.Owner.Length == 0
                    ? $"deduct <amount> from {deductTable.Name}[\"<key>\"]"
                    : $"deduct <amount> from my {deductTable.Name}[\"<key>\"]");
                return new DeductTableKeyNode { Line = line.Line, Target = deductTable, Key = deductKey, Amount = node.Amount };
            }
            if (deductBracketError != null)
                throw new ParseException(deductBracketError, line.Line);
            if (TryReadResourceSuffix(words, index, out VariableValue resourceTarget))
            {
                node.Target = resourceTarget;
                index = words.Count;
            }
            else
            {
                node.Target = ReadVariable(words, ref index, line.Line, "`deduct`");
            }
            CheckEndOfLine(words, index, line.Line, $"deduct <amount> from {node.Target.Name}");
            return node;
        }

        private StatementNode ParseIncrease(BodyLineNode line)
        {
            var words = line.Words;
            SplitValuePunctuation(words, 1);
            // `increase Respect["Zaibatsu"] by 5` — bracket target (GTA2 language upgrade 1 follow-up).
            if (TableValues.TryReadBracketTarget(words, 1, words.Count,
                    out VariableValue increaseTable, out ValueNode increaseKey, out int increaseNext,
                    out string increaseBracketError))
            {
                if (increaseNext >= words.Count || words[increaseNext].Type != TokenType.Word ||
                    words[increaseNext].Text != "by")
                    throw new ParseException("an `increase` line joins a bracket target and an amount with `by` — `increase Respect[\"Zaibatsu\"] by 5`", line.Line);
                int increaseIndex = increaseNext + 1;
                var increaseNode = new AddTableKeyNode { Line = line.Line, Target = increaseTable, Key = increaseKey };
                increaseNode.Amount = ReadValue(words, ref increaseIndex, line.Line);
                CheckEndOfLine(words, increaseIndex, line.Line, increaseTable.Owner.Length == 0
                    ? $"increase {increaseTable.Name}[\"<key>\"] by <amount>"
                    : $"increase my {increaseTable.Name}[\"<key>\"] by <amount>");
                return increaseNode;
            }
            if (increaseBracketError != null)
                throw new ParseException(increaseBracketError, line.Line);
            int byIndex = -1;
            for (int i = 1; i < words.Count; i++)
                if (words[i].Type == TokenType.Word && words[i].Text == "by")
                {
                    byIndex = i;
                    break;
                }
            if (byIndex < 2)
                throw new ParseException("`increase` looks like this: `increase Supply Max by 8`", line.Line);
            string name = JoinWords(words, 1, byIndex);
            if (!ResourceManager.TryCanonical(name, out string canonical))
                throw new ParseException($"`increase` needs a resource name like `Minerals` or `Supply Max` — I don't know one called \u201C{name}\u201D", line.Line);
            var node = new AddNode
            {
                Line = line.Line,
                Target = new VariableValue { Line = words[1].Line, Name = canonical },
            };
            int index = byIndex + 1;
            node.Amount = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"increase Supply Max by <amount>");
            return node;
        }

        /// <summary>
        /// Reads the weapon an ammo line targets: a plain name (`Pistol`), or `my Weapon` to mean
        /// whatever the actor holds right now.
        /// </summary>
        private static bool TryReadWeaponName(List<Token> words, ref int index, out string weapon, out string variable)
        {
            weapon = "";
            variable = "";
            if (index >= words.Count)
                return false;
            if (words[index].Type == TokenType.Word &&
                (words[index].Text == "my" || words[index].Text == "me"))
            {
                if (index + 1 >= words.Count || words[index + 1].Type != TokenType.Word)
                    return false;
                variable = words[index + 1].Text;
                index += 2;
                return true;
            }
            if (words[index].Type == TokenType.Word && words[index].Text == "to")
                return false;
            if (words[index].Type == TokenType.Word || words[index].Type == TokenType.Str)
            {
                weapon = words[index].Text;
                index++;
                return true;
            }
            return false;
        }

        /// <summary>Joins a run of words back into one name (used for multiword resources).</summary>
        private static string JoinWords(List<Token> words, int from, int until)
        {
            var parts = new System.Text.StringBuilder();
            for (int i = from; i < until; i++)
            {
                if (parts.Length > 0)
                    parts.Append(' ');
                parts.Append(words[i].Text);
            }
            return parts.ToString();
        }

        /// <summary>Reads a resource name that runs up to <paramref name="separator"/>
        /// (e.g. `set Supply Used to 5`). Returns false when the words are not a resource.</summary>
        private static bool TryReadResourcePrefix(List<Token> words, int start, string separator,
            out VariableValue target, out int separatorIndex)
        {
            target = null;
            separatorIndex = -1;
            int separatorAt = -1;
            for (int i = start; i < words.Count; i++)
            {
                if (words[i].Type == TokenType.Word && words[i].Text == separator)
                {
                    separatorAt = i;
                    break;
                }
            }
            if (separatorAt <= start)
                return false;
            string name = JoinWords(words, start, separatorAt);
            if (!ResourceManager.TryCanonical(name, out string canonical))
                return false;
            target = new VariableValue { Line = words[start].Line, Name = canonical };
            separatorIndex = separatorAt;
            return true;
        }

        /// <summary>Reads a trailing resource name (e.g. `deduct 5 from Supply Used`).</summary>
        private static bool TryReadResourceSuffix(List<Token> words, int start, out VariableValue target)
        {
            target = null;
            if (start >= words.Count)
                return false;
            string name = JoinWords(words, start, words.Count);
            if (!ResourceManager.TryCanonical(name, out string canonical))
                return false;
            target = new VariableValue { Line = words[start].Line, Name = canonical };
            return true;
        }

        /// <summary>
        /// Reads the cell of `at &lt;x&gt;,&lt;y&gt;` (Task_FPS Phase 6 Part B). The lexer has no
        /// comma token, so the point arrives as one word (`2,3`) or as `2,` then `3`; both spell the
        /// same cell. The numbers are columns/rows from 1, and a point without a comma is refused
        /// rather than guessed at.
        /// </summary>
        private static bool TryReadCellPoint(List<Token> words, ref int index, out int x, out int y)
        {
            x = 0;
            y = 0;
            var parts = new List<string>();
            bool sawComma = false;
            int scan = index + 1; // index sits on the word `at`
            while (scan < words.Count && parts.Count < 2)
            {
                Token token = words[scan];
                if (token.Type == TokenType.Number)
                {
                    parts.Add(token.Text);
                    scan++;
                    continue;
                }
                if (token.Type == TokenType.Word && token.Text.Contains(','))
                {
                    sawComma = true;
                    foreach (string piece in token.Text.Split(','))
                        if (piece.Length > 0)
                            parts.Add(piece);
                    scan++;
                    continue;
                }
                break;
            }
            if (!sawComma || parts.Count != 2 ||
                !double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double px) ||
                !double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double py))
                return false;
            if (px < 1 || py < 1 || px > 200 || py > 200)
                return false;
            index = scan;
            x = (int)System.Math.Round(px);
            y = (int)System.Math.Round(py);
            return true;
        }
    }
}
