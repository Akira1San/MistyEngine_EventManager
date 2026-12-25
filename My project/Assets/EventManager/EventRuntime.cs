using System;
using System.Collections.Generic;
using System.Globalization;
using Game;
using Misty;

public class EventContext
{
    public GameObject Me;
    public object Other;
    public EventRuntime Runtime;
    public SheetInstance Sheet;

    /// <summary>`set local` scratch variables (round 2 §9.2): this event run's own
    /// `my`-named values, checked before the sheet's locals and written through by `set my`
    /// while present. Fresh per event run; rides the <see cref="PendingRun"/> across a
    /// `wait` so a resumed block keeps its scratch. Null outside sheet event runs.</summary>
    public Dictionary<string, ValueBox> Scratch;

    /// <summary>How many value-form <c>run</c> calls are running on this context (GTA2 language
    /// upgrade 5): above zero, `wait` and `stop this event` inside the block are refused with a
    /// warning and the call gives 0, because a value must be ready at once.</summary>
    public int ValueRunDepth;

    /// <summary>Set by <c>return &lt;value&gt;</c> inside a named block (GTA2 language upgrade 5):
    /// the block body stops and <see cref="ReturnValue"/> is what a value-form <c>run</c> gives back.</summary>
    public bool HasReturn;
    public ValueBox ReturnValue;

    /// <summary>True when a value-form <c>run</c> on this context was refused a `wait` or
    /// `stop this event` (GTA2 language upgrade 5): the call then gives 0, even if the block
    /// later reaches a `return`.</summary>
    public bool ValueRunRefused;

    /// <summary>Scratch keys ignore spacing and case the way the parser's variable names do
    /// (`Star Count` reads/writes the same slot as `StarCount`).</summary>
    internal static string ScratchKey(string name)
    {
        return name == null ? "" : name.Replace(" ", "").ToLowerInvariant();
    }

    /// <summary>
    /// True while this event answers a <c>"damage"</c> message the <c>damage</c> verb sent
    /// (<see cref="PushSignal.DamageApplied"/>). <c>other's damage</c> then reads
    /// <see cref="CarriedDamage"/> instead of the attacker's variable: 0 when the victim's health
    /// already took the hit, or the number itself when the victim has no health stat.
    /// </summary>
    public bool DamageApplied;

    /// <summary>What a verb-sent <c>"damage"</c> message carries (see
    /// <see cref="PushSignal.CarriedDamage"/>).</summary>
    public double CarriedDamage;

    /// <summary>For the state edges (GTA2 gameplay trigger upgrade): the state this sheet left,
    /// carried on the push signal so <c>my old state</c> stays right even if the sheet changed
    /// again before the event ran.</summary>
    public string StateBefore = "";

    /// <summary>This sheet's variable store — the per-actor locals the order helpers read, so
    /// `OrderManager.AttackRangeOf(context)` can ask `my attack range` the way Flax did.</summary>
    public EventVariables Variables { get { return Sheet != null ? Sheet.Variables : null; } }

    /// <summary>
    /// The owner a variable really has. The parser hands a `set`/`add`/`deduct` target through as
    /// one flat name (<c>my hp</c>, <c>other's damage</c>) while a condition splits it into owner +
    /// name, so the two spellings used to address *different* variables — `set my hp to 3` wrote a
    /// global literally called "my hp" that `my hp is lower than 20` never saw. Peeling the prefix
    /// here is what makes the write and the read the same variable.
    /// </summary>
    public static VariableValue Normalize(VariableValue variable)
    {
        if (variable == null || !string.IsNullOrEmpty(variable.Owner) || string.IsNullOrEmpty(variable.Name))
            return variable;
        string name = variable.Name;
        // `my bag` is its own computed read (`ReadMy` handles the inventory), not a local called
        // "bag", so it is left alone.
        if (name.StartsWith("my ", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(name, "my bag", StringComparison.OrdinalIgnoreCase))
            return new VariableValue
            {
                Line = variable.Line,
                Owner = "my",
                Name = name.Substring(3),
                Negated = variable.Negated,
            };
        if (name.StartsWith("other's ", StringComparison.OrdinalIgnoreCase))
            return new VariableValue
            {
                Line = variable.Line,
                Owner = "other",
                Name = name.Substring(8),
                Negated = variable.Negated,
            };
        if (name.StartsWith("global ", StringComparison.OrdinalIgnoreCase))
            return new VariableValue
            {
                Line = variable.Line,
                Name = name.Substring(7),
                Negated = variable.Negated,
            };
        return variable;
    }

    public ValueBox Read(VariableValue variable)
    {
        variable = Normalize(variable);
        ValueBox box;
        // `delta time` — the scaled event clock step for this tick (same clock as timers).
        if (string.IsNullOrEmpty(variable.Owner) &&
            string.Equals(variable.Name, "delta time", StringComparison.OrdinalIgnoreCase))
        {
            box = ValueBox.OfNumber(Runtime != null ? Runtime.DeltaTime : 0);
            if (variable.Negated)
                box = ValueBox.OfNumber(-box.AsNumber());
            return box;
        }
        // `mouse delta x` / `mouse delta y`, and the `my` spelling (input / session extras): the
        // pointer movement since the last tick in pixels, x right and y down positive.
        if ((string.IsNullOrEmpty(variable.Owner) || variable.Owner == "my" || variable.Owner == "me") &&
            variable.Name != null &&
            (string.Equals(variable.Name, "mouse delta x", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(variable.Name, "mouse delta y", StringComparison.OrdinalIgnoreCase)))
        {
            Vector2 mouseDelta = Input.mouseDelta;
            bool mouseY = string.Equals(variable.Name, "mouse delta y", StringComparison.OrdinalIgnoreCase);
            box = ValueBox.OfNumber(mouseY
                ? MouseInput.DeltaY(mouseDelta.y)
                : MouseInput.DeltaX(mouseDelta.x));
            if (variable.Negated)
                box = ValueBox.OfNumber(-box.AsNumber());
            return box;
        }
        // `distance to <thing>`, `angle to <thing>`, `height above ground` and
        // `position x|y|z of <thing>` (GTA2 gameplay trigger upgrade: facing / relative geometry).
        if (string.IsNullOrEmpty(variable.Owner) && variable.Name != null &&
            FacingGeometry.TryParseValueName(variable.Name, out RelativeValueKind relativeKind,
                out int relativeAxis, out string relativeThing))
        {
            box = Runtime != null
                ? Runtime.ReadRelativeValue(this, relativeKind, relativeAxis, relativeThing)
                : ValueBox.OfNumber(0);
            if (variable.Negated)
                box = ValueBox.OfNumber(-box.AsNumber());
            return box;
        }
        // `my position x` / `Tank1's position x` / `other's rotation y` / `scale z of Box` reads.
        if (TryReadTransform(variable, out box))
        {
            if (variable.Negated)
                box = ValueBox.OfNumber(-box.AsNumber());
            return box;
        }
        if (variable.Owner == "my" || variable.Owner == "me")
            box = ReadMy(variable.Name);
        else if (variable.Owner == "other")
        {
            // `other's damage` on a victim's sheet reads the *other actor's* store — the port keeps
            // one EventVariables per sheet, so a bullet's stamped number lives on the bullet's
            // sheet, not the sheet that is running (Task 38g). The acting sheet's own store is
            // tried first, which is what a `set other's hp` write lands in.
            box = new ValueBox();
            // A message the `damage` verb sent carries its own number (38a): 0 when the victim's
            // health already took the hit, so `add -other's damage to my hp` cannot take it twice;
            // the hit itself when the victim has no health stat, so the message is the only way it
            // can land.
            if (DamageApplied && string.Equals(variable.Name, "damage", System.StringComparison.OrdinalIgnoreCase))
                return ValueBox.OfNumber(CarriedDamage);
            if (Sheet.Variables.HasLocal(Other, variable.Name))
                box = Sheet.Variables.GetLocal(Other, variable.Name);
            else
            {
                SheetInstance otherSheet = Runtime != null ? Runtime.SheetForActor(Other as GameObject) : null;
                if (otherSheet != null && otherSheet.Variables.HasLocal(Other, variable.Name))
                    box = otherSheet.Variables.GetLocal(Other, variable.Name);
            }
        }
        else if (string.IsNullOrEmpty(variable.Owner) && variable.Name == "my bag")
            box = ReadMy("bag");
        else if (string.IsNullOrEmpty(variable.Owner) && variable.Name != null &&
                 EventRuntime.TryParseListRowName(variable.Name, out int rowNumber, out string rowList))
            // `row <n> of list <thing>` (round 2 §9.5) — one runtime list row, read live.
            box = ValueBox.OfText(Runtime != null ? Runtime.ListRowText(rowList, rowNumber) : "");
        else if (string.IsNullOrEmpty(variable.Owner) && variable.Name != null &&
                 variable.Name.StartsWith("description of ", StringComparison.OrdinalIgnoreCase))
        {
            // `description of <thing>` (Task 59b): the base's Description from ItemData.events.
            // A `my <var>` operand reads that variable's text first (inspect on click); a bare
            // operand is the item name itself. No base row, or no Description, reads empty.
            string operand = variable.Name.Substring("description of ".Length).Trim();
            string itemName = operand.StartsWith("my ", StringComparison.OrdinalIgnoreCase)
                ? ReadMy(operand.Substring(3).Trim()).AsText()
                : operand;
            string description = "";
            if (Sheet != null)
            {
                // A clicked grid cell reads `Sword x2` for a stack (`my ClickedSlot`), which
                // names no base — fall back to the base name once (Task 59c inspect-on-click).
                string lookup = itemName;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (ItemData.TryGet(Sheet.Variables, lookup, out ItemBase basis))
                    {
                        description = basis.Description ?? "";
                        break;
                    }
                    int cut = lookup.LastIndexOf(" x", StringComparison.OrdinalIgnoreCase);
                    if (cut < 0 || attempt == 1 ||
                        !int.TryParse(lookup.Substring(cut + 2), out _))
                        break;
                    lookup = lookup.Substring(0, cut).Trim();
                }
                if (description.Length == 0)
                {
                    // A rolled display name (`Fiery Ring`) names no base row — resolve it
                    // through the carried instance to its base's description.
                    string rolledBase = Runtime != null ? Runtime.RolledBaseFor(Me, itemName) : null;
                    if (rolledBase != null && ItemData.TryGet(Sheet.Variables, rolledBase, out ItemBase rolledBasis))
                        description = rolledBasis.Description ?? "";
                }
            }
            box = ValueBox.OfText(description);
        }
        else if (string.IsNullOrEmpty(variable.Owner) && variable.Name != null &&
                 variable.Name.StartsWith(EventRuntime.CountPrefix, System.StringComparison.OrdinalIgnoreCase))
        {
            // `count of <thing> [in row <n> | in column <n>]` (Task 65.1) — how many live actors
            // match that name or tag now, optionally on one grid row or column. When the name is
            // a keyed table (`count of Respect` / `count of my Inventory`), it counts that table's
            // keys instead (GTA2 language upgrade 1).
            string countThing = variable.Name.Substring(EventRuntime.CountPrefix.Length).Trim();
            VariableValue countTable = null;
            if (countThing.StartsWith("my ", System.StringComparison.OrdinalIgnoreCase) ||
                countThing.StartsWith("me ", System.StringComparison.OrdinalIgnoreCase))
                countTable = new VariableValue { Line = variable.Line, Owner = "my", Name = countThing.Substring(3).Trim() };
            else if (countThing.Length > 0)
                countTable = new VariableValue { Line = variable.Line, Name = countThing };
            if (countTable != null && HasTable(countTable))
                box = ValueBox.OfNumber(TableCount(countTable));
            else
                box = Runtime != null ? Runtime.CountOfValue(this, variable.Name) : ValueBox.OfNumber(0);
        }
        else if (ResourceManager.TryReadAt(Sheet.Variables, variable.Name, out ValueBox resource))
            // A declared resource (`Minerals`, `Supply Used`, …) is an ordinary global that reads
            // 0 before it is ever set, and every spelling reaches the one canonical name (13.7b).
            box = resource;
        else
            box = Sheet.Variables.GetGlobal(DataTable.ResolveGlobalReadName(Sheet.Variables, variable.Name));
        if (variable.Negated)
            box = ValueBox.OfNumber(-box.AsNumber());
        return box;
    }

    public ValueBox Resolve(VariableValue variable)
    {
        return Read(variable);
    }

    /// <summary>
    /// Evaluates one value node for this sheet: variables through <see cref="Resolve"/> and
    /// <c>field "..." of "..." in "..."</c> lookups through <see cref="ResolveField"/> (Task 29
    /// Part C). Every runtime value site calls this, so a `field` read works wherever a value does.
    /// </summary>
    public ValueBox Evaluate(ValueNode node)
    {
        // `run ... with other` / `with me` passes the actor itself (GTA2 language upgrade 5).
        if (node is ActorValue actor)
        {
            object body = actor.Which == "other" ? Other : Me;
            string name = body == null ? ""
                : Runtime != null && Runtime.World != null ? Runtime.World.NameOf(body)
                : body is GameObject go ? go.name : "";
            return ValueBox.OfActor(body, name);
        }
        return ValueEvaluator.Evaluate(node, Resolve, ResolveField, ResolveRun, ResolveTable, ResolveVariableByName);
    }

    /// <summary>Runs one value-form <c>run "name" with …</c> (GTA2 language upgrade 5) through
    /// the runtime, which owns the named blocks and the sheet state.</summary>
    public ValueBox ResolveRun(RunValue call)
    {
        return Runtime != null ? Runtime.EvaluateRunBlock(call, this) : new ValueBox();
    }

    /// <summary>
    /// Reads <c>field "&lt;field&gt;" of "&lt;row&gt;" in "&lt;table&gt;"</c>: the live
    /// <c>&lt;Row&gt; &lt;Field&gt;</c> global (or its legacy compact alias) first, then a loaded data table. A missing row or field
    /// warns once and reads 0.
    /// </summary>
    public ValueBox ResolveField(FieldValue field)
    {
        if (field == null)
            return new ValueBox();
        EventVariables variables = Sheet != null ? Sheet.Variables : null;
        bool found = FieldLookup.TryRead(variables, field.Table, field.Row, field.Field,
            out ValueBox value, out string warning);
        if (!found && warning != null && Runtime != null)
            Runtime.WarnOnce("field:" + field.Table + ":" + field.Row + ":" + field.Field, warning);
        return value;
    }

    /// <summary>
    /// Reads one keyed table (GTA2 language upgrade 1): <c>Respect key "Zaibatsu"</c> or
    /// <c>random key of Respect</c>. A missing key warns once through the runtime and reads
    /// 0 / "" / false, the same as a missing variable. A random key of a missing or empty table
    /// reads empty text.
    /// </summary>
    public ValueBox ResolveTable(VariableValue table, ValueBox key, TableReadKind kind)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return kind == TableReadKind.RandomKey ? ValueBox.OfText("") : new ValueBox();
        if (kind == TableReadKind.RandomKey)
        {
            string[] keys = TableKeys(table);
            if (keys.Length == 0)
                return ValueBox.OfText("");
            int pick = (int)Math.Floor(Rng.NextDouble() * keys.Length);
            if (pick < 0)
                pick = 0;
            if (pick >= keys.Length)
                pick = keys.Length - 1;
            return ValueBox.OfText(keys[pick]);
        }
        bool local = IsLocalOwner(table.Owner);
        object host = table.Owner == "other" ? Other : Me;
        string keyText = key != null ? key.AsText() : "";
        ValueBox value;
        bool found = local
            ? Sheet.Variables.TryGetLocalKey(host, table.Name, keyText, out value)
            : Sheet.Variables.TryGetGlobalKey(table.Name, keyText, out value);
        if (!found)
        {
            if (Runtime != null)
            {
                bool plainVariable = local
                    ? Sheet.Variables.HasLocalScalar(host, table.Name)
                    : Sheet.Variables.HasGlobalScalar(table.Name);
                if (plainVariable)
                    Runtime.WarnOnce("table-scalar:" + table.Name,
                        "\u201C" + table.Name + "\u201D is a plain variable, not a table — reading a key of it gives 0 / \"\" / false");
                else
                    Runtime.WarnOnce("table:" + (local ? (host == null ? "" : host.ToString()) : "") + ":" +
                        table.Name + ":" + keyText,
                        "the key \u201C" + keyText + "\u201D of table \u201C" + table.Name +
                        "\u201D was read before it was ever set — it counts as 0 / \"\" / false");
            }
            return new ValueBox();
        }
        return value;
    }

    private static bool IsLocalOwner(string owner)
    {
        return owner == "my" || owner == "me" || owner == "other";
    }

    /// <summary>
    /// Reads a variable whose name came from text (GTA2 language upgrade 8):
    /// <c>get variable named my StatName</c>. A shared name matches an existing global exactly
    /// then without case; a <c>my</c> name matches this actor's locals or a <c>set local</c>
    /// scratch slot. A missing or empty name warns once and reads 0 / "" / false.
    /// </summary>
    public ValueBox ResolveVariableByName(string owner, string name)
    {
        owner = NormalizeOwner(owner);
        string wanted = (name ?? "").Trim();
        if (wanted.Length == 0)
        {
            WarnDynamic("variable-named-empty",
                "a `variable named` read has an empty name — it gives 0 / \"\" / false");
            return new ValueBox();
        }
        string actual = FindVariableName(owner, wanted);
        if (actual == null)
        {
            WarnDynamic("dynvar:" + owner + ":" + wanted.ToLowerInvariant(),
                "no variable is named \u201C" + wanted + "\u201D — a `variable named` read gives 0 / \"\" / false");
            return new ValueBox();
        }
        return Read(new VariableValue { Owner = owner, Name = actual });
    }

    /// <summary>
    /// Writes a variable whose name came from text (GTA2 language upgrade 8):
    /// <c>set variable named my StatName to 5</c>. An existing name keeps its spelling, so
    /// <c>"score"</c> updates <c>Score</c>; a new name is created as written.
    /// </summary>
    public void WriteVariableByName(string owner, string name, ValueBox value)
    {
        owner = NormalizeOwner(owner);
        string wanted = (name ?? "").Trim();
        if (wanted.Length == 0)
        {
            WarnDynamic("variable-named-empty-write",
                "a `variable named` write has an empty name — nothing was written");
            return;
        }
        string actual = FindVariableName(owner, wanted) ?? wanted;
        Write(new VariableValue { Owner = owner, Name = actual }, value);
    }

    /// <summary>
    /// Adds to a variable whose name came from text (GTA2 language upgrade 8):
    /// <c>add 5 to variable named my StatName</c>. A missing variable starts at 0 without a
    /// warning; an empty name warns once and changes nothing.
    /// </summary>
    public void AddVariableByName(string owner, string name, double amount)
    {
        owner = NormalizeOwner(owner);
        string wanted = (name ?? "").Trim();
        if (wanted.Length == 0)
        {
            WarnDynamic("variable-named-empty-add",
                "an `add ... to variable named` has an empty name — nothing was added");
            return;
        }
        string actual = FindVariableName(owner, wanted);
        double current = 0;
        if (actual != null)
            current = Read(new VariableValue { Owner = owner, Name = actual }).AsNumber();
        else
            actual = wanted;
        Write(new VariableValue { Owner = owner, Name = actual }, ValueBox.OfNumber(current + amount));
    }

    private static string NormalizeOwner(string owner)
    {
        if (string.IsNullOrEmpty(owner))
            return "";
        if (owner == "me" || owner == "my")
            return "my";
        return owner == "other" ? "other" : "";
    }

    /// <summary>The real name for a dynamic lookup, or null when nothing holds it yet.</summary>
    private string FindVariableName(string owner, string name)
    {
        if (Sheet == null || Sheet.Variables == null)
            return null;
        if (owner == "")
            return Sheet.Variables.FindGlobalName(DataTable.ResolveGlobalReadName(Sheet.Variables, name));
        object host = owner == "other" ? Other : Me;
        if (owner == "my" && Scratch != null && Scratch.ContainsKey(ScratchKey(name)))
            return name;
        if (host == null)
            return null;
        if (Sheet.Variables.HasLocal(host, name))
            return name;
        foreach (string localName in Sheet.Variables.LocalNames(host))
        {
            if (Sheet.Variables.HasLocalTable(host, localName))
                continue;
            if (string.Equals(localName, name, StringComparison.OrdinalIgnoreCase))
                return localName;
        }
        return null;
    }

    private void WarnDynamic(string key, string message)
    {
        if (Runtime != null)
            Runtime.WarnOnce(key, message);
    }

    /// <summary>True when that name holds a keyed table for its owner.</summary>
    public bool HasTable(VariableValue table)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return false;
        if (table.Owner == "my" || table.Owner == "me")
            return Sheet.Variables.HasLocalTable(Me, table.Name);
        if (table.Owner == "other")
            return Sheet.Variables.HasLocalTable(Other, table.Name);
        return Sheet.Variables.HasGlobalTable(table.Name);
    }

    public bool HasTableKey(VariableValue table, ValueBox key)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return false;
        string keyText = key != null ? key.AsText() : "";
        if (table.Owner == "my" || table.Owner == "me")
            return Sheet.Variables.HasLocalKey(Me, table.Name, keyText);
        if (table.Owner == "other")
            return Sheet.Variables.HasLocalKey(Other, table.Name, keyText);
        return Sheet.Variables.HasGlobalKey(table.Name, keyText);
    }

    public int TableCount(VariableValue table)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return 0;
        if (table.Owner == "my" || table.Owner == "me")
            return Sheet.Variables.LocalKeyCount(Me, table.Name);
        if (table.Owner == "other")
            return Sheet.Variables.LocalKeyCount(Other, table.Name);
        return Sheet.Variables.GlobalKeyCount(table.Name);
    }

    /// <summary>The table's keys, sorted, for <c>random key of</c>.</summary>
    public string[] TableKeys(VariableValue table)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return Array.Empty<string>();
        var keys = new List<string>();
        if (table.Owner == "my" || table.Owner == "me")
        {
            foreach (var pair in Sheet.Variables.CopyLocalTable(Me, table.Name))
                keys.Add(pair.Key);
        }
        else if (table.Owner == "other")
        {
            foreach (var pair in Sheet.Variables.CopyLocalTable(Other, table.Name))
                keys.Add(pair.Key);
        }
        else
        {
            foreach (var pair in Sheet.Variables.CopyGlobalTable(table.Name))
                keys.Add(pair.Key);
        }
        keys.Sort(StringComparer.Ordinal);
        return keys.ToArray();
    }

    /// <summary><c>set [my] &lt;table&gt; key &lt;key&gt; to &lt;value&gt;</c> (GTA2 language upgrade 1).</summary>
    public void WriteTableKey(VariableValue table, ValueBox key, ValueBox value)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return;
        string keyText = key != null ? key.AsText() : "";
        if (table.Owner == "my" || table.Owner == "me")
            Sheet.Variables.SetLocalKey(Me, table.Name, keyText, value);
        else if (table.Owner == "other")
            Sheet.Variables.SetLocalKey(Other, table.Name, keyText, value);
        else
            Sheet.Variables.SetGlobalKey(table.Name, keyText, value);
    }

    /// <summary><c>add &lt;amount&gt; to [my] &lt;table&gt; key &lt;key&gt;</c>: a missing key starts at 0.</summary>
    public void AddTableKey(VariableValue table, ValueBox key, double amount)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return;
        string keyText = key != null ? key.AsText() : "";
        double current = 0;
        ValueBox stored;
        bool local = table.Owner == "my" || table.Owner == "me" || table.Owner == "other";
        object host = table.Owner == "other" ? Other : Me;
        if (local)
        {
            if (Sheet.Variables.TryGetLocalKey(host, table.Name, keyText, out stored))
                current = stored.AsNumber();
        }
        else if (Sheet.Variables.TryGetGlobalKey(table.Name, keyText, out stored))
            current = stored.AsNumber();
        WriteTableKey(table, key, ValueBox.OfNumber(current + amount));
    }

    /// <summary><c>deduct &lt;amount&gt; from [my] &lt;table&gt;[&lt;key&gt;]</c>: subtracts from a numeric
    /// key and clamps at 0 (bracket target follow-up). A missing key counts as 0.</summary>
    public void DeductTableKey(VariableValue table, ValueBox key, double amount)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return;
        string keyText = key != null ? key.AsText() : "";
        double current = 0;
        ValueBox stored;
        bool local = table.Owner == "my" || table.Owner == "me" || table.Owner == "other";
        object host = table.Owner == "other" ? Other : Me;
        if (local)
        {
            if (Sheet.Variables.TryGetLocalKey(host, table.Name, keyText, out stored))
                current = stored.AsNumber();
        }
        else if (Sheet.Variables.TryGetGlobalKey(table.Name, keyText, out stored))
            current = stored.AsNumber();
        double result = current - amount;
        if (result < 0)
            result = 0;
        WriteTableKey(table, key, ValueBox.OfNumber(result));
    }

    /// <summary><c>remove key &lt;key&gt; from [my] &lt;table&gt;</c> (GTA2 language upgrade 1).</summary>
    public void RemoveTableKey(VariableValue table, ValueBox key)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return;
        string keyText = key != null ? key.AsText() : "";
        if (table.Owner == "my" || table.Owner == "me")
            Sheet.Variables.RemoveLocalKey(Me, table.Name, keyText);
        else if (table.Owner == "other")
            Sheet.Variables.RemoveLocalKey(Other, table.Name, keyText);
        else
            Sheet.Variables.RemoveGlobalKey(table.Name, keyText);
    }

    /// <summary><c>clear [my] &lt;table&gt;</c> (GTA2 language upgrade 1).</summary>
    public void ClearTable(VariableValue table)
    {
        table = Normalize(table);
        if (table == null || string.IsNullOrEmpty(table.Name) || Sheet == null || Sheet.Variables == null)
            return;
        if (table.Owner == "my" || table.Owner == "me")
            Sheet.Variables.ClearLocalTable(Me, table.Name);
        else if (table.Owner == "other")
            Sheet.Variables.ClearLocalTable(Other, table.Name);
        else
            Sheet.Variables.ClearGlobalTable(table.Name);
    }

    public ValueBox ReadMy(string name)
    {
        // `set local` scratch (round 2 §9.2) shadows this sheet's locals for the run: an
        // explicit scratch write wins over every live read below, including `state`/`level`.
        if (Scratch != null && name != null &&
            Scratch.TryGetValue(ScratchKey(name), out ValueBox scratch))
            return scratch;
        // `my row <n> of list <thing>` reads the same row as the bare shape (round 2 §9.5).
        if (name != null && EventRuntime.TryParseListRowName(name, out int myRowNumber, out string myRowList))
            return ValueBox.OfText(Runtime != null ? Runtime.ListRowText(myRowList, myRowNumber) : "");
        // `my selected unit` / `building` / `kind` / `count` — the selection as a readable value
        // (13.7a part C), so a HUD line shows it without a condition of its own. The names are the
        // runtime's, so a sheet that wants its own `selected kind` local should pick another word.
        const string selectedPrefix = "selected ";
        if (Runtime != null && name != null &&
            name.StartsWith(selectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string what = name.Substring(selectedPrefix.Length).Trim().ToLowerInvariant();
            IReadOnlyList<object> picked = Runtime.Selection.Selected;
            if (what == "count")
                return ValueBox.OfNumber(picked.Count);
            object actor;
            if (what == "unit")
                actor = SelectionInfo.FirstUnit(picked, Runtime.IsBuildingActor);
            else if (what == "building")
                actor = SelectionInfo.FirstBuilding(picked, Runtime.IsBuildingActor);
            else if (what == "kind")
                actor = picked.Count > 0 ? picked[0] : null;
            else
                return ValueBox.OfText("");
            if (actor == null)
                return ValueBox.OfText("");
            return ValueBox.OfText(what == "kind"
                ? Runtime.KindOfActor(actor)
                : Runtime.World.NameOf(actor));
        }
        if (name == "bag")
        {
            Inventory bag = Runtime.InventoryOf(Me);
            return ValueBox.OfText(bag != null ? bag.BagText() : "");
        }
        if (name == "bag items")
        {
            Inventory bag = Runtime.InventoryOf(Me);
            return ValueBox.OfText(bag != null ? Runtime.BagItemsText(Me, bag) : "");
        }
        const string bagPrefix = "bag count of ";
        if (name.StartsWith(bagPrefix, System.StringComparison.Ordinal))
        {
            string item = name.Substring(bagPrefix.Length);
            Inventory bag = Runtime.InventoryOf(Me);
            return ValueBox.OfNumber(bag != null ? bag.CountOf(item) : 0);
        }
        // `my bag has room` — 1 when anything at all would fit (see BagHasRoomAny).
        if (name == "bag room")
            return ValueBox.OfNumber(Runtime.BagHasRoomAny(Me, Sheet != null ? Sheet.Variables : null) ? 1 : 0);
        // `my bag has room for <thing>` — 1 when one more of it would fit (see BagHasRoom).
        const string bagRoomPrefix = "bag room for ";
        if (name.StartsWith(bagRoomPrefix, System.StringComparison.Ordinal))
        {
            string item = name.Substring(bagRoomPrefix.Length);
            return ValueBox.OfNumber(Runtime.BagHasRoom(Me, Sheet != null ? Sheet.Variables : null, item) ? 1 : 0);
        }
        // `my Ammo` is the held weapon's count, so one HUD line can show the selected
        // weapon's rounds without the sheet mirroring it (Task 38b).
        if (string.Equals(name, "Ammo", StringComparison.OrdinalIgnoreCase))
        {
            string held = Sheet != null && Me != null &&
                          Sheet.Variables.HasLocal(Me, WeaponData.CurrentWeaponVariable)
                ? Sheet.Variables.GetLocal(Me, WeaponData.CurrentWeaponVariable).AsText()
                : "";
            return ValueBox.OfNumber(WeaponData.ReadAmmo(this, held));
        }
        // `my "Fire Mastery" level` — this actor's level in a skill node (39a). The parser
        // builds the name as `skill level <name>`, so it is answered from the tree.
        const string skillLevelPrefix = "skill level ";
        if (name != null && Sheet != null &&
            name.StartsWith(skillLevelPrefix, System.StringComparison.OrdinalIgnoreCase))
            return ValueBox.OfNumber(SkillTree.ReadLevel(Sheet.Variables, Me,
                name.Substring(skillLevelPrefix.Length)));
        // `my "stim" time left` — seconds left on a buff (38c). The parser builds the variable
        // as `buff stim time left`, so a name that is not the time-left shape falls through.
        if (Game.Buffs.TryReadTimeLeft(name, out string buffName))
        {
            double left = Runtime != null ? Runtime.Buffs.TimeLeft(Me, buffName) : 0;
            return ValueBox.OfNumber(left);
        }
        // `my "reload" cooldown` / `my "stim" cooldown` — seconds left on a shared timer.
        if (Cooldowns.TryReadVariable(name, out string timer))
        {
            double left = Runtime != null && Runtime.Timers != null ? Runtime.Timers.Remaining(Me, timer) : 0;
            return ValueBox.OfNumber(left);
        }
        // `my FireballCooldown` — a known spell's own timer without the quotes (38e). A local of
        // that name wins, and an unknown spell leaves the name an ordinary variable.
        if (name.Length > "Cooldown".Length &&
            name.EndsWith("Cooldown", System.StringComparison.OrdinalIgnoreCase) &&
            !(Sheet != null && Sheet.Variables.HasLocal(Me, name)))
        {
            string spell = name.Substring(0, name.Length - "Cooldown".Length);
            if (Sheet != null && SpellData.IsKnown(Sheet.Variables, spell))
            {
                double left = Runtime != null && Runtime.Timers != null ? Runtime.Timers.Remaining(Me, spell) : 0;
                return ValueBox.OfNumber(left);
            }
        }
        // `my aim x` / `my aim z` / `my aim target` — the target-pick result (38a), read from the
        // most recent pick. `my aim target` is the picked unit's name and empty for a ground pick.
        if (name == "aim x" || name == "aim z" || name == "aim target" || name == "aim")
        {
            TargetingSession session = Runtime != null ? Runtime.AimSessionOf(Me) : null;
            if (session == null || !session.HasPick)
                return ValueBox.OfText("");
            if (name == "aim x")
                return ValueBox.OfNumber(session.PickX);
            if (name == "aim z")
                return ValueBox.OfNumber(session.PickZ);
            if (name == "aim target")
                return ValueBox.OfText(session.PickActor != null && Runtime != null
                    ? Runtime.World.NameOf(session.PickActor)
                    : "");
            return ValueBox.OfNumber(session.PickIsUnit ? 1 : 0);
        }
        // `my state is "chase"` — the sheet's current state name, read live (Flax
        // EventRuntime.cs:79-83 returns CurrentState, "default" when none was set), so a
        // mid-block re-check after a `wait` sees a state another event switched to. A sheet
        // local literally named `state` is shadowed by this read, as in Flax.
        // `my cell x` / `my cell z` (Task 65.1): the grid cell index this actor stands in on
        // the shared grid (`my CellSize` -> `GridSize` -> `BuildGridSize` -> 1 m), not metres.
        // 0 when there is no actor. A sheet local literally named `cell x` is shadowed, as
        // `state` and `level` are below.
        if (name != null && (string.Equals(name, "cell x", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(name, "cell z", StringComparison.OrdinalIgnoreCase)))
        {
            if (Me == null)
                return ValueBox.OfNumber(0);
            double cellSize = EventRuntime.ArcadeCellSize(Sheet != null ? Sheet.Variables : null, Me);
            Misty.Vector3 cellPos = Me.transform.position;
            return ValueBox.OfNumber(string.Equals(name, "cell x", System.StringComparison.OrdinalIgnoreCase)
                ? EventRuntime.CellIndexOf(cellPos.x, cellSize)
                : EventRuntime.CellIndexOf(cellPos.z, cellSize));
        }
        if (string.Equals(name, "state", StringComparison.OrdinalIgnoreCase))
        {
            string state = Sheet != null ? Sheet.CurrentState : "";
            return ValueBox.OfText(string.IsNullOrEmpty(state) ? "default" : state);
        }
        // `my old state` / `my previous state` and `my state time` (GTA2 gameplay trigger
        // upgrade): the name the sheet left on its last change, and the seconds it has spent in
        // the current state since `set state`. Both shadow sheet locals of the same name, as
        // `my state` does.
        if (name != null && (string.Equals(name, "old state", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(name, "previous state", StringComparison.OrdinalIgnoreCase)))
        {
            string previous = !string.IsNullOrEmpty(StateBefore)
                ? StateBefore
                : (Sheet != null ? Sheet.PreviousState : "");
            return ValueBox.OfText(string.IsNullOrEmpty(previous) ? "default" : previous);
        }
        if (name != null && string.Equals(name, "state time", StringComparison.OrdinalIgnoreCase))
        {
            if (Sheet == null || Sheet.StateSince < 0)
                return ValueBox.OfNumber(0);
            double elapsed = (Runtime != null ? Runtime.Time : 0) - Sheet.StateSince;
            return ValueBox.OfNumber(elapsed > 0 ? elapsed : 0);
        }
        // `my level` (round 2 §10.4): the level chain's number, kept as the `LevelNumber`
        // global copied to every sheet (62f), read live here so a sheet scales difficulty by
        // its own level without maintaining a local. Unset reads 0 (no level written yet),
        // silently. A sheet local literally named `level` is shadowed, as `state` is above.
        // (`my "Fire Mastery" level` never reaches here — its `skill level …` name matched
        // the prefix branch above.)
        if (string.Equals(name, "level", StringComparison.OrdinalIgnoreCase))
        {
            return Sheet != null && Sheet.Variables.HasGlobal(global::Levels.NumberVariable)
                ? Sheet.Variables.GetGlobal(global::Levels.NumberVariable)
                : ValueBox.OfNumber(0);
        }
        // `my noise level` (GTA2 gameplay trigger upgrade): how loud this actor is, as a local
        // the sheet writes (0 before anything was written). `when me makes noise` watches its
        // rising edge above 0.
        if (name != null && string.Equals(name, "noise level", StringComparison.OrdinalIgnoreCase))
        {
            const string noiseVariable = "noise level";
            if (Me == null || Sheet == null || Sheet.Variables == null ||
                !Sheet.Variables.HasLocal(Me, noiseVariable))
                return ValueBox.OfNumber(0);
            return Sheet.Variables.GetLocal(Me, noiseVariable);
        }
        // `my vehicle speed` (GTA2 gameplay trigger upgrade, item 7): the speed of the vehicle
        // this actor is in; on a vehicle's own sheet, its own vehicle state; else 0.
        if (name != null && string.Equals(name, "vehicle speed", StringComparison.OrdinalIgnoreCase))
        {
            if (Runtime != null)
                return ValueBox.OfNumber(Runtime.VehicleSpeedOf(Me, Sheet));
            return ValueBox.OfNumber(Sheet != null && Sheet.Vehicle != null ? Sheet.Vehicle.Speed : 0);
        }
        // `my vehicle health` / `my vehicle max health` (GTA2 §7, Part B): the Health /
        // MaxHealth stat of the vehicle this actor is in; on a vehicle's own sheet its own.
        if (name != null && (string.Equals(name, "vehicle health", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(name, "vehicle max health", StringComparison.OrdinalIgnoreCase)))
        {
            string stat = string.Equals(name, "vehicle max health", StringComparison.OrdinalIgnoreCase)
                ? HealthManager.MaxHealth
                : HealthManager.Health;
            return ValueBox.OfNumber(Runtime != null ? Runtime.VehicleStatOf(Me, Sheet, stat) : 0);
        }
        // `my fuel` (GTA2 gameplay trigger upgrade, item 7): a per-actor number the sheet writes,
        // 100 before anything was written. It does not drain by itself.
        if (name != null && string.Equals(name, "fuel", StringComparison.OrdinalIgnoreCase))
        {
            const string fuelVariable = "fuel";
            if (Me == null || Sheet == null || Sheet.Variables == null ||
                !Sheet.Variables.HasLocal(Me, fuelVariable))
                return ValueBox.OfNumber(100);
            return Sheet.Variables.GetLocal(Me, fuelVariable);
        }
        // `my current speed` / `my turn speed` (Task 67): the vehicle's actual speed in m/s and
        // turn rate in degrees per second; 0 for an actor that is not driving.
        if (name != null && (string.Equals(name, "current speed", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(name, "turn speed", StringComparison.OrdinalIgnoreCase)))
        {
            VehicleState vehicle = Runtime != null
                ? Runtime.ControlledVehicleState(Me, Sheet)
                : (Sheet != null ? Sheet.Vehicle : null);
            if (vehicle == null)
                return ValueBox.OfNumber(0);
            return ValueBox.OfNumber(string.Equals(name, "current speed", StringComparison.OrdinalIgnoreCase)
                ? vehicle.Speed
                : vehicle.YawSpeed);
        }
        return Sheet.Variables.GetLocal(Me, name);
    }

    public ValueBox ReadGlobal(string name)
    {
        // A level statistic (62f) reads its zero before anything wrote it, so `kills Zombie` on a
        // fresh scene is 0 instead of an unset-variable warning.
        if (global::Levels.IsStatName(name) && !Sheet.Variables.HasGlobal(name))
            return global::Levels.DefaultFor(name);
        return Sheet.Variables.GetGlobal(DataTable.ResolveGlobalReadName(Sheet.Variables, name));
    }

    /// <summary>Reads a transform component from `my …`, `other's …` or a named actor's
    /// `<actor>'s …` / `… of <actor>` spelling. A missing named actor warns once and reads 0.</summary>
    private bool TryReadTransform(VariableValue variable, out ValueBox box)
    {
        box = null;
        if (variable == null)
            return false;
        string owner = variable.Owner ?? "";
        string name = variable.Name ?? "";
        if (TransformValues.TryParseName(name, out TransformField field, out int axis))
        {
            if (owner == "my" || owner == "me")
            {
                box = ValueBox.OfNumber(TransformValues.Read(Me, field, axis));
                return true;
            }
            if (owner == "other")
            {
                box = ValueBox.OfNumber(TransformValues.Read(Other as GameObject, field, axis));
                return true;
            }
            if (owner.Length > 0 && !string.Equals(owner, "global", StringComparison.OrdinalIgnoreCase))
                return ReadActorTransform(owner, field, axis, out box);
            return false;
        }
        if (owner.Length == 0 &&
            TransformValues.TryParsePossessive(name, out string actorName, out field, out axis))
            return ReadActorTransform(actorName, field, axis, out box);
        return false;
    }

    private bool ReadActorTransform(string actorName, TransformField field, int axis, out ValueBox box)
    {
        box = null;
        GameObject actor = Runtime != null && Runtime.World != null
            ? Runtime.World.FindActor(actorName) as GameObject
            : null;
        if (actor == null && Runtime != null)
            Runtime.WarnOnce("transform-actor:" + (actorName ?? "").ToLowerInvariant(),
                "EventRuntime: no actor \"" + actorName + "\" in the scene to read " +
                TransformValues.Label(field, axis) + " from — it reads 0");
        box = ValueBox.OfNumber(TransformValues.Read(actor, field, axis));
        return true;
    }

    /// <summary>Direct transform write for `set my position x to …`, `set my yaw to …`,
    /// `set my scale z to …` and the same on `other's …`. Returns true when the target was a
    /// transform component, so it never lands in a sheet local.</summary>
    private bool TryWriteTransform(VariableValue variable, ValueBox box)
    {
        if (variable == null || Runtime == null)
            return false;
        if (!TransformValues.TryParseName(variable.Name, out TransformField field, out int axis))
            return false;
        string owner = variable.Owner ?? "";
        GameObject actor;
        if (owner == "my" || owner == "me")
            actor = Me;
        else if (owner == "other")
            actor = Other as GameObject;
        else
            return false;
        if (actor == null)
            return true;
        string name = Runtime.World != null ? Runtime.World.NameOf(actor) : "";
        Runtime.WriteTransform(actor, field, axis, box != null ? box.AsNumber() : 0, name);
        return true;
    }

    public void Write(VariableValue variable, ValueBox box)
    {
        variable = Normalize(variable);
        if (TryWriteTransform(variable, box))
            return;
        if (variable.Owner == "my" || variable.Owner == "me")
        {
            // Scratch write-through (round 2 §9.2): while this run holds a `set local` slot
            // under the name, an ordinary `set my …` (and add/deduct, which read+write here)
            // lands in the scratch, matching what `my …` reads back.
            string key = ScratchKey(variable.Name);
            if (Scratch != null && Scratch.ContainsKey(key))
                Scratch[key] = ValueBox.Copy(box);
            else
                Sheet.Variables.SetLocal(Me, variable.Name, box);
        }
        else if (variable.Owner == "other")
            Sheet.Variables.SetLocal(Other, variable.Name, box);
        else
        {
            // `set Supply Used to 5` and `add 5 to supply` write the same canonical global (13.7b).
            // Shared table globals land on their spaced `<Row> <Field>` key; the legacy compact
            // spelling remains an alias (resolved on write and read).
            string globalName = ResourceManager.CanonicalOrName(variable.Name);
            Sheet.Variables.SetGlobal(DataTable.ResolveGlobalWriteName(Sheet.Variables, globalName), box);
        }
    }
}

public partial class EventRuntime
{
    public IEventWorld World;

    /// <summary>
    /// The one variable store every registered sheet shares (shared-store slice; Flax's
    /// `Runtime.Variables`). Globals are project-wide and locals are keyed by actor, so a
    /// sheet writing another actor's `my` variables — an item sheet pushing stats onto its
    /// wearer, say — is visible everywhere. Assigned to each sheet in <see cref="Add"/>;
    /// sheets constructed outside a runtime keep their own store.
    /// </summary>
    public readonly EventVariables Variables = new EventVariables();

    /// <summary>The RTS order queues, rally points and reach helpers (13.7c-1).</summary>
    public readonly OrderManager Orders = new OrderManager();
    public readonly List<SheetInstance> Sheets = new List<SheetInstance>();
    public double Time;
    /// <summary>The scaled clock step of the last tick — what `delta time` reads.</summary>
    public double DeltaTime;
    public double TimeScale = 1.0;
    public string SceneName = "";

    /// <summary>Shared per-actor named timers (Task 38b): `reload` is one of them, so
    /// `reloading` is a countdown and `when reload completes` is its expiry edge.</summary>
    private readonly Cooldowns cooldowns = new Cooldowns();

    /// <summary>The timer table `reload`, `reloading` and `my "reload" cooldown` read.</summary>
    public Cooldowns Timers { get { return cooldowns; } }

    private readonly HashSet<string> warnedActions = new HashSet<string>();
    /// <summary>Headless test hook: when non-null, <see cref="WarnOnce"/> collects its messages
    /// here instead of calling the engine's native <c>Debug.Log</c> (which crashes with no
    /// engine behind it). Null in normal play.</summary>
    internal List<string> CapturedWarnings;
    private readonly HashSet<string> warnedTriggers = new HashSet<string>();
    private readonly HashSet<string> warnedConditions = new HashSet<string>();
    /// <summary>Tag groups `show group`/`hide group` have seeded (Task 32a-1). Members are
    /// retained across a hide because the engine's tag search only finds active actors, so a
    /// hidden panel could never be found again from the world.</summary>
    private readonly Dictionary<string, List<GameObject>> groups = new Dictionary<string, List<GameObject>>();
    /// <summary>One warning per unknown `enemy type` name, so a sheet that names a type nothing
    /// defines says so once instead of every time it appears.</summary>
    private readonly HashSet<string> warnedEnemyTypes = new HashSet<string>();
    private bool sessionStarted;

    /// <summary>The shipped `Keyboard.events` table, when the project has one (62f
    /// <c>KeyboardDefaults</c>). Null means the game starts with no factory keys.</summary>
    private ProgramFile keyboardDefaults;

    /// <summary>
    /// Reads the project's factory player keys, so the first tick can apply them before the saved
    /// keys (62f, Flax's startup order). A project without the sheet starts with unbound keys, as
    /// it did before, and says nothing.
    /// </summary>
    public void LoadKeyboardDefaults(string gameFilesFolder, ProgramFile embeddedDefaults = null)
    {
        if (string.IsNullOrEmpty(gameFilesFolder) && embeddedDefaults == null)
            return;
        string error = "";
        keyboardDefaults = string.IsNullOrEmpty(gameFilesFolder)
            ? null
            : KeyboardDefaults.Load(gameFilesFolder, out error);
        // A built exe has no GameFiles folder on disk: the copy LoadAll already parsed
        // (from disk in the editor, from GameFilesEmbedded in a build) carries the keys.
        if (keyboardDefaults == null)
            keyboardDefaults = embeddedDefaults;
        if (keyboardDefaults == null && !string.IsNullOrEmpty(gameFilesFolder) && System.IO.File.Exists(
                System.IO.Path.Combine(gameFilesFolder, KeyboardDefaults.FileName + ".events")))
            Debug.Log("EventRuntime: " + error);
    }
    private AudioSource currentMusic;
    /// <summary>The one dialogue voice-over source (62g). One channel: a new line stops the old
    /// clip, so two speakers never talk over each other.</summary>
    private AudioSource voiceSource;
    /// <summary>The music mix (62g): master/music/sound levels, fades and the duck, ported from
    /// the source's <c>Runtime/AudioMix.cs</c>. Misty has no mixer asset, so this is the mixer; the
    /// tracks and one-shots themselves stay pre-authored bank actors.</summary>
    public readonly AudioMix Audio = new AudioMix();
    /// <summary>Which verb owns the camera (60d): follow, snap, aim or free, and the offsets they
    /// keep. Created on first use so a scene with no camera verbs pays nothing.</summary>
    private CameraState cameraState;
    public CameraState CameraOwners
    {
        get
        {
            if (cameraState == null)
                cameraState = new CameraState();
            return cameraState;
        }
    }
    private readonly List<string> cursorStack = new List<string>();
    private string sheetCursor = "";
    private bool cursorHidden;

    /// <summary>Whether the pointer is locked, as this runtime last set it — the engine's own
    /// read is not trusted for a toggle (see <c>SetCursorLock</c>).</summary>
    private bool cursorLocked;
    private readonly HashSet<string> knownCursors = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<GameObject, Inventory> inventories = new Dictionary<GameObject, Inventory>();
    private readonly Dictionary<GameObject, int> heldCells = new Dictionary<GameObject, int>();
    /// <summary>What each wearer has in each equip slot (Part F): actor → slot variable
    /// (`RingSlot`) → worn item name. The recorded slot is checked before the `my &lt;Slot&gt;Slot`
    /// variable a sheet write or a restored save left behind, mirroring Flax.</summary>
    private readonly Dictionary<GameObject, Dictionary<string, WornSlot>> slotItems =
        new Dictionary<GameObject, Dictionary<string, WornSlot>>();

    /// <summary>One worn item: its bag name and the actor carrying its roll (null for a plain
    /// name-only hand-authored item).</summary>
    private sealed class WornSlot
    {
        public string Name = "";
        public GameObject Actor;
    }

    /// <summary>Rolled affixes per item actor + applied-stat records (affix slice).</summary>
    private readonly ItemAffixes affixes = new ItemAffixes();

    /// <summary>What every spawned root came from and whether it was a prefab or a clone — filled
    /// by every `Misty.Object.Instantiate` a sheet asked for, and emptied when that root is
    /// destroyed, so a save never brings a dead clone back (task 40d, Flax `MarkSpawnedRoot`).</summary>
    private readonly SpawnedRoots spawnedRoots = new SpawnedRoots();

    /// <summary>Carried item actors per owner per bag name, in bag order (affix slice; Flax's
    /// side table over the same name→count bag — counts stay the truth, actors ride along).</summary>
    private readonly Dictionary<GameObject, Dictionary<string, List<GameObject>>> bagItems =
        new Dictionary<GameObject, Dictionary<string, List<GameObject>>>();

    /// <summary>Live item icons per bag name, in occurrence order (icon pool): cloned once from
    /// the parked `Icon&lt;ItemName&gt;` template and reparented into the item's top-left cell on
    /// every repaint, hidden when the item leaves the grid.</summary>
    private readonly Dictionary<string, List<GameObject>> liveIcons =
        new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Same pool idea for covered (non-anchor) cells: dimmed clones of the same
    /// templates, so a wide/tall item reads as one picture spanning its footprint instead
    /// of a blank grey hole next to its anchor cell.</summary>
    private readonly Dictionary<string, List<GameObject>> liveCoveredIcons =
        new Dictionary<string, List<GameObject>>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Vendor shelves remembered per runtime (Part D): canonical item name → stock
    /// left, -1 for unlimited. Dropped when `VendorData.events` reloads (see `VendorStock`).</summary>
    private readonly Dictionary<string, int> vendorStock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private int vendorStockVersion = -1;
    private readonly Dictionary<string, List<string>> lists = new Dictionary<string, List<string>>(System.StringComparer.OrdinalIgnoreCase);
    private readonly ChoiceManager choices = new ChoiceManager();
    /// <summary>What each sheet's dialogue put on screen (62j, Flax `DialogueState`): the labels
    /// its `type text` lines wrote and whether it set the speaker, so `clear dialogue` takes back
    /// exactly what that sheet wrote.</summary>
    private readonly DialogueState dialogueState = new DialogueState();
    /// <summary>The game's dialogue history (62j, Flax `BacklogManager`): runtime state on the
    /// long-lived runtime, so lines survive a scene change until `BacklogLimit` (or a clear)
    /// drops them. The newest lines paint into the scene's `BacklogRow<n>` labels.</summary>
    private readonly BacklogManager backlog = new BacklogManager();
    private double lastTickTime;
    private readonly List<PlatformState> platforms = new List<PlatformState>();
    private readonly List<AnimState> animStates = new List<AnimState>();

    private sealed class PlatformState
    {
        public GameObject Subject;
        public string Axis = "x";
        public double Distance;
        public double Duration;
        public string Easing = "linear";
        public Vector3 Start;
        public double Phase;
    }

    private sealed class AnimState
    {
        public GameObject Subject;
        public bool Rotate;
        public string Axis = "y";
        public double Value;
        public double Duration;
        public string Easing = "linear";
        public Vector3 StartPos;
        public double Elapsed;
        public double PrevEased;
    }

    private static int levelCompletedVersion;
    public EventRuntime(IEventWorld world)
    {
        World = world;
        // The pointer's ground point follows the split view the pointer is in.
        MistyWorld.PointerCamera = () => PointerCamera();
        // The voice-over channel plays through this runtime now (62g): `@voice` used to reach an
        // empty delegate, so a dialogue line's clip was named and never played.
        OnPlayVoice = PlayVoiceClip;
        OnStopVoice = StopVoiceClip;
    }

    /// <summary>
    /// Wakes a sheet for an event the runtime did not poll: Flax's <c>RaisePush</c>. The order
    /// layer (13.7c) raises its start / complete / path-blocked edges through this, the same way
    /// `play anim` raises `AnimStarts`. Virtual so a headless harness can capture the edges
    /// instead of needing a live scene to deliver them to.
    /// </summary>
    public virtual void RaisePush(object actor, PushSignal signal)
    {
        if (actor == null || signal == null)
            return;
        // A hit on a player is remembered, so its death credits the other player (38a).
        if (signal.Kind == TriggerKind.MessageArrives && IsDamageMessage(signal.Name))
            NoteDamage(actor, signal.Other);
        SheetInstance sheet = SheetForActor(actor as GameObject);
        if (sheet != null && sheet.PushQueue != null)
            sheet.PushQueue.Enqueue(signal);
    }

    /// <summary>
    /// Wakes every live sheet with one signal — Flax's <c>RaisePushAll</c>. `when &lt;building&gt; is
    /// placed` is the first user: a placement is news for the whole scene (a HUD, a counter, a
    /// rival), not only for the clone that has just appeared, and the clone's own sheet is not
    /// even attached until it runs.
    /// </summary>
    public void RaisePushAll(PushSignal signal)
    {
        if (signal == null)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || sheet.PushQueue == null)
                continue;
            sheet.PushQueue.Enqueue(signal);
        }
    }

    public void Add(SheetInstance sheet)
    {
        // One shared variable store for the whole run (Flax Runtime.Variables): every sheet
        // reads the same globals and the same per-actor locals from here on.
        sheet.Variables = Variables;
        sheet.AnchorTime = Time;
        // Top-of-file `var`/`const` declarations (round 2 §12.1) initialise before any block
        // runs: vars land on this actor, consts on the shared globals.
        ApplyDeclarations(sheet, sheet.Program, includeVars: true);
        Sheets.Add(sheet);
        AttachColliderRelay(sheet);
        sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.Appears });
        sheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.SceneStart });
        // A scene that authors backlog rows shows the history it already has (62j, Flax's
        // scene-start OnBacklogChanged): the lines survive the scene change that brought us here.
        PaintBacklog(null, warnIfMissing: false);
    }

    public void Remove(SheetInstance sheet)
    {
        // A death or despawn ends the actor's buffs and puts every stat they touched back, so a
        // respawned actor does not start with a stim still running (38c). Its skill records go
        // too, without reverting a second time (39b).
        if (sheet != null)
        {
            ClearVehicle(sheet);
            LeaveVehicleFor(sheet.Actor);
            originalColors.Remove(sheet.Actor);
            wrecked.Remove(sheet.Actor);
            controlOf.Remove(sheet.Actor);
            buffs.Clear(sheet.Actor);
            skillEffects.Forget(sheet.Actor);
            // A destroyed caster must not stay in target-pick mode (38a).
            targeting.Forget(sheet.Actor);
            // Its dialogue goes with it: a respawned actor starts with no labels or speaker (62j).
            if (sheet.Actor != null)
                dialogueState.Forget(sheet.Actor);
        }
        // A destroyed wearer takes its applied affix records with it (its own variables are
        // gone); a destroyed item actor forgets its roll and hands back any worn stats.
        affixes.ForgetWearer(sheet.Actor);
        if (sheet.Actor != null)
        {
            bagItems.Remove(sheet.Actor);
            slotItems.Remove(sheet.Actor);
            lastAttacker.Remove(sheet.Actor);
            affixes.Forget(sheet.Variables, sheet.Actor);
            // A destroyed root is not part of the run any more, so a save cannot recreate it.
            spawnedRoots.Forget(sheet.Actor);
        }
        ForgetFightClaims(sheet);
        Sheets.Remove(sheet);
        // A removed actor must not stay selected or inside a control group, or a group recall
        // would order a body that no longer exists.
        ForgetSelection(sheet?.Actor);
    }

    public void Tick(double time)
    {
        double delta = time - lastTickTime;
        lastTickTime = time;
        Time = time;
        DeltaTime = delta > 0 ? delta : 0;
        UpdateAudio();
        // Sample movement tracks before anything polls this tick, so `me is moving`
        // reads this frame's displacement however rarely conditions ask.
        if (World != null)
            World.TickMoveTracks();
        // A `load game` that has a scene to reload applies its state only after that scene is up
        // (a Misty load finishes between frames), so the first thing a tick does is finish one.
        TickPendingLoad();
        var snapshot = new List<SheetInstance>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            if (Alive(Sheets[s]))
                snapshot.Add(Sheets[s]);
        }

        for (int s = 0; s < snapshot.Count; s++)
            EnsureBuilt(snapshot[s]);
        // A selection that moved on its own (a click, the keyboard) takes the focus from the
        // logical model, so the focus reads stay one answer (32a-2).
        TickUiFocus();

        for (int s = 0; s < snapshot.Count; s++)
        {
            var fired = snapshot[s].FiredThisTick;
            if (fired == null)
                continue;
            for (int i = 0; i < fired.Length; i++)
                fired[i] = false;
        }

        if (!sessionStarted)
        {
            sessionStarted = true;
            // Factory player keys, then the player's saved keys (62f): before the scene's own
            // `when game starts` blocks run, so a sheet's own `set Player1 ShootKey` still wins.
            ApplyStartupBindings(snapshot);
            for (int s = 0; s < snapshot.Count; s++)
                snapshot[s].PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.GameStart });
        }

        for (int s = 0; s < snapshot.Count; s++)
            ResumeWaits(snapshot[s]);

        for (int s = 0; s < snapshot.Count; s++)
            TickTyping(snapshot[s]);

        for (int s = 0; s < snapshot.Count; s++)
            TickAir(snapshot[s]);

        // Flight height (27c-4): a body whose sheet wrote `my altitude` is held at that height, and
        // an altitude back at 0 puts it down. Bodies that never wrote one are not touched, so jump and physics
        // keep their own Y. Before the pushes are drained, so a sheet sees the settled height.
        TickAltitude();

        // Fog of war (13.7e): the vision grid is recomputed and its reveal / hide / enter-fog edges
        // raised before the pushes are drained, so a sheet answers `when area becomes revealed` on
        // the frame the vision moved.
        TickFog();
        // Fog drawing (62g): the seen box goes on the ground as row quads, so a cell nobody has
        // seen is dark and one seen before is dimmer.
        TickFogDraw();

        // Panels (61b): the minimap draws last frame's settled fog and terrain, throttled — the
        // snapshot walks every cell, so it does not run each tick.
        TickMinimap(delta);
        // Floating damage numbers (38a): aged and painted into the authored label pool. Off until
        // a sheet sets `DamageNumbers`, so a scene that never asks pays one dictionary read.
        TickDamageNumbers(delta);
        // Tweens (33) and the self-test deadline (47) run on the same event clock.
        TickTweens(delta);

        // Player slots (13.7g): each `Player1` / `Player2` sheet actor is bound to its slot and
        // `Player<n> Score` is polled, so `when player 2 score changes` answers a direct write too.
        TickPlayers();
        // Level run (62f): the level name/number, the level clock and the accuracy, on the same
        // event clock. It also seeds the run on the first tick a sheet exists.
        TickLevels();

        Runner.Tick(this);
        PollChoiceKeys();
        TickCursorArt();
        // The RTS selection reads keys 1-0 (and, in 13.7a part B, the mouse) before the pushes are
        // drained, so a control group recall reaches `when selection changes` this same tick. The
        // minimap's click (61c) runs first, so a click on the panel never reaches them.
        // Inventory drag-and-drop (task 68) reads the same left click first: a press or drag on
        // the 2-D grid is used up before the selection layer can act on it.
        TickInventoryDrag();
        TickMinimapInput();
        // Target-pick mode (38a) reads the same click after the minimap, so a click that resolves
        // an aim is used up before the selection layer can act on it.
        TickAim(delta);
        TickSelection(delta);

        // The first-person look (62f) aims a player's own camera child before the rigs run, so a
        // flagged sheet owns the view and the follow / snap / free rigs keep quiet.
        TickFirstPersonCamera(delta);
        TickCamera(delta);
        // The free camera (60a) moves the scene camera after the follow and the shake, so the rig has
        // the last word while it is armed.
        // The camera peek (62f): a player in cover slides its eyes, not its body, before the rig
        // settles, so this frame's view uses this frame's slide.
        TickCoverCameras();
        TickFreeCamera(delta);
        // Selection feedback (Task 32 part B): boxes, the drag rectangle, the hover box and the
        // ground rings, drawn after the camera has settled so they land on this frame's units.
        TickSelectionOverlay();
        // The sight overlay (62f) is drawn on the same settled frame as the selection feedback, so
        // its rings and ray sit on this frame's positions. Off until a sheet writes `debug sight`.
        TickSightDebug();
        // The drawn cursor (62f): the resolved cursor's `Cursor_<Name>` actor follows the pointer,
        // stepped to its frame, on this settled frame like the overlays above.
        TickCursorArt();
        // RTS construction and production advance on the event clock and raise their edges before
        // the pushes are drained, so a sheet answers `when construction completes` / `when Barracks
        // finishes training Marine` on the frame it happened (13.7d). Only managers that exist are
        // ticked, so a scene with no RTS content allocates neither.
        if (constructionManager != null)
            constructionManager.Tick(this);
        if (productionManager != null)
            productionManager.Tick(this, time);
        if (researchManager != null)
            researchManager.Tick(this, time);
        // Paced `fall … speed <n>` pieces (Task 65.4) descend before the pushes are drained, so
        // `when me lands` answers on the tick the cell-below test first refuses.
        TickFalling(delta);
        TickPushes(delta);
        TickPlatforms(delta);
        TickAnimations(delta);
        TickAnimPlays(snapshot, delta);
        // Scaled like every other event clock, so `set time scale` pauses a reload too.
        cooldowns.Tick(delta);
        // Buffs (38c) expire on the same scaled clock and raise their ends before the drain, so
        // `when buff "stim" ends` runs on the tick the timer ran out.
        TickBuffs(delta);

        // Camera gate (optimization task 2): a sheet whose actor is off screen keeps its queued
        // pushes and skips polling until it comes back; the state is set once here so DrainPushes
        // and PollTriggers read the same answer this tick.
        UpdateCameraGate(snapshot);

        for (int s = 0; s < snapshot.Count; s++)
            DrainPushes(snapshot[s]);

        // After the sheets have moved this tick, so "sprinting while actually moving" is measured
        // from where the bodies ended up.
        TickStamina(delta);
        // Augs (62f): the energy pool, the cooldowns and the cloak's look, on the same event clock,
        // so a sheet needs no drain loop of its own.
        TickAugs(delta);
        // Playstyle (62f): the run's `clean` / `stealth` / `lethal` / `mixed` label, derived from the
        // sheet's own `LethalCount` and `StealthCount` and written only when it changes. Earlier than
        // the pushes, so a mission-end gate reads this tick's answer.
        TickPlaystyle();
        // Stealth (62f): the shared sighting, the zone levels and the shadow-narrowed sight, before
        // the pushes are drained so a sheet sees this tick's globals.
        TickStealth();
        // Security cameras (62f): the cone, the wall and the meter, on the same scaled clock, so a
        // sheet's `when CameraDetection becomes 100` reads this tick's number.
        TickSecurityCameras(delta);
        // Ducts (62f): the rail, the crawl lock and the stand refusal, after the bodies moved this
        // tick, so a clamp lands on the frame's own position.
        TickVents();
        // Stance (62f): the short body, the feet on the floor and the lowered eye, after the ducts
        // so a posture they hold this tick already has its body.
        TickStances();
        // Aim down sights (62f, FPS Phase 4): puts the field of view back for an aiming actor
        // whose `my Aiming` went false or was dropped without `stop aiming`, or that left the
        // scene, so the view is never left at the aimed width.
        TickAim();
        TickClimbs(delta);
        TickGrabs(delta);
        // Falling (62f): a body whose CharacterController carries it drops when nothing solid is
        // under it, so a ledge drops the player instead of leaving it in the air. It runs after the
        // moves that own a body's height — the climb, the duct and the grab — so it reads their
        // answer for this tick and stands down for the body they hold. The take-off arc above owns
        // a jump, and a flight height owns its own Y.
        TickFalls(delta);
        TickWander(delta);
        TickVehicle(delta);
        // The order layer's arrival half (13.7c-2), after the bodies moved this tick.
        TickOrderWalks(snapshot, delta);

        for (int s = 0; s < snapshot.Count; s++)
            PollTriggers(snapshot[s]);
        // Contact strength (66g): decays the table and writes my Contact / my ContactStrength.
        TickContacts(snapshot, delta);

        // Every body has run this tick, so a self-test case that is still Running is either
        // waiting for its own gate (SKIP next round) or stuck past the deadline (47).
        TickSelfTest();
    }

    private void EnsureBuilt(SheetInstance sheet)
    {
        if (sheet.Program == null)
            return;
        int count = sheet.Program.Events.Count;
        if (sheet.FiredThisTick != null && sheet.FiredThisTick.Length == count)
            return;
        sheet.FiredThisTick = new bool[count];
        sheet.LastFire = new double[count];
        sheet.Watch = new WatchState[count];
        sheet.ReloadSeen = new int[count];
        sheet.CooldownSeen = new int[count];
        sheet.ArrivalContacts = new HashSet<object>[count];
        sheet.ContactSets = new HashSet<object>[count];
        sheet.Triggers.Clear();
        for (int i = 0; i < count; i++)
        {
            TriggerDescriptor trigger = TriggerClassifier.Classify(sheet.Program.Events[i].Trigger);
            sheet.Triggers.Add(trigger);
            sheet.LastFire[i] = sheet.AnchorTime;
            sheet.Watch[i] = new WatchState();
            sheet.ArrivalContacts[i] = new HashSet<object>();
            sheet.ContactSets[i] = new HashSet<object>();
            WarnUnknownTrigger(sheet.Program.Events[i].Trigger, trigger);
        }
        WireSlotButtons(sheet);
        WireRowButtons(sheet);
        WireButtonTriggers(sheet);
        RegisterSelfTestCases(sheet);
    }

    private static bool Alive(SheetInstance sheet)
    {
        return sheet != null && sheet.Actor != null;
    }

    /// <summary>Applies a program's top-of-file declarations (round 2 §12.1) in file order,
    /// each value read once against this sheet: `const` writes the shared global (also on hot
    /// reload, via <see cref="SwapSheetProgram"/> — `includeVars: false` there, so live
    /// `var` state is never reset by an edit); `var` writes this actor's local.</summary>
    private void ApplyDeclarations(SheetInstance sheet, ProgramFile program, bool includeVars)
    {
        if (sheet == null || program == null || program.Declarations == null || sheet.Variables == null)
            return;
        var context = new EventContext { Me = sheet.Actor, Sheet = sheet, Runtime = this };
        foreach (Declaration declaration in program.Declarations)
        {
            if (declaration.IsConst)
                sheet.Variables.SetGlobal(
                    DataTable.ResolveGlobalWriteName(sheet.Variables, declaration.Name),
                    context.Evaluate(declaration.Value));
            else if (includeVars && sheet.Actor != null)
                sheet.Variables.SetLocal(sheet.Actor, declaration.Name,
                    context.Evaluate(declaration.Value));
        }
    }

    public void SwapSheetProgram(SheetInstance sheet, ProgramFile program)
    {
        sheet.Program = program;
        ApplyDeclarations(sheet, program, includeVars: false);
        int count = program.Events.Count;
        sheet.FiredThisTick = new bool[count];
        sheet.LastFire = new double[count];
        sheet.Watch = new WatchState[count];
        sheet.ReloadSeen = new int[count];
        sheet.CooldownSeen = new int[count];
        sheet.ArrivalContacts = new HashSet<object>[count];
        sheet.ContactSets = new HashSet<object>[count];
        sheet.Triggers.Clear();
        for (int i = 0; i < count; i++)
        {
            TriggerDescriptor trigger = TriggerClassifier.Classify(program.Events[i].Trigger);
            sheet.Triggers.Add(trigger);
            sheet.LastFire[i] = Time;
            sheet.Watch[i] = new WatchState();
            sheet.ArrivalContacts[i] = new HashSet<object>();
            sheet.ContactSets[i] = new HashSet<object>();
            WarnUnknownTrigger(program.Events[i].Trigger, trigger);
        }
        WireSlotButtons(sheet);
        WireRowButtons(sheet);
        WireButtonTriggers(sheet);
    }

    private void WarnUnknownTrigger(List<Token> trigger, TriggerDescriptor descriptor)
    {
        if (descriptor.Kind != TriggerKind.Unknown)
            return;
        string word = trigger.Count > 0 ? trigger[0].Text : "?";
        if (warnedTriggers.Add(word))
            Debug.Log("EventRuntime: trigger not supported yet: " + word);
    }

    private void ResumeWaits(SheetInstance sheet)
    {
        for (int i = sheet.Waiting.Count - 1; i >= 0; i--)
        {
            PendingRun run = sheet.Waiting[i];
            if (run.ResumeAt > Time)
                continue;
            sheet.Waiting.RemoveAt(i);
            var context = new EventContext
            {
                Me = sheet.Actor,
                Other = null,
                Runtime = this,
                Sheet = sheet,
                Scratch = run.Scratch,
            };
            // A wait taken inside a `repeat` resumes through its frame chain (Task 65.2):
            // finish the pass, keep looping, then continue the enclosing body.
            if (run.Repeats != null && run.Repeats.Count > 0)
                ResumeRepeatChain(sheet, run, context);
            else
                RunBody(sheet, run.EventIndex, run.Body, run.LineIndex, run.Gate, run.ConditionGate, context);
        }
    }

    /// <summary>`push … for <n> seconds`: one entry per shoved target, re-applied every tick so a
    /// knockback lasts long enough to see (Flax's <c>OngoingPush</c>). The direction is kept as the
    /// written word and read in the target's frame each tick, so a shove follows the body as it
    /// turns, exactly as Flax's `DirectionOf(target, dir)` does.</summary>
    private class OngoingPush
    {
        public GameObject Target;
        public string Dir;
        public double Strength;
        public double Remaining;
    }

    private readonly List<OngoingPush> pushes = new List<OngoingPush>();

    /// <summary>`push` strength when the word gives none — Flax's 5 cm/s, a nudge rather than a
    /// throw; real sheets pass a number (usually `my knockback`).</summary>
    private const double PushDefaultStrength = 0.05;

    /// <summary>Flax's pace and stamina numbers (<c>Runtime/Sprint.cs</c>): a sprint multiplies
    /// every `move` by `my SprintSpeed` (default 2, never below 1) and is paid for out of
    /// `my Stamina`, drained while the body actually moves and refilled otherwise.</summary>
    private const double SprintDefaultSpeed = 2.0;
    private const double SprintMinSpeed = 1.0;
    private const double SprintDefaultStamina = 100.0;
    private const double SprintDrainPerSecond = 50.0;
    private const double SprintRegenPerSecond = 16.0;
    private const double SprintMovedEpsilon = 0.01;

    /// <summary>How much of the authored pace a crouched actor may use (Flax
    /// <c>Stance.CrouchSpeedFactor</c>).</summary>
    private const double CrouchSpeedFactor = 0.5;

    private void DrainPushes(SheetInstance sheet)
    {
        // A hidden actor's sheet keeps its queued pushes but runs no triggers while inactive
        // (Task 32a-1): they fire on reveal instead of being spent unseen.
        if (sheet.Actor != null && !sheet.Actor.activeInHierarchy)
        {
            foreach (PushSignal held in sheet.PushQueue)
                if (held.Kind == TriggerKind.Equipped || held.Kind == TriggerKind.Unequipped ||
                    held.Kind == TriggerKind.Dropped)
                    Debug.Log("EventManager: equip edge " + held.Kind + " held on sheet \"" + sheet.Source +
                              "\" (actor inactive in hierarchy)");
            return;
        }
        // A camera-gated sheet keeps its queued pushes, like a hidden actor (optimization task 2).
        if (sheet.CameraGated)
            return;
        int pending = sheet.PushQueue.Count;
        for (int k = 0; k < pending; k++)
        {
            PushSignal signal = sheet.PushQueue.Dequeue();
            bool equipEdge = signal.Kind == TriggerKind.Equipped || signal.Kind == TriggerKind.Unequipped ||
                             signal.Kind == TriggerKind.Dropped;
            bool fired = false;
            for (int i = 0; i < sheet.Triggers.Count; i++)
            {
                if (sheet.FiredThisTick[i])
                    continue;
                if (Matches(sheet, sheet.Triggers[i], signal))
                {
                    RunEvent(sheet, i, signal);
                    fired = true;
                }
            }
            if (equipEdge)
                Debug.Log("EventManager: equip edge " + signal.Kind + " on sheet \"" + sheet.Source +
                          "\" " + (fired ? "fired" : "matched nothing"));
        }
    }

    private static bool TryParseColor(string text, out Color color)
    {
        color = new Color(1f, 1f, 1f, 1f);
        if (string.IsNullOrWhiteSpace(text))
            return false;
        string[] parts = text.Trim().Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || parts.Length > 4)
            return false;
        float r, g, b, a = 1f;
        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out r))
            return false;
        if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out g))
            return false;
        if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out b))
            return false;
        if (parts.Length == 4 && !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out a))
            return false;
        color = new Color(r, g, b, a);
        return true;
    }

    private static void SetTextOnLabel(GameObject go, string text, bool reveal)
    {
        Text label = go.GetComponent<Text>();
        if (label == null)
            label = go.GetComponentInChildren<Text>();
        if (label == null)
            return;
        if (reveal)
        {
            if (!go.activeSelf)
                go.SetActive(true);
            label.enabled = true;
        }
        label.text = text ?? "";
    }

    private static GameObject FindGameText(EventContext context)
    {
        GameObject go = GameObject.Find("GameText");
        if (go != null && go.GetComponent<Text>() != null)
            return go;
        if (context.Me != null && context.Me.GetComponent<Text>() != null)
            return context.Me;
        return null;
    }

    /// <summary>`move forward/back/left/right` read in the actor's own frame: forward is the
    /// flattened transform forward, so a body turned by `turn` or in the editor walks where its
    /// nose points. Up/down and other words keep the world axis of <see cref="DirVector"/>.</summary>
    private static Vector3 ActorDir(GameObject go, string dir)
    {
        Vector3 facing = go != null ? go.transform.forward : Vector3.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude < 1e-8f)
            return DirVector(dir);
        facing = facing.normalized;
        Vector3 right = new Vector3(facing.z, 0f, -facing.x);
        switch (dir)
        {
            case "forward": return facing;
            case "back":
            case "backward": return -facing;
            case "left": return -right;
            case "right": return right;
            default: return DirVector(dir);
        }
    }

    private static Vector3 DirVector(string dir)
    {
        switch (dir)
        {
            case "back":
            case "backward": return new Vector3(0, 0, -1);
            case "left": return new Vector3(-1, 0, 0);
            case "right": return new Vector3(1, 0, 0);
            default: return new Vector3(0, 0, 1);
        }
    }

    private static double ApplyOp(char op, double left, double right)
    {
        switch (op)
        {
            case '+': return left + right;
            case '-': return left - right;
            case '*': return left * right;
            case '/': return right == 0 ? 0 : left / right;
            default: return left;
        }
    }
}
