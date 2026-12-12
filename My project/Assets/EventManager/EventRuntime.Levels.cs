using System;
using Game;
using Misty;

/// <summary>
/// The runtime half of level progression and run statistics (62f port of Flax
/// <c>Runtime/Levels.cs</c>). The rules live in <see cref="Levels"/>; this partial gives it a store,
/// starts it when the first scene begins and feeds it the three counting moments: a landed hit, a
/// death and a player's own bullet.
///
/// <b>Where the globals live:</b> the engine keeps globals per sheet, so the first live sheet's store
/// stands in for Flax's one shared table. Every level global is copied into each live sheet after a
/// change, so `kills total` reads the same number on the acting unit's sheet as on a HUD's sheet.
/// </summary>
public partial class EventRuntime
{
    private readonly Levels levels = new Levels();

    /// <summary>The level rules and their last state, for a save, a test or a HUD.</summary>
    public Levels Levels { get { return levels; } }

    /// <summary>The level globals, in one list so they can be copied to every sheet.</summary>
    private static readonly string[] LevelGlobals =
    {
        Levels.NameVariable,
        Levels.NumberVariable,
        Levels.KillsTotalVariable,
        Levels.ShotsVariable,
        Levels.HitsVariable,
        Levels.AccuracyVariable,
        Levels.TimeElapsedVariable,
    };

    /// <summary>The store level globals are written to — the first live sheet's store.</summary>
    private EventVariables LevelStore { get { return sheetsControllerVariables; } }

    /// <summary>
    /// After any write, copies the level globals to every live sheet, so a read on any sheet answers
    /// the value the run is on rather than the zero its own store started with.
    /// </summary>
    private void LevelsChanged()
    {
        EventVariables from = LevelStore;
        if (from == null)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || !Alive(sheet) || sheet.Variables == null ||
                ReferenceEquals(sheet.Variables, from))
                continue;
            for (int g = 0; g < LevelGlobals.Length; g++)
            {
                string name = LevelGlobals[g];
                if (from.HasGlobal(name))
                    sheet.Variables.SetGlobal(name, from.GetGlobal(name));
            }
        }
    }

    /// <summary>
    /// The level tick: starts the run on the first tick a sheet exists (whether the scene name comes
    /// from the EventManager or is empty), then refreshes the level clock and the accuracy.
    /// </summary>
    private void TickLevels()
    {
        EventVariables store = LevelStore;
        if (store == null)
            return;
        if (!levels.Started)
            levels.Start(SceneName ?? "", store, Time);
        levels.Tick(Time, store);
        LevelsChanged();
    }

    /// <summary>
    /// One landed hit on an actor that has an enemy type — the numerator of `accuracy`. A hit on
    /// something with no type (a crate, a wall) is not a shot at an enemy and is not counted.
    /// </summary>
    internal void NoteLevelHit(object victim)
    {
        EventVariables store = LevelStore;
        if (store == null)
            return;
        if (string.IsNullOrEmpty(EnemyTypes.TypeOf(store, victim)))
            return;
        levels.CountHit(store);
        LevelsChanged();
    }

    /// <summary>One death of an actor with an enemy type — `Kills <type>` and `Kills Total`.</summary>
    internal void NoteLevelKill(object victim)
    {
        EventVariables store = LevelStore;
        if (store == null)
            return;
        string type = EnemyTypes.TypeOf(store, victim);
        if (string.IsNullOrEmpty(type))
            return;
        string canonical = EnemyTypes.CanonicalFor(store, type) ?? type;
        levels.CountKill(canonical, 1, store);
        // The victim's own `add 1 to kills my Type` line is this same death, so it must not count
        // a second time; the record is what tells the two apart (see AbsorbsAuthoredKill).
        levels.NoteAutoKill(victim, canonical);
        LevelsChanged();
    }

    /// <summary>
    /// One <c>spawn Bullet</c> on a player's own sheet — the denominator of `accuracy`. An enemy
    /// sheet shooting does not count, as in Flax.
    /// </summary>
    internal void NoteLevelShot(SheetInstance sheet)
    {
        EventVariables store = LevelStore;
        if (store == null || sheet == null)
            return;
        if (!Players.IsPlayerActorName(sheet.ActorName))
            return;
        levels.CountShot(store);
        LevelsChanged();
    }

    /// <summary>
    /// <c>add 1 to kills &lt;type&gt;</c>: one kill for that enemy type and for `Kills Total`. The
    /// type may be written or read from the actor (<c>my Type</c>), so one enemy sheet serves every
    /// type. A line with no type warns once instead of counting a nameless kill.
    /// </summary>
    internal void ExecuteAddKill(EventContext context, AddKillNode node)
    {
        EventVariables store = LevelStore;
        if (store == null)
            return;
        string type = node.TypeVariable.Length > 0
            ? context.ReadMy(node.TypeVariable).AsText()
            : node.EnemyType;
        if (string.IsNullOrEmpty(type))
        {
            if (warnedActions.Add("add-kill-type"))
                Debug.Log("EventRuntime: `add ... to kills my Type` needs `enemy type <name>` to have run first — nothing was counted.");
            return;
        }
        string canonical = EnemyTypes.CanonicalFor(store, type) ?? type;
        double amount = ValueEvaluator.Evaluate(node.Amount, context.Resolve).AsNumber();
        // `add 1 to kills my Type` on a death the runtime already counted is that same kill: the
        // death counts once, whichever place reports it first.
        if (levels.AbsorbsAuthoredKill(context.Me, canonical, amount))
            return;
        levels.CountKill(canonical, amount, store);
        LevelsChanged();
    }

    /// <summary>
    /// <c>set level to &lt;n&gt;</c>: records the run's level without loading a scene. The name is
    /// blank unless the number is inside a level order, which this engine cannot read — pair the
    /// line with `load scene` when the sheet should travel.
    /// </summary>
    internal void ExecuteSetLevel(EventContext context, ActionSpec spec)
    {
        EventVariables store = LevelStore;
        if (store == null)
            return;
        double number = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.Number;
        levels.SetNumber(number, store);
        LevelsChanged();
    }
}
