using System;
using System.Collections.Generic;
using Game;

/// <summary>
/// Typed enemy definitions (port of Flax <c>Runtime/EnemyTypes.cs</c>, Task 16 Part D / 13.7f).
///
/// A type is a bundle of base stats. <c>enemy type "Zombie"</c> copies them onto the acting
/// enemy's own variables, so the rest of its sheet reads <c>my Speed</c>,
/// <c>my SightDistance</c>, <c>my Health</c>, <c>my Weapon</c>, <c>my Hostile</c> and
/// <c>my ExplosionDeath</c> instead of hard-coded numbers. It also records <c>my Type</c>, which
/// <c>my type is Zombie</c> and <c>when all enemies dead</c> read.
///
/// The stats stay data: a global variable named <c>&lt;Type&gt; &lt;Stat&gt;</c> — for example
/// <c>Zombie Health</c>, set in <c>EnemyTypes.events</c> — overrides the built-in TK4 values, and
/// a type that exists only as such variables is a valid type.
///
/// This is what makes an enemy state machine data-driven: <c>chase</c> walks at <c>my Speed</c>,
/// <c>suspicious</c> checks <c>my SightDistance</c>, <c>dead</c> reads <c>my Health</c>, and
/// <c>Hostile</c> is the flag the right-click rule and <c>when all enemies dead</c> want.
/// </summary>
public static class EnemyTypes
{
    /// <summary>The variable naming the enemy's type (`my Type`).</summary>
    public const string TypeStat = "Type";

    /// <summary>Both spellings a sheet may read for its own type: the verb stores `Type`, and a
    /// sheet compares with `my type` (62c).</summary>
    private static readonly string[] TypeNames = { TypeStat, "type" };

    /// <summary>
    /// The type this actor was given by `enemy type`, or "" when it never got one. Read by
    /// `my type is <name>` (62c); both spellings are checked, so a sheet's own `set my type` and
    /// the verb's `my Type` answer the same condition.
    /// </summary>
    public static string TypeOf(EventVariables variables, object actor)
    {
        if (variables == null || actor == null)
            return "";
        foreach (string name in TypeNames)
        {
            if (!variables.HasLocal(actor, name))
                continue;
            string text = variables.GetLocal(actor, name).AsText();
            if (!string.IsNullOrEmpty(text))
                return text;
        }
        return "";
    }

    /// <summary>Every stat <c>enemy type</c> writes, in a stable order.</summary>
    public static readonly string[] StatNames =
    {
        "Speed", "SightDistance", "Health", "Weapon", "Hostile", "ExplosionDeath",
        // The level a loot drop rolls at (`my Level`).
        "Level",
    };

    /// <summary>One built-in type: TK4's base stats, before any data file overrides them.</summary>
    private sealed class Definition
    {
        public double Speed;
        public double SightDistance;
        public double Health;
        public string Weapon = "";
        public bool Hostile;
        public bool ExplosionDeath;
        /// <summary>The level a loot drop rolls at; 1 when a type never says.</summary>
        public double Level = 1;

        public bool TryGet(string stat, out ValueBox value)
        {
            switch (stat)
            {
                case "Speed": value = ValueBox.OfNumber(Speed); return true;
                case "SightDistance": value = ValueBox.OfNumber(SightDistance); return true;
                case "Health": value = ValueBox.OfNumber(Health); return true;
                case "Weapon": value = ValueBox.OfText(Weapon); return true;
                case "Hostile": value = ValueBox.OfBoolean(Hostile); return true;
                case "ExplosionDeath": value = ValueBox.OfBoolean(ExplosionDeath); return true;
                case "Level": value = ValueBox.OfNumber(Level); return true;
                default: value = new ValueBox(); return false;
            }
        }
    }

    /// <summary>
    /// The built-in fallbacks, in the port's metres (Flax's own defaults are the same numbers in
    /// centimetres, so a ported data file's speeds read 100× smaller here).
    /// </summary>
    private static readonly Dictionary<string, Definition> Builtins =
        new Dictionary<string, Definition>(StringComparer.OrdinalIgnoreCase)
        {
            {
                "Zombie", new Definition
                {
                    Speed = 0.6, SightDistance = 2, Health = 50,
                    Weapon = "Claws", Hostile = true, ExplosionDeath = false,
                }
            },
            {
                "Turret", new Definition
                {
                    Speed = 0, SightDistance = 1.5, Health = 100,
                    Weapon = "Cannon", Hostile = true, ExplosionDeath = true,
                }
            },
        };

    /// <summary>
    /// Stats authored in a data file (<c>EnemyTypes.events</c>), keyed by type then stat. Read at
    /// load time so a type's numbers exist before any actor's `me appears` runs — a data sheet
    /// attached to the Game actor would otherwise race the enemies' own sheets.
    /// </summary>
    private static readonly DataTable Table = new DataTable("EnemyTypes", StatNames);

    /// <summary>
    /// Reads <c>&lt;Type&gt; &lt;Stat&gt;</c> assignments out of a data file, e.g.
    /// <c>when game starts</c> → <c>set Zombie SightDistance to 2</c>. Called once per load/reload
    /// by the bridge; pass null to forget the previous table.
    /// </summary>
    public static void LoadData(ProgramFile file)
    {
        Table.LoadData(file);
    }

    /// <summary>
    /// Every type name that exists right now — the built-in fallbacks plus everything the data
    /// file defines — sorted, for warning messages. Adding a type to <c>EnemyTypes.events</c>
    /// therefore names it in the "I don't know that type" help too.
    /// </summary>
    public static string KnownTypeNames()
    {
        List<string> names = AllTypeNames();
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join(", ", names);
    }

    /// <summary>Every type name that exists right now, unsorted.</summary>
    public static List<string> AllTypeNames()
    {
        return Table.MergeWith(Builtins.Keys);
    }

    /// <summary>
    /// The type an actor name refers to — the exact name, or the longest known type name the name
    /// starts with, ending on a word boundary. That is what makes `enemy type my name` work for
    /// clones: a spawned "Pistolboy 2" or "Pistolboy(Clone)" is a Pistolboy, while "Pistolboys"
    /// and "Zombies" are not. Null when nothing matches.
    /// </summary>
    public static string TypeForActorName(EventVariables variables, string actorName)
    {
        if (string.IsNullOrWhiteSpace(actorName))
            return null;
        string exact = CanonicalFor(variables, actorName.Trim());
        if (exact != null)
            return exact;
        string trimmed = actorName.Trim();
        string best = null;
        foreach (string name in AllTypeNames())
        {
            if (trimmed.Length <= name.Length ||
                string.Compare(trimmed, 0, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0)
                continue;
            char next = trimmed[name.Length];
            if (char.IsLetterOrDigit(next))
                continue; // "Pistolboys" is not a Pistolboy
            if (best == null || name.Length > best.Length)
                best = name;
        }
        return best;
    }

    /// <summary>
    /// The spelling to store in <c>my Type</c>, or null when nothing defines that type. A built-in
    /// name wins (any casing); otherwise the type must have at least one
    /// <c>&lt;Type&gt; &lt;Stat&gt;</c> global.
    /// </summary>
    public static string CanonicalFor(EventVariables variables, string typeName)
    {
        if (string.IsNullOrEmpty(typeName))
            return null;
        foreach (var pair in Builtins)
            if (string.Equals(pair.Key, typeName, StringComparison.OrdinalIgnoreCase))
                return pair.Key;
        return Table.CanonicalFor(variables, typeName);
    }

    /// <summary>
    /// Applies the named type to the acting enemy, writing each stat as one of its own variables.
    /// An actor name that starts with a known type ("Pistolboy 2") is read as that type, which is
    /// what `enemy type my name` does on a clone. Returns false (and writes nothing) when the type
    /// is unknown.
    /// </summary>
    public static bool Apply(EventContext context, string typeName)
    {
        EventVariables variables = context != null && context.Sheet != null ? context.Sheet.Variables : null;
        if (variables == null)
            return false;
        string canonical = CanonicalFor(variables, typeName) ?? TypeForActorName(variables, typeName);
        if (canonical == null)
            return false;
        foreach (string stat in StatNames)
        {
            if (!TryStat(variables, canonical, stat, out ValueBox value))
                continue;
            context.Write(new VariableValue { Owner = "my", Name = stat }, value);
        }
        context.Write(new VariableValue { Owner = "my", Name = TypeStat }, ValueBox.OfText(canonical));
        return true;
    }

    /// <summary>
    /// One stat: the data file's or a live global's value when either exists, otherwise the
    /// built-in value. Public because it is the seam a headless test can drive without a scene.
    /// </summary>
    public static bool TryStat(EventVariables variables, string typeName, string stat, out ValueBox value)
    {
        if (Table.TryRead(variables, typeName, stat, out value))
            return true;
        if (Builtins.TryGetValue(typeName ?? "", out Definition definition))
            return definition.TryGet(stat, out value);
        value = new ValueBox();
        return false;
    }
}
