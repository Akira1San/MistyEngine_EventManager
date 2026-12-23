using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>Miscellaneous statement parsers: clear table, list and grid rows/slots, inventory, trade/combine, dialogue UI and type text.</summary>
    public partial class EventParser
    {
        /// <summary>
        /// Reads <c>clear &lt;table&gt;</c> / <c>clear my &lt;table&gt;</c> (GTA2 language upgrade 1).
        /// Returns null when the line is not that shape, so <c>clear orders</c> and the list and
        /// grid forms keep their own paths.
        /// </summary>
        private StatementNode TryParseClearTable(BodyLineNode line)
        {
            var words = line.Words;
            string owner = "";
            int nameIndex = 1;
            if (words.Count == 3 && words[1].Type == TokenType.Word &&
                (words[1].Text == "my" || words[1].Text == "me" || words[1].Text == "global"))
            {
                owner = words[1].Text == "global" ? "" : "my";
                nameIndex = 2;
            }
            if (words.Count != nameIndex + 1 || words[nameIndex].Type != TokenType.Word)
                return null;
            string name = words[nameIndex].Text;
            if (owner.Length == 0 && (name.Length == 0 || !char.IsUpper(name[0])))
                return null;
            if (name == "key" || name == "of")
                return null;
            return new ClearTableNode
            {
                Line = line.Line,
                Target = new VariableValue { Line = words[nameIndex].Line, Owner = owner, Name = name },
            };
        }

        /// <summary>
        /// <c>add to backlog "&lt;text&gt;"</c> — Task 35 Part D. The line is kept as written; the
        /// bridge fills the scene's newest row labels with the history.
        /// </summary>
        private StatementNode ParseAddListRow(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "add row to list QuestList with \"Find the key\"";
            if (words.Count < 6 || words[2].Type != TokenType.Word || words[2].Text != "to" ||
                words[3].Type != TokenType.Word || words[3].Text != "list" ||
                words[4].Type != TokenType.Word || words[5].Type != TokenType.Word || words[5].Text != "with")
                throw new ParseException($"`add row` looks like this: `{shape}`", line.Line);
            var node = new AddListRowNode { Line = line.Line, Thing = words[4].Text };
            int index = 6;
            if (index >= words.Count)
                throw new ParseException($"`add row to list {node.Thing}` needs the value after `with` — `{shape}`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"add row to list {node.Thing} with <value>");
            return node;
        }

        private StatementNode ParseSetListRow(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "set row 1 of list QuestList to my Quest";
            if (words.Count < 7 || words[2].Type != TokenType.Number ||
                words[3].Type != TokenType.Word || words[3].Text != "of" ||
                words[4].Type != TokenType.Word || words[4].Text != "list" ||
                words[5].Type != TokenType.Word || words[6].Type != TokenType.Word || words[6].Text != "to")
                throw new ParseException($"`set row` looks like this: `{shape}`", line.Line);
            int number = (int)words[2].Number;
            if (number < 1 || words[2].Number != number)
                throw new ParseException($"rows are numbered from 1 — `set row 1 of list {words[5].Text} to my Quest`", line.Line);
            var node = new SetListRowNode { Line = line.Line, Thing = words[5].Text, Index = number };
            int index = 7;
            if (index >= words.Count)
                throw new ParseException($"`set row {number} of list {node.Thing}` needs the value after `to`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set row {number} of list {node.Thing} to <value>");
            return node;
        }

        private StatementNode ParseSetGridSlot(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "set slot 1 of grid BagGrid to Sword";
            if (words.Count < 7 || words[2].Type != TokenType.Number ||
                words[3].Type != TokenType.Word || words[3].Text != "of" ||
                words[4].Type != TokenType.Word || words[4].Text != "grid" ||
                words[5].Type != TokenType.Word)
                throw new ParseException($"`set slot` looks like this: `{shape}` or `set slot 3 of grid BagGrid empty`", line.Line);
            int number = (int)words[2].Number;
            if (number < 1 || words[2].Number != number)
                throw new ParseException($"slots are numbered from 1 — `set slot 1 of grid {words[5].Text} to Sword`", line.Line);
            if (words[6].Type == TokenType.Word && words[6].Text == "empty")
            {
                CheckEndOfLine(words, 7, line.Line, $"set slot {number} of grid {words[5].Text} empty");
                return new SetGridSlotNode { Line = line.Line, Thing = words[5].Text, Index = number, IsEmpty = true };
            }
            if (words[6].Type != TokenType.Word || words[6].Text != "to")
                throw new ParseException($"`set slot` joins the item with `to`, or clears it with `empty` — `{shape}`", line.Line);
            var node = new SetGridSlotNode { Line = line.Line, Thing = words[5].Text, Index = number };
            int index = 7;
            if (index >= words.Count)
                throw new ParseException($"`set slot {number} of grid {node.Thing}` needs the item after `to`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"set slot {number} of grid {node.Thing} to <value>");
            return node;
        }

        private StatementNode ParseFillGrid(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "fill grid BagGrid from my bag";
            if (words.Count != 6 || words[2].Type != TokenType.Word ||
                words[3].Type != TokenType.Word || words[3].Text != "from" ||
                words[4].Type != TokenType.Word || words[4].Text != "my" ||
                words[5].Type != TokenType.Word || words[5].Text != "bag")
                throw new ParseException($"`fill grid` looks like this: `{shape}`", line.Line);
            CheckEndOfLine(words, 6, line.Line, shape);
            return new FillGridNode { Line = line.Line, Thing = words[2].Text };
        }

        /// <summary><c>hold inventory slot 3</c>: names the cell a move starts from. The slot may
        /// also be a value (`hold inventory slot my ClickedSlotIndex`) for wildcard blocks.</summary>
        private StatementNode ParseHoldInventory(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "hold inventory slot 3";
            if (words.Count < 4 || words[2].Type != TokenType.Word || words[2].Text != "slot")
                throw new ParseException($"`hold` looks like this: `{shape}`", line.Line);
            if (words[3].Type != TokenType.Number)
            {
                int index = 3;
                ValueNode value = ReadValue(words, ref index, line.Line);
                if (index != words.Count)
                    throw new ParseException($"`hold` looks like this: `{shape}`", line.Line);
                return new HoldInventoryNode { Line = line.Line, SlotValue = value };
            }
            if (words.Count != 4)
                throw new ParseException($"`hold` looks like this: `{shape}`", line.Line);
            int slot = (int)System.Math.Round(words[3].Number);
            if (slot < 1)
                throw new ParseException(
                    "inventory slots are numbered from 1 — `hold inventory slot 3`", line.Line);
            CheckEndOfLine(words, 4, line.Line, shape);
            return new HoldInventoryNode { Line = line.Line, Slot = slot };
        }

        /// <summary><c>move held item to slot 9</c>: the second click of a click-then-click move.
        /// The slot may also be a value (`move held item to slot my ClickedSlotIndex`).</summary>
        private StatementNode ParseMoveHeldItem(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "move held item to slot 9";
            if (words.Count < 6 || words[2].Type != TokenType.Word || words[2].Text != "item" ||
                words[3].Type != TokenType.Word || words[3].Text != "to" ||
                words[4].Type != TokenType.Word || words[4].Text != "slot")
                throw new ParseException($"`move held` looks like this: `{shape}`", line.Line);
            if (words[5].Type != TokenType.Number)
            {
                int index = 5;
                ValueNode value = ReadValue(words, ref index, line.Line);
                if (index != words.Count)
                    throw new ParseException($"`move held` looks like this: `{shape}`", line.Line);
                return new MoveHeldItemNode { Line = line.Line, SlotValue = value };
            }
            if (words.Count != 6)
                throw new ParseException($"`move held` looks like this: `{shape}`", line.Line);
            int slot = (int)System.Math.Round(words[5].Number);
            if (slot < 1)
                throw new ParseException(
                    "inventory slots are numbered from 1 — `move held item to slot 9`", line.Line);
            CheckEndOfLine(words, 6, line.Line, shape);
            return new MoveHeldItemNode { Line = line.Line, Slot = slot };
        }

        /// <summary>
        /// <c>buy Sword</c> / <c>buy Sword for 120 credits</c> / <c>sell Sword</c> (Task_FPS Phase
        /// 6 Part D). The item must be one word, and `for` may be followed by the number alone or
        /// by `credits`, so both reads of the same line work. The price is a literal, not a
        /// variable: a price that changes with the world belongs in `VendorData.events`.
        /// </summary>
        private StatementNode ParseTrade(BodyLineNode line, bool buying)
        {
            var words = line.Words;
            string verb = buying ? "buy" : "sell";
            string shape = verb + " Sword for 120 credits";
            if (words.Count < 2 || words[1].Type != TokenType.Word)
                throw new ParseException($"`{verb}` needs the item — `{shape}`", line.Line);
            string thing = words[1].Text;
            int index = 2;
            bool hasPrice = false;
            double price = 0;
            if (index < words.Count)
            {
                if (words[index].Type != TokenType.Word || words[index].Text != "for")
                    throw new ParseException($"`{verb}` looks like this: `{shape}`", line.Line);
                index++;
                if (index >= words.Count || words[index].Type != TokenType.Number)
                    throw new ParseException($"`for` takes a price — `{shape}`", line.Line);
                price = words[index].Number;
                if (price < 0)
                    throw new ParseException($"a price is zero or more — `{shape}`", line.Line);
                index++;
                if (index < words.Count)
                {
                    if (words[index].Type != TokenType.Word || words[index].Text != "credits")
                        throw new ParseException($"`for` takes a price in credits — `{shape}`", line.Line);
                    index++;
                }
                hasPrice = true;
            }
            CheckEndOfLine(words, index, line.Line, shape);
            if (buying)
                return new BuyNode { Line = line.Line, Thing = thing, HasPrice = hasPrice, Price = price };
            return new SellNode { Line = line.Line, Thing = thing, HasPrice = hasPrice, Price = price };
        }

        /// <summary>
        /// <c>combine Ring with Amulet</c> / <c>combine Ring with Amulet into Crate</c> (Task_FPS
        /// Phase 6 Part E). Both ingredients are one word, like every item name; `into` only says
        /// which result the author meant, so the line can confirm a recipe but never invent one.
        /// An ingredient may also be a value (`combine my First with my Second`) so a staging
        /// panel can combine what the player picked without naming items in the sheet.
        /// </summary>
        private StatementNode ParseCombine(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "combine Ring with Amulet into Crate";
            int index = 1;
            var node = new CombineNode { Line = line.Line };
            if (!TryReadCombineOperand(words, ref index, out ValueNode firstValue, out string first))
                throw new ParseException($"`combine` needs the first item — `{shape}`", line.Line);
            node.First = first;
            node.FirstValue = firstValue;
            if (index >= words.Count || words[index].Type != TokenType.Word ||
                words[index].Text != "with")
                throw new ParseException(
                    $"`combine` reads `combine <thing> with <thing>` — `{shape}`", line.Line);
            index++;
            if (!TryReadCombineOperand(words, ref index, out ValueNode secondValue, out string second))
                throw new ParseException($"`with` needs the second item — `{shape}`", line.Line);
            node.Second = second;
            node.SecondValue = secondValue;
            if (index < words.Count)
            {
                if (words[index].Type != TokenType.Word || words[index].Text != "into")
                    throw new ParseException($"`combine` looks like this: `{shape}`", line.Line);
                index++;
                if (index >= words.Count || words[index].Type != TokenType.Word)
                    throw new ParseException($"`into` needs the result — `{shape}`", line.Line);
                node.HasTarget = true;
                node.Target = words[index].Text;
                index++;
            }
            CheckEndOfLine(words, index, line.Line, shape);
            return node;
        }

        /// <summary>One combine ingredient: a literal item word, or `my &lt;Var&gt;` / `other's
        /// &lt;Var&gt;` read as a variable when the line runs.</summary>
        private static bool TryReadCombineOperand(List<Token> words, ref int index,
            out ValueNode value, out string literal)
        {
            value = null;
            literal = "";
            if (index >= words.Count || words[index].Type != TokenType.Word)
                return false;
            string head = words[index].Text;
            int line = words[index].Line;
            if ((head == "my" || head == "other's") && index + 1 < words.Count &&
                words[index + 1].Type == TokenType.Word)
            {
                value = new VariableValue
                {
                    Line = line,
                    Owner = head == "my" ? "my" : "other",
                    Name = words[index + 1].Text,
                };
                index += 2;
                return true;
            }
            literal = head;
            index++;
            return true;
        }

        private StatementNode ParseFillList(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "fill list BagList from my bag";
            if (words.Count != 6 || words[2].Type != TokenType.Word ||
                words[3].Type != TokenType.Word || words[3].Text != "from" ||
                words[4].Type != TokenType.Word || words[4].Text != "my" ||
                words[5].Type != TokenType.Word || words[5].Text != "bag")
                throw new ParseException($"`fill list` looks like this: `{shape}`", line.Line);
            CheckEndOfLine(words, 6, line.Line, shape);
            return new FillListNode { Line = line.Line, Thing = words[2].Text };
        }

        private StatementNode ParseAddBacklog(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "add to backlog \"Innkeeper: Hello.\"";
            if (words.Count < 4 || words[3].Type != TokenType.Str)
                throw new ParseException($"`add to backlog` needs the line in quotes — `{shape}`", line.Line);
            var node = new AddBacklogNode { Line = line.Line };
            int index = 3;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, "add to backlog \"<text>\"");
            return node;
        }

        /// <summary>
        /// <c>show choice "&lt;text&gt;"</c> — Task 35 Part C. The button is scene content, so the
        /// line only carries the words; the runtime finds the next slot and numbers it.
        /// </summary>
        private StatementNode ParseShowChoice(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "show choice \"I need a room.\"";
            if (words.Count < 3 || words[2].Type != TokenType.Str)
                throw new ParseException($"`show choice` needs the words on the button in quotes — `{shape}`", line.Line);
            var node = new ShowChoiceNode { Line = line.Line };
            int index = 2;
            node.Value = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, "show choice \"<text>\"");
            return node;
        }

        /// <summary>
        /// <c>set portrait of &lt;thing&gt; to "&lt;sprite&gt;"</c> — Task 35 Part B. The sprite is the
        /// same loose name <c>set image of</c> and <c>play sound</c> take (no folder, no
        /// extension, case ignored), resolved by the bridge's shared texture index.
        /// </summary>
        private StatementNode ParseSetPortrait(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "set portrait of PortraitBox to \"innkeeper\"";
            if (words.Count < 5 || words[2].Type != TokenType.Word || words[2].Text != "of" ||
                words[3].Type != TokenType.Word)
                throw new ParseException($"`set portrait` names the actor and then the sprite — `{shape}`", line.Line);
            var node = new SetPortraitNode { Line = line.Line, Thing = words[3].Text };
            int index = 4;
            if (words[index].Type != TokenType.Word || words[index].Text != "to")
                throw new ParseException($"a `set portrait` line joins the actor and the sprite with `to` — `{shape}`", line.Line);
            index++;
            if (index >= words.Count)
                throw new ParseException($"`set portrait of {node.Thing}` needs a sprite name — `{shape}`", line.Line);
            var value = ReadValue(words, ref index, line.Line);
            node.Sprite = value is TextValue text ? text.Text : Values.Describe(value);
            CheckEndOfLine(words, index, line.Line, $"set portrait of {node.Thing} to \"<sprite>\"");
            return node;
        }

        /// <summary>
        /// <c>type text "&lt;text&gt;" into &lt;thing&gt; speed &lt;n&gt;</c> — Task 35 Part A. The text and
        /// the speed both take a value, so a character sheet can type a variable line at
        /// <c>my TypeSpeed</c> as well as a quoted one.
        /// </summary>
        private StatementNode ParseTypeText(BodyLineNode line)
        {
            var words = line.Words;
            const string shape = "type text \"Hello, traveler.\" into DialogLabel speed 30";
            var node = new TypeTextNode { Line = line.Line };
            int index = 2;
            if (index >= words.Count || (words[index].Type != TokenType.Str && words[index].Type != TokenType.Word))
                throw new ParseException($"`type text` needs the words to type — `{shape}`", line.Line);
            node.Value = ReadValue(words, ref index, line.Line);
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "into")
                throw new ParseException($"a `type text` line joins the words and the label with `into` — `{shape}`", line.Line);
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word)
                throw new ParseException($"after `into` comes the name of the thing to type into — `{shape}`", line.Line);
            node.Target = words[index].Text;
            index++;
            if (index >= words.Count || words[index].Type != TokenType.Word || words[index].Text != "speed")
                throw new ParseException($"`type text` needs a speed after the label, in characters per second — `{shape}`", line.Line);
            index++;
            if (index >= words.Count)
                throw new ParseException($"after `speed` comes a number, like `{shape}`", line.Line);
            node.Speed = ReadValue(words, ref index, line.Line);
            CheckEndOfLine(words, index, line.Line, $"type text \"<text>\" into {node.Target} speed <n>");
            return node;
        }
    }
}
