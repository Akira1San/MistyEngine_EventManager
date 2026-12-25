using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>Statement dispatch: Classify maps one body line's words to the Parse* methods in the other partial files.</summary>
    public partial class EventParser
    {
        private void Classify(BodyLineNode line)
        {
            var first = line.Words[0];
            if (first.Type != TokenType.Word)
            {
                string kind = first.Type == TokenType.Number ? "a number" : "quoted text";
                throw new ParseException($"a line can't start with {kind} — lines start with a word", first.Line);
            }
            if (first.Text == "when")
                throw new ParseException("events stack one after another — a `when` never sits inside another event", first.Line);
            if (first.Text == "bind" && !(line.Words.Count > 1 && line.Words[1].Type == TokenType.Word && line.Words[1].Text == "player"))
                throw new ParseException("`bind` makes its own event, so it sits on its own line — like `bind ScoreLabel to Score` — not indented under a `when`", first.Line);
            if (first.Text == "if")
            {
                line.IsCondition = true;
                return;
            }
            // `elif <condition>` (GTA2 language upgrade 3): continues the `if`/`elif` chain above it.
            // Marked as a condition line too, so it owns an indented block like `if`; `IsElif` tells
            // the runtime it must stay shut once an earlier branch of the chain has run.
            if (first.Text == "elif")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`elif` needs a condition after it — like `elif WantedLevel is higher than 3`", first.Line);
                line.IsCondition = true;
                line.IsElif = true;
                return;
            }
            // `switch <value>` / `case <label>` (GTA2 language upgrade 3): the parser lowers the
            // whole switch to an `if`/`elif`/`otherwise` chain, so both are parser-only markers.
            if (first.Text == "switch")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`switch` needs a value after it — like `switch RadioStation`", first.Line);
                line.IsSwitch = true;
                return;
            }
            if (first.Text == "case")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`case` needs a label — like `case 0` or `case \"K-JAH\"`", first.Line);
                line.IsCase = true;
                return;
            }
            if (first.Text == "otherwise" || first.Text == "else")
            {
                if (line.Words.Count > 1)
                    throw new ParseException("`otherwise` stands alone on its line — it opens the block that runs when the condition above it is false", first.Line);
                line.IsOtherwise = true;
                return;
            }
            if (first.Text == "repeat")
            {
                ValidateRepeat(line);
                line.IsRepeat = true;
                return;
            }
            if (first.Text == "unless")
            {
                line.IsCondition = true;
                return;
            }
            // `all players dead` (Task 16 Part F) is a condition with no condition mark in it,
            // so name its shape here rather than adding `all` to the mark list.
            if (first.Text == "all" && line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word &&
                line.Words[1].Text == "players")
            {
                line.IsCondition = true;
                return;
            }
            // `me can attack air` / `me can attack other` is a condition with no condition mark in
            // it (13.7f): `can` is not a mark anywhere else, so name the shape here instead of
            // letting the line fall through to the action words.
            if (first.Text == "me" && line.Words.Count >= 4 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "can" &&
                line.Words[2].Type == TokenType.Word && line.Words[2].Text == "attack")
            {
                line.IsCondition = true;
                return;
            }
            // Weapon words (Task 16 Part C). `reload` is an action, and `weapon <name>` sets the
            // current weapon — while `weapon is Pistol` is the condition of the same shape, so
            // the check happens here, before the action-verb branch below.
            if (first.Text == "reload")
            {
                var reloadNode = new ReloadNode { Line = line.Line };
                int reloadIndex = 1;
                if (reloadIndex < line.Words.Count)
                {
                    if (!TryReadWeaponName(line.Words, ref reloadIndex, out string reloadWeapon, out string reloadVariable))
                        throw new ParseException("`reload` stands alone, or names a weapon like `reload Shotgun`", first.Line);
                    reloadNode.Weapon = reloadWeapon;
                    reloadNode.WeaponVariable = reloadVariable;
                }
                CheckEndOfLine(line.Words, reloadIndex, line.Line, "reload");
                line.Statement = reloadNode;
                return;
            }
            if (first.Text == "weapon")
            {
                if (line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word && line.Words[1].Text == "is")
                {
                    line.IsCondition = true;
                    return;
                }
                if (line.Words.Count < 2)
                    throw new ParseException("`weapon` needs a name, like `weapon \"Shotgun\"` — or use `weapon is Shotgun` as a condition", first.Line);
                var weaponNode = new SetWeaponNode { Line = line.Line };
                int weaponIndex = 1;
                weaponNode.Value = ReadValue(line.Words, ref weaponIndex, line.Line);
                CheckEndOfLine(line.Words, weaponIndex, line.Line, "weapon \"Shotgun\"");
                line.Statement = weaponNode;
                return;
            }
            // Action verbs take priority over condition marks, so `print W is held`
            // isn't misclassified as a condition just because `is` is a condition mark.
            // Cursor words (Task 48 Part E): `set cursor "Attack"`, `set cursor to default`,
            // `push cursor "Attack"` / `pop cursor`, `hide cursor` / `show cursor`. They are
            // checked before the word table because `pop` is not an action word anywhere else -
            // and before the generic `set` / `push` / `hide` forms, so "cursor" is never read as
            // a variable name or as an actor to hide.
            if (line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word &&
                line.Words[1].Text == "cursor")
            {
                CursorNode cursor = ParseCursor(line);
                if (cursor != null)
                {
                    line.Statement = cursor;
                    return;
                }
            }
            // `clear dialogue` — dismiss the whole open dialogue in one word (Task 35 Part D).
            // Checked before the action-word table so `dialogue` is never read as a thing.
            if (first.Text == "clear" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "dialogue")
            {
                CheckEndOfLine(line.Words, 2, line.Line, "clear dialogue");
                line.Statement = new ClearDialogueNode { Line = line.Line };
                return;
            }
            // `clear list <thing>` — empty a runtime list (Task 34 Part A). Checked before the
            // action-word table so `list` is never read as a thing.
            // `run "<name>"` (round 2 §9.4) — jump to a named block in this sheet; checked
            // before the action-word table so `run` is never read as an action verb.
            if (first.Text == "run")
            {
                if (!RunValues.TryParseCall(line.Words, 0, line.Words.Count, out string runName,
                        out List<ValueNode> runArgs, out string runError))
                    throw new ParseException(runError ?? "`run` needs a block name — `run \"cleanup\"`", first.Line);
                line.Statement = new RunBlockNode { Line = line.Line, Name = runName, Args = runArgs };
                return;
            }
            // `return <value>` (GTA2 language upgrade 5): ends a named block and gives the value
            // to a value-form `run`. Only valid inside a named block; NamedBlockAudit checks that.
            if (first.Text == "return")
            {
                if (line.Words.Count < 2)
                    throw new ParseException("`return` needs a value — like `return 500 * my Multiplier`", first.Line);
                var returnNode = new ReturnNode { Line = line.Line };
                int returnIndex = 1;
                returnNode.Value = ReadExpressionValue(line.Words, ref returnIndex, line.Line);
                CheckEndOfLine(line.Words, returnIndex, line.Line, "return <value>");
                line.Statement = returnNode;
                return;
            }
            if (first.Text == "clear" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "list")
            {
                if (line.Words.Count != 3 || line.Words[2].Type != TokenType.Word)
                    throw new ParseException("`clear list` names the list — `clear list QuestList`", line.Line);
                CheckEndOfLine(line.Words, 3, line.Line, "clear list QuestList");
                line.Statement = new ClearListNode { Line = line.Line, Thing = line.Words[2].Text };
                return;
            }
            // `clear grid <thing>` — empty a runtime grid (Task 34 Part B).
            if (first.Text == "clear" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "grid")
            {
                if (line.Words.Count != 3 || line.Words[2].Type != TokenType.Word)
                    throw new ParseException("`clear grid` names the grid — `clear grid BagGrid`", line.Line);
                CheckEndOfLine(line.Words, 3, line.Line, "clear grid BagGrid");
                line.Statement = new ClearGridNode { Line = line.Line, Thing = line.Words[2].Text };
                return;
            }
            // `clear <table>` / `clear my <table>` — empty a keyed table (GTA2 language upgrade 1).
            // `clear orders` and other lowercase words stay action words, so only a capitalised
            // global table or a `my`/`global` form is read here.
            if (first.Text == "clear")
            {
                StatementNode clearTable = TryParseClearTable(line);
                if (clearTable != null)
                {
                    line.Statement = clearTable;
                    return;
                }
            }
            // `fill list <thing> from my bag` — the one fill word (Task 34 Part A): the runtime
            // turns the bag's stacks into rows, so a bag window needs no line per item.
            if (first.Text == "fill" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "list")
            {
                line.Statement = ParseFillList(line);
                return;
            }
            // `hold inventory slot <n>` / `move held item to slot <n>` — click-then-click moves
            // (Task_FPS Phase 6 Part C). Checked before the action-word table because `hold` and
            // `move` are already movement words.
            if (first.Text == "hold" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "inventory")
            {
                line.Statement = ParseHoldInventory(line);
                return;
            }
            if (first.Text == "move" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "held")
            {
                line.Statement = ParseMoveHeldItem(line);
                return;
            }
            // `buy <thing> [for <n> credits]` / `sell …` — the vendor pair (Task_FPS Phase 6 Part
            // D). Checked before the action-word table so the verb is never read as a thing.
            if (first.Text == "buy" || first.Text == "sell")
            {
                line.Statement = ParseTrade(line, first.Text == "buy");
                return;
            }
            // `combine <thing> with <thing> [into <thing>]` — crafting (Task_FPS Phase 6 Part E).
            // The recipe itself comes from `RecipeData.events` at run time, so this branch only
            // records the pair and the result the author expected.
            if (first.Text == "combine")
            {
                line.Statement = ParseCombine(line);
                return;
            }
            // `fill grid <thing> from my bag` — the same one fill word for a grid (Task 34 Part B).
            if (first.Text == "fill" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "grid")
            {
                line.Statement = ParseFillGrid(line);
                return;
            }
            // `talk to "<name>"` — runs a `.dialog` conversation on this sheet (Task 50 Part B).
            // Checked before the action-word table so `talk` is never read as a thing.
            if (first.Text == "talk" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "to")
            {
                if (line.Words.Count < 3)
                    throw new ParseException("`talk to` needs the conversation's name — like `talk to \"Innkeeper\"` (a `.dialog` file in GameFiles, without the extension)", line.Line);
                var talk = new TalkNode { Line = line.Line };
                int talkIndex = 2;
                talk.Value = ReadValue(line.Words, ref talkIndex, line.Line);
                CheckEndOfLine(line.Words, talkIndex, line.Line, "talk to \"<name>\"");
                line.Statement = talk;
                return;
            }
            // `show choice "…"` — numbered dialogue choices (Task 35 Part C). Checked before the
            // action-word table so `choice` is never read as an actor to show.
            if (first.Text == "show" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "choice")
            {
                line.Statement = ParseShowChoice(line);
                return;
            }
            // `type text "…" into <thing> speed <n>` — the typewriter (Task 35 Part A). Checked
            // before the action-word table so its own statement carries the timing.
            if (first.Text == "type" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "text")
            {
                line.Statement = ParseTypeText(line);
                return;
            }
            // `expect <condition>` — Task 51 Part A. Any condition the language accepts; the words
            // are kept and read through Conditions.Parse when the case runs.
            if (first.Text == "expect")
            {
                var expect = new ExpectNode { Line = line.Line };
                for (int i = 1; i < line.Words.Count; i++)
                    expect.Words.Add(line.Words[i]);
                if (expect.Words.Count == 0)
                    throw new ParseException("`expect` needs a condition — like `expect my Health is 3`", line.Line);
                Conditions.ValidateGrouping(expect.Words);
                var parts = new List<string>();
                foreach (Token word in expect.Words)
                    parts.Add(word.Text);
                expect.Text = string.Join(" ", parts);
                line.Statement = expect;
                return;
            }
            // `pass` — Task 51 Part A. Closes the currently running self-test case as passed;
            // `pass` outside a case is a friendly runtime error, not a parse error.
            if (first.Text == "pass")
            {
                CheckEndOfLine(line.Words, 1, line.Line, "pass");
                line.Statement = new PassNode { Line = line.Line };
                return;
            }
            // Task 51 Part B: `test "<label>"` names the current self-test case; a no-op at
            // runtime, the label is captured at load by EventRuntime.ReadyTree.
            if (first.Text == "test")
            {
                if (line.Words.Count != 2 || line.Words[1].Type != TokenType.Str)
                    throw new ParseException("`test` needs a quoted label — like `test \"player can jump\"`", line.Line);
                CheckEndOfLine(line.Words, 2, line.Line, "test \"<label>\"");
                line.Statement = new TestNode { Line = line.Line, Label = line.Words[1].Text };
                return;
            }
            // Task 51 Part B: `self test timeout <n> seconds` sets the self-test deadline.
            if (first.Text == "self")
            {
                if (line.Words.Count < 2 || line.Words[1].Type != TokenType.Word || line.Words[1].Text != "test")
                    throw UnknownWord(first);
                if (line.Words.Count != 5 || line.Words[2].Text != "timeout" || line.Words[3].Type != TokenType.Number ||
                    line.Words[4].Text != "seconds")
                    throw new ParseException("`self test timeout` reads `self test timeout <n> seconds` — like `self test timeout 2 seconds`", line.Line);
                CheckEndOfLine(line.Words, 5, line.Line, "self test timeout <n> seconds");
                line.Statement = new TimeoutNode { Line = line.Line, Seconds = line.Words[3].Number };
                return;
            }
            // `delete save "slot"` (Task 30 Part E): `delete` is not an action word anywhere
            // else, so the disk word is checked here and then handed to ActionWords like every
            // other ordinary action line.
            if (first.Text == "delete" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "save")
            {
                var deleteRaw = new RawActionNode { Line = line.Line };
                deleteRaw.Words.AddRange(line.Words);
                line.Statement = deleteRaw;
                return;
            }
            // `complete objective "<id>"` / `fail objective "<id>"` (Task_FPS Phase 7): neither
            // verb is an action word anywhere else, so they are read here and become their own
            // statement rather than a raw action a later system might try to interpret.
            if ((first.Text == "complete" || first.Text == "fail") && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "objective")
            {
                if (line.Words.Count != 3 || line.Words[2].Type != TokenType.Str)
                    throw new ParseException($"`{first.Text} objective` names the objective in quotes — `{first.Text} objective \"reach_lab\"`", line.Line);
                line.Statement = new ObjectiveNode
                {
                    Line = line.Line,
                    Id = line.Words[2].Text,
                    Failed = first.Text == "fail",
                };
                return;
            }
            // `change state <name>` (optimization task 4): like `set state`, but it does nothing
            // when the sheet is already in that state — no `when state is` re-fire and no reset
            // of `my state time`.
            if (first.Text == "change" && line.Words.Count >= 2 &&
                line.Words[1].Type == TokenType.Word && line.Words[1].Text == "state")
            {
                line.Statement = ParseChangeState(line);
                return;
            }
            if (Array.IndexOf(WordRegistry.ActionWords, first.Text) >= 0)
            {
            if (first.Text == "set")
            {
                if (line.Words.Count >= 2 && line.Words[1].Type == TokenType.Word && line.Words[1].Text == "state")
                {
                    line.Statement = ParseSetState(line);
                    return;
                }
                line.Statement = ParseSet(line);
                return;
            }
            if (first.Text == "add")
            {
                line.Statement = ParseAdd(line);
                return;
            }
            if (first.Text == "deduct")
            {
                line.Statement = ParseDeduct(line);
                return;
            }
            if (first.Text == "increase")
            {
                line.Statement = ParseIncrease(line);
                return;
            }
            if (first.Text == "remove")
            {
                line.Statement = ParseRemove(line);
                return;
            }
            if (first.Text == "equip")
            {
                line.Statement = ParseEquip(line);
                return;
            }
            if (first.Text == "drop")
            {
                line.Statement = ParseDrop(line);
                return;
            }
            if (first.Text == "play")
            {
                if (line.Words.Count >= 4 && line.Words[1].Text == "step" && line.Words[2].Text == "sound" && line.Words[3].Type == TokenType.Str)
                {
                    line.Statement = new PlayStepSoundNode { Line = line.Line, Material = line.Words[3].Text };
                    return;
                }
            }
                var action = new RawActionNode { Line = line.Line };
                action.Words.AddRange(line.Words);
                line.Statement = action;
                return;
            }
            bool hasConditionMark = false;
            foreach (var w in line.Words)
            {
                if (w.Type == TokenType.Word && Array.IndexOf(WordRegistry.ConditionMarks, w.Text) >= 0)
                {
                    hasConditionMark = true;
                    break;
                }
            }
            if (hasConditionMark)
            {
                line.IsCondition = true;
                return;
            }
            if (first.Text == "use")
            {
                var useRaw = new RawActionNode { Line = line.Line };
                useRaw.Words.AddRange(line.Words);
                line.Statement = useRaw;
                return;
            }
            throw UnknownWord(first);
        }
    }
}
