using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>Item, buff and equipment statements: buffs, remove, equip and drop.</summary>
    public partial class EventParser
    {
        /// <summary>
        /// `add buff "stim" to me for 8 seconds adding 40 to my Speed and multiplying my Speed
        /// by 1.5` / `remove buff "stim" from me` (Task 38c, Flax `ActionWords.AddBuff` /
        /// `RemoveBuff`). The duration is required, so a line without `for <n> seconds` fails at
        /// load instead of silently taking the manager's default.
        /// </summary>
        private StatementNode ParseBuff(BodyLineNode line, bool remove)
        {
            var words = line.Words;
            var node = new BuffNode { Line = line.Line, Remove = remove };
            int index = 2;
            if (index >= words.Count || words[index].Type != TokenType.Str)
                throw new ParseException(
                    remove
                        ? "a buff has a quoted name — `remove buff \"stim\" from me`"
                        : "a buff has a quoted name — `add buff \"stim\" to me for 8 seconds adding 40 to my Speed`",
                    line.Line);
            node.Name = words[index].Text;
            index++;
            bool sawDuration = false;

            while (index < words.Count)
            {
                Token word = words[index];
                if (word.Type != TokenType.Word)
                    throw new ParseException(
                        "`" + word.Text + "` does not belong here — a buff line uses `to`, `for <n> seconds`, " +
                        "`refresh`/`stack`/`ignore`, `adding <n> to my <stat>` and `multiplying my <stat> by <n>`",
                        word.Line);

                if (word.Text == "and")
                {
                    index++;
                    continue;
                }
                if (word.Text == "to" || word.Text == "from")
                {
                    if (index + 1 >= words.Count || words[index + 1].Type != TokenType.Word)
                        throw new ParseException("`" + word.Text + "` needs a target after it — `" + word.Text + " me`", word.Line);
                    node.Target = words[index + 1].Text;
                    index += 2;
                    continue;
                }
                if (remove)
                    throw new ParseException(
                        "`remove buff` only names the buff and the actor — `remove buff \"stim\" from me`",
                        word.Line);
                if (word.Text == "for")
                {
                    index++;
                    node.Duration = ReadValue(words, ref index, line.Line);
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "seconds")
                        throw new ParseException("the duration needs `seconds` after it — `for 8 seconds`", line.Line);
                    index++;
                    sawDuration = true;
                    continue;
                }
                if (word.Text == "refresh")
                {
                    node.Rule = BuffRule.Refresh;
                    index++;
                    continue;
                }
                if (word.Text == "stack")
                {
                    node.Rule = BuffRule.Stack;
                    index++;
                    continue;
                }
                if (word.Text == "ignore")
                {
                    node.Rule = BuffRule.Ignore;
                    index++;
                    continue;
                }
                if (word.Text == "adding")
                {
                    index++;
                    var modifier = new BuffModifierWord
                    {
                        Multiply = false,
                        Value = ReadValue(words, ref index, line.Line),
                    };
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "to")
                        throw new ParseException("`adding` says what it changes — `adding 40 to my Speed`", line.Line);
                    index++;
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "my")
                        throw new ParseException("a buff changes this actor's own stat — `adding 40 to my Speed`", line.Line);
                    index++;
                    int statStart = index;
                    while (index < words.Count && words[index].Type == TokenType.Word && words[index].Text != "and")
                        index++;
                    if (index == statStart)
                        throw new ParseException("`adding` needs the stat to change — `adding 40 to my Speed`", line.Line);
                    modifier.Stat = BuffStatText(words, statStart, index);
                    node.Modifiers.Add(modifier);
                    continue;
                }
                if (word.Text == "multiplying")
                {
                    index++;
                    if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "my")
                        throw new ParseException(
                            "a buff changes this actor's own stat — `multiplying my Speed by 1.5`", line.Line);
                    index++;
                    int statStart = index;
                    while (index < words.Count && words[index].Type == TokenType.Word && words[index].Text != "by")
                        index++;
                    if (index == statStart || index >= words.Count || words[index].Text != "by")
                        throw new ParseException("`multiplying` needs its factor — `multiplying my Speed by 1.5`", line.Line);
                    string stat = BuffStatText(words, statStart, index);
                    index++;
                    node.Modifiers.Add(new BuffModifierWord
                    {
                        Stat = stat,
                        Multiply = true,
                        Value = ReadValue(words, ref index, line.Line),
                    });
                    continue;
                }
                throw new ParseException(
                    "`" + word.Text + "` is not a buff word — use `for <n> seconds`, `refresh`/`stack`/`ignore`, " +
                    "`adding <n> to my <stat>` or `multiplying my <stat> by <n>`",
                    word.Line);
            }

            if (!remove && !sawDuration)
                throw new ParseException(
                    "an `add buff` line needs a duration — `add buff \"stim\" to me for 8 seconds adding 40 to my Speed`",
                    line.Line);
            return node;
        }

        /// <summary>The stat words a buff modifier names, joined so `my Max Health` stays one stat.</summary>
        private static string BuffStatText(List<Token> words, int from, int toExclusive)
        {
            var parts = new List<string>();
            for (int i = from; i < toExclusive && i < words.Count; i++)
                parts.Add(words[i].Text);
            return string.Join(" ", parts);
        }

        private StatementNode ParseRemove(BodyLineNode line)
        {
            var words = line.Words;
            int index = 1;
            // `remove key "<key>" from <table>` — drop one keyed table key (GTA2 language upgrade 1).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "key")
            {
                SplitValuePunctuation(words, 2);
                // `remove key Respect["Zaibatsu"]` — bracket target (GTA2 language upgrade 1 follow-up).
                if (TableValues.TryReadBracketTarget(words, 2, words.Count,
                        out VariableValue removeTable, out ValueNode removeTableKey, out int removeNext,
                        out string removeBracketError))
                {
                    CheckEndOfLine(words, removeNext, line.Line, removeTable.Owner.Length == 0
                        ? $"remove key {removeTable.Name}[\"<key>\"]"
                        : $"remove key my {removeTable.Name}[\"<key>\"]");
                    return new RemoveTableKeyNode { Line = line.Line, Target = removeTable, Key = removeTableKey };
                }
                if (removeBracketError != null)
                    throw new ParseException(removeBracketError, line.Line);
                int keyIndex = 2;
                if (!TableValues.TryReadKeyOperand(words, ref keyIndex, words.Count, out ValueNode removeKey, out string removeKeyError))
                    throw new ParseException(removeKeyError, line.Line);
                if (keyIndex >= words.Count || words[keyIndex].Type != TokenType.Word || words[keyIndex].Text != "from")
                    throw new ParseException("`remove key` joins the key and the table with `from` — `remove key \"Zaibatsu\" from Respect`", line.Line);
                keyIndex++;
                VariableValue removeTarget = ReadVariable(words, ref keyIndex, line.Line, "`remove key`");
                CheckEndOfLine(words, keyIndex, line.Line, "remove key \"Zaibatsu\" from Respect");
                return new RemoveTableKeyNode { Line = line.Line, Target = removeTarget, Key = removeKey };
            }
            // `remove buff "stim" from me` ends a buff (Task 38c).
            if (words.Count >= 2 && words[1].Type == TokenType.Word && words[1].Text == "buff")
                return ParseBuff(line, true);
            // `remove Sword from my inventory slot 3` — one item out of the 2-D grid
            // (Task_FPS Phase 6 Part B). The slot is the cell a click on the grid names.
            if (words.Count >= 5 && words[1].Type == TokenType.Word &&
                words[2].Text == "from" && words[3].Text == "my" && words[4].Text == "inventory")
            {
                if (words.Count < 7 || words[5].Type != TokenType.Word || words[5].Text != "slot" ||
                    words[6].Type != TokenType.Number)
                    throw new ParseException(
                        "`remove` from an inventory looks like this: `remove Sword from my inventory slot 3`",
                        line.Line);
                int slot = (int)System.Math.Round(words[6].Number);
                if (slot < 1)
                    throw new ParseException(
                        "inventory slots are numbered from 1 — `remove Sword from my inventory slot 3`",
                        line.Line);
                var inventoryRemove = new RemoveInventoryNode
                {
                    Line = line.Line,
                    Thing = words[1].Text,
                    Slot = slot,
                };
                CheckEndOfLine(words, 7, line.Line, "remove Sword from my inventory slot 3");
                return inventoryRemove;
            }
            // `remove Potion from my bag` — takes one named item out of the bag
            if (words.Count >= 5 && words[index].Type == TokenType.Word &&
                words[index + 1].Text == "from" && words[index + 2].Text == "my" && words[index + 3].Text == "bag")
            {
                var node = new BagRemoveNode { Line = line.Line, Thing = words[index].Text };
                CheckEndOfLine(words, index + 4, line.Line, "remove Potion from my bag");
                return node;
            }
            // `remove <value> from list <thing>` (round 2 §9.5) — the first matching row out
            // of a runtime list (absent is a silent no-op at run time).
            {
                int valueIndex = 1;
                ValueNode value = ReadValue(words, ref valueIndex, line.Line);
                if (value is MathValue)
                    throw new ParseException("`remove` takes one plain value — do the math in a `set` line instead", line.Line);
                if (valueIndex + 2 < words.Count && words[valueIndex].Text == "from" &&
                    words[valueIndex + 1].Text == "list" && words[valueIndex + 2].Type == TokenType.Word)
                {
                    var node = new RemoveListRowNode { Line = line.Line, Thing = words[valueIndex + 2].Text, Value = value };
                    CheckEndOfLine(words, valueIndex + 3, line.Line, "remove <value> from list QuestList");
                    return node;
                }
            }
            throw new ParseException("`remove` looks like this: `remove Potion from my bag`", line.Line);
        }

        private StatementNode ParseEquip(BodyLineNode line)
        {
            var words = line.Words;
            // `equip Sword` / `equip Ring 2` — takes that carried instance from the bag and wears it.
            // The number picks among same-named items (Task 37 F11) and counts from 1, the way the
            // grid and list rows do.
            if (words.Count >= 2 && words[1].Type == TokenType.Word)
            {
                var node = new EquipNode { Line = line.Line, Thing = words[1].Text };
                if (words.Count >= 3 && words[2].Type == TokenType.Number)
                {
                    if (!int.TryParse(words[2].Text, out int number) || number < 1)
                        throw new ParseException("`equip` counts carried items from 1, like `equip Ring 2`", words[2].Line);
                    node.Index = number - 1;
                    CheckEndOfLine(words, 3, line.Line, "equip Ring 2");
                    return node;
                }
                CheckEndOfLine(words, 2, line.Line, "equip Sword");
                return node;
            }
            throw new ParseException("`equip` looks like this: `equip Sword` or `equip Ring 2`", line.Line);
        }

        private StatementNode ParseDrop(BodyLineNode line)
        {
            var words = line.Words;
            // `drop Sword` — unequips if worn, takes from the bag, drops the item at my feet
            if (words.Count >= 2 && words[1].Type == TokenType.Word)
            {
                var node = new DropNode { Line = line.Line, Thing = words[1].Text };
                CheckEndOfLine(words, 2, line.Line, "drop Sword");
                return node;
            }
            throw new ParseException("`drop` looks like this: `drop Sword`", line.Line);
        }
    }
}
