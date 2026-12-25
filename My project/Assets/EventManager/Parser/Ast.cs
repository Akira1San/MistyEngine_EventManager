using System.Collections.Generic;

namespace Game
{
    public class ProgramFile
    {
        public List<EventNode> Events = new List<EventNode>();
        /// <summary>Top-of-file `var`/`const` declarations (round 2 §12.1), in file order.</summary>
        public List<Declaration> Declarations = new List<Declaration>();
        /// <summary>Named blocks (round 2 §9.4; parameters GTA2 language upgrade 5): `== name ==`
        /// or `== name with p1 and p2 ==` labels to their indented bodies, jumped to by
        /// `run "name"` or `run "name" with v1 and v2`. Names match case-insensitively,
        /// dialogue-label style.</summary>
        public Dictionary<string, NamedBlock> NamedBlocks =
            new Dictionary<string, NamedBlock>(System.StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>One top-level named block: its name, its parameter names (in header order,
    /// empty when it takes none) and its indented body.</summary>
    public class NamedBlock
    {
        public string Name = "";
        public List<string> Parameters = new List<string>();
        public List<BodyLineNode> Body = new List<BodyLineNode>();
    }

    /// <summary><c>run "&lt;name&gt;" [with &lt;v1&gt; and &lt;v2&gt;]</c> (round 2 §9.4; arguments GTA2
    /// language upgrade 5) — execute a named block inline, then continue where the `run` left off.</summary>
    public class RunBlockNode : StatementNode
    {
        public string Name = "";
        public List<ValueNode> Args = new List<ValueNode>();
    }

    /// <summary><c>return &lt;value&gt;</c> (GTA2 language upgrade 5): ends a named block and gives
    /// the value back to a value-form <c>run</c>; a statement <c>run</c> discards it. Only valid
    /// inside a named block (a load error in an event body).</summary>
    public class ReturnNode : StatementNode
    {
        public ValueNode Value;
    }

    /// <summary>One `var &lt;name&gt; = &lt;value&gt;` / `const &lt;name&gt; = &lt;value&gt;` line (round 2
    /// §12.1): `var` initialises this sheet actor's local at registration; `const` writes the
    /// global (re-applied on hot reload). The value is read once, when applied.</summary>
    public class Declaration
    {
        public int Line;
        public bool IsConst;
        public string Name = "";
        public ValueNode Value;
    }

    public class EventNode
    {
        public int Line;
        /// <summary>Set by an <c>include "&lt;file&gt;"</c> line: the event is a placeholder, and
        /// <see cref="ProgramIncludes.Expand"/> replaces it with the included file's events in place,
        /// so the order the author wrote survives (a controller library included at the top runs its
        /// blocks first). Empty on a real event.</summary>
        public string IncludeName = "";
        public List<Token> Trigger = new List<Token>();
        public List<BodyLineNode> Body = new List<BodyLineNode>();
        /// <summary>When set, this event only fires while the sheet's CurrentState matches.</summary>
        public string RequiredState = "";
    }

    public class BodyLineNode
    {
        public int Line;
        public List<Token> Words = new List<Token>();
        public bool IsCondition;
        /// <summary><c>otherwise</c>/<c>else</c>: runs when the condition line above it was false.</summary>
        public bool IsOtherwise;
        /// <summary><c>repeat …</c> (Task 65.2): runs its indented block repeatedly — the third
        /// kind of block-owning line beside condition and otherwise.</summary>
        public bool IsRepeat;
        /// <summary><c>elif &lt;condition&gt;</c> (GTA2 language upgrade 3): continues the
        /// <c>if</c>/<c>elif</c> chain above it and is tested only while no branch of that chain
        /// has run. It is also a condition line (<see cref="IsCondition"/>), so it owns an
        /// indented block exactly like <c>if</c>.</summary>
        public bool IsElif;
        /// <summary><c>switch &lt;value&gt;</c> — parser-only marker. The parser lowers a switch to
        /// an <c>if</c>/<c>elif</c>/<c>otherwise</c> chain (<see cref="IsElif"/>), so the runtime
        /// never sees this flag.</summary>
        public bool IsSwitch;
        /// <summary><c>case &lt;label&gt;</c> inside a <c>switch</c> — parser-only, lowered like
        /// <see cref="IsSwitch"/>.</summary>
        public bool IsCase;
        public StatementNode Statement;
        /// <summary>Nested block indented under an <c>if</c>/<c>unless</c>/<c>otherwise</c> line (null when the line has no block).</summary>
        public List<BodyLineNode> Body;
    }

    public abstract class StatementNode
    {
        public int Line;
    }

    public class SetNode : StatementNode
    {
        public VariableValue Target = new VariableValue();
        public ValueNode Value = new NumberValue();
        public char Op = '\0';
        public ValueNode Right;
    }

    /// <summary>
    /// <c>set game file to "&lt;name&gt;"</c> — names the scene-wide global sheet (Task 23). The
    /// value is stored in the <c>GameFile</c> global with its optional <c>.events</c> suffix
    /// stripped, so <c>rpg_game</c> and <c>rpg_game.events</c> are the same sheet.
    /// </summary>
    public class SetGameFileNode : StatementNode
    {
        public ValueNode Value = new TextValue();
    }

    public class AddNode : StatementNode
    {
        public ValueNode Amount = new NumberValue();
        public VariableValue Target = new VariableValue();
        /// <summary>`add random icon item to my bag`: the runtime picks the item name from
        /// the bases that have an `Icon<base>` template in the scene; Amount is unused.</summary>
        public bool RandomIconItem;
    }

    /// <summary><c>set [my] &lt;table&gt; key &lt;key&gt; to &lt;value&gt;</c> — one keyed table write
    /// (GTA2 language upgrade 1).</summary>
    public class SetTableKeyNode : StatementNode
    {
        public VariableValue Target = new VariableValue();
        public ValueNode Key = new TextValue();
        public ValueNode Value = new NumberValue();
    }

    /// <summary><c>add &lt;amount&gt; to [my] &lt;table&gt; key &lt;key&gt;</c> — adds to a numeric key
    /// of a keyed table (GTA2 language upgrade 1). A missing key counts as 0 first. Also used for
    /// <c>increase [my] &lt;table&gt;[&lt;key&gt;] by &lt;amount&gt;</c> (bracket target follow-up).</summary>
    public class AddTableKeyNode : StatementNode
    {
        public VariableValue Target = new VariableValue();
        public ValueNode Key = new TextValue();
        public ValueNode Amount = new NumberValue();
    }

    /// <summary><c>deduct &lt;amount&gt; from [my] &lt;table&gt;[&lt;key&gt;]</c> — subtracts from a
    /// numeric key, clamped at 0 (bracket target follow-up). A missing key counts as 0.</summary>
    public class DeductTableKeyNode : StatementNode
    {
        public VariableValue Target = new VariableValue();
        public ValueNode Key = new TextValue();
        public ValueNode Amount = new NumberValue();
    }

    /// <summary><c>set [my] variable named &lt;name&gt; to &lt;value&gt;</c> — writes a variable
    /// whose name comes from text (GTA2 language upgrade 8).</summary>
    public class SetVariableNamedNode : StatementNode
    {
        public string Owner = "";
        public ValueNode Name = new TextValue();
        public ValueNode Value = new NumberValue();
    }

    /// <summary><c>add &lt;amount&gt; to [my] variable named &lt;name&gt;</c> — adds to a variable
    /// whose name comes from text (GTA2 language upgrade 8). A missing variable starts at 0.</summary>
    public class AddVariableNamedNode : StatementNode
    {
        public string Owner = "";
        public ValueNode Name = new TextValue();
        public ValueNode Amount = new NumberValue();
    }

    /// <summary><c>remove key &lt;key&gt; from [my] &lt;table&gt;</c> — drops one keyed table key
    /// (GTA2 language upgrade 1). Missing key is a silent no-op.</summary>
    public class RemoveTableKeyNode : StatementNode
    {
        public VariableValue Target = new VariableValue();
        public ValueNode Key = new TextValue();
    }

    /// <summary><c>clear [my] &lt;table&gt;</c> — drops every key of a keyed table
    /// (GTA2 language upgrade 1).</summary>
    public class ClearTableNode : StatementNode
    {
        public VariableValue Target = new VariableValue();
    }

    /// <summary><c>deduct &lt;n&gt; from &lt;resource&gt;</c>: subtracts, clamping at 0.</summary>
    public class DeductNode : StatementNode
    {
        public ValueNode Amount = new NumberValue();
        public VariableValue Target = new VariableValue();
    }

    /// <summary>What a cursor word does (Task 48 Part E).</summary>
    public enum CursorOp
    {
        /// <summary><c>set cursor "Attack"</c> / <c>set cursor to default</c>.</summary>
        Set,
        /// <summary><c>push cursor "Attack"</c>.</summary>
        Push,
        /// <summary><c>pop cursor</c>.</summary>
        Pop,
        /// <summary><c>hide cursor</c>.</summary>
        Hide,
        /// <summary><c>show cursor</c>.</summary>
        Show,
        /// <summary><c>lock cursor</c> — capture the pointer for first-person look.</summary>
        Lock,
        /// <summary><c>unlock cursor</c>.</summary>
        Unlock,
        /// <summary><c>toggle cursor lock</c> — flip capture, so one key hands the pointer back
        /// and the next press takes it again.</summary>
        Toggle,
    }

    /// <summary>One cursor word: set, push, pop, hide or show (Task 48 Part E), lock, unlock or
    /// toggle the capture (Task_FPS Phase 1).</summary>
    public class CursorNode : StatementNode
    {
        public CursorOp Op;
        public string Name = "";
    }

    public class BagRemoveNode : StatementNode
    {
        public string Thing = "";
    }

    /// <summary><c>add &lt;thing&gt; to my inventory [at &lt;x&gt;,&lt;y&gt;]</c> — one item into
    /// the 2-D grid (Task_FPS Phase 6 Part B). No point means the first free cells.</summary>
    public class AddInventoryNode : StatementNode
    {
        public string Thing = "";
        public bool HasPoint;
        /// <summary>The column the sheet wrote, 1-based (`at 2,3` is column 2). The runtime
        /// subtracts one before it reaches the grid.</summary>
        public int PointX = 1;
        public int PointY = 1;
    }

    /// <summary><c>remove &lt;thing&gt; from my inventory slot &lt;n&gt;</c> — one item out of the
    /// 2-D grid (Task_FPS Phase 6 Part B). The slot is 1-based and row-major, the cell a click on
    /// the grid names.</summary>
    public class RemoveInventoryNode : StatementNode
    {
        public string Thing = "";
        public int Slot = 1;
    }

    /// <summary><c>buy Sword</c> / <c>buy Sword for 120 credits</c> (Task_FPS Phase 6 Part D).</summary>
    public class BuyNode : StatementNode
    {
        public string Thing = "";
        /// <summary>True when the line names its own price, so the data price is not used.</summary>
        public bool HasPrice;
        public double Price;
    }

    /// <summary><c>sell Sword</c> / <c>sell Sword for 55 credits</c>.</summary>
    public class SellNode : StatementNode
    {
        public string Thing = "";
        public bool HasPrice;
        public double Price;
    }

    /// <summary><c>combine Ring with Amulet</c> / <c>combine Ring with Amulet into Crate</c> — one
    /// recipe from `RecipeData.events` (Task_FPS Phase 6 Part E).</summary>
    public class CombineNode : StatementNode
    {
        public string First = "";
        public string Second = "";
        /// <summary>Ingredient as a value (`combine my First with …`); null for a literal name.</summary>
        public ValueNode FirstValue;
        public ValueNode SecondValue;
        /// <summary>True when the line names the result it expects (`into Crate`). The recipe's
        /// `Output` still decides what is made; a mismatch refuses rather than redefining it.</summary>
        public bool HasTarget;
        public string Target = "";
    }

    /// <summary><c>hold inventory slot 3</c>: the cell a click-then-click move starts from
    /// (Task_FPS Phase 6 Part C). Read back as <c>my HeldCell</c>.</summary>
    public class HoldInventoryNode : StatementNode
    {
        public int Slot = 1;
        /// <summary>The slot as a value (`hold inventory slot my ClickedSlotIndex`); null for a literal.</summary>
        public ValueNode SlotValue;
    }

    /// <summary><c>move held item to slot 9</c>: puts the held item's top-left on that cell and
    /// clears the hold.</summary>
    public class MoveHeldItemNode : StatementNode
    {
        public int Slot = 1;
        /// <summary>The slot as a value (`move held item to slot my ClickedSlotIndex`); null for a literal.</summary>
        public ValueNode SlotValue;
    }

    public class EquipNode : StatementNode
    {
        public string Thing = "";
        /// <summary>Which carried instance to wear, 0-based (`equip Ring 2` is index 1). Task 37
        /// F11: two rings are both named `Ring`, so the number is how a player picks one.</summary>
        public int Index;
    }

    public class DropNode : StatementNode
    {
        public string Thing = "";
    }

    public class SetTextNode : StatementNode
    {
        public string Target = "";
        public ValueNode Value = new NumberValue();
        /// <summary>Whether writing the text also un-hides its control. A bind sets this false: it
        /// writes a value, so a sheet that <c>hide</c>s a label keeps it hidden while the value
        /// behind it keeps changing. An explicit <c>set text of</c> keeps the reveal, so `hide
        /// GameText` cannot brick `show text`.</summary>
        public bool Reveal = true;
        /// <summary>True for the statement a <c>bind</c> expands to (Task 37 F7): a bound value is
        /// written only when its text really changed, so a watch on a per-tick value cannot repaint
        /// the label every frame.</summary>
        public bool Bound;
        /// <summary>Round a number up to whole seconds before writing (a cooldown label). The
        /// readout keeps its exact value for gates and progress bars; only this label text is
        /// quantized.</summary>
        public bool WholeSeconds;
    }

    /// <summary><c>set tooltip of &lt;thing&gt; to &lt;value&gt;</c> — the hover text a UI control
    /// shows (Task 34 Part D). A blank value clears the tooltip.</summary>
    public class SetTooltipNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>type text "&lt;text&gt;" into &lt;thing&gt; speed &lt;n&gt;</c> — reveals the
    /// words a character at a time (Task 35 Part A). The timing lives in the runtime's
    /// <see cref="Typewriter"/>; only the finished reveal raises `when text finishes`.</summary>
    public class TypeTextNode : StatementNode
    {
        public string Target = "";
        public ValueNode Value = new TextValue();
        /// <summary>Characters per second; 0 or less shows the whole line at once.</summary>
        public ValueNode Speed = new NumberValue();
    }

    /// <summary><c>set button &lt;thing&gt; enabled/disabled</c>.</summary>
    public class SetButtonEnabledNode : StatementNode
    {
        public string Thing = "";
        public bool Enabled = true;
    }

    /// <summary><c>set image of &lt;thing&gt; to &lt;sprite&gt;</c> — swaps the Image control's brush.</summary>
    public class SetImageBrushNode : StatementNode
    {
        public string Thing = "";
        public string Sprite = "";
    }

    /// <summary><c>set portrait of &lt;thing&gt; to &lt;sprite&gt;</c> — swaps the portrait Image's
    /// brush through the same sprite resolver as <c>set image</c> / <c>play sound</c>
    /// (Task 35 Part B). The speaker is its own word, so a name never lands in the art.</summary>
    public class SetPortraitNode : StatementNode
    {
        public string Thing = "";
        public string Sprite = "";
    }

    /// <summary><c>set speaker to &lt;name&gt;</c> — records the speaker in the <c>Speaker</c>
    /// global and writes the scene's own <c>SpeakerLabel</c> (Task 35 Part B).</summary>
    public class SetSpeakerNode : StatementNode
    {
        public ValueNode Value = new TextValue();
    }

    /// <summary>
    /// <c>talk to "&lt;name&gt;"</c> — runs that conversation (a <c>.dialog</c> file, Task 50) on
    /// this sheet. The dialogue file holds the words; the sheet keeps the words that decide
    /// <em>when</em> someone talks, and `when dialogue ends` answers it when the tree closes.
    /// </summary>
    public class TalkNode : StatementNode
    {
        public ValueNode Value = new TextValue();
    }

    /// <summary>
    /// The compiled form of a dialogue file's <c>@voice &lt;name&gt;</c> (Task 50 Part A): the clip
    /// for the lines below it, resolved by the same name lookup as <c>play sound</c>. One voice
    /// channel — a new line, a skip or the close cuts whatever is playing — which the runner owns
    /// (Task 50 Part C); the compile table emits this node immediately before the line it voices.
    /// </summary>
    public class PlayVoiceNode : StatementNode
    {
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>show choice "&lt;text&gt;"</c> — numbers the next authored choice button and
    /// shows it (Task 35 Part C). The buttons themselves are scene actors.</summary>
    public class ShowChoiceNode : StatementNode
    {
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>add to backlog "&lt;text&gt;"</c> — appends one line to the game's dialogue
    /// history (Task 35 Part D). The runtime keeps the history; the scene's row labels show it.</summary>
    public class AddBacklogNode : StatementNode
    {
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>clear list &lt;thing&gt;</c> — empties a runtime list, hiding its authored rows
    /// (Task 34 Part A).</summary>
    public class ClearListNode : StatementNode
    {
        public string Thing = "";
    }

    /// <summary><c>add row to list &lt;thing&gt; with &lt;value&gt;</c> — appends one row (Task 34
    /// Part A).</summary>
    public class AddListRowNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>set row &lt;n&gt; of list &lt;thing&gt; to &lt;value&gt;</c> — writes one row
    /// without disturbing the others (Task 34 Part A).</summary>
    public class SetListRowNode : StatementNode
    {
        public string Thing = "";
        public int Index;
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>remove &lt;value&gt; from list &lt;thing&gt;</c> (round 2 §9.5) — takes the
    /// first row holding that value out of the list; absent is a silent no-op.</summary>
    public class RemoveListRowNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>fill list &lt;thing&gt; from my bag</c> — replaces the list with one row per
    /// carried item, a count when there is more than one (Task 34 Part A).</summary>
    public class FillListNode : StatementNode
    {
        public string Thing = "";
    }

    /// <summary><c>clear grid &lt;thing&gt;</c> — empties a runtime grid, leaving its authored
    /// slots on screen but empty (Task 34 Part B).</summary>
    public class ClearGridNode : StatementNode
    {
        public string Thing = "";
    }

    /// <summary><c>set slot &lt;n&gt; of grid &lt;thing&gt; to &lt;value&gt;</c> or <c>… empty</c> —
    /// writes one slot (Task 34 Part B).</summary>
    public class SetGridSlotNode : StatementNode
    {
        public string Thing = "";
        public int Index;
        public ValueNode Value = new TextValue();
        /// <summary><c>set slot 3 of grid BagGrid empty</c>: clear the text and the icon.</summary>
        public bool IsEmpty;
    }

    /// <summary><c>fill grid &lt;thing&gt; from my bag</c> — replaces the grid with one slot per
    /// carried item, a count when there is more than one (Task 34 Part B).</summary>
    public class FillGridNode : StatementNode
    {
        public string Thing = "";
    }

    /// <summary><c>clear dialogue</c> — dismisses what this sheet's dialogue is showing: the line
    /// being typed (without answering `when text finishes`), its choices and its speaker
    /// (Task 35 Part D). The backlog is history, so it is left alone.</summary>
    public class ClearDialogueNode : StatementNode
    {
    }

    /// <summary><c>set color of &lt;thing&gt; to &lt;color&gt;</c> — tints a control (e.g. an Image).</summary>
    public class SetControlColorNode : StatementNode
    {
        public string Thing = "";
        public string Color = "";
    }

    /// <summary><c>set progress of &lt;thing&gt; to &lt;value&gt;</c> — fills a ProgressBar (0-1 or 0-100).</summary>
    public class SetProgressNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Value = new NumberValue();
        /// <summary>See <see cref="SetTextNode.Reveal"/>: a bound bar fills but stays hidden.</summary>
        public bool Reveal = true;
    }

    /// <summary><c>set slider &lt;thing&gt; to &lt;value&gt;</c> — moves a Slider (0-1 or 0-100).</summary>
    public class SetSliderNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Value = new NumberValue();
    }

    public class RawActionNode : StatementNode
    {
        public List<Token> Words = new List<Token>();
    }

    /// <summary>
    /// <c>add buff "&lt;name&gt;" [to &lt;target&gt;] for &lt;n&gt; seconds [refresh|stack|ignore]
    /// [adding &lt;n&gt; to my &lt;stat&gt;] [and multiplying my &lt;stat&gt; by &lt;n&gt;]</c> or
    /// <c>remove buff "&lt;name&gt;" [from &lt;target&gt;]</c> — the buff word (Task 38c). The
    /// duration is required for `add`, so a line without `for &lt;n&gt; seconds` fails at load.
    /// </summary>
    public class BuffNode : StatementNode
    {
        public bool Remove;
        public string Name = "";
        /// <summary>The actor written after `to` / `from`; empty means `me`.</summary>
        public string Target = "";
        public BuffRule Rule = BuffRule.Refresh;
        public ValueNode Duration = new NumberValue();
        public List<BuffModifierWord> Modifiers = new List<BuffModifierWord>();
    }

    /// <summary><c>play step sound "&lt;material&gt;"</c>: looks up the sheet's material→clip map,
    /// plays the mapped clip once per cooldown interval.</summary>
    public class PlayStepSoundNode : StatementNode
    {
        public string Material = "";
    }

    public class SetStateNode : StatementNode
    {
        public string State = "";
        /// <summary>True for `change state <name>`: does nothing when the sheet is already in
        /// that state (no `StateIs` re-fire, no reset of `my state time`). `set state` keeps
        /// writing and re-firing every time.</summary>
        public bool OnlyIfDifferent;
    }

    /// <summary><c>set my control group to &lt;n&gt;</c>: assigns this unit (or the current
    /// selection, from a global sheet) to control group 1–0.</summary>
    public class SetControlGroupNode : StatementNode
    {
        public int Group = -1;
    }

    /// <summary><c>set my control "vehicle"</c> / <c>set my control "normal"</c> (GTA2 §7, Part F):
    /// which body the actor's drive words act on.</summary>
    public class SetControlModeNode : StatementNode
    {
        public string Mode = "normal";
    }

    /// <summary><c>set build progress to &lt;n&gt;</c>: sets the acting building's
    /// construction progress (0–100) on <see cref="ConstructionManager"/>. The
    /// optional <c>of &lt;building&gt;</c> form targets a named actor.</summary>
    public class SetBuildProgressNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Value = new NumberValue();
    }

    /// <summary><c>add &lt;n&gt; to build progress</c>: advances the acting building's
    /// construction progress, clamping at 0. The optional <c>of &lt;building&gt;</c>
    /// form targets a named actor.</summary>
    public class AddBuildProgressNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Amount = new NumberValue();
    }

    /// <summary><c>set build time to &lt;n&gt; seconds</c>: changes the acting building's
    /// current training time and the default for later orders. The optional
    /// <c>of &lt;building&gt;</c> form targets a named actor.</summary>
    public class SetBuildTimeNode : StatementNode
    {
        public string Thing = "";
        public ValueNode Value = new NumberValue();
    }

    /// <summary><c>set weapon to &lt;name&gt;</c> / <c>weapon &lt;name&gt;</c> — records the
    /// actor's current weapon in <c>my Weapon</c> (Task 16 Part C).</summary>
    public class SetWeaponNode : StatementNode
    {
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>set ammo &lt;weapon&gt; to &lt;n&gt;</c> — writes that weapon's ammo count on
    /// the acting actor, clamped at 0. <see cref="WeaponVariable"/> reads the name from a
    /// variable instead (<c>set ammo my Weapon to 30</c>).</summary>
    public class SetAmmoNode : StatementNode
    {
        public string Weapon = "";
        public string WeaponVariable = "";
        public ValueNode Value = new NumberValue();
    }

    /// <summary><c>add &lt;n&gt; to ammo &lt;weapon&gt;</c> — the shot cost, e.g.
    /// <c>add -1 to ammo Pistol</c>; clamps at 0 so a trigger-happy sheet can't go negative.</summary>
    public class AddAmmoNode : StatementNode
    {
        public string Weapon = "";
        public string WeaponVariable = "";
        public ValueNode Amount = new NumberValue();
    }

    /// <summary><c>reload</c> — starts the current weapon's reload timer; <c>reloading</c> is
    /// true until it finishes and <c>when reload completes</c> fires once.</summary>
    public class ReloadNode : StatementNode
    {
        public string Weapon = "";
        public string WeaponVariable = "";
    }

    /// <summary><c>add 1 to kills &lt;enemyType&gt;</c> — counts a kill for that type and for
    /// <c>Kills Total</c> (Task 16 Part G). <see cref="TypeVariable"/> reads the type from the
    /// actor instead (<c>add 1 to kills my Type</c>), so one enemy sheet serves every type.</summary>
    public class AddKillNode : StatementNode
    {
        public ValueNode Amount = new NumberValue();
        public string EnemyType = "";
        public string TypeVariable = "";
    }

    /// <summary><c>pass</c> — closes the currently running self-test case as passed (Task 51
    /// Part A). Only meaningful inside a case that contains an `expect`.</summary>
    public class PassNode : StatementNode
    {
    }

    /// <summary><c>test "&lt;label&gt;"</c> — names the current self-test case (Task 51 Part B).
    /// It is a no-op at runtime; <see cref="EventRuntime.ReadyTree"/> captures the label onto
    /// the case record at load time, defaulting to `case 1`, `case 2`, … when absent.</summary>
    public class TestNode : StatementNode
    {
        public string Label = "";
    }

    /// <summary><c>self test timeout &lt;n&gt; seconds</c> — sets the deadline every self-test
    /// case must settle within (Task 51 Part B). The last sheet to run it wins.</summary>
    public class TimeoutNode : StatementNode
    {
        public double Seconds = 5.0;
    }

    /// <summary><c>expect &lt;condition&gt;</c> — asserts any condition the language already accepts
    /// (Task 51 Part A). A false one fails the running self-test case with the expectation's own
    /// text and the body keeps running, so the later cases still run.</summary>
    public class ExpectNode : StatementNode
    {
        public List<Token> Words = new List<Token>();
        public string Text = "";
    }

    /// <summary><c>set objective "&lt;id&gt;" to "&lt;text&gt;"</c> — stages a mission objective
    /// and its tracker line (Task_FPS Phase 7). The state lives in
    /// <see cref="Quests"/>' globals, so a save and a reload keep it.</summary>
    public class SetObjectiveNode : StatementNode
    {
        public string Id = "";
        public ValueNode Value = new TextValue();
    }

    /// <summary><c>complete objective "&lt;id&gt;"</c> / <c>fail objective "&lt;id&gt;"</c> — the
    /// one transition an objective accepts (Task_FPS Phase 7). A repeat is a quiet no-op, so a
    /// re-entered trigger cannot fire `when objective ... is completed` twice.</summary>
    public class ObjectiveNode : StatementNode
    {
        public string Id = "";
        public bool Failed;
    }
}
