using System;
using System.Collections.Generic;
using System.Text;

namespace Game
{
    /// <summary>
    /// The closed set of presentation tags a <c>.dialog</c> file may use (Task 50 Part A). Event
    /// words never appear in a dialogue file and these tags never appear in <c>.events</c>, so this
    /// enum is the file format's whole vocabulary: the documentation audit walks
    /// <see cref="DialogueTags.All"/> instead of a list written out a second time.
    /// </summary>
    public enum DialogueTag
    {
        /// <summary><c>@label &lt;thing&gt;</c> — the label this node types into.</summary>
        Label,
        /// <summary><c>@speed &lt;n&gt;</c> — characters per second for this node.</summary>
        Speed,
        /// <summary><c>@speaker &lt;name&gt;</c> — carried until changed or cleared.</summary>
        Speaker,
        /// <summary><c>@portrait &lt;thing&gt; &lt;sprite&gt;</c> — carried until changed or cleared.</summary>
        Portrait,
        /// <summary><c>@flag &lt;name&gt;</c> — sets the story flag when the node is entered.</summary>
        Flag,
        /// <summary><c>@if &lt;condition&gt;</c> — gates the lines and choices below it.</summary>
        If,
        /// <summary><c>@voice &lt;name&gt;</c> — one voice-over channel, carried like <c>@speaker</c>.</summary>
        Voice,
    }

    /// <summary>
    /// The tag names, their shapes and their defaults (Task 50 Part A). One place for the closed
    /// set, so the parser's "unknown tag" error, the docs audit and the reference page cannot drift
    /// apart.
    /// </summary>
    public static class DialogueTags
    {
        /// <summary>The label a line types into when the node never wrote <c>@label</c>.</summary>
        public const string DefaultLabel = "DialogLabel";

        /// <summary>Characters per second when the node never wrote <c>@speed</c>.</summary>
        public const double DefaultSpeed = 40;

        /// <summary>Every tag in the closed set, in the order the grammar lists them.</summary>
        public static readonly DialogueTag[] All =
        {
            DialogueTag.Label,
            DialogueTag.Speed,
            DialogueTag.Speaker,
            DialogueTag.Portrait,
            DialogueTag.Flag,
            DialogueTag.If,
            DialogueTag.Voice,
        };

        /// <summary>The word a tag is written with, without the <c>@</c>.</summary>
        public static string Name(DialogueTag tag)
        {
            switch (tag)
            {
                case DialogueTag.Label: return "label";
                case DialogueTag.Speed: return "speed";
                case DialogueTag.Speaker: return "speaker";
                case DialogueTag.Portrait: return "portrait";
                case DialogueTag.Flag: return "flag";
                case DialogueTag.If: return "if";
                default: return "voice";
            }
        }

        /// <summary>How the tag is written, for the parser's friendly errors and the docs.</summary>
        public static string Shape(DialogueTag tag)
        {
            switch (tag)
            {
                case DialogueTag.Label: return "@label <thing>";
                case DialogueTag.Speed: return "@speed <n>";
                case DialogueTag.Speaker: return "@speaker <name>";
                case DialogueTag.Portrait: return "@portrait <thing> <sprite>";
                case DialogueTag.Flag: return "@flag <name>";
                case DialogueTag.If: return "@if <condition>";
                default: return "@voice <name>";
            }
        }

        /// <summary>True for a tag word (written without the <c>@</c>), ignoring case.</summary>
        public static bool TryParse(string word, out DialogueTag tag)
        {
            foreach (var each in All)
            {
                if (string.Equals(Name(each), word, StringComparison.OrdinalIgnoreCase))
                {
                    tag = each;
                    return true;
                }
            }
            tag = DialogueTag.Label;
            return false;
        }

        /// <summary>Every tag, written out for an error: "@label, @speed, @speaker, …".</summary>
        public static string ListAll()
        {
            var text = new StringBuilder();
            foreach (var each in All)
            {
                if (text.Length > 0)
                    text.Append(", ");
                text.Append('@').Append(Name(each));
            }
            return text.ToString();
        }
    }

    /// <summary>
    /// One spoken line of a <c>.dialog</c> node (Task 50 Part A): its words, the label and speed it
    /// types at, the speaker and voice-over in force when it was written, and — behind
    /// <see cref="Statements"/> — the Task 35 nodes it compiles to. <see cref="Gate"/> is the
    /// <c>@if</c> in force, or null when the line always plays; a false gate skips the whole line,
    /// voice-over and backlog entry included.
    /// </summary>
    public class DialogueLine
    {
        public int Line;
        public string Text = "";
        /// <summary>The speaker in force (<c>@speaker</c>), or empty for a bare line.</summary>
        public string Speaker = "";
        /// <summary>The voice-over clip in force (<c>@voice</c>), or empty for none.</summary>
        public string Voice = "";
        public string Label = DialogueTags.DefaultLabel;
        public double Speed = DialogueTags.DefaultSpeed;
        public ConditionNode Gate;
        public string GateText = "";
        /// <summary>The compiled Task 35 nodes: any speaker/portrait/voice change, the backlog
        /// entry, then the typewriter line.</summary>
        public List<StatementNode> Statements = new List<StatementNode>();

        /// <summary>The speaker/portrait/voice changes written above this line. They are also in
        /// <see cref="Statements"/>; kept apart because a tag names the lines <em>below</em> it, so
        /// a gate that skips this line must still let the tags through — otherwise a tagged line
        /// behind an <c>@if</c> would leave the rest of the node without the speaker (Task 50
        /// Part E).</summary>
        public List<StatementNode> Presentation = new List<StatementNode>();

        public bool Gated => Gate != null;

        /// <summary>The history line this speaks adds: <c>"&lt;speaker&gt;: &lt;text&gt;"</c>, or
        /// the bare text when the node has no speaker.</summary>
        public string BacklogText => Speaker.Length == 0 ? Text : Speaker + ": " + Text;
    }

    /// <summary>
    /// One numbered choice of a <c>.dialog</c> node (Task 50 Part A): the words on the button and
    /// the node it jumps to (<c>end</c> closes the conversation). <see cref="Gate"/> is the
    /// condition it is drawn under, so a gated choice is absent — not greyed — until it holds.
    /// </summary>
    public class DialogueChoice
    {
        public int Line;
        public string Text = "";
        /// <summary>The node the pick jumps to, or <see cref="DialogueProgram.EndWord"/>.</summary>
        public string Target = "";
        public ConditionNode Gate;
        public string GateText = "";
        public ShowChoiceNode Statement;

        public bool Gated => Gate != null;

        public bool EndsConversation =>
            string.Equals(Target, DialogueProgram.EndWord, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// One <c>== node ==</c> of a conversation (Task 50 Part A). The spoken lines, the choices and
    /// the jump stay separate so the runner can gate and order them; <see cref="Statements"/> is
    /// the same content compiled flat into Task 35's nodes, in play order — flags, lines, choices,
    /// then <c>clear dialogue</c> for <c>-&gt; end</c> — which is what makes the file compile to
    /// exactly what a hand-written sheet runs.
    /// </summary>
    public class DialogueNodeDef
    {
        public string Name = "";
        public int Line;
        /// <summary>The story flags (<c>@flag</c>) this node sets on entry.</summary>
        public List<string> Flags = new List<string>();
        public List<DialogueLine> Lines = new List<DialogueLine>();
        /// <summary>The choices, in the order they were written. They are shown after the node's
        /// last line finishes, which is the only time a choice can be read.</summary>
        public List<DialogueChoice> Choices = new List<DialogueChoice>();
        /// <summary>Where the node goes once its last line has finished: empty when it simply runs
        /// out (which also closes the conversation), <c>end</c> to close, else a node's name.</summary>
        public string Jump = "";
        public int JumpLine;
        /// <summary>The Task 35 nodes this node compiles to, in play order.</summary>
        public List<StatementNode> Statements = new List<StatementNode>();
        /// <summary>The <c>clear dialogue</c> a <c>-&gt; end</c> compiles to, or null.</summary>
        public ClearDialogueNode CloseStatement;

        public bool Jumps => Jump.Length > 0;

        public bool EndsConversation =>
            string.Equals(Jump, DialogueProgram.EndWord, StringComparison.OrdinalIgnoreCase);

        /// <summary>True once the node has nowhere to go: no choices and no jump, so the runner
        /// closes the conversation when the last line finishes.</summary>
        public bool RunsOut => Choices.Count == 0 && Jump.Length == 0;
    }

    /// <summary>
    /// One parsed <c>.dialog</c> file (Task 50 Part A): the conversation's name (its file name
    /// without the extension, which is what <c>talk to</c> takes) and its nodes, the first of which
    /// is the entry node. Pure data — no Flax types, no file access — so the format is tested from
    /// strings and the loader reads the text.
    /// </summary>
    public class DialogueProgram
    {
        /// <summary>The jump and choice target that closes the conversation.</summary>
        public const string EndWord = "end";

        /// <summary>The conversation's name: the file's name without <c>.dialog</c>.</summary>
        public string Name = "";

        /// <summary>Every node, in file order; the first one is where the conversation starts.</summary>
        public List<DialogueNodeDef> Nodes = new List<DialogueNodeDef>();

        /// <summary>The node a conversation starts at, or null for an empty program.</summary>
        public DialogueNodeDef Entry => Nodes.Count > 0 ? Nodes[0] : null;

        /// <summary>The node with this name, ignoring case; null when there is none.</summary>
        public DialogueNodeDef Find(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            foreach (var node in Nodes)
            {
                if (string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase))
                    return node;
            }
            return null;
        }

        /// <summary>Every node name, for friendly "this file has …" messages.</summary>
        public string DescribeNodes()
        {
            var text = new StringBuilder();
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (i > 0)
                    text.Append(i == Nodes.Count - 1 ? " and " : ", ");
                text.Append('`').Append(Nodes[i].Name).Append('`');
            }
            return Nodes.Count == 0 ? "no nodes at all" : text.ToString();
        }
    }
}
