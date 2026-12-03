using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Game
{
    /// <summary>
    /// A <c>.dialog</c> file that could not be read (Task 50 Part A). The message names the file,
    /// the line and the node, because a dialogue file is prose: "line 12" alone leaves a writer
    /// scrolling.
    /// </summary>
    public class DialogueParseException : Exception
    {
        public string File = "";
        public int Line;
        public string Node = "";

        public DialogueParseException(string file, int line, string node, string message)
            : base(Describe(file, line, node, message))
        {
            File = file ?? "";
            Line = line;
            Node = node ?? "";
        }

        private static string Describe(string file, int line, string node, string message)
        {
            var text = new StringBuilder();
            text.Append(string.IsNullOrEmpty(file) ? "a dialogue file" : file);
            if (line > 0)
                text.Append(" line ").Append(line);
            if (!string.IsNullOrEmpty(node))
                text.Append(" (node ").Append(node).Append(')');
            text.Append(": ").Append(message);
            return text.ToString();
        }
    }

    /// <summary>
    /// Reads one <c>.dialog</c> file into a <see cref="DialogueProgram"/> (Task 50 Part A): the
    /// grammar of <c>== node ==</c>, spoken lines, <c>&gt; choice -&gt; target</c>,
    /// <c>-&gt; target</c> and the closed tag set, each node compiled into exactly the Task 35 nodes
    /// a hand-written sheet would run. Pure — no Flax types and no file access — so the format is
    /// tested from strings; the loader in Part B reads the text and hands it here.
    ///
    /// A dialogue file holds no event words at all. Logic lives in <c>.events</c>: the file says
    /// what is said, in what order, under which condition, and the two words
    /// <c>talk to "&lt;name&gt;"</c> / <c>when dialogue ends</c> start and end it.
    /// </summary>
    public class DialogueFileParser
    {
        private string file = "";
        private DialogueProgram program;
        private DialogueNodeDef node;
        private List<StatementNode> body = new List<StatementNode>();
        private List<string> flags = new List<string>();
        private string label = DialogueTags.DefaultLabel;
        private double speed = DialogueTags.DefaultSpeed;
        private ConditionNode gate;
        private string gateText = "";
        private string jump = "";
        private int jumpLine;

        // Carried across nodes until changed or cleared: a conversation usually has one narrator.
        private string speaker = "";
        private string voice = "";
        private string portraitThing = "";
        private string portraitSprite = "";

        // What the compiled nodes have already said, so a change is emitted once and only where it
        // happens — a node that keeps the speaker compiles no second `set speaker`.
        private string emittedSpeaker = "";
        private string emittedVoice = "";
        private string emittedPortraitThing = "";
        private string emittedPortraitSprite = "";

        /// <summary>
        /// Reads a whole file. <paramref name="fileName"/> is used for the conversation's name (its
        /// file name without <c>.dialog</c>, and without any folder) and for the errors' prefix;
        /// pass an empty string when parsing a snippet in a test.
        /// </summary>
        public DialogueProgram Parse(string source, string fileName = "")
        {
            file = fileName ?? "";
            program = new DialogueProgram { Name = ConversationName(file) };
            node = null;
            body = new List<StatementNode>();
            flags = new List<string>();
            label = DialogueTags.DefaultLabel;
            speed = DialogueTags.DefaultSpeed;
            gate = null;
            gateText = "";
            jump = "";
            jumpLine = 0;
            speaker = "";
            voice = "";
            portraitThing = "";
            portraitSprite = "";
            emittedSpeaker = "";
            emittedVoice = "";
            emittedPortraitThing = "";
            emittedPortraitSprite = "";

            var lines = (source ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string text = Strip(lines[i]);
                if (text.Length == 0)
                    continue;
                ParseLine(text, i + 1);
            }
            CloseNode();

            if (program.Nodes.Count == 0)
                throw new DialogueParseException(file, 0, "",
                    "a conversation needs at least one node — start one with `== greet ==`");

            ValidateTargets();
            return program;
        }

        /// <summary>The conversation's name: <c>Dialogue/Innkeeper.dialog</c> is <c>Innkeeper</c>.</summary>
        public static string ConversationName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
                return "";
            int slash = Math.Max(fileName.LastIndexOf('/'), fileName.LastIndexOf('\\'));
            string name = slash >= 0 ? fileName.Substring(slash + 1) : fileName;
            if (name.EndsWith(".dialog", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - ".dialog".Length);
            return name.Trim();
        }

        /// <summary>One line without its leading/trailing spaces and without a <c>#</c> comment.</summary>
        private static string Strip(string line)
        {
            int hash = line.IndexOf('#');
            if (hash >= 0)
                line = line.Substring(0, hash);
            return line.Trim();
        }

        private void ParseLine(string text, int line)
        {
            if (text.StartsWith("==", StringComparison.Ordinal))
            {
                ParseNodeHeader(text, line);
                return;
            }
            if (text[0] == '@')
            {
                ParseTag(text, line);
                return;
            }
            if (text.StartsWith("->", StringComparison.Ordinal))
            {
                ParseJump(text, line);
                return;
            }
            if (text[0] == '>')
            {
                ParseChoice(text, line);
                return;
            }
            AddSpokenLine(text, line);
        }

        private void ParseNodeHeader(string text, int line)
        {
            if (text.Length < 7 || !text.EndsWith("==", StringComparison.Ordinal))
                throw Error(line, "a node starts with `== name ==` — two equals signs, the name, then two more");
            string name = text.Substring(2, text.Length - 4).Trim();
            if (name.Length == 0)
                throw Error(line, "a node needs a name between the equals signs — like `== greet ==`");
            foreach (char c in name)
            {
                if (!char.IsLetterOrDigit(c) && c != ' ' && c != '_' && c != '-')
                    throw Error(line,
                        $"the node name \u201C{name}\u201D has \u201C{c}\u201D in it — node names use letters, numbers, spaces, `_` and `-`");
            }
            if (program.Find(name) != null)
                throw Error(line,
                    $"there are two nodes called `{name}` — a conversation can't have two with the same name (ignoring case)");
            StartNode(name, line);
        }

        private void StartNode(string name, int line)
        {
            CloseNode();
            node = new DialogueNodeDef { Name = name, Line = line };
            program.Nodes.Add(node);
            // `@label` and `@speed` are per node: scene wiring and pacing belong to the node, not
            // to the rest of the file. `@speaker`, `@portrait` and `@voice` carry across.
            label = DialogueTags.DefaultLabel;
            speed = DialogueTags.DefaultSpeed;
            gate = null;
            gateText = "";
            jump = "";
            jumpLine = 0;
            body = new List<StatementNode>();
            flags = new List<string>();
        }

        /// <summary>Compiles the finished node: its flags first (they are set on entry), then the
        /// lines and choices in written order, then <c>clear dialogue</c> for <c>-&gt; end</c>.</summary>
        private void CloseNode()
        {
            if (node == null)
                return;
            foreach (var flag in flags)
            {
                node.Statements.Add(new SetNode
                {
                    Line = node.Line,
                    Target = new VariableValue { Line = node.Line, Owner = "my", Name = flag },
                    Value = new BooleanValue { Line = node.Line, Value = true },
                });
            }
            node.Statements.AddRange(body);
            foreach (var choice in node.Choices)
            {
                if (choice.Statement != null)
                    node.Statements.Add(choice.Statement);
            }
            node.Jump = jump;
            node.JumpLine = jumpLine;
            if (node.EndsConversation)
            {
                node.CloseStatement = new ClearDialogueNode { Line = jumpLine > 0 ? jumpLine : node.Line };
                node.Statements.Add(node.CloseStatement);
            }
            node = null;
            body = new List<StatementNode>();
            flags = new List<string>();
        }

        private void ParseTag(string text, int line)
        {
            int space = text.IndexOf(' ');
            string word = space < 0 ? text.Substring(1) : text.Substring(1, space - 1);
            string argument = space < 0 ? "" : text.Substring(space + 1).Trim();

            if (!DialogueTags.TryParse(word, out DialogueTag tag))
                throw Error(line,
                    $"I don't know the tag `@{word}` — a dialogue file's tags are {DialogueTags.ListAll()}");
            if (node == null)
                throw Error(line,
                    $"`@{word}` belongs inside a node — start one with `== greet ==` (a tag applies to the lines below it)");

            switch (tag)
            {
                case DialogueTag.Label:
                    if (argument.Length == 0)
                        throw Error(line, "`@label` needs the label to type into — like `@label DialogLabel`");
                    if (argument.IndexOf(' ') >= 0)
                        throw Error(line,
                            $"`@label` takes one actor name, and \u201C{argument}\u201D has a space in it — like `@label DialogLabel`");
                    label = Unquote(argument);
                    break;

                case DialogueTag.Speed:
                    if (argument.Length == 0)
                        throw Error(line, "`@speed` needs characters per second — like `@speed 40` (0 shows the whole line at once)");
                    if (!double.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out double rate))
                        throw Error(line,
                            $"`@speed` takes a number of characters per second, and \u201C{argument}\u201D isn't one — like `@speed 40`");
                    if (rate < 0)
                        throw Error(line,
                            $"`@speed` can't be negative (\u201C{argument}\u201D) — 0 shows the whole line at once");
                    speed = rate;
                    break;

                case DialogueTag.Speaker:
                    // `@speaker` alone clears it, the same as `set speaker to ""`.
                    speaker = Unquote(argument);
                    break;

                case DialogueTag.Portrait:
                    if (argument.Length == 0)
                    {
                        // `@portrait` alone clears it: the sprite goes, the actor is left alone.
                        portraitSprite = "";
                        break;
                    }
                    var parts = SplitWords(argument);
                    if (parts.Count != 2)
                        throw Error(line,
                            $"`@portrait` takes the portrait actor and the sprite — like `@portrait PortraitBox innkeeper` (`@portrait` alone clears it)");
                    portraitThing = Unquote(parts[0]);
                    portraitSprite = Unquote(parts[1]);
                    break;

                case DialogueTag.Flag:
                    string flag = Unquote(argument);
                    if (flag.Length == 0)
                        throw Error(line, "`@flag` needs the story flag to set — like `@flag RentedRoom`");
                    flags.Add(flag);
                    node.Flags.Add(flag);
                    break;

                case DialogueTag.If:
                    if (argument.Length == 0)
                        throw Error(line, "`@if` needs a condition — like `@if my RentedRoom is true`");
                    gate = ParseCondition(argument, line);
                    gateText = argument;
                    break;

                default:
                    string clip = Unquote(argument);
                    if (clip.Length == 0)
                        throw Error(line, "`@voice` needs the clip to play — like `@voice innkeeper_greet`");
                    voice = clip;
                    break;
            }
        }

        private void ParseJump(string text, int line)
        {
            if (node == null)
                throw Error(line, "a jump belongs inside a node — start one with `== greet ==`");
            string target = Unquote(text.Substring(2).Trim());
            if (target.Length == 0)
                throw Error(line,
                    "a jump needs a target — `-> rent` moves to that node, `-> end` closes the conversation");
            if (node.Choices.Count > 0)
                throw Error(line,
                    $"node `{node.Name}` has choices and a jump — the jump could never run, so give each choice its own target instead");
            if (jump.Length > 0)
                throw Error(line, $"node `{node.Name}` already jumps to `{jump}` — a node jumps once");
            jump = target;
            jumpLine = line;
        }

        private void ParseChoice(string text, int line)
        {
            if (node == null)
                throw Error(line, "a choice belongs inside a node — start one with `== greet ==`");
            if (jump.Length > 0)
                throw Error(line,
                    $"node `{node.Name}` jumps to `{jump}` and has choices — the jump could never run, so pick one");
            string rest = text.Substring(1).Trim();
            int arrow = rest.LastIndexOf("->", StringComparison.Ordinal);
            if (arrow < 0)
                throw Error(line, "a choice ends with where it goes — like `> I'll take it. -> rent`");
            string words = rest.Substring(0, arrow).Trim();
            string target = Unquote(rest.Substring(arrow + 2).Trim());
            if (target.Length == 0)
                throw Error(line, "a choice needs a target after `->` — a node's name, or `end`");

            ConditionNode choiceGate = null;
            string choiceGateText = "";
            int ifIndex = words.IndexOf(" if ", StringComparison.Ordinal);
            if (ifIndex >= 0)
            {
                string condition = words.Substring(ifIndex + 4).Trim();
                words = words.Substring(0, ifIndex).Trim();
                if (condition.Length == 0)
                    throw Error(line,
                        "`if` needs a condition after it — like `> I'll take it. if my Gold is higher than 2 -> rent`");
                choiceGate = ParseCondition(condition, line);
                choiceGateText = condition;
            }
            if (words.Length == 0)
                throw Error(line, "a choice needs words to read — like `> I'll take it. -> rent`");

            var choice = new DialogueChoice
            {
                Line = line,
                Text = words,
                Target = target,
                // A choice's own `if` is more specific than the `@if` block above it, so it wins.
                Gate = choiceGate ?? gate,
                GateText = choiceGate != null ? choiceGateText : gateText,
            };
            choice.Statement = new ShowChoiceNode
            {
                Line = line,
                Value = new TextValue { Line = line, Text = words },
            };
            node.Choices.Add(choice);
        }

        private void AddSpokenLine(string text, int line)
        {
            if (node == null)
                throw Error(line, "this line comes before any node — start the conversation with `== greet ==`");

            var spoken = new DialogueLine
            {
                Line = line,
                Text = text,
                Speaker = speaker,
                Voice = voice,
                Label = label,
                Speed = speed,
                Gate = gate,
                GateText = gateText,
            };

            // Only a real change compiles: the tags carry across nodes, so a conversation with one
            // narrator writes `@speaker` once. The changes also go in `Presentation`, because a tag
            // names the lines below it: if this line is gated out, the runner still applies them to
            // the rest of the node instead of leaving it with no speaker.
            var changes = new List<StatementNode>();
            if (!string.Equals(speaker, emittedSpeaker, StringComparison.Ordinal))
            {
                changes.Add(new SetSpeakerNode
                {
                    Line = line,
                    Value = new TextValue { Line = line, Text = speaker },
                });
                emittedSpeaker = speaker;
            }
            if (!string.Equals(portraitThing, emittedPortraitThing, StringComparison.Ordinal) ||
                !string.Equals(portraitSprite, emittedPortraitSprite, StringComparison.Ordinal))
            {
                changes.Add(new SetPortraitNode
                {
                    Line = line,
                    Thing = portraitThing,
                    Sprite = portraitSprite,
                });
                emittedPortraitThing = portraitThing;
                emittedPortraitSprite = portraitSprite;
            }
            if (!string.Equals(voice, emittedVoice, StringComparison.Ordinal))
            {
                changes.Add(new PlayVoiceNode
                {
                    Line = line,
                    Value = new TextValue { Line = line, Text = voice },
                });
                emittedVoice = voice;
            }
            spoken.Presentation.AddRange(changes);
            spoken.Statements.AddRange(changes);

            spoken.Statements.Add(new AddBacklogNode
            {
                Line = line,
                Value = new TextValue { Line = line, Text = spoken.BacklogText },
            });
            spoken.Statements.Add(new TypeTextNode
            {
                Line = line,
                Target = label,
                Value = new TextValue { Line = line, Text = text },
                Speed = new NumberValue { Line = line, Value = speed },
            });

            node.Lines.Add(spoken);
            body.AddRange(spoken.Statements);
        }

        /// <summary>
        /// Reads an <c>@if</c> (or a choice's <c>if</c>) through the ordinary condition grammar, so
        /// <c>my RentedRoom is true</c>, <c>my LegsAug Level is higher than 0</c> and
        /// <c>my InnkeeperDisposition is higher than 2</c> all work with no new word.
        /// </summary>
        private ConditionNode ParseCondition(string text, int line)
        {
            List<Token> tokens;
            try
            {
                tokens = new EventLexer().Tokenize(text);
            }
            catch (LexException e)
            {
                throw Error(line, $"I can't read the condition \u201C{text}\u201D — {e.Message}");
            }
            var words = new List<Token>();
            foreach (var token in tokens)
            {
                if (token.Type == TokenType.Word || token.Type == TokenType.Number || token.Type == TokenType.Str)
                    words.Add(token);
            }
            if (words.Count == 0)
                throw Error(line, "`@if` needs a condition — like `@if my RentedRoom is true`");

            ConditionNode condition;
            try
            {
                condition = Conditions.Parse(words);
            }
            catch (Exception e)
            {
                throw Error(line, $"I can't read the condition \u201C{text}\u201D — {e.Message}");
            }
            if (condition.Kind == ConditionKind.Unknown)
                throw Error(line,
                    $"I don't know the condition \u201C{text}\u201D — a gate is any ordinary condition, like `@if my RentedRoom is true` or `@if my Gold is higher than 2`");
            return condition;
        }

        /// <summary>Every target must name a node or <c>end</c>; a typo is a load error, not a
        /// conversation that silently stops.</summary>
        private void ValidateTargets()
        {
            foreach (var each in program.Nodes)
            {
                foreach (var choice in each.Choices)
                    CheckTarget(each, choice.Target, choice.Line);
                if (each.Jump.Length > 0)
                    CheckTarget(each, each.Jump, each.JumpLine > 0 ? each.JumpLine : each.Line);
            }
        }

        private void CheckTarget(DialogueNodeDef from, string target, int line)
        {
            if (target.Length == 0)
                return;
            if (string.Equals(target, DialogueProgram.EndWord, StringComparison.OrdinalIgnoreCase))
                return;
            if (program.Find(target) != null)
                return;
            throw new DialogueParseException(file, line, from.Name,
                $"`{target}` isn't a node in this conversation and isn't `end` — this file has {program.DescribeNodes()}");
        }

        private DialogueParseException Error(int line, string message)
        {
            return new DialogueParseException(file, line, node != null ? node.Name : "", message);
        }

        private static string Unquote(string text)
        {
            string trimmed = (text ?? "").Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
                return trimmed.Substring(1, trimmed.Length - 2);
            return trimmed;
        }

        private static List<string> SplitWords(string text)
        {
            var parts = new List<string>();
            int index = 0;
            while (index < text.Length)
            {
                while (index < text.Length && (text[index] == ' ' || text[index] == '\t'))
                    index++;
                int start = index;
                while (index < text.Length && text[index] != ' ' && text[index] != '\t')
                    index++;
                if (index > start)
                    parts.Add(text.Substring(start, index - start));
            }
            return parts;
        }
    }
}
