using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The dialogue-file half of the runtime (Task 48c-v2): the conversation index, the two entry
/// points <see cref="TalkTo"/> and <see cref="EnsureDialogue"/>, the one voice-over channel, and
/// the helpers the runner needs. Everything a conversation says stays in <c>.dialog</c>; the sheet
/// only decides when it is said.
/// </summary>
public partial class EventRuntime
{
    public DialogueLibrary Dialogues = new DialogueLibrary();
    public DialogueRunner Runner = new DialogueRunner();
    public VoiceChannel Voice = new VoiceChannel();

    public Action<EventContext, string> OnPlayVoice = delegate(EventContext context, string clip) { };
    public Action OnStopVoice = delegate { };

    private readonly HashSet<string> warnedConversations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Runs a compiled statement list on a sheet. A dialogue line is already the ordinary
    /// nodes a hand-written sheet would write, so this hands them to the ordinary statement path.</summary>
    public void RunStatements(EventContext context, IReadOnlyList<StatementNode> statements)
    {
        if (context == null || statements == null || statements.Count == 0)
            return;
        SheetInstance sheet = context.Sheet;
        if (sheet == null)
            return;
        var body = new List<BodyLineNode>();
        for (int i = 0; i < statements.Count; i++)
            body.Add(new BodyLineNode { Line = statements[i].Line, Statement = statements[i] });
        for (int i = 0; i < body.Count; i++)
        {
            if (RunStatement(sheet, 0, body, body[i], i, true, true, context))
                break;
        }
    }

    /// <summary><c>talk to "&lt;name&gt;"</c>: finds the conversation by name and runs it on this
    /// sheet. A missing file warns once and does nothing else.</summary>
    public DialogueConversation TalkTo(EventContext context, string name)
    {
        if (context == null)
            return null;
        string wanted = (name ?? "").Trim();
        DialogueProgram program = Dialogues.Find(wanted);
        if (program == null)
        {
            if (warnedConversations.Add(wanted))
                OnRuntimeWarning(Dialogues.MissingMessage(wanted));
            return null;
        }
        warnedConversations.Remove(wanted);
        return EnsureDialogue(context, program);
    }

    /// <summary>Starts the given tree on this sheet, replacing whatever conversation it was already
    /// running (the old one is dropped without `when dialogue ends`).</summary>
    public DialogueConversation EnsureDialogue(EventContext context, DialogueProgram program)
    {
        if (context == null || program == null)
            return null;
        Runner.Stop(context.Me);
        HideChoicesFor(context.Me);
        return Runner.Start(this, context, program);
    }

    /// <summary>Starts a dialogue line's voice-over, or cuts the channel for an empty name.</summary>
    public void PlayVoice(EventContext context, string clip)
    {
        if (context == null)
            return;
        string name = (clip ?? "").Trim();
        if (name.Length == 0)
        {
            CutVoice(context.Me);
            return;
        }
        Voice.Start(context.Me, name);
        OnPlayVoice(context, name);
    }

    /// <summary>Cuts the voice channel: a skip, a clear, the close or a removed actor. A clip
    /// another sheet is still speaking is left alone.</summary>
    public bool CutVoice(object owner = null)
    {
        if (!Voice.Cut(owner))
            return false;
        OnStopVoice();
        return true;
    }

    private void HideChoicesFor(object owner)
    {
        ChoiceSet set = choices.Take(owner as GameObject);
        if (set == null)
            return;
        for (int i = 0; i < set.Options.Count; i++)
        {
            GameObject go = World.FindActor(set.Options[i].Button) as GameObject;
            if (go != null)
                go.SetActive(false);
        }
    }

    /// <summary>True while the owner's sheet is still revealing the given label.</summary>
    public bool IsTypingFor(GameObject owner, string label)
    {
        SheetInstance sheet = SheetFor(owner);
        if (sheet == null)
            return false;
        for (int i = 0; i < sheet.Typing.Count; i++)
            if (string.Equals(sheet.Typing[i].TargetName, label, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>Enqueues a push signal on the owner's sheet queue.</summary>
    public void RaisePush(GameObject owner, PushSignal signal)
    {
        SheetInstance sheet = SheetFor(owner);
        if (sheet != null)
            sheet.PushQueue.Enqueue(signal);
    }

    /// <summary>Shows one runtime warning (once per unique message is the caller's job).</summary>
    public void OnRuntimeWarning(string message)
    {
        Debug.Log("EventManager: " + message);
    }

    private SheetInstance SheetFor(GameObject actor)
    {
        for (int i = 0; i < Sheets.Count; i++)
            if (Sheets[i] != null && Sheets[i].Actor == actor)
                return Sheets[i];
        return null;
    }

    /// <summary>Loads every <c>.dialog</c> file under the project's GameFiles folder.</summary>
    public void LoadDialogues(string folder)
    {
        List<string> warnings = Dialogues.Load(folder);
        for (int i = 0; i < warnings.Count; i++)
            Debug.Log("EventManager: " + warnings[i]);
    }
}