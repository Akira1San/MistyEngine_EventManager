using System;
using Misty;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// One conversation playing on one sheet (Task 50 Part B): the tree, where the cursor is, and
    /// whether the node's choices are on screen. The cursor is over the node's spoken lines — each
    /// line is already compiled into the Task 35 nodes, so the runner only decides <em>which</em>
    /// line plays, never how it looks.
    /// </summary>
    public class DialogueConversation
    {
        /// <summary>The actor whose sheet ran <c>talk to</c>; `when dialogue ends` answers it.</summary>
        public GameObject Owner;
        /// <summary>The sheet context the lines run on, so `my` still means that actor.</summary>
        public EventContext Context;
        /// <summary>The conversation's name (its file's name without `.dialog`).</summary>
        public string Name = "";
        public DialogueProgram Program;
        public DialogueNodeDef Node;
        /// <summary>The next spoken line to play; equal to the node's line count when the node's
        /// lines are done.</summary>
        public int LineIndex;
        /// <summary>True once the node's choices are on screen and the runner is waiting for a
        /// pick (<see cref="DialogueRunner.Picked"/>).</summary>
        public bool ShowingChoices;
        /// <summary>The label of the line that is still revealing, or empty. The cursor waits for
        /// exactly that line's finish, so a `type text` the sheet wrote itself never stalls a
        /// conversation and a skip always moves it on.</summary>
        public string TypingLabel = "";
        /// <summary>How many jumps have happened in a row with no line in between; the guard that
        /// stops a data loop from hanging a frame.</summary>
        public int Jumps;

        /// <summary>The node's last line has played and nothing new has started.</summary>
        public bool LinesDone => Node == null || LineIndex >= Node.Lines.Count;
    }

    /// <summary>
    /// Runs a compiled conversation (Task 50 Part B). It is a cursor pushed forward by Task 35's
    /// own finish path — never by `wait`: a line starts typing, and the conversation moves on when
    /// the typewriter finishes it (or a click skips it). A jump moves the cursor to another node,
    /// `-> end` closes the conversation, and a node that runs out of lines, choices and jumps
    /// closes it too. Both endings raise `when dialogue ends` once, on the sheet that talked.
    ///
    /// Engine-free apart from the statements it hands to <see cref="EventRuntime.RunStatements"/>,
    /// so a test can play a conversation tick by tick against the fake world.
    /// </summary>
    public class DialogueRunner
    {
        /// <summary>How many jumps may follow one another with no line in between. A jump-only
        /// cycle is a writer's data bug, and 16 is far more hops than a real conversation makes
        /// before someone speaks.</summary>
        public const int MaxJumps = 16;

        private readonly List<DialogueConversation> conversations = new List<DialogueConversation>();

        /// <summary>Every conversation playing right now.</summary>
        public IReadOnlyList<DialogueConversation> Conversations => conversations;

        /// <summary>The conversation this sheet is running, or null.</summary>
        public DialogueConversation For(GameObject owner)
        {
            foreach (var conversation in conversations)
            {
                if (ReferenceEquals(conversation.Owner, owner))
                    return conversation;
            }
            return null;
        }

        /// <summary>How many conversations are playing.</summary>
        public int Count => conversations.Count;

        /// <summary>
        /// Starts a conversation on this sheet, playing its entry node at once. A second
        /// <c>talk to</c> from the same sheet replaces the running one — the same way a second
        /// <c>type text</c> replaces a line — and the replaced one does not raise
        /// `when dialogue ends`: nothing closed, it was cut off.
        /// </summary>
        public DialogueConversation Start(global::EventRuntime runtime, EventContext context, DialogueProgram program)
        {
            if (runtime == null || context == null || program == null)
                return null;
            Stop(context.Me);
            var conversation = new DialogueConversation
            {
                Owner = context.Me,
                Context = context,
                Name = program.Name,
                Program = program,
            };
            conversations.Add(conversation);
            Enter(runtime, conversation, program.Entry);
            Pump(runtime, conversation);
            return conversation;
        }

        /// <summary>Drops this sheet's conversation without an ending (a replacement, a removed
        /// actor, a new scene).</summary>
        public void Stop(GameObject owner)
        {
            for (int i = conversations.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(conversations[i].Owner, owner))
                    conversations.RemoveAt(i);
            }
        }

        /// <summary>Drops the conversation an actor's sheet was running (the actor went away).</summary>
        public void ClearActor(GameObject actor)
        {
            Stop(actor);
        }

        /// <summary>Drops every conversation (a new scene, a hot reload).</summary>
        public void Clear()
        {
            conversations.Clear();
        }

        /// <summary>
        /// A numbered choice was picked from this sheet's conversation: the pick jumps the tree to
        /// that choice's target. The choice's own number is what `my picked choice` already holds,
        /// so a hand-written `when choice picked` block keeps working beside the file. Gated-out
        /// choices are not on screen, so the number counts only the ones that were drawn.
        /// </summary>
        public bool Picked(global::EventRuntime runtime, GameObject owner, int index)
        {
            var conversation = For(owner);
            if (conversation == null || !conversation.ShowingChoices || conversation.Node == null)
                return false;
            DialogueChoice picked = null;
            int drawn = 0;
            foreach (var choice in conversation.Node.Choices)
            {
                if (!GateOpen(conversation.Context, choice.Gate))
                    continue;
                drawn++;
                if (drawn == index)
                {
                    picked = choice;
                    break;
                }
            }
            if (picked == null)
                return false;
            conversation.ShowingChoices = false;
            conversation.Jumps = 0;
            if (picked.EndsConversation)
            {
                Close(runtime, conversation);
                return true;
            }
            var node = conversation.Program.Find(picked.Target);
            if (node == null)
            {
                Close(runtime, conversation);
                return true;
            }
            Enter(runtime, conversation, node);
            Pump(runtime, conversation);
            return true;
        }

        /// <summary>
        /// Pumps every conversation once: a line that finished typing moves the cursor on, a jump
        /// happens in the same tick, and a conversation whose file changed mid-play swaps to the
        /// tree that is valid now (the loader keeps the last good one on a broken save).
        /// </summary>
        public void Tick(global::EventRuntime runtime)
        {
            if (runtime == null)
                return;
            for (int i = conversations.Count - 1; i >= 0; i--)
            {
                var conversation = conversations[i];
                var fresh = runtime.Dialogues.Find(conversation.Name);
                if (fresh != null && !ReferenceEquals(fresh, conversation.Program))
                    SwapProgram(conversation, fresh);
                Pump(runtime, conversation);
            }
        }

        /// <summary>
        /// Takes the library's newer tree for a conversation that is already playing, keeping the
        /// writer's place: the node is found again by name and the line index is clamped to what
        /// the new file has. A node the edit deleted restarts the conversation at the new entry,
        /// which is the friendliest reading of "this conversation changed shape".
        /// </summary>
        private static void SwapProgram(DialogueConversation conversation, DialogueProgram fresh)
        {
            conversation.Program = fresh;
            var node = fresh.Find(conversation.Node != null ? conversation.Node.Name : "");
            if (node == null)
            {
                conversation.Node = fresh.Entry;
                conversation.LineIndex = 0;
                conversation.ShowingChoices = false;
                return;
            }
            conversation.Node = node;
            if (conversation.LineIndex > node.Lines.Count)
                conversation.LineIndex = node.Lines.Count;
        }

        /// <summary>The cursor: play lines until one starts typing, then wait for its finish; at
        /// the end of the lines show the choices, jump, or close.</summary>
        private void Pump(global::EventRuntime runtime, DialogueConversation conversation)
        {
            while (conversation.Node != null)
            {
                if (conversation.ShowingChoices)
                    return;

                // The line that is playing has not finished: Task 35's typewriter owns the clock,
                // so the cursor waits for it to reach its last character (or a click to skip it).
                if (conversation.TypingLabel.Length > 0)
                {
                    if (runtime.IsTypingFor(conversation.Owner, conversation.TypingLabel))
                        return;
                    conversation.TypingLabel = "";
                }

                if (conversation.LineIndex < conversation.Node.Lines.Count)
                {
                    var line = conversation.Node.Lines[conversation.LineIndex];
                    conversation.LineIndex++;
                    if (!GateOpen(conversation.Context, line.Gate))
                    {
                        // A skipped line still applies the presentation tags written above it:
                        // those tag the lines below, not the line whose gate closed, so a
                        // returning guest's greeting must not leave the node without a speaker.
                        if (line.Presentation.Count > 0)
                            runtime.RunStatements(conversation.Context, line.Presentation);
                        continue;
                    }
                    conversation.Jumps = 0;
                    runtime.RunStatements(conversation.Context, line.Statements);
                    // A line that is still revealing holds the cursor; the next tick after it
                    // finishes (or a click skips it) moves on. A speed-0 line is already done.
                    if (runtime.IsTypingFor(conversation.Owner, line.Label))
                    {
                        conversation.TypingLabel = line.Label;
                        return;
                    }
                    continue;
                }

                // The node's lines are done: choices come next, and they are drawn only now —
                // a choice cannot be read while the line above it is still typing.
                if (conversation.Node.Choices.Count > 0)
                {
                    int drawn = 0;
                    foreach (var choice in conversation.Node.Choices)
                    {
                        if (!GateOpen(conversation.Context, choice.Gate))
                            continue;
                        drawn++;
                        runtime.RunStatements(conversation.Context, new[] { choice.Statement });
                    }
                    if (drawn == 0)
                    {
                        // Every choice is gated out, so the node has nowhere to go.
                        Close(runtime, conversation);
                        return;
                    }
                    conversation.ShowingChoices = true;
                    return;
                }

                if (conversation.Node.EndsConversation)
                {
                    Close(runtime, conversation);
                    return;
                }

                if (conversation.Node.Jump.Length > 0)
                {
                    if (!Jump(runtime, conversation, conversation.Node.Jump))
                        return;
                    continue;
                }

                // No lines left, no choices, no jump: the conversation runs out, which closes it.
                Close(runtime, conversation);
                return;
            }
        }

        /// <summary>Moves the cursor to a node, running the flags it sets on entry. False when the
        /// conversation closed instead (a hop guard, a missing node).</summary>
        private bool Jump(global::EventRuntime runtime, DialogueConversation conversation, string target)
        {
            if (string.Equals(target, DialogueProgram.EndWord, StringComparison.OrdinalIgnoreCase))
            {
                Close(runtime, conversation);
                return false;
            }
            conversation.Jumps++;
            if (conversation.Jumps > MaxJumps)
            {
                runtime.OnRuntimeWarning(
                    $"The conversation \u201C{conversation.Name}\u201D jumped {MaxJumps} times without saying a line \u2014 that is a loop in the file (a `->` chain that comes back on itself), so it stops here instead of hanging the frame.");
                Close(runtime, conversation);
                return false;
            }
            var node = conversation.Program.Find(target);
            if (node == null)
            {
                // The loader refuses a bad target, so this is a hot reload that renamed a node.
                runtime.OnRuntimeWarning(
                    $"The conversation \u201C{conversation.Name}\u201D jumps to \u201C{target}\u201D, but this file has no such node, so it stops here. The file's nodes are {conversation.Program.DescribeNodes()}.");
                Close(runtime, conversation);
                return false;
            }
            Enter(runtime, conversation, node);
            return true;
        }

        /// <summary>Positions the cursor at the start of a node and sets the flags it carries
        /// (`@flag`), which is what entering the node means.</summary>
        private static void Enter(global::EventRuntime runtime, DialogueConversation conversation, DialogueNodeDef node)
        {
            conversation.Node = node;
            conversation.LineIndex = 0;
            conversation.ShowingChoices = false;
            conversation.TypingLabel = "";
            if (node == null || node.Flags.Count == 0)
                return;
            // The compiled list opens with one `set my <flag> to true` per flag (Part A), so the
            // entry flags are exactly its first statements.
            var entry = new List<StatementNode>(node.Flags.Count);
            for (int i = 0; i < node.Flags.Count && i < node.Statements.Count; i++)
                entry.Add(node.Statements[i]);
            runtime.RunStatements(conversation.Context, entry);
        }

        /// <summary>Ends a conversation: its `-> end` cleanup runs (if it had one), the sheet hears
        /// `when dialogue ends` exactly once, and the runner forgets it.</summary>
        private void Close(global::EventRuntime runtime, DialogueConversation conversation)
        {
            if (conversation == null)
                return;
            conversations.Remove(conversation);
            // The close cuts the voice channel: one clip does not outlive the conversation that
            // started it (Task 50 Part C).
            runtime.CutVoice(conversation.Owner);
            var node = conversation.Node;
            if (node != null && node.CloseStatement != null)
                runtime.RunStatements(conversation.Context, new[] { (StatementNode)node.CloseStatement });
            runtime.RaisePush(conversation.Owner, new PushSignal
            {
                Kind = TriggerKind.DialogueEnds,
                Other = conversation.Owner,
            });
        }

        /// <summary>A gate that is absent always passes; a present one is the ordinary condition
        /// grammar, evaluated against the sheet's own values.</summary>
        private static bool GateOpen(EventContext context, ConditionNode gate)
        {
            return gate == null || Conditions.Evaluate(gate, context);
        }
    }
}
