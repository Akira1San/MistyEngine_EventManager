using System;
using System.Collections.Generic;
using Game;

/// <summary>One bindable control: an action word pair and its gamepad button.</summary>
public class InputAction
{
    /// <summary>Compact id used in settings variables (<c>Player1 ShootKey</c>).</summary>
    public string Id;
    /// <summary>What an event writes: <c>when turn left is held</c>, <c>when shoot is pressed</c>.</summary>
    public string Name;
    /// <summary>The gamepad button name for this action (see <see cref="PlayerInput.DefaultButtonFor"/>).</summary>
    public string Button;
}

/// <summary>Which input source a player slot reads: both (the default), keyboard/mouse only, or gamepad only.</summary>
public enum PlayerDevice
{
    Both,
    Keyboard,
    Gamepad,
}

/// <summary>One gamepad reading: a button, or a direction of a stick read past half way.</summary>
public enum PadButton
{
    None,
    South,
    East,
    West,
    North,
    DpadUp,
    DpadDown,
    DpadLeft,
    DpadRight,
    LeftShoulder,
    RightShoulder,
    Start,
    Select,
    LeftStick,
    RightStick,
    LeftStickLeft,
    LeftStickRight,
    LeftStickUp,
    LeftStickDown,
    RightStickLeft,
    RightStickRight,
    RightStickUp,
    RightStickDown,
}

/// <summary>
/// A frame edge for a reading that has none of its own: a stick direction is only ever "past half
/// way" or not, and the engine gives a button's edge but no edge for a stick. The tracker
/// remembers the last tick's reading per id, so the first tick a direction goes past half way is
/// an edge and the rest are not. It takes the frame number as an argument, so a test can drive it.
/// </summary>
public sealed class PadEdgeTracker
{
    readonly Dictionary<string, bool> now = new Dictionary<string, bool>();
    readonly Dictionary<string, bool> before = new Dictionary<string, bool>();
    int frame = int.MinValue;

    /// <summary>True on the first tick <paramref name="down"/> is true for this id.</summary>
    public bool Update(string id, int frameNumber, bool down)
    {
        if (frameNumber != frame)
        {
            frame = frameNumber;
            before.Clear();
            foreach (KeyValuePair<string, bool> pair in now)
                before[pair.Key] = pair.Value;
            now.Clear();
        }
        bool was;
        before.TryGetValue(id, out was);
        now[id] = down;
        return down && !was;
    }
}

/// <summary>
/// Per-player input bindings (Flax <c>Runtime/PlayerInput.cs</c>, Task 16 input follow-ups). The map
/// is player + action → key, engine-free, so the routing rules are testable without a scene.
///
/// Actions also work by name (<c>when turn left is held</c>), which is what an options menu binds.
/// <c>save bindings</c> writes one global per action (<c>Player1 ShootKey</c>), and <c>load
/// bindings</c> reads them back — the same globals a UI label can bind to.
///
/// The keys themselves are data, not C#: a project's <c>Keyboard.events</c> writes the
/// <c>PlayerN &lt;Action&gt;Key</c> globals, and <see cref="LoadFrom"/> reads them into the map.
/// Gamepad buttons are data the same way: a <c>PlayerN &lt;Action&gt;Button</c> global
/// (<c>Player2 ForwardButton to "DPadUp"</c>) becomes that player's captured button, so a pad
/// layout is authored beside the keys instead of living only in the catalogue defaults.
/// </summary>
public class PlayerInput
{
    public const int MaxPlayers = 2;

    /// <summary>The catalogue of bindable actions. The keys they start on are data, not part of
    /// this table.</summary>
    public static readonly InputAction[] Actions =
    {
        new InputAction { Id = "TurnLeft", Name = "Turn Left", Button = "LeftStickLeft" },
        new InputAction { Id = "TurnRight", Name = "Turn Right", Button = "LeftStickRight" },
        new InputAction { Id = "Forward", Name = "Move Forward", Button = "LeftStickUp" },
        new InputAction { Id = "Back", Name = "Move Backward", Button = "LeftStickDown" },
        new InputAction { Id = "Shoot", Name = "Shoot", Button = "A" },
        new InputAction { Id = "Sprint", Name = "Sprint", Button = "B" },
        new InputAction { Id = "Reload", Name = "Reload", Button = "X" },
        new InputAction { Id = "Weapon1", Name = "Weapon 1", Button = "DPadLeft" },
        new InputAction { Id = "Weapon2", Name = "Weapon 2", Button = "DPadUp" },
        new InputAction { Id = "Weapon3", Name = "Weapon 3", Button = "DPadRight" },
    };

    /// <summary>Words that mean an action, including the short forms people write.</summary>
    private static readonly Dictionary<string, string> ActionAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "turn left", "Turn Left" },
        { "turn right", "Turn Right" },
        { "move forward", "Move Forward" },
        { "forward", "Move Forward" },
        { "move backward", "Move Backward" },
        { "move back", "Move Backward" },
        { "backward", "Move Backward" },
        { "shoot", "Shoot" },
        { "fire", "Shoot" },
        { "sprint", "Sprint" },
        { "run", "Sprint" },
        { "reload", "Reload" },
        { "weapon 1", "Weapon 1" },
        { "weapon 2", "Weapon 2" },
        { "weapon 3", "Weapon 3" },
    };

    /// <summary>player → action → the key it answers to. A player starts with no bindings; a
    /// project's keyboard data fills them.</summary>
    private readonly Dictionary<int, Dictionary<string, string>> keys = new Dictionary<int, Dictionary<string, string>>();
    /// <summary>player → action → gamepad button, when an options menu captured one.</summary>
    private readonly Dictionary<int, Dictionary<string, string>> buttons = new Dictionary<int, Dictionary<string, string>>();
    /// <summary>player → input device gate. A missing entry reads <see cref="PlayerDevice.Both"/>.</summary>
    private readonly Dictionary<int, PlayerDevice> devices = new Dictionary<int, PlayerDevice>();

    public PlayerInput()
    {
        for (int player = 1; player <= MaxPlayers; player++)
            keys[player] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Forgets every binding and every captured button — what a fresh load does before it
    /// reads the saved ones.</summary>
    public void Reset()
    {
        keys.Clear();
        for (int player = 1; player <= MaxPlayers; player++)
            keys[player] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        buttons.Clear();
    }

    public static InputAction Find(string action)
    {
        if (string.IsNullOrWhiteSpace(action))
            return null;
        string wanted = action.Trim();
        foreach (InputAction entry in Actions)
            if (string.Equals(entry.Name, wanted, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.Id, wanted, StringComparison.OrdinalIgnoreCase))
                return entry;
        // The shipped `Keyboard.events` spelling has no spaces in the action (`MoveForwardKey`),
        // so the name is matched with its spaces removed too (62f `KeyboardDefaults`).
        string compact = wanted.Replace(" ", "");
        foreach (InputAction entry in Actions)
            if (string.Equals(entry.Name.Replace(" ", ""), compact, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.Id.Replace(" ", ""), compact, StringComparison.OrdinalIgnoreCase))
                return entry;
        return null;
    }

    /// <summary>Reads an action from what an event wrote: a name ("turn left"), a short form
    /// ("forward"), or an id ("TurnLeft").</summary>
    public static bool TryReadAction(string written, out string action)
    {
        action = "";
        if (string.IsNullOrWhiteSpace(written))
            return false;
        InputAction found = Find(written);
        if (found != null)
        {
            action = found.Name;
            return true;
        }
        string squeezed = written.Trim().Replace("  ", " ");
        if (ActionAliases.TryGetValue(squeezed, out string alias))
        {
            action = alias;
            return true;
        }
        return false;
    }

    /// <summary>The global that stores a binding, e.g. "Player1 ShootKey".</summary>
    public static string SettingName(int player, string action)
    {
        InputAction entry = Find(action);
        return Players.ActorName(player) + " " + (entry == null ? action : entry.Id) + "Key";
    }

    /// <summary>True when a saved setting name is one this map writes (<c>Player2 ShootKey</c>,
    /// <c>Player2 ForwardButton</c>).</summary>
    public bool HasSetting(string name)
    {
        for (int player = 1; player <= MaxPlayers; player++)
            foreach (InputAction entry in Actions)
                if (string.Equals(SettingName(player, entry.Name), name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ButtonSettingName(player, entry.Name), name, StringComparison.OrdinalIgnoreCase))
                    return true;
        return false;
    }

    /// <summary>The global that stores a pad binding, e.g. "Player2 ForwardButton".</summary>
    public static string ButtonSettingName(int player, string action)
    {
        InputAction entry = Find(action);
        return Players.ActorName(player) + " " + (entry == null ? action : entry.Id) + "Button";
    }

    /// <summary>Reads "Player1" + "ShootKey" back into player and action.</summary>
    public static bool TryReadSettingName(string first, string second, out int player, out string action)
    {
        return TryReadSettingName(first, second, out player, out action, out _);
    }

    /// <summary>Reads "Player1" + "ShootKey" or "ShootButton" back into player, action and which
    /// kind of setting the pair names (a key row or a pad button row).</summary>
    public static bool TryReadSettingName(string first, string second, out int player, out string action, out bool isButton)
    {
        player = 0;
        action = "";
        isButton = false;
        if (!Players.TryReadNumber(first, out int number) || string.IsNullOrWhiteSpace(second))
            return false;
        string id = second.Trim();
        bool key = id.EndsWith("Key", StringComparison.OrdinalIgnoreCase) && id.Length > "Key".Length;
        bool button = id.EndsWith("Button", StringComparison.OrdinalIgnoreCase) && id.Length > "Button".Length;
        if (!key && !button)
            return false;
        // The shipped `Keyboard.events` spelling has no spaces in the action (`MoveForwardKey`,
        // `MoveForwardButton`), so the stem is matched with its spaces removed too (62f).
        string stem = id.Substring(0, id.Length - (button ? "Button".Length : "Key".Length));
        InputAction entry = Find(stem);
        if (entry == null)
            return false;
        player = number;
        action = entry.Name;
        isButton = button;
        return true;
    }

    /// <summary>The key this player answers to for an action, or "" while nothing is bound.</summary>
    public string KeyFor(int player, string action)
    {
        InputAction entry = Find(action);
        if (entry == null)
            return "";
        if (!keys.TryGetValue(player, out var map))
            return "";
        return map.TryGetValue(entry.Name, out string key) ? key : "";
    }

    /// <summary>Binds <paramref name="action"/> to <paramref name="key"/> for one player.</summary>
    public void SetBinding(int player, string action, string key)
    {
        InputAction entry = Find(action);
        if (entry == null || player < 1 || player > MaxPlayers || string.IsNullOrWhiteSpace(key))
            return;
        if (!keys.TryGetValue(player, out var map))
        {
            map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            keys[player] = map;
        }
        map[entry.Name] = key.Trim();
    }

    /// <summary>
    /// Turns what an event wrote into the physical key this player listens to. A written action
    /// (<c>when shoot is pressed</c>) reads that player's binding; a written key (<c>when Left Arrow
    /// is held</c>) reads the binding of the action player 1 has it on. Anything else (P, Escape, …)
    /// stays itself and behaves globally.
    /// </summary>
    public string Resolve(int player, string written)
    {
        if (player < 1 || player > MaxPlayers || string.IsNullOrWhiteSpace(written))
            return written;
        if (TryReadAction(written, out string action))
            return KeyFor(player, action);
        string physical = written.Trim();
        foreach (InputAction entry in Actions)
            if (string.Equals(KeyFor(1, entry.Name), physical, StringComparison.OrdinalIgnoreCase))
                return KeyFor(player, entry.Name);
        return written;
    }

    /// <summary>
    /// Reads the action a written key trigger stands for: the action's name / alias, or the key that
    /// is its binding for player 1 (<c>when Left Arrow is held</c> → Turn Left).
    /// </summary>
    public bool TryActionFor(string written, out string action)
    {
        if (TryReadAction(written, out action))
            return true;
        if (!string.IsNullOrWhiteSpace(written))
        {
            string physical = written.Trim();
            foreach (InputAction entry in Actions)
            {
                if (!string.Equals(KeyFor(1, entry.Name), physical, StringComparison.OrdinalIgnoreCase))
                    continue;
                action = entry.Name;
                return true;
            }
        }
        action = "";
        return false;
    }

    /// <summary>True when <paramref name="written"/> is an action or a key one of them uses.</summary>
    public bool NamesAction(string written)
    {
        return TryActionFor(written, out _);
    }

    /// <summary>
    /// Which player owns a physical key, or 0 when nobody does (global keys such as P or Escape). The
    /// lowest player wins when both bind the same key.
    /// </summary>
    public int OwnerOf(string physicalKey)
    {
        if (string.IsNullOrWhiteSpace(physicalKey))
            return 0;
        // The engine scans `D4` for the 4 key; bindings are written `4`.
        string wanted = NormalizeKeyName(physicalKey);
        for (int player = 1; player <= MaxPlayers; player++)
            foreach (InputAction entry in Actions)
                if (string.Equals(NormalizeKeyName(KeyFor(player, entry.Name)), wanted, StringComparison.OrdinalIgnoreCase))
                    return player;
        return 0;
    }

    /// <summary>
    /// The gamepad reading a button name stands for. Catalogue defaults name the left stick's four
    /// directions (<c>LeftStickLeft</c>), a captured button names itself (<c>A</c>, <c>DPadUp</c>),
    /// and the platform spellings (<c>South</c>, <c>Cross</c>) mean the same as the letter.
    /// Engine-free, so the table can be checked without a pad.
    /// </summary>
    public static PadButton ButtonOf(string buttonName)
    {
        if (string.IsNullOrWhiteSpace(buttonName))
            return PadButton.None;
        switch (buttonName.Trim().ToLowerInvariant())
        {
            case "a":
            case "south":
            case "cross":
                return PadButton.South;
            case "b":
            case "east":
            case "circle":
                return PadButton.East;
            case "x":
            case "west":
            case "square":
                return PadButton.West;
            case "y":
            case "north":
            case "triangle":
                return PadButton.North;
            case "dpadup":
            case "dpad up":
                return PadButton.DpadUp;
            case "dpaddown":
            case "dpad down":
                return PadButton.DpadDown;
            case "dpadleft":
            case "dpad left":
                return PadButton.DpadLeft;
            case "dpadright":
            case "dpad right":
                return PadButton.DpadRight;
            case "leftshoulder":
                return PadButton.LeftShoulder;
            case "rightshoulder":
                return PadButton.RightShoulder;
            case "start":
                return PadButton.Start;
            case "select":
                return PadButton.Select;
            case "leftstick":
                return PadButton.LeftStick;
            case "rightstick":
                return PadButton.RightStick;
            case "leftstickleft":
                return PadButton.LeftStickLeft;
            case "leftstickright":
                return PadButton.LeftStickRight;
            case "leftstickup":
                return PadButton.LeftStickUp;
            case "leftstickdown":
                return PadButton.LeftStickDown;
            case "rightstickleft":
                return PadButton.RightStickLeft;
            case "rightstickright":
                return PadButton.RightStickRight;
            case "rightstickup":
                return PadButton.RightStickUp;
            case "rightstickdown":
                return PadButton.RightStickDown;
            default:
                return PadButton.None;
        }
    }

    /// <summary>
    /// Both spellings of a number-row key are the same key: <c>D4</c> and <c>4</c>. Port-added
    /// (Flax kept this in <c>ActionWords</c>), so an owner check is not fooled by the two spellings.
    /// </summary>
    private static string NormalizeKeyName(string key)
    {
        string trimmed = (key ?? "").Trim().ToLowerInvariant();
        if (trimmed.Length == 1 && char.IsDigit(trimmed[0]))
            return "d" + trimmed;
        return trimmed;
    }

    /// <summary>The gamepad index a player reads (player 1 → pad 0, player 2 → pad 1).</summary>
    public static int GamepadFor(int player)
    {
        return Math.Max(0, player - 1);
    }

    /// <summary>The device gate a player reads; unset means both keyboard and gamepad.</summary>
    public PlayerDevice DeviceFor(int player)
    {
        PlayerDevice device;
        return devices.TryGetValue(player, out device) ? device : PlayerDevice.Both;
    }

    /// <summary>Gates one player slot to one input source (or both). Ignored outside player 1-2.</summary>
    public void SetDevice(int player, PlayerDevice device)
    {
        if (player < 1 || player > MaxPlayers)
            return;
        devices[player] = device;
    }

    /// <summary>True while the player's action may read its bound keyboard/mouse key.</summary>
    public bool AllowsKeyboard(int player)
    {
        return DeviceFor(player) != PlayerDevice.Gamepad;
    }

    /// <summary>True while the player's action may read its gamepad button or stick.</summary>
    public bool AllowsGamepad(int player)
    {
        return DeviceFor(player) != PlayerDevice.Keyboard;
    }

    /// <summary>Reads the device word a sheet writes: keyboard, gamepad or both.</summary>
    public static bool TryReadDevice(string written, out PlayerDevice device)
    {
        device = PlayerDevice.Both;
        if (string.IsNullOrWhiteSpace(written))
            return false;
        switch (written.Trim().ToLowerInvariant())
        {
            case "keyboard":
                device = PlayerDevice.Keyboard;
                return true;
            case "gamepad":
                device = PlayerDevice.Gamepad;
                return true;
            case "both":
                device = PlayerDevice.Both;
                return true;
            default:
                return false;
        }
    }

    /// <summary>The gamepad button for an action, or "" when the action has none.</summary>
    public static string DefaultButtonFor(string action)
    {
        InputAction entry = Find(action);
        return entry == null ? "" : entry.Button;
    }

    /// <summary>The button this player actually uses: a captured one, else the action's default.</summary>
    public string ButtonFor(int player, string action)
    {
        InputAction entry = Find(action);
        if (entry == null)
            return "";
        if (buttons.TryGetValue(player, out var map) && map.TryGetValue(entry.Name, out string button))
            return button;
        return entry.Button;
    }

    /// <summary>Binds an action to a gamepad button (captured from an options menu).</summary>
    public void SetButton(int player, string action, string button)
    {
        InputAction entry = Find(action);
        if (entry == null || player < 1 || player > MaxPlayers || string.IsNullOrWhiteSpace(button))
            return;
        if (!buttons.TryGetValue(player, out var map))
        {
            map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            buttons[player] = map;
        }
        map[entry.Name] = button.Trim();
    }

    /// <summary>The action names, for a warning that lists what can be bound.</summary>
    public static string ActionNames()
    {
        var parts = new List<string>();
        foreach (InputAction entry in Actions)
            parts.Add(entry.Name);
        return string.Join(", ", parts);
    }

    /// <summary>Writes every binding as a global (<c>Player1 ShootKey</c>), so UI labels can bind to
    /// it. Pad buttons go out the same way (<c>Player2 ForwardButton</c>): a captured one when
    /// there is one, else the catalogue default, so a label always shows the button in use.</summary>
    public void SaveTo(EventVariables variables)
    {
        if (variables == null)
            return;
        for (int player = 1; player <= MaxPlayers; player++)
            foreach (InputAction entry in Actions)
            {
                variables.SetGlobal(SettingName(player, entry.Name), ValueBox.OfText(KeyFor(player, entry.Name)));
                variables.SetGlobal(ButtonSettingName(player, entry.Name), ValueBox.OfText(ButtonFor(player, entry.Name)));
            }
    }

    /// <summary>Reads bindings back from the globals a previous save (or a project's keyboard data)
    /// wrote. Missing ones stay unbound. A <c>PlayerN &lt;Action&gt;Button</c> global becomes that
    /// player's captured button, and a spelling <see cref="ButtonOf"/> does not know is skipped,
    /// so a typo cannot shadow the catalogue default with a button that never fires.</summary>
    public void LoadFrom(EventVariables variables)
    {
        if (variables == null)
            return;
        for (int player = 1; player <= MaxPlayers; player++)
            foreach (InputAction entry in Actions)
            {
                string name = SettingName(player, entry.Name);
                if (variables.HasGlobal(name))
                    SetBinding(player, entry.Name, variables.GetGlobal(name).AsText());
                string buttonName = ButtonSettingName(player, entry.Name);
                if (variables.HasGlobal(buttonName))
                {
                    string button = variables.GetGlobal(buttonName).AsText().Trim();
                    if (ButtonOf(button) != PadButton.None)
                        SetButton(player, entry.Name, button);
                }
            }
    }
}
