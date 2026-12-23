using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Player slots, damage attribution and the player bindings (section 63 step 1): `PlayerState`, the
/// per-slot score and kill versions, who hit what (38a), and the `player <n> <action>` key
/// bindings. Moved unchanged from EventRuntime.cs, so the runtime core is shorter.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The player bindings: player + action → key, with the action catalogue, aliases and
    /// gamepad buttons (62f port of Flax <c>PlayerInput</c>).</summary>
    private static readonly PlayerInput playerInput = new PlayerInput();
    /// <summary>A binding whose target is not a player action (an arbitrary named key), kept beside
    /// the per-player map so an existing sheet's `bind <thing> to <key>` still works.</summary>
    private static readonly Dictionary<string, string> looseBindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static bool capturing;
    private static string captureTarget = "";
    private static int bindingsVersion;

    private sealed class PlayerState
    {
        public int Id;
        public bool Joined;
        public bool Dead;
        public int Score;
        public bool Left;
        public int LeaveVersion;
        public int JoinVersion;
        public int DeathVersion;
        public int KillVersion;
        public GameObject Actor;
    }

    private static readonly Dictionary<int, PlayerState> players = new Dictionary<int, PlayerState>();
    /// <summary>Flax's per-player poll state, so a score change is an edge (13.7g).</summary>
    private static readonly Dictionary<int, PlayerWatch> playerWatches = new Dictionary<int, PlayerWatch>();
    private static int allPlayersDeadVersion;

    /// <summary>
    /// Who last hit each actor (38a): a `"damage"` (or `"hurt"`) message records its sender, so a
    /// player death can be credited to the other player. A projectile carries `my shooter`, which
    /// names the real attacker instead of the bullet clone.
    /// </summary>
    private static readonly Dictionary<object, object> lastAttacker = new Dictionary<object, object>();

    private static PlayerState Player(int id)
    {
        PlayerState ps;
        if (!players.TryGetValue(id, out ps))
        {
            ps = new PlayerState { Id = id };
            players[id] = ps;
        }
        return ps;
    }

    /// <summary>Read by `all players dead` (62c) as well as by the two places that raise the edge,
    /// so the condition and the trigger answer from one rule: a slot counts only after it joined,
    /// and no slot joined is not "all dead".</summary>
    internal static bool AllJoinedPlayersDead()
    {
        bool any = false;
        foreach (var ps in players.Values)
        {
            if (!ps.Joined)
                continue;
            any = true;
            if (!ps.Dead)
                return false;
        }
        return any;
    }

    /// <summary>
    /// True when a `set`/`add` names the acting unit's own health-family stat, which has to go
    /// through <see cref="HealthManager"/> instead of a plain write (Task 18 Part G). `my Health`
    /// and the bare `Health` both mean the unit's own, as the registry documents; `other's Health`
    /// stays a plain write on the other actor.
    /// </summary>
    private static bool IsOwnHealthWrite(VariableValue variable)
    {
        variable = EventContext.Normalize(variable);
        if (variable == null || string.IsNullOrEmpty(variable.Name))
            return false;
        if (!string.IsNullOrEmpty(variable.Owner) && variable.Owner != "my" && variable.Owner != "me")
            return false;
        return HealthManager.IsStat(variable.Name);
    }

    public static GameObject PlayerActor(int id)
    {
        PlayerState ps;
        return players.TryGetValue(id, out ps) ? ps.Actor : null;
    }

    /// <summary>
    /// Gives each player slot its body (13.7g): the live sheet whose actor is named
    /// <c>Player&lt;n&gt;</c> is that player, which is Flax's <c>FindPlayer</c> rule. Without this
    /// `player 2 is near me`, `send message … to player 2` and `spawn Gib at player 2` had no actor
    /// to resolve and quietly fell back to a broadcast. A slot whose actor left the scene is
    /// cleared, so a dead player stops answering.
    /// </summary>
    private void BindPlayerActors()
    {
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet))
                continue;
            string name = World.NameOf(sheet.Actor);
            for (int number = 1; number <= Players.MaxPlayers; number++)
            {
                // A slot that left stays unbound until it joins again (`player <n> joins`),
                // so its scene actor is not silently taken back on the next tick.
                if (Player(number).Left)
                    continue;
                if (string.Equals(name, Players.ActorName(number), StringComparison.OrdinalIgnoreCase))
                    Player(number).Actor = sheet.Actor;
            }
        }
        for (int number = 1; number <= Players.MaxPlayers; number++)
        {
            PlayerState ps = Player(number);
            if (ps.Actor != null && !Alive(SheetForActor(ps.Actor)))
                ps.Actor = null;
        }
    }

    /// <summary>
    /// One tick of the player slots (Flax's <c>TickPlayers</c>): bind the bodies, then read
    /// <c>Player&lt;n&gt; Score</c> and hand a moved counter to the runtime's own score, which is
    /// what the polled <c>when player &lt;n&gt; score changes</c> compares against. A sheet that
    /// writes the global directly therefore raises the edge, not only the kills action.
    /// </summary>
    private void TickPlayers()
    {
        // A player who died since the last tick is credited to the last actor that hit them
        // (38a), before BindPlayerActors clears the slot's body.
        for (int number = 1; number <= Players.MaxPlayers; number++)
        {
            PlayerState ps = Player(number);
            if (ps.Actor == null || ps.Dead)
                continue;
            PlayerWatch watch;
            if (!playerWatches.TryGetValue(number, out watch) || !watch.Initialized || !watch.Alive)
                continue;
            if (Alive(SheetForActor(ps.Actor)))
                continue;
            ps.Dead = true;
            ps.DeathVersion++;
            CreditKillFor(number);
            if (AllJoinedPlayersDead())
                allPlayersDeadVersion++;
        }

        BindPlayerActors();
        EventVariables controller = sheetsControllerVariables;
        for (int number = 1; number <= Players.MaxPlayers; number++)
        {
            PlayerState ps = Player(number);
            if (!playerWatches.TryGetValue(number, out PlayerWatch watch))
            {
                watch = new PlayerWatch();
                playerWatches[number] = watch;
            }
            double score = Players.Read(controller, number, "Score");
            bool first = !watch.ScoreKnown;
            bool changed = Players.ScoreChanged(watch, score);
            if (first || changed)
                ps.Score = (int)score;
            watch.Alive = ps.Actor != null && !ps.Dead;
            watch.Initialized = true;
        }
    }

    /// <summary>The player slot an actor stands for (`Player1` / `player 1`), or 0.</summary>
    internal int PlayerNumberOf(object actor)
    {
        GameObject go = actor as GameObject;
        if (go == null)
            return 0;
        return Players.TryReadNumber(go.name, out int number) ? number : 0;
    }

    /// <summary>How many kills a player slot has been credited — the version
    /// `when player &lt;n&gt; kills player &lt;m&gt;` polls.</summary>
    public int PlayerKillVersion(int id)
    {
        return Player(id).KillVersion;
    }

    /// <summary>Who last hit this actor, or null. Read-only, for tests.</summary>
    public object AttackerOf(object victim)
    {
        if (victim == null)
            return null;
        object attacker;
        return lastAttacker.TryGetValue(victim, out attacker) ? attacker : null;
    }

    /// <summary>
    /// Turns the sender of a damage message into the actor to credit: a projectile carries
    /// `my shooter` (stamped by `spawn`), so a bullet from Player1 credits Player1 instead of the
    /// bullet clone. Anything else is its own attacker.
    /// </summary>
    internal object ResolveAttacker(object sender)
    {
        if (sender == null)
            return null;
        if (Variables.HasLocal(sender, "shooter"))
        {
            string name = Variables.GetLocal(sender, "shooter").AsText();
            if (name.Length > 0)
            {
                GameObject shooter = World.FindActor(name) as GameObject;
                if (shooter != null)
                    return shooter;
            }
        }
        return sender;
    }

    /// <summary>Remembers who hit what, so a player death can be credited to the other player.</summary>
    internal void NoteDamage(object target, object sender)
    {
        if (target == null || sender == null)
            return;
        lastAttacker[target] = ResolveAttacker(sender);
    }

    internal static bool IsDamageMessage(string message)
    {
        return string.Equals(message, "damage", System.StringComparison.OrdinalIgnoreCase) ||
               string.Equals(message, "hurt", System.StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Credits one kill to a player slot: one to `Player&lt;n&gt; Kills`, one to its score and one
    /// to the version `when player &lt;n&gt; kills player &lt;m&gt;` polls. Returns the new kill count.
    /// </summary>
    internal int CreditKill(int killerId)
    {
        PlayerState killer = Player(killerId);
        killer.KillVersion++;
        killer.Score++;
        Players.Write(Variables, killerId, "Score", killer.Score);
        int kills = (int)Players.Read(Variables, killerId, "Kills") + 1;
        Players.Write(Variables, killerId, "Kills", kills);
        return kills;
    }

    /// <summary>Credits the slot's death to whoever hit it last, unless it hit itself or nothing
    /// was recorded.</summary>
    private void CreditKillFor(int victimId)
    {
        object victim = Player(victimId).Actor;
        if (victim == null)
            return;
        object attacker;
        if (!lastAttacker.TryGetValue(victim, out attacker))
            return;
        lastAttacker.Remove(victim);
        int killer = PlayerNumberOf(attacker);
        if (killer == 0 || killer == victimId)
            return;
        CreditKill(killer);
    }

    public static bool PlayerNear(int id, Vector3 listener, float dist)
    {
        GameObject actor = PlayerActor(id);
        return actor != null && (actor.transform.position - listener).magnitude <= dist;
    }

    public static bool Capturing { get { return capturing; } }
    public static int BindingsVersion { get { return bindingsVersion; } }
    /// <summary>The per-player binding table, for a HUD, an options menu or a test.</summary>
    public static PlayerInput PlayerBindings { get { return playerInput; } }

    public static string BindingFor(string target)
    {
        if (string.IsNullOrEmpty(target))
            return "";
        if (TryParseBindingTarget(target, out int player, out string action))
            return playerInput.KeyFor(player, action);
        return looseBindings.TryGetValue(target.Trim(), out string key) ? key : "";
    }

    /// <summary>
    /// Reads a binding target of the form <c>player &lt;n&gt; &lt;action&gt;</c> into a player and a
    /// catalogue action. Any other target (a scene's own named key) is not a player binding.
    /// </summary>
    internal static bool TryParseBindingTarget(string target, out int player, out string action)
    {
        player = 0;
        action = "";
        if (string.IsNullOrWhiteSpace(target))
            return false;
        string[] words = target.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 3 || !string.Equals(words[0], "player", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!int.TryParse(words[1], out player) || !Players.IsValidNumber(player))
            return false;
        string written = string.Join(" ", words, 2, words.Length - 2);
        return PlayerInput.TryReadAction(written, out action);
    }

    /// <summary>
    /// The gamepad read: player, button name and whether the edge or the held state is wanted.
    /// Replaceable, so a test can drive the pad path without hardware; the shipped read asks the
    /// engine's <c>Gamepad</c>.
    /// </summary>
    public static Func<int, string, bool, bool> GamepadRead = DefaultGamepadButton;

    /// <summary>True on the frame the player's action was pressed: its key, or its gamepad button,
    /// gated by the player's selected input device.</summary>
    public static bool PlayerActionDown(int player, string action)
    {
        if (playerInput.AllowsKeyboard(player))
        {
            KeyCode code;
            if (KeyNames.TryNormalize(BindingFor("player " + player + " " + action), out code) &&
                Input.GetKeyDown(code))
                return true;
        }
        return playerInput.AllowsGamepad(player) && GamepadRead != null &&
               GamepadRead(player, playerInput.ButtonFor(player, action), true);
    }

    /// <summary>True while the player's action is held: its key, or its gamepad button,
    /// gated by the player's selected input device.</summary>
    public static bool PlayerActionHeld(int player, string action)
    {
        if (playerInput.AllowsKeyboard(player))
        {
            KeyCode code;
            if (KeyNames.TryNormalize(BindingFor("player " + player + " " + action), out code) &&
                Input.GetKey(code))
                return true;
        }
        return playerInput.AllowsGamepad(player) && GamepadRead != null &&
               GamepadRead(player, playerInput.ButtonFor(player, action), false);
    }

    /// <summary>
    /// The shipped pad read: player 1 takes the first connected pad, player 2 the second (falling
    /// back to the most recently used one), and a direction of a stick counts past half way. An
    /// unmapped name or a missing pad answers false, so a keyboard-only game is unaffected.
    /// </summary>
    private static bool DefaultGamepadButton(int player, string button, bool edge)
    {
        PadButton wanted = PlayerInput.ButtonOf(button);
        if (wanted == PadButton.None)
            return false;
        Gamepad pad = null;
        Gamepad[] pads = Gamepad.all;
        int index = PlayerInput.GamepadFor(player);
        if (index >= 0 && index < pads.Length)
            pad = pads[index];
        if (pad == null)
            pad = Gamepad.current;
        if (pad == null)
            return false;

        switch (wanted)
        {
            case PadButton.South: return Read(pad[GamepadButton.South], edge);
            case PadButton.East: return Read(pad[GamepadButton.East], edge);
            case PadButton.West: return Read(pad[GamepadButton.West], edge);
            case PadButton.North: return Read(pad[GamepadButton.North], edge);
            case PadButton.DpadUp: return Read(pad[GamepadButton.DpadUp], edge);
            case PadButton.DpadDown: return Read(pad[GamepadButton.DpadDown], edge);
            case PadButton.DpadLeft: return Read(pad[GamepadButton.DpadLeft], edge);
            case PadButton.DpadRight: return Read(pad[GamepadButton.DpadRight], edge);
            case PadButton.LeftShoulder: return Read(pad[GamepadButton.LeftShoulder], edge);
            case PadButton.RightShoulder: return Read(pad[GamepadButton.RightShoulder], edge);
            case PadButton.Start: return Read(pad[GamepadButton.Start], edge);
            case PadButton.Select: return Read(pad[GamepadButton.Select], edge);
            case PadButton.LeftStick: return Read(pad[GamepadButton.LeftStick], edge);
            case PadButton.RightStick: return Read(pad[GamepadButton.RightStick], edge);
            // A stick direction has no edge of its own, so the tracker makes the first tick it
            // goes past half way the edge; `is held` still reads the raw state.
            case PadButton.LeftStickLeft: return Stick(wanted, pad, pad.leftStick.ReadValue().x <= -0.5f, edge);
            case PadButton.LeftStickRight: return Stick(wanted, pad, pad.leftStick.ReadValue().x >= 0.5f, edge);
            case PadButton.LeftStickUp: return Stick(wanted, pad, pad.leftStick.ReadValue().y >= 0.5f, edge);
            case PadButton.LeftStickDown: return Stick(wanted, pad, pad.leftStick.ReadValue().y <= -0.5f, edge);
            case PadButton.RightStickLeft: return Stick(wanted, pad, pad.rightStick.ReadValue().x <= -0.5f, edge);
            case PadButton.RightStickRight: return Stick(wanted, pad, pad.rightStick.ReadValue().x >= 0.5f, edge);
            case PadButton.RightStickUp: return Stick(wanted, pad, pad.rightStick.ReadValue().y >= 0.5f, edge);
            case PadButton.RightStickDown: return Stick(wanted, pad, pad.rightStick.ReadValue().y <= -0.5f, edge);
            default: return false;
        }
    }

    /// <summary>The last tick's stick readings, per pad and direction.</summary>
    private static readonly PadEdgeTracker StickEdges = new PadEdgeTracker();

    /// <summary>One stick direction: its edge (the first tick past half way) or its raw state.</summary>
    private static bool Stick(PadButton wanted, Gamepad pad, bool down, bool edge)
    {
        if (!edge)
            return down;
        return StickEdges.Update(pad.index + ":" + (int)wanted, Misty.Time.frameCount, down);
    }

    /// <summary>The edge or the held state of one button control.</summary>
    private static bool Read(ButtonControl control, bool edge)
    {
        return edge ? control.wasPressedThisFrame : control.isPressed;
    }

    private static string NormalizeBinding(string s)
    {
        return (s ?? "").Trim().ToLowerInvariant();
    }

}
