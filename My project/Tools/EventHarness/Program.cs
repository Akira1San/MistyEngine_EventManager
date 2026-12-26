// EventHarness — the headless checks for the event language and its RTS systems.
// Run from the repo root:  dotnet run --project "My project/Tools/EventHarness/EventHarness.csproj"
// Every line prints `ok` or `FAIL`, and the last line prints `ALL OK` only when every check passed.
// It compiles the same sources the editor does (Assets/**/*.cs plus the generated MistyEngine.cs),
// so a missing check here means the code did not compile, not that the run was skipped.
using System;
using System.Collections.Generic;
using System.IO;
using Game;

public static class Program
{
    private static int failures;

    public static int Main()
    {
        var vars = new EventVariables();
        var unit = new object();

        // ---- HealthManager: clamping ----
        Check("Max Health is a stat", HealthManager.TryStat("Max Health", out string canon) && canon == "MaxHealth");
        Check("hp is Health", HealthManager.TryStat("hp", out string hp) && hp == "Health");
        Check("DamageTaken is not a stat", !HealthManager.IsStat("DamageTaken"));

        vars.SetLocal(unit, "MaxHealth", ValueBox.OfNumber(60));
        vars.SetLocal(unit, "Health", ValueBox.OfNumber(50));
        HealthManager.Set(vars, unit, "Health", 200);
        Check("set Health clamps to MaxHealth", HealthManager.Read(vars, unit, "Health") == 60);

        HealthManager.Set(vars, unit, "Health", -5);
        Check("set Health never goes below 0", HealthManager.Read(vars, unit, "Health") == 0);

        vars.SetLocal(unit, "Health", ValueBox.OfNumber(55));
        HealthManager.Set(vars, unit, "MaxHealth", 30);
        Check("lowering MaxHealth pulls Health down", HealthManager.Read(vars, unit, "Health") == 30);
        Check("MaxHealth itself is stored", HealthManager.Read(vars, unit, "MaxHealth") == 30);

        HealthManager.Add(vars, unit, "Health", 10);
        Check("heal is clamped at MaxHealth", HealthManager.Read(vars, unit, "Health") == 30);

        vars.SetLocal(unit, "Armor", ValueBox.OfNumber(2));
        vars.SetLocal(unit, "Shield", ValueBox.OfNumber(5));
        vars.SetLocal(unit, "Health", ValueBox.OfNumber(40));
        vars.SetLocal(unit, "MaxHealth", ValueBox.OfNumber(40));
        DamageResult hit = HealthManager.Damage(vars, unit, 10);
        Check("armor then shield then health", hit.Mitigated == 8 && hit.AbsorbedByShield == 5 && hit.HealthLost == 3);
        Check("health after the hit", HealthManager.Read(vars, unit, "Health") == 37);
        Check("shield after the hit", HealthManager.Read(vars, unit, "Shield") == 0);

        // `set Health to 0` / `add -n to Health` must answer the same death edge a `damage` hit
        // does, so `when <building> is destroyed` fires however the health was lost (62b).
        Check("the death edge is health going from above 0 to 0",
            HealthManager.TookLastPoint(10, 0) && !HealthManager.TookLastPoint(10, 1) &&
            !HealthManager.TookLastPoint(0, 0) && !HealthManager.TookLastPoint(0, -3));
        var killed = new object();
        vars.SetLocal(killed, "MaxHealth", ValueBox.OfNumber(20));
        vars.SetLocal(killed, "Health", ValueBox.OfNumber(20));
        Check("set Health to 0 reports the death",
            HealthManager.Set(vars, killed, "Health", 0) && HealthManager.Read(vars, killed, "Health") == 0);
        Check("a second set Health to 0 is not a new death", !HealthManager.Set(vars, killed, "Health", 0));
        vars.SetLocal(killed, "Health", ValueBox.OfNumber(20));
        Check("add -20 to Health reports the death",
            HealthManager.Add(vars, killed, "Health", -20) && HealthManager.Read(vars, killed, "Health") == 0);
        vars.SetLocal(killed, "Health", ValueBox.OfNumber(20));
        Check("a write that leaves health above 0 is not a death",
            !HealthManager.Set(vars, killed, "Health", 5) && !HealthManager.Add(vars, killed, "Health", 5));
        Check("lowering MaxHealth onto 0 is a death",
            HealthManager.Set(vars, killed, "MaxHealth", 0));

        var bare = new object();
        HealthManager.Set(vars, bare, "Health", 200);
        Check("no MaxHealth keeps the plain write", HealthManager.Read(vars, bare, "Health") == 200);

        // ---- Players: the words and the counters ----
        Check("variable name", Players.VariableName(1, "Score") == "Player1 Score");
        Check("join Player1 + Score", Players.TryReadVariableName("Player1", "Score", out string joined) && joined == "Player1 Score");
        Check("Player1 + Jump stays two words", !Players.TryReadVariableName("Player1", "Jump", out _));
        Check("run-together Player1Score", Players.TryReadVariableName("Player1Score", out string run) && run == "Player1 Score");
        Check("Player2Kills", Players.TryReadVariableName("Player2Kills", out string run2) && run2 == "Player2 Kills");
        Check("a score word alone is not a player variable", !Players.TryReadVariableName("Score1", out _));
        Check("player 1 reads as 1", Players.TryReadNumber("player 1", out int one) && one == 1);
        Check("Player2 reads as 2", Players.TryReadNumber("Player2", out int two) && two == 2);
        Check("Player3 is out of range", !Players.TryReadNumber("Player3", out _));
        Check("a bare Player is any player", !Players.TryReadNumber("Player", out _) && Players.IsPlayerActorName("Player"));
        Check("Player1 is a player actor", Players.IsPlayerActorName("Player1"));
        Check("nearest player", Players.IsNearestReference("nearest player"));
        Check("all players", Players.IsAllReference("all players"));
        string[] twoWords = { "player", "2" };
        Check("player 2 reference spends two words",
            Players.TryReadReference(twoWords, 0, out int refTwo, out int refUsed) && refTwo == 2 && refUsed == 2);

        Players.Write(vars, 1, "Score", 5);
        Check("Player1 Score reads back", Players.Read(vars, 1, "Score") == 5);
        Check("Player1 Score is a real global", vars.GetGlobal("Player1 Score").AsNumber() == 5);
        Players.Write(vars, 1, "Bogus", 9);
        Check("Write ignores a field that is not a counter", !vars.HasGlobal("Player1 Bogus"));
        Check("Player2 has no score yet", Players.Read(vars, 2, "Score") == 0);

        // ---- Parser: `Player1 Score` and `Health` reach the AST as one name ----
        SetNode set = FirstSet(@"when scene starts
  set Player1 Score to 5");
        Check("set Player1 Score parses as one variable", set != null && set.Target.Name == "Player1 Score");

        SetNode kills = FirstSet(@"when scene starts
  set Player2 Kills to 2");
        Check("set Player2 Kills parses as one variable", kills != null && kills.Target.Name == "Player2 Kills");

        SetNode health = FirstSet(@"when scene starts
  set Health to 200");
        Check("set Health is the actor's own stat", health != null && health.Target.Name == "Health");

        SetNode max = FirstSet(@"when scene starts
  set Max Health to 30");
        Check("set Max Health joins the stat", max != null && max.Target.Name == "Max Health");

        List<BodyLineNode> body = Body(@"when scene starts
  if Player1 Score is higher than 3
  me can attack air");
        ConditionNode score = Conditions.Parse(body[0].Words);
        Check("Player1 Score in a condition",
            score.Kind == ConditionKind.Higher && score.Target.Name == "Player1 Score");
        Check("the attack gate still parses", Conditions.Parse(body[1].Words).Kind == ConditionKind.CanAttack);

        // ---- `me sees` (port-added for the 57 state machine; Flax had only the trigger) ----
        ConditionNode seesBare = Conditions.Parse(Cond("me sees Player"));
        Check("me sees Player parses", seesBare.Kind == ConditionKind.Sees && seesBare.Thing == "Player" &&
                                      !seesBare.Negated && !seesBare.HasDistance);
        ConditionNode seesBy = Conditions.Parse(Cond("me sees Player by 8"));
        Check("me sees Player by 8 reads the distance", seesBy.Kind == ConditionKind.Sees && seesBy.HasDistance);
        ConditionNode seesVar = Conditions.Parse(Cond("me sees Player by my SightDistance"));
        Check("me sees reads a variable distance",
            seesVar.Kind == ConditionKind.Sees && seesVar.HasDistance && seesVar.Right != null);
        Check("me does not see Player negates",
            Conditions.Parse(Cond("me does not see Player")).Kind == ConditionKind.Sees &&
            Conditions.Parse(Cond("me does not see Player")).Negated);
        Check("a real comparison is not the sight test",
            Conditions.Parse(Cond("my SightDistance is higher than 3")).Kind == ConditionKind.Higher);
        Check("with no actor the sight test is false",
            !Conditions.Evaluate(seesBare,
                new EventContext { Runtime = new EventRuntime(new NullEventWorld()), Me = null, Sheet = null }));

        // ---- 16: Sight FOV for `sees` and a live `by my X` on distance triggers ----
        Check("a missing SightFOV is the full circle, and the constant says 360",
            SightCone.DefaultFieldOfView == 360.0 && SightCone.Variable == "SightFOV" &&
            SightCone.InFieldOfView(0, 5, 0, 1, SightCone.DefaultFieldOfView) &&
            SightCone.InFieldOfView(0, -5, 0, 1, 360));
        Check("a 180 degree SightFOV sees in front and at the sides, not behind",
            SightCone.InFieldOfView(0, 3, 0, 1, 180) && SightCone.InFieldOfView(3, 0, 0, 1, 180) &&
            SightCone.InFieldOfView(-3, 0, 0, 1, 180) && !SightCone.InFieldOfView(0, -3, 0, 1, 180));
        Check("the cone edge counts as inside, and a narrower cone is narrower",
            SightCone.InFieldOfView(1, 1, 0, 1, 90) && !SightCone.InFieldOfView(1, 1, 0, 1, 80));
        Check("the angle follows the forward vector",
            SightCone.InFieldOfView(0, -3, 0, -1, 90) && !SightCone.InFieldOfView(0, 3, 0, -1, 90));
        Check("a zero SightFOV or a zero forward sees only its own spot",
            SightCone.InFieldOfView(0, 0, 0, 1, 0) && !SightCone.InFieldOfView(0, 2, 0, 1, 0) &&
            SightCone.InFieldOfView(0, 0, 0, 0, 90) && !SightCone.InFieldOfView(0, 2, 0, 0, 90));
        Check("an absurd SightFOV clamps instead of wrapping",
            SightCone.InFieldOfView(0, -2, 0, 1, 720) && !SightCone.InFieldOfView(0, 2, 0, 1, -90));

        TriggerDescriptor seesVarTrigger = TriggerClassifier.Classify(Triggers("me sees Player by my SightDistance"));
        Check("when me sees ... by my SightDistance stores the live variable",
            seesVarTrigger.Kind == TriggerKind.Sees && seesVarTrigger.HasDistance &&
            seesVarTrigger.DistanceOwner == "my" && seesVarTrigger.DistanceName == "SightDistance");
        TriggerDescriptor stopsVarTrigger = TriggerClassifier.Classify(Triggers("me stops seeing Player by my SightDistance"));
        Check("when me stops seeing ... by my SightDistance stores the live variable",
            stopsVarTrigger.Kind == TriggerKind.StopsSeeing && stopsVarTrigger.HasDistance &&
            stopsVarTrigger.DistanceOwner == "my" && stopsVarTrigger.DistanceName == "SightDistance");
        // ---- GTA2 gameplay trigger upgrade: exit edges for touch, overlap and near ----
        TriggerDescriptor stopTouchTrigger = TriggerClassifier.Classify(Triggers("me stops touching Garage"));
        Check("when me stops touching <thing> classifies",
            stopTouchTrigger.Kind == TriggerKind.StopsTouching && stopTouchTrigger.RequireName == "Garage" &&
            !stopTouchTrigger.RequireWall && !stopTouchTrigger.HasDistance);
        TriggerDescriptor stopTouchReach = TriggerClassifier.Classify(Triggers("me stops touching Garage by 2"));
        Check("when me stops touching ... by <d> keeps the reach",
            stopTouchReach.Kind == TriggerKind.StopsTouching && stopTouchReach.RequireName == "Garage" &&
            stopTouchReach.HasDistance && Math.Abs(stopTouchReach.Distance - 2) < 1e-9);
        TriggerDescriptor stopTouchWall = TriggerClassifier.Classify(Triggers("me stops touching wall"));
        Check("when me stops touching wall classifies",
            stopTouchWall.Kind == TriggerKind.StopsTouching && stopTouchWall.RequireWall && !stopTouchWall.HasDistance);
        TriggerDescriptor stopTouchWallReach = TriggerClassifier.Classify(Triggers("me stops touching wall by 0.4"));
        Check("when me stops touching wall by <d> keeps the reach",
            stopTouchWallReach.Kind == TriggerKind.StopsTouching && stopTouchWallReach.RequireWall &&
            stopTouchWallReach.HasDistance && Math.Abs(stopTouchWallReach.Distance - 0.4) < 1e-9);
        TriggerDescriptor stopTouchTag = TriggerClassifier.Classify(Triggers("me stops touching any Enemy"));
        Check("when me stops touching any <tag> classifies",
            stopTouchTag.Kind == TriggerKind.StopsTouching && stopTouchTag.RequireTag == "Enemy" &&
            string.IsNullOrEmpty(stopTouchTag.RequireName));
        TriggerDescriptor stopTouchTagReach = TriggerClassifier.Classify(Triggers("me stops touching any Enemy by 3"));
        Check("when me stops touching any <tag> by <d> keeps the reach",
            stopTouchTagReach.Kind == TriggerKind.StopsTouching && stopTouchTagReach.RequireTag == "Enemy" &&
            stopTouchTagReach.HasDistance && Math.Abs(stopTouchTagReach.Distance - 3) < 1e-9);
        TriggerDescriptor leavesAny = TriggerClassifier.Classify(Triggers("me leaves any Enemy"));
        Check("when me leaves any <tag> is the same exit trigger",
            leavesAny.Kind == TriggerKind.StopsTouching && leavesAny.RequireTag == "Enemy");
        TriggerDescriptor leavesAnyReach = TriggerClassifier.Classify(Triggers("me leaves any Enemy by 2"));
        Check("when me leaves any <tag> by <d> keeps the reach",
            leavesAnyReach.Kind == TriggerKind.StopsTouching && leavesAnyReach.RequireTag == "Enemy" &&
            leavesAnyReach.HasDistance && Math.Abs(leavesAnyReach.Distance - 2) < 1e-9);
        TriggerDescriptor stopOverlap = TriggerClassifier.Classify(Triggers("me stops overlapping Enemy"));
        Check("when me stops overlapping <thing> classifies",
            stopOverlap.Kind == TriggerKind.StopsOverlapping && stopOverlap.RequireName == "Enemy" &&
            !stopOverlap.HasDistance);
        TriggerDescriptor stopOverlapReach = TriggerClassifier.Classify(Triggers("me stops overlapping Enemy by 1"));
        Check("when me stops overlapping ... by <d> keeps the reach",
            stopOverlapReach.Kind == TriggerKind.StopsOverlapping && stopOverlapReach.RequireName == "Enemy" &&
            stopOverlapReach.HasDistance && Math.Abs(stopOverlapReach.Distance - 1) < 1e-9);
        TriggerDescriptor noLongerNear = TriggerClassifier.Classify(Triggers("me is no longer near Player"));
        Check("when me is no longer near <thing> classifies",
            noLongerNear.Kind == TriggerKind.NoLongerNear && noLongerNear.RequireName == "Player" &&
            noLongerNear.Subject == "me" && !noLongerNear.HasDistance);
        TriggerDescriptor noLongerNearReach = TriggerClassifier.Classify(Triggers("me is no longer near Player by 4"));
        Check("when me is no longer near ... by <d> keeps the reach",
            noLongerNearReach.Kind == TriggerKind.NoLongerNear && noLongerNearReach.HasDistance &&
            Math.Abs(noLongerNearReach.Distance - 4) < 1e-9);
        TriggerDescriptor noLongerNearVar = TriggerClassifier.Classify(Triggers("me is no longer near Player by my AttackRange"));
        Check("when me is no longer near ... by my <var> stores the live variable",
            noLongerNearVar.Kind == TriggerKind.NoLongerNear && noLongerNearVar.HasDistance &&
            noLongerNearVar.DistanceOwner == "my" && noLongerNearVar.DistanceName == "AttackRange");
        TriggerDescriptor noLongerSubject = TriggerClassifier.Classify(Triggers("Enemy is no longer near Player"));
        Check("a named subject on no longer near is kept",
            noLongerSubject.Kind == TriggerKind.NoLongerNear && noLongerSubject.Subject == "Enemy" &&
            noLongerSubject.RequireName == "Player");
        Check("an exit edge fires only when it was inside then left",
            EventRuntime.ExitEdgeFires(true, false) && !EventRuntime.ExitEdgeFires(false, false) &&
            !EventRuntime.ExitEdgeFires(true, true) && !EventRuntime.ExitEdgeFires(false, true));

        TriggerDescriptor nearVarTrigger = TriggerClassifier.Classify(Triggers("me is near Player by my AttackRange"));
        Check("when me is near ... by my AttackRange stores the live variable",
            nearVarTrigger.Kind == TriggerKind.Near && nearVarTrigger.HasDistance &&
            nearVarTrigger.DistanceOwner == "my" && nearVarTrigger.DistanceName == "AttackRange");
        TriggerDescriptor hearsVarTrigger = TriggerClassifier.Classify(Triggers("me hears \"gunshot\" by my SightDistance"));
        Check("when me hears ... by my SightDistance stores the live variable",
            hearsVarTrigger.Kind == TriggerKind.MeHears && hearsVarTrigger.HasDistance &&
            hearsVarTrigger.DistanceOwner == "my" && hearsVarTrigger.DistanceName == "SightDistance");
        TriggerDescriptor seesGlobalTrigger = TriggerClassifier.Classify(Triggers("me sees Player by SightRange"));
        Check("a bare global name after by is stored as a global variable",
            seesGlobalTrigger.HasDistance && seesGlobalTrigger.DistanceOwner == "global" &&
            seesGlobalTrigger.DistanceName == "SightRange");
        TriggerDescriptor seesLiteralTrigger = TriggerClassifier.Classify(Triggers("me sees Player by 5"));
        Check("a literal trigger reach stays a literal",
            seesLiteralTrigger.HasDistance && seesLiteralTrigger.Distance == 5 &&
            seesLiteralTrigger.DistanceOwner == "" && seesLiteralTrigger.DistanceName == "");
        Check("a trigger with no by keeps no distance",
            !TriggerClassifier.Classify(Triggers("me stops seeing Player")).HasDistance);

        // ---- GTA2 gameplay trigger upgrade: threshold-crossing triggers ----
        TriggerDescriptor risesTrigger = TriggerClassifier.Classify(Triggers("WantedLevel rises above 3"));
        Check("when <var> rises above <n> classifies",
            risesTrigger.Kind == TriggerKind.RisesAbove && risesTrigger.WatchOwner == "" &&
            risesTrigger.WatchName == "WantedLevel" && risesTrigger.WatchTarget is NumberValue risesBound &&
            Math.Abs(risesBound.Value - 3) < 1e-9 && Math.Abs(risesTrigger.Threshold - 3) < 1e-9);
        TriggerDescriptor fallsTrigger = TriggerClassifier.Classify(Triggers("my Health falls below LowHealth"));
        Check("when my <var> falls below <var> classifies",
            fallsTrigger.Kind == TriggerKind.FallsBelow && fallsTrigger.WatchOwner == "my" &&
            fallsTrigger.WatchName == "Health" && fallsTrigger.WatchTarget is VariableValue fallsBound &&
            fallsBound.Name == "LowHealth");
        TriggerDescriptor crossesTrigger = TriggerClassifier.Classify(Triggers("Score crosses MaxScore * 0.25"));
        Check("when <var> crosses an expression bound classifies",
            crossesTrigger.Kind == TriggerKind.Crosses && crossesTrigger.WatchName == "Score" &&
            crossesTrigger.WatchTarget is ExpressionValue);
        TriggerDescriptor percentRise = TriggerClassifier.Classify(Triggers("my Health rises above 25% of my MaxHealth"));
        Check("a percent bound builds a factor times the denominator",
            percentRise.Kind == TriggerKind.RisesAbove && percentRise.WatchOwner == "my" &&
            percentRise.WatchName == "Health" && percentRise.WatchTarget is MathValue percentMath &&
            percentMath.Op == '*' && percentMath.Left is NumberValue percentFactor &&
            Math.Abs(percentFactor.Value - 0.25) < 1e-9 && percentMath.Right is VariableValue percentDenom &&
            percentDenom.Owner == "my" && percentDenom.Name == "MaxHealth");
        foreach (string dbgForm in new[] {
            "my Health falls below 25% of my MaxHealth",
            "Score falls below 25% of my MaxHealth",
            "my Health falls below 25% of MaxHealth",
            "my Health falls below 25% of my MaxHealth + 10",
            "my Health falls below 25% of my MaxHealth * 2",
            "my Health falls below 12.5% of my MaxHealth",
            "my Health falls below my MinHealth",
            "my Health falls below my MaxHealth * 0.25",
            "my Health crosses 25% of my MaxHealth",
            "my Health falls below 25% of my MaxHealth and game is running",
        })
        {
            try { Parse("when " + dbgForm + "\n  print \"x\""); Check("DEBUG parse ok: " + dbgForm, true); }
            catch (Exception ex) { Check("DEBUG parse ok: " + dbgForm, false); Console.WriteLine("DEBUG PARSE FAIL: " + dbgForm + " => " + ex.Message); }
            try { TriggerDescriptor dbg = TriggerClassifier.Classify(Triggers(dbgForm)); Check("DEBUG classify ok: " + dbgForm, dbg.Kind != TriggerKind.Unknown); }
            catch (Exception ex) { Check("DEBUG classify ok: " + dbgForm, false); Console.WriteLine("DEBUG CLASSIFY FAIL: " + dbgForm + " => " + ex.Message); }
        }
        try
        {
            TriggerDescriptor dbgLocal = TriggerClassifier.Classify(Triggers("my Health falls below 25% of my MaxHealth"));
            Check("DEBUG local percent classifies", dbgLocal.Kind == TriggerKind.FallsBelow &&
                dbgLocal.WatchOwner == "my" && dbgLocal.WatchName == "Health" &&
                dbgLocal.WatchTarget is MathValue dbgMath && dbgMath.Op == '*' &&
                dbgMath.Left is NumberValue dbgFactor && Math.Abs(dbgFactor.Value - 0.25) < 1e-9 &&
                dbgMath.Right is VariableValue dbgDen && dbgDen.Owner == "my" && dbgDen.Name == "MaxHealth");
            if (dbgLocal.WatchTarget is MathValue m && m.Right is VariableValue v)
                Check("DEBUG local denom owner " + v.Owner + "/" + v.Name, v.Owner == "my" && v.Name == "MaxHealth");
        }
        catch (Exception ex) { Check("DEBUG local percent classifies", false); Console.WriteLine("DEBUG CLASSIFY: " + ex.Message); }
        try
        {
            Parse("when my Health falls below 25% of my MaxHealth\n  print \"a\"\nwhen my Health rises above 75% of my MaxHealth\n  print \"b\"");
            Check("DEBUG bundled source parses", true);
        }
        catch (Exception ex) { Check("DEBUG bundled source parses", false); Console.WriteLine("DEBUG BUNDLE: " + ex.Message); }
        Check("a threshold with no bound fails at load",
            ParseFails("when my Health rises above\n  print \"x\""));
        Check("a percent bound with no `of` fails at load",
            ParseFails("when my Health falls below 25% my MaxHealth\n  print \"x\""));
        Check("a percent bound with no denominator fails at load",
            ParseFails("when my Health falls below 25% of\n  print \"x\""));
        Check("a bad percent token fails at load",
            ParseFails("when my Health falls below myPercent%\n  print \"x\""));
        Check("threshold rises above fires only upward across the bound",
            EventRuntime.ThresholdEdgeFires(TriggerKind.RisesAbove, true, 4, 6, 5) &&
            EventRuntime.ThresholdEdgeFires(TriggerKind.RisesAbove, true, 5, 6, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.RisesAbove, true, 6, 7, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.RisesAbove, true, 6, 4, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.RisesAbove, false, 0, 6, 5));
        Check("threshold falls below fires only downward across the bound",
            EventRuntime.ThresholdEdgeFires(TriggerKind.FallsBelow, true, 6, 4, 5) &&
            EventRuntime.ThresholdEdgeFires(TriggerKind.FallsBelow, true, 5, 4, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.FallsBelow, true, 4, 3, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.FallsBelow, true, 4, 6, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.FallsBelow, false, 0, 4, 5));
        Check("threshold crosses fires in either direction",
            EventRuntime.ThresholdEdgeFires(TriggerKind.Crosses, true, 4, 6, 5) &&
            EventRuntime.ThresholdEdgeFires(TriggerKind.Crosses, true, 6, 4, 5) &&
            EventRuntime.ThresholdEdgeFires(TriggerKind.Crosses, true, 5, 6, 5) &&
            EventRuntime.ThresholdEdgeFires(TriggerKind.Crosses, true, 5, 4, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.Crosses, true, 6, 7, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.Crosses, true, 4, 3, 5) &&
            !EventRuntime.ThresholdEdgeFires(TriggerKind.Crosses, false, 0, 6, 5));
        TriggerDescriptor liveBoundTrigger = TriggerClassifier.Classify(Triggers("WantedLevel rises above Limit"));
        TriggerDescriptor livePercentTrigger = TriggerClassifier.Classify(Triggers("my Health falls below 25% of MaxHealth"));
        EventVariables thresholdVars = new EventVariables();
        thresholdVars.SetGlobal("Limit", ValueBox.OfNumber(5));
        thresholdVars.SetGlobal("MaxHealth", ValueBox.OfNumber(200));
        var thresholdSheet = new SheetInstance { Variables = thresholdVars };
        var thresholdContext = new EventContext
        {
            Runtime = new EventRuntime(new NullEventWorld()),
            Sheet = thresholdSheet,
        };
        Check("a threshold bound reads a live variable",
            Math.Abs(thresholdContext.Evaluate(liveBoundTrigger.WatchTarget).AsNumber() - 5) < 1e-9);
        Check("a percent bound evaluates live against its denominator",
            Math.Abs(thresholdContext.Evaluate(livePercentTrigger.WatchTarget).AsNumber() - 50) < 1e-9);
        thresholdVars.SetGlobal("Limit", ValueBox.OfNumber(8));
        thresholdVars.SetGlobal("MaxHealth", ValueBox.OfNumber(300));
        Check("live threshold bounds follow their variables when they change",
            Math.Abs(thresholdContext.Evaluate(liveBoundTrigger.WatchTarget).AsNumber() - 8) < 1e-9 &&
            Math.Abs(thresholdContext.Evaluate(livePercentTrigger.WatchTarget).AsNumber() - 75) < 1e-9);

        // ---- `me is touching any <tag>` condition (the condition half of `when me touches any`) ----
        ConditionNode touchAny = Conditions.Parse(Cond("me is touching any Grass"));
        Check("me is touching any Grass parses as a tag touch",
            touchAny.Kind == ConditionKind.TouchingAny && touchAny.Tag == "Grass" &&
            touchAny.Subject == "me" && !touchAny.Negated && !touchAny.HasDistance);
        ConditionNode touchAnyNot = Conditions.Parse(Cond("me is not touching any Grass"));
        Check("me is not touching any Grass negates",
            touchAnyNot.Kind == ConditionKind.TouchingAny && touchAnyNot.Negated &&
            touchAnyNot.Tag == "Grass");
        ConditionNode touchAnyQuoted = Conditions.Parse(Cond("me is touching any \"blocks_to_destroy\""));
        Check("a quoted tag names the same touch condition",
            touchAnyQuoted.Kind == ConditionKind.TouchingAny &&
            touchAnyQuoted.Tag == "blocks_to_destroy");
        ConditionNode touchAnyReach = Conditions.Parse(Cond("me is touching any Grass by 2"));
        Check("touching any takes an optional by reach",
            touchAnyReach.Kind == ConditionKind.TouchingAny && touchAnyReach.Tag == "Grass" &&
            touchAnyReach.HasDistance && touchAnyReach.Right != null);
        ConditionNode touchNamed = Conditions.Parse(Cond("me is touching Player"));
        Check("me is touching Player is still the named-actor touch",
            touchNamed.Kind == ConditionKind.Touching && touchNamed.Thing == "Player");
        Check("me is touching wall is still its own state",
            Conditions.Parse(Cond("me is touching wall")).Kind == ConditionKind.TouchingWall);

        var touchWorld = new TouchTagWorld();
        touchWorld.Add("Player", "Grass", 0, 0);
        object touchGrass = touchWorld.Add("Grass1", "Grass", 6, 0);
        touchWorld.Add("Metal1", "Metal", 0.1, 0);
        var touchRuntime = new EventRuntime(touchWorld);
        var touchContext = new EventContext
        {
            Runtime = touchRuntime,
            Sheet = new SheetInstance { Variables = new EventVariables() },
            Me = null,
        };
        ConditionNode touchPlayerAny = Conditions.Parse(Cond("Player is touching any Grass"));
        ConditionNode touchPlayerNot = Conditions.Parse(Cond("Player is not touching any Grass"));
        Check("a tagged actor far away is not touched, and the subject's own tag does not count",
            !Conditions.Evaluate(touchPlayerAny, touchContext) &&
            Conditions.Evaluate(touchPlayerNot, touchContext));
        touchWorld.Place(touchGrass, 0.3, 0);
        Check("Player is touching any Grass turns true within 0.5 m",
            Conditions.Evaluate(touchPlayerAny, touchContext));
        Check("Player is not touching any Grass turns false within reach",
            !Conditions.Evaluate(touchPlayerNot, touchContext));
        touchWorld.Place(touchGrass, 6, 0);
        ConditionNode touchPlayerReach = Conditions.Parse(Cond("Player is touching any Grass by 7"));
        Check("by 7 reaches a tagged actor 6 m away",
            Conditions.Evaluate(touchPlayerReach, touchContext) &&
            !Conditions.Evaluate(touchPlayerAny, touchContext));
        Check("a different tag is answered on its own actors",
            Conditions.Evaluate(Conditions.Parse(Cond("Player is touching any Metal")), touchContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("Player is touching any Metal by 0.05")), touchContext));
        object touchBlock = touchWorld.Add("Block1", "Block", 6, 0);
        touchContext.Other = touchBlock;
        ConditionNode touchOther = Conditions.Parse(Cond("Player is touching other"));
        ConditionNode touchNamedBlock = Conditions.Parse(Cond("Player is touching Block1"));
        Check("Player is touching other is false while they are apart",
            !Conditions.Evaluate(touchOther, touchContext));
        touchWorld.Place(touchBlock, 0.2, 0);
        Check("Player is touching other and Player is touching <name> are true within 0.5 m",
            Conditions.Evaluate(touchOther, touchContext) &&
            Conditions.Evaluate(touchNamedBlock, touchContext));
        touchWorld.Place(touchBlock, 6, 0);

        // ---- `when me touches <material>` reads a collider's physics material (Misty 0.5.4) ----
        TriggerDescriptor touchMaterial = TriggerClassifier.Classify(Triggers("me touches Grass"));
        TriggerDescriptor touchMaterialReach = TriggerClassifier.Classify(Triggers("me touches Grass by 3"));
        Check("`me touches Grass` classifies with the material name",
            touchMaterial.Kind == TriggerKind.Touches && touchMaterial.RequireName == "Grass" &&
            touchMaterial.RequireMaterial == "Grass" &&
            touchMaterialReach.RequireMaterial == "Grass" && touchMaterialReach.HasDistance);
        TriggerDescriptor stopsMaterial = TriggerClassifier.Classify(Triggers("me stops touching Grass by 3"));
        Check("`me stops touching Grass` carries the material name too",
            stopsMaterial.Kind == TriggerKind.StopsTouching &&
            stopsMaterial.RequireMaterial == "Grass" && stopsMaterial.HasDistance);
        var materialWorld = new TouchTagWorld();
        object materialPlayer = materialWorld.Add("Player", "", 0, 0);
        object materialGrass = materialWorld.Add("Ground", "", 0.2, 0, "Grass");
        materialWorld.Add("MetalGround", "", 0.2, 0, "Metal");
        var materialRuntime = new EventRuntime(materialWorld);
        var materialContext = new EventContext
        {
            Runtime = materialRuntime,
            Sheet = new SheetInstance { Variables = new EventVariables() },
        };
        System.Reflection.MethodInfo pollTouch = typeof(EventRuntime).GetMethod("PollTouchContact",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        object[] materialArgs = { materialPlayer, touchMaterial, materialContext, null };
        bool materialTouch = pollTouch != null && (bool)pollTouch.Invoke(materialRuntime, materialArgs);
        Check("`me touches Grass` matches a collider with the Grass physics material",
            materialTouch && ReferenceEquals(materialArgs[3], materialGrass));
        TriggerDescriptor stoneMaterial = TriggerClassifier.Classify(Triggers("me touches Stone"));
        object[] stoneArgs = { materialPlayer, stoneMaterial, materialContext, null };
        bool stoneTouch = pollTouch != null && (bool)pollTouch.Invoke(materialRuntime, stoneArgs);
        Check("a physics material no collider carries does not match",
            !stoneTouch && stoneArgs[3] == null);

        // `me is touching <material>` condition: the same rule as `when me touches <material>`.
        ConditionNode touchingGrass = Conditions.Parse(Cond("Player is touching Grass"));
        ConditionNode touchingGrassNot = Conditions.Parse(Cond("Player is not touching Grass"));
        ConditionNode touchingMetal = Conditions.Parse(Cond("Player is touching Metal"));
        ConditionNode touchingStone = Conditions.Parse(Cond("Player is touching Stone"));
        Check("`Player is touching Grass` is the named-material condition",
            touchingGrass.Kind == ConditionKind.Touching && touchingGrass.Thing == "Grass");
        Check("`Player is touching Grass` matches a collider with the Grass physics material",
            Conditions.Evaluate(touchingGrass, materialContext) &&
            !Conditions.Evaluate(touchingGrassNot, materialContext) &&
            Conditions.Evaluate(touchingMetal, materialContext));
        Check("a physics material no collider carries reads false as a condition",
            !Conditions.Evaluate(touchingStone, materialContext));
        materialWorld.Place(materialGrass, 3, 0);
        ConditionNode touchingGrassReach = Conditions.Parse(Cond("Player is touching Grass by 3.5"));
        Check("`me is touching Grass by <d>` material match follows the reach",
            !Conditions.Evaluate(touchingGrass, materialContext) &&
            Conditions.Evaluate(touchingGrassReach, materialContext));
        materialWorld.Place(materialGrass, 0.2, 0);

        // ---- camera gate: skip sheets whose actor is away from the view (optimization task 2) ----
        Check("camera gate off, Always Active, no renderer or no camera still runs",
            CameraGate.ShouldRun(false, false, true, true, 5, 5, 50, 0.15, 10) &&
            CameraGate.ShouldRun(true, true, true, true, 5, 5, 50, 0.15, 10) &&
            CameraGate.ShouldRun(true, false, false, true, 5, 5, 50, 0.15, 10) &&
            CameraGate.ShouldRun(true, false, true, false, 5, 5, 50, 0.15, 10));
        Check("an on-screen actor runs and the margin lets a near-edge actor run",
            CameraGate.ShouldRun(true, false, true, true, 0.5, 0.5, 5, 0.15, 0) &&
            CameraGate.ShouldRun(true, false, true, true, -0.1, 1.1, 5, 0.15, 0) &&
            !CameraGate.ShouldRun(true, false, true, true, -0.2, 0.5, 5, 0.15, 0) &&
            !CameraGate.ShouldRun(true, false, true, true, 0.5, 1.2, 5, 0.15, 0));
        Check("an actor behind the camera or past the distance limit is gated",
            !CameraGate.ShouldRun(true, false, true, true, 0.5, 0.5, -1, 0.15, 0) &&
            !CameraGate.ShouldRun(true, false, true, true, 0.5, 0.5, 12, 0.15, 10) &&
            CameraGate.ShouldRun(true, false, true, true, 0.5, 0.5, 10, 0.15, 10) &&
            CameraGate.ShouldRun(true, false, true, true, 0.5, 0.5, 500, 0.15, 0));
        Check("a per-sheet Gate Distance overrides the global one and a negative margin uses the default",
            CameraGate.DistanceLimit(4, 40) == 4 && CameraGate.DistanceLimit(0, 40) == 40 &&
            CameraGate.DistanceLimit(0, 0) == 0 && CameraGate.DistanceLimit(-1, 20) == 20 &&
            CameraGate.Margin(-1) == CameraGate.DefaultMargin && CameraGate.Margin(0) == 0);

        var gatedRuntime = new EventRuntime(new NullEventWorld());
        var gatedSheet = new SheetInstance
        {
            CameraGated = true,
            FiredThisTick = new[] { false, false, false, false },
            LastFire = new[] { 0.0, 0.0, 0.0, 0.0 },
            Triggers = new List<TriggerDescriptor>
            {
                new TriggerDescriptor { Kind = TriggerKind.EverySeconds, Seconds = 0 },
                new TriggerDescriptor { Kind = TriggerKind.StaysNear, Seconds = 10 },
                new TriggerDescriptor { Kind = TriggerKind.VarChanges },
                new TriggerDescriptor { Kind = TriggerKind.ConditionStays, Seconds = 2 },
            },
            Watch = new[]
            {
                new WatchState { Since = 3, HasValue = true },
                new WatchState { Since = 3, HasValue = true },
                new WatchState { HasValue = true, LastValue = 7 },
                new WatchState { Since = 3, HasValue = true },
            },
        };
        gatedSheet.PushQueue.Enqueue(new PushSignal { Kind = TriggerKind.GameStart });
        System.Reflection.MethodInfo pollGated = typeof(EventRuntime).GetMethod("PollTriggers",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        System.Reflection.MethodInfo drainGated = typeof(EventRuntime).GetMethod("DrainPushes",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        pollGated.Invoke(gatedRuntime, new object[] { gatedSheet });
        drainGated.Invoke(gatedRuntime, new object[] { gatedSheet });
        Check("a camera-gated sheet skips polling and keeps its queued pushes",
            !gatedSheet.FiredThisTick[0] && gatedSheet.PushQueue.Count == 1);
        System.Reflection.MethodInfo resetGate = typeof(EventRuntime).GetMethod("ResetDwellAfterGate",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        resetGate.Invoke(null, new object[] { gatedSheet });
        Check("returning from the gate restarts dwell holds and keeps watch baselines",
            gatedSheet.Watch[1].Since == -1 && !gatedSheet.Watch[1].HasValue &&
            gatedSheet.Watch[3].Since == -1 && !gatedSheet.Watch[3].HasValue &&
            gatedSheet.Watch[2].HasValue && gatedSheet.Watch[2].LastValue == 7 &&
            gatedSheet.Watch[0].Since == 3 && gatedSheet.Watch[0].HasValue);

        // ---- GTA2 language upgrade 3: `elif` and `switch` ----
        ProgramFile elifFile = Parse(@"
when scene starts
  if WantedLevel is higher than 5
    set BranchResult to 6
  elif WantedLevel is higher than 3
    set BranchResult to 4
  elif WantedLevel is higher than 0
    set BranchResult to 2
  otherwise
    set BranchResult to 0");
        List<BodyLineNode> elifBody = elifFile.Events[0].Body;
        Check("an if/elif/otherwise chain parses as sibling lines",
            elifBody.Count == 4 && elifBody[0].IsCondition && !elifBody[0].IsElif &&
            elifBody[1].IsCondition && elifBody[1].IsElif &&
            elifBody[2].IsCondition && elifBody[2].IsElif && elifBody[3].IsOtherwise &&
            elifBody[1].Words[0].Text == "elif" && elifBody[1].Body != null &&
            elifBody[1].Body.Count == 1);
        Check("an elif line reads its condition like if",
            Conditions.Parse(elifBody[1].Words).Kind == ConditionKind.Higher &&
            Conditions.Parse(elifBody[1].Words).Target.Name == "WantedLevel");

        bool elifFirst = false;
        try { Parse("when scene starts\n  elif WantedLevel is higher than 3\n    print \"x\"\n"); }
        catch (ParseException) { elifFirst = true; }
        Check("an elif with no if above it fails at load", elifFirst);

        bool elifAfterOtherwise = false;
        try
        {
            Parse("when scene starts\n  if WantedLevel is higher than 3\n    print \"a\"\n  otherwise\n    print \"b\"\n  elif WantedLevel is higher than 1\n    print \"c\"\n");
        }
        catch (ParseException) { elifAfterOtherwise = true; }
        Check("an elif after otherwise fails at load", elifAfterOtherwise);

        bool elifAfterStatement = false;
        try
        {
            Parse("when scene starts\n  if WantedLevel is higher than 3\n    print \"a\"\n  print \"b\"\n  elif WantedLevel is higher than 1\n    print \"c\"\n");
        }
        catch (ParseException) { elifAfterStatement = true; }
        Check("an elif after a statement fails at load", elifAfterStatement);

        bool elifAlone = false;
        try { Parse("when scene starts\n  elif\n    print \"x\"\n"); }
        catch (ParseException) { elifAlone = true; }
        Check("an elif with no condition fails at load", elifAlone);

        ProgramFile radioFile = Parse(@"
when scene starts
  switch RadioStation
    case ""K-JAH""
      set RadioStation to ""WCTR""
      set RadioStep to 1
    case ""WCTR""
      set RadioStation to ""V-Rock""
      set RadioStep to 2
    otherwise
      set RadioStation to ""K-JAH""
      set RadioStep to 3");
        List<BodyLineNode> radioBody = radioFile.Events[0].Body;
        Check("a switch lowers to if/elif/otherwise in place",
            radioBody.Count == 3 && radioBody[0].IsCondition && !radioBody[0].IsElif &&
            radioBody[1].IsCondition && radioBody[1].IsElif && radioBody[2].IsOtherwise &&
            radioBody[0].Body != null && radioBody[0].Body.Count == 2);
        ConditionNode radioFirst = Conditions.Parse(radioBody[0].Words);
        ConditionNode radioSecond = Conditions.Parse(radioBody[1].Words);
        Check("the lowered cases compare the switch value to each label",
            radioFirst.Kind == ConditionKind.Equal && radioFirst.Target.Name == "RadioStation" &&
            radioFirst.Right is TextValue firstLabel && firstLabel.Text == "K-JAH" &&
            radioSecond.Kind == ConditionKind.Equal && radioSecond.Right is TextValue secondLabel &&
            secondLabel.Text == "WCTR");

        ProgramFile tierFile = Parse(@"
when scene starts
  switch WantedLevel
    case 0
      set WantedState to ""clear""
    case 1
    case 2
    case 3
      set WantedState to ""police""
    case 4
    case 5
      set WantedState to ""swat""
    case 6
      set WantedState to ""army""");
        List<BodyLineNode> tierBody = tierFile.Events[0].Body;
        Check("stacked empty case labels share the next case's block",
            tierBody.Count == 7 && tierBody[0].IsCondition && !tierBody[0].IsElif &&
            tierBody[1].IsElif && tierBody[2].IsElif && tierBody[3].IsElif &&
            tierBody[4].IsElif && tierBody[5].IsElif && tierBody[6].IsElif &&
            ReferenceEquals(tierBody[1].Body, tierBody[2].Body) &&
            ReferenceEquals(tierBody[2].Body, tierBody[3].Body) &&
            !ReferenceEquals(tierBody[3].Body, tierBody[4].Body));

        bool caseOutside = false;
        try { Parse("when scene starts\n  case 1\n    print \"x\"\n"); }
        catch (ParseException) { caseOutside = true; }
        Check("a case outside a switch fails at load", caseOutside);

        bool switchNonCase = false;
        try { Parse("when scene starts\n  switch WantedLevel\n    print \"x\"\n"); }
        catch (ParseException) { switchNonCase = true; }
        Check("a switch holding a non-case line fails at load", switchNonCase);

        bool switchNoIndent = false;
        try { Parse("when scene starts\n  switch WantedLevel\n  print \"x\"\n"); }
        catch (ParseException) { switchNoIndent = true; }
        Check("a switch with no indented case block fails at load", switchNoIndent);

        bool switchOnlyOtherwise = false;
        try { Parse("when scene starts\n  switch WantedLevel\n    otherwise\n      print \"x\"\n"); }
        catch (ParseException) { switchOnlyOtherwise = true; }
        Check("a switch with otherwise but no case fails at load", switchOnlyOtherwise);

        bool switchEmptyCase = false;
        try { Parse("when scene starts\n  switch WantedLevel\n    case 1\n"); }
        catch (ParseException) { switchEmptyCase = true; }
        Check("a trailing case with no block fails at load", switchEmptyCase);

        bool switchMissingValue = false;
        try { Parse("when scene starts\n  switch\n    case 1\n      print \"x\"\n"); }
        catch (ParseException) { switchMissingValue = true; }
        Check("a switch with no value fails at load", switchMissingValue);

        // Run the parsed body headlessly through RunBody (reflection): the branch counters
        // live in globals, so no engine actor is needed.
        System.Reflection.MethodInfo runBodyMethod = typeof(EventRuntime).GetMethod("RunBody",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var branchSheetVars = new EventVariables();
        var branchRuntime = new EventRuntime(new NullEventWorld());
        var branchSheet = new SheetInstance { Variables = branchSheetVars };
        Action<ProgramFile> runBranch = program =>
        {
            branchSheet.Program = program;
            var branchContext = new EventContext
            {
                Runtime = branchRuntime,
                Sheet = branchSheet,
                Scratch = new Dictionary<string, ValueBox>(),
            };
            runBodyMethod.Invoke(branchRuntime,
                new object[] { branchSheet, 0, program.Events[0].Body, 0, true, true, branchContext });
        };
        Func<double> branchResult = () => branchSheetVars.GetGlobal("BranchResult").AsNumber();
        Check("RunBody is reachable for the headless branch checks", runBodyMethod != null);
        foreach (var elifCase in new[] { (6.0, 6.0), (5.0, 4.0), (3.0, 2.0), (0.0, 0.0), (-1.0, 0.0) })
        {
            branchSheetVars.SetGlobal("WantedLevel", ValueBox.OfNumber(elifCase.Item1));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            runBranch(elifFile);
            Check("elif chain: WantedLevel " + elifCase.Item1 + " runs one branch -> " + elifCase.Item2,
                branchResult() == elifCase.Item2);
        }

        ProgramFile nestedElifFile = Parse(@"
when scene starts
  if Flag is 1
    if Inner is 1
      set BranchResult to 1
    elif Inner is 2
      set BranchResult to 2
    otherwise
      set BranchResult to 3");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("Inner", ValueBox.OfNumber(2));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        runBranch(nestedElifFile);
        Check("elif inside a false outer branch does not reopen it", branchResult() == -1);
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(1));
        branchSheetVars.SetGlobal("Inner", ValueBox.OfNumber(2));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        runBranch(nestedElifFile);
        Check("the same chain inside a true branch picks its elif", branchResult() == 2);
        branchSheetVars.SetGlobal("Inner", ValueBox.OfNumber(9));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        runBranch(nestedElifFile);
        Check("the chain's otherwise runs when no elif matched", branchResult() == 3);

        branchSheetVars.SetGlobal("RadioStation", ValueBox.OfText("WCTR"));
        branchSheetVars.SetGlobal("RadioStep", ValueBox.OfNumber(-1));
        runBranch(radioFile);
        Check("switch runs the matching text case only",
            branchSheetVars.GetGlobal("RadioStep").AsNumber() == 2 &&
            branchSheetVars.GetGlobal("RadioStation").AsText() == "V-Rock");
        branchSheetVars.SetGlobal("RadioStation", ValueBox.OfText("Unknown"));
        branchSheetVars.SetGlobal("RadioStep", ValueBox.OfNumber(-1));
        runBranch(radioFile);
        Check("switch runs otherwise when no case matches",
            branchSheetVars.GetGlobal("RadioStep").AsNumber() == 3 &&
            branchSheetVars.GetGlobal("RadioStation").AsText() == "K-JAH");

        branchSheetVars.SetGlobal("WantedLevel", ValueBox.OfNumber(2));
        branchSheetVars.SetGlobal("WantedState", ValueBox.OfText(""));
        runBranch(tierFile);
        Check("a grouped numeric case runs the shared block",
            branchSheetVars.GetGlobal("WantedState").AsText() == "police");
        branchSheetVars.SetGlobal("WantedLevel", ValueBox.OfNumber(5));
        branchSheetVars.SetGlobal("WantedState", ValueBox.OfText(""));
        runBranch(tierFile);
        Check("a switch numeric case picks the right tier",
            branchSheetVars.GetGlobal("WantedState").AsText() == "swat");
        branchSheetVars.SetGlobal("WantedLevel", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("WantedState", ValueBox.OfText(""));
        runBranch(tierFile);
        Check("the first numeric case runs for its own value",
            branchSheetVars.GetGlobal("WantedState").AsText() == "clear");

        // ---- `wait` at chain level: resume must not let a branch run twice ----
        System.Reflection.MethodInfo resumeWaitsMethod = typeof(EventRuntime).GetMethod("ResumeWaits",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Action<ProgramFile> runWaitBranch = program =>
        {
            branchSheet.Program = program;
            branchSheet.Waiting.Clear();
            branchRuntime.Time = 0;
            var branchContext = new EventContext
            {
                Runtime = branchRuntime,
                Sheet = branchSheet,
                Scratch = new Dictionary<string, ValueBox>(),
            };
            bool suspended = (bool)runBodyMethod.Invoke(branchRuntime,
                new object[] { branchSheet, 0, program.Events[0].Body, 0, true, true, branchContext });
            if (suspended)
            {
                branchRuntime.Time = 10;
                resumeWaitsMethod.Invoke(branchRuntime, new object[] { branchSheet });
            }
        };

        ProgramFile waitIfOtherwise = Parse(@"
when scene starts
  if Flag is 1
    set Step to Step + 1
  wait 1 seconds
  otherwise
    set Step to Step + 10");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(1));
        branchSheetVars.SetGlobal("Step", ValueBox.OfNumber(0));
        runWaitBranch(waitIfOtherwise);
        Check("wait between if and otherwise: a taken if keeps otherwise shut after resume",
            branchSheetVars.GetGlobal("Step").AsNumber() == 1);
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("Step", ValueBox.OfNumber(0));
        runWaitBranch(waitIfOtherwise);
        Check("wait between if and otherwise: a false if runs otherwise once in the same pass",
            branchSheetVars.GetGlobal("Step").AsNumber() == 10);

        ProgramFile waitElifOtherwise = Parse(@"
when scene starts
  if Flag is 1
    set Step to Step + 1
  elif Flag is 2
    set Step to Step + 2
  wait 1 seconds
  otherwise
    set Step to Step + 10");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(2));
        branchSheetVars.SetGlobal("Step", ValueBox.OfNumber(0));
        runWaitBranch(waitElifOtherwise);
        Check("wait between elif and otherwise: a taken elif keeps otherwise shut after resume",
            branchSheetVars.GetGlobal("Step").AsNumber() == 2);
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(6));
        branchSheetVars.SetGlobal("Step", ValueBox.OfNumber(0));
        runWaitBranch(waitElifOtherwise);
        Check("wait between elif and otherwise: no matching branch runs otherwise once",
            branchSheetVars.GetGlobal("Step").AsNumber() == 10);

        ProgramFile waitInBranch = Parse(@"
when scene starts
  if Flag is 1
    set Step to Step + 1
    wait 1 seconds
    set Tail to Tail + 1
  elif Flag is 2
    set Step to Step + 2
  otherwise
    set Step to Step + 10");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(1));
        branchSheetVars.SetGlobal("Step", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runWaitBranch(waitInBranch);
        Check("wait inside an if branch: the branch rest runs and later branches stay shut",
            branchSheetVars.GetGlobal("Step").AsNumber() == 1 &&
            branchSheetVars.GetGlobal("Tail").AsNumber() == 1);

        ProgramFile waitInsideElse = Parse(@"
when scene starts
  if Flag is 1
    set Step to Step + 1
  otherwise
    set Step to Step + 10
    wait 1 seconds
    set Tail to Tail + 1");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("Step", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runWaitBranch(waitInsideElse);
        Check("wait inside otherwise: the branch rest runs, once",
            branchSheetVars.GetGlobal("Step").AsNumber() == 10 &&
            branchSheetVars.GetGlobal("Tail").AsNumber() == 1);

        bool waitBeforeElif = false;
        try
        {
            Parse("when scene starts\n  if Flag is 1\n    print \"a\"\n  wait 1 seconds\n  elif Flag is 2\n    print \"b\"\n");
        }
        catch (ParseException) { waitBeforeElif = true; }
        Check("a wait at chain level between if and elif fails at load", waitBeforeElif);

        // Statements after a scoped if/otherwise chain run whatever branch was taken,
        // and the surrounding flat gate still holds after the chain.
        ProgramFile afterChain = Parse(@"
when scene starts
  if Flag is 1
    set BranchResult to 1
  otherwise
    set BranchResult to 2
  set Tail to 7");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(1));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runBranch(afterChain);
        Check("a taken if branch still lets the statements after if/otherwise run",
            branchResult() == 1 && branchSheetVars.GetGlobal("Tail").AsNumber() == 7);
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runBranch(afterChain);
        Check("a taken otherwise branch still lets the statements after it run",
            branchResult() == 2 && branchSheetVars.GetGlobal("Tail").AsNumber() == 7);

        ProgramFile afterElifChain = Parse(@"
when scene starts
  if Flag is 1
    set BranchResult to 1
  elif Flag is 2
    set BranchResult to 2
  otherwise
    set BranchResult to 3
  set Tail to 8");
        foreach (var chainCase in new[] { (1.0, 1.0), (2.0, 2.0), (9.0, 3.0) })
        {
            branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(chainCase.Item1));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
            runBranch(afterElifChain);
            Check("elif chain: statements after the chain run for Flag " + chainCase.Item1,
                branchResult() == chainCase.Item2 && branchSheetVars.GetGlobal("Tail").AsNumber() == 8);
        }

        ProgramFile nestedOtherwise = Parse(@"
when scene starts
  if Flag is 1
    if Inner is 1
      set BranchResult to 1
    otherwise
      set BranchResult to 2
  set Tail to 9");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("Inner", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runBranch(nestedOtherwise);
        Check("a nested otherwise does not reopen a false outer branch, and later outer lines run",
            branchResult() == -1 && branchSheetVars.GetGlobal("Tail").AsNumber() == 9);

        ProgramFile flatGate = Parse(@"
when scene starts
  if Flag is 1
  set BranchResult to 1
  set Tail to 2");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runBranch(flatGate);
        Check("a bodyless flat gate still skips the lines below it",
            branchResult() == -1 && branchSheetVars.GetGlobal("Tail").AsNumber() == 0);
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(1));
        branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runBranch(flatGate);
        Check("a true bodyless flat gate runs the lines below it",
            branchResult() == 1 && branchSheetVars.GetGlobal("Tail").AsNumber() == 2);

        ProgramFile waitCaseBranch = Parse(@"
when scene starts
  switch Flag
    case 1
      set Step to Step + 1
      wait 1 seconds
      set Tail to Tail + 1
    case 2
      set Step to Step + 10
    otherwise
      set Step to Step + 100");
        branchSheetVars.SetGlobal("Flag", ValueBox.OfNumber(1));
        branchSheetVars.SetGlobal("Step", ValueBox.OfNumber(0));
        branchSheetVars.SetGlobal("Tail", ValueBox.OfNumber(0));
        runWaitBranch(waitCaseBranch);
        Check("wait inside a switch case: the case rest runs and no later case runs",
            branchSheetVars.GetGlobal("Step").AsNumber() == 1 &&
            branchSheetVars.GetGlobal("Tail").AsNumber() == 1);

        // ---- 13.7a: the selection set (pure) ----
        var runtime = new EventRuntime(new NullEventWorld());
        global::Selection selection = runtime.Selection;
        var a = new object();
        var b = new object();
        var c = new object();
        Check("an empty selection has no count", selection.Count == 0);
        Check("Select adds one", selection.Select(a) && selection.Count == 1 && selection.IsSelected(a));
        Check("Select is idempotent", !selection.Select(a) && selection.Count == 1);
        Check("the selection keeps selection order", selection.Select(b) && ReferenceEquals(selection.Selected[0], a) && ReferenceEquals(selection.Selected[1], b));
        Check("Deselect removes one", selection.Deselect(a) && selection.Count == 1 && !selection.IsSelected(a));
        Check("Deselect of an unselected actor is a no-op", !selection.Deselect(a));

        selection.Select(a);
        selection.ReplaceSelection(new[] { b, c, b });
        Check("ReplaceSelection drops the difference and dedupes",
            selection.Count == 2 && selection.IsSelected(b) && selection.IsSelected(c) && !selection.IsSelected(a));
        selection.ReplaceSelection(new[] { c });
        Check("ReplaceSelection narrows to one", selection.Count == 1 && selection.IsSelected(c));

        selection.Forget(c);
        Check("Forget drops the actor", selection.Count == 0);

        selection.Select(a);
        selection.Clear();
        Check("Clear empties the selection", selection.Count == 0);

        // ---- 13.7a: control groups ----
        Check("ten control groups", global::Selection.ControlGroupCount == 10);
        Check("group keys read both spellings",
            global::Selection.TryGroupKey("D1", out int g1) && g1 == 1 &&
            global::Selection.TryGroupKey("0", out int g0) && g0 == 0 &&
            !global::Selection.TryGroupKey("shift", out _));
        Check("group 1 is D1", global::Selection.KeyForGroup(1) == "D1");

        selection.SetControlGroup(1, new[] { a, b });
        Check("SetControlGroup assigns", selection.IsControlGroupAssigned(1) && selection.ControlGroup(1).Count == 2);
        Check("an empty group is not assigned", !selection.IsControlGroupAssigned(2));
        Check("AssignedGroups lists group 1", selection.AssignedGroups().Count == 1 && selection.AssignedGroups()[0] == 1);

        selection.Clear();
        Check("SelectControlGroup recalls the members", selection.SelectControlGroup(1) && selection.Count == 2);
        Check("an unassigned group recalls nothing", !selection.SelectControlGroup(3));

        selection.AddToControlGroup(2, c);
        Check("AddToControlGroup adds one", selection.IsInControlGroup(c, 2));
        selection.RemoveFromControlGroup(2, c);
        Check("RemoveFromControlGroup removes", !selection.IsInControlGroup(c, 2));
        selection.SetControlGroup(4, new[] { a });
        selection.ClearControlGroup(4);
        Check("ClearControlGroup empties", !selection.IsControlGroupAssigned(4));

        selection.Forget(a);
        Check("Forget also leaves the groups", !selection.IsInControlGroup(a, 1));
        selection.Reset();
        Check("Reset clears selection and groups", selection.Count == 0 && selection.AssignedGroups().Count == 0);

        // ---- 13.7a: the words ----
        Check("when me is selected", TriggerClassifier.Classify(Triggers("me is selected")).Kind == TriggerKind.Selected);
        Check("when me is deselected", TriggerClassifier.Classify(Triggers("me is deselected")).Kind == TriggerKind.Deselected);
        Check("when selection changes", TriggerClassifier.Classify(Triggers("selection changes")).Kind == TriggerKind.SelectionChanged);
        TriggerDescriptor pressed = TriggerClassifier.Classify(Triggers("control group 1 is pressed"));
        Check("when control group 1 is pressed", pressed.Kind == TriggerKind.ControlGroupPressed && pressed.RequireName == "1");
        TriggerDescriptor held = TriggerClassifier.Classify(Triggers("control group 0 is held"));
        Check("when control group 0 is held", held.Kind == TriggerKind.ControlGroupHeld && held.RequireName == "0");

        Check("me is selected as a condition", Conditions.Parse(Cond("me is selected")).Kind == ConditionKind.Selected);
        ConditionNode mine = Conditions.Parse(Cond("me is selected"));
        Check("me is selected reads the actor", mine.Subject == "me" && !mine.Negated);
        ConditionNode notMine = Conditions.Parse(Cond("me is not selected"));
        Check("me is not selected negates", notMine.Kind == ConditionKind.Selected && notMine.Negated);
        ConditionNode count = Conditions.Parse(Cond("selection count is 2"));
        Check("selection count is 2", count.Kind == ConditionKind.SelectionCountIs);
        ConditionNode assigned = Conditions.Parse(Cond("my control group 1 is assigned"));
        Check("my control group 1 is assigned", assigned.Kind == ConditionKind.ControlGroupAssigned && assigned.Group == 1);
        Check("a real comparison still parses", Conditions.Parse(Cond("my hp is higher than 3")).Kind == ConditionKind.Higher);

        ActionSpec selectMe = Actions.Parse(Raw("select me"));
        Check("select me parses", selectMe.Verb == ActionVerb.Select && selectMe.Thing == "me" && !selectMe.All);
        ActionSpec selectAll = Actions.Parse(Raw("select all Marine"));
        Check("select all Marine parses", selectAll.Verb == ActionVerb.Select && selectAll.All && selectAll.Thing == "Marine");
        ActionSpec selectNear = Actions.Parse(Raw("select units near me by 5"));
        Check("select units near me by 5 parses",
            selectNear.Verb == ActionVerb.Select && selectNear.Near && selectNear.Number == 5 && selectNear.Thing == "me");
        ActionSpec deselectAll = Actions.Parse(Raw("deselect all"));
        Check("deselect all parses", deselectAll.Verb == ActionVerb.Deselect && deselectAll.All);
        ActionSpec deselectMe = Actions.Parse(Raw("deselect me"));
        Check("deselect me parses", deselectMe.Verb == ActionVerb.Deselect && deselectMe.Thing == "me" && !deselectMe.All);

        SetControlGroupNode group = FirstGroup(@"when scene starts
  set my control group to 1");
        Check("set my control group to 1 parses", group != null && group.Group == 1);

        // ---- 13.7a part B: click selection (pure) ----
        Check("a plain click replaces", ClickSelect.Resolve(true, true, false, false) == ClickSelectMode.Replace);
        Check("shift on an unselected actor adds", ClickSelect.Resolve(true, true, false, true) == ClickSelectMode.Add);
        Check("shift on a selected actor removes", ClickSelect.Resolve(true, true, true, true) == ClickSelectMode.Remove);
        Check("an actor with no sheet is never picked", ClickSelect.Resolve(false, true, false, false) == ClickSelectMode.None);
        Check("my Selectable to 0 opts out", ClickSelect.Resolve(true, false, false, false) == ClickSelectMode.None);
        Check("a plain ground click clears", ClickSelect.ClearsOnGround(false) && !ClickSelect.ClearsOnGround(true));
        Check("0 reads as off", !ClickSelect.ReadFlag(ValueBox.OfNumber(0)));
        Check("1 reads as on", ClickSelect.ReadFlag(ValueBox.OfNumber(1)));
        Check("text off reads as off", !ClickSelect.ReadFlag(ValueBox.OfText("off")));
        vars.SetLocal(unit, "Selectable", ValueBox.OfNumber(0));
        Check("a sheet that wrote Selectable 0 is not clickable", !ClickSelect.IsSelectable(vars, unit, true));
        vars.SetLocal(unit, "Selectable", ValueBox.OfNumber(1));
        Check("a sheet that wrote Selectable 1 is clickable", ClickSelect.IsSelectable(vars, unit, false));
        var plain = new object();
        Check("a sheet with no flag is clickable", ClickSelect.IsSelectable(vars, plain, true));
        Check("an object with no sheet is not", !ClickSelect.IsSelectable(vars, plain, false));
        vars.SetLocal(unit, "Building", ValueBox.OfNumber(1));
        Check("Building reads the same flag", ClickSelect.IsSelectableFlag(vars, unit, "Building"));
        Check("an unsaid flag is off", !ClickSelect.IsSelectableFlag(vars, unit, "Lifted"));

        // ---- 13.7a part B: the marquee (pure) ----
        BoxScreenRect rect = BoxScreenRect.FromCorners(30, 40, 10, 20);
        Check("corners normalise", rect.MinX == 10 && rect.MinY == 20 && rect.MaxX == 30 && rect.MaxY == 40);
        Check("an edge point is inside", rect.Contains(10, 20) && rect.Contains(30, 40));
        Check("a point outside is out", !rect.Contains(9, 20));
        Check("covers an inner rect", rect.Covers(BoxScreenRect.FromCorners(15, 25, 25, 35)));
        Check("does not cover a straddling rect", !rect.Covers(BoxScreenRect.FromCorners(5, 25, 25, 35)));
        Check("a tiny shake is not a drag", !BoxSelect.IsDrag(100, 100, 102, 102));
        Check("4 px of travel is not a drag", !BoxSelect.IsDrag(100, 100, 104, 100));
        Check("5 px of travel is a drag", BoxSelect.IsDrag(100, 100, 105, 100));

        var unitC = new BoxSelectCandidate { Actor = a, X = 15, Y = 25, Selectable = true, OnScreen = true, Friendly = true };
        var outsideC = new BoxSelectCandidate { Actor = b, X = 500, Y = 25, Selectable = true, OnScreen = true, Friendly = true };
        Check("a unit inside the box joins", BoxSelect.Includes(rect, unitC));
        Check("a unit outside the box stays out", !BoxSelect.Includes(rect, outsideC));
        Check("an unselectable unit stays out",
            !BoxSelect.Includes(rect, new BoxSelectCandidate { Actor = c, X = 15, Y = 25, Selectable = false, OnScreen = true, Friendly = true }));
        Check("an off-screen unit stays out",
            !BoxSelect.Includes(rect, new BoxSelectCandidate { Actor = c, X = 15, Y = 25, Selectable = true, OnScreen = false, Friendly = true }));
        Check("an unfriendly unit stays out",
            !BoxSelect.Includes(rect, new BoxSelectCandidate { Actor = c, X = 15, Y = 25, Selectable = true, OnScreen = true, Friendly = false }));

        var building = new BoxSelectCandidate { Actor = c, X = 20, Y = 30, Building = true, Selectable = true, OnScreen = true, Friendly = true };
        Check("a building with no bounds stays out", !BoxSelect.Includes(rect, building));
        building.AddCorner(14, 24);
        building.AddCorner(26, 36);
        Check("a fully boxed building joins", BoxSelect.Includes(rect, building));
        var clipped = new BoxSelectCandidate { Actor = c, X = 20, Y = 30, Building = true, Selectable = true, OnScreen = true, Friendly = true };
        clipped.AddCorner(14, 24);
        clipped.AddCorner(36, 36);
        Check("a half-boxed building stays out", !BoxSelect.Includes(rect, clipped));

        List<object> resolved = BoxSelect.Resolve(rect, new[] { unitC, outsideC, unitC }, new[] { b });
        Check("a drag keeps then adds, without duplicates",
            resolved.Count == 2 && ReferenceEquals(resolved[0], b) && ReferenceEquals(resolved[1], a));
        Check("a drag over empty ground resolves nothing",
            BoxSelect.Resolve(rect, new[] { outsideC }, null).Count == 0);
        Check("shift keeps what was already selected",
            BoxSelect.Resolve(rect, new BoxSelectCandidate[0], new[] { b }).Count == 1);

        // ---- 13.7a part C: selection scope and shape (pure) ----
        System.Func<object, bool> isBuilding = x => ReferenceEquals(x, c);
        var shape = new List<object> { a, b };
        Check("FirstUnit skips buildings", ReferenceEquals(SelectionInfo.FirstUnit(shape, isBuilding), a));
        var mixed = new List<object> { a, c };
        Check("FirstBuilding finds the building", ReferenceEquals(SelectionInfo.FirstBuilding(mixed, isBuilding), c));
        Check("FirstBuilding on a unit-only selection is null", SelectionInfo.FirstBuilding(shape, isBuilding) == null);
        Check("ForScope units drops buildings",
            SelectionInfo.ForScope(mixed, SelectionOrderScope.Units, isBuilding).Count == 1);
        Check("ForScope buildings keeps only buildings",
            SelectionInfo.ForScope(mixed, SelectionOrderScope.Buildings, isBuilding).Count == 1);
        Check("ForScope all keeps both", SelectionInfo.ForScope(shape, SelectionOrderScope.All, isBuilding).Count == 2);
        Check("all units", SelectionInfo.AllUnits(shape, isBuilding) && !SelectionInfo.AllBuildings(shape, isBuilding));
        Check("an empty selection is never all of anything",
            !SelectionInfo.AllUnits(new List<object>(), isBuilding) && !SelectionInfo.AllBuildings(new List<object>(), isBuilding));
        Check("a kind is compared without its extension",
            SelectionInfo.SameKind("Marine.events", "Marine") && SelectionInfo.SameKind("MARINE", "marine"));
        Check("an empty kind never matches", !SelectionInfo.SameKind("", ""));
        Check("NormalizeKind strips .events", SelectionInfo.NormalizeKind("Barracks.events") == "Barracks");
        Check("all of one kind",
            SelectionInfo.AllKind(shape, x => "Marine.events", "Marine") &&
            !SelectionInfo.AllKind(shape, x => "Marine.events", "Zergling"));
        Check("units/buildings scope words",
            SelectionInfo.TryScopeWord("units", out SelectionOrderScope units) && units == SelectionOrderScope.Units &&
            SelectionInfo.TryScopeWord("buildings", out SelectionOrderScope buildings) && buildings == SelectionOrderScope.Buildings &&
            !SelectionInfo.TryScopeWord("goto", out _));
        Check("goto is an order a selection can run", SelectionInfo.AllowsOrderScope(ActionVerb.Goto));
        Check("print is not", !SelectionInfo.AllowsOrderScope(ActionVerb.Print));
        Check("attack is not ported yet", !SelectionInfo.AllowsOrderScope(ActionVerb.Selected));

        ActionSpec scoped = Actions.Parse(Raw("selected units goto there"));
        Check("selected units goto there parses",
            scoped.Verb == ActionVerb.Selected && scoped.Scope == SelectionOrderScope.Units &&
            scoped.OrderWords != null && Actions.Parse(scoped.OrderWords).Verb == ActionVerb.Goto);
        ActionSpec wholeSelection = Actions.Parse(Raw("selected face Player"));
        Check("selected face Player parses whole-selection",
            wholeSelection.Verb == ActionVerb.Selected && wholeSelection.Scope == SelectionOrderScope.All &&
            Actions.Parse(wholeSelection.OrderWords).Verb == ActionVerb.Face);

        ConditionNode shapeCond = Conditions.Parse(Cond("selection is all units"));
        Check("selection is all units parses", shapeCond.Kind == ConditionKind.SelectionShape && shapeCond.Thing == "units");
        Check("selection is all Marine parses",
            Conditions.Parse(Cond("selection is all Marine")).Kind == ConditionKind.SelectionShape);
        ConditionNode kindIs = Conditions.Parse(Cond("my selected kind is Marine"));
        Check("my selected kind is Marine parses",
            kindIs.Kind == ConditionKind.SelectionKindIs && kindIs.Subject == "kind" && kindIs.Thing == "Marine");
        Check("my selected unit is Marine parses",
            Conditions.Parse(Cond("my selected unit is Marine")).Subject == "unit");
        ConditionNode selectedCount = Conditions.Parse(Cond("my selected count is 2"));
        Check("my selected count is 2 parses as the count",
            selectedCount.Kind == ConditionKind.Equal && selectedCount.Target.Name == "selected count");

        var rt = new EventRuntime(new NullEventWorld());
        rt.Selection.ReplaceSelection(new[] { a, b });
        var rtContext = new EventContext { Runtime = rt, Me = null, Sheet = null };
        Check("two units read as all units", Conditions.Evaluate(Conditions.Parse(Cond("selection is all units")), rtContext));
        Check("two units are not all buildings",
            !Conditions.Evaluate(Conditions.Parse(Cond("selection is all buildings")), rtContext));
        rt.Selection.Clear();
        Check("an empty selection is not all units",
            !Conditions.Evaluate(Conditions.Parse(Cond("selection is all units")), rtContext));

        // ---- 13.7b: the resource economy (names, aliases, costs, supply, banks) ----
        ResourceManager.Reset();
        Check("the built-in nine",
            ResourceManager.CanonicalNames.Count == 9 && ResourceManager.CanonicalNames[0] == "Minerals");
        Check("mineral is Minerals",
            ResourceManager.TryCanonical("mineral", out string mineral) && mineral == "Minerals");
        Check("supply used is SupplyUsed", ResourceManager.CanonicalOrName("supply used") == "SupplyUsed");
        Check("an ordinary word is not a resource", !ResourceManager.IsResource("Score"));
        Check("SupplyMax is the cap", ResourceManager.SupplyCapName == "SupplyMax");
        Check("Minerals is the default cost", ResourceManager.DefaultCostName == "Minerals");

        var economy = new EventVariables();
        int warnings = 0;
        economy.OnWarning = _ => warnings++;
        Check("an unset resource reads 0", ResourceManager.ReadNumber(economy, "Minerals") == 0);
        Check("reading an unset resource raises no warning", warnings == 0);
        economy.GetGlobal("Nope");
        Check("an unset plain global still warns", warnings == 1);

        economy.SetGlobal("BarracksCost", ValueBox.OfNumber(150));
        economy.SetGlobal("BarracksGasCost", ValueBox.OfNumber(50));
        Check("CostsOf finds both resources", ResourceManager.CostsOf(economy, "Barracks").Count == 2);
        Check("nothing in the bank is not affordable", !ResourceManager.CanAfford(economy, "Barracks"));
        economy.SetGlobal("Minerals", ValueBox.OfNumber(150));
        Check("Minerals alone is still short of Gas", !ResourceManager.CanAfford(economy, "Barracks"));
        economy.SetGlobal("Gas", ValueBox.OfNumber(50));
        Check("both resources paid is affordable", ResourceManager.CanAfford(economy, "Barracks"));
        Check("a building with no cost is affordable", ResourceManager.CanAfford(economy, "Factory"));
        Check("TryCost reads the friendly form",
            ResourceManager.TryCost(economy, "Barracks", "Minerals", out double mineralCost) && mineralCost == 150);
        Check("TryCost reads a named resource",
            ResourceManager.TryCost(economy, "Barracks", "Gas", out double gasCost) && gasCost == 50);
        Check("the supply pair is not a cost resource",
            !ResourceManager.CostResources().Contains("SupplyUsed") &&
            !ResourceManager.CostResources().Contains("SupplyMax"));

        economy.SetGlobal("SupplyMax", ValueBox.OfNumber(10));
        economy.SetGlobal("SupplyUsed", ValueBox.OfNumber(2));
        economy.SetGlobal("BarracksSupplyCost", ValueBox.OfNumber(2));
        Check("supply fits", ResourceManager.CanAfford(economy, "Barracks"));
        economy.SetGlobal("SupplyUsed", ValueBox.OfNumber(9));
        Check("supply blocks the build", !ResourceManager.CanAfford(economy, "Barracks"));
        Check("the cap is read", ResourceManager.SupplyCap(economy) == 10);

        string snapshot = ResourceManager.Snapshot(economy);
        Check("the snapshot names every resource",
            snapshot.Contains("Minerals=150") && snapshot.Contains("Gas=50"));
        economy.SetGlobal("Gas", ValueBox.OfNumber(40));
        Check("the snapshot moves with a resource", ResourceManager.Snapshot(economy) != snapshot);

        Check("bank names are Player2 Minerals", ResourceManager.BankName(2, "Minerals") == "Player2 Minerals");
        Check("player 1 falls back to the bare global", ResourceManager.BankValue(economy, 1, "Minerals") == 150);
        Check("a player with no bank reads 0", ResourceManager.BankValue(economy, 2, "Minerals") == 0);
        ResourceManager.WriteBank(economy, 2, "minerals", 300);
        Check("player 2's bank is its own global", economy.GetGlobal("Player2 Minerals").AsNumber() == 300);
        Check("player 2's bank reads back", ResourceManager.BankValue(economy, 2, "Minerals") == 300);
        ResourceManager.WriteBank(economy, 2, "Minerals", -5);
        Check("a bank write clamps at 0", ResourceManager.BankValue(economy, 2, "Minerals") == 0);

        ProgramFile economyFile = Parse(
            "when game starts\n  set Resources to \"Credits, Ore\"\n  set SupplyUsedResource to \"Credits\"\n  set DefaultCostResource to \"Credits\"");
        ResourceManager.LoadData(economyFile);
        Check("the file replaces the list",
            ResourceManager.CanonicalNames.Count == 2 && ResourceManager.CanonicalNames[0] == "Credits");
        Check("a declared name canonicalises", ResourceManager.CanonicalOrName("credits") == "Credits");
        Check("a name the file dropped is no longer a resource", !ResourceManager.IsResource("Minerals"));
        Check("the file moves supply used", ResourceManager.SupplyUsedName == "Credits");
        Check("the file moves the default cost", ResourceManager.DefaultCostName == "Credits");
        ResourceManager.LoadData(null);
        Check("null restores the nine",
            ResourceManager.CanonicalNames.Count == 9 && ResourceManager.IsResource("mineral"));

        // ---- 13.7b: the words ----
        Check("when resources change",
            TriggerClassifier.Classify(Triggers("resources change")).Kind == TriggerKind.ResourceChanges);
        Check("when resource changes",
            TriggerClassifier.Classify(Triggers("resource changes")).Kind == TriggerKind.ResourceChanges);
        Check("when ResourcesChange",
            TriggerClassifier.Classify(Triggers("ResourcesChange")).Kind == TriggerKind.ResourceChanges);
        Check("when Minerals changes is still a variable",
            TriggerClassifier.Classify(Triggers("Minerals changes")).Kind == TriggerKind.VarChanges);
        Check("when Supply Used becomes 10 is a variable watch",
            TriggerClassifier.Classify(Triggers("Supply Used becomes 10")).Kind == TriggerKind.VarBecomes);

        ConditionNode afford = Conditions.Parse(Cond("can afford Barracks"));
        Check("can afford parses", afford.Kind == ConditionKind.CanAfford && afford.Thing == "Barracks");
        ConditionNode enough = Conditions.Parse(Cond("enough minerals for Barracks"));
        Check("enough parses the canonical resource",
            enough.Kind == ConditionKind.EnoughFor && enough.Resource == "Minerals" && enough.Thing == "Barracks");
        Check("enough with a two-word resource",
            Conditions.Parse(Cond("enough Supply Used for Barracks")).Resource == "SupplyUsed");
        Check("a resource comparison still parses",
            Conditions.Parse(Cond("Minerals is higher than 50")).Kind == ConditionKind.Higher);

        var resourceSheet = new SheetInstance { Variables = economy };
        var economyContext = new EventContext { Runtime = new EventRuntime(new NullEventWorld()), Sheet = resourceSheet };
        economy.SetGlobal("Minerals", ValueBox.OfNumber(200));
        economy.SetGlobal("Gas", ValueBox.OfNumber(50));
        economy.SetGlobal("SupplyUsed", ValueBox.OfNumber(0));
        Check("can afford evaluates",
            Conditions.Evaluate(Conditions.Parse(Cond("can afford Barracks")), economyContext));
        Check("enough evaluates",
            Conditions.Evaluate(Conditions.Parse(Cond("enough Minerals for Barracks")), economyContext));
        economy.SetGlobal("Minerals", ValueBox.OfNumber(20));
        Check("short of Minerals is not enough",
            !Conditions.Evaluate(Conditions.Parse(Cond("enough Minerals for Barracks")), economyContext));
        economy.SetGlobal("Minerals", ValueBox.OfNumber(200));
        Check("a building with no cost has enough",
            Conditions.Evaluate(Conditions.Parse(Cond("enough Minerals for Factory")), economyContext));

        SetNode supplySet = FirstSet("when scene starts\n  set Supply Used to 5");
        Check("set Supply Used writes SupplyUsed", supplySet != null && supplySet.Target.Name == "SupplyUsed");
        SetNode scoreSet = FirstSet("when scene starts\n  set Score to 0");
        Check("set Score is still a plain variable", scoreSet != null && scoreSet.Target.Name == "Score");
        Check("increase Supply Max names the canonical resource",
            Body("when scene starts\n  increase Supply Max by 8")[0].Statement is AddNode raised &&
            raised.Target.Name == "SupplyMax");
        Check("deduct from a resource names the canonical one",
            Body("when scene starts\n  deduct 5 from Supply Used")[0].Statement is DeductNode spent &&
            spent.Target.Name == "SupplyUsed");

        // ---- 13.7c-1: the order queue ----
        var orderVars = new EventVariables();
        var orderRuntime = new CaptureRuntime();
        var orders = orderRuntime.Orders;
        var soldier = new object();

        Check("a fresh unit is idle", orders.CurrentOrderName(soldier) == "idle" && !orders.HasOrders(soldier));
        var attackMove = new UnitOrder { Kind = UnitOrderKind.AttackMove, Name = "attack-move", TargetName = "Enemy" };
        orders.StartOrder(orderVars, orderRuntime, soldier, attackMove);
        Check("attack-move starts and is published",
            orders.CurrentOrderName(soldier) == "attack-move" &&
            orderVars.GetLocal(soldier, "current order").AsText() == "attack-move" &&
            orderVars.GetLocal(soldier, "order target").AsText() == "Enemy" &&
            orderVars.GetLocal(soldier, "order queue").AsNumber() == 1);
        Check("OrderStarts is raised with the canonical name",
            orderRuntime.Pushes.Count == 1 && orderRuntime.Pushes[0].Kind == TriggerKind.OrderStarts &&
            orderRuntime.Pushes[0].Name == "attack-move" && ReferenceEquals(orderRuntime.Pushes[0].Other, null));

        var move = new UnitOrder { Kind = UnitOrderKind.Move, Name = "move", TargetName = "there", HasPositionTarget = true };
        move.SetPoint(4, 0, -2);
        orders.AddOrder(orderVars, orderRuntime, soldier, move);
        Check("an appended order waits and does not re-raise starts",
            orders.OrderCount(soldier) == 2 && orderRuntime.Pushes.Count == 1 &&
            orders.OrderNames(soldier)[1] == "move" && move.HasPoint && move.PointX == 4 && move.PointZ == -2);

        orderRuntime.Pushes.Clear();
        Check("completing promotes the next order", orders.Complete(orderVars, orderRuntime, soldier) &&
            orders.CurrentOrderName(soldier) == "move" && orders.OrderCount(soldier) == 1);
        Check("complete raises OrderCompletes then OrderStarts",
            orderRuntime.Pushes.Count == 2 &&
            orderRuntime.Pushes[0].Kind == TriggerKind.OrderCompletes && orderRuntime.Pushes[0].Name == "attack-move" &&
            orderRuntime.Pushes[1].Kind == TriggerKind.OrderStarts && orderRuntime.Pushes[1].Name == "move");
        Check("completing the last order reads idle", orders.Complete(orderVars, orderRuntime, soldier) &&
            orders.CurrentOrderName(soldier) == "idle" && orders.OrderCount(soldier) == 0 &&
            !orders.Complete(orderVars, orderRuntime, soldier));

        orderRuntime.Pushes.Clear();
        orders.ReportPathBlocked(orderRuntime, soldier);
        Check("path blocked is raised even with no current order",
            orderRuntime.Pushes.Count == 1 && orderRuntime.Pushes[0].Kind == TriggerKind.PathBlocked &&
            orderRuntime.Pushes[0].Name == "move");

        orders.StartOrder(orderVars, orderRuntime, soldier, attackMove);
        orders.Stop(orderVars, soldier);
        Check("stop drops the queue and reads back as stop",
            orders.CurrentOrderName(soldier) == "stop" && orders.OrderCount(soldier) == 0 &&
            orders.OrderTargetName(soldier) == "" && !orders.IsHolding(soldier));
        orders.Hold(orderVars, soldier);
        Check("hold position reads back as hold", orders.IsHolding(soldier) && orders.CurrentOrderName(soldier) == "hold");
        orders.StartOrder(orderVars, orderRuntime, soldier, move);
        orders.Clear(orderVars, soldier);
        Check("clear orders is silent and leaves the unit idle",
            orders.CurrentOrderName(soldier) == "idle" && orders.OrderCount(soldier) == 0 && !orders.IsHolding(soldier));

        // pace and reach, in metres
        Check("no Speed walks at 1 m/s", OrderManager.MoveSpeedOf(orderVars, soldier) == 1.0);
        orderVars.SetLocal(soldier, "Speed", ValueBox.OfNumber(0.9));
        Check("my Speed sets the pace", OrderManager.MoveSpeedOf(orderVars, soldier) == 0.9);
        orderVars.SetLocal(soldier, "Speed", ValueBox.OfNumber(0));
        Check("a zero Speed falls back to the default", OrderManager.MoveSpeedOf(orderVars, soldier) == 1.0);

        Check("no declared range and no attack type is melee",
            OrderManager.DeclaredAttackRange(orderVars, soldier) == 0 &&
            OrderManager.AttackRangeOf(orderVars, soldier) == 0.5 &&
            OrderManager.StopDistanceFor(orderVars, soldier) == 0);
        orderVars.SetLocal(soldier, "attack type", ValueBox.OfText("ranged"));
        Check("a ranged unit reaches 3 m", OrderManager.IsRanged(orderVars, soldier) &&
            OrderManager.AttackRangeOf(orderVars, soldier) == 3.0 &&
            OrderManager.StopDistanceFor(orderVars, soldier) == 3.0);
        orderVars.SetLocal(soldier, "attack range", ValueBox.OfNumber(1.5));
        Check("a declared range wins", OrderManager.AttackRangeOf(orderVars, soldier) == 1.5 &&
            OrderManager.StopDistanceFor(orderVars, soldier) == 1.5);

        OrderManager.ApproachPoint(0, 0, 10, 0, 3, out double ax, out double az);
        Check("the approach point stops one range short", Math.Abs(ax - 7) < 1e-9 && Math.Abs(az) < 1e-9);
        OrderManager.ApproachPoint(0, 0, 2, 0, 3, out ax, out az);
        Check("a target inside the range is not walked past", Math.Abs(ax) < 1e-9 && Math.Abs(az) < 1e-9);

        // rally points
        var barracks = new object();
        Check("a building starts with no rally", !orders.HasRallyPoint(barracks));
        orders.SetRallyPoint(barracks, null, "there", true, 3, 0, 5);
        orders.RallyPointPositionOf(barracks, out double rx, out double ry, out double rz);
        Check("a clicked rally keeps its point", orders.HasRallyPoint(barracks) && orders.RallyHasPointOf(barracks) &&
            orders.RallyTargetNameOf(barracks) == "there" && rx == 3 && ry == 0 && rz == 5 &&
            ReferenceEquals(orders.RallyPointOf(barracks), null));
        orders.Destroyed(barracks);
        Check("destroying drops the rally", !orders.HasRallyPoint(barracks));

        // ---- 13.7c-2: the order verbs parse ----
        ActionSpec attack = Actions.Parse(Raw("attack Enemy"));
        Check("attack parses with its target", attack.Verb == ActionVerb.Attack && attack.Thing == "Enemy");
        ActionSpec attackTo = Actions.Parse(Raw("attack to Enemy"));
        Check("attack to also parses", attackTo.Verb == ActionVerb.Attack && attackTo.Thing == "Enemy");
        ActionSpec attackMoveDash = Actions.Parse(Raw("attack-move to Enemy"));
        Check("attack-move parses",
            attackMoveDash.Verb == ActionVerb.AttackMove && attackMoveDash.Thing == "Enemy");
        ActionSpec attackMoveSpaced = Actions.Parse(Raw("attack move to there"));
        Check("attack move parses without the hyphen",
            attackMoveSpaced.Verb == ActionVerb.AttackMove && attackMoveSpaced.Thing == "there");
        ActionSpec gather = Actions.Parse(Raw("gather MineralField"));
        Check("gather parses", gather.Verb == ActionVerb.Gather && gather.Thing == "MineralField");
        ActionSpec repair = Actions.Parse(Raw("repair Tank"));
        Check("repair parses", repair.Verb == ActionVerb.Repair && repair.Thing == "Tank");
        Check("a bare stop is the RTS cancel",
            Actions.Parse(Raw("stop")).Verb == ActionVerb.StopOrder &&
            Actions.Parse(Raw("stop moving")).Verb == ActionVerb.StopMoving);
        Check("hold position parses",
            Actions.Parse(Raw("hold position")).Verb == ActionVerb.HoldPosition);
        Check("add order to queue parses",
            Actions.Parse(Raw("add order to queue")).Verb == ActionVerb.AddOrderToQueue);
        Check("clear orders parses", Actions.Parse(Raw("clear orders")).Verb == ActionVerb.ClearOrders);
        Check("the order verbs are allowed on a selection",
            SelectionInfo.AllowsOrderScope(ActionVerb.Attack) &&
            SelectionInfo.AllowsOrderScope(ActionVerb.AttackMove) &&
            SelectionInfo.AllowsOrderScope(ActionVerb.Gather) &&
            SelectionInfo.AllowsOrderScope(ActionVerb.Repair) &&
            SelectionInfo.AllowsOrderScope(ActionVerb.StopOrder) &&
            SelectionInfo.AllowsOrderScope(ActionVerb.HoldPosition) &&
            SelectionInfo.AllowsOrderScope(ActionVerb.AddOrderToQueue) &&
            SelectionInfo.AllowsOrderScope(ActionVerb.ClearOrders));
        Check("a chase is allowed on a selection", SelectionInfo.AllowsOrderScope(ActionVerb.MoveToward));
        Check("a selected chase keeps its target and its wall work",
            Actions.Parse(Raw("selected units move toward Player speed 2 around walls facing forward")) is ActionSpec selectedChase &&
            selectedChase.Verb == ActionVerb.Selected && selectedChase.Scope == SelectionOrderScope.Units &&
            Actions.Parse(selectedChase.OrderWords) is ActionSpec chaseOrder &&
            chaseOrder.Verb == ActionVerb.MoveToward && chaseOrder.Thing == "Player" &&
            chaseOrder.Number == 2 && chaseOrder.AroundWalls && chaseOrder.Facing);

        // ---- 13.7c-2: a new order forgets the walk the previous one owned ----
        var walkSheet = new SheetInstance();
        walkSheet.WalkOrder = attackMove;
        walkSheet.WalkCompletesOrder = true;
        walkSheet.ArrivalPointSet = true;
        walkSheet.OrderHandled = attackMove;
        walkSheet.ForgetOrderWalk();
        Check("forgetting the order walk drops the walk, its arrival and the handled order",
            walkSheet.WalkOrder == null && !walkSheet.WalkCompletesOrder && walkSheet.WalkTarget == null &&
            !walkSheet.ArrivalPointSet && walkSheet.OrderHandled == null);
        walkSheet.WalkOrder = move;
        walkSheet.WalkCompletesOrder = true;
        Check("the next order starts from a clean walk",
            ReferenceEquals(walkSheet.WalkOrder, move) && walkSheet.WalkCompletesOrder && walkSheet.OrderHandled == null);

        // ---- 13.7c-3: the order queue's edges classify ----
        TriggerDescriptor orderDone = TriggerClassifier.Classify(Triggers("order completes"));
        Check("when order completes names no order",
            orderDone.Kind == TriggerKind.OrderCompletes && orderDone.RequireName == "");
        TriggerDescriptor namedDone = TriggerClassifier.Classify(Triggers("attack-move order completes"));
        TriggerDescriptor namedRepair = TriggerClassifier.Classify(Triggers("repair order completes"));
        Check("when <order> order completes keeps the order's name",
            namedDone.Kind == TriggerKind.OrderCompletes && namedDone.RequireName == "attack-move" &&
            namedRepair.Kind == TriggerKind.OrderCompletes && namedRepair.RequireName == "repair");
        TriggerDescriptor queuedStart = TriggerClassifier.Classify(Triggers("queued order starts"));
        Check("when queued order starts is the start edge",
            queuedStart.Kind == TriggerKind.OrderStarts && queuedStart.RequireName == "");
        Check("the order edges are not read as variable watches",
            orderDone.Kind != TriggerKind.VarChanges && orderDone.Kind != TriggerKind.VarBecomes &&
            TriggerClassifier.Classify(Triggers("order completes and my Health is higher than 0")).Kind ==
                TriggerKind.OrderCompletes);

        // ---- 13.7b: the stockpile is per sheet ----
        var sheetA = new SheetInstance();
        var sheetB = new SheetInstance();
        var ctxA = new EventContext { Runtime = new EventRuntime(new NullEventWorld()), Sheet = sheetA };
        var ctxB = new EventContext { Runtime = ctxA.Runtime, Sheet = sheetB };
        Check("two sheets keep their own variable store", !ReferenceEquals(sheetA.Variables, sheetB.Variables));
        ctxA.Write(new VariableValue { Name = "Minerals" }, ValueBox.OfNumber(100));
        Check("the writer reads its own stockpile",
            ctxA.Read(new VariableValue { Name = "Minerals" }).AsNumber() == 100);
        Check("the other sheet still reads 0",
            ctxB.Read(new VariableValue { Name = "Minerals" }).AsNumber() == 0);
        Check("and the two snapshots differ",
            ResourceManager.Snapshot(sheetA.Variables) != ResourceManager.Snapshot(sheetB.Variables));

        // ---- 13.7c-4: the right-click table ----
        Check("the right-click table answers every target",
            RightClickOrders.Table.Length == 6 &&
            RightClickOrders.RuleFor(RightClickTarget.Enemy) == DefaultOrderKind.Attack &&
            RightClickOrders.RuleFor(RightClickTarget.Ground) == DefaultOrderKind.Move &&
            RightClickOrders.RuleFor(RightClickTarget.ResourceNode) == DefaultOrderKind.Gather &&
            RightClickOrders.RuleFor(RightClickTarget.Friendly) == DefaultOrderKind.Repair &&
            RightClickOrders.RuleFor(RightClickTarget.OwnBuilding) == DefaultOrderKind.None &&
            RightClickOrders.RuleFor(RightClickTarget.Nothing) == DefaultOrderKind.None);
        Check("a click that hit nothing is nothing, a miss with a point is ground",
            RightClickOrders.Classify(false, false, false, false, false) == RightClickTarget.Nothing &&
            RightClickOrders.Classify(false, true, false, false, false) == RightClickTarget.Ground);
        Check("a resource node answers before the team test",
            RightClickOrders.Classify(true, true, false, false, true) == RightClickTarget.ResourceNode);
        Check("the declared enemy answers before the team test",
            RightClickOrders.Classify(true, true, false, true, false, hostile: true) == RightClickTarget.Enemy);
        Check("a fog-hidden actor reads as ground, or nothing when the click missed",
            RightClickOrders.Classify(true, true, false, false, false, hidden: true) == RightClickTarget.Ground &&
            RightClickOrders.Classify(true, false, false, false, false, hidden: true) == RightClickTarget.Nothing);
        Check("a building is yours or theirs, a unit is a friendly or an enemy",
            RightClickOrders.Classify(true, true, true, true, false) == RightClickTarget.OwnBuilding &&
            RightClickOrders.Classify(true, true, true, false, false) == RightClickTarget.Enemy &&
            RightClickOrders.Classify(true, true, false, true, false) == RightClickTarget.Friendly &&
            RightClickOrders.Classify(true, true, false, false, false) == RightClickTarget.Enemy);
        Check("Resolve: nothing selected, or nothing under the cursor, orders nothing",
            RightClickOrders.Resolve(false, false, false, RightClickTarget.Enemy) == DefaultOrderKind.None &&
            RightClickOrders.Resolve(true, false, false, RightClickTarget.Nothing) == DefaultOrderKind.None);
        Check("Resolve: a standing building sets a rally point, a lifted one takes the unit rules",
            RightClickOrders.Resolve(true, true, false, RightClickTarget.Enemy) == DefaultOrderKind.Rally &&
            RightClickOrders.Resolve(true, true, true, RightClickTarget.Ground) == DefaultOrderKind.Move);
        Check("Resolve: a healthy ally is not walked to, a damaged one is repaired",
            RightClickOrders.Resolve(true, false, false, RightClickTarget.Friendly, targetDamaged: false) ==
                DefaultOrderKind.None &&
            RightClickOrders.Resolve(true, false, false, RightClickTarget.Friendly, targetDamaged: true) ==
                DefaultOrderKind.Repair);
        Check("an appended click waits behind a running order, a replacing one walks now",
            !RightClickOrders.StartsWalkNow(true, true) && RightClickOrders.StartsWalkNow(true, false) &&
            RightClickOrders.StartsWalkNow(false, true));
        Check("the table's order names are the queue's canonical words",
            RightClickOrders.OrderName(DefaultOrderKind.Move) == "move" &&
            RightClickOrders.OrderName(DefaultOrderKind.Attack) == "attack" &&
            RightClickOrders.OrderName(DefaultOrderKind.Gather) == "gather" &&
            RightClickOrders.OrderName(DefaultOrderKind.Repair) == "repair" &&
            RightClickOrders.OrderName(DefaultOrderKind.Rally) == "rally" &&
            RightClickOrders.OrderName(DefaultOrderKind.None) == "");

        // ---- 13.7c-4: the two halves of the enemy test, from each actor's own sheet ----
        var nodeVars = new EventVariables();
        var nodeActor = new object();
        nodeVars.SetLocal(nodeActor, "NodeAmount", ValueBox.OfNumber(1500));
        Check("a node is tagged by its amount", RightClickOrders.IsResourceNode(nodeVars, nodeActor));
        nodeVars.SetLocal(nodeActor, "NodeAmount", ValueBox.OfNumber(0));
        Check("an exhausted node is not a node", !RightClickOrders.IsResourceNode(nodeVars, nodeActor));
        var meVars = new EventVariables();
        var meActor = new object();
        var enemyVars = new EventVariables();
        var enemyActor = new object();
        enemyVars.SetLocal(enemyActor, "Hostile", ValueBox.OfBoolean(true));
        Check("a hostile actor is my declared enemy, a friendly is not",
            RightClickOrders.IsDeclaredEnemy(meVars, meActor, enemyVars, enemyActor) &&
            !RightClickOrders.IsDeclaredEnemy(meVars, meActor, meVars, meActor));
        var hostileMe = new EventVariables();
        hostileMe.SetLocal(meActor, "Hostile", ValueBox.OfBoolean(true));
        Check("two hostile actors stay on one side",
            !RightClickOrders.IsDeclaredEnemy(hostileMe, meActor, enemyVars, enemyActor));
        Check("an unauthored scene reads as one team",
            RightClickOrders.SamePlayerAs(meVars, meActor, enemyVars, enemyActor));
        enemyVars.SetLocal(enemyActor, "Player", ValueBox.OfNumber(1));
        Check("a written `my Player` splits the teams",
            !RightClickOrders.SamePlayerAs(meVars, meActor, enemyVars, enemyActor) &&
            RightClickOrders.PlayerOf(enemyVars, enemyActor) == 1);
        var hurtVars = new EventVariables();
        var hurtActor = new object();
        hurtVars.SetLocal(hurtActor, "Health", ValueBox.OfNumber(40));
        hurtVars.SetLocal(hurtActor, "MaxHealth", ValueBox.OfNumber(60));
        Check("a lost-health actor is damaged, a full one is not",
            RightClickOrders.IsDamaged(hurtVars, hurtActor));
        hurtVars.SetLocal(hurtActor, "Health", ValueBox.OfNumber(60));
        Check("a full-health actor needs no repair", !RightClickOrders.IsDamaged(hurtVars, hurtActor));

        // ---- 13.7c-4: formation slots ----
        double slotX;
        double slotZ;
        Formations.Slot(FormationKind.Line, 0, 3, 1, 0, 1, out slotX, out slotZ);
        Check("a line spreads across the heading",
            Math.Abs(slotX + 1) < 1e-9 && Math.Abs(slotZ) < 1e-9);
        Formations.Slot(FormationKind.Line, 2, 3, 1, 0, 1, out slotX, out slotZ);
        Check("the other end of the line mirrors it", Math.Abs(slotX - 1) < 1e-9 && Math.Abs(slotZ) < 1e-9);
        Formations.Slot(FormationKind.Column, 2, 3, 1, 0, 1, out slotX, out slotZ);
        Check("a column steps straight back along the heading",
            Math.Abs(slotX) < 1e-9 && Math.Abs(slotZ + 2) < 1e-9);
        Formations.Slot(FormationKind.Wedge, 1, 3, 1, 0, 1, out slotX, out slotZ);
        Check("a wedge steps back and out", Math.Abs(slotX - 1) < 1e-9 && Math.Abs(slotZ + 1) < 1e-9);
        Formations.Slot(FormationKind.Line, 0, 1, 1, 0, 1, out slotX, out slotZ);
        Check("a lone unit takes no slot", slotX == 0 && slotZ == 0);
        Formations.Slot(FormationKind.Line, 5, 3, 1, 0, 1, out slotX, out slotZ);
        Check("an index outside the group takes no slot", slotX == 0 && slotZ == 0);
        Formations.Slot(FormationKind.Wedge, 1, 3, 0, 0, 1, out slotX, out slotZ);
        Check("no spacing takes no slot", slotX == 0 && slotZ == 0);
        var formationVars = new EventVariables();
        var formationActor = new object();
        Check("the default shape is a line one grid cell apart",
            Formations.KindFrom(formationVars, formationActor) == FormationKind.Line &&
            Formations.SpacingFrom(formationVars, formationActor) == Formations.DefaultSpacing);
        formationVars.SetLocal(formationActor, "Formation", ValueBox.OfText("column"));
        formationVars.SetLocal(formationActor, "FormationSpacing", ValueBox.OfNumber(1.5));
        Check("the unit's own Formation and spacing win",
            Formations.KindFrom(formationVars, formationActor) == FormationKind.Column &&
            Formations.SpacingFrom(formationVars, formationActor) == 1.5);
        Check("the written words name the shapes",
            Formations.TryParse("v", out FormationKind wedgeKind) && wedgeKind == FormationKind.Wedge &&
            Formations.TryParse("file", out FormationKind fileKind) && fileKind == FormationKind.Column &&
            Formations.TryParse("row", out FormationKind rowKind) && rowKind == FormationKind.Line &&
            !Formations.TryParse("banana", out FormationKind unknownKind) &&
            unknownKind == FormationKind.Line &&
            Formations.Name(FormationKind.Wedge) == "wedge" &&
            Formations.Name(FormationKind.Column) == "column" &&
            Formations.Name(FormationKind.Line) == "line");

        // ---- 13.7c-5: the rally point verb and its read-backs ----
        ActionSpec rallyThere = Actions.Parse(Raw("set rally point to there"));
        Check("set rally point to there parses as the rally verb",
            rallyThere.Verb == ActionVerb.SetRallyPoint && rallyThere.Thing == "there");
        ActionSpec rallyNearest = Actions.Parse(Raw("set rally point to nearest Enemy"));
        Check("set rally point takes a qualified target",
            rallyNearest.Verb == ActionVerb.SetRallyPoint && rallyNearest.Thing == "nearest Enemy");
        var rallyVars = new EventVariables();
        var rallyBuilding = new object();
        var rallyOrders = new OrderManager();
        rallyOrders.SetRallyPoint(rallyBuilding, null, "there", true, 3, 0, 5, rallyVars);
        Check("a clicked rally publishes its spot",
            rallyVars.GetLocal(rallyBuilding, "rally target").AsText() == "there" &&
            rallyVars.GetLocal(rallyBuilding, "rally point").AsNumber() == 1 &&
            rallyVars.GetLocal(rallyBuilding, "rally x").AsNumber() == 3 &&
            rallyVars.GetLocal(rallyBuilding, "rally z").AsNumber() == 5 &&
            rallyOrders.HasRallyPoint(rallyBuilding) && rallyOrders.RallyHasPointOf(rallyBuilding));
        var someEnemy = new object();
        rallyOrders.SetRallyPoint(rallyBuilding, someEnemy, "Enemy", rallyVars);
        Check("an actor rally keeps its name and drops the spot",
            rallyVars.GetLocal(rallyBuilding, "rally target").AsText() == "Enemy" &&
            rallyVars.GetLocal(rallyBuilding, "rally point").AsNumber() == 0 &&
            ReferenceEquals(rallyOrders.RallyPointOf(rallyBuilding), someEnemy) &&
            rallyOrders.RallyTargetNameOf(rallyBuilding) == "Enemy" &&
            !rallyOrders.RallyHasPointOf(rallyBuilding));
        Check("a building with no rally has no published target",
            !rallyOrders.HasRallyPoint(new object()));

        // the no-hit pointer: nothing under it means no rally spot, not the origin
        Check("a pointer over nothing has no rally spot to store",
            !EventRuntime.TryTherePoint(new NullEventWorld(), out Misty.Vector3 rallySpot) &&
            rallySpot.x == 0 && rallySpot.y == 0 && rallySpot.z == 0 &&
            !EventRuntime.TryTherePoint(null, out Misty.Vector3 noWorld));

        // ---- `look at there from camera`: the parser reads the `from` origin, and the heading
        // comes from the camera ground point instead of the actor's own position ----
        ActionSpec lookThere = Actions.Parse(Raw("look at there"));
        Check("look at there has no from origin",
            lookThere.Verb == ActionVerb.LookAt && lookThere.Thing == "there" &&
            string.IsNullOrEmpty(lookThere.To));
        ActionSpec lookFromCamera = Actions.Parse(Raw("look at there from camera"));
        Check("look at there from camera parses the from origin",
            lookFromCamera.Verb == ActionVerb.LookAt && lookFromCamera.Thing == "there" &&
            lookFromCamera.To == "camera");
        ActionSpec lookFromActor = Actions.Parse(Raw("look at Player from AimOrigin"));
        Check("look at <thing> from <actor> parses the from origin",
            lookFromActor.Verb == ActionVerb.LookAt && lookFromActor.Thing == "Player" &&
            lookFromActor.To == "AimOrigin");
        Misty.Vector3 camSpot = EventRuntime.CameraGroundPoint(
            new Misty.Vector3(5f, 10f, 0f), new Misty.Vector3(0f, -1f, 0f));
        Check("a straight-down camera lands on the ground under it",
            Math.Abs(camSpot.x - 5f) < 0.0001f && Math.Abs(camSpot.y) < 0.0001f &&
            Math.Abs(camSpot.z) < 0.0001f);
        Misty.Vector3 tiltedSpot = EventRuntime.CameraGroundPoint(
            new Misty.Vector3(0f, 10f, -5f), new Misty.Vector3(0f, -1f, 1f));
        Check("a tilted camera lands where its view ray meets the ground",
            Math.Abs(tiltedSpot.x) < 0.0001f && Math.Abs(tiltedSpot.y) < 0.0001f &&
            Math.Abs(tiltedSpot.z - 5f) < 0.0001f);
        Misty.Vector3 lookTarget = new Misty.Vector3(5f, 0f, 3f);
        Misty.Vector3 actorSpot = new Misty.Vector3(0f, 0f, 0f);
        Misty.Vector3 cameraHeading = EventRuntime.LookAtHeading(
            lookTarget, actorSpot, true, camSpot);
        Check("the from camera heading comes from the camera ground point, not the actor",
            Math.Abs(cameraHeading.x) < 0.0001f && Math.Abs(cameraHeading.y) < 0.0001f &&
            Math.Abs(cameraHeading.z - 3f) < 0.0001f);
        Misty.Vector3 actorHeading = EventRuntime.LookAtHeading(
            lookTarget, actorSpot, false, camSpot);
        Check("without a from origin the heading still comes from the actor",
            Math.Abs(actorHeading.x - 5f) < 0.0001f && Math.Abs(actorHeading.y) < 0.0001f &&
            Math.Abs(actorHeading.z - 3f) < 0.0001f);

        // ---- 13.7d: the three build statements parse and act ----
        Check("the three build statements keep their nodes",
            Body("when scene starts\n  set build progress to 10")[0].Statement is SetBuildProgressNode &&
            Body("when scene starts\n  add 25 to build progress")[0].Statement is AddBuildProgressNode &&
            Body("when scene starts\n  set build time to 3 seconds")[0].Statement is SetBuildTimeNode &&
            Body("when scene starts\n  set build time of Barracks to 3 seconds")[0].Statement is SetBuildTimeNode);
        var construction = new ConstructionManager();
        var buildVars = new EventVariables();
        var buildActor = new object();
        construction.SetProgress(buildVars, buildActor, 40);
        Check("progress stores and mirrors",
            construction.ProgressOf(buildActor) == 40 &&
            buildVars.GetLocal(buildActor, "build progress").AsNumber() == 40 &&
            construction.IsUnderConstruction(buildActor));
        construction.SetProgress(buildVars, buildActor, 250);
        Check("progress clamps at the completion mark",
            construction.ProgressOf(buildActor) == ConstructionManager.CompleteAt &&
            !construction.IsUnderConstruction(buildActor));
        construction.SetProgress(buildVars, buildActor, -20);
        Check("progress never goes below zero", construction.ProgressOf(buildActor) == 0);
        var sceneBuilding = new object();
        construction.AddProgress(buildVars, sceneBuilding, 30);
        construction.AddProgress(buildVars, sceneBuilding, 20);
        Check("add accumulates on a building the runtime never placed",
            construction.ProgressOf(sceneBuilding) == 50 &&
            buildVars.GetLocal(sceneBuilding, "build progress").AsNumber() == 50);
        construction.Destroyed(buildVars, sceneBuilding);
        Check("destroying drops progress and its mirror",
            !construction.IsBuilding(sceneBuilding) && !buildVars.HasLocal(sceneBuilding, "build progress"));

        var production = new ProductionManager();
        var timeVars = new EventVariables();
        var barracksActor = new object();
        production.SetBuildTime(timeVars, barracksActor, "Barracks", 12);
        Check("build time stores and mirrors",
            production.BuildTimeOf(barracksActor) == 12 &&
            timeVars.GetLocal(barracksActor, "build time").AsNumber() == 12 &&
            production.HasQueue(barracksActor) && production.QueueCount(barracksActor) == 0);
        production.SetBuildTime(timeVars, barracksActor, "Barracks", -5);
        Check("a negative build time clamps to zero", production.BuildTimeOf(barracksActor) == 0);
        Check("build time comes from the unit, the building, the global, then five seconds",
            ProductionManager.ResolveBuildTime(timeVars, "Marine", "Barracks") == ProductionManager.DefaultBuildTime);
        timeVars.SetGlobal("ProductionBuildTime", ValueBox.OfNumber(7));
        bool globalTime = ProductionManager.ResolveBuildTime(timeVars, "Marine", "Barracks") == 7;
        timeVars.SetGlobal("BarracksBuildTime", ValueBox.OfNumber(9));
        bool buildingTime = ProductionManager.ResolveBuildTime(timeVars, "Marine", "Barracks") == 9;
        timeVars.SetGlobal("MarineBuildTime", ValueBox.OfNumber(4));
        Check("the build-time chain reads data first",
            globalTime && buildingTime &&
            ProductionManager.ResolveBuildTime(timeVars, "Marine", "Barracks") == 4);

        // ---- 13.7d: the build-progress condition reads the multi-word mirror ----
        ConditionNode buildCond = Conditions.Parse(Cond("build progress is higher than 100"));
        Check("build progress is higher than reads the whole mirror name",
            buildCond.Kind == ConditionKind.Higher && buildCond.Target != null &&
            buildCond.Target.Name == "build progress");
        ConditionNode myBuildCond = Conditions.Parse(Cond("my build progress is lower than 99"));
        Check("the my form reads the same local",
            myBuildCond.Kind == ConditionKind.Lower && myBuildCond.Target.Name == "build progress" &&
            (myBuildCond.Target.Owner == "my" || myBuildCond.Target.Owner == "me"));
        ConditionNode orderCond = Conditions.Parse(Cond("my current order is attack-move"));
        Check("the order read-back reads its whole name too",
            orderCond.Kind == ConditionKind.Equal && orderCond.Target.Name == "current order");
        ConditionNode healthCond = Conditions.Parse(Cond("my health is lower than 25"));
        Check("a one-word name is unchanged",
            healthCond.Target.Name == "health" && healthCond.Kind == ConditionKind.Lower);

        // ---- 13.7d: placement grid and the construction edge ----
        Check("cells snap and the size falls back to 0.64 m",
            ConstructionManager.SnapToGrid(1.3, 1) == 1.5 && ConstructionManager.SnapToGrid(-0.2, 1) == -0.5 &&
            ConstructionManager.ResolveGridSize(null, false, 0) == ConstructionManager.DefaultGridSize &&
            ConstructionManager.ResolveGridSize(null, true, 2) == 2);
        var grid = new ConstructionManager();
        var gridVars = new EventVariables();
        var hallA = new object();
        var hallB = new object();
        Check("a footprint reserves its cell and keeps it free for its owner",
            grid.TryReserveCells(hallA, "Barracks", gridVars, 0.5, 0.5, 1) &&
            !grid.CanReserveCells(hallB, "Barracks", gridVars, 0.5, 0.5, 1) &&
            grid.CanReserveCells(hallA, "Barracks", gridVars, 0.5, 0.5, 1));
        gridVars.SetGlobal("BarracksGridWidth", ValueBox.OfNumber(2));
        Check("a wide footprint refuses a cell someone holds",
            !grid.CanReserveCells(hallB, "Barracks", gridVars, 0.5, 0.5, 1));
        grid.ReleaseCells(hallA);
        Check("a wide footprint spans two cells and blocks the next one",
            grid.TryReserveCells(hallB, "Barracks", gridVars, 0.5, 0.5, 1) &&
            !grid.CanReserveCells(hallA, "Barracks", gridVars, 1.5, 0.5, 1));
        Check("released cells are free again", grid.CanReserveCells(hallB, "Barracks", gridVars, 0.5, 0.5, 1));

        var edgeRuntime = new CaptureRuntime();
        var edgeVars = new EventVariables();
        var placed = new object();
        grid.RegisterPlaced(placed, "Barracks", edgeVars);
        grid.SetProgress(edgeVars, placed, 60);
        grid.Tick(edgeRuntime);
        bool belowComplete = edgeRuntime.Pushes.Count == 0;
        grid.SetProgress(edgeVars, placed, 100);
        grid.Tick(edgeRuntime);
        grid.Tick(edgeRuntime);
        Check("construction completes once, naming the template",
            belowComplete && edgeRuntime.Pushes.Count == 1 &&
            edgeRuntime.Pushes[0].Kind == TriggerKind.ConstructionCompleted &&
            edgeRuntime.Pushes[0].Material == "Barracks" &&
            ReferenceEquals(edgeRuntime.Pushes[0].Other, placed));
        edgeRuntime.Pushes.Clear();
        grid.SetProgress(edgeVars, placed, 40);
        grid.SetProgress(edgeVars, placed, 100);
        grid.Tick(edgeRuntime);
        Check("a building lowered and refilled completes again", edgeRuntime.Pushes.Count == 1);
        Check("cancel drops the progress and frees the footprint",
            grid.Cancel(edgeVars, placed) && !grid.IsBuilding(placed) &&
            !edgeVars.HasLocal(placed, "build progress"));

        // ---- 13.7d: the training queue and its three edges ----
        var training = new ProductionManager();
        var trainRuntime = new CaptureRuntime();
        var hall = new object();
        var trainVars = new EventVariables();
        Check("an idle queue starts training at once",
            training.Enqueue(trainVars, trainRuntime, hall, "Barracks", "Marine") &&
            training.QueueCount(hall) == 1 && training.CurrentUnit(hall) == "Marine" &&
            trainRuntime.Pushes.Count == 1 &&
            trainRuntime.Pushes[0].Kind == TriggerKind.TrainingStarted &&
            trainRuntime.Pushes[0].Name == "Marine" && trainRuntime.Pushes[0].Material == "Barracks");
        trainRuntime.Pushes.Clear();
        training.Tick(trainRuntime, 0);
        training.Tick(trainRuntime, 4);
        bool stillTraining = trainRuntime.Pushes.Count == 0 && training.QueueCount(hall) == 1;
        training.Tick(trainRuntime, 5);
        Check("the tick finishes a unit at its time and empties the queue",
            stillTraining && training.QueueCount(hall) == 0 &&
            trainRuntime.Pushes.Count == 2 &&
            trainRuntime.Pushes[0].Kind == TriggerKind.TrainingFinished &&
            trainRuntime.Pushes[0].Name == "Marine" &&
            trainRuntime.Pushes[1].Kind == TriggerKind.ProductionQueueEmpty &&
            trainRuntime.Pushes[1].Material == "Barracks");
        trainRuntime.Pushes.Clear();
        training.Enqueue(trainVars, trainRuntime, hall, "Barracks", "Marine");
        training.Enqueue(trainVars, trainRuntime, hall, "Barracks", "Firebat");
        trainRuntime.Pushes.Clear();
        training.Tick(trainRuntime, 11);
        Check("the next queued unit starts when the first finishes",
            training.QueueCount(hall) == 1 && training.CurrentUnit(hall) == "Firebat" &&
            trainRuntime.Pushes.Count == 2 &&
            trainRuntime.Pushes[0].Kind == TriggerKind.TrainingFinished &&
            trainRuntime.Pushes[0].Name == "Marine" &&
            trainRuntime.Pushes[1].Kind == TriggerKind.TrainingStarted &&
            trainRuntime.Pushes[1].Name == "Firebat");
        trainVars.SetGlobal("BarracksQueueCap", ValueBox.OfNumber(1));
        Check("a full queue refuses the order", !training.CanEnqueue(trainVars, hall));
        training.SetPaused(hall, true);
        trainRuntime.Pushes.Clear();
        training.Tick(trainRuntime, 40);
        Check("a paused building trains nothing",
            training.QueueCount(hall) == 1 && trainRuntime.Pushes.Count == 0);
        training.SetPaused(hall, false);
        trainRuntime.Pushes.Clear();
        bool cancelled = training.Cancel(trainRuntime, hall, "");
        Check("cancelling the current order empties the queue",
            cancelled && training.QueueCount(hall) == 0 &&
            trainRuntime.Pushes.Count == 1 &&
            trainRuntime.Pushes[0].Kind == TriggerKind.ProductionQueueEmpty);

        ActionSpec placeSpec = Actions.Parse(Raw("place Barracks at Mouse on grid"));
        Check("place parses with a grid",
            placeSpec.Verb == ActionVerb.Place && placeSpec.Thing == "Barracks" &&
            placeSpec.To == "Mouse" && placeSpec.OnGrid && !placeSpec.HasGridSize);
        ActionSpec sizedPlace = Actions.Parse(Raw("place Barracks at there on grid by 2"));
        Check("place by n parses its cell size",
            sizedPlace.Verb == ActionVerb.Place && sizedPlace.To == "there" &&
            sizedPlace.HasGridSize && sizedPlace.GridSize == 2);
        ActionSpec trainSpec = Actions.Parse(Raw("train Marine at Barracks"));
        Check("train parses its unit and building",
            trainSpec.Verb == ActionVerb.Train && trainSpec.Thing == "Marine" && trainSpec.To == "Barracks");
        ActionSpec bareTrain = Actions.Parse(Raw("train Marine"));
        Check("train without at means the acting building",
            bareTrain.Verb == ActionVerb.Train && bareTrain.Thing == "Marine" && bareTrain.To == "");

        TriggerDescriptor tComplete = TriggerClassifier.Classify(Triggers("construction completes"));
        TriggerDescriptor tNamed = TriggerClassifier.Classify(Triggers("Barracks construction completes"));
        Check("construction completes classifies",
            tComplete.Kind == TriggerKind.ConstructionCompleted && tComplete.RequireName == "" &&
            tNamed.Kind == TriggerKind.ConstructionCompleted && tNamed.RequireName == "Barracks");
        TriggerDescriptor tFinish = TriggerClassifier.Classify(Triggers("Barracks finishes training Marine"));
        TriggerDescriptor tStart = TriggerClassifier.Classify(Triggers("Barracks starts producing Marine"));
        Check("training edges classify their building and unit",
            tFinish.Kind == TriggerKind.TrainingFinished && tFinish.RequireName == "Barracks" &&
            tFinish.RequireUnit == "Marine" &&
            tStart.Kind == TriggerKind.TrainingStarted && tStart.RequireName == "Barracks" &&
            tStart.RequireUnit == "Marine");
        TriggerDescriptor tEmpty = TriggerClassifier.Classify(Triggers("production queue is empty"));
        Check("an empty production queue classifies", tEmpty.Kind == TriggerKind.ProductionQueueEmpty);
        Check("an enemy chat line is not a construction edge", TriggerClassifier.Classify(Triggers("rg is clicked")).Kind == TriggerKind.Clicked);

        ActionSpec cancelBuild = Actions.Parse(Raw("cancel build"));
        ActionSpec cancelBuildNamed = Actions.Parse(Raw("cancel build Barracks"));
        Check("cancel build parses with and without a building",
            cancelBuild.Verb == ActionVerb.CancelBuild && cancelBuild.Thing == "" &&
            cancelBuildNamed.Verb == ActionVerb.CancelBuild && cancelBuildNamed.Thing == "Barracks");
        ActionSpec cancelTraining = Actions.Parse(Raw("cancel training Marine"));
        ActionSpec cancelTrainingAt = Actions.Parse(Raw("cancel training Marine at Barracks"));
        Check("cancel training parses its unit and building",
            cancelTraining.Verb == ActionVerb.CancelTraining && cancelTraining.Thing == "Marine" &&
            cancelTraining.To == "" && cancelTrainingAt.Verb == ActionVerb.CancelTraining &&
            cancelTrainingAt.Thing == "Marine" && cancelTrainingAt.To == "Barracks");
        Check("a bare cancel is not an action", Actions.Parse(Raw("cancel")).Verb == ActionVerb.Unknown);

        var queue2 = new ProductionManager();
        var runtime2 = new CaptureRuntime();
        var site = new object();
        var vars2 = new EventVariables();
        queue2.Enqueue(vars2, runtime2, site, "Barracks", "Marine");
        queue2.Enqueue(vars2, runtime2, site, "Barracks", "Firebat");
        runtime2.Pushes.Clear();
        bool droppedLater = queue2.Cancel(runtime2, site, "Firebat");
        Check("cancelling a later order keeps the queue and raises nothing",
            droppedLater && queue2.QueueCount(site) == 1 && queue2.CurrentUnit(site) == "Marine" &&
            runtime2.Pushes.Count == 0);
        Check("cancelling a unit it never queued is refused", !queue2.Cancel(runtime2, site, "Wraith"));

        var siteGrid = new ConstructionManager();
        var siteVars = new EventVariables();
        var siteA = new object();
        siteGrid.TryReserveCells(siteA, "Barracks", siteVars, 0.5, 0.5, 1);
        siteGrid.RegisterPlaced(siteA, "Barracks", siteVars);
        Check("cancelling a build frees its cell for the next site",
            siteGrid.Cancel(siteVars, siteA) &&
            siteGrid.CanReserveCells(new object(), "Barracks", siteVars, 0.5, 0.5, 1));
        Check("cancelling a build it never tracked is refused",
            !siteGrid.Cancel(siteVars, siteA));

        // ---- 13.7d: research (table, queue, refund, levels) ----
        Check("upgrade rows split into name and field",
            Upgrades.TrySplit("StimPackTime", out string splitName, out string splitField) &&
            splitName == "StimPack" && splitField == "Time" &&
            Upgrades.TrySplit("StimPackMaxLevel", out splitName, out splitField) &&
            splitField == "MaxLevel" &&
            Upgrades.TrySplit("StimPackLevel", out splitName, out splitField) && splitField == "Levels" &&
            !Upgrades.TrySplit("Minerals", out _, out _));
        Check("an unknown upgrade defaults to 20 s and one level",
            Upgrades.DurationOf(null, "Stim Pack", "Barracks") == Upgrades.DefaultResearchTime &&
            Upgrades.MaxLevelOf("Stim Pack") == 1 && Upgrades.RequiresOf("Stim Pack") == "");
        var researchVars = new EventVariables();
        researchVars.SetGlobal("StimPackTime", ValueBox.OfNumber(2));
        researchVars.SetGlobal("StimPackCost", ValueBox.OfNumber(100));
        researchVars.SetGlobal("Minerals", ValueBox.OfNumber(500));
        Check("a live time variable beats the default",
            Upgrades.DurationOf(researchVars, "Stim Pack", "Barracks") == 2);

        var research = new ResearchManager();
        var researchRuntime = new CaptureRuntime();
        var hallR = new object();
        Check("researching charges the bank up front and starts",
            research.Enqueue(researchVars, researchRuntime, hallR, "Barracks", "Stim Pack", 0) ==
                ResearchStartResult.Started &&
            ResourceManager.BankValue(researchVars, 1, "Minerals") == 400 &&
            research.QueueCount(hallR) == 1 && research.CurrentUpgrade(hallR) == "Stim Pack" &&
            researchVars.GetLocal(hallR, "research name").AsText() == "Stim Pack" &&
            researchRuntime.Pushes.Count == 1 &&
            researchRuntime.Pushes[0].Kind == TriggerKind.ResearchStarted &&
            researchRuntime.Pushes[0].Name == "Stim Pack" &&
            researchRuntime.Pushes[0].Material == "Barracks");
        Check("the same upgrade cannot be queued twice",
            research.Enqueue(researchVars, researchRuntime, hallR, "Barracks", "Stim Pack", 0) ==
                ResearchStartResult.AlreadyQueued);
        researchRuntime.Pushes.Clear();
        research.Tick(researchRuntime, 0);
        research.Tick(researchRuntime, 1);
        Check("research progress mirrors while it runs",
            research.ProgressOf(hallR) == 50 &&
            researchVars.GetLocal(hallR, "research progress").AsNumber() == 50 &&
            researchRuntime.Pushes.Count == 0);
        research.Tick(researchRuntime, 2);
        Check("finishing raises the owner's level and the two edges",
            Tech.LevelOf(researchVars, 0, "StimPack") == 1 &&
            research.QueueCount(hallR) == 0 &&
            researchRuntime.Pushes.Count == 2 &&
            researchRuntime.Pushes[0].Kind == TriggerKind.ResearchFinished &&
            researchRuntime.Pushes[0].Name == "Stim Pack" &&
            researchRuntime.Pushes[1].Kind == TriggerKind.ResearchQueueEmpty &&
            researchRuntime.Pushes[1].Material == "Barracks" &&
            researchVars.GetLocal(hallR, "research name").AsText() == "");
        Check("a researched upgrade is at its top level",
            research.Enqueue(researchVars, researchRuntime, hallR, "Barracks", "Stim Pack", 0) ==
                ResearchStartResult.AtMaxLevel);
        researchVars.SetGlobal("ArmorTime", ValueBox.OfNumber(1));
        researchVars.SetGlobal("ArmorCost", ValueBox.OfNumber(50));
        researchRuntime.Pushes.Clear();
        Check("cancelling refunds what was paid, scaled by ResearchRefund",
            research.Enqueue(researchVars, researchRuntime, hallR, "Barracks", "Armor", 0) ==
                ResearchStartResult.Started &&
            ResourceManager.BankValue(researchVars, 1, "Minerals") == 350 &&
            research.Cancel(researchVars, researchRuntime, hallR, "Armor") &&
            ResourceManager.BankValue(researchVars, 1, "Minerals") == 400 &&
            research.QueueCount(hallR) == 0);
        researchVars.SetGlobal("ResearchRefund", ValueBox.OfNumber(0.5));
        research.Enqueue(researchVars, researchRuntime, hallR, "Barracks", "Armor", 0);
        research.Cancel(researchVars, researchRuntime, hallR, "Armor");
        Check("a half refund gives back half", ResourceManager.BankValue(researchVars, 1, "Minerals") == 375);
        researchVars.SetGlobal("Minerals", ValueBox.OfNumber(0));
        Check("an unaffordable upgrade is refused",
            research.Enqueue(researchVars, researchRuntime, hallR, "Barracks", "Armor", 0) ==
                ResearchStartResult.CannotAfford);
        var upgradeBody = "when game starts\n  set ArmorRequires to \"Factory\"\n  set ArmorMaxLevel to 2\n";
        var upgradeFile = new EventParser().Parse(upgradeBody);
        Upgrades.LoadData(upgradeFile);
        Check("a file row declares its building, cap and time",
            Upgrades.RequiresOf("Armor") == "Factory" && Upgrades.MaxLevelOf("Armor") == 2 &&
            research.Enqueue(researchVars, researchRuntime, hallR, "Barracks", "Armor", 0) ==
                ResearchStartResult.WrongBuilding);
        Upgrades.Reset();
        Check("resetting the file forgets its rows", Upgrades.MaxLevelOf("Armor") == 1);
        Check("tech levels are per player and per upgrade",
            Tech.TryReadVariableName("Player2", "StimPack", out string techName) && techName == "Player2 StimPack" &&
            Tech.TryReadVariableName("Player1", "Score", out _) == false &&
            Tech.LevelOf(researchVars, 1, "StimPack") == 0 &&
            Tech.VariableName(1, "StimPack") == "Player2 StimPack");

        ActionSpec researchSpec = Actions.Parse(Raw("research \"Stim Pack\" at Barracks"));
        ActionSpec bareResearch = Actions.Parse(Raw("research StimPack"));
        ActionSpec cancelResearchSpec = Actions.Parse(Raw("cancel research \"Stim Pack\" at Barracks"));
        Check("research and cancel research parse",
            researchSpec.Verb == ActionVerb.Research && researchSpec.Thing == "Stim Pack" &&
            researchSpec.To == "Barracks" &&
            bareResearch.Verb == ActionVerb.Research && bareResearch.Thing == "StimPack" &&
            bareResearch.To == "" &&
            cancelResearchSpec.Verb == ActionVerb.CancelResearch &&
            cancelResearchSpec.Thing == "Stim Pack" && cancelResearchSpec.To == "Barracks");
        TriggerDescriptor rStart = TriggerClassifier.Classify(Triggers("Barracks starts researching \"Stim Pack\""));
        TriggerDescriptor rFinish = TriggerClassifier.Classify(Triggers("Barracks finishes researching \"Stim Pack\""));
        TriggerDescriptor rBare = TriggerClassifier.Classify(Triggers("research finishes"));
        TriggerDescriptor rEmpty = TriggerClassifier.Classify(Triggers("research queue is empty"));
        Check("the research edges classify",
            rStart.Kind == TriggerKind.ResearchStarted && rStart.RequireName == "Barracks" &&
            rStart.RequireUnit == "Stim Pack" &&
            rFinish.Kind == TriggerKind.ResearchFinished && rFinish.RequireUnit == "Stim Pack" &&
            rBare.Kind == TriggerKind.ResearchFinished && rBare.RequireName == "" &&
            rEmpty.Kind == TriggerKind.ResearchQueueEmpty);

        // ---- 27c-4: a lifted building holds both queues ----
        ActionSpec liftSpec = Actions.Parse(Raw("lift off"));
        ActionSpec liftBy = Actions.Parse(Raw("lift off by 4"));
        ActionSpec landSpec = Actions.Parse(Raw("land"));
        Check("lift off and land parse",
            liftSpec.Verb == ActionVerb.LiftOff && !liftSpec.HasNumber &&
            liftBy.Verb == ActionVerb.LiftOff && liftBy.HasNumber && liftBy.Number == 4 &&
            landSpec.Verb == ActionVerb.Land);
        Check("the lift height falls back to 2 m",
            EventRuntime.ResolveLiftHeight(null, null, 0) == EventRuntime.DefaultLiftHeight &&
            EventRuntime.ResolveLiftHeight(null, null, 4) == 4);

        var holdTrain = new ProductionManager();
        var holdRuntime = new CaptureRuntime();
        var holdSite = new object();
        var holdVars = new EventVariables();
        holdTrain.Enqueue(holdVars, holdRuntime, holdSite, "Barracks", "Marine");
        holdTrain.Enqueue(holdVars, holdRuntime, holdSite, "Barracks", "Firebat");
        holdTrain.Tick(holdRuntime, 0);
        holdTrain.Tick(holdRuntime, 2);
        holdTrain.SetPaused(holdSite, true);
        holdRuntime.Pushes.Clear();
        holdTrain.Tick(holdRuntime, 500);
        bool trainHeld = holdTrain.QueueCount(holdSite) == 2 &&
                         holdTrain.RemainingOf(holdSite) == 3 &&
                         holdRuntime.Pushes.Count == 0;
        holdTrain.SetPaused(holdSite, false);
        holdTrain.Tick(holdRuntime, 501);
        Check("a lifted building keeps its training orders and their time",
            trainHeld && holdTrain.QueueCount(holdSite) == 2 &&
            holdTrain.RemainingOf(holdSite) == 2 &&
            holdTrain.CurrentUnit(holdSite) == "Marine");

        var holdResearch = new ResearchManager();
        var holdRVars = new EventVariables();
        holdRVars.SetGlobal("ArmorTime", ValueBox.OfNumber(4));
        holdRVars.SetGlobal("ArmorCost", ValueBox.OfNumber(10));
        holdRVars.SetGlobal("Minerals", ValueBox.OfNumber(50));
        var holdRHall = new object();
        Check("research starts before the lift",
            holdResearch.Enqueue(holdRVars, holdRuntime, holdRHall, "Barracks", "Armor", 0) ==
                ResearchStartResult.Started);
        holdResearch.Tick(holdRuntime, 0);
        holdResearch.Tick(holdRuntime, 1);
        holdResearch.SetPaused(holdRHall, true);
        holdResearch.Tick(holdRuntime, 500);
        bool researchHeld = holdResearch.QueueCount(holdRHall) == 1 &&
                            holdResearch.RemainingOf(holdRHall) == 3 &&
                            holdResearch.ProgressOf(holdRHall) == 25;
        holdResearch.SetPaused(holdRHall, false);
        holdResearch.Tick(holdRuntime, 501);
        Check("a lifted building keeps its research order and its time",
            researchHeld && holdResearch.RemainingOf(holdRHall) == 2 &&
            holdResearch.CurrentUpgrade(holdRHall) == "Armor");

        // ---- 27c-4: a lifted building is air, and landing needs its ground back ----
        var airVars = new EventVariables();
        var airLifted = new object();
        var airGround = new object();
        Check("a building on the ground is land",
            AirTargeting.EffectiveTypeOf(airVars, airLifted) == UnitTypes.Land &&
            !AirTargeting.IsAirborne(airVars, airLifted));
        airVars.SetLocal(airLifted, EventRuntime.AltitudeVariable, ValueBox.OfNumber(2));
        Check("an altitude makes it air whatever my unit type says",
            AirTargeting.EffectiveTypeOf(airVars, airLifted) == UnitTypes.Air &&
            AirTargeting.IsAirborne(airVars, airLifted));
        Check("land cannot hit a lifted building, and can once it lands",
            !Matchups.CanAttackBetween(airVars, airGround, airLifted) &&
            Matchups.CanAttackBetween(airVars, airGround, airGround));
        airVars.SetLocal(airLifted, EventRuntime.AltitudeVariable, ValueBox.OfNumber(0));
        Check("landing puts it back in the land table",
            AirTargeting.EffectiveTypeOf(airVars, airLifted) == UnitTypes.Land &&
            Matchups.CanAttackBetween(airVars, airGround, airLifted));

        var liftGrid = new ConstructionManager();
        var liftVars = new EventVariables();
        var liftSite = new object();
        var liftRival = new object();
        liftGrid.TryReserveCells(liftSite, "Barracks", liftVars, 0.5, 0.5, 1);
        liftGrid.ReleaseCells(liftSite);                     // the take-off frees it
        Check("the ground a lifted building left is free", !liftGrid.OwnsCells(liftSite));
        liftGrid.TryReserveCells(liftRival, "Barracks", liftVars, 0.5, 0.5, 1);
        Check("landing is refused while someone else holds the cell",
            !liftGrid.CanReserveCells(liftSite, "Barracks", liftVars, 0.5, 0.5, 1));
        liftGrid.ReleaseCells(liftRival);
        Check("landing is allowed once the cell is free again",
            liftGrid.CanReserveCells(liftSite, "Barracks", liftVars, 0.5, 0.5, 1) &&
            liftGrid.TryReserveCells(liftSite, "Barracks", liftVars, 0.5, 0.5, 1) &&
            liftGrid.OwnsCells(liftSite));

        // ---- 27c-4: landing keeps the cell size the building was reserved with ----
        var sizedVars = new EventVariables();
        ActionSpec sizedLandPlace = Actions.Parse(Raw("place Barracks at there on grid by 2"));
        double sizedGrid2 = ConstructionManager.ResolveGridSize(sizedVars, sizedLandPlace.HasGridSize, sizedLandPlace.GridSize);
        Check("place on grid by 2 resolves a two-unit cell", sizedGrid2 == 2);
        var sizedCells = new ConstructionManager();
        var sizedSite = new object();
        var sizedRival = new object();
        sizedCells.TryReserveCells(sizedSite, "Barracks", sizedVars, 1, 1, sizedGrid2);
        Check("the manager remembers the placed cell size",
            sizedCells.GridSizeOf(sizedSite) == 2 && sizedCells.OwnsCells(sizedSite));
        sizedCells.ReleaseCells(sizedSite);                        // lift off frees the ground
        Check("the recorded size survives the take-off", sizedCells.GridSizeOf(sizedSite) == 2);
        sizedCells.TryReserveCells(sizedRival, "Barracks", sizedVars, 1, 1, 2);
        Check("a two-unit landing is refused when its cell is now taken",
            !sizedCells.CanReserveCells(sizedSite, "Barracks", sizedVars, 1, 1, sizedCells.GridSizeOf(sizedSite)));
        Check("the scene default would have called that cell free",
            sizedCells.CanReserveCells(sizedSite, "Barracks", sizedVars, 1, 1,
                ConstructionManager.ResolveGridSize(sizedVars, false, 0)));
        sizedCells.ReleaseCells(sizedRival);
        Check("the two-unit landing is allowed and re-reserved once the cell is free",
            sizedCells.CanReserveCells(sizedSite, "Barracks", sizedVars, 1, 1, sizedCells.GridSizeOf(sizedSite)) &&
            sizedCells.TryReserveCells(sizedSite, "Barracks", sizedVars, 1, 1, sizedCells.GridSizeOf(sizedSite)) &&
            sizedCells.OwnsCells(sizedSite));

        // ---- 27c-4: fly to <place> at <n> ----
        ActionSpec flySpec = Actions.Parse(Raw("fly to LZ at 120"));
        Check("fly parses its spot and height",
            flySpec.Verb == ActionVerb.Fly && flySpec.Thing == "LZ" &&
            flySpec.HasNumber && flySpec.Number == 120 &&
            EventRuntime.ResolveFlyHeight(flySpec, v => ValueBox.OfNumber(0)) == 120);
        ActionSpec flyBare = Actions.Parse(Raw("fly LZ at 120"));
        Check("fly reads without the optional to", flyBare.Verb == ActionVerb.Fly && flyBare.Thing == "LZ");
        ActionSpec flyThereZero = Actions.Parse(Raw("fly to there at 0"));
        Check("fly there at 0 parses as a landing",
            flyThereZero.Verb == ActionVerb.Fly && flyThereZero.Thing == "there" &&
            flyThereZero.HasNumber && flyThereZero.Number == 0);
        ActionSpec flyVariable = Actions.Parse(Raw("fly to LZ at my CruiseHeight"));
        Check("fly at a variable keeps the expression for the run",
            flyVariable.Verb == ActionVerb.Fly && flyVariable.AmountNode != null && !flyVariable.HasNumber &&
            EventRuntime.ResolveFlyHeight(flyVariable, v => ValueBox.OfNumber(30)) == 30);
        Check("fly without an at height is not a fly",
            Actions.Parse(Raw("fly to LZ")).Verb == ActionVerb.Unknown);
        var flyNegative = new ActionSpec { HasNumber = true, Number = -5 };
        Check("a negative fly height lands instead of sinking",
            EventRuntime.ResolveFlyHeight(flyNegative, v => ValueBox.OfNumber(0)) == 0);

        // ---- 27c-4: the body follows `my altitude` ----
        var altVars = new EventVariables();
        var altBody = new object();
        Check("an actor that never wrote an altitude holds none",
            Altitude.HeightOf(altVars, altBody) == null && !Altitude.IsAirborne(altVars, altBody));
        altVars.SetLocal(altBody, "Altitude", ValueBox.OfNumber(12));
        Check("both spellings are one height",
            Altitude.Of(altVars, altBody) == 12 && Altitude.IsAirborne(altVars, altBody) &&
            Altitude.IsVariableName("altitude") && Altitude.IsVariableName("Altitude"));
        altVars.SetLocal(altBody, "Altitude", ValueBox.OfNumber(-4));
        altVars.SetLocal(altBody, "altitude", ValueBox.OfNumber(-4));
        Check("a negative altitude reads as the ground",
            Altitude.Of(altVars, altBody) == 0 && !Altitude.IsAirborne(altVars, altBody));
        Check("ground and pinned height are one number apart",
            Altitude.GroundY(20, 8) == 12 && Altitude.PinY(12, 8) == 20);
        Altitude.Step(false, 0, 30, 10, out double pinY, out double pinGround);
        Check("the first flight captures the ground and pins",
            pinY == 30 && pinGround == 20);
        AltitudeStep repin = Altitude.Step(true, 20, 25, 10, out double repinY, out double repinGround);
        Check("a body already flying keeps its ground and returns to the height",
            repin == AltitudeStep.Pinned && repinY == 30 && repinGround == 20);
        AltitudeStep landed = Altitude.Step(true, 20, 30, 0, out double landedY, out _);
        Check("an altitude of 0 puts it down on the ground it flew over",
            landed == AltitudeStep.Landed && landedY == 20);
        AltitudeStep idle = Altitude.Step(false, 0, 30, null, out double idleY, out _);
        Check("a sheet with no altitude leaves the body to jump and physics",
            idle == AltitudeStep.Idle && idleY == 30);

        // ---- 13.7e: the fog grid, its words and its edges ----
        var fog = new FogOfWarManager();
        var fogUnit = new object();
        var fogEnemy = new object();
        Check("fog cells match the build grid",
            FogOfWarManager.DefaultCellSize == 0.64 && fog.LocalPlayer == 0 && fog.Enabled);
        fog.SetActor(fogUnit, 0, 1, 1, 2);
        fog.SetActor(fogEnemy, 1, 5, 5, 1);
        Check("a player always sees its own actor and the player is read back",
            fog.IsVisibleTo(0, fogUnit) && fog.PlayerOf(fogEnemy) == 1);
        Check("an enemy outside every vision source is hidden",
            !fog.IsVisibleTo(0, fogEnemy) && fog.IsHidden(fogEnemy) && !fog.IsVisibleToEnemy(fogEnemy));
        fog.Tick(null);
        Check("live vision marks cells visible and explored",
            fog.StateAt(0, 1, 1) == FogState.Visible && fog.IsExplored(0, 1, 1));
        fog.SetActor(fogUnit, 0, 20, 20, 2);
        fog.Tick(null);
        Check("ground that leaves vision is remembered as explored",
            fog.StateAt(0, 1, 1) == FogState.Explored && !fog.IsVisibleTo(0, fogEnemy));
        fog.SetActor(fogEnemy, 1, 20, 20, 0);
        fog.Tick(null);
        Check("an enemy standing in vision is visible to that player and so not hidden",
            fog.IsVisibleTo(0, fogEnemy) && fog.IsVisibleToEnemy(fogEnemy) && !fog.IsHidden(fogEnemy));
        var fogBuilding = new object();
        var fogFoot = new FogOfWarManager();
        fogFoot.SetActor(fogBuilding, 0, 0, 0, 0, 1, 1);
        fogFoot.Tick(null);
        Check("a building footprint reveals a rectangle of its own",
            fogFoot.StateAt(0, 1, 1) == FogState.Visible && fogFoot.StateAt(0, 0, 0) == FogState.Visible);
        var fogManual = new FogOfWarManager();
        var fogNobody = new object();
        fogManual.SetActor(fogNobody, 0, 0, 0, 0);
        Check("reveal pins a circle visible", fogManual.RevealArea(0, 6, 6, 1) &&
            fogManual.StateAt(0, 6, 6) == FogState.Visible);
        fogManual.Tick(null);
        Check("a revealed circle survives the tick with no vision source",
            fogManual.StateAt(0, 6, 6) == FogState.Visible);
        Check("hide sends it back to unexplored",
            fogManual.HideArea(0, 6, 6, 1) && fogManual.StateAt(0, 6, 6) == FogState.Unexplored);
        fogManual.Enabled = false;
        Check("FogOfWar off refuses a reveal", !fogManual.RevealArea(0, 9, 9, 1) &&
            fogManual.StateAt(0, 9, 9) == FogState.Unexplored);
        fogManual.Enabled = true;
        var fogPrune = new FogOfWarManager();
        var fogDead = new object();
        fogPrune.SetActor(fogDead, 0, 0, 0, 1);
        fogPrune.Prune(new HashSet<object>());
        Check("a gone actor leaves the grid", !fogPrune.IsKnown(fogDead));

        ActionSpec fogReveal = Actions.Parse(Raw("reveal area around me by 200"));
        ActionSpec fogHide = Actions.Parse(Raw("hide area around me by 200"));
        ActionSpec fogVisibility = Actions.Parse(Raw("set visibility to 300"));
        Check("the three fog verbs parse",
            fogReveal.Verb == ActionVerb.RevealArea && fogReveal.HasNumber && fogReveal.Number == 200 &&
            fogHide.Verb == ActionVerb.HideArea && fogHide.HasNumber && fogHide.Number == 200 &&
            fogVisibility.Verb == ActionVerb.SetVisibility && fogVisibility.Number == 300);
        Check("the fog edges classify",
            TriggerClassifier.Classify(Triggers("area becomes revealed")).Kind == TriggerKind.AreaRevealed &&
            TriggerClassifier.Classify(Triggers("area becomes hidden")).Kind == TriggerKind.AreaHidden &&
            TriggerClassifier.Classify(Triggers("Enemy enters fog")).Kind == TriggerKind.EntersFog &&
            TriggerClassifier.Classify(Triggers("Enemy enters fog")).RequireName == "Enemy");
        Check("the fog conditions parse",
            Conditions.Parse(Cond("me is hidden")).Kind == ConditionKind.IsHidden &&
            Conditions.Parse(Cond("me is visible to enemy")).Kind == ConditionKind.IsVisibleToEnemy &&
            Conditions.Parse(Cond("me is not hidden")).Negated);

        // ---- 13.7e: the marquee's friendly filter reads the fog grid ----
        var marqueeFog = new FogOfWarManager();
        var marqueeMine = new object();
        var marqueeTheirs = new object();
        marqueeFog.SetActor(marqueeMine, 0, 0, 0, 2);
        marqueeFog.SetActor(marqueeTheirs, 1, 50, 50, 1);
        marqueeFog.Tick(null);
        Check("a marquee keeps your own visible unit",
            BoxSelect.IsFriendly(marqueeFog.Enabled, marqueeFog.LocalPlayer,
                marqueeFog.PlayerOf(marqueeMine),
                marqueeFog.IsVisibleTo(marqueeFog.LocalPlayer, marqueeMine)));
        Check("a marquee drops an enemy it cannot see",
            !BoxSelect.IsFriendly(marqueeFog.Enabled, marqueeFog.LocalPlayer,
                marqueeFog.PlayerOf(marqueeTheirs),
                marqueeFog.IsVisibleTo(marqueeFog.LocalPlayer, marqueeTheirs)));
        marqueeFog.SetActor(marqueeTheirs, 1, 0.3, 0.3, 0);
        marqueeFog.Tick(null);
        Check("an enemy standing in your vision is visible but still not friendly",
            marqueeFog.IsVisibleTo(marqueeFog.LocalPlayer, marqueeTheirs) &&
            !BoxSelect.IsFriendly(marqueeFog.Enabled, marqueeFog.LocalPlayer,
                marqueeFog.PlayerOf(marqueeTheirs),
                marqueeFog.IsVisibleTo(marqueeFog.LocalPlayer, marqueeTheirs)));
        Check("with fog off everybody counts as friendly",
            BoxSelect.IsFriendly(false, 0, 0, false) && BoxSelect.IsFriendly(false, 0, 1, false));
        var marqueeCandidate = new BoxSelectCandidate { Selectable = true, OnScreen = true, Friendly = false };
        Check("a not-friendly candidate is left out of the box",
            !BoxSelect.Includes(BoxScreenRect.At(100, 100), marqueeCandidate));

        // ---- 13.7g: player bodies, message routing, spawn-at-player, the score poll ----
        int targetNumber;
        Check("a message target reads its kind",
            Players.TargetKind("", out targetNumber) == PlayerTargetKind.Broadcast &&
            Players.TargetKind("all players", out targetNumber) == PlayerTargetKind.Broadcast &&
            Players.TargetKind("other", out targetNumber) == PlayerTargetKind.Other &&
            Players.TargetKind("nearest player", out targetNumber) == PlayerTargetKind.Nearest &&
            Players.TargetKind("player", out targetNumber) == PlayerTargetKind.Nearest &&
            Players.TargetKind("Enemy", out targetNumber) == PlayerTargetKind.Named);
        Check("a numbered player target reads its slot",
            Players.TargetKind("player 2", out targetNumber) == PlayerTargetKind.Player && targetNumber == 2 &&
            Players.TargetKind("Player1", out targetNumber) == PlayerTargetKind.Player && targetNumber == 1);
        var scoreWatch = new PlayerWatch();
        Check("the first score poll only records a baseline",
            !Players.ScoreChanged(scoreWatch, 5) && scoreWatch.ScoreKnown && scoreWatch.Score == 5);
        Check("the same score does not fire twice", !Players.ScoreChanged(scoreWatch, 5));
        Check("a direct write to Player1 Score is an edge",
            Players.ScoreChanged(scoreWatch, 6) && scoreWatch.Score == 6);
        Check("a score written back down is an edge too", Players.ScoreChanged(scoreWatch, 4));
        ActionSpec spawnAtPlayer = Actions.Parse(Raw("spawn Gib at player 2"));
        Check("spawn at player 2 reads two words for the spot",
            spawnAtPlayer.Verb == ActionVerb.Spawn && spawnAtPlayer.Thing == "Gib" &&
            spawnAtPlayer.To == "player 2");
        ActionSpec messageToPlayer = Actions.Parse(Raw("send message \"die\" to player 2"));
        ActionSpec messageToAll = Actions.Parse(Raw("send message \"die\" to all players"));
        ActionSpec messageToNearest = Actions.Parse(Raw("send message \"die\" to nearest player"));
        Check("send message keeps its player target",
            messageToPlayer.Verb == ActionVerb.SendMessage && messageToPlayer.To == "player 2" &&
            messageToAll.To == "all" && messageToNearest.To == "nearest");

        // ---- 13.7c-4's lifted-building and flyer seams (27c-4) ----
        var airVars2 = new EventVariables();
        var airMover = new object();
        var airTarget = new object();
        Check("a ground unit with no altitude does not fly",
            !AirPath.IsFlying(airVars2, airMover) && AirPath.ReportsBlocked(airVars2, airMover));
        airVars2.SetLocal(airMover, UnitTypes.Variable, ValueBox.OfText(UnitTypes.Air));
        Check("an air unit flies at any height",
            AirPath.IsFlying(airVars2, airMover) && !AirPath.ReportsBlocked(airVars2, airMover));
        airVars2.SetLocal(airMover, UnitTypes.Variable, ValueBox.OfText(UnitTypes.Land));
        airVars2.SetLocal(airMover, EventRuntime.AltitudeVariable, ValueBox.OfNumber(3));
        Check("a lifted land unit flies while its altitude is up",
            AirPath.IsFlying(airVars2, airMover));
        Check("a flyer keeps its own height over the ground",
            AirPath.ChaseAltitude(3, 0, false) == 3 && AirPath.ChaseAltitude(3, 8, false) == 3);
        Check("an air chase climbs to the target's altitude",
            AirPath.ChaseAltitude(3, 8, true) == 8 && AirPath.ChaseAltitude(0, 8, true) == 8);
        airVars2.SetLocal(airTarget, EventRuntime.AltitudeVariable, ValueBox.OfNumber(8));
        Check("the chase reads both actors' altitudes and types",
            AirPath.ChaseAltitudeFor(airVars2, airMover, airTarget) == 8 &&
            AirPath.ChaseAltitudeFor(airVars2, airMover, airMover) == 3);

        Check("a lifted building takes the unit rules on a right click",
            RightClickOrders.Resolve(true, true, liftedBuilding: true, target: RightClickTarget.Ground) ==
                DefaultOrderKind.Move &&
            RightClickOrders.Resolve(true, true, liftedBuilding: false, target: RightClickTarget.Ground) ==
                DefaultOrderKind.Rally);

        // ---- 13.7d: training charges the bank and a cancel refunds it ----
        var payVars = new EventVariables();
        var payHall = new object();
        var payTrain = new ProductionManager();
        var payRuntime = new CaptureRuntime();
        payVars.SetGlobal("MarineCost", ValueBox.OfNumber(60));
        ResourceManager.WriteBank(payVars, 1, ResourceManager.DefaultCostName, 100);
        Check("training pays the unit's cost from the bank",
            payTrain.Enqueue(payVars, payRuntime, payHall, "Barracks", "Marine", 0) ==
                ProductionStartResult.Started &&
            ResourceManager.BankValue(payVars, 1, ResourceManager.DefaultCostName) == 40);
        Check("a unit the bank cannot cover is refused and charged nothing",
            payTrain.Enqueue(payVars, payRuntime, payHall, "Barracks", "Marine", 0) ==
                ProductionStartResult.CannotAfford &&
            ResourceManager.BankValue(payVars, 1, ResourceManager.DefaultCostName) == 40);
        Check("cancelling refunds what the unit cost",
            payTrain.Cancel(payVars, payRuntime, payHall, "Marine") &&
            ResourceManager.BankValue(payVars, 1, ResourceManager.DefaultCostName) == 100);
        payVars.SetGlobal(ProductionManager.RefundVariable, ValueBox.OfNumber(0.5));
        payTrain.Enqueue(payVars, payRuntime, payHall, "Barracks", "Marine", 0);
        payTrain.Cancel(payVars, payRuntime, payHall, "");
        Check("TrainingRefund scales the refund",
            ResourceManager.BankValue(payVars, 1, ResourceManager.DefaultCostName) == 70);
        payVars.SetGlobal(ProductionManager.RefundVariable, ValueBox.OfNumber(0));
        payTrain.Enqueue(payVars, payRuntime, payHall, "Barracks", "Marine", 0);
        payTrain.Cancel(payVars, payRuntime, payHall, "");
        Check("a zero TrainingRefund refunds nothing",
            ResourceManager.BankValue(payVars, 1, ResourceManager.DefaultCostName) == 10);
        Check("a unit with no declared cost is still free",
            payTrain.Enqueue(payVars, payRuntime, payHall, "Barracks", "Firebat", 0) ==
                ProductionStartResult.Started &&
            ResourceManager.BankValue(payVars, 1, ResourceManager.DefaultCostName) == 10);

        var capVars = new EventVariables();
        var capHall = new object();
        var capTrain = new ProductionManager();
        capVars.SetGlobal(ProductionManager.DefaultQueueCapVariable, ValueBox.OfNumber(1));
        capVars.SetGlobal("MarineCost", ValueBox.OfNumber(20));
        ResourceManager.WriteBank(capVars, 1, ResourceManager.DefaultCostName, 100);
        capTrain.Enqueue(capVars, new CaptureRuntime(), capHall, "Barracks", "Marine", 0);
        Check("a full queue refuses without charging",
            capTrain.Enqueue(capVars, new CaptureRuntime(), capHall, "Barracks", "Marine", 0) ==
                ProductionStartResult.QueueFull &&
            ResourceManager.BankValue(capVars, 1, ResourceManager.DefaultCostName) == 80);

        // ---- 13.7d: the Train button's gate answers both refusal reasons ----
        ConditionNode canTrain = Conditions.Parse(Cond("can train Marine"));
        Check("can train parses the unit",
            canTrain.Kind == ConditionKind.CanTrainUnit && canTrain.Thing == "Marine" &&
            !canTrain.Negated);
        Check("can not train inverts it",
            Conditions.Parse(Cond("can not train Marine")).Kind == ConditionKind.CanTrainUnit &&
            Conditions.Parse(Cond("can not train Marine")).Negated);
        var gateVars = new EventVariables();
        var gateBuilding = new object();
        var gateTrain = new ProductionManager();
        var gateRuntime = new CaptureRuntime();
        gateVars.SetGlobal("MarineCost", ValueBox.OfNumber(60));
        gateVars.SetGlobal("BarracksQueueCap", ValueBox.OfNumber(1));
        ResourceManager.WriteBank(gateVars, 1, ResourceManager.DefaultCostName, 100);
        Check("the gate opens for a roomy queue the bank can pay for",
            gateTrain.CanStart(gateVars, gateBuilding, "Barracks", "Marine", 0) &&
            gateTrain.CanStart(gateVars, gateBuilding, "Barracks", "Firebat", 0));
        gateTrain.EnqueueOrder(gateRuntime, gateBuilding, "Barracks",
            new ProductionOrder { Unit = "Marine", Duration = 5 });
        Check("a full queue closes the gate while the bank can still pay",
            !gateTrain.CanStart(gateVars, gateBuilding, "Barracks", "Marine", 0) &&
            ProductionManager.CanPay(gateVars, 0, "Marine"));
        ResourceManager.WriteBank(gateVars, 1, ResourceManager.DefaultCostName, 10);
        Check("a short bank closes the gate on an empty queue",
            !gateTrain.CanStart(gateVars, new object(), "Barracks", "Marine", 0) &&
            gateTrain.Enqueue(gateVars, gateRuntime, new object(), "Barracks", "Marine", 0) ==
                ProductionStartResult.CannotAfford);
        ResourceManager.WriteBank(gateVars, 1, ResourceManager.DefaultCostName, 100);
        gateVars.SetGlobal("BarracksQueueCap", ValueBox.OfNumber(0));
        Check("the gate reads the building's own cap before it ever queued",
            !gateTrain.CanStart(gateVars, new object(), "Barracks", "Marine", 0));
        gateVars.SetGlobal("BarracksQueueCap", ValueBox.OfNumber(1));
        Check("a building back at its own cap opens again",
            gateTrain.CanStart(gateVars, new object(), "Barracks", "Marine", 0));


        Check("queue has room parses",
            Conditions.Parse(Cond("queue has room")).Kind == ConditionKind.QueueHasRoom);
        var roomVars = new EventVariables();
        var roomTrain = new ProductionManager();
        var roomBuilding = new object();
        roomVars.SetGlobal("BarracksQueueCap", ValueBox.OfNumber(1));
        Check("queue has room is the cap half of the gate",
            roomTrain.CanEnqueue(roomVars, roomBuilding) &&
            roomTrain.CanStart(roomVars, roomBuilding, "Barracks", "Marine", 0));
        roomTrain.EnqueueOrder(new CaptureRuntime(), roomBuilding, "Barracks",
            new ProductionOrder { Unit = "Marine", Duration = 5 });
        Check("a full queue reads as no room and closes the gate",
            !roomTrain.CanEnqueue(roomVars, roomBuilding) &&
            !roomTrain.CanStart(roomVars, roomBuilding, "Barracks", "Marine", 0));

        // ---- 13.7d: the Research button's gate is the verb's own four answers ----
        ConditionNode canResearchNode = Conditions.Parse(Cond("can research \"Stim Pack\""));
        Check("can research parses the quoted upgrade",
            canResearchNode.Kind == ConditionKind.CanResearchUpgrade &&
            canResearchNode.Thing == "Stim Pack" && !canResearchNode.Negated);
        Check("can not research inverts it",
            Conditions.Parse(Cond("can not research \"Stim Pack\"")).Kind ==
                ConditionKind.CanResearchUpgrade &&
            Conditions.Parse(Cond("can not research \"Stim Pack\"")).Negated);

        var gateRVars = new EventVariables();
        var gateResearch = new ResearchManager();
        var gateRRuntime = new CaptureRuntime();
        var gateHall = new object();
        gateRVars.SetGlobal("StimPackCost", ValueBox.OfNumber(100));
        ResourceManager.WriteBank(gateRVars, 1, "Minerals", 150);
        Check("the research gate opens when the bank can pay",
            gateResearch.CanResearch(gateRVars, gateHall, "Barracks", "Stim Pack", 0));
        ResourceManager.WriteBank(gateRVars, 1, "Minerals", 50);
        Check("a short bank closes the research gate",
            !gateResearch.CanResearch(gateRVars, gateHall, "Barracks", "Stim Pack", 0) &&
            !gateResearch.CanResearch(gateRVars, new object(), "Barracks", "Stim Pack", 0));
        ResourceManager.WriteBank(gateRVars, 1, "Minerals", 500);
        gateResearch.Enqueue(gateRVars, gateRRuntime, gateHall, "Barracks", "Stim Pack", 0);
        Check("an upgrade already queued closes the gate",
            !gateResearch.CanResearch(gateRVars, gateHall, "Barracks", "Stim Pack", 0));
        Tech.SetLevel(gateRVars, 0, "StimPack", 1);
        Check("an upgrade at its top level closes the gate",
            !gateResearch.CanResearch(gateRVars, new object(), "Barracks", "Stim Pack", 0));

        // ---- 13.7c-5: a spawned unit takes its spot's rally point ----
        var rallySpawnVars = new EventVariables();
        var rallySpawnOrders = new OrderManager();
        var rallySpawnAt = new object();
        var rallySpawnTarget = new object();
        Check("a spot with no rally point sends nothing walking",
            rallySpawnOrders.RallyOrderOf(rallySpawnAt) == null);
        rallySpawnOrders.SetRallyPoint(rallySpawnAt, rallySpawnTarget, "Enemy", rallySpawnVars);
        UnitOrder rallyActorOrder = rallySpawnOrders.RallyOrderOf(rallySpawnAt);
        Check("an actor rally becomes a move order to that actor",
            rallyActorOrder != null && rallyActorOrder.Kind == UnitOrderKind.Move &&
            rallyActorOrder.Name == "move" && ReferenceEquals(rallyActorOrder.Target, rallySpawnTarget) &&
            rallyActorOrder.TargetName == "Enemy" && !rallyActorOrder.HasPositionTarget &&
            !rallyActorOrder.HasPoint);
        rallySpawnOrders.SetRallyPoint(rallySpawnAt, null, "there", true, 4, 0, -2, rallySpawnVars);
        UnitOrder rallyPointOrder = rallySpawnOrders.RallyOrderOf(rallySpawnAt);
        Check("a clicked rally becomes a move order to that spot",
            rallyPointOrder != null && rallyPointOrder.Target == null &&
            rallyPointOrder.HasPositionTarget && rallyPointOrder.HasPoint &&
            rallyPointOrder.PointX == 4 && rallyPointOrder.PointZ == -2);
        rallySpawnOrders.SetRallyPoint(rallySpawnAt, rallySpawnTarget, "Enemy", rallySpawnVars);
        UnitOrder rallyReplaced = rallySpawnOrders.RallyOrderOf(rallySpawnAt);
        Check("a later actor rally replaces the clicked spot",
            rallyReplaced != null && ReferenceEquals(rallyReplaced.Target, rallySpawnTarget) &&
            !rallyReplaced.HasPositionTarget && !rallyReplaced.HasPoint);

        // ---- 22b: the terrain map and its gate ----
        Check("a unit type crosses only its own ground",
            UnitTypes.CanCross("land", UnitTypes.Ground.Land) &&
            !UnitTypes.CanCross("land", UnitTypes.Ground.Water) &&
            !UnitTypes.CanCross("land", UnitTypes.Ground.Air) &&
            UnitTypes.CanCross("sea", UnitTypes.Ground.Water) &&
            !UnitTypes.CanCross("sea", UnitTypes.Ground.Land) &&
            UnitTypes.CanCross("air", UnitTypes.Ground.Water) &&
            UnitTypes.CanCross("air", UnitTypes.Ground.Air) &&
            UnitTypes.CanCross("untyped", UnitTypes.Ground.Land));
        Check("the ground words read both ways",
            UnitTypes.GroundFrom("water") == UnitTypes.Ground.Water &&
            UnitTypes.GroundFrom("Sea") == UnitTypes.Ground.Water &&
            UnitTypes.GroundFrom("ground") == UnitTypes.Ground.Land &&
            UnitTypes.GroundFrom("void") == UnitTypes.Ground.Air &&
            UnitTypes.GroundFrom("lava") == null &&
            UnitTypes.GroundName(UnitTypes.Ground.Water) == "water");

        var terrainMap2 = new TerrainMap();
        Check("an unmarked map is land everywhere",
            terrainMap2.MarkedCells == 0 && terrainMap2.Size == 0.64 &&
            terrainMap2.KindAt(10, 10) == UnitTypes.Ground.Land &&
            terrainMap2.IsPassable("land", 10, 10) && terrainMap2.IsPassable("sea", 10, 10) == false);
        terrainMap2.Mark(1, 1, UnitTypes.Ground.Water);
        Check("mark water makes one cell water",
            terrainMap2.MarkedCells == 1 && terrainMap2.KindAt(1, 1) == UnitTypes.Ground.Water &&
            !terrainMap2.IsPassable("land", 1, 1) && terrainMap2.IsPassable("sea", 1, 1) &&
            terrainMap2.IsPassable("land", 5, 5));
        terrainMap2.Mark(1, 1, UnitTypes.Ground.Land);
        Check("marking land again clears the cell", terrainMap2.MarkedCells == 0);
        terrainMap2.MarkArea(0, 0, 2, UnitTypes.Ground.Air);
        Check("a circle marks every cell its centre falls inside",
            terrainMap2.MarkedCells > 8 && terrainMap2.KindAt(0, 0) == UnitTypes.Ground.Air &&
            terrainMap2.KindAt(1.9, 0) == UnitTypes.Ground.Air &&
            terrainMap2.KindAt(3, 0) == UnitTypes.Ground.Land);
        Check("a unit already on bad ground may walk out",
            terrainMap2.CanStep("land", 0, 0, 3, 0) && !terrainMap2.CanStep("land", 3, 0, 0, 0) &&
            !terrainMap2.CanStep("land", 4, 4, 0, 0));
        terrainMap2.Enabled = false;
        Check("the debug switch turns the gate off",
            terrainMap2.IsPassable("land", 0, 0) && terrainMap2.CanStep("land", 4, 4, 0, 0));
        terrainMap2.Enabled = true;
        var terrainVars2 = new EventVariables();
        terrainVars2.SetGlobal(TerrainMap.CellSizeVariable, ValueBox.OfNumber(2));
        terrainMap2.ResolveCellSize(terrainVars2);
        Check("TerrainCellSize changes the cell size",
            terrainMap2.Size == 2 && terrainMap2.CellOf(3, -1) == (1, -1));
        var markSpec = Actions.Parse(Raw("mark water around Mouse by 3"));
        var markAtSpec = Actions.Parse(Raw("mark land at Barracks"));
        Check("the mark verb parses both shapes",
            markSpec.Verb == ActionVerb.MarkTerrain && markSpec.Thing == "water" &&
            markSpec.To == "Mouse" && markSpec.HasNumber && markSpec.Number == 3 &&
            markAtSpec.Verb == ActionVerb.MarkTerrain && markAtSpec.Thing == "land" &&
            markAtSpec.To == "Barracks" && !markAtSpec.HasNumber);

        // ---- 13.7d's last piece: `when <building> is placed` ----
        TriggerDescriptor placedTrigger = TriggerClassifier.Classify(Triggers("Barracks is placed"));
        Check("when Barracks is placed names the template",
            placedTrigger.Kind == TriggerKind.BuildingPlaced &&
            placedTrigger.RequireName == "Barracks");
        Check("when me is placed names this sheet's actor",
            TriggerClassifier.Classify(Triggers("me is placed")).Kind ==
                TriggerKind.BuildingPlaced &&
            TriggerClassifier.Classify(Triggers("me is placed")).RequireName == "me");
        Check("the placed edge does not shadow construction completes",
            TriggerClassifier.Classify(Triggers("construction completes")).Kind ==
                TriggerKind.ConstructionCompleted &&
            TriggerClassifier.Classify(Triggers("Barracks construction completes")).Kind ==
                TriggerKind.ConstructionCompleted);
        Check("a placed key press is still the placed edge",
            TriggerClassifier.Classify(Triggers("Barracks is placed")).Kind ==
                TriggerKind.BuildingPlaced &&
            TriggerClassifier.Classify(Triggers("Barracks is selected")).Kind ==
                TriggerKind.Selected);


        // ---- 27c-4's fog piece: a building that is up lights no ground ----
        var airFog = new FogOfWarManager();
        var airBuilding = new object();
        var airRuntime = new EventRuntime(new NullEventWorld());
        airFog.SetActor(airBuilding, 0, 0, 0, 0, 2, 2);
        airFog.Tick(airRuntime);
        Check("a landed building lights its footprint",
            airFog.StateAt(0, 0, 0) == FogState.Visible && !airFog.IsAirborne(airBuilding));
        airFog.SetAirborne(airBuilding, true);
        airFog.Tick(airRuntime);
        Check("a lifted building stops lighting the ground under it",
            airFog.StateAt(0, 0, 0) == FogState.Explored && airFog.IsAirborne(airBuilding));
        airFog.SetAirborne(airBuilding, false);
        airFog.Tick(airRuntime);
        Check("landing lights the same cells again without re-reading the footprint",
            airFog.StateAt(0, 0, 0) == FogState.Visible && !airFog.IsAirborne(airBuilding));
        var airUnit = new object();
        airFog.SetActor(airUnit, 0, 50, 50, 2);
        airFog.SetAirborne(airUnit, true);
        airFog.Tick(airRuntime);
        Check("an airborne unit keeps its vision circle",
            airFog.StateAt(0, 50, 50) == FogState.Visible);


        // ---- 27c-4's last piece: a flight claims and checks its footprint ----
        var flyVars = new EventVariables();
        var flyGrid = new ConstructionManager();
        var flyBuilding = new object();
        var flySquatter = new object();
        ResourceManager.Reset();
        Check("a flying building claims the ground under it",
            flyGrid.TryReserveCells(flyBuilding, "Barracks", flyVars, 0, 0, 1) &&
            flyGrid.OwnsCells(flyBuilding) &&
            !flyGrid.CanReserveCells(flySquatter, "Barracks", flyVars, 0, 0, 1));
        flyGrid.TryReserveCells(flySquatter, "Barracks", flyVars, 4, 0, 1);
        Check("landing on ground another building took is refused, and the old claim stays",
            !flyGrid.TryLandFlight(flyBuilding, "Barracks", flyVars, 4, 0, 1) &&
            flyGrid.OwnsCells(flyBuilding) &&
            flyGrid.CanReserveCells(flySquatter, "Barracks", flyVars, 4, 0, 1) &&
            !flyGrid.CanReserveCells(flySquatter, "Barracks", flyVars, 0, 0, 1));
        Check("landing on free ground re-claims it",
            flyGrid.TryLandFlight(flyBuilding, "Barracks", flyVars, 10, 0, 1) &&
            flyGrid.OwnsCells(flyBuilding) &&
            !flyGrid.CanReserveCells(flySquatter, "Barracks", flyVars, 10, 0, 1));
        flyGrid.ReleaseCells(flyBuilding);
        Check("a building that never claimed anything still lands",
            flyGrid.TryLandFlight(flyBuilding, "Barracks", flyVars, 20, 0, 1) &&
            !flyGrid.CanReserveCells(flySquatter, "Barracks", flyVars, 20, 0, 1));


        // ---- 61a/61b: the minimap reads the terrain grid, so water tints blue ----
        var mapVars = new EventVariables();
        var mapTerrain = new TerrainMap();
        var mapFog = new FogOfWarManager();
        mapFog.SetActor(new object(), 0, 0, 0, 5);
        mapTerrain.MarkArea(0, 0, 5, UnitTypes.Ground.Water);
        mapFog.Tick(new EventRuntime(new NullEventWorld()));
        MinimapSnapshot waterMap = Minimap.Build(mapVars, mapTerrain, mapFog, 0, 0, 0, 4, 4, null);
        Check("the snapshot samples a marked water cell as water",
            waterMap.Columns == 32 && waterMap.Rows == 32 &&
            waterMap.CellAt(16, 16).Water && waterMap.CellAt(16, 16).Fog == FogState.Visible &&
            waterMap.CellAt(0, 0).Water == false);
        Check("water tints blue and land tints green",
            Minimap.TintOf(new MinimapCell { Fog = FogState.Visible, Water = true }).B >
                Minimap.TintOf(new MinimapCell { Fog = FogState.Visible, Water = true }).R &&
            Minimap.TintOf(new MinimapCell { Fog = FogState.Visible }).G >
                Minimap.TintOf(new MinimapCell { Fog = FogState.Visible }).B);
        Check("unexplored ground stays dark whatever is under it",
            Minimap.TintOf(new MinimapCell { Fog = FogState.Unexplored, Water = true }).R == 0.03f &&
            Minimap.TintOf(new MinimapCell { Fog = FogState.Unexplored }).B == 0.04f);
        Check("remembered water is dimmer than visible water",
            Minimap.TintOf(new MinimapCell { Fog = FogState.Explored, Water = true }).B <
                Minimap.TintOf(new MinimapCell { Fog = FogState.Visible, Water = true }).B);
        MinimapSnapshot noTerrainMap = Minimap.Build(mapVars, null, mapFog, 0, 0, 0, 4, 4, null);
        Check("no terrain map means no water anywhere",
            noTerrainMap.CellAt(16, 16).Water == false && noTerrainMap.CellAt(3, 3).Water == false);
        Check("the panel covers 20 m by default and maps back",
            Minimap.ExtentFrom(mapVars) == 20 &&
            Minimap.GridFrom(mapVars) == 32 &&
            Minimap.SizeFrom(mapVars) == 220);
        Minimap.WorldToPanel(3, 0, 0, 0, 220, 20, out double panelX, out double panelY);
        Minimap.PanelToWorld(panelX, panelY, 0, 0, 220, 20, out double backX, out double backZ);
        Check("a world point survives the panel round trip",
            Math.Abs(panelX - 126.5) < 0.001 && Math.Abs(backX - 3) < 0.0001 && Math.Abs(backZ) < 0.0001);


        // ---- 61b: the view's pure helpers (cell layout, dot colours) ----
        Minimap.CellCenter(0, 0, 4, 8, 100, 50, out double c00x, out double c00z);
        Minimap.CellCenter(3, 3, 4, 8, 100, 50, out double c33x, out double c33z);
        Check("cell 0 sits at the panel's west and north edge, the last cell at the other corner",
            Math.Abs(c00x - 97) < 0.0001 && Math.Abs(c00z - 53) < 0.0001 &&
            Math.Abs(c33x - 103) < 0.0001 && Math.Abs(c33z - 47) < 0.0001);
        Check("the local player's dot is blue, an enemy's is red, a selected dot is yellow",
            Minimap.UnitTint(0, false).B > Minimap.UnitTint(0, false).R &&
            Minimap.UnitTint(1, false).R > Minimap.UnitTint(1, false).B &&
            Minimap.UnitTint(1, true).R == 1f && Minimap.UnitTint(1, true).G == 0.9f);
        Check("one colour keeps one hash and a different colour a different one",
            Minimap.TintHash(Minimap.TintOf(new MinimapCell { Fog = FogState.Visible, Water = true })) !=
                Minimap.TintHash(Minimap.TintOf(new MinimapCell { Fog = FogState.Visible })) &&
            Minimap.TintHash(Minimap.TintOf(new MinimapCell { Fog = FogState.Visible, Water = true })) ==
                Minimap.TintHash(Minimap.TintOf(new MinimapCell { Fog = FogState.Visible, Water = true })));
        Misty.Color waterColour = Minimap.ToColour(Minimap.TintOf(new MinimapCell { Fog = FogState.Visible, Water = true }));
        Check("the tint converts to an engine colour with full alpha",
            Math.Abs(waterColour.b - 0.55f) < 0.0001 && Math.Abs(waterColour.r - 0.12f) < 0.0001 &&
            waterColour.a == 1f);
        Check("the minimap draws every 0.2 seconds, not every tick",
            EventRuntime.MinimapUpdateSeconds == 0.2 &&
            EventRuntime.MinimapPanelName == "Minimap" &&
            EventRuntime.MinimapCellTemplateName == "MinimapCell" &&
            EventRuntime.MinimapDotTemplateName == "MinimapDot");


        // ---- 61b: a dot and a cell use the same origin and the same scale ----
        Minimap.WorldToPanel(20, 0, 0, 0, 8, 20, out double edgePanelX, out double edgePanelY);
        Minimap.WorldToPanel(0, 0, 0, 0, 8, 20, out double midPanelX, out double midPanelY);
        Check("a unit at the extent edge lands on the panel's edge, one at the centre on its centre",
            Math.Abs(edgePanelX - 8) < 0.0001 && Math.Abs(edgePanelY - 4) < 0.0001 &&
            Math.Abs(midPanelX - 4) < 0.0001 && Math.Abs(midPanelY - 4) < 0.0001);


        // ---- 61b: only seen cells get a clone, so the pool stays small ----
        Check("never-seen ground is not drawn, seen ground is",
            !Minimap.IsDrawn(new MinimapCell { Fog = FogState.Unexplored }) &&
            Minimap.IsDrawn(new MinimapCell { Fog = FogState.Explored }) &&
            Minimap.IsDrawn(new MinimapCell { Fog = FogState.Visible, Water = true }));
        MinimapSnapshot seenMap = Minimap.Build(mapVars, mapTerrain, mapFog, 0, 0, 0, 4, 4, null);
        int seenDrawn = Minimap.DrawnCount(seenMap);
        Check("a small lit patch draws far fewer cells than the grid holds",
            seenDrawn > 0 && seenDrawn < seenMap.Cells.Length / 4 &&
            Minimap.DrawnCount(waterMap) == seenDrawn &&
            Minimap.DrawnCount(null) == 0);

        // ---- 61c: a click on the panel maps back to a map point, and the camera pans there ----
        Minimap.PanelClickTarget(96, 54, 100, 50, 8, 20, out double westNorthX, out double westNorthZ);
        Check("a click on the panel's west-north corner asks for the map's west-north corner",
            Math.Abs(westNorthX - 80) < 0.0001 && Math.Abs(westNorthZ - 70) < 0.0001);
        Minimap.PanelClickTarget(100, 50, 100, 50, 8, 20, out double middleX, out double middleZ);
        Check("a click on the panel's middle asks for the map's middle",
            Math.Abs(middleX - 100) < 0.0001 && Math.Abs(middleZ - 50) < 0.0001);
        bool offPanel = Minimap.PanelClickTarget(110, 50, 100, 50, 8, 20, out double clampedX, out double clampedZ);
        Check("a click off the panel is not a panel click and its target stays inside the map",
            !offPanel && Math.Abs(clampedX - 120) < 0.0001 && Math.Abs(clampedZ - 50) < 0.0001);
        Check("the panel and its clones count as panel actors, other actors do not",
            Minimap.IsPanelActor("Minimap") && Minimap.IsPanelActor("MinimapCell 3") &&
            Minimap.IsPanelActor("MinimapDot 0") && !Minimap.IsPanelActor("Barracks") &&
            !Minimap.IsPanelActor("MinimapFrame") && !Minimap.IsPanelActor(""));

        // ---- 61d: the cheap text mode, one character per cell and no actors ----
        string waterText = Minimap.TextGrid(waterMap);
        string[] waterLines = waterText.Split('\n');
        Check("the text grid has one line per row and one character per cell",
            waterLines.Length == 32 && waterLines[0].Length == 32 && waterLines[31].Length == 32);
        Check("the text grid says unexplored, seen land and seen water apart",
            waterLines[0][0] == '.' && waterLines[16][16] == '~');
        string landText = Minimap.TextGrid(Minimap.Build(mapVars, null, null, 0, 0, 0, 4, 4, null));
        Check("with no fog and no water every cell reads as seen land",
            landText.IndexOf('#') >= 0 && landText.IndexOf('.') < 0 && landText.IndexOf('~') < 0);
        var textUnits = new List<MinimapUnit> { new MinimapUnit(0, 0, 0, false) };
        string[] friendlyLines = Minimap.TextGrid(
            Minimap.Build(mapVars, null, mapFog, 0, 0, 0, 4, 4, textUnits)).Split('\n');
        textUnits[0] = new MinimapUnit(0, 0, 1, false);
        string[] enemyLines = Minimap.TextGrid(
            Minimap.Build(mapVars, null, mapFog, 0, 0, 0, 4, 4, textUnits)).Split('\n');
        textUnits[0] = new MinimapUnit(0, 0, 1, true);
        string[] chosenLines = Minimap.TextGrid(
            Minimap.Build(mapVars, null, mapFog, 0, 0, 0, 4, 4, textUnits)).Split('\n');
        Check("a unit in the middle cell wins over the ground with its own letter",
            friendlyLines[16][16] == '@' && enemyLines[16][16] == 'x' && chosenLines[16][16] == '*');
        Check("no snapshot is an empty text, and the mode is on unless a sheet says otherwise",
            Minimap.TextGrid(null) == "" && Minimap.TextEnabled(mapVars));
        var quietVars = new EventVariables();
        quietVars.SetGlobal("MinimapText", ValueBox.OfNumber(0));
        Check("MinimapText 0 turns the text mode off", !Minimap.TextEnabled(quietVars));

        // ---- 60a: zoom (larger = closer), height and depth scaling, the globals ----
        Check("the zoom stays between a quarter and four times the authored framing",
            CameraRig.ClampZoom(0.1) == 0.25 && CameraRig.ClampZoom(9) == 4 &&
            CameraRig.ClampZoom(1) == 1 && CameraRig.MinZoom == 0.25 && CameraRig.MaxZoom == 4);
        Check("zoom camera by adds its step, and in comes closer than out",
            Math.Abs(CameraRig.ZoomBy(1, 0.1) - 1.1) < 0.0001 &&
            Math.Abs(CameraRig.ZoomedIn(1) - 1.1) < 0.0001 &&
            Math.Abs(CameraRig.ZoomedOut(1) - 0.9) < 0.0001 &&
            CameraRig.ZoomBy(4, 5) == 4 && CameraRig.ZoomBy(0.25, -5) == 0.25 &&
            Math.Abs(CameraRig.ZoomStep - 0.1) < 0.0001);
        Check("zoom divides the height and the depth, so a larger zoom comes closer",
            CameraRig.HeightFor(10, 1) == 10 && CameraRig.HeightFor(10, 2) == 5 &&
            CameraRig.HeightFor(10, 0.5) == 20 && CameraRig.DepthFor(-6, 2) == -3 &&
            CameraRig.DepthFor(-6, 0.5) == -12);
        Check("the height floor never pushes a scene camera that sits low up",
            CameraRig.HeightFor(1, 4) == CameraRig.MinHeight &&
            CameraRig.HeightFor(0.2, 4) == 0.2 && CameraRig.HeightFor(0, 4) == 0);
        Check("a closer camera pans slower, and a bad speed falls back to the default",
            Math.Abs(CameraRig.PanSpeedFor(6, 1) - 6) < 0.0001 &&
            Math.Abs(CameraRig.PanSpeedFor(6, 2) - 3) < 0.0001 &&
            Math.Abs(CameraRig.PanSpeedFor(0, 1) - CameraRig.DefaultPanSpeed) < 0.0001 &&
            Math.Abs(CameraRig.DefaultPanSpeed - 6) < 0.0001);
        var rigVars = new EventVariables();
        Check("the camera globals read their defaults before anything sets them",
            CameraRig.ZoomFrom(rigVars) == 1 &&
            CameraRig.ReadGlobal(rigVars, CameraRig.PanXVariable, 0) == 0 && !CameraRig.Free(rigVars));
        CameraRig.WriteGlobal(rigVars, CameraRig.ZoomVariable, 2);
        CameraRig.WriteGlobal(rigVars, CameraRig.PanXVariable, -3);
        CameraRig.WriteGlobal(rigVars, CameraRig.FreeVariable, 1);
        Check("a written camera global reads back, and CameraFree 1 arms it",
            CameraRig.ZoomFrom(rigVars) == 2 &&
            CameraRig.ReadGlobal(rigVars, CameraRig.PanXVariable, 0) == -3 && CameraRig.Free(rigVars));
        CameraRig.WriteGlobal(rigVars, CameraRig.FreeVariable, 0);
        Check("CameraFree 0 lets the rig go", !CameraRig.Free(rigVars));

        // ---- 60b: edge pan and key pan, both unit directions ----
        CameraRig.Step(3, 4, 1, 0, 5, out double stepX, out double stepZ);
        CameraRig.Step(3, 4, 1, 1, 10, out double diagX, out double diagZ);
        Check("a pan step moves the focus and a diagonal goes no further than a side",
            stepX == 8 && stepZ == 4 &&
            Math.Abs(diagX - (3 + 7.0710678)) < 0.0001 &&
            Math.Abs(diagZ - (4 + 7.0710678)) < 0.0001);
        Check("the middle of the screen does not pan, an edge does, a corner pans both ways",
            !CameraRig.EdgeDirection(400, 300, 800, 600, 12, out _, out _) &&
            CameraRig.EdgeDirection(4, 300, 800, 600, 12, out double leftX, out double leftZ) &&
            leftX == -1 && leftZ == 0 &&
            CameraRig.EdgeDirection(400, 596, 800, 600, 12, out double topX, out double topZ) &&
            topX == 0 && topZ == 1 &&
            CameraRig.EdgeDirection(796, 596, 800, 600, 12, out double cornerX, out double cornerZ) &&
            Math.Abs(cornerX - 0.70710678) < 0.0001 && Math.Abs(cornerZ - 0.70710678) < 0.0001);
        Check("a zero thickness falls back to the default band instead of never panning",
            CameraRig.EdgeDirection(4, 300, 800, 600, 0, out double zeroX, out double zeroZ) &&
            zeroX == -1 && zeroZ == 0);
        Check("held pan keys give a unit direction, opposite keys cancel, forward is +Z",
            CameraRig.KeyDirection(false, false, true, false, out double forwardX, out double forwardZ) &&
            forwardX == 0 && forwardZ == 1 &&
            !CameraRig.KeyDirection(true, true, false, false, out _, out _) &&
            CameraRig.KeyDirection(true, false, true, false, out double keyX, out double keyZ) &&
            Math.Abs(keyX + 0.70710678) < 0.0001 && Math.Abs(keyZ - 0.70710678) < 0.0001);
        Check("a pan word names its ground direction, and anything else names none",
            CameraRig.TryDirection("left", out double wordX, out double wordZ) &&
            wordX == -1 && wordZ == 0 &&
            CameraRig.TryDirection("forward", out _, out double forwardWordZ) && forwardWordZ == 1 &&
            CameraRig.TryDirection("back", out _, out double backWordZ) && backWordZ == -1 &&
            !CameraRig.TryDirection("sideways", out _, out _));
        Check("a pointer over the minimap never pans the view, even at a screen corner",
            !CameraRig.EdgePanDirection(4, 4, 800, 600, 12, true, out double overMapX, out double overMapZ) &&
            overMapX == 0 && overMapZ == 0 &&
            CameraRig.EdgePanDirection(4, 4, 800, 600, 12, false, out double offMapX, out double offMapZ) &&
            Math.Abs(offMapX + 0.70710678) < 0.0001 && Math.Abs(offMapZ + 0.70710678) < 0.0001 &&
            !CameraRig.EdgePanDirection(400, 300, 800, 600, 12, false, out _, out _));
        Check("the rig places the camera only when the zoom or the focus moved",
            !CameraRig.NeedsApply(1, 0, 0, 1, 0, 0) &&
            CameraRig.NeedsApply(2, 0, 0, 1, 0, 0) &&
            CameraRig.NeedsApply(1, 3, 0, 1, 0, 0) &&
            CameraRig.NeedsApply(1, 0, -2, 1, 0, 0));

        // ---- 60c: framing, the pitch clamp, the centred depth and the straight-down mode ----
        Check("the pitch stays between 1 and 90 degrees, with 45 as the default view",
            CameraFraming.ClampPitch(0) == 1 && CameraFraming.ClampPitch(120) == 90 &&
            CameraFraming.ClampPitch(45) == 45 && CameraFraming.DefaultPitch == 45);
        Check("the back offset is height over the tangent of the pitch",
            Math.Abs(CameraFraming.BackOffset(10, 45) - 10) < 0.0001 &&
            Math.Abs(CameraFraming.BackOffset(10, 60) - 10 / Math.Tan(Math.PI / 3)) < 0.0001 &&
            CameraFraming.BackOffset(-4, 45) == 0);
        Check("90 degrees is straight down, with no back offset, and 89.9 is not",
            CameraFraming.StraightDown(90) && !CameraFraming.StraightDown(89.9) &&
            CameraFraming.BackOffset(10, 90) < 1e-9 && CameraFraming.BackOffset(10, 120) < 1e-9 &&
            Math.Abs(CameraFraming.CenteredDepth(10, 90)) < 1e-9);
        Check("the depth that centres the target is negative, because the camera sits behind it",
            Math.Abs(CameraFraming.CenteredDepth(10, 45) + 10) < 0.0001 &&
            Math.Abs(CameraFraming.CenteredDepth(12, 60) + 12 / Math.Tan(Math.PI / 3)) < 0.0001);
        CameraPoint point = new CameraPoint(1, 2, 3).Plus(new CameraPoint(2, 3, 4)).Scaled(2);
        Check("a camera point adds and scales, and zero is the origin",
            point.X == 6 && point.Y == 10 && point.Z == 14 && CameraPoint.Zero.X == 0);

        // ---- 60d: follow easing, camera-relative move, camera stateOwnership ----
        Check("a follow closes the gap frame-rate independently, and 0 snaps",
            CameraFollow.Alpha(6, 0) == 0 && CameraFollow.Alpha(0, 0.1) == 1 &&
            CameraFollow.Alpha(-2, 0.1) == 1 &&
            Math.Abs(CameraFollow.Alpha(6, 1.0 / 6.0) - (1 - Math.Exp(-1))) < 0.0001);
        double firstHalf = CameraFollow.Alpha(6, 0.05);
        double twoHalves = 1 - (1 - firstHalf) * (1 - firstHalf);
        Check("two half ticks close the same gap as one full tick",
            Math.Abs(twoHalves - CameraFollow.Alpha(6, 0.1)) < 0.0001);
        Check("the follow keeps the shot the scene authored, and damping defaults to 6",
            CameraFollow.Offset(new CameraPoint(3, 4, 5), new CameraPoint(1, 1, 1)).X == 2 &&
            CameraFollow.Offset(new CameraPoint(3, 4, 5), new CameraPoint(1, 1, 1)).Y == 3 &&
            CameraFollow.Offset(new CameraPoint(3, 4, 5), new CameraPoint(1, 1, 1)).Z == 4 &&
            CameraFollow.DampingFrom(null) == 6 && CameraFollow.DefaultDamping == 6);
        var dampingVars = new EventVariables();
        dampingVars.SetGlobal("CameraFollowDamping", ValueBox.OfNumber(3));
        Check("a sheet's damping wins over the default", CameraFollow.DampingFrom(dampingVars) == 3);

        Check("a view heading is flat and unit length, and a straight-down view has none",
            CameraRelative.TryHeading(2, -9, 0, out double headingX, out double headingZ) &&
            Math.Abs(headingX - 1) < 0.0001 && Math.Abs(headingZ) < 0.0001 &&
            !CameraRelative.TryHeading(0, -1, 0, out _, out _));
        Check("move words follow the view: forward, back, and the two strafes",
            CameraRelative.TryResolve("forward", 0, 1, out double fwdX, out double fwdZ) &&
            fwdX == 0 && fwdZ == 1 &&
            CameraRelative.TryResolve("back", 0, 1, out double backDirX, out double backDirZ) &&
            backDirX == 0 && backDirZ == -1 &&
            CameraRelative.TryResolve("right", 0, 1, out double rightX, out double rightZ) &&
            rightX == 1 && rightZ == 0 &&
            CameraRelative.TryResolve("left", 0, 1, out double leftDirX, out double leftDirZ) &&
            leftDirX == -1 && leftDirZ == 0 &&
            !CameraRelative.TryResolve("up", 0, 1, out _, out _));
        CameraRelative.TryResolve("forward", 1, 0, out double eastX, out double eastZ);
        CameraRelative.TryResolve("left", 1, 0, out double northX, out double northZ);
        Check("facing east, forward walks east and left strafes north",
            eastX == 1 && eastZ == 0 && northX == 0 && northZ == 1);

        var stateOwner = new CameraState();
        bool stateIdle = stateOwner.PositionFor(false) == CameraState.PositionSource.None &&
            !stateOwner.OwnsPosition(false) && stateOwner.FreeOwns(true) && !stateOwner.FreeOwns(false);
        stateOwner.Follow(new object(), new CameraPoint(0, 5, -5));
        bool stateFollowed = stateOwner.PositionFor(true) == CameraState.PositionSource.Follow &&
            stateOwner.PositionFor(false) == CameraState.PositionSource.Follow &&
            !stateOwner.FreeOwns(true);
        stateOwner.LookAt(new object());
        bool stateAimClearedFollow = stateOwner.FollowTarget == null && stateOwner.LookAtTarget != null &&
            stateOwner.PositionFor(false) == CameraState.PositionSource.None;
        stateOwner.SnapTo(new object(), new CameraPoint(0, 8, -8));
        bool stateSnapKeptAim = stateOwner.PositionFor(false) == CameraState.PositionSource.At &&
            stateOwner.AtTarget != null && stateOwner.LookAtTarget != null && stateOwner.FollowTarget == null &&
            !stateOwner.FreeOwns(true);
        stateOwner.Follow(new object(), CameraPoint.Zero);
        bool stateFollowClearedAim = stateOwner.LookAtTarget == null && stateOwner.AtTarget == null;
        stateOwner.Release();
        bool stateReleased = stateOwner.FollowTarget == null && stateOwner.AtTarget == null &&
            stateOwner.LookAtTarget == null && stateOwner.PositionFor(false) == CameraState.PositionSource.None;
        Check("the camera has one position owner, and each verb clears what it must not fight",
            stateIdle && stateFollowed && stateAimClearedFollow && stateSnapKeptAim &&
            stateFollowClearedAim && stateReleased);
        var stateFollowActor = new object();
        var stateAtActor = new object();
        var stateAimActor = new object();
        var stateForget = new CameraState();
        stateForget.SnapTo(stateAtActor, CameraPoint.Zero);
        stateForget.LookAt(stateAimActor);
        stateForget.ForgetDead(target => ReferenceEquals(target, stateAimActor));
        Check("a dead aim is forgotten on its own, without losing the snap",
            stateForget.AtTarget != null && stateForget.LookAtTarget == null);
        stateForget.LookAt(stateAimActor);
        stateForget.ForgetDead(target => ReferenceEquals(target, stateAtActor));
        Check("a dead snap is forgotten and the aim that is still alive stays",
            stateForget.AtTarget == null && stateForget.LookAtTarget != null);
        // ---- 62f: first-person look (Flax Runtime/MouseLook.cs + CameraState first-person slot) ----
        {
            var lookVars = new EventVariables();
            Check("the look defaults to 0.12 degrees per pixel and 89 degrees of pitch",
                MouseLook.DefaultSensitivity == 0.12 && MouseLook.MaxPitch == 89.0 &&
                MouseLook.SensitivityFrom(null) == 0.12 && MouseLook.SensitivityFrom(lookVars) == 0.12);
            lookVars.SetGlobal(MouseLook.SensitivityVariable, ValueBox.OfNumber(0.2));
            Check("a sheet's LookSensitivity wins over the default",
                Math.Abs(MouseLook.SensitivityFrom(lookVars) - 0.2) < 1e-12);
            lookVars.SetGlobal(MouseLook.SensitivityVariable, ValueBox.OfNumber(0));
            bool zeroSensitivity = Math.Abs(MouseLook.SensitivityFrom(lookVars) - 0.12) < 1e-12;
            lookVars.SetGlobal(MouseLook.SensitivityVariable, ValueBox.OfNumber(-3));
            Check("a zero or negative LookSensitivity cannot freeze the look",
                zeroSensitivity && Math.Abs(MouseLook.SensitivityFrom(lookVars) - 0.12) < 1e-12);
            Check("the invert knobs are off unless a sheet sets them",
                !MouseLook.InvertFrom(lookVars, MouseLook.InvertXVariable) &&
                !MouseLook.InvertFrom(null, MouseLook.InvertYVariable));
            lookVars.SetGlobal(MouseLook.InvertXVariable, ValueBox.OfNumber(1));
            lookVars.SetGlobal(MouseLook.InvertYVariable, ValueBox.OfNumber(0));
            Check("LookInvertX 1 flips the turn and LookInvertY 0 does not",
                MouseLook.InvertFrom(lookVars, MouseLook.InvertXVariable) &&
                !MouseLook.InvertFrom(lookVars, MouseLook.InvertYVariable));

            MouseLook.Step(10, -5, 0, 0, 0.12, false, false, out double stillYaw, out double stillPitch);
            Check("a still mouse is exactly a no-op",
                stillYaw == 10 && stillPitch == -5);
            MouseLook.Step(0, 0, 10, 10, 0.12, false, false, out double moveYaw, out double movePitch);
            Check("a right and down flick turns right and tilts the view down",
                Math.Abs(moveYaw - 1.2) < 1e-12 && Math.Abs(movePitch - 1.2) < 1e-12);
            MouseLook.Step(0, 0, 10, 10, 0.12, true, true, out double invertYaw, out double invertPitch);
            Check("inverting both axes turns the flick into the opposite look",
                Math.Abs(invertYaw + 1.2) < 1e-12 && Math.Abs(invertPitch + 1.2) < 1e-12);
            MouseLook.Step(0, 0, 10, 0, 0, false, false, out double fallbackYaw, out _);
            Check("a zero sensitivity falls back to the default",
                Math.Abs(fallbackYaw - 1.2) < 1e-12);

            // The source's rule keeps 180 and -180 as they are, so the wrapped range is [-180, 180].
            Check("yaw wraps a full turn back into [-180, 180]",
                Math.Abs(MouseLook.WrapYaw(190) + 170) < 1e-12 &&
                Math.Abs(MouseLook.WrapYaw(-190) - 170) < 1e-12 &&
                MouseLook.WrapYaw(180) == 180 && MouseLook.WrapYaw(-180) == -180 &&
                MouseLook.WrapYaw(45) == 45 && MouseLook.WrapYaw(540) == -180);
            Check("pitch clamps just short of straight up and down",
                MouseLook.ClampPitch(100) == 89 && MouseLook.ClampPitch(-100) == -89 &&
                MouseLook.ClampPitch(30) == 30);

            var lookState = new CameraState();
            var lookPlayer = new object();
            lookState.Follow(new object(), new CameraPoint(0, 5, -5));
            lookState.LookAt(new object());
            lookState.EnterFirstPerson(lookPlayer, 190, 120);
            Check("a first-person player takes the camera from every other owner",
                lookState.IsFirstPerson && lookState.FollowTarget == null &&
                lookState.AtTarget == null && lookState.LookAtTarget == null &&
                lookState.PositionFor(true) == CameraState.PositionSource.FirstPerson &&
                lookState.PositionFor(false) == CameraState.PositionSource.FirstPerson &&
                lookState.OwnsPosition(true) && !lookState.FreeOwns(true));
            Check("entering first person starts level from the body's facing",
                Math.Abs(lookState.LookYaw + 170) < 1e-12 && lookState.LookPitch == 89);
            lookState.SetLook(-30, -40);
            Check("the look reads back the frame's wrapped and clamped answer",
                lookState.LookYaw == -30 && lookState.LookPitch == -40);
            lookState.SnapTo(new object(), CameraPoint.Zero);
            Check("camera at takes the view and ends the first-person mode",
                !lookState.IsFirstPerson && lookState.AtTarget != null &&
                lookState.PositionFor(false) == CameraState.PositionSource.At);
            lookState.EnterFirstPerson(lookPlayer, 0, 0);
            lookState.Follow(new object(), CameraPoint.Zero);
            Check("camera follows takes the view and ends the first-person mode",
                !lookState.IsFirstPerson && lookState.FollowTarget != null);
            lookState.EnterFirstPerson(lookPlayer, 0, 0);
            lookState.LookAt(new object());
            Check("camera looks at takes the aim and ends the first-person mode",
                !lookState.IsFirstPerson && lookState.LookAtTarget != null);

            var lookForget = new CameraState();
            lookForget.EnterFirstPerson(lookPlayer, 0, 0);
            lookForget.ForgetDead(target => !ReferenceEquals(target, lookPlayer));
            Check("a dead follow does not end a live first-person player", lookForget.IsFirstPerson);
            lookForget.ForgetDead(target => ReferenceEquals(target, lookPlayer));
            Check("a destroyed first-person player is forgotten",
                !lookForget.IsFirstPerson && lookForget.LookYaw == 0 && lookForget.LookPitch == 0);
            lookForget.EnterFirstPerson(lookPlayer, 40, -20);
            lookForget.Release();
            Check("releasing the camera leaves no first-person look behind",
                !lookForget.IsFirstPerson && lookForget.LookYaw == 0 && lookForget.LookPitch == 0);
        }

        // ---- 62f: augs (Flax Runtime/AugManager.cs) ----
        {
            Check("an aug level is the bare Aug_ variable",
                AugManager.IsLevelVariable("Aug_Cloak") && AugManager.IsLevelVariable("Aug_Jump"));
            // The suffix test ignores case, so `Aug_Speed` is a level but `aug_speed` is that
            // aug's speed knob. The source behaves the same way.
            Check("a lowercase speed knob is that aug's knob, not a new aug",
                !AugManager.IsLevelVariable("aug_speed"));
            Check("an aug's active flag is not a level",
                !AugManager.IsLevelVariable("Aug_Cloak_Active"));
            Check("an aug's cooldown is not a level",
                !AugManager.IsLevelVariable("Aug_Cloak_Cooldown"));
            Check("an aug's drain is not a level",
                !AugManager.IsLevelVariable("Aug_Cloak_Drain"));
            Check("an aug's speed knob is not a level",
                !AugManager.IsLevelVariable("Aug_Cloak_Speed"));
            Check("an aug's hide knob is not a level",
                !AugManager.IsLevelVariable("Aug_Cloak_Hide"));
            Check("a plain variable is not an aug level",
                !AugManager.IsLevelVariable("Praxis") && !AugManager.IsLevelVariable(""));
            Check("an aug name is prefixed once, so `Cloak` and `Aug_Cloak` are one aug",
                AugManager.LevelVariable("Cloak") == "Aug_Cloak" &&
                AugManager.LevelVariable("Aug_Cloak") == "Aug_Cloak" &&
                AugManager.LevelVariable(" Aug_Cloak ") == "Aug_Cloak" &&
                AugManager.AugName("Aug_Cloak") == "Cloak" && AugManager.AugName("Cloak") == "Cloak");
            Check("the four knob names hang off the level name",
                AugManager.ActiveVariable("Cloak") == "Aug_Cloak_Active" &&
                AugManager.CooldownVariable("Cloak") == "Aug_Cloak_Cooldown" &&
                AugManager.DrainVariable("Cloak") == "Aug_Cloak_Drain" &&
                AugManager.SpeedVariable("Cloak") == "Aug_Cloak_Speed" &&
                AugManager.HideVariable("Cloak") == "Aug_Cloak_Hide");

            var augVars = new EventVariables();
            var augHost = new object();
            var aug = AugManager.For(augVars, augHost);
            Check("the pool and its feel default to the source's numbers",
                aug.MaxEnergy() == 100 && aug.RegenPerSecond() == 4 &&
                aug.DrainPerSecond("Cloak") == 10 && aug.Energy() == 0 && aug.Praxis() == 0);
            augVars.SetLocal(augHost, "AugEnergyMax", ValueBox.OfNumber(0));
            augVars.SetLocal(augHost, "AugEnergyRegen", ValueBox.OfNumber(-2));
            augVars.SetLocal(augHost, "Aug_Cloak_Drain", ValueBox.OfNumber(-4));
            Check("a zero ceiling and a negative regen or drain fall back to the defaults",
                aug.MaxEnergy() == 100 && aug.RegenPerSecond() == 0 &&
                aug.DrainPerSecond("Cloak") == 10);
            augVars.SetLocal(augHost, "Aug_Cloak_Drain", ValueBox.OfNumber(0));
            Check("an authored drain of 0 is honoured, so a free aug stays free",
                aug.DrainPerSecond("Cloak") == 0);
            // Back to the numbers the rest of the checks rely on.
            augVars.SetLocal(augHost, "AugEnergyMax", ValueBox.OfNumber(100));
            augVars.SetLocal(augHost, "AugEnergyRegen", ValueBox.OfNumber(4));
            augVars.SetLocal(augHost, "Aug_Cloak_Drain", ValueBox.OfNumber(12));

            Check("a locked, cooling or short-pool aug cannot start",
                !aug.CanActivate("Cloak"));
            augVars.SetLocal(augHost, "Aug_Cloak", ValueBox.OfNumber(1));
            Check("a bought aug with an empty pool still cannot start", !aug.CanActivate("Cloak"));
            augVars.SetLocal(augHost, "AugEnergy", ValueBox.OfNumber(100));
            Check("a bought aug with a full pool can start", aug.CanActivate("Cloak"));
            augVars.SetLocal(augHost, "Aug_Cloak_Cooldown", ValueBox.OfNumber(2));
            Check("a cooling aug cannot start even with a full pool", !aug.CanActivate("Cloak"));
            augVars.SetLocal(augHost, "Aug_Cloak_Cooldown", ValueBox.OfNumber(0));
            Check("TryActivate writes the flag and the level stays",
                aug.TryActivate("Cloak") && aug.IsActive("Cloak") &&
                augVars.GetLocal(augHost, "Aug_Cloak").AsNumber() == 1);

            // One second with one aug on: 12/s of drain off a 100 pool.
            AugTickReport augTick = aug.Tick(1.0);
            Check("an active aug drains its own rate once per tick",
                Math.Abs(augTick.Energy - 88) < 1e-9 && augTick.AnyActive &&
                !augTick.Depleted && augTick.Deactivated.Count == 0);
            aug.Deactivate("Cloak");
            Check("Deactivate writes the flag off", !aug.IsActive("Cloak"));

            augVars.SetLocal(augHost, "AugEnergy", ValueBox.OfNumber(50));
            augTick = aug.Tick(1.0);
            Check("with nothing on, the pool refills by the regen rate and stops at the ceiling",
                Math.Abs(augTick.Energy - 54) < 1e-9 && !augTick.AnyActive);
            augVars.SetLocal(augHost, "AugEnergy", ValueBox.OfNumber(99));
            augTick = aug.Tick(1.0);
            Check("the refill never passes the ceiling", Math.Abs(augTick.Energy - 100) < 1e-9);

            // A flag written under the activation floor is refused and written back off.
            augVars.SetLocal(augHost, "AugEnergy", ValueBox.OfNumber(5));
            augVars.SetLocal(augHost, "Aug_Cloak_Active", ValueBox.OfBoolean(true));
            augTick = aug.Tick(0.0);
            Check("an active flag under the 10-energy floor is refused",
                !aug.IsActive("Cloak") && augTick.Deactivated.Contains("Aug_Cloak") &&
                !augTick.AnyActive);

            // A locked aug cannot be switched on by a flag either.
            augVars.SetLocal(augHost, "AugEnergy", ValueBox.OfNumber(100));
            augVars.SetLocal(augHost, "Aug_Locked", ValueBox.OfNumber(0));
            augVars.SetLocal(augHost, "Aug_Locked_Active", ValueBox.OfBoolean(true));
            augTick = aug.Tick(0.0);
            Check("a flag on a locked aug is refused",
                !augVars.GetLocal(augHost, "Aug_Locked_Active").AsBoolean() &&
                augTick.Deactivated.Contains("Aug_Locked"));

            // Running the pool empty switches every active aug off in the same tick.
            augVars.SetLocal(augHost, "AugEnergy", ValueBox.OfNumber(20));
            augVars.SetLocal(augHost, "Aug_Cloak_Cooldown", ValueBox.OfNumber(0));
            aug.Deactivate("Cloak");
            bool startedOnTwenty = aug.TryActivate("Cloak");
            augTick = aug.Tick(2.0); // 12/s for two seconds costs 24, and the pool holds 20
            Check("an empty pool switches the aug off and reports the depletion",
                startedOnTwenty && augTick.Depleted && !augTick.AnyActive &&
                Math.Abs(augTick.Energy) < 1e-9 &&
                !aug.IsActive("Cloak") && augTick.Deactivated.Contains("Aug_Cloak"));

            augVars.SetLocal(augHost, "Aug_Cloak_Cooldown", ValueBox.OfNumber(1.5));
            augTick = aug.Tick(1.0);
            Check("a cooldown ticks down and only reports the aug when it reaches 0",
                Math.Abs(aug.Cooldown("Cloak") - 0.5) < 1e-9 && augTick.Ready.Count == 0);
            augTick = aug.Tick(0.5);
            Check("a cooldown that reaches 0 is reported ready", augTick.Ready.Contains("Aug_Cloak"));

            // A fresh actor, so the pool, cooldowns and flags of the checks above cannot leak in.
            var speedVars = new EventVariables();
            var speedHost = new object();
            var speedAug = AugManager.For(speedVars, speedHost);
            speedVars.SetLocal(speedHost, "AugEnergy", ValueBox.OfNumber(100));
            speedVars.SetLocal(speedHost, "Aug_Haste", ValueBox.OfNumber(1));
            speedVars.SetLocal(speedHost, "Aug_Haste_Active", ValueBox.OfBoolean(true));
            speedVars.SetLocal(speedHost, "Aug_Haste_Speed", ValueBox.OfNumber(1.5));
            speedVars.SetLocal(speedHost, "Aug_Legs", ValueBox.OfNumber(1));
            speedVars.SetLocal(speedHost, "Aug_Legs_Active", ValueBox.OfBoolean(true));
            speedVars.SetLocal(speedHost, "Aug_Legs_Speed", ValueBox.OfNumber(2));
            speedAug.Tick(0.0);
            Check("active augs multiply their speeds together",
                Math.Abs(speedAug.SpeedFactor() - 3) < 1e-9);
            speedVars.SetLocal(speedHost, "Aug_Legs_Speed", ValueBox.OfNumber(100));
            Check("a typo cannot launch an actor: the product clamps at 10",
                Math.Abs(speedAug.SpeedFactor() - 10) < 1e-9);
            speedVars.SetLocal(speedHost, "Aug_Legs_Speed", ValueBox.OfNumber(0.01));
            Check("a typo cannot stop an actor: the product clamps at 0.1",
                Math.Abs(speedAug.SpeedFactor() - 0.1) < 1e-9);
            Check("an aug named Speed is read as its own speed knob, so it is not found",
                !speedAug.AugNames().Contains("Aug_Speed"));
            speedAug.Deactivate("Haste");
            speedAug.Deactivate("Legs");
            Check("nothing active means a speed factor of exactly 1", speedAug.SpeedFactor() == 1.0);

            augVars.SetLocal(augHost, "Aug_Cloak_Hide", ValueBox.OfNumber(1));
            augVars.SetLocal(augHost, "Aug_Cloak_Active", ValueBox.OfBoolean(true));
            Check("an active `_Hide` aug asks for the body to be hidden", aug.HidesBody());
            augVars.SetLocal(augHost, "Aug_Cloak_Hide", ValueBox.OfNumber(0));
            Check("an inactive `_Hide` flag hides nothing", !aug.HidesBody());
            augVars.SetLocal(augHost, "Aug_Speed", ValueBox.OfNumber(1));
            Check("an aug named Speed is not in the list either",
                !aug.AugNames().Contains("Aug_Speed"));

            augVars.SetLocal(augHost, "Praxis", ValueBox.OfNumber(12));
            Check("Praxis short of the price spends nothing",
                !aug.TrySpendPraxis(13) && aug.Praxis() == 12);
            Check("Praxis pays the price and leaves the rest",
                aug.TrySpendPraxis(5) && Math.Abs(aug.Praxis() - 7) < 1e-9);
            augVars.SetLocal(augHost, "Aug_Jump", ValueBox.OfNumber(1));
            Check("an unlock that cannot be paid leaves the level alone",
                !aug.TryUnlock("Jump", 100) && aug.Level("Jump") == 1);
            Check("an unlock that is paid raises the level by one",
                aug.TryUnlock("Jump", 2) && aug.Level("Jump") == 2 &&
                Math.Abs(aug.Praxis() - 5) < 1e-9);
            Check("the aug list holds only levels, sorted, without duplicates",
                aug.AugNames().Contains("Aug_Cloak") && aug.AugNames().Contains("Aug_Jump") &&
                !aug.AugNames().Contains("Aug_Cloak_Active") &&
                !aug.AugNames().Contains("Aug_Cloak_Hide"));
        }

        // ---- 62f: stealth (Flax Runtime/StealthSystem.cs + Runtime/AwarenessRegistry.cs) ----
        {
            Check("the stealth factors and the shadow radius are the source's numbers",
                StealthSystem.DefaultShadowFactor == 0.35 &&
                StealthSystem.DefaultCrouchFactor == 0.7 &&
                StealthSystem.DefaultShadowRadius == 1.5);
            Check("a guard in the light sees its full distance",
                StealthSystem.SightRadius(10, false, false) == 10);
            Check("a shadow keeps 35% of the sight",
                Math.Abs(StealthSystem.SightRadius(10, true, false) - 3.5) < 1e-9);
            Check("a crouching player keeps 70% of the sight",
                Math.Abs(StealthSystem.SightRadius(10, false, true) - 7) < 1e-9);
            Check("a crouching player in shadow keeps 0.35 x 0.7 of the sight",
                Math.Abs(StealthSystem.SightRadius(10, true, true) - 2.45) < 1e-9);
            Check("a factor above 1 is treated as 1, so a typo cannot widen a sight line",
                Math.Abs(StealthSystem.SightRadius(10, true, false, 5) - 10) < 1e-9 &&
                Math.Abs(StealthSystem.SightRadius(10, false, true, 0.35, 4) - 10) < 1e-9);
            Check("a negative factor hides the player completely",
                StealthSystem.SightRadius(10, true, false, -1) == 0);
            Check("a guard authored blind stays blind",
                StealthSystem.SightRadius(0, false, false) == 0 &&
                StealthSystem.SightRadius(-5, false, false) == 0);
            Check("a point inside a shadow zone is in shadow, and the edge counts too",
                StealthSystem.InShadow(0, 0, 0, 0, 2) &&
                StealthSystem.InShadow(2, 0, 0, 0, 2) &&
                StealthSystem.InShadow(1.2, 1.2, 0, 0, 2));
            Check("a point outside the circle, or a zone with no radius, is not in shadow",
                !StealthSystem.InShadow(2.01, 0, 0, 0, 2) &&
                !StealthSystem.InShadow(0, 0, 0, 0, 0) &&
                !StealthSystem.InShadow(0, 0, 0, 0, -3));
            Check("zones are measured centre to centre",
                Math.Abs(StealthSystem.ZoneDistance(0, 0, 3, 4) - 5) < 1e-9 &&
                StealthSystem.ZoneDistance(1, 1, 1, 1) == 0);

            Check("the four modes rank from normal to hostile, and anything else is down",
                Awareness.RankOf("normal") == 0 && Awareness.RankOf("suspicious") == 1 &&
                Awareness.RankOf("alarmed") == 2 && Awareness.RankOf("hostile") == 3 &&
                Awareness.RankOf("down") == Awareness.DownRank &&
                Awareness.RankOf("SPOTTED") == Awareness.DownRank &&
                Awareness.RankOf("") == Awareness.DownRank && Awareness.RankOf(null) == Awareness.DownRank);
            Check("a mode is trimmed and compared without case",
                Awareness.RankOf(" Hostile ") == Awareness.HostileRank &&
                Awareness.RankOf("ALARMED") == Awareness.AlarmedRank);
            Check("a rank turns back into the same mode word",
                Awareness.ModeOf(0) == "normal" && Awareness.ModeOf(1) == "suspicious" &&
                Awareness.ModeOf(2) == "alarmed" && Awareness.ModeOf(3) == "hostile" &&
                Awareness.ModeOf(Awareness.DownRank) == "down");
            Check("the sighting globals keep the source's names",
                Awareness.PositionXVariable == "LastKnownPlayerX" &&
                Awareness.PositionYVariable == "LastKnownPlayerY" &&
                Awareness.PositionZVariable == "LastKnownPlayerZ" &&
                Awareness.AgeVariable == "LastKnownPlayerAge" &&
                Awareness.ZoneAlertVariable == "ZoneAlert" &&
                Awareness.ZonePrefix == "ZoneAlert_" &&
                Awareness.DefaultMemorySeconds == 30);

            var aware = new Awareness();
            Check("no sighting reads as no memory",
                !aware.HasSighting && aware.Age == 0 && aware.X == 0);
            aware.ReportSighting(3, 1.5, -4, 100);
            aware.Tick(110);
            Check("a sighting ages from the clock reading it was made at",
                aware.HasSighting && Math.Abs(aware.Age - 10) < 1e-9 &&
                aware.X == 3 && aware.Y == 1.5 && aware.Z == -4);
            aware.Tick(140);
            Check("past the memory window the sighting is forgotten but the place stays readable",
                !aware.HasSighting && aware.Age == 0 && aware.X == 3 && aware.Z == -4);
            aware.ReportSighting(1, 0, 1, 0);
            aware.Tick(10000, 0);
            Check("a memory of 0 keeps a sighting forever", aware.HasSighting);
            aware.Forget();
            Check("Forget drops the sighting outright", !aware.HasSighting && aware.Age == 0);
            aware.ReportSighting(1, 0, 1, 50);
            aware.Tick(40);
            Check("a clock that runs backwards never gives a negative age",
                aware.HasSighting && aware.Age == 0);

            var zones = new Awareness();
            zones.RaiseZone("Atrium", Awareness.NormalRank);
            zones.RaiseZone("Atrium", Awareness.HostileRank);
            Check("a zone rises to its hottest report", zones.ZoneLevel("Atrium") == Awareness.HostileRank);
            zones.RaiseZone("Atrium", Awareness.NormalRank);
            Check("a lower report never lowers a zone", zones.ZoneLevel("Atrium") == Awareness.HostileRank);
            zones.RaiseZone("atrium", Awareness.SuspiciousRank);
            Check("zone names are compared without case", zones.ZoneLevel("ATRIUM") == Awareness.HostileRank);
            zones.RaiseZone("", Awareness.HostileRank);
            zones.RaiseZone("Cellar", Awareness.DownRank);
            Check("a nameless zone and a downed report raise nothing",
                zones.ZoneLevel("") == Awareness.DownRank &&
                zones.ZoneLevel("Cellar") == Awareness.DownRank);
            zones.ClearZones();
            Check("ClearZones empties the table the runtime rebuilds", zones.ZoneLevel("Atrium") == Awareness.DownRank);
        }

        // ---- 62f: the security cone (Flax Runtime/SecurityCone.cs + Bridge/SecurityCamera.cs) ----
        {
            Check("the camera's numbers are the source's values in metres",
                SecurityCone.DefaultFieldOfView == 70 &&
                SecurityCone.DefaultRange == 9 &&
                SecurityCone.DefaultFillSeconds == 2.5 &&
                SecurityCone.DefaultDrainSeconds == 4 &&
                SecurityCone.Full == 100 &&
                Math.Abs(SecurityCone.DefaultTargetHeight - 0.9) < 1e-9);
            Check("the meter, the kill switch and the alarm keep the source's global names",
                SecurityCone.DetectionVariable == "CameraDetection" &&
                SecurityCone.LiveVariable == "CamerasLive" &&
                SecurityCone.AlarmVariable == "AlarmRaised");
            Check("a body straight ahead and in range is in the cone",
                SecurityCone.InCone(0, 0, 5, 0, 0, 1, 70, 9) &&
                SecurityCone.InCone(0, 0, 9, 0, 0, 1, 70, 9));
            Check("a body past the range, or behind the lens, is outside the cone",
                !SecurityCone.InCone(0, 0, 9.01, 0, 0, 1, 70, 9) &&
                !SecurityCone.InCone(0, 0, -5, 0, 0, 1, 70, 9));
            double edge = 35 * Math.PI / 180;
            double over = 36 * Math.PI / 180;
            Check("half of the width is the edge, and the edge counts as inside",
                SecurityCone.InCone(Math.Sin(edge) * 4, 0, Math.Cos(edge) * 4, 0, 0, 1, 70, 9) &&
                !SecurityCone.InCone(Math.Sin(over) * 4, 0, Math.Cos(over) * 4, 0, 0, 1, 70, 9));
            Check("a lens with no forward vector sees nothing, and a body on the lens is inside",
                !SecurityCone.InCone(0, 0, 5, 0, 0, 0, 70, 9) &&
                SecurityCone.InCone(0, 0, 0, 0, 0, 1, 70, 9));
            Check("a range of zero or less sees nothing",
                !SecurityCone.InCone(0, 0, 0, 0, 0, 1, 70, 0) &&
                !SecurityCone.InCone(0, 0, 1, 0, 0, 1, 70, -3));
            Check("a width outside 0..360 is clamped, so it cannot wrap and see backwards",
                SecurityCone.InCone(Math.Sin(edge) * 4, 0, Math.Cos(edge) * 4, 0, 0, 1, -10, 9) == false &&
                !SecurityCone.InCone(Math.Sin(180 * Math.PI / 180) * 4, 0, Math.Cos(180 * Math.PI / 180) * 4,
                    0, 0, 1, 70, 9) &&
                SecurityCone.InCone(0, 0, -4, 0, 0, 1, 360, 9) &&
                SecurityCone.InCone(4, 0, 0, 0, 0, 1, 400, 9));
            Check("a sighting needs both the cone and a clear wall question",
                SecurityCone.Seen(true, true) && !SecurityCone.Seen(true, false) &&
                !SecurityCone.Seen(false, true));
            Check("the meter fills over the fill time and empties over the drain time",
                SecurityCone.Meter(0, true, 2.5, 2.5, 4) == 100 &&
                Math.Abs(SecurityCone.Meter(0, true, 1.25, 2.5, 4) - 50) < 1e-9 &&
                SecurityCone.Meter(100, false, 4, 2.5, 4) == 0 &&
                Math.Abs(SecurityCone.Meter(50, false, 2, 2.5, 4) - 0) < 1e-9);
            Check("the meter stays inside 0..100 through a long stare or a long wait",
                SecurityCone.Meter(100, true, 100, 2.5, 4) == 100 &&
                SecurityCone.Meter(0, false, 100, 2.5, 4) == 0 &&
                SecurityCone.Clamp(-5) == 0 && SecurityCone.Clamp(150) == 100 &&
                SecurityCone.Clamp(37) == 37);
            Check("a zero-length tick changes nothing, and a zero fill or drain time is a step",
                SecurityCone.Meter(40, true, 0, 2.5, 4) == 40 &&
                SecurityCone.Meter(40, false, -1, 2.5, 4) == 40 &&
                SecurityCone.Meter(0, true, 0.1, 0, 4) == 100 &&
                SecurityCone.Meter(100, false, 0.1, 2.5, 0) == 0);
        }

        // ---- 62f: the duct crawl (Flax Runtime/VentCrawl.cs + Bridge/VentVolume.cs) ----
        {
            Check("the duct's defaults are the source's values in metres",
                VentCrawl.DefaultWidth == 1.1 && VentCrawl.DefaultHeight == 0.9 &&
                VentCrawl.DefaultLength == 5 && VentCrawl.DefaultRadius == 0.25);
            Check("a correction under 5 mm is not worth writing",
                Math.Abs(VentCrawl.MoveEpsilon - 0.005) < 1e-12);
            Check("a point inside the box is inside, and the walls and ends count too",
                VentCrawl.Inside(0, 0, 0, 1.1, 0.9, 5) &&
                VentCrawl.Inside(1.1, 0.9, 5, 1.1, 0.9, 5) &&
                VentCrawl.Inside(-1.1, -0.9, -5, 1.1, 0.9, 5));
            Check("a point past a wall or an end is outside",
                !VentCrawl.Inside(1.11, 0, 0, 1.1, 0.9, 5) &&
                !VentCrawl.Inside(0, 0, 5.01, 1.1, 0.9, 5));
            Check("a box with a flat axis has no room on that axis, so only its centre is inside",
                VentCrawl.Inside(0, 0, 0, -4, 0.9, 5) &&
                !VentCrawl.Inside(0.1, 0, 0, -4, 0.9, 5));
            Check("an axis holds a value inside the walls less the body's radius",
                VentCrawl.Axis(0.3, 1.1, 0.25) == 0.3 &&
                Math.Abs(VentCrawl.Axis(5, 1.1, 0.25) - 0.85) < 1e-9 &&
                Math.Abs(VentCrawl.Axis(-5, 1.1, 0.25) + 0.85) < 1e-9);
            Check("a duct thinner than the body centres that axis instead of inverting it",
                VentCrawl.Axis(0.8, 0.2, 0.25) == 0 &&
                VentCrawl.Axis(-0.8, 0.2, 0.25) == 0 &&
                VentCrawl.Axis(0.5, 0.2, 0.5) == 0);
            Check("a negative radius or half-width counts as zero, never as a wider duct",
                VentCrawl.Axis(0.9, 1.1, -1) == 0.9 &&
                VentCrawl.Axis(0.9, -1.1, 0.25) == 0);
            Check("a body that poked through a wall is brought back by its radius",
                VentCrawl.Clamp(5, 5, 5, 1.1, 0.9, 5, 0.25,
                    out double cx, out double cy, out double cz) &&
                Math.Abs(cx - 0.85) < 1e-9 && Math.Abs(cy - 0.65) < 1e-9 &&
                Math.Abs(cz - 4.75) < 1e-9);
            Check("a point already inside comes back unchanged and asks for no write",
                !VentCrawl.Clamp(0.5, 0, 1, 1.1, 0.9, 5, 0.25,
                    out double ix, out double iy, out double iz) &&
                ix == 0.5 && iy == 0 && iz == 1);
            Check("a correction under the 5 mm epsilon is clamped but not written",
                !VentCrawl.Clamp(0.8505, 0, 0, 1.1, 0.9, 5, 0.25,
                    out double ex, out _, out _) &&
                Math.Abs(ex - 0.85) < 1e-9);
            Check("a body wider than the duct is centred on every axis",
                VentCrawl.Clamp(0.6, 0.6, 0.6, 0.2, 0.2, 0.2, 0.25,
                    out double wx, out double wy, out double wz) &&
                wx == 0 && wy == 0 && wz == 0);
        }

        // ---- 62f: the stance geometry (Flax Runtime/Stance.cs) ----
        {
            Check("a crouch keeps 55% of the standing height",
                Math.Abs(CrouchStance.Height(1.8) - 0.99) < 1e-9 &&
                Math.Abs(CrouchStance.HeightFactor - 0.55) < 1e-12);
            Check("a crouch never flattens the body below 20 cm",
                Math.Abs(CrouchStance.Height(0.1) - 0.2) < 1e-9 &&
                CrouchStance.Height(-3) == 0.2);
            Check("the shortened capsule keeps its feet on the floor",
                Math.Abs(CrouchStance.Centre(1.8, 0.9, 0.99) - 0.495) < 1e-9 &&
                Math.Abs(CrouchStance.Centre(1.8, 0.9, 0.99) -
                    (0.9 - 1.8 * 0.5) - 0.99 * 0.5) < 1e-9);
            Check("the body and the eye drop by half the lost height",
                Math.Abs(CrouchStance.Sink(1.8, 0.99) - 0.405) < 1e-9 &&
                Math.Abs(CrouchStance.Eye(1.6, 1.8, 0.99) - 1.195) < 1e-9);
            Check("a body that grew is not lifted, and an eye never sinks through the floor",
                CrouchStance.Sink(1.0, 1.8) == 0 &&
                CrouchStance.Eye(0.1, 1.8, 0.99) == 0);
            Check("the fallback body is a doorway height, so a body with no controller still crouches",
                Math.Abs(CrouchStance.DefaultBodyHeight - 1.8) < 1e-12 &&
                Math.Abs(CrouchStance.Eye(1.6, CrouchStance.DefaultBodyHeight,
                    CrouchStance.Height(CrouchStance.DefaultBodyHeight)) - 1.195) < 1e-9);
            Check("standing needs the height the crouch took away, plus a margin",
                Math.Abs(CrouchStance.Headroom(1.8, 0.99, CrouchStance.HeadroomMargin) - 0.86) < 1e-9 &&
                Math.Abs(CrouchStance.HeadroomMargin - 0.05) < 1e-12);
            Check("a body that grew needs only the margin, and a bad size asks for nothing",
                Math.Abs(CrouchStance.Headroom(1.0, 1.8, 0.05) - 0.05) < 1e-9 &&
                CrouchStance.Headroom(-2, 0.5, -1) == 0);
        }

        // ---- 62f: the air motion behind a jump on a CharacterController ----
        {
            Check("a take-off falls back at 9.81 m/s²",
                Math.Abs(AirMotion.Gravity - 9.81) < 1e-12 &&
                Math.Abs(AirMotion.VelocityAfter(3.5, 0.5) - (3.5 - 4.905)) < 1e-9);
            Check("a paused tick does not drop the body, and a broken tick changes nothing",
                AirMotion.VelocityAfter(2, 0) == 2 && AirMotion.VelocityAfter(2, -1) == 2 &&
                AirMotion.VelocityAfter(2, double.NaN) == 2);
            Check("the ground probe looks from the centre past the feet",
                Math.Abs(AirMotion.ProbeLength(1.8, AirMotion.GroundMargin) - 1.05) < 1e-9 &&
                Math.Abs(AirMotion.ProbeLength(-4, 0.1) - 0.1) < 1e-9);
            Check("a fall ends only on the ground and on the way down",
                AirMotion.TouchesDown(-0.5, true) && AirMotion.TouchesDown(0, true) &&
                !AirMotion.TouchesDown(0.5, true) && !AirMotion.TouchesDown(-0.5, false));
            Check("a fall from rest gains 9.81 m/s a second, downwards",
                Math.Abs(AirMotion.FallSpeed(0, 0.5) + 4.905) < 1e-9 &&
                Math.Abs(AirMotion.FallSpeed(0, 0)) < 1e-12);
            Check("a fall never goes faster than 20 m/s",
                Math.Abs(AirMotion.FallMax - 20) < 1e-12 &&
                AirMotion.FallSpeed(-19.9, 1) == -AirMotion.FallMax);
            Check("a rising speed is not a fall: it starts again from rest",
                Math.Abs(AirMotion.FallSpeed(3.5, 0.1) + 0.981) < 1e-9);

            // ---- 62f: the sight overlay (Flax Runtime/SightDebug.cs) ----
            var sightTable = new SightDebug();
            var guard = new object();
            sightTable.Set(guard, 2.6, null, 0);
            Check("debug sight keeps a 2.6 m sight ring and no post ring",
                sightTable.TryGet(guard, out SightDebug.Overlay sightOnly) &&
                Math.Abs(sightOnly.SightRadius - 2.6) < 1e-12 && sightOnly.ShowsSight &&
                !sightOnly.ShowsPost && sightOnly.Post == null);
            Check("the sight ray is drawn only while the player is inside the ring",
                sightOnly.ShowsRayTo(2.6) && sightOnly.ShowsRayTo(0.5) &&
                !sightOnly.ShowsRayTo(2.61));
            var guardPost = new object();
            sightTable.Set(guard, 2.6, guardPost, 2.2);
            Check("debug sight ... post ... keeps both rings",
                sightTable.TryGet(guard, out SightDebug.Overlay both) && both.ShowsSight &&
                both.ShowsPost && ReferenceEquals(both.Post, guardPost) &&
                Math.Abs(both.PostRadius - 2.2) < 1e-12);
            sightTable.Set(guard, 0, guardPost, 2.2);
            Check("a post ring without a sight radius shows the leash only",
                sightTable.TryGet(guard, out SightDebug.Overlay leash) && !leash.ShowsSight &&
                leash.ShowsPost && !leash.ShowsRayTo(0.1));
            sightTable.Set(guard, 0, guardPost, 0);
            Check("both radii at zero drop the overlay instead of keeping an empty one",
                !sightTable.IsShowing(guard) && sightTable.ActiveActors().Count == 0);
            var otherGuard = new object();
            sightTable.Set(guard, 2.6, null, 0);
            sightTable.Set(otherGuard, 3, null, 0);
            sightTable.Clear(guard);
            Check("debug off drops one actor and leaves the other",
                !sightTable.IsShowing(guard) && sightTable.IsShowing(otherGuard) &&
                sightTable.ActiveActors().Count == 1);
            sightTable.ClearAll();
            Check("a scene restart clears every overlay",
                sightTable.ActiveActors().Count == 0 && sightTable.Count == 0);
            sightTable.Set(guard, 2.6, null, 0);
            sightTable.Set(otherGuard, 3, null, 0);
            var sightBatch = new List<object>();
            int sightBatchCount = sightTable.Fill(sightBatch);
            Check("Fill hands the tick a reused list, so the idle path needs no new one",
                sightTable.Count == 2 && sightBatchCount == 2 && sightBatch.Count == 2 &&
                sightBatch.Contains(guard) && sightBatch.Contains(otherGuard));
            sightTable.ClearAll();
            Check("a second Fill clears the list it is given",
                sightTable.Fill(sightBatch) == 0 && sightBatch.Count == 0 && sightTable.Count == 0);
            SightDebug.RingPoint(0, SightDebug.RingSegments, 2, out double ringX, out double ringZ);
            SightDebug.RingPoint(SightDebug.RingSegments, SightDebug.RingSegments, 2,
                out double closeX, out double closeZ);
            SightDebug.RingPoint(SightDebug.RingSegments / 4, SightDebug.RingSegments, 2,
                out double quarterX, out double quarterZ);
            Check("a ring starts on +X, passes the quarter turn and closes on itself",
                Math.Abs(ringX - 2) < 1e-12 && Math.Abs(ringZ) < 1e-12 &&
                Math.Abs(quarterX) < 1e-12 && Math.Abs(quarterZ - 2) < 1e-12 &&
                Math.Abs(closeX - ringX) < 1e-9 && Math.Abs(closeZ - ringZ) < 1e-9 &&
                SightDebug.RingBars(2.6) == SightDebug.RingSegments && SightDebug.RingBars(0) == 0);
            Check("the port counts metres for the sight ray height and the ring lift",
                Math.Abs(SightDebug.RayEyeHeight - 0.5) < 1e-12 &&
                Math.Abs(SightDebug.RingLift - 0.02) < 1e-12);
            var debugSheet = Parse("when scene starts\n" +
                "  debug sight 2.6 post GuardPost by 2.2\n  debug off\n");
            var debugRaw = debugSheet.Events[0].Body[0].Statement as RawActionNode;
            ActionSpec debugSpec = debugRaw != null ? Actions.Parse(debugRaw.Words) : new ActionSpec();
            var debugOffRaw = debugSheet.Events[0].Body[1].Statement as RawActionNode;
            ActionSpec debugOffSpec = debugOffRaw != null ? Actions.Parse(debugOffRaw.Words) : new ActionSpec();
            Check("debug sight ... post ... parses both radii in metres, and debug off parses",
                debugSpec.Verb == ActionVerb.DebugSight && debugSpec.HasSightRadius &&
                Math.Abs(debugSpec.SightRadius - 2.6) < 1e-12 && debugSpec.HasPostRadius &&
                Math.Abs(debugSpec.PostRadius - 2.2) < 1e-12 && debugSpec.Thing == "GuardPost" &&
                debugSpec.Leftover == "" && debugOffSpec.Verb == ActionVerb.DebugOff);
            var readoutSheet = Parse("when scene starts\n  debug sighting report\n");
            var readoutRaw = readoutSheet.Events[0].Body[0].Statement as RawActionNode;
            ActionSpec readoutSpec = readoutRaw != null ? Actions.Parse(readoutRaw.Words) : new ActionSpec();
            var lostNumberSheet = Parse("when scene starts\n  debug sight post GuardPost by 2\n");
            var lostNumberRaw = lostNumberSheet.Events[0].Body[0].Statement as RawActionNode;
            ActionSpec lostNumberSpec = lostNumberRaw != null ? Actions.Parse(lostNumberRaw.Words) : new ActionSpec();
            Check("debug keeps the print alias, and a sight overlay that lost its number is refused",
                readoutSpec.Verb == ActionVerb.Print && readoutSpec.Thing == "sighting report" &&
                lostNumberSpec.Verb == ActionVerb.Unknown);

            // ---- 62f: the run's playstyle label (Flax Runtime/Playstyle.cs) ----
            Check("no kill and no takedown is a clean run",
                Playstyle.Derive(0, 0) == Playstyle.Clean && Playstyle.Derive(0, 0, 2) == Playstyle.Clean);
            Check("kills ahead name a lethal run and takedowns ahead name a stealth run",
                Playstyle.Derive(3, 1) == Playstyle.Lethal && Playstyle.Derive(1, 3) == Playstyle.Stealth);
            Check("a lead no wider than the bias keeps the run mixed",
                Playstyle.Derive(2, 2) == Playstyle.Mixed && Playstyle.Derive(3, 2, 2) == Playstyle.Mixed &&
                Playstyle.Derive(5, 4, 2) == Playstyle.Mixed && Playstyle.Derive(5, 4) == Playstyle.Lethal &&
                Playstyle.Derive(3, 1, 1) == Playstyle.Lethal);
            Check("a negative counter or bias is clamped, so there is no fifth label",
                Playstyle.Derive(-5, -5, -3) == Playstyle.Clean &&
                Playstyle.Derive(2, -1, -3) == Playstyle.Lethal &&
                Playstyle.Derive(-1, 2) == Playstyle.Stealth);
            Check("the four labels are the only labels, and the names are the source's",
                Playstyle.IsLabel(Playstyle.Clean) && Playstyle.IsLabel(Playstyle.Stealth) &&
                Playstyle.IsLabel(Playstyle.Lethal) && Playstyle.IsLabel(Playstyle.Mixed) &&
                !Playstyle.IsLabel("Clean") && !Playstyle.IsLabel("") &&
                Playstyle.Variable == "Playstyle" && Math.Abs(Playstyle.DefaultBias) < 1e-12 &&
                EventRuntime.PlaystyleLethalVariable == "LethalCount" &&
                EventRuntime.PlaystyleStealthVariable == "StealthCount" &&
                EventRuntime.PlaystyleBiasVariable == "PlaystyleBias");
            Check("the runtime's own label derivation is opt-in, so a sheet's own label is left alone",
                !Playstyle.AutoWrites(0) && !Playstyle.AutoWrites(-1) && Playstyle.AutoWrites(1) &&
                Playstyle.AutoWrites(0.5) && Playstyle.AutoVariable == "PlaystyleAuto" &&
                Playstyle.AutoVariable != Playstyle.Variable &&
                EventRuntime.PlaystyleAutoVariable == Playstyle.AutoVariable);
            Check("a body a climb, a duct or a grab moves owns its height, so the fall skips it",
                !AirMotion.MoveOwnsY(false, false, false) &&
                AirMotion.MoveOwnsY(true, false, false) && AirMotion.MoveOwnsY(false, true, false) &&
                AirMotion.MoveOwnsY(false, false, true));

            // ---- 62f: axis constraints x / y / z (Flax Runtime/AxisConstraint.cs) ----
            Check("no axis frozen is free movement, so a sheet that writes none walks as before",
                AxisConstraint.Of(false, false, false) == AxisFreeze.None &&
                AxisConstraint.OfNumbers(0, 0, 0) == AxisFreeze.None);
            Check("each axis is its own bit, and the three together are a pin",
                AxisConstraint.Of(true, false, false) == AxisFreeze.X &&
                AxisConstraint.Of(false, true, false) == AxisFreeze.Y &&
                AxisConstraint.Of(false, false, true) == AxisFreeze.Z &&
                AxisConstraint.Of(true, true, true) == AxisFreeze.All &&
                AxisConstraint.Of(true, false, true) == (AxisFreeze.X | AxisFreeze.Z));
            Check("an axis reads as frozen only when its own bit is set",
                AxisConstraint.IsFrozen(AxisFreeze.X, 'x') && AxisConstraint.IsFrozen(AxisFreeze.X, 'X') &&
                !AxisConstraint.IsFrozen(AxisFreeze.X, 'y') && AxisConstraint.IsFrozen(AxisFreeze.All, 'z') &&
                !AxisConstraint.IsFrozen(AxisFreeze.All, 'w') && !AxisConstraint.IsFrozen(AxisFreeze.None, 'x'));
            Check("a 1 in the sheet's own variable freezes that axis, and a missing one does not",
                AxisConstraint.OfNumbers(1, 0, 0) == AxisFreeze.X &&
                AxisConstraint.OfNumbers(0.4, 0.6, 0) == AxisFreeze.Y &&
                AxisConstraint.OfNumbers(1, 1, 1) == AxisFreeze.All);

            Misty.Vector3 freeStep, sliding, rising, climbing, pinned;
            Check("a free heading passes through untouched",
                EventRuntime.WalkHeading(AxisFreeze.None, new Misty.Vector3(0.6f, -0.8f, 0.25f), out freeStep) &&
                freeStep == new Misty.Vector3(0.6f, -0.8f, 0.25f));
            Check("a diagonal keeps the part it may travel, so an X-frozen body slides along Z",
                EventRuntime.WalkHeading(AxisFreeze.X, new Misty.Vector3(0.5f, 0f, 0.5f), out sliding) &&
                sliding == new Misty.Vector3(0f, 0f, 0.5f));
            Check("walking straight into a frozen axis stands still instead of sliding",
                !EventRuntime.WalkHeading(AxisFreeze.X, new Misty.Vector3(1f, 0f, 0f), out pinned) &&
                !EventRuntime.WalkHeading(AxisFreeze.All, new Misty.Vector3(0.2f, 0.3f, 0.4f), out pinned) &&
                AxisConstraint.StopsMove(pinned.x, pinned.y, pinned.z) &&
                !AxisConstraint.StopsMove(0, 0, 0.0001));
            Check("Y frozen drops the rise, while a climb along Y still works when Z is frozen",
                EventRuntime.WalkHeading(AxisFreeze.Y, new Misty.Vector3(0f, 1f, 0f), out rising) == false &&
                EventRuntime.WalkHeading(AxisFreeze.Z, new Misty.Vector3(0f, -1f, 0.75f), out climbing) &&
                climbing == new Misty.Vector3(0f, -1f, 0f));
            Check("each axis reads and mirrors under the name a sheet would gate on",
                EventRuntime.AxisXVariable == "ConstraintX" && EventRuntime.AxisYVariable == "ConstraintY" &&
                EventRuntime.AxisZVariable == "ConstraintZ" &&
                AxisConstraint.VariablePrefix == "Constraint" &&
                AxisConstraint.VariableName('w') == AxisConstraint.VariablePrefix);

            // ---- 62f fix: a walk shoves the dynamic body it runs into ----
            Check("a standing body shoves nothing, and a walk does",
                !BodyPush.CanShove(0) && BodyPush.CanShove(0.5) && BodyPush.Reach > 0f);
            double shoveX, shoveZ;
            BodyPush.Shove(1, 0, 3, 0, 0, out shoveX, out shoveZ);
            Check("a crate the walk runs into takes the walker's own pace",
                Math.Abs(shoveX - 3) < 1e-9 && Math.Abs(shoveZ) < 1e-9);
            BodyPush.Shove(1, 0, 3, 8, 0, out shoveX, out shoveZ);
            Check("a crate already moving that way faster is not slowed down",
                Math.Abs(shoveX - 8) < 1e-9 && Math.Abs(shoveZ) < 1e-9);
            BodyPush.Shove(1, 0, 10, 0, 0, out shoveX, out shoveZ);
            Check("a hard walk or a sprint leans a crate on at the capped pace instead of flinging it",
                Math.Abs(shoveX - BodyPush.MaxSpeed) < 1e-9 && Math.Abs(shoveZ) < 1e-9 &&
                BodyPush.ShoveSpeed(0, 10) == BodyPush.MaxSpeed &&
                BodyPush.ShoveSpeed(2, 10) == BodyPush.MaxSpeed &&
                BodyPush.ShoveSpeed(8, 10) == 8 && BodyPush.MaxSpeed <= 5);
            BodyPush.Shove(0, 1, 3, 1, 1, out shoveX, out shoveZ);
            Check("a shoved crate keeps the drift across the walk and gains the pace along it",
                Math.Abs(shoveX - 1) < 1e-9 && Math.Abs(shoveZ - 3) < 1e-9);
            AirMotion.Carry(1, 0, 10, out double carryX, out double carryZ);
            Check("a jump keeps a fixed carry capped at 3 m/s, so a fast walk cannot lengthen it",
                Math.Abs(carryX - AirMotion.CarryMax) < 1e-9 && Math.Abs(carryZ) < 1e-9 &&
                AirMotion.CarryMax <= 5);
            AirMotion.Carry(1, 0, 2, out carryX, out carryZ);
            Check("a walk slower than the cap carries its own pace into the jump",
                Math.Abs(carryX - 2) < 1e-9 && Math.Abs(carryZ) < 1e-9);
            AirMotion.Carry(0, 0, 10, out double stillX, out double stillZ);
            AirMotion.Carry(1, 0, 0, out double slowX, out double slowZ);
            Check("a jump from a standstill carries nothing, so it goes straight up",
                Math.Abs(stillX) < 1e-9 && Math.Abs(stillZ) < 1e-9 &&
                Math.Abs(slowX) < 1e-9 && Math.Abs(slowZ) < 1e-9);
            Check("only a walk from this tick or the tick before carries, so a released key leaves no drift",
                AirMotion.CarryFresh(100, 100) && AirMotion.CarryFresh(100, 99) &&
                !AirMotion.CarryFresh(100, 98) && !AirMotion.CarryFresh(100, int.MinValue) &&
                !AirMotion.CarryFresh(100, 101));
            Check("the jump and air numbers keep their Flax defaults and read a sheet's own my setting",
                AirMotion.Setting(0, 3) == 3 && AirMotion.Setting(-1, 3) == 3 &&
                AirMotion.Setting(double.NaN, 3) == 3 && AirMotion.Setting(2, 3) == 2 &&
                AirMotion.JumpStrength(0, false, 0, 0) == AirMotion.DefaultJump &&
                AirMotion.JumpStrength(0, false, 5, 0) == 5 &&
                AirMotion.JumpStrength(6, true, 0, 0) == 6 &&
                AirMotion.JumpStrength(0.05, true, 5, 0.5) == 0.5 &&
                Math.Abs(AirMotion.VelocityAfter(3.5, 0.5, 20) - (3.5 - 10)) < 1e-9 &&
                Math.Abs(AirMotion.FallSpeed(0, 0.5, 20) + 10) < 1e-9);
            Check("a sheet's carry cap and carry window change the jump carry, and a broken one falls back",
                AirMotion.WindowSetting(0, 1) == 0 && AirMotion.WindowSetting(2.7, 1) == 2 &&
                AirMotion.WindowSetting(-1, 1) == 1 && AirMotion.WindowSetting(double.NaN, 1) == 1 &&
                AirMotion.CarryFresh(100, 100, 0) && !AirMotion.CarryFresh(100, 99, 0) &&
                AirMotion.CarryFresh(100, 97, 3) && !AirMotion.CarryFresh(100, 96, 3) &&
                AirMotion.CarryFresh(100, 99, -1));
            AirMotion.Carry(1, 0, 10, 5, out double ownX, out double ownZ);
            AirMotion.Carry(1, 0, 10, 0, out double fallbackX, out double fallbackZ);
            Check("a sheet's own carry cap sets the hop pace, and zero keeps the 3 m/s cap",
                Math.Abs(ownX - 5) < 1e-9 && Math.Abs(ownZ) < 1e-9 &&
                Math.Abs(fallbackX - AirMotion.CarryMax) < 1e-9 && Math.Abs(fallbackZ) < 1e-9);
            Check("only a body in front of the walk is ahead, so a crate beside or behind it is spared",
                BodyPush.IsAhead(1, 0, 1, 0) && BodyPush.IsAhead(1, 1, 1, 1) &&
                !BodyPush.IsAhead(1, 0, -1, 0) && !BodyPush.IsAhead(1, 0, 0, 1) &&
                !BodyPush.IsAhead(1, 1, 1, -1) && !BodyPush.IsAhead(0, 0, 1, 0));
            BodyPush.Shove(0, 0, 3, 2, 2, out shoveX, out shoveZ);
            Check("a walk with no length leaves a body exactly as it was",
                Math.Abs(shoveX - 2) < 1e-9 && Math.Abs(shoveZ - 2) < 1e-9);
        }

        // ---- 38c: buffs (Flax Runtime/Buffs.cs) ----
        Check("a buff's time-left name is built the source's way",
            Buffs.TimeLeftName("stim") == "buff stim time left" &&
            Buffs.TryReadTimeLeft("buff stim time left", out string buffRead) && buffRead == "stim");
        Check("a plain variable is not a time-left read", !Buffs.TryReadTimeLeft("Speed", out _));
        Check("health stats keep one spelling for a buff", Buffs.CanonicalStat("hp") == "Health" &&
            Buffs.CanonicalStat("Max Health") == "MaxHealth" && Buffs.CanonicalStat("Speed") == "Speed");

        var buffVars = new EventVariables();
        var buffed = new object();
        buffVars.SetLocal(buffed, "Speed", ValueBox.OfNumber(5));
        var table = new Buffs();
        var stim = new BuffInstance { Name = "Stim", Duration = 8, Remaining = 8 };
        stim.Modifiers.Add(new BuffModifier { Stat = "Speed", Amount = 40, HasAmount = true });
        bool buffAdded = table.Add(buffVars, buffed, stim, out bool buffStarted);
        Check("add buff writes base + amount and records the base",
            buffAdded && buffStarted &&
            buffVars.GetLocal(buffed, "Speed").AsNumber() == 45 &&
            buffVars.GetLocal(buffed, "BaseSpeed").AsNumber() == 5 &&
            table.IsActive(buffed, "stim") && table.CountOf(buffed, "stim") == 1 &&
            table.TimeLeft(buffed, "stim") == 8);

        bool refreshed = table.Add(buffVars, buffed, stim, out bool refreshStarted);
        Check("refresh restarts the timer, keeps one copy and reports no start",
            refreshed && !refreshStarted && table.CountOf(buffed, "stim") == 1 &&
            buffVars.GetLocal(buffed, "Speed").AsNumber() == 45);

        var stack = new BuffInstance { Name = "Stim", Duration = 8, Remaining = 8, Rule = BuffRule.Stack };
        stack.Modifiers.Add(new BuffModifier { Stat = "Speed", Amount = 5, HasAmount = true });
        bool stacked = table.Add(buffVars, buffed, stack, out bool stackStarted);
        Check("stack runs a second copy and adds its modifiers",
            stacked && stackStarted && table.CountOf(buffed, "stim") == 2 &&
            buffVars.GetLocal(buffed, "Speed").AsNumber() == 50);

        var ignore = new BuffInstance { Name = "Stim", Duration = 8, Remaining = 8, Rule = BuffRule.Ignore };
        ignore.Modifiers.Add(new BuffModifier { Stat = "Speed", Amount = 100, HasAmount = true });
        Check("ignore refuses while the buff runs",
            !table.Add(buffVars, buffed, ignore, out _) && table.CountOf(buffed, "stim") == 2);

        var multiplyVars = new EventVariables();
        var hastened = new object();
        multiplyVars.SetLocal(hastened, "Speed", ValueBox.OfNumber(4));
        var multiplyTable = new Buffs();
        var haste = new BuffInstance { Name = "haste", Duration = 4, Remaining = 4 };
        haste.Modifiers.Add(new BuffModifier { Stat = "Speed", Multiplier = 1.5, HasMultiplier = true });
        haste.Modifiers.Add(new BuffModifier { Stat = "Speed", Amount = 10, HasAmount = true });
        multiplyTable.Add(multiplyVars, hastened, haste, out _);
        Check("a buff multiplies before it adds: base x 1.5 + 10",
            multiplyVars.GetLocal(hastened, "Speed").AsNumber() == 16);

        var statVars = new EventVariables();
        var wounded = new object();
        statVars.SetLocal(wounded, "Max Health", ValueBox.OfNumber(40));
        statVars.SetLocal(wounded, "BaseSpeed", ValueBox.OfNumber(3));
        var statTable = new Buffs();
        var armour = new BuffInstance { Name = "rally", Duration = 5, Remaining = 5 };
        armour.Modifiers.Add(new BuffModifier { Stat = "Max Health", Amount = 20, HasAmount = true });
        statTable.Add(statVars, wounded, armour, out _);
        Check("a buff canonicalises its stat wherever the sheet spelled it",
            HealthManager.Read(statVars, wounded, "MaxHealth") == 60 &&
            statVars.GetLocal(wounded, "Max Health").AsNumber() == 60);

        var endVars = new EventVariables();
        var healed = new object();
        endVars.SetLocal(healed, "Speed", ValueBox.OfNumber(5));
        endVars.SetLocal(healed, "BaseSpeed", ValueBox.OfNumber(3));
        var endTable = new Buffs();
        var shortBuff = new BuffInstance { Name = "stim", Duration = 2, Remaining = 2 };
        shortBuff.Modifiers.Add(new BuffModifier { Stat = "Speed", Amount = 40, HasAmount = true });
        endTable.Add(endVars, healed, shortBuff, out _);
        List<BuffEnd> ended = endTable.Tick(2.5);
        Check("a buff that runs out is reported, and its stats go back",
            ended.Count == 1 && ended[0].Name == "stim" &&
            endVars.GetLocal(healed, "Speed").AsNumber() == 5 &&
            endVars.GetLocal(healed, "BaseSpeed").AsNumber() == 3 &&
            !endTable.IsActive(healed, "stim"));

        var goneVars = new EventVariables();
        var buffedPlain = new object();
        goneVars.SetLocal(buffedPlain, "Speed", ValueBox.OfNumber(5));
        var goneTable = new Buffs();
        var goneBuff = new BuffInstance { Name = "stim", Duration = 2, Remaining = 2 };
        goneBuff.Modifiers.Add(new BuffModifier { Stat = "Speed", Amount = 40, HasAmount = true });
        goneTable.Add(goneVars, buffedPlain, goneBuff, out _);
        bool removed = goneTable.Remove(buffedPlain, "stim");
        Check("remove buff puts the stat back and drops the base it wrote",
            removed && goneVars.GetLocal(buffedPlain, "Speed").AsNumber() == 5 &&
            !goneVars.HasLocal(buffedPlain, "BaseSpeed") && !goneTable.Remove(buffedPlain, "stim"));

        var permanentTable = new Buffs();
        var passiveVars = new EventVariables();
        var passiveActor = new object();
        passiveVars.SetLocal(passiveActor, "Armor", ValueBox.OfNumber(1));
        var passive = new BuffInstance { Name = "Iron Skin", Permanent = true };
        passive.Modifiers.Add(new BuffModifier { Stat = "Armor", Amount = 2, HasAmount = true });
        permanentTable.Add(passiveVars, passiveActor, passive, out _);
        List<BuffEnd> neverEnded = permanentTable.Tick(1000);
        Check("a permanent buff never ticks down",
            neverEnded.Count == 0 && permanentTable.IsActive(passiveActor, "Iron Skin") &&
            passiveVars.GetLocal(passiveActor, "Armor").AsNumber() == 3);

        var buffSheet = Parse("when scene starts\n" +
            "  add buff \"stim\" to me for 8 seconds stack adding 40 to my Speed and multiplying my Speed by 1.5\n" +
            "  remove buff \"stim\" from me\n");
        var addNode = buffSheet.Events[0].Body[0].Statement as BuffNode;
        var removeNode = buffSheet.Events[0].Body[1].Statement as BuffNode;
        Check("add buff parses the name, target, duration, rule and both modifiers",
            addNode != null && !addNode.Remove && addNode.Name == "stim" && addNode.Target == "me" &&
            addNode.Rule == BuffRule.Stack && addNode.Modifiers.Count == 2 &&
            !addNode.Modifiers[0].Multiply && addNode.Modifiers[0].Stat == "Speed" &&
            addNode.Modifiers[1].Multiply && addNode.Modifiers[1].Stat == "Speed");
        Check("remove buff parses its target", removeNode != null && removeNode.Remove &&
            removeNode.Name == "stim" && removeNode.Target == "me");

        bool durationRefused = false;
        try
        {
            Parse("when scene starts\n  add buff \"stim\" to me adding 40 to my Speed\n");
        }
        catch (ParseException)
        {
            durationRefused = true;
        }
        Check("a buff line without a duration fails at load", durationRefused);

        // ---- 38d: named cooldown timers (Flax Runtime/Cooldowns.cs) ----
        var timerTable = new Cooldowns();
        var ability = new object();
        Check("a timer that was never started is ready",
            timerTable.Ready(ability, "stim") && timerTable.Remaining(ability, "stim") == 0);
        timerTable.Start(ability, "Stim", 10);
        Check("put on cooldown starts counting down",
            !timerTable.Ready(ability, "stim") && timerTable.Remaining(ability, "Stim") == 10);
        timerTable.Tick(4);
        Check("a timer loses the tick's time", timerTable.Remaining(ability, "stim") == 6);
        timerTable.Tick(7);
        Check("an expired timer reads ready and counts one completion",
            timerTable.Ready(ability, "stim") && timerTable.Completion(ability, "stim") == 1);
        timerTable.Tick(5);
        Check("a ready timer does not count again", timerTable.Completion(ability, "stim") == 1);
        timerTable.Start(ability, "stim", 0);
        Check("for 0 seconds reads ready at once and counts a completion",
            timerTable.Ready(ability, "stim") && timerTable.Completion(ability, "stim") == 2);

        var cdSheet = Parse("when 1 is pressed\n  put \"stim\" on cooldown for 10 seconds\n");
        var cdRaw = cdSheet.Events[0].Body[0].Statement as RawActionNode;
        ActionSpec cdSpec = cdRaw != null ? Actions.Parse(cdRaw.Words) : new ActionSpec();
        Check("put parses a quoted name and its duration",
            cdSpec.Verb == ActionVerb.PutOnCooldown && cdSpec.Thing == "stim" &&
            cdSpec.HasNumber && cdSpec.Number == 10);

        var readySheet = Parse("when 1 is pressed\n  my \"stim\" is ready\n  my \"stim\" is not ready\n");
        ConditionNode readyNode = Conditions.Parse(readySheet.Events[0].Body[0].Words);
        ConditionNode notReadyNode = Conditions.Parse(readySheet.Events[0].Body[1].Words);
        Check("my \"<name>\" is ready reads a named timer",
            readyNode.Kind == ConditionKind.CooldownReady && readyNode.Thing == "stim" && !readyNode.Negated &&
            notReadyNode.Kind == ConditionKind.CooldownReady && notReadyNode.Thing == "stim" && notReadyNode.Negated);

        TriggerDescriptor readyTrigger = TriggerClassifier.Classify(
            Parse("when \"stim\" is ready\n  print \"ready\"\n").Events[0].Trigger);
        TriggerDescriptor myReadyTrigger = TriggerClassifier.Classify(
            Parse("when my \"stim\" is ready\n  print \"ready\"\n").Events[0].Trigger);
        Check("when \"<name>\" is ready is its own edge",
            readyTrigger.Kind == TriggerKind.CooldownReady && readyTrigger.RequireName == "stim" &&
            myReadyTrigger.Kind == TriggerKind.CooldownReady && myReadyTrigger.RequireName == "stim");

        // ---- 38e: the spell table and cast (Flax Spells.cs / SpellCasting.cs) ----
        SpellData.LoadData(Parse("when game starts\n" +
            "  set FireballMana to 10\n  set FireballCooldown to 1.2\n  set FireballDamage to 20\n" +
            "  set FireballBlast to 1.8\n  set FireballElement to \"fire\"\n" +
            "  set FireballBullet to \"Fireball\"\n  set FireballSpeed to 4.2\n" +
            "  set FireballLife to 2.5\n  set FireballSound to \"fireball\"\n" +
            "  set HealMana to 15\n  set HealCooldown to 2\n  set HealBullet to \"\"\n"));
        var spellVars = new EventVariables();
        bool fireKnown = SpellData.TryGet(spellVars, "fireball", out SpellStats fireStats);
        Check("a spell row reads back with its own numbers",
            fireKnown && fireStats.Name == "Fireball" && fireStats.Mana == 10 &&
            fireStats.Cooldown == 1.2 && fireStats.Damage == 20 && fireStats.Blast == 1.8 &&
            fireStats.Speed == 4.2 && fireStats.Life == 2.5 && fireStats.Bullet == "Fireball" &&
            fireStats.Element == "fire" && fireStats.Sound == "fireball");
        Check("a spell with no row has the ported defaults in metres",
            !SpellData.TryGet(spellVars, "Banana", out _) &&
            SpellData.TryGet(spellVars, "Heal", out SpellStats healStats) &&
            healStats.Bullet == "" && healStats.Mana == 15 &&
            new SpellStats().Speed == 4 && new SpellStats().Mana == 10);
        var liveVars = new EventVariables();
        bool liveBefore = SpellData.IsKnown(liveVars, "Live");
        liveVars.SetGlobal("LiveMana", ValueBox.OfNumber(3));
        bool liveAfter = SpellData.IsKnown(liveVars, "Live");
        Check("a spell that exists only as live globals is a spell", !liveBefore && liveAfter &&
            SpellData.TryGet(liveVars, "Live", out SpellStats liveStats) && liveStats.Mana == 3);

        var caster = new object();
        var castVars = new EventVariables();
        castVars.SetLocal(caster, "MaxMana", ValueBox.OfNumber(20));
        castVars.SetLocal(caster, "Mana", ValueBox.OfNumber(20));
        var castTimers = new Cooldowns();
        CastDecision unknownCast = SpellCasting.Decide(castVars, castTimers, caster, "Banana");
        Check("an unknown spell is refused before anything is spent",
            unknownCast.Outcome == CastOutcome.UnknownSpell && unknownCast.Spell == null &&
            castVars.GetLocal(caster, "Mana").AsNumber() == 20);

        CastDecision castOnce = SpellCasting.Decide(castVars, castTimers, caster, "Fireball");
        Check("a cast spends the mana and starts the spell's timer",
            castOnce.Cast && castVars.GetLocal(caster, "Mana").AsNumber() == 10 &&
            !castTimers.Ready(caster, "Fireball") && castTimers.Remaining(caster, "Fireball") == 1.2);
        CastDecision castTwice = SpellCasting.Decide(castVars, castTimers, caster, "Fireball");
        Check("a second cast in the same tick is refused and spends nothing more",
            castTwice.Outcome == CastOutcome.CoolingDown &&
            castVars.GetLocal(caster, "Mana").AsNumber() == 10);

        castTimers.Tick(2);
        int doneBefore = castTimers.Completion(caster, "Fireball");
        castVars.SetLocal(caster, "Mana", ValueBox.OfNumber(5));
        CastDecision shortPurse = SpellCasting.Decide(castVars, castTimers, caster, "Fireball");
        Check("a short purse refuses the cast and starts no timer",
            shortPurse.Outcome == CastOutcome.NoMana &&
            castVars.GetLocal(caster, "Mana").AsNumber() == 5 &&
            castTimers.Ready(caster, "Fireball") &&
            castTimers.Completion(caster, "Fireball") == doneBefore);

        var poorCaster = new object();
        CastDecision noPurse = SpellCasting.Decide(castVars, castTimers, poorCaster, "Fireball");
        Check("no mana pool at all refuses the cast",
            noPurse.Outcome == CastOutcome.NoMana);

        var castSheet = Parse("when 1 is pressed\n  cast \"Fireball\"\n  cast \"Heal\" at player\n");
        var castRaw = castSheet.Events[0].Body[0].Statement as RawActionNode;
        var healRaw = castSheet.Events[0].Body[1].Statement as RawActionNode;
        ActionSpec fireSpec = castRaw != null ? Actions.Parse(castRaw.Words) : new ActionSpec();
        ActionSpec healSpec = healRaw != null ? Actions.Parse(healRaw.Words) : new ActionSpec();
        Check("cast parses a quoted spell and an optional target",
            fireSpec.Verb == ActionVerb.Cast && fireSpec.Thing == "Fireball" && fireSpec.To == "" &&
            healSpec.Verb == ActionVerb.Cast && healSpec.Thing == "Heal" && healSpec.To == "player");

        TriggerDescriptor failsTrigger = TriggerClassifier.Classify(
            Parse("when cast fails \"Fireball\"\n  print \"no\"\n").Events[0].Trigger);
        TriggerDescriptor myFailsTrigger = TriggerClassifier.Classify(
            Parse("when my cast fails \"Heal\"\n  print \"no\"\n").Events[0].Trigger);
        Check("when cast fails names the spell in both shapes",
            failsTrigger.Kind == TriggerKind.CastFailed && failsTrigger.RequireName == "Fireball" &&
            myFailsTrigger.Kind == TriggerKind.CastFailed && myFailsTrigger.RequireName == "Heal");

        // ---- 38g: per-player tech on weapon numbers (Flax Tech.cs / WeaponData.Effective) ----
        Check("a weapon tech global is spelled per player",
            Tech.WeaponBonusName(1, "Pistol", "Damage") == "Player2 PistolDamage" &&
            Tech.WeaponMultiplierName(1, "Pistol", "Damage") == "Player2 PistolDamageBonusMultiplier" &&
            Tech.VariableName(0, "StimPack") == "Player1 StimPack");

        var techVars = new EventVariables();
        Check("a player with no upgrades reads the base number",
            Tech.Scale(techVars, 1, "PistolDamage", 10) == 10);
        techVars.SetGlobal("Player2 PistolDamage", ValueBox.OfNumber(5));
        Check("a bonus adds to the base", Tech.Scale(techVars, 1, "PistolDamage", 10) == 15);
        techVars.SetGlobal("Player2 PistolDamageBonusMultiplier", ValueBox.OfNumber(2));
        Check("a multiplier scales the base before the bonus adds",
            Tech.Scale(techVars, 1, "PistolDamage", 10) == 25);
        Check("the other player is untouched", Tech.Scale(techVars, 0, "PistolDamage", 10) == 10);
        techVars.SetGlobal("Player2 PistolBullet", ValueBox.OfText("Rocket"));
        Check("a text field can be overridden per player",
            Tech.TryOverride(techVars, 1, "PistolBullet", out ValueBox techText) &&
            techText.AsText() == "Rocket" &&
            !Tech.TryOverride(techVars, 0, "PistolBullet", out _));

        var basePistolVars = new EventVariables();
        Check("the base pistol is data-only before tech",
            WeaponData.TryGet(basePistolVars, "Pistol", out WeaponStats basePistol) &&
            basePistol.Damage == 10 && basePistol.Bullet == "Bullet");
        WeaponStats upgraded = WeaponData.ApplyTech(basePistol, techVars, 1);
        Check("player 2's upgrades change that player's numbers only",
            upgraded.Damage == 25 && upgraded.Bullet == "Rocket" && basePistol.Damage == 10 &&
            WeaponData.ApplyTech(basePistol, techVars, 0).Damage == 10 &&
            WeaponData.ApplyTech(basePistol, techVars, 0).Bullet == "Bullet");
        Check("a field with no per-player value keeps its base",
            upgraded.Reload == basePistol.Reload && upgraded.FireRate == basePistol.FireRate);

        var techLevels = new EventVariables();
        Tech.SetLevel(techLevels, 1, "StimPack", 2);
        Check("the level half is unchanged by the weapon half",
            Tech.LevelOf(techLevels, 1, "StimPack") == 2 && Tech.LevelOf(techLevels, 0, "StimPack") == 0 &&
            Tech.Scale(techLevels, 1, "PistolDamage", 10) == 10);

        // ---- 39: the skill tree (Flax SkillData / SkillTree / SkillEffects) ----
        SkillData.LoadData(Parse("when game starts\n" +
            "  set FireMasteryCost to 1\n  set FireMasteryMaxLevel to 2\n" +
            "  set FireMasteryStat to \"FireDamage\"\n  set FireMasteryBuff to \"burn\"\n" +
            "  set FireMasteryBuffAmount to 3\n" +
            "  set StormBoltCost to 1\n  set StormBoltMaxLevel to 1\n" +
            "  set StormBoltPrereq to \"Fire Mastery\"\n  set StormBoltPrereqLevel to 2\n" +
            "  set StormBoltSpell to \"StormBolt\"\n"));
        var skillVars = new EventVariables();
        Check("a skill row reads its fields and defaults",
            SkillData.TryGet(skillVars, "fire mastery", out SkillStats fireSkill) &&
            fireSkill.Name == "FireMastery" && fireSkill.Cost == 1 && fireSkill.MaxLevel == 2 &&
            fireSkill.Stat == "FireDamage" && fireSkill.Buff == "burn" && fireSkill.BuffAmount == 3 &&
            SkillData.TryGet(skillVars, "StormBolt", out SkillStats boltSkill) &&
            boltSkill.Prereq == "Fire Mastery" && boltSkill.PrereqLevel == 2 && boltSkill.Spell == "StormBolt");
        Check("a skill that no row defines is unknown",
            !SkillData.IsKnown(skillVars, "Banana") && !SkillData.TryGet(skillVars, "Banana", out _));

        var hero = new object();
        var heroVars = new EventVariables();
        var heroBuffs = new Buffs();
        var heroEffects = new SkillEffects();
        Check("no skill points refuses the spend",
            SkillTree.Spend(heroVars, hero, "Fire Mastery") == SkillSpendResult.NoPoints &&
            SkillTree.ReadLevel(heroVars, hero, "Fire Mastery") == 0);

        SkillTree.AwardPoints(heroVars, hero, 3);
        SkillSpendResult firstLevel = SkillTree.Learn(heroVars, heroBuffs, heroEffects, hero, "Fire Mastery", out SkillEffect firstEffect);
        Check("a spend buys one level and applies the node",
            firstLevel == SkillSpendResult.Success &&
            SkillTree.ReadLevel(heroVars, hero, "Fire Mastery") == 1 &&
            SkillTree.ReadPoints(heroVars, hero) == 2 &&
            // The node's `Stat` rises by 1, and its passive adds `BuffAmount` 3 on that same stat.
            heroVars.GetLocal(hero, "FireDamage").AsNumber() == 4 &&
            heroBuffs.IsActive(hero, "burn") && heroBuffs.TimeLeft(hero, "burn") == double.PositiveInfinity &&
            firstEffect != null && firstEffect.BuffStarted && firstEffect.Spell == "");
        Check("the passive buff carries BuffAmount on the node's stat",
            heroVars.GetLocal(hero, "FireDamage").AsNumber() == 4);

        SkillEffect duplicate = heroEffects.Apply(heroVars, heroBuffs, hero, fireSkill, 1);

        Check("the same level never applies twice",
            duplicate == null && heroVars.GetLocal(hero, "FireDamage").AsNumber() == 4 &&
            heroEffects.LevelsBought(hero, "Fire Mastery") == 1);

        Check("a prerequisite below its level refuses the spend",
            SkillTree.Spend(heroVars, hero, "Storm Bolt") == SkillSpendResult.MissingPrerequisite);
        SkillTree.Learn(heroVars, heroBuffs, heroEffects, hero, "Fire Mastery");
        Check("the second level unlocks the prerequisite",
            SkillTree.ReadLevel(heroVars, hero, "Fire Mastery") == 2 &&
            SkillTree.Learn(heroVars, heroBuffs, heroEffects, hero, "Storm Bolt") == SkillSpendResult.Success &&
            SkillTree.IsMaxed(heroVars, hero, "Storm Bolt") &&
            SkillTree.Spend(heroVars, hero, "Storm Bolt") != SkillSpendResult.Success);

        Check("a spell a node names is locked until that node is learned",
            !SkillTree.IsSpellUnlocked(heroVars, new object(), "StormBolt") &&
            SkillTree.IsSpellUnlocked(heroVars, hero, "StormBolt") &&
            SkillTree.IsSpellUnlocked(heroVars, hero, "Fireball"));

        int refunded = SkillTree.Reset(heroVars, heroBuffs, heroEffects, hero);
        Check("reset skills refunds the levels bought and takes the effects back",
            refunded == 3 && SkillTree.ReadPoints(heroVars, hero) == 3 &&
            SkillTree.ReadLevel(heroVars, hero, "Fire Mastery") == 0 &&
            !heroBuffs.IsActive(hero, "burn") &&
            heroVars.GetLocal(hero, "FireDamage").AsNumber() == 0 &&
            !SkillTree.IsSpellUnlocked(heroVars, hero, "StormBolt"));
        // A skill buff starts at level 1 and ends at level 2, so give the hero the same edge.
        heroVars.SetLocal(hero, "FireMasteryLevel", ValueBox.OfNumber(1));
        Check("a hand-set level is cleared but refunds nothing",
            SkillTree.Reset(heroVars, heroBuffs, heroEffects, hero) == 0 &&
            SkillTree.ReadLevel(heroVars, hero, "Fire Mastery") == 0);

        var skillSheet = Parse("when 1 is pressed\n  spend skill point on \"Fire Mastery\"\n  reset skills\n");
        var spendRaw = skillSheet.Events[0].Body[0].Statement as RawActionNode;
        var resetRaw = skillSheet.Events[0].Body[1].Statement as RawActionNode;
        ActionSpec spendSpec = spendRaw != null ? Actions.Parse(spendRaw.Words) : new ActionSpec();
        ActionSpec resetSpec = resetRaw != null ? Actions.Parse(resetRaw.Words) : new ActionSpec();
        Check("spend and reset parse as their own actions",
            spendSpec.Verb == ActionVerb.SpendSkillPoint && spendSpec.Thing == "Fire Mastery" &&
            resetSpec.Verb == ActionVerb.ResetSkills);

        var learnedSheet = Parse("when 1 is pressed\n  my \"Fire Mastery\" is learned\n  my \"Storm Bolt\" is maxed\n");
        ConditionNode learnedNode = Conditions.Parse(learnedSheet.Events[0].Body[0].Words);
        ConditionNode maxedNode = Conditions.Parse(learnedSheet.Events[0].Body[1].Words);
        Check("the learned and maxed conditions name their skill",
            learnedNode.Kind == ConditionKind.SkillLearned && learnedNode.Thing == "Fire Mastery" &&
            maxedNode.Kind == ConditionKind.SkillMaxed && maxedNode.Thing == "Storm Bolt");

        TriggerDescriptor learnedTrigger = TriggerClassifier.Classify(
            Parse("when skill learned \"Fire Mastery\"\n  print \"ok\"\n").Events[0].Trigger);
        TriggerDescriptor resetTrigger = TriggerClassifier.Classify(
            Parse("when skills reset\n  print \"ok\"\n").Events[0].Trigger);
        TriggerDescriptor myResetTrigger = TriggerClassifier.Classify(
            Parse("when my skills reset\n  print \"ok\"\n").Events[0].Trigger);
        Check("the skill triggers are their own edges",
            learnedTrigger.Kind == TriggerKind.SkillLearned && learnedTrigger.RequireName == "Fire Mastery" &&
            resetTrigger.Kind == TriggerKind.SkillsReset && myResetTrigger.Kind == TriggerKind.SkillsReset);

        // ---- 40a: checkpoint and respawn (Flax Checkpoints / ActionWords) ----
        var checkpointVars = new EventVariables();
        var checkpointActor = new object();
        Check("no checkpoint reads as none",
            !Checkpoints.TryRead(checkpointVars, checkpointActor, out _));

        Checkpoints.Save(checkpointVars, checkpointActor,
            new CheckpointPose { X = 1.5, Y = 2.25, Z = -3.0, Yaw = 45.0 });
        Check("a checkpoint reads back all four",
            Checkpoints.TryRead(checkpointVars, checkpointActor, out CheckpointPose savedPose) &&
            savedPose.X == 1.5 && savedPose.Y == 2.25 && savedPose.Z == -3.0 && savedPose.Yaw == 45.0 &&
            checkpointVars.GetLocal(checkpointActor, "CheckpointX").AsNumber() == 1.5 &&
            checkpointVars.GetLocal(checkpointActor, "CheckpointY").AsNumber() == 2.25 &&
            checkpointVars.GetLocal(checkpointActor, "CheckpointZ").AsNumber() == -3.0 &&
            checkpointVars.GetLocal(checkpointActor, "CheckpointYaw").AsNumber() == 45.0);

        var partialHost = new object();
        checkpointVars.SetLocal(partialHost, "CheckpointX", ValueBox.OfNumber(7));
        Check("a partial checkpoint is not a checkpoint",
            !Checkpoints.TryRead(checkpointVars, partialHost, out _));

        double halfTurn = Math.Sqrt(0.5);
        Check("yaw of an identity rotation is 0", Checkpoints.YawOf(0, 0, 0, 1) == 0);
        Check("yaw of a quarter turn is 90",
            Math.Abs(Checkpoints.YawOf(0, halfTurn, 0, halfTurn) - 90.0) < 1e-9);
        Check("yaw of the other quarter turn is -90",
            Math.Abs(Checkpoints.YawOf(0, -halfTurn, 0, halfTurn) + 90.0) < 1e-9);
        Check("yaw of a half turn is 180",
            Math.Abs(Math.Abs(Checkpoints.YawOf(0, 1, 0, 0)) - 180.0) < 1e-9);

        ActionSpec checkpointSpec = Actions.Parse(Raw("save checkpoint"));
        ActionSpec respawnSpec = Actions.Parse(Raw("respawn at Checkpoint2"));
        ActionSpec respawnBad = Actions.Parse(Raw("respawn Checkpoint2"));
        ActionSpec saveBindingsSpec = Actions.Parse(Raw("save bindings"));
        Check("save checkpoint parses as its own action",
            checkpointSpec.Verb == ActionVerb.SaveCheckpoint && checkpointSpec.Leftover == "");
        Check("respawn at a thing parses",
            respawnSpec.Verb == ActionVerb.Respawn && respawnSpec.To == "Checkpoint2" &&
            respawnSpec.Leftover == "");
        Check("respawn without `at` is unknown",
            respawnBad.Verb == ActionVerb.Unknown && respawnBad.Leftover == "respawn Checkpoint2");
        Check("save bindings keeps its own verb", saveBindingsSpec.Verb == ActionVerb.SaveBindings);
        Check("save on its own is still unknown", Actions.Parse(Raw("save")).Verb == ActionVerb.Unknown);

        // ---- 40b: the save slot file (Flax SaveFile) ----
        string saveRoot = Path.Combine(Path.GetTempPath(), "eventharness-saves-" + Guid.NewGuid().ToString("N"));
        string saveFolder = SaveFile.SaveFolder(saveRoot);
        try
        {
            Check("a slot name normalizes", SaveFile.NormalizeSlot("My Slot!") == "my-slot");
            Check("a blank slot is the default slot", SaveFile.NormalizeSlot("  ") == SaveFile.DefaultSlot);
            Check("an unsafe slot stays inside Saves",
                SaveFile.PathFor(saveRoot, "../slot1").StartsWith(saveFolder + Path.DirectorySeparatorChar));
            Check("a slot file carries the extension", SaveFile.FileNameFor("Slot 1") == "slot-1.json");

            var save = new SaveData();
            save.Scene.Name = "Level1";
            save.Scene.Additive.Add("Hud");
            save.Globals.Add(SaveVariable.FromBox("Zed", ValueBox.OfText("hello \"there\"\n")));
            save.Globals.Add(SaveVariable.FromBox("Alpha", ValueBox.OfNumber(3.5)));
            save.Globals.Add(SaveVariable.FromBox("Flag", ValueBox.OfBoolean(true)));
            save.Globals.Add(SaveVariable.FromBox("Empty", null));
            var savedActor = new SaveActor { Source = "Player", Actor = "Hero", State = "idle", Player = 1 };
            savedActor.Variables.Add(SaveVariable.FromBox("Health", ValueBox.OfNumber(7)));
            var savedBag = new SaveBagEntry { Thing = "Potion", Count = 2 };
            savedBag.Instances.Add("Potion1");
            savedActor.Bag.Add(savedBag);
            savedActor.Equipped.Add("Sword");
            savedActor.Transform.Position = new SaveVector { X = 1, Y = 2, Z = -3 };
            save.Actors.Add(savedActor);
            save.Spawned.Add(new SaveSpawned { Kind = SaveSpawned.KindClone, Source = "Enemy", Name = "Enemy2" });
            var savedRoll = new SaveItemRoll { Actor = "Ring1", Base = "Ring", DisplayName = "Fiery Ring" };
            savedRoll.Stats.Add(new SaveItemStat { Stat = "Strength", Value = 2 });
            savedRoll.Affixes.Add("Fiery");
            save.Items.Add(savedRoll);
            save.Rng.Seed = 42;

            SaveFile.Write(saveRoot, "My Slot!", save);
            Check("a written slot exists under its normalized name",
                SaveFile.Exists(saveRoot, "my-slot") && Directory.GetFiles(saveFolder).Length == 1);

            SaveFileResult slot = SaveFile.TryRead(saveRoot, "my-slot");
            Check("a written save reads back Ok", slot.Status == SaveFileStatus.Ok && slot.Loaded && !slot.HasWarning);
            Check("a save says what wrote it",
                slot.Data.Format == SaveFile.FormatName && slot.Data.Version == SaveFile.SchemaVersion &&
                slot.Data.Slot == "my-slot" && slot.Data.SavedAt.Length > 0);
            Check("a number stays a number",
                Saved(slot.Data, "Alpha") != null && Saved(slot.Data, "Alpha").Kind == "number" &&
                Saved(slot.Data, "Alpha").Number == 3.5);
            Check("a text stays text, escapes kept",
                Saved(slot.Data, "Zed") != null && Saved(slot.Data, "Zed").Kind == "text" &&
                Saved(slot.Data, "Zed").Text == "hello \"there\"\n");
            Check("a boolean stays a boolean",
                Saved(slot.Data, "Flag") != null && Saved(slot.Data, "Flag").Kind == "boolean" &&
                Saved(slot.Data, "Flag").Boolean);
            Check("an unset variable stays none",
                Saved(slot.Data, "Empty") != null && Saved(slot.Data, "Empty").Kind == "none" &&
                Saved(slot.Data, "Empty").ToBox().IsNone());
            Check("globals are written in name order",
                slot.Data.Globals.Count == 4 && slot.Data.Globals[0].Name == "Alpha" &&
                slot.Data.Globals[1].Name == "Empty" && slot.Data.Globals[2].Name == "Flag" &&
                slot.Data.Globals[3].Name == "Zed");
            Check("the scene, actor, spawned and item sections survive",
                slot.Data.Scene.Name == "Level1" && slot.Data.Scene.Additive.Count == 1 &&
                slot.Data.Scene.Additive[0] == "Hud" && slot.Data.Actors.Count == 1 &&
                slot.Data.Actors[0].Actor == "Hero" && slot.Data.Actors[0].State == "idle" &&
                slot.Data.Actors[0].Player == 1 && slot.Data.Actors[0].Transform.Position.Z == -3 &&
                slot.Data.Actors[0].Bag.Count == 1 && slot.Data.Actors[0].Bag[0].Count == 2 &&
                slot.Data.Actors[0].Bag[0].Instances[0] == "Potion1" && slot.Data.Actors[0].Equipped[0] == "Sword" &&
                slot.Data.Spawned.Count == 1 && slot.Data.Spawned[0].Kind == SaveSpawned.KindClone &&
                slot.Data.Items.Count == 1 && slot.Data.Items[0].Stats[0].Stat == "Strength" &&
                slot.Data.Items[0].Affixes[0] == "Fiery" && slot.Data.Rng.Seed == 42);
            Check("the same globals write the same bytes",
                SaveFile.Serialize(save) == SaveFile.Serialize(save) &&
                SaveFile.Serialize(save).Contains("\"format\": \"event-manager-save\""));

            Check("a missing slot is Missing, not failed",
                SaveFile.TryRead(saveRoot, "nope").Status == SaveFileStatus.Missing);

            string slotPath = SaveFile.PathFor(saveRoot, "my-slot");
            string slotText = File.ReadAllText(slotPath);
            File.WriteAllText(SaveFile.PathFor(saveRoot, "broken"),
                "{\"format\": \"event-manager-save\", \"version\": 1, \"globals\": [");
            SaveFileResult broken = SaveFile.TryRead(saveRoot, "broken");
            Check("a truncated file is Corrupt and carries no data",
                broken.Status == SaveFileStatus.Corrupt && broken.Data == null && broken.Message.Length > 0);

            File.WriteAllText(SaveFile.PathFor(saveRoot, "newer"),
                slotText.Replace("\"version\": 1", "\"version\": 99"));
            SaveFileResult newer = SaveFile.TryRead(saveRoot, "newer");
            Check("a newer schema is refused and left unread",
                newer.Status == SaveFileStatus.NewerVersion && newer.Data == null && !newer.Loaded);

            File.WriteAllText(SaveFile.PathFor(saveRoot, "foreign"),
                slotText.Replace("event-manager-save", "some-other-tool"));
            Check("an unknown format is Corrupt",
                SaveFile.TryRead(saveRoot, "foreign").Status == SaveFileStatus.Corrupt);

            File.WriteAllText(SaveFile.PathFor(saveRoot, "older"),
                slotText.Replace("\"version\": 1", "\"version\": 0"));
            SaveFileResult older = SaveFile.TryRead(saveRoot, "older");
            Check("an older schema loads with a warning",
                older.Status == SaveFileStatus.OlderVersion && older.Loaded && older.HasWarning &&
                older.Data.Globals.Count == 4);

            SaveFile.Write(saveRoot, "my-slot", new SaveData());
            Check("a second write to one slot replaces its file",
                Directory.GetFiles(saveFolder, "my-slot.*").Length == 1 && !File.Exists(slotPath + ".tmp"));
            Check("delete removes the slot file",
                SaveFile.Delete(saveRoot, "my-slot") && !SaveFile.Exists(saveRoot, "my-slot"));
            Check("deleting a gone slot says it was gone", !SaveFile.Delete(saveRoot, "my-slot"));
        }
        finally
        {
            if (Directory.Exists(saveRoot))
            {
                try { Directory.Delete(saveRoot, true); } catch (IOException) { }
            }
        }

        // ---- 40c: the snapshot and the load order (Flax SaveSnapshot) ----
        var snapshotVars = new EventVariables();
        snapshotVars.SetGlobal("Gold", ValueBox.OfNumber(10));
        snapshotVars.SetGlobal("Hero", ValueBox.OfText("Ana"));
        snapshotVars.SetGlobal("LevelName", ValueBox.OfText("Forest"));
        snapshotVars.SetGlobal("LevelNumber", ValueBox.OfNumber(2));

        var captureScene = new SaveScene { Name = " Level1 " };
        captureScene.Additive.Add("Hud");
        captureScene.Additive.Add("hud");
        captureScene.Additive.Add("Level1");
        SaveData captured = SaveSnapshot.Capture(snapshotVars, captureScene);

        Check("capture reads the scene, its overlays and the level",
            captured.Scene.Name == "Level1" && captured.Scene.Additive.Count == 1 &&
            captured.Scene.Additive[0] == "Hud" && captured.Scene.LevelName == "Forest" &&
            captured.Scene.LevelNumber == 2);
        Check("capture writes every global in name order",
            captured.Globals.Count == 4 && captured.Globals[0].Name == "Gold" &&
            captured.Globals[1].Name == "Hero" && captured.Globals[2].Name == "LevelName" &&
            captured.Globals[3].Name == "LevelNumber");

        SaveData capturedWithHooks = SaveSnapshot.Capture(snapshotVars, captureScene, new SaveSnapshotHooks
        {
            CaptureSpawns = () => new List<SaveSpawned> { new SaveSpawned { Name = "Enemy2" } },
            CaptureActors = () => new List<SaveActor> { new SaveActor { Actor = "Hero" } },
            CaptureItems = () => new List<SaveItemRoll> { new SaveItemRoll { Actor = "Ring1" } },
        });
        Check("capture fills the sections the hooks answer for",
            capturedWithHooks.Spawned.Count == 1 && capturedWithHooks.Actors.Count == 1 &&
            capturedWithHooks.Items.Count == 1);

        var loadData = new SaveData();
        loadData.Scene.Name = "Level1";
        loadData.Scene.Additive.Add("Hud");
        loadData.Globals.Add(SaveVariable.FromBox("Gold", ValueBox.OfNumber(99)));
        loadData.Globals.Add(SaveVariable.FromBox("Hero", ValueBox.OfText("Bo")));
        loadData.Spawned.Add(new SaveSpawned { Name = "Enemy2" });
        loadData.Actors.Add(new SaveActor { Actor = "Hero" });
        loadData.Items.Add(new SaveItemRoll { Actor = "Ring1" });

        var order = new List<string>();
        var sceneBridge = new StubSaveBridge();
        sceneBridge.OnLoad = name =>
        {
            order.Add("scene " + name);
            // What the reloaded scene's own `when scene starts` code writes.
            snapshotVars.SetGlobal("Gold", ValueBox.OfNumber(1));
            return true;
        };
        sceneBridge.OnAdd = name => order.Add("scene " + name);
        var loadHooks = new SaveSnapshotHooks
        {
            RestoreSpawns = records => order.Add("spawns"),
            RestoreActors = records => order.Add("actors"),
            RestoreItems = records => order.Add("items"),
        };
        var affixRegistry = new ItemAffixes();
        var ring = new object();
        var ringRoll = new ItemRoll { Base = "Ring", DisplayName = "Fiery Ring" };
        ringRoll.Stats.Add(new ItemStat("Strength", 2));
        affixRegistry.Stamp(ring, ringRoll);

        bool snapshotLoaded = SaveSnapshot.Load(snapshotVars, affixRegistry, loadData, sceneBridge, loadHooks);
        Check("a load reloads the scene, then globals, then spawns, actors and items",
            snapshotLoaded && string.Join(",", order) == "scene Level1,scene Hud,spawns,actors,items");
        Check("the saved globals win over what the scene start wrote",
            snapshotVars.GetGlobal("Gold").AsNumber() == 99 && snapshotVars.GetGlobal("Hero").AsText() == "Bo");
        Check("a load replaces the globals, it does not merge them",
            !snapshotVars.HasGlobal("LevelName") && !snapshotVars.HasGlobal("LevelNumber"));
        Check("a load forgets the affix registry", !affixRegistry.HasRoll(ring));

        var untouched = new EventVariables();
        untouched.SetGlobal("Gold", ValueBox.OfNumber(5));
        var refusedScene = new StubSaveBridge { CanLoad = false };
        var refusedOrder = new List<string>();
        string refusal = "";
        bool refusedLoad = SaveSnapshot.Load(untouched, null, loadData, refusedScene, new SaveSnapshotHooks
        {
            Warn = message => refusal = message,
            RestoreActors = records => refusedOrder.Add("actors"),
        });
        Check("a save whose scene is gone changes nothing",
            !refusedLoad && refusedOrder.Count == 0 && untouched.GetGlobal("Gold").AsNumber() == 5 &&
            refusedScene.Looks.Count == 1 && refusal.Length > 0);
        Check("a save with no scene at all still loads",
            SaveSnapshot.Load(new EventVariables(), null, new SaveData(), null));

        var gaps = new List<string>();
        bool gapsLoaded = SaveSnapshot.Load(new EventVariables(), null, loadData, sceneBridge,
            new SaveSnapshotHooks { Warn = message => gaps.Add(message) });
        Check("a section this build cannot restore says so once per section",
            gapsLoaded && gaps.Count == 3);

        // ---- 40d: actor, spawned-root and rolled-item records (Flax SaveActors/SaveSpawns/SaveItems) ----
        var actorVars = new EventVariables();
        var heroHost = new object();
        actorVars.SetLocal(heroHost, "Score", ValueBox.OfNumber(3));
        actorVars.SetLocal(heroHost, "Health", ValueBox.OfNumber(7));
        var heroView = new SaveActorView
        {
            Host = heroHost, Source = "Player", Actor = "Hero", Player = 1, Physics = true,
            State = "idle", SpawnedFrom = "HeroTemplate",
        };
        heroView.Transform.Position = new SaveVector { X = 1, Y = 2, Z = 3 };
        heroView.Bag.Add(new SaveBagEntry { Thing = "Potion", Count = 2 });
        heroView.Equipped.Add("Sword");
        var ghostView = new SaveActorView { Host = new object(), Actor = "Ghost", Source = "Enemy" };
        List<SaveActor> actorRecords = SaveActors.Capture(actorVars, new[] { ghostView, heroView });
        Check("a capture writes one record per sheet, sorted by name",
            actorRecords.Count == 2 && actorRecords[0].Actor == "Ghost" && actorRecords[1].Actor == "Hero");
        Check("a record keeps the identity, state and place",
            actorRecords[1].Source == "Player" && actorRecords[1].Player == 1 && actorRecords[1].Physics &&
            actorRecords[1].State == "idle" && actorRecords[1].SpawnedFrom == "HeroTemplate" &&
            actorRecords[1].Transform.Position.Z == 3 && actorRecords[1].Bag[0].Count == 2 &&
            actorRecords[1].Equipped[0] == "Sword");
        Check("a record keeps every per-object variable, sorted",
            actorRecords[1].Variables.Count == 2 && actorRecords[1].Variables[0].Name == "Health" &&
            actorRecords[1].Variables[1].Name == "Score");

        var riderView = new SaveActorView
        {
            Host = new object(), Actor = "Rider", Source = "Ped", Vehicle = "Car", Driver = true,
        };
        SaveActor riderRecord = SaveActors.CaptureOne(new EventVariables(), riderView);
        Check("a record keeps the vehicle binding and driver flag",
            riderRecord.Vehicle == "Car" && riderRecord.Driver);
        var plainRecord = SaveActors.CaptureOne(new EventVariables(),
            new SaveActorView { Host = new object(), Actor = "Walker" });
        Check("an actor on foot saves no vehicle binding",
            plainRecord.Vehicle == "" && !plainRecord.Driver);
        var riderData = new SaveData();
        riderData.Actors.Add(riderRecord);
        riderData.EnsureSections();
        string riderTemp = Path.Combine(Path.GetTempPath(),
            "rider-save-" + Guid.NewGuid().ToString("N") + ".json");
        SaveFile.WritePath(riderTemp, riderData);
        SaveFileResult riderRead = SaveFile.TryReadPath(riderTemp);
        string riderJson = File.Exists(riderTemp) ? File.ReadAllText(riderTemp) : "";
        try { if (File.Exists(riderTemp)) File.Delete(riderTemp); } catch { }
        Check("a vehicle binding survives the save file round trip",
            riderRead.Loaded && riderRead.Data.Actors.Count == 1 &&
            riderRead.Data.Actors[0].Vehicle == "Car" && riderRead.Data.Actors[0].Driver &&
            riderJson.Contains("\"vehicle\": \"Car\""));
        var walkerData = new SaveData();
        walkerData.Actors.Add(plainRecord);
        walkerData.EnsureSections();
        Check("an actor on foot writes no vehicle fields",
            !SaveFile.Serialize(walkerData).Contains("\"vehicle\""));

        var restoreVars = new EventVariables();
        var actorWorld = new FakeSaveWorld();
        FakeSheet heroSheet = actorWorld.Add("Hero", "Player");
        restoreVars.SetLocal(heroSheet.Host, "Health", ValueBox.OfNumber(100));
        restoreVars.SetLocal(heroSheet.Host, "MaxHealth", ValueBox.OfNumber(50));
        heroSheet.Bag.Add("Rock");
        heroSheet.Bag.Add("Rock");
        heroSheet.Pushes = 2;
        FakeSheet lostSheet = actorWorld.Add("Lost", "Player", false);

        var restoreData = new SaveData();
        restoreData.Actors.Add(actorRecords[1]);
        restoreData.Actors.Add(new SaveActor { Actor = "Lost", Source = "Player", State = "hurt" });
        restoreData.Actors.Add(actorRecords[0]);

        var actorWarnings = new List<string>();
        SaveActors.Result actorResult = SaveActors.Restore(restoreVars, restoreData, actorWorld,
            message => actorWarnings.Add(message));
        Check("a restore puts back the actors it can find and reports a missing one once",
            actorResult.Restored == 2 && actorResult.Missing.Count == 1 && actorResult.Missing[0] == "Ghost" &&
            actorWarnings.Count == 1);
        Check("a saved variable wins and an authored-only default stays",
            restoreVars.GetLocal(heroSheet.Host, "Health").AsNumber() == 7 &&
            restoreVars.GetLocal(heroSheet.Host, "MaxHealth").AsNumber() == 50 &&
            restoreVars.GetLocal(heroSheet.Host, "Score").AsNumber() == 3);
        Check("a bag is replaced, not merged, and the grid view is rebuilt",
            heroSheet.Bag.CountOf("Rock") == 0 && heroSheet.Bag.CountOf("Potion") == 2 &&
            heroSheet.Bag.SlotText(1) == "Potion x2");
        Check("a restore writes the state to current and previous, drops the pushes and places the actor",
            heroSheet.State == "idle" && heroSheet.LastState == "idle" && heroSheet.Pushes == 0 &&
            heroSheet.Active && heroSheet.Transform.Position.X == 1 && heroSheet.SpawnedFrom == "HeroTemplate");
        Check("a sheet this scene cannot build is rebuilt from its saved source",
            actorResult.Rebuilt == 1 && lostSheet.HasSheet && lostSheet.State == "hurt");

        var spawnLog = new List<string>();
        var spawnData = new SaveData();
        spawnData.Spawned.Add(new SaveSpawned { Kind = SaveSpawned.KindClone, Source = "Arrow", Name = "Arrow2", Parent = "Hero" });
        spawnData.Spawned.Add(new SaveSpawned { Kind = SaveSpawned.KindPrefab, Source = "Barracks", Name = "Barracks2" });
        spawnData.Spawned.Add(new SaveSpawned { Kind = SaveSpawned.KindScene, Source = "Hud", Name = "Hud" });
        SaveSpawns.Result spawnResult = SaveSpawns.Restore(spawnData,
            record => { spawnLog.Add("create " + record.Kind + " " + record.Name); return new object(); },
            (actor, record) => spawnLog.Add("finish " + record.Name),
            (actor, parent) => spawnLog.Add("parent"),
            (actor, transform) => spawnLog.Add("transform"),
            (actor, active) => spawnLog.Add("active"),
            name => name == "Hero" ? new object() : null,
            (actor, record) => spawnLog.Add("mark " + record.Name));
        Check("a load recreates prefabs first, then clones, then parents, then transforms",
            spawnResult.Recreated == 2 && spawnResult.Skipped.Count == 1 && spawnResult.Skipped[0] == "Hud" &&
            string.Join(",", spawnLog) ==
            "create prefab Barracks2,mark Barracks2,finish Barracks2,create clone Arrow2,mark Arrow2,finish Arrow2,parent,transform,active,transform,active");
        var spawnRoundTrip = SaveSpawns.Capture(new[]
        {
            new SaveSpawnedView { Kind = SaveSpawned.KindClone, Source = "Arrow", Name = "Arrow2", Parent = "Hero" },
        });
        Check("a spawned root is captured with its kind, source and parent",
            spawnRoundTrip.Count == 1 && spawnRoundTrip[0].Kind == SaveSpawned.KindClone &&
            spawnRoundTrip[0].Source == "Arrow" && spawnRoundTrip[0].Parent == "Hero");

        var itemAffixes = new ItemAffixes();
        object sword = new object();
        object wearer = new object();
        var swordRoll = new ItemRoll { Base = "Sword", DisplayName = "Fiery Sword", Rarity = "Rare", ItemLevel = 4 };
        swordRoll.Stats.Add(new ItemStat("Strength", 2));
        swordRoll.AffixNames.Add("Fiery");
        itemAffixes.Stamp(sword, swordRoll);
        var wearerVars = new EventVariables();
        wearerVars.SetLocal(wearer, "Strength", ValueBox.OfNumber(5));
        itemAffixes.Apply(wearerVars, wearer, "Sword", sword);

        List<SaveItemRoll> itemRecords = SaveItems.Capture(itemAffixes,
            item => ReferenceEquals(item, sword) ? "Sword1" : ReferenceEquals(item, wearer) ? "Hero" : "");
        Check("an item record keeps the roll and its wearer",
            itemRecords.Count == 1 && itemRecords[0].Actor == "Sword1" && itemRecords[0].WornBy == "Hero" &&
            itemRecords[0].WornName == "Sword" && itemRecords[0].Stats[0].Value == 2 &&
            itemRecords[0].Affixes[0] == "Fiery" && itemRecords[0].Rarity == "Rare");

        var loadedAffixes = new ItemAffixes();
        object loadedSword = new object();
        object loadedWearer = new object();
        var loadedVars = new EventVariables();
        loadedVars.SetLocal(loadedWearer, "Strength", ValueBox.OfNumber(5));
        var itemData = new SaveData();
        itemData.Items.AddRange(itemRecords);
        SaveItems.Result itemResult = SaveItems.Restore(loadedAffixes, itemData,
            name => name == "Sword1" ? loadedSword : name == "Hero" ? loadedWearer : null);
        Check("a load stamps the roll and records the wearer without adding its stats again",
            itemResult.Restored == 1 && itemResult.Worn == 1 && loadedAffixes.HasRoll(loadedSword) &&
            ReferenceEquals(loadedAffixes.WearerOf(loadedSword), loadedWearer) &&
            loadedAffixes.WornNameOf(loadedSword) == "Sword" &&
            loadedVars.GetLocal(loadedWearer, "Strength").AsNumber() == 5 &&
            loadedAffixes.RollFor(loadedSword).Stats[0].Value == 2);

        var itemWarnings = new List<string>();
        SaveItems.Result itemMissing = SaveItems.Restore(new ItemAffixes(), itemData, name => null,
            message => itemWarnings.Add(message));
        Check("a rolled item this scene lacks is reported once",
            itemMissing.Restored == 0 && itemMissing.Missing.Count == 1 &&
            itemMissing.Missing[0] == "Sword1" && itemWarnings.Count == 1);

        // ---- 40d: a destroyed root leaves the spawn table ----
        var rootTable = new SpawnedRoots();
        object liveArrow = new object();
        object deadBullet = new object();
        rootTable.Mark(liveArrow, "Arrow", SaveSpawned.KindClone);
        rootTable.Mark(deadBullet, "Bullet", SaveSpawned.KindClone);
        rootTable.Forget(deadBullet);
        Check("a forgotten root leaves the spawn table",
            rootTable.Has(liveArrow) && !rootTable.Has(deadBullet) && rootTable.Roots().Count == 1);

        var capturedViews = new List<SaveSpawnedView>();
        foreach (object root in rootTable.Roots())
        {
            capturedViews.Add(new SaveSpawnedView
            {
                Kind = rootTable.KindOf(root),
                Source = rootTable.SourceOf(root),
                Name = ReferenceEquals(root, liveArrow) ? "Arrow2" : "Bullet1",
            });
        }
        List<SaveSpawned> capturedSpawns = SaveSpawns.Capture(capturedViews);
        Check("a dead root is not captured",
            capturedSpawns.Count == 1 && capturedSpawns[0].Name == "Arrow2");

        object staleRoot = new object();
        rootTable.Mark(staleRoot, "Barrel", SaveSpawned.KindPrefab);
        Check("a prune drops the roots the game says are gone",
            rootTable.Prune(root => !ReferenceEquals(root, staleRoot)) == 1 &&
            !rootTable.Has(staleRoot) && rootTable.Roots().Count == 1 &&
            !rootTable.Has(staleRoot));

        var shareSource = new EventVariables();
        shareSource.SetGlobal("Gold", ValueBox.OfNumber(12));
        shareSource.SetGlobal("Hero", ValueBox.OfText("Bo"));
        var shareA = new EventVariables();
        shareA.SetGlobal("Gold", ValueBox.OfNumber(1));
        shareA.SetGlobal("Stale", ValueBox.OfNumber(7));
        var shareB = new EventVariables();
        shareB.SetGlobal("Stale", ValueBox.OfNumber(9));
        SaveSnapshot.ShareGlobals(shareSource, new[] { shareA, shareB, shareSource });
        Check("a load replaces every sheet's globals, not only the store it read through",
            shareA.GetGlobal("Gold").AsNumber() == 12 && shareA.GetGlobal("Hero").AsText() == "Bo" &&
            !shareA.HasGlobal("Stale") && shareB.GetGlobal("Gold").AsNumber() == 12 &&
            !shareB.HasGlobal("Stale") && shareSource.GetGlobal("Gold").AsNumber() == 12);

        // ---- 41: mission objectives (the engine-free Quests rules and the three triggers) ----
        Check("an objective id ignores case, spaces and punctuation",
            Quests.Canonical("Reach Lab!") == "reachlab" && Quests.SameId("reach_lab", "ReachLab") &&
            Quests.SameId("reach lab", "reach-lab") && Quests.Canonical("  -") == "");

        var quests = new EventVariables();
        Check("an objective nobody staged does not exist",
            !Quests.Exists(quests, "reach_lab") && !Quests.Complete(quests, "reach_lab") &&
            !Quests.Fail(quests, "reach_lab") && Quests.Ids(quests).Count == 0);

        Quests.Set(quests, "reach lab", "Reach the lab");
        Check("set objective stages its text and a pending state",
            Quests.Exists(quests, "reachlab") && Quests.TextOf(quests, "reach_lab") == "Reach the lab" &&
            Quests.StateOf(quests, "reach_laB") == Quests.StatePending &&
            quests.GetGlobal("Objective_reachlab_Text").AsText() == "Reach the lab" &&
            quests.GetGlobal("Objective_reachlab_State").AsNumber() == 0);

        Quests.Set(quests, "find_key", "Find the key");
        Check("the tracker lists the pending objectives' text in id order",
            string.Join("|", Quests.PendingTexts(quests)) == "Find the key|Reach the lab" &&
            !Quests.AllCompleted(quests));

        Check("completing an objective transitions once",
            Quests.Complete(quests, "reach-lab") && !Quests.Complete(quests, "ReachLab") &&
            Quests.StateOf(quests, "reach_lab") == Quests.StateComplete &&
            string.Join("|", Quests.PendingTexts(quests)) == "Find the key");

        Quests.Set(quests, "reach_lab", "Reach the lab again");
        Check("re-staging an objective keeps the state a load would keep",
            Quests.StateOf(quests, "reach_lab") == Quests.StateComplete &&
            Quests.TextOf(quests, "reach_lab") == "Reach the lab again" &&
            !Quests.Fail(quests, "reach_lab") &&
            Quests.StateOf(quests, "reach_lab") == Quests.StateComplete);

        var blocked = new EventVariables();
        Quests.Set(blocked, "a", "A");
        Quests.Set(blocked, "b", "B");
        bool failedFirst = Quests.Fail(blocked, "b");
        Quests.Complete(blocked, "a");
        Check("a failure blocks all-completed",
            failedFirst && Quests.StateOf(blocked, "b") == Quests.StateFailed &&
            !Quests.Complete(blocked, "b") && !Quests.AllCompleted(blocked));

        var done = new EventVariables();
        Quests.Set(done, "a", "A");
        Quests.Set(done, "b", "B");
        bool notYet = !Quests.AllCompleted(done);
        Quests.Complete(done, "a");
        bool stillNotYet = !Quests.AllCompleted(done);
        Quests.Complete(done, "b");
        Check("all objectives are completed only when the last pending one completes",
            notYet && stillNotYet && Quests.AllCompleted(done) &&
            Quests.PendingTexts(done).Count == 0);

        TriggerDescriptor objDone = TriggerClassifier.Classify(Triggers("objective \"reach_lab\" is completed"));
        TriggerDescriptor objFail = TriggerClassifier.Classify(Triggers("my objective \"find_key\" is failed"));
        TriggerDescriptor objAll = TriggerClassifier.Classify(Triggers("all objectives are completed"));
        Check("the three objective triggers parse",
            objDone.Kind == TriggerKind.ObjectiveCompleted && objDone.RequireName == "reach_lab" &&
            objFail.Kind == TriggerKind.ObjectiveFailed && objFail.RequireName == "find_key" &&
            objAll.Kind == TriggerKind.AllObjectivesCompleted);

        // ---- objective conditions and `is staged` edge (GTA2 gameplay trigger upgrade, objective sugar) ----
        TriggerDescriptor objStaged = TriggerClassifier.Classify(Triggers("objective \"reach_lab\" is staged"));
        TriggerDescriptor objMyStaged = TriggerClassifier.Classify(Triggers("my objective \"find key\" is staged"));
        Check("when objective ... is staged parses both spellings",
            objStaged.Kind == TriggerKind.ObjectiveStaged && objStaged.RequireName == "reach_lab" &&
            objMyStaged.Kind == TriggerKind.ObjectiveStaged && objMyStaged.RequireName == "find key");
        Check("the staged edge fires once when an objective becomes staged",
            !EventRuntime.ObjectiveStagedEdgeFires(false, false, true) &&
            EventRuntime.ObjectiveStagedEdgeFires(true, false, true) &&
            !EventRuntime.ObjectiveStagedEdgeFires(true, true, true) &&
            !EventRuntime.ObjectiveStagedEdgeFires(true, true, false) &&
            EventRuntime.ObjectiveStagedEdgeFires(true, false, true));
        ConditionNode objPending = Conditions.Parse(Cond("objective \"reach_lab\" is pending"));
        ConditionNode objCompleted = Conditions.Parse(Cond("my objective \"reach-lab\" is completed"));
        ConditionNode objFailed = Conditions.Parse(Cond("objective \"find_key\" is failed"));
        ConditionNode objNotFailed = Conditions.Parse(Cond("objective \"find_key\" is not failed"));
        Check("objective state conditions parse all three states",
            objPending.Kind == ConditionKind.ObjectiveState && objPending.Thing == "reach_lab" &&
            objPending.Key == "pending" && !objPending.Negated &&
            objCompleted.Kind == ConditionKind.ObjectiveState && objCompleted.Thing == "reach-lab" &&
            objCompleted.Key == "completed" &&
            objFailed.Kind == ConditionKind.ObjectiveState && objFailed.Key == "failed" && !objFailed.Negated &&
            objNotFailed.Kind == ConditionKind.ObjectiveState && objNotFailed.Key == "failed" &&
            objNotFailed.Negated);
        var objectiveVars = new EventVariables();
        Quests.Set(objectiveVars, "reach_lab", "Reach the lab");
        var objectiveContext = new EventContext
        {
            Sheet = new SheetInstance { Variables = objectiveVars },
        };
        Check("a staged pending objective reads pending only",
            Conditions.Evaluate(objPending, objectiveContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"reach_lab\" is completed")), objectiveContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"reach_lab\" is failed")), objectiveContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("objective \"reach lab\" is pending")), objectiveContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("objective \"reach_lab\" is not completed")), objectiveContext));
        Quests.Complete(objectiveVars, "reach_lab");
        Check("a completed objective reads completed only",
            !Conditions.Evaluate(objPending, objectiveContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("objective \"reach_lab\" is completed")), objectiveContext) &&
            Conditions.Evaluate(objCompleted, objectiveContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"reach_lab\" is failed")), objectiveContext));
        var objectiveFailedVars = new EventVariables();
        Quests.Set(objectiveFailedVars, "find_key", "Find the key");
        Quests.Fail(objectiveFailedVars, "find_key");
        var objectiveFailedContext = new EventContext
        {
            Sheet = new SheetInstance { Variables = objectiveFailedVars },
        };
        Check("a failed objective reads failed only",
            Conditions.Evaluate(objFailed, objectiveFailedContext) &&
            !Conditions.Evaluate(objNotFailed, objectiveFailedContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"find_key\" is pending")), objectiveFailedContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"find_key\" is completed")), objectiveFailedContext));
        Check("an unstaged objective reads false for every state, its negation true",
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"nobody\" is pending")), objectiveContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"nobody\" is completed")), objectiveContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("objective \"nobody\" is failed")), objectiveContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("objective \"nobody\" is not pending")), objectiveContext));

        // ---- team / faction relations (GTA2 gameplay trigger upgrade) ----
        TriggerDescriptor teamScore = TriggerClassifier.Classify(Triggers("team \"Red Team\" scores"));
        Check("when team ... scores parses the team name",
            teamScore.Kind == TriggerKind.TeamScores && teamScore.RequireName == "Red Team");
        Check("the team score edge fires on a rise and skips the baseline",
            !EventRuntime.TeamScoreEdgeFires(false, 0, 3) &&
            EventRuntime.TeamScoreEdgeFires(true, 0, 3) &&
            !EventRuntime.TeamScoreEdgeFires(true, 3, 3) &&
            !EventRuntime.TeamScoreEdgeFires(true, 3, 2) &&
            EventRuntime.TeamScoreEdgeFires(true, 2, 3));
        Check("the team score global is named by its canonical id",
            Teams.ScoreVariable("Red Team") == "Team_redteam_Score" &&
            Teams.ScoreVariable("red") == "Team_red_Score" &&
            Teams.ScoreVariable("!!!") == "");
        var teamWorld = new FacingWorld();
        object redOne = teamWorld.Add("RedOne", 0, 0, 0);
        object redTwo = teamWorld.Add("RedTwo", 1, 0, 0);
        object blueOne = teamWorld.Add("BlueOne", 2, 0, 0);
        object teamLoner = teamWorld.Add("Loner", 3, 0, 0);
        var teamVars = new EventVariables();
        teamVars.SetLocal(redOne, "Team", ValueBox.OfText("Red Team"));
        teamVars.SetLocal(redTwo, "Team", ValueBox.OfText("red-team"));
        teamVars.SetLocal(blueOne, "Team", ValueBox.OfText("Blue"));
        teamVars.SetGlobal("Team_red_Score", ValueBox.OfNumber(2));
        var teamContext = new EventContext
        {
            Runtime = new EventRuntime(teamWorld),
            Sheet = new SheetInstance { Variables = teamVars },
        };
        ConditionNode alliedParse = Conditions.Parse(Cond("me is allied with RedOne"));
        ConditionNode hostileParse = Conditions.Parse(Cond("other is hostile to BlueOne"));
        ConditionNode notHostileParse = Conditions.Parse(Cond("me is not hostile to nearest Enemy"));
        Check("allied and hostile conditions parse subject, target and negation",
            alliedParse.Kind == ConditionKind.Allied && alliedParse.Subject == "me" &&
            alliedParse.Thing == "RedOne" && !alliedParse.Negated &&
            hostileParse.Kind == ConditionKind.Hostile && hostileParse.Subject == "other" &&
            hostileParse.Thing == "BlueOne" && !hostileParse.Negated &&
            notHostileParse.Kind == ConditionKind.Hostile && notHostileParse.Negated &&
            notHostileParse.Thing == "nearest Enemy");
        Check("same teams are allied and different teams are hostile",
            Conditions.Evaluate(Conditions.Parse(Cond("RedOne is allied with RedTwo")), teamContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("RedOne is hostile to RedTwo")), teamContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("RedOne is hostile to BlueOne")), teamContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("RedOne is allied with BlueOne")), teamContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("RedOne is not allied with BlueOne")), teamContext));
        Check("an actor with no team is neither allied nor hostile, its negation true",
            !Conditions.Evaluate(Conditions.Parse(Cond("RedOne is allied with Loner")), teamContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("RedOne is hostile to Loner")), teamContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("Loner is hostile to RedOne")), teamContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("RedOne is not allied with Loner")), teamContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("RedOne is not hostile to Loner")), teamContext) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("RedOne is allied with Missing")), teamContext) &&
            Conditions.Evaluate(Conditions.Parse(Cond("RedOne is not hostile to Missing")), teamContext));
        ConditionNode playerTeam = Conditions.Parse(Cond("player 2 is on team \"Red\""));
        ConditionNode playerNotTeam = Conditions.Parse(Cond("player 1 is not on team \"Blue\""));
        Check("player <n> is on team parses the slot, name and negation",
            playerTeam.Kind == ConditionKind.PlayerOnTeam && playerTeam.PlayerId == 2 &&
            playerTeam.Tag == "Red" && !playerTeam.Negated &&
            playerNotTeam.Kind == ConditionKind.PlayerOnTeam && playerNotTeam.PlayerId == 1 &&
            playerNotTeam.Tag == "Blue" && playerNotTeam.Negated);
        Check("player <n> is on team reads false with no player body, its negation true",
            EventRuntime.PlayerActor(2) == null && !Conditions.Evaluate(playerTeam, teamContext) &&
            Conditions.Evaluate(playerNotTeam, teamContext));
        Check("a team name matches ignoring case, spaces and punctuation",
            Teams.SameTeam("Red Team", "red-team") &&
            Teams.IsOnTeam(teamVars, redOne, "red-team") &&
            Teams.IsOnTeam(teamVars, redTwo, "RED TEAM") &&
            !Teams.IsOnTeam(teamVars, redOne, "Blue") &&
            !Teams.IsOnTeam(teamVars, teamLoner, "Red") &&
            Teams.ScoreOf(teamVars, "RED") == 2 && Teams.ScoreOf(teamVars, "Blue") == 0);

        // The shipped LabMission sheet prints the tracker by gating on each objective's own
        // state global, so that gate has to read the variable Quests writes and not a literal.
        ConditionNode trackerGate = Conditions.Parse(Body(@"when Z is pressed
  Objective_reachlab_State is 0")[0].Words);
        Check("the tracker print reads the objective state global",
            trackerGate.Kind == ConditionKind.Equal &&
            trackerGate.Target.Name == "Objective_reachlab_State");

        // ---- 40e: the save/load words, the condition, the triggers and the coordinator ----
        ActionSpec saveGame = Actions.Parse(Raw("save game"));
        ActionSpec saveGameSlot = Actions.Parse(Raw("save game to \"slot1\""));
        ActionSpec saveGameBad = Actions.Parse(Raw("save game slot1"));
        ActionSpec autosaveSpec = Actions.Parse(Raw("autosave"));
        ActionSpec autosaveBad = Actions.Parse(Raw("autosave now"));
        ActionSpec loadGame = Actions.Parse(Raw("load game"));
        ActionSpec loadGameSlot = Actions.Parse(Raw("load game from \"slot1\""));
        ActionSpec deleteSave = Actions.Parse(Raw("delete save \"slot1\""));
        ActionSpec deleteSaveBad = Actions.Parse(Raw("delete save"));
        Check("the save and load words parse with and without a slot",
            saveGame.Verb == ActionVerb.SaveGame && saveGame.Thing == "" &&
            saveGameSlot.Verb == ActionVerb.SaveGame && saveGameSlot.Thing == "slot1" &&
            loadGame.Verb == ActionVerb.LoadGame && loadGame.Thing == "" &&
            loadGameSlot.Verb == ActionVerb.LoadGame && loadGameSlot.Thing == "slot1" &&
            deleteSave.Verb == ActionVerb.DeleteSave && deleteSave.Thing == "slot1");
        Check("autosave is its own word with the fixed slot",
            autosaveSpec.Verb == ActionVerb.Autosave && autosaveSpec.Thing == SaveFile.AutosaveSlot);
        Check("a save word with the wrong shape is unknown",
            saveGameBad.Verb == ActionVerb.Unknown && autosaveBad.Verb == ActionVerb.Unknown &&
            deleteSaveBad.Verb == ActionVerb.Unknown);
        Check("save checkpoint and load bindings keep their own verbs",
            Actions.Parse(Raw("save checkpoint")).Verb == ActionVerb.SaveCheckpoint &&
            Actions.Parse(Raw("load bindings")).Verb == ActionVerb.LoadBindings);

        ConditionNode slotNode = Conditions.Parse(Cond("save slot exists \"slot1\""));
        Check("the save slot condition names its slot",
            slotNode.Kind == ConditionKind.SaveSlotExists && slotNode.Thing == "slot1");

        TriggerDescriptor savesTrigger = TriggerClassifier.Classify(Triggers("game saves"));
        TriggerDescriptor loadsTrigger = TriggerClassifier.Classify(Triggers("game loads"));
        Check("the two save triggers are their own edges",
            savesTrigger.Kind == TriggerKind.GameSaves && loadsTrigger.Kind == TriggerKind.GameLoads);

        string gameRoot = Path.Combine(Path.GetTempPath(), "eventharness-games-" + Guid.NewGuid().ToString("N"));
        string previousSaveFolder = SaveGames.ProjectFolder;
        try
        {
            Directory.CreateDirectory(gameRoot);
            SaveGames.ProjectFolder = gameRoot;
            SaveScene gameScene = new SaveScene { Name = "Level1" };
            var gameVars = new EventVariables();
            gameVars.SetGlobal("Gold", ValueBox.OfNumber(12));

            SaveGames.Result saved = SaveGames.Save("Slot 1", gameVars, gameScene, new SaveSnapshotHooks
            {
                CaptureActors = () => new List<SaveActor> { new SaveActor { Actor = "Hero", Source = "Player" } },
            });
            Check("save game writes the slot under its normalized name",
                saved.Outcome == SaveGames.Outcome.Saved && saved.Slot == "slot-1" && saved.Ok);
            Check("the save slot condition sees the file and not a missing one",
                SaveGames.SlotExists("Slot 1") && !SaveGames.SlotExists("nope"));

            var loadVars = new EventVariables();
            var loadBridge = new StubSaveBridge();
            var loadedActors = new List<SaveActor>();
            SaveGames.Result loaded = SaveGames.Load("slot-1", loadVars, new ItemAffixes(), loadBridge,
                new SaveSnapshotHooks { RestoreActors = records => loadedActors.AddRange(records) });
            Check("load game puts the globals and the actors back",
                loaded.Outcome == SaveGames.Outcome.Loaded && loaded.Ok &&
                loadVars.GetGlobal("Gold").AsNumber() == 12 && loadedActors.Count == 1);

            Check("a slot with no file is Missing, not an error",
                SaveGames.Load("nope", new EventVariables(), new ItemAffixes(), loadBridge).Outcome == SaveGames.Outcome.Missing);

            File.WriteAllText(SaveFile.PathFor(gameRoot, "broken"), "{nope");
            Check("a damaged slot is Damaged",
                SaveGames.Load("broken", new EventVariables(), new ItemAffixes(), loadBridge).Outcome == SaveGames.Outcome.Damaged);

            SaveGames.Result deletedOnce = SaveGames.Delete("slot-1");
            Check("delete save removes the slot and says so",
                deletedOnce.Outcome == SaveGames.Outcome.Deleted && deletedOnce.Ok && !SaveGames.SlotExists("slot-1"));
            Check("deleting a gone slot is Missing",
                SaveGames.Delete("slot-1").Outcome == SaveGames.Outcome.Missing);

            SaveGames.Save("again", gameVars, gameScene);
            SaveGames.Result refused = SaveGames.Load("again", new EventVariables(), new ItemAffixes(),
                new StubSaveBridge { CanLoad = false });
            Check("a save whose scene is gone is refused, not half-loaded",
                refused.Outcome == SaveGames.Outcome.Refused && !refused.Ok);

            SaveGames.ProjectFolder = "";
            Check("with no project folder every word fails with a sentence",
                SaveGames.Save("x", gameVars, gameScene).Outcome == SaveGames.Outcome.Failed &&
                SaveGames.Delete("x").Outcome == SaveGames.Outcome.Failed &&
                SaveGames.Load("x", new EventVariables(), new ItemAffixes(), null).Outcome == SaveGames.Outcome.Failed);
        }
        finally
        {
            SaveGames.ProjectFolder = previousSaveFolder;
            if (Directory.Exists(gameRoot))
            {
                try { Directory.Delete(gameRoot, true); } catch (IOException) { }
            }
        }

        // ---- 38a: typed damage, crit/pierce/leech, aim and the health-low trigger ----
        {
            var dmgVars = new EventVariables();
            var dmgAttacker = new object();
            var dmgVictim = new object();
            dmgVars.SetLocal(dmgVictim, "MaxHealth", ValueBox.OfNumber(100));
            dmgVars.SetLocal(dmgVictim, "Health", ValueBox.OfNumber(100));
            Check("untyped damage meets no resistance", DamageTypes.ResistOf(dmgVars, dmgVictim, "") == 0);
            Check("untyped damage is not reduced", DamageTypes.Mitigate(dmgVars, dmgVictim, 30, "") == 30);

            dmgVars.SetLocal(dmgVictim, "FireResist", ValueBox.OfNumber(50));
            Check("fire resist halves the hit", DamageTypes.Mitigate(dmgVars, dmgVictim, 30, "fire") == 15);
            dmgVars.SetLocal(dmgVictim, "AllResist", ValueBox.OfNumber(25));
            Check("AllResist adds to the type's own", DamageTypes.ResistOf(dmgVars, dmgVictim, "fire") == 75);
            dmgVars.SetLocal(dmgVictim, "FireResist", ValueBox.OfNumber(999));
            Check("a resistance clamps at 100", DamageTypes.ResistOf(dmgVars, dmgVictim, "fire") == 100);
            Check("a full resistance deals nothing", DamageTypes.Mitigate(dmgVars, dmgVictim, 30, "fire", 0) == 0);
            dmgVars.SetLocal(dmgVictim, "FireResist", ValueBox.OfNumber(50));
            Check("pierce shaves the type's own resist",
                DamageTypes.ResistOf(dmgVars, dmgVictim, "fire", 20) == 55);

            DamageResult typed = DamageTypes.Apply(dmgVars, dmgVictim, 20, "fire");
            Check("a typed hit spends shield and health", typed.HealthLost == 5 && typed.Died == false);

            var critVars = new EventVariables();
            var critAttacker = new object();
            var critVictim = new object();
            critVars.SetLocal(critVictim, "Health", ValueBox.OfNumber(100));
            critVars.SetLocal(critAttacker, "CritChance", ValueBox.OfNumber(50));
            CombatHit crit = Combat.Apply(critVars, critAttacker, critVictim, 10, "", 0.25);
            Check("a crit multiplies the hit", crit.Critical && crit.Amount == 20);
            CombatHit plainHit = Combat.Apply(critVars, critAttacker, critVictim, 10, "", 0.75);
            Check("a roll over the chance does not crit", !plainHit.Critical && plainHit.Amount == 10);
            critVars.SetLocal(critAttacker, "CritMultiplier", ValueBox.OfNumber(3));
            Check("the attacker's own multiplier wins",
                Combat.Apply(critVars, critAttacker, critVictim, 10, "", 0.1).Amount == 30);

            var leechVars = new EventVariables();
            var leechAttacker = new object();
            var leechVictim = new object();
            leechVars.SetLocal(leechAttacker, "Health", ValueBox.OfNumber(10));
            leechVars.SetLocal(leechAttacker, "MaxHealth", ValueBox.OfNumber(100));
            leechVars.SetLocal(leechAttacker, "LifeLeech", ValueBox.OfNumber(50));
            leechVars.SetLocal(leechVictim, "Health", ValueBox.OfNumber(100));
            CombatHit leeched = Combat.Apply(leechVars, leechAttacker, leechVictim, 10, "", 1);
            Check("life leech heals half of the health taken", leeched.Result.HealthLost == 10 && leeched.Leached == 5);
            Check("leech health is on the attacker", HealthManager.Read(leechVars, leechAttacker, "Health") == 15);

            var selfVars = new EventVariables();
            var selfActor = new object();
            selfVars.SetLocal(selfActor, "Health", ValueBox.OfNumber(100));
            selfVars.SetLocal(selfActor, "CritChance", ValueBox.OfNumber(100));
            selfVars.SetLocal(selfActor, "LifeLeech", ValueBox.OfNumber(100));
            CombatHit selfHit = Combat.Apply(selfVars, selfActor, selfActor, 10, "", 0);
            Check("a hit on itself never crits or leeches",
                !selfHit.Critical && selfHit.Leached == 0 && selfHit.Result.HealthLost == 10);

            var aimMgr = new TargetingManager();
            var aimCaster = new object();
            var aimUnit = new object();
            TargetingSession aimSession = aimMgr.Begin(aimCaster, "psi storm",
                TargetAccepts.Point | TargetAccepts.Unit, 0, 0, 0, 0);
            Check("a new aim takes a point and a unit", aimSession.AcceptsPoint && aimSession.AcceptsUnits);
            Check("a ground pick records the point",
                aimMgr.TryPick(aimCaster, 3, 4) != null && aimSession.HasPick &&
                !aimSession.PickIsUnit && aimSession.PickX == 3 && aimSession.PickZ == 4);
            Check("a landed pick stops aiming but keeps its result",
                !aimMgr.IsAiming && !aimMgr.IsAimingFor(aimCaster) && aimSession.HasPick);

            aimMgr.Begin(aimCaster, "attack", TargetAccepts.Unit, 2, 0, 0, 0);
            Check("a pick out of reach is refused", aimMgr.TryPick(aimCaster, aimUnit, 3, 4) == null);
            Check("a pick in reach lands", aimMgr.TryPick(aimCaster, aimUnit, 1, 1) != null &&
                aimMgr.SessionOf(aimCaster).PickIsUnit);

            aimMgr.Begin(aimCaster, "heal", TargetAccepts.Me, 0, 0, 0, 0);
            Check("an aim at me refuses another unit", aimMgr.TryPick(aimCaster, aimUnit, 0, 0) == null);
            Check("an aim at me takes the caster", aimMgr.TryPick(aimCaster, aimCaster, 0, 0) != null);

            aimMgr.Begin(aimCaster, "storm", TargetAccepts.Point, 0, 0, 0, 0,
                delegate(object candidate) { return false; });
            Check("the runtime's unit rule can refuse a pick",
                aimMgr.TryPick(aimCaster, aimUnit, 0, 0) == null);
            Check("cancel aim drops the session", aimMgr.Cancel(aimCaster) && aimMgr.Current == null);

            aimMgr.Begin(aimCaster, "storm", TargetAccepts.Any, 0, 2, 0, 0);
            Check("a tick keeps a fresh aim armed", aimMgr.Tick(1).Count == 0 && aimMgr.IsAiming);
            Check("the timeout drops the aim", aimMgr.Tick(1.5).Count == 1 && aimMgr.Current == null);

            ActionSpec damageSpec = Actions.Parse(Raw("damage other by 20 fire"));
            Check("damage parses one typed hit",
                damageSpec.Verb == ActionVerb.Damage && damageSpec.Thing == "other" &&
                damageSpec.Number == 20 && damageSpec.HasType && damageSpec.Type == "fire");
            ActionSpec damageVar = Actions.Parse(Raw("damage Enemy by my DamageTaken"));
            Check("damage reads a variable amount",
                damageVar.Verb == ActionVerb.Damage && damageVar.AmountNode != null && !damageVar.HasNumber);
            ActionSpec areaSpec = Actions.Parse(Raw("damage area around my aim target by 30 fire for radius 2"));
            Check("damage area parses its type and radius",
                areaSpec.Verb == ActionVerb.DamageArea && areaSpec.Thing == "my aim target" &&
                areaSpec.Number == 30 && areaSpec.Type == "fire" && areaSpec.HasRadius && areaSpec.Radius == 2);
            ActionSpec areaDefault = Actions.Parse(Raw("damage area around Mouse by 5"));
            Check("damage area without a radius keeps the default",
                areaDefault.Verb == ActionVerb.DamageArea && !areaDefault.HasRadius &&
                EventRuntime.DefaultDamageAreaRadius == 1.5);
            Check("cancel aim parses", Actions.Parse(Raw("cancel aim")).Verb == ActionVerb.CancelAim);
            ActionSpec aimSpec = Actions.Parse(Raw("aim \"psi storm\""));
            Check("aim parses the ability",
                aimSpec.Verb == ActionVerb.Aim && aimSpec.Ability == "psi storm");
            ActionSpec aimedMe = Actions.Parse(Raw("aim \"heal\" at me for 6 seconds"));
            Check("aim at me and its timeout",
                aimedMe.Verb == ActionVerb.Aim && aimedMe.Accepts == TargetAccepts.Me && aimedMe.Duration == 6);
            Check("aim without a name is unknown", Actions.Parse(Raw("aim me")).Verb == ActionVerb.Unknown);

            Check("when my aim picks a target classifies",
                TriggerClassifier.Classify(Triggers("my aim picks a target")).Kind == TriggerKind.AimPicked);
            Check("when aim picks a target classifies",
                TriggerClassifier.Classify(Triggers("aim picks a target")).Kind == TriggerKind.AimPicked);
            TriggerDescriptor lowTrigger = TriggerClassifier.Classify(Triggers("my Health is lower than 30"));
            Check("when my Health is lower than 30 is a health edge",
                lowTrigger.Kind == TriggerKind.HealthLow && lowTrigger.WatchName == "Health" &&
                lowTrigger.Threshold == 30);
            Check("the health edge reads any health stat",
                TriggerClassifier.Classify(Triggers("my Shield is lower than 5")).WatchName == "Shield");
            Check("a watched variable is still a variable",
                TriggerClassifier.Classify(Triggers("my Gold is lower than 5")).Kind != TriggerKind.HealthLow);

            Check("my aim is a unit parses",
                Conditions.Parse(Cond("my aim is a unit")).Kind == ConditionKind.AimIsUnit);
            Check("my aim is not a unit negates",
                Conditions.Parse(Cond("my aim is not a unit")).Negated);
            Check("my aim is 3 is not the unit test",
                Conditions.Parse(Cond("my aim is 3")).Kind != ConditionKind.AimIsUnit);

            var aimRuntime = new EventRuntime(new NullEventWorld());
            Check("a runtime with no pick has no aim session",
                aimRuntime.AimSessionOf(new object()) == null && !aimRuntime.AimAtePointer);

            // ---- 66a: `… is in range of my aim target` uses the subject's own attack range ----
            ConditionNode aimedRange = Conditions.Parse(Cond("Player is in range of my aim target"));
            Check("Player is in range of my aim target parses the subject and the aim target",
                aimedRange.Kind == ConditionKind.InRange && aimedRange.Subject == "Player" &&
                aimedRange.Thing == "my aim target" && !aimedRange.Negated);
            ConditionNode meRange = Conditions.Parse(Cond("me is in range of Enemy"));
            Check("me is in range of Enemy keeps its subject and actor target",
                meRange.Kind == ConditionKind.InRange && meRange.Subject == "me" && meRange.Thing == "Enemy");
            Check("is not in range of negates",
                Conditions.Parse(Cond("Player is not in range of my aim target")).Negated);

            var rangeWorld = new RangeWorld();
            object rangePlayer = rangeWorld.Add("Player", 0, 0);
            object rangeEnemy = rangeWorld.Add("Enemy", 3, 0);
            object rangeFar = rangeWorld.Add("FarEnemy", 8, 0);
            var rangeRuntime = new EventRuntime(rangeWorld);
            var crosshairContext = new EventContext
            {
                Runtime = rangeRuntime,
                Sheet = new SheetInstance { Variables = new EventVariables() },
                Me = null,
            };

            // A crosshair sheet asks about the Player: the Player's own `my AttackRange` (5 m) decides,
            // not the crosshair sheet's default 0.5 m.
            rangeRuntime.Variables.SetLocal(rangePlayer, "AttackRange", ValueBox.OfNumber(5));
            rangeRuntime.Targeting.Begin(rangePlayer, "attack", TargetAccepts.Unit, 0, 0, 0, 0);
            rangeRuntime.Targeting.TryPick(rangePlayer, rangeEnemy, 3, 0);
            Check("Player is in range of my aim target reads the Player's AttackRange",
                Conditions.Evaluate(aimedRange, crosshairContext));
            rangeRuntime.Variables.SetLocal(rangePlayer, "AttackRange", ValueBox.OfNumber(2));
            Check("a shorter Player AttackRange puts the aimed enemy out of range",
                !Conditions.Evaluate(aimedRange, crosshairContext));
            rangeRuntime.Variables.SetLocal(rangePlayer, "AttackRange", ValueBox.OfNumber(5));

            rangeRuntime.Targeting.Begin(rangePlayer, "attack", TargetAccepts.Unit, 0, 0, 0, 0);
            rangeRuntime.Targeting.TryPick(rangePlayer, rangeFar, 8, 0);
            Check("the last aim pick is the one the range reads",
                !Conditions.Evaluate(aimedRange, crosshairContext));

            rangeRuntime.Targeting.Cancel(rangePlayer);
            Check("with no aim pick the range condition is false",
                !Conditions.Evaluate(aimedRange, crosshairContext));

            // `me is in range of Enemy` still reads the asking sheet's own attack range.
            Misty.GameObject meBody = (Misty.GameObject)Activator.CreateInstance(typeof(Misty.GameObject),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { 0UL }, null);
            rangeWorld.Place(meBody, 0, 0);
            var meSheetVars = new EventVariables();
            meSheetVars.SetLocal(meBody, "AttackRange", ValueBox.OfNumber(5));
            var meContext = new EventContext
            {
                Runtime = rangeRuntime,
                Me = meBody,
                Sheet = new SheetInstance { Variables = meSheetVars },
            };
            Check("me is in range of Enemy reads the asking sheet's AttackRange",
                Conditions.Evaluate(meRange, meContext));
            var bareMeContext = new EventContext
            {
                Runtime = rangeRuntime,
                Me = meBody,
                Sheet = new SheetInstance { Variables = new EventVariables() },
            };
            Check("me is in range of Enemy without a declared range keeps the 0.5 m melee default",
                !Conditions.Evaluate(meRange, bareMeContext));
            Check("me is not in range of Enemy negates that",
                Conditions.Evaluate(Conditions.Parse(Cond("me is not in range of Enemy")), bareMeContext));

            // ---- 66c: combo range with `by <n>` and a `nearest <thing>` target ----
            ConditionNode comboRange = Conditions.Parse(Cond("me is in range of nearest Enemy by my AttackRange"));
            Check("me is in range of nearest Enemy by my AttackRange parses target and reach",
                comboRange.Kind == ConditionKind.InRange && comboRange.Subject == "me" &&
                comboRange.Thing == "nearest Enemy" && comboRange.HasDistance && comboRange.Right != null);
            // `by <n>` overrides the sheet's own AttackRange (5 m here). The target is the plain
            // `Enemy` here: resolving `nearest Enemy` by name needs the engine's GameObject.name.
            Check("in range of Enemy by my AttackRange evaluates the declared reach",
                Conditions.Evaluate(Conditions.Parse(Cond("me is in range of Enemy by my AttackRange")), meContext));
            Check("in range of Enemy by 2 refuses a target 3 m away",
                !Conditions.Evaluate(Conditions.Parse(Cond("me is in range of Enemy by 2")), meContext));
            Check("in range of Enemy by 3 reaches a target 3 m away",
                Conditions.Evaluate(Conditions.Parse(Cond("me is in range of Enemy by 3")), meContext));
            ActionSpec nearestDamage = Actions.Parse(Raw("damage nearest Enemy by my AttackDamage"));
            Check("damage nearest Enemy by my AttackDamage parses the nearest target and amount",
                nearestDamage.Verb == ActionVerb.Damage && nearestDamage.Thing == "nearest Enemy" &&
                nearestDamage.AmountNode != null && nearestDamage.Leftover == "");
            // The combo sheet is pulled into the player's one sheet by `include "PlayerCombat"`:
            // the splice replaces the include line with the combo blocks.
            string tpsText, combatText, grabText, blockText;
            GameFilesEmbedded.TryGetEvent("TPSPlayer", out tpsText);
            GameFilesEmbedded.TryGetEvent("PlayerCombat", out combatText);
            GameFilesEmbedded.TryGetEvent("PlayerGrab", out grabText);
            GameFilesEmbedded.TryGetEvent("PlayerBlock", out blockText);
            ProgramFile tpsProgram = tpsText != null ? new EventParser().Parse(tpsText) : null;
            ProgramFile combatProgram = combatText != null ? new EventParser().Parse(combatText) : null;
            ProgramFile grabProgram = grabText != null ? new EventParser().Parse(grabText) : null;
            ProgramFile blockProgram = blockText != null ? new EventParser().Parse(blockText) : null;
            string includeError = "";
            bool spliced = tpsProgram != null && combatProgram != null && grabProgram != null &&
                blockProgram != null &&
                ProgramIncludes.Expand(tpsProgram,
                    name => string.Equals(name, "PlayerCombat", StringComparison.OrdinalIgnoreCase) ? combatProgram :
                        string.Equals(name, "PlayerGrab", StringComparison.OrdinalIgnoreCase) ? grabProgram :
                        string.Equals(name, "PlayerBlock", StringComparison.OrdinalIgnoreCase) ? blockProgram : null,
                    out includeError);
            bool includeLeft = false;
            if (tpsProgram != null)
                foreach (EventNode ev in tpsProgram.Events)
                    if (!string.IsNullOrEmpty(ev.IncludeName))
                        includeLeft = true;
            Check("TPSPlayer includes the PlayerCombat combo sheet",
                spliced && includeError == "" && !includeLeft && tpsProgram.Events.Count >= 22);

            // ---- 66d: parent/unparent multiword parse, throw verb, grab and reaction sheets ----
            ActionSpec parentNearest = Actions.Parse(Raw("parent nearest Enemy to me"));
            Check("parent nearest Enemy to me keeps the multiword thing and parent",
                parentNearest.Verb == ActionVerb.Parent && parentNearest.Thing == "nearest Enemy" &&
                parentNearest.To == "me");
            ActionSpec unparentNearest = Actions.Parse(Raw("unparent nearest Enemy"));
            Check("unparent nearest Enemy keeps the multiword thing",
                unparentNearest.Verb == ActionVerb.Unparent && unparentNearest.Thing == "nearest Enemy");
            ActionSpec parentItself = Actions.Parse(Raw("parent Box to itself"));
            Check("parent Box to itself stays the unparent spelling",
                parentItself.Verb == ActionVerb.Unparent && parentItself.Thing == "Box");
            ActionSpec throwLine = Actions.Parse(Raw("throw forward 18 on nearest Enemy"));
            Check("throw forward 18 on nearest Enemy parses direction, force and target",
                throwLine.Verb == ActionVerb.Throw && throwLine.Dir == "forward" &&
                throwLine.HasNumber && throwLine.Number == 18 &&
                throwLine.Thing == "nearest Enemy" && throwLine.Leftover == "");
            ActionSpec throwVariable = Actions.Parse(Raw("throw up my ThrowForce on Enemy"));
            Check("throw up my ThrowForce on Enemy reads a variable force",
                throwVariable.Verb == ActionVerb.Throw && throwVariable.Dir == "up" &&
                throwVariable.AmountNode != null && throwVariable.Thing == "Enemy" &&
                throwVariable.Leftover == "");
            ActionSpec throwBad = Actions.Parse(Raw("throw sideways 18 on Enemy"));
            Check("throw with an unknown direction is unknown", throwBad.Verb == ActionVerb.Unknown);
            ConditionNode nearNearest = Conditions.Parse(Cond("me is near nearest Enemy by 1.6"));
            Check("me is near nearest Enemy by 1.6 parses target and reach",
                nearNearest.Kind == ConditionKind.Near && nearNearest.Thing == "nearest Enemy" &&
                nearNearest.HasDistance);
            ActionSpec messageThrown = Actions.Parse(Raw("send message \"thrown\" to nearest Enemy"));
            Check("send message \"thrown\" to nearest Enemy keeps the nearest target",
                messageThrown.Verb == ActionVerb.SendMessage && messageThrown.Thing == "thrown" &&
                messageThrown.To == "nearest Enemy");
            // PlayerGrab is spliced into TPSPlayer by `include "PlayerGrab"` (the same Expand
            // above), and EnemyReaction into Enemy by `include "EnemyReaction"`.
            string reactionText, enemyText;
            GameFilesEmbedded.TryGetEvent("EnemyReaction", out reactionText);
            GameFilesEmbedded.TryGetEvent("Enemy", out enemyText);
            ProgramFile reactionProgram = reactionText != null ? new EventParser().Parse(reactionText) : null;
            ProgramFile enemyProgram = enemyText != null ? new EventParser().Parse(enemyText) : null;
            Check("TPSPlayer includes the PlayerGrab grab and throw sheet",
                spliced && includeError == "" && grabProgram != null && grabProgram.Events.Count == 8 &&
                tpsProgram.Events.Count >= 30);
            string enemyError = "";
            bool enemySpliced = enemyProgram != null && reactionProgram != null &&
                ProgramIncludes.Expand(enemyProgram,
                    name => string.Equals(name, "EnemyReaction", StringComparison.OrdinalIgnoreCase) ? reactionProgram : null,
                    out enemyError);
            Check("Enemy includes the EnemyReaction sheet",
                enemySpliced && enemyError == "" && reactionProgram.Events.Count == 3 &&
                enemyProgram.Events.Count >= 11);

            // ---- 66e: block flag, parry window and blockstun ----
            ConditionNode parryRead = Conditions.Parse(Cond("other's Attacking is true"));
            VariableValue parryTarget = EventContext.Normalize(parryRead.Target);
            Check("other's Attacking is true parses as the other actor's flag compared to true",
                parryRead.Kind == ConditionKind.Equal && parryTarget.Owner == "other" &&
                parryTarget.Name == "Attacking");
            Check("a hit is blocked only while the attacker's attack play runs",
                EventRuntime.BlockStopsHit(true, true) && !EventRuntime.BlockStopsHit(true, false) &&
                !EventRuntime.BlockStopsHit(false, true) && !EventRuntime.BlockStopsHit(false, false));
            Check("TPSPlayer includes the PlayerBlock block sheet",
                spliced && includeError == "" && blockProgram != null && blockProgram.Events.Count == 5);
            // The blocked-hit path itself (EventRuntime.IsBlockingHit) reads sheet variables
            // keyed by a real GameObject, so the headless harness cannot run it: fabricated
            // GameObjects crash in the engine's native Equals. The pure rule above and the
            // sheet parse checks cover the seam; Play mode covers the runtime path.

            // Enemy.events takes damage on the message (`add -other's damage to my hp`), and `hp`
            // is a tracked spelling of Health. The verb's message is stamped as already spent, so
            // that handler runs its effects but cannot take the same hit a second time.
            var spentVars = new EventVariables();
            var spentAttacker = new object();
            spentVars.SetLocal(spentAttacker, "damage", ValueBox.OfNumber(7));
            var spentContext = new EventContext
            {
                Sheet = new SheetInstance { Variables = spentVars },
                Other = spentAttacker,
            };
            var otherDamage = new VariableValue { Owner = "other", Name = "damage" };
            Check("a bullet's damage message still reads the attacker's damage",
                spentContext.Read(otherDamage).AsNumber() == 7);
            spentContext.DamageApplied = true;
            Check("an already-spent hit reads no number, so the victim does not take it twice",
                spentContext.Read(otherDamage).AsNumber() == 0);

            var spentRuntime = new CaptureRuntime();
            spentRuntime.ApplyTypedDamage(new EventContext { Runtime = spentRuntime }, new object(), 5, "fire");
            Check("the damage verb stamps its message as already spent",
                spentRuntime.Pushes.Count == 1 &&
                spentRuntime.Pushes[0].Kind == TriggerKind.MessageArrives &&
                spentRuntime.Pushes[0].Name == "damage" &&
                spentRuntime.Pushes[0].DamageApplied);

            // A victim with `hp` (a Health spelling) takes the verb's hit itself. The message
            // then carries 0, so its own `add -other's damage to my hp` changes nothing.
            var trackedRuntime = new CaptureRuntime();
            var trackedVictim = new object();
            trackedRuntime.Variables.SetLocal(trackedVictim, "hp", ValueBox.OfNumber(100));
            trackedRuntime.ApplyTypedDamage(new EventContext { Runtime = trackedRuntime }, trackedVictim, 20, "fire");
            Check("a victim with health takes the hit once and the message carries 0",
                trackedRuntime.Pushes.Count == 1 && trackedRuntime.Pushes[0].CarriedDamage == 0 &&
                HealthManager.Read(trackedRuntime.Variables, trackedVictim, "Health") == 80);

            // A victim with no health stat cannot take the hit itself, so the message carries the
            // remainder (20 after 5 armour) for its own handler to subtract.
            var fallbackRuntime = new CaptureRuntime();
            var fallbackVictim = new object();
            fallbackRuntime.Variables.SetLocal(fallbackVictim, "Armor", ValueBox.OfNumber(5));
            fallbackRuntime.ApplyTypedDamage(new EventContext { Runtime = fallbackRuntime }, fallbackVictim, 20, "fire");
            Check("a victim with no health gets the hit on the message",
                fallbackRuntime.Pushes.Count == 1 && fallbackRuntime.Pushes[0].CarriedDamage == 15);
            var fallbackContext = new EventContext
            {
                Sheet = new SheetInstance { Variables = fallbackRuntime.Variables },
                Other = new object(),
                DamageApplied = true,
                CarriedDamage = 15,
            };
            Check("other's damage reads the carried hit for a victim with no health",
                fallbackContext.Read(otherDamage).AsNumber() == 15);

            // ---- 66f: Oni AI2 enemy state machine, range table and data rows ----
            string oniText;
            GameFilesEmbedded.TryGetEvent("OniEnemy", out oniText);
            ProgramFile oniProgram = oniText != null ? new EventParser().Parse(oniText) : null;
            string oniError = "";
            bool oniSpliced = oniProgram != null && reactionProgram != null &&
                ProgramIncludes.Expand(oniProgram,
                    name => string.Equals(name, "EnemyReaction", StringComparison.OrdinalIgnoreCase) ? reactionProgram : null,
                    out oniError);
            Check("OniEnemy includes EnemyReaction and carries the full AI state machine",
                oniSpliced && oniError == "" && oniProgram.Events.Count >= 30);
            ConditionNode oniMeleeRange = Conditions.Parse(Cond("me is in range of Player by my MeleeRange"));
            Check("OniEnemy hit-frame range reads the enemy's MeleeRange",
                oniMeleeRange.Kind == ConditionKind.InRange && oniMeleeRange.Subject == "me" &&
                oniMeleeRange.Thing == "Player" && oniMeleeRange.HasDistance && oniMeleeRange.Right != null);
            ConditionNode oniNear = Conditions.Parse(Cond("me is near Player by my GunRange"));
            Check("OniEnemy range table reads GunRange with near",
                oniNear.Kind == ConditionKind.Near && oniNear.Thing == "Player" && oniNear.HasDistance);
            Check("OniEnemy hearing trigger classifies",
                TriggerClassifier.Classify(Triggers("me hears \"gunshot\" by 12")).Kind == TriggerKind.MeHears);
            Check("OniEnemy lost-contact trigger classifies",
                TriggerClassifier.Classify(Triggers("me stops seeing Player by my SightDistance")).Kind == TriggerKind.StopsSeeing);
            Check("OniEnemy waypoint arrival trigger classifies",
                TriggerClassifier.Classify(Triggers("me arrives at Waypoint")).Kind == TriggerKind.ArrivesAt);
            ActionSpec oniPatrol = Actions.Parse(Raw("goto random Waypoint speed my Speed facing forward"));
            Check("OniEnemy patrol walks to a random Waypoint",
                oniPatrol.Verb == ActionVerb.Goto && oniPatrol.Thing == "random Waypoint" && oniPatrol.Facing);
            ActionSpec oniHitDamage = Actions.Parse(Raw("damage Player by my MeleeDamage"));
            Check("OniEnemy hit frame damages Player by MeleeDamage",
                oniHitDamage.Verb == ActionVerb.Damage && oniHitDamage.Thing == "Player" &&
                oniHitDamage.AmountNode != null);
            string typesText;
            GameFilesEmbedded.TryGetEvent("EnemyTypes", out typesText);
            Check("EnemyTypes defines the Oni rows Enforcer, Bruiser and Flamer",
                typesText != null && typesText.Contains("set Enforcer Health to") &&
                typesText.Contains("set Bruiser Health to") && typesText.Contains("set Flamer ExplosionDeath to"));

            // ---- 66g: fight spacing and the contact strength table ----
            FightSpacing.SlotOffset(0, FightSpacing.Slots, 2, out double s0x, out double s0z);
            FightSpacing.SlotOffset(1, FightSpacing.Slots, 2, out double s1x, out double s1z);
            FightSpacing.SlotOffset(2, FightSpacing.Slots, 2, out double s2x, out double s2z);
            Check("fight slot 0 walks straight at the target", s0x == 0 && s0z == 0);
            Check("fight slots 1 and 2 stand on the ring at my Spacing",
                Math.Abs(Math.Sqrt(s1x * s1x + s1z * s1z) - 2) < 1e-9 &&
                Math.Abs(Math.Sqrt(s2x * s2x + s2z * s2z) - 2) < 1e-9);
            Check("two attackers get different points", FightSpacing.Distinct(1, 2, 2));
            FightSpacing.SlotOffset(1, FightSpacing.Slots, 0, out double slx, out double slz);
            FightSpacing.SlotOffset(1, 1, 2, out double tx, out double tz);
            Check("no spacing radius or a single slot gives no offset",
                slx == 0 && slz == 0 && tx == 0 && tz == 0);
            string oniSpacing;
            GameFilesEmbedded.TryGetEvent("OniEnemy", out oniSpacing);
            Check("OniEnemy opts in to fight spacing", oniSpacing != null && oniSpacing.Contains("set my Spacing to 1.5"));

            var contact = new ContactTable();
            Check("no contact reads zero and no target",
                contact.StrengthOf("guard", "Player") == 0 && contact.Strongest("guard") == null);
            contact.Report("guard", "Player", ContactTable.SightStrength);
            Check("a seen target reports full contact",
                contact.StrengthOf("guard", "Player") == 1 && ReferenceEquals(contact.Strongest("guard"), "Player"));
            contact.Report("guard", "Ally", ContactTable.HearStrength);
            Check("a weak contact does not switch the current target",
                ReferenceEquals(contact.Strongest("guard"), "Player"));
            contact.Tick(3);
            Check("contact strength decays over the decay window",
                Math.Abs(contact.StrengthOf("guard", "Player") - 0.5) < 1e-9);
            contact.Report("guard", "Ally", ContactTable.SightStrength);
            Check("a stronger contact by more than the margin switches target",
                ReferenceEquals(contact.Strongest("guard"), "Ally"));
            contact.Tick(12);
            Check("a contact that decayed to zero is forgotten",
                contact.StrengthOf("guard", "Player") == 0 && contact.StrengthOf("guard", "Ally") == 0 &&
                contact.Strongest("guard") == null);
            contact.Report("guard", "Player", 1);
            contact.Report("other", "Ally", 1);
            contact.Forget("guard");
            Check("Forget drops only that observer's contacts",
                contact.StrengthOf("guard", "Player") == 0 && contact.StrengthOf("other", "Ally") == 1);

            // ---- 38a remainder: death credit and floating damage numbers ----
            var creditRuntime = new CaptureRuntime();
            var creditVictim = new object();
            var creditSender = new object();
            creditRuntime.NoteDamage(creditVictim, creditSender);
            Check("a damage message notes who hit the victim",
                ReferenceEquals(creditRuntime.AttackerOf(creditVictim), creditSender));
            Check("a sender without a shooter is its own attacker",
                ReferenceEquals(creditRuntime.ResolveAttacker(creditSender), creditSender));
            Check("a credited kill raises the killer's counters",
                creditRuntime.CreditKill(1) == 1 &&
                Players.Read(creditRuntime.Variables, 1, "Score") == 1 &&
                Players.Read(creditRuntime.Variables, 1, "Kills") == 1 &&
                creditRuntime.PlayerKillVersion(1) == 1);

            var numberVars = new EventVariables();
            var numbers = new DamageNumbers();
            numbers.Add(numberVars, 12.6, 1, 2, 3);
            Check("damage numbers stay off until a sheet asks", numbers.Live.Count == 0);
            numberVars.SetGlobal("DamageNumbers", ValueBox.OfNumber(1));
            numbers.Add(numberVars, 12.6, 1, 2, 3, false);
            Check("an enabled hit pops the rounded number",
                numbers.Live.Count == 1 && numbers.Live[0].Text == "13");
            numbers.Step(0.45);
            DamageNumber popped = numbers.Live[0];
            Check("a number fades and rises over its life",
                popped.Alpha > 0.4 && popped.Alpha < 0.6 && Math.Abs(popped.RiseOffset - 0.2) < 1e-9);
            numbers.Step(1);
            Check("an expired number is dropped", numbers.Live.Count == 0);
            Check("no label pool means no names", DamageNumbers.Labels(numberVars).Length == 0);
            numberVars.SetGlobal("DamageNumberLabels", ValueBox.OfText(" Damage1 , Damage2 "));
            Check("the label pool is split and trimmed",
                DamageNumbers.Labels(numberVars).Length == 2 &&
                DamageNumbers.Labels(numberVars)[1] == "Damage2");
            numbers.Add(numberVars, 0, 0, 0, 0);
            Check("an absorbed hit pops nothing", numbers.Live.Count == 0);
            numbers.Step(0.1);
            Check("a step with no live numbers is quiet", numbers.Live.Count == 0);

            // ---- 62a round 2: loot, message patterns, runewords, step sound, tween, self-test ----
            Loot.Clear();
            Loot.LoadData(Parse("when game starts\n  set TrinketTable to \"Loot\"\n  set TrinketBase to \"Ring\"\n" +
                "  set TrinketWeight to 70\n  set CharmTable to \"Loot\"\n  set CharmBase to \"Amulet\"\n" +
                "  set CharmWeight to 30\n  set BossRingTable to \"BossLoot\"\n  set BossRingBase to \"Ring\"\n" +
                "  set BossRingWeight to 1\n  set BossRingRarity to \"Rare\"\n"));
            Check("Loot.events tables load", Loot.TableNames().Contains("Loot") && Loot.TableNames().Contains("BossLoot"));
            List<LootEntry> lootRows = Loot.Entries(new EventVariables(), "Loot");
            Check("a table keeps only its own rows", lootRows.Count == 2 && lootRows[0].Base == "Ring");
            Check("a roll at 0 lands on the first weighted row", ReferenceEquals(Loot.Pick(lootRows, 0), lootRows[0]));
            Check("a roll past the first weight lands on the second", ReferenceEquals(Loot.Pick(lootRows, 0.75), lootRows[1]));
            Check("an unknown table says so",
                Loot.TryRoll(new EventVariables(), "Nope", "", 1, out _, out _) == LootOutcome.UnknownTable);
            var lootActor = new object();
            var lootVars = new EventVariables();
            lootVars.SetLocal(lootActor, "Level", ValueBox.OfNumber(7));
            Check("the dropper's own Level is the item level", Loot.LevelFor(lootVars, lootActor) == 7);
            Check("spawn item from parses",
                Actions.Parse(Raw("spawn item from \"Loot\" at me")).Verb == ActionVerb.SpawnLoot &&
                Actions.Parse(Raw("spawn item from \"Loot\" at me")).Thing == "Loot" &&
                Actions.Parse(Raw("spawn item from \"Loot\" at me")).To == "me");
            ActionSpec rollSpec = Actions.Parse(Raw("roll \"Rare\" from \"Loot\""));
            Check("roll parses its rarity and table",
                rollSpec.Verb == ActionVerb.RollLoot && rollSpec.Rarity == "Rare" && rollSpec.Thing == "Loot");

            // ---- GTA2 language upgrade 6: random helpers ----
            SetNode randomFromSet = FirstSet("when scene starts\n  set GangPick to random from \"Zaibatsu, Loonies , Rednecks\"");
            RandomFromValue fromPick = randomFromSet != null ? randomFromSet.Value as RandomFromValue : null;
            Check("random from parses a trimmed comma list",
                fromPick != null && fromPick.Choices.Count == 3 && fromPick.Choices[0] == "Zaibatsu" &&
                fromPick.Choices[1] == "Loonies" && fromPick.Choices[2] == "Rednecks");
            SetNode randomRowSet = FirstSet("when scene starts\n  set EnemyPick to random row in \"EnemyTypes\"");
            RandomRowValue rowPick = randomRowSet != null ? randomRowSet.Value as RandomRowValue : null;
            Check("random row parses a table with no weight field",
                rowPick != null && rowPick.Table == "EnemyTypes" && rowPick.WeightField == "");
            SetNode randomWeightedSet = FirstSet("when scene starts\n  set EnemyPick to random row in \"EnemyTypes\" weighted by \"Weight\"");
            RandomRowValue weightedPick = randomWeightedSet != null ? randomWeightedSet.Value as RandomRowValue : null;
            Check("random row parses a weight field",
                weightedPick != null && weightedPick.Table == "EnemyTypes" && weightedPick.WeightField == "Weight");
            ConditionNode randomCondition = Conditions.Parse(Cond("my Gang is random from \"A, B\""));
            RandomFromValue conditionPick = randomCondition.Right as RandomFromValue;
            Check("random from works as a condition value",
                randomCondition.Kind == ConditionKind.Equal && randomCondition.Target.Name == "Gang" &&
                conditionPick != null && conditionPick.Choices.Count == 2 && conditionPick.Choices[1] == "B");
            SetNode randomRangeSet = FirstSet("when scene starts\n  set SpeedPick to random 1 to 4");
            Check("the random number range still parses as before",
                randomRangeSet != null && randomRangeSet.Value is RandomRangeValue);
            var rangeNode = new RandomRangeValue
            {
                Min = new NumberValue { Value = 1 },
                Max = new NumberValue { Value = 3 },
            };
            bool rangeInBounds = true;
            bool rangeSawOne = false;
            bool rangeSawThree = false;
            int[] rangeCounts = new int[4];
            for (int i = 0; i < 600; i++)
            {
                double roll = ValueEvaluator.Evaluate(rangeNode, null).AsNumber();
                if (roll != Math.Floor(roll) || roll < 1 || roll > 3)
                    rangeInBounds = false;
                else
                    rangeCounts[(int)roll]++;
                if (roll == 1) rangeSawOne = true;
                if (roll == 3) rangeSawThree = true;
            }
            Check("random 1 to 3 stays in bounds with both ends included",
                rangeInBounds && rangeSawOne && rangeSawThree);
            Check("random 1 to 3 is spread across the range",
                rangeCounts[1] > 100 && rangeCounts[2] > 100 && rangeCounts[3] > 100);
            Check("a one-number range rolls that number",
                ValueEvaluator.Evaluate(new RandomRangeValue
                {
                    Min = new NumberValue { Value = 5 },
                    Max = new NumberValue { Value = 5 },
                }, null).AsNumber() == 5);
            bool swappedOk = true;
            for (int i = 0; i < 60; i++)
            {
                double roll = ValueEvaluator.Evaluate(new RandomRangeValue
                {
                    Min = new NumberValue { Value = 4 },
                    Max = new NumberValue { Value = 1 },
                }, null).AsNumber();
                if (roll != Math.Floor(roll) || roll < 1 || roll > 4)
                    swappedOk = false;
            }
            Check("reversed random bounds are swapped", swappedOk);
            bool fractionalOk = true;
            for (int i = 0; i < 60; i++)
            {
                double roll = ValueEvaluator.Evaluate(new RandomRangeValue
                {
                    Min = new NumberValue { Value = 0.5 },
                    Max = new NumberValue { Value = 1.5 },
                }, null).AsNumber();
                if (roll < 0.5 || roll > 1.5)
                    fractionalOk = false;
            }
            Check("a fractional random range stays inside its bounds", fractionalOk);
            bool randomMissingTo = false;
            try { Parse("when scene starts\n  set X to random 3\n"); }
            catch (ParseException) { randomMissingTo = true; }
            Check("random needs a `to` range", randomMissingTo);
            bool randomFromNoChoices = false;
            try { Parse("when scene starts\n  set X to random from 1\n"); }
            catch (ParseException) { randomFromNoChoices = true; }
            Check("random from needs quoted choices", randomFromNoChoices);
            bool randomFromTrailing = false;
            try { Parse("when scene starts\n  set X to random from \"a, b\" extra\n"); }
            catch (ParseException) { randomFromTrailing = true; }
            Check("random from takes nothing after the list", randomFromTrailing);
            bool randomRowMissingIn = false;
            try { Parse("when scene starts\n  set X to random row \"EnemyTypes\"\n"); }
            catch (ParseException) { randomRowMissingIn = true; }
            Check("random row needs `in` and a quoted table", randomRowMissingIn);
            bool randomRowEmptyTable = false;
            try { Parse("when scene starts\n  set X to random row in \"\"\n"); }
            catch (ParseException) { randomRowEmptyTable = true; }
            Check("random row refuses an empty table name", randomRowEmptyTable);
            bool randomRowBadWeight = false;
            try { Parse("when scene starts\n  set X to random row in \"EnemyTypes\" weighted \"Weight\"\n"); }
            catch (ParseException) { randomRowBadWeight = true; }
            Check("random row weighted needs `by` and a quoted field", randomRowBadWeight);
            bool randomRowTrailing = false;
            try { Parse("when scene starts\n  set X to random row in \"EnemyTypes\" weighted by \"Weight\" extra\n"); }
            catch (ParseException) { randomRowTrailing = true; }
            Check("random row takes nothing after its shape", randomRowTrailing);
            Check("random pick values describe themselves",
                Values.Describe(fromPick) == "random from \"Zaibatsu, Loonies, Rednecks\"" &&
                Values.Describe(rowPick) == "random row in \"EnemyTypes\"" &&
                Values.Describe(weightedPick) == "random row in \"EnemyTypes\" weighted by \"Weight\"");
            Check("random from with one choice always picks it",
                ValueEvaluator.Evaluate(new RandomFromValue { Choices = AudioMix.SplitChoices("solo") }, null).AsText() == "solo");
            Check("random from with an empty list picks nothing",
                ValueEvaluator.Evaluate(new RandomFromValue(), null).AsText() == "");
            bool randomFromInList = true;
            var choiceValue = new RandomFromValue { Choices = AudioMix.SplitChoices("red, green, blue") };
            for (int i = 0; i < 20; i++)
            {
                string pickedChoice = ValueEvaluator.Evaluate(choiceValue, null).AsText();
                if (pickedChoice != "red" && pickedChoice != "green" && pickedChoice != "blue")
                    randomFromInList = false;
            }
            Check("random from returns one of its choices", randomFromInList);
            DataTable pickTable = new DataTable("PickTest", "Weight", "Label");
            pickTable.LoadData(Parse("when game starts\n  set AlphaWeight to 1\n  set AlphaLabel to \"a\"\n" +
                "  set BetaWeight to 3\n  set BetaLabel to \"b\"\n  set GammaWeight to 0\n  set GammaLabel to \"c\"\n"));
            Check("a built data table registers by its file name",
                RandomTable.TryFind("PickTest", out DataTable registeredPickTable) && ReferenceEquals(registeredPickTable, pickTable) &&
                RandomTable.TryFind("picktest", out _));
            Check("random row lists rows in file order",
                RandomTable.Rows("PickTest").Count == 3 && RandomTable.Rows("PickTest")[0] == "Alpha" &&
                RandomTable.Rows("PickTest")[2] == "Gamma");
            Check("an unweighted random row covers every row evenly",
                RandomTable.Pick("PickTest", "", 0.0, out RandomRowOutcome evenOutcome) == "Alpha" &&
                evenOutcome == RandomRowOutcome.Picked &&
                RandomTable.Pick("PickTest", "", 0.5, out _) == "Beta" &&
                RandomTable.Pick("PickTest", "", 0.99, out _) == "Gamma");
            Check("a weighted random row follows the weights and skips zero weights",
                RandomTable.Pick("PickTest", "Weight", 0.0, out _) == "Alpha" &&
                RandomTable.Pick("PickTest", "Weight", 0.2, out _) == "Alpha" &&
                RandomTable.Pick("PickTest", "Weight", 0.25, out _) == "Beta" &&
                RandomTable.Pick("PickTest", "Weight", 0.999, out _) == "Beta" &&
                RandomTable.Pick("PickTest", "Weight", 1.0, out _) == "Beta");
            Check("a weighted random row with no positive weight returns nothing",
                RandomTable.Pick("PickTest", "Missing", 0.5, out RandomRowOutcome noWeightOutcome) == "" &&
                noWeightOutcome == RandomRowOutcome.NoWeight);
            Check("an unknown random row table returns nothing and says so",
                RandomTable.Pick("PickTestMissing", "", 0.5, out RandomRowOutcome unknownTableOutcome) == "" &&
                unknownTableOutcome == RandomRowOutcome.UnknownTable);
            string pickedRow = ValueEvaluator.Evaluate(new RandomRowValue { Table = "PickTest", WeightField = "Weight" }, null).AsText();
            Check("random row evaluates to a picked row name", pickedRow == "Alpha" || pickedRow == "Beta");

            // ---- Task 29 Part C: `field "..." of "..." in "..."` lookup ----
            SetNode fieldSet = FirstSet("when scene starts\n  set SwordHit to field \"Damage\" of \"Sword\" in \"item\"");
            FieldValue parsedField = fieldSet != null ? fieldSet.Value as FieldValue : null;
            Check("field parses its field, row and table",
                parsedField != null && parsedField.Field == "Damage" && parsedField.Row == "Sword" &&
                parsedField.Table == "item");
            ConditionNode fieldCondition = Conditions.Parse(Cond("my X is field \"Weight\" of \"Alpha\" in \"PickTest\""));
            FieldValue conditionField = fieldCondition.Right as FieldValue;
            Check("field works as a condition value",
                fieldCondition.Kind == ConditionKind.Equal && conditionField != null &&
                conditionField.Field == "Weight" && conditionField.Row == "Alpha" && conditionField.Table == "PickTest");
            bool fieldMissingOf = false;
            try { Parse("when scene starts\n  set X to field \"Damage\" \"Sword\" in \"item\"\n"); }
            catch (ParseException) { fieldMissingOf = true; }
            Check("field needs `of` between field and row", fieldMissingOf);
            bool fieldMissingIn = false;
            try { Parse("when scene starts\n  set X to field \"Damage\" of \"Sword\"\n"); }
            catch (ParseException) { fieldMissingIn = true; }
            Check("field needs `in` and a quoted table", fieldMissingIn);
            bool fieldEmptyName = false;
            try { Parse("when scene starts\n  set X to field \"\" of \"Sword\" in \"item\"\n"); }
            catch (ParseException) { fieldEmptyName = true; }
            Check("field refuses an empty name", fieldEmptyName);
            var fieldVars = new EventVariables();
            fieldVars.SetGlobal("SwordDamage", ValueBox.OfNumber(42));
            Check("field reads the live <Row><Field> global",
                FieldLookup.TryRead(fieldVars, "item", "Sword", "Damage", out ValueBox globalField, out _) &&
                globalField.AsNumber() == 42);
            Check("field ignores case in the row and field",
                FieldLookup.TryRead(fieldVars, "item", "sword", "damage", out ValueBox looseField, out _) &&
                looseField.AsNumber() == 42);
            fieldVars.SetGlobal("FireMasteryCost", ValueBox.OfNumber(3));
            Check("field ignores spaces in the row name",
                FieldLookup.TryRead(fieldVars, "SkillTree", "Fire Mastery", "Cost", out ValueBox spacedRowField, out _) &&
                spacedRowField.AsNumber() == 3);
            Check("field reads a loaded data table when no global exists",
                FieldLookup.TryRead(new EventVariables(), "PickTest", "Alpha", "Weight", out ValueBox tableField, out _) &&
                tableField.AsNumber() == 1 &&
                FieldLookup.TryRead(new EventVariables(), "PickTest", "Beta", "Label", out ValueBox tableTextField, out _) &&
                tableTextField.AsText() == "b");
            Check("field finds a loaded table when the quoted table is only a label",
                FieldLookup.TryRead(new EventVariables(), "whatever", "Alpha", "Weight", out ValueBox labelField, out _) &&
                labelField.AsNumber() == 1);
            bool missingFieldFound = FieldLookup.TryRead(new EventVariables(), "PickTest", "Alpha", "Nope",
                out ValueBox missingField, out string missingFieldWarning);
            Check("a missing field reads 0 and warns with the table's rows",
                !missingFieldFound && missingField.AsNumber() == 0 &&
                missingFieldWarning != null && missingFieldWarning.Contains("Alpha") &&
                missingFieldWarning.Contains("Beta"));
            bool unknownFieldFound = FieldLookup.TryRead(new EventVariables(), "NoTable", "Nope", "Field",
                out ValueBox unknownField, out string unknownFieldWarning);
            Check("an unknown row and table reads 0 and warns",
                !unknownFieldFound && unknownField.AsNumber() == 0 &&
                unknownFieldWarning != null && unknownFieldWarning.Contains("Nope Field"));
            var fieldRuntime = new EventRuntime(new NullEventWorld());
            var fieldSheetVars = new EventVariables();
            var fieldSheet = new SheetInstance { Variables = fieldSheetVars };
            var fieldContext = new EventContext { Runtime = fieldRuntime, Sheet = fieldSheet };
            // A missing field warns through EventRuntime.WarnOnce, which calls the engine log
            // (native, so not runnable headlessly); the pure lookup's warning text is checked above.
            var fieldSilentContext = new EventContext { Sheet = fieldSheet };
            Check("EventContext field lookup reads 0 for a missing field",
                fieldSilentContext.ResolveField(new FieldValue { Table = "PickTest", Row = "Alpha", Field = "Nope" }).AsNumber() == 0);
            Check("EventContext Evaluate resolves a field from a loaded table",
                fieldContext.Evaluate(new FieldValue { Table = "PickTest", Row = "Alpha", Field = "Weight" }).AsNumber() == 1);
            fieldSheetVars.SetGlobal("X", ValueBox.OfNumber(1));
            ConditionNode fieldEq = Conditions.Parse(Cond("X is field \"Weight\" of \"Alpha\" in \"PickTest\""));
            Check("a condition compares against a field value", Conditions.Evaluate(fieldEq, fieldContext));
            ProgramFile fieldProgram = Parse("when scene starts\n  set FieldOut to field \"Damage\" of \"Sword\" in \"item\"");
            branchSheetVars.SetGlobal("SwordDamage", ValueBox.OfNumber(42));
            branchSheetVars.SetGlobal("FieldOut", ValueBox.OfNumber(-1));
            runBranch(fieldProgram);
            Check("set to a field runs through RunBody with a live global",
                branchSheetVars.GetGlobal("FieldOut").AsNumber() == 42);
            ProgramFile fieldTableProgram = Parse("when scene starts\n  set FieldOut to field \"Weight\" of \"Alpha\" in \"PickTest\"");
            branchSheetVars.SetGlobal("FieldOut", ValueBox.OfNumber(-1));
            runBranch(fieldTableProgram);
            Check("set to a field runs through RunBody with a loaded data table",
                branchSheetVars.GetGlobal("FieldOut").AsNumber() == 1);
            ProgramFile fieldMissingProgram = Parse("when scene starts\n  set FieldOut to field \"Nope\" of \"Alpha\" in \"PickTest\"");
            Check("a missing field parses the same way as a found one",
                fieldMissingProgram.Events[0].Body[0].Statement is SetNode fieldMissingSet &&
                fieldMissingSet.Value is FieldValue missingSetField && missingSetField.Field == "Nope");

            Check("a message template is recognised", MessagePattern.IsPattern("damage <amount>"));
            Check("a bare message name is not a template", !MessagePattern.IsPattern("damage"));
            Check("a plain slot captures the number",
                MessagePattern.TryMatch("damage <amount>", "damage 12", out List<KeyValuePair<string, ValueBox>> messageCaptures) &&
                messageCaptures.Count == 1 && messageCaptures[0].Key == "amount" &&
                messageCaptures[0].Value.Kind == ValueKind.Number && messageCaptures[0].Value.Number == 12);
            Check("a typed number slot captures the number",
                MessagePattern.TryMatch("damage <amount:number>", "damage 7", out List<KeyValuePair<string, ValueBox>> typedNumberCaptures) &&
                typedNumberCaptures.Count == 1 && typedNumberCaptures[0].Key == "amount" &&
                typedNumberCaptures[0].Value.Kind == ValueKind.Number && typedNumberCaptures[0].Value.Number == 7);
            Check("a mismatched literal does not match",
                !MessagePattern.TryMatch("damage <amount>", "hit 12", out _));
            Check("a plain slot stays a strict number slot",
                !MessagePattern.TryMatch("damage <amount>", "damage hard", out _) &&
                !MessagePattern.TryMatch("damage <amount:number>", "damage hard", out _));
            Check("a text slot captures one word as text next to a number slot",
                MessagePattern.TryMatch("killed <gang:text> <amount:number>", "killed Loonies 5",
                    out List<KeyValuePair<string, ValueBox>> mixedCaptures) &&
                mixedCaptures.Count == 2 &&
                mixedCaptures[0].Key == "gang" && mixedCaptures[0].Value.Kind == ValueKind.Text &&
                mixedCaptures[0].Value.Text == "Loonies" &&
                mixedCaptures[1].Key == "amount" && mixedCaptures[1].Value.Kind == ValueKind.Number &&
                mixedCaptures[1].Value.Number == 5);
            Check("a text slot takes a number-looking word as text",
                MessagePattern.TryMatch("killed <gang:text> <amount> <amount>", "killed 42 1 2", out List<KeyValuePair<string, ValueBox>> numberAsTextCaptures) &&
                numberAsTextCaptures[0].Value.Kind == ValueKind.Text && numberAsTextCaptures[0].Value.Text == "42");
            Check("a text slot still needs the literal words",
                !MessagePattern.TryMatch("killed <gang:text> <amount>", "died Loonies 5", out _));
            Check("a text slot takes one word only",
                !MessagePattern.TryMatch("killed <gang:text>", "killed Loonie boys", out _));
            bool messageBadType = false;
            try { Parse("when message \"killed <gang:word> 5\" arrives\n  print \"x\"\n"); }
            catch (ParseException) { messageBadType = true; }
            Check("a message slot with an unknown type fails at load", messageBadType);
            bool messageEmptyName = false;
            try { Parse("when message \"killed <:text> 5\" arrives\n  print \"x\"\n"); }
            catch (ParseException) { messageEmptyName = true; }
            Check("a message slot with no name fails at load", messageEmptyName);
            var messageVars = new EventVariables();
            var messageActor = new object();
            messageVars.SetLocal(messageActor, "DamageTaken", ValueBox.OfNumber(99));
            MessagePattern.TryMatch("killed <gang:text> <amount> <amount>", "killed Loonies 3 5",
                out List<KeyValuePair<string, ValueBox>> boundTextAfterNumber);
            EventRuntime.WriteMessageCaptures(messageVars, messageActor, boundTextAfterNumber);
            Check("a text slot lands as a text local and a number slot as a number local",
                messageVars.GetLocal(messageActor, "gang").Kind == ValueKind.Text &&
                messageVars.GetLocal(messageActor, "gang").AsText() == "Loonies" &&
                messageVars.GetLocal(messageActor, "amount").Kind == ValueKind.Number &&
                messageVars.GetLocal(messageActor, "amount").Number == 5);
            Check("DamageTaken keeps the last number slot, even before a later text slot",
                messageVars.GetLocal(messageActor, "DamageTaken").Kind == ValueKind.Number &&
                messageVars.GetLocal(messageActor, "DamageTaken").Number == 5);
            var textOnlyVars = new EventVariables();
            var textOnlyActor = new object();
            textOnlyVars.SetLocal(textOnlyActor, "DamageTaken", ValueBox.OfNumber(99));
            MessagePattern.TryMatch("killed <gang:text>", "killed Loonies",
                out List<KeyValuePair<string, ValueBox>> textOnlyCaptures);
            EventRuntime.WriteMessageCaptures(textOnlyVars, textOnlyActor, textOnlyCaptures);
            Check("a text-only pattern leaves DamageTaken alone",
                textOnlyVars.GetLocal(textOnlyActor, "DamageTaken").Number == 99 &&
                textOnlyVars.GetLocal(textOnlyActor, "gang").AsText() == "Loonies");
            ConditionNode capturedGangCondition = Conditions.Parse(Cond("my gang is \"Loonies\""));
            Check("a captured text local compares with a quoted word",
                capturedGangCondition.Kind == ConditionKind.Equal &&
                capturedGangCondition.Target.Name == "gang" &&
                capturedGangCondition.Target.Owner == "my" &&
                capturedGangCondition.Right is TextValue capturedGangText && capturedGangText.Text == "Loonies");
            TriggerDescriptor patternTrigger = TriggerClassifier.Classify(Triggers("message \"damage <amount>\" arrives"));
            Check("the message trigger keeps the template flag",
                patternTrigger.Kind == TriggerKind.MessageArrives && patternTrigger.MessagePattern);
            TriggerDescriptor typedPatternTrigger = TriggerClassifier.Classify(Triggers("message \"killed <gang:text> <amount:number>\" arrives"));
            Check("a typed-slot message keeps the template flag",
                typedPatternTrigger.Kind == TriggerKind.MessageArrives && typedPatternTrigger.MessagePattern);

            // ---- GTA2 language upgrade 4: typed `send event` / `when event … arrives` ----
            ActionSpec eventSend = Actions.Parse(Raw("send event \"respect\" to player 1 with gang \"Loonies\" and amount 5"));
            Check("send event parses the name, target and typed fields",
                eventSend.Verb == ActionVerb.SendEvent && eventSend.Thing == "respect" && eventSend.To == "player 1" &&
                eventSend.EventFields != null && eventSend.EventFields.Count == 2 &&
                eventSend.EventFields[0].Key == "gang" &&
                eventSend.EventFields[0].Value is TextValue gangField && gangField.Text == "Loonies" &&
                eventSend.EventFields[1].Key == "amount" &&
                eventSend.EventFields[1].Value is NumberValue amountField && amountField.Value == 5);
            ActionSpec eventPing = Actions.Parse(Raw("send event \"ping\""));
            Check("send event needs no target or fields",
                eventPing.Verb == ActionVerb.SendEvent && eventPing.Thing == "ping" && eventPing.To == "" &&
                (eventPing.EventFields == null || eventPing.EventFields.Count == 0));
            ActionSpec eventVars = Actions.Parse(Raw("send event \"hit\" to other with target my Target and who other's Gang and flag true"));
            Check("send event field values keep variables and booleans",
                eventVars.Verb == ActionVerb.SendEvent && eventVars.To == "other" &&
                eventVars.EventFields != null && eventVars.EventFields.Count == 3 &&
                eventVars.EventFields[0].Value is VariableValue targetVar && targetVar.Owner == "my" && targetVar.Name == "Target" &&
                eventVars.EventFields[1].Value is VariableValue whoVar && whoVar.Owner == "other" && whoVar.Name == "Gang" &&
                eventVars.EventFields[2].Value is BooleanValue flagVar && flagVar.Value);
            ActionSpec eventAll = Actions.Parse(Raw("send event \"boom\" to all players with amount 3"));
            Check("send event takes the player targets like send message",
                eventAll.Verb == ActionVerb.SendEvent && eventAll.To == "all" &&
                eventAll.EventFields != null && eventAll.EventFields.Count == 1);
            Check("send event with a field but no value is not an event send",
                Actions.Parse(Raw("send event \"hit\" with gang")).Verb != ActionVerb.SendEvent);
            Check("send event with a trailing and is not an event send",
                Actions.Parse(Raw("send event \"hit\" with gang 1 and")).Verb != ActionVerb.SendEvent);
            Check("send event with a target and no with is not an event send",
                Actions.Parse(Raw("send event \"hit\" to player 1 junk")).Verb != ActionVerb.SendEvent);
            Check("send event needs a quoted name",
                Actions.Parse(Raw("send event hit to player 1")).Verb != ActionVerb.SendEvent);
            TriggerDescriptor eventTrigger = TriggerClassifier.Classify(Triggers("event \"respect\" arrives"));
            Check("the event trigger classifies by name",
                eventTrigger.Kind == TriggerKind.EventArrives && eventTrigger.RequireName == "respect");
            ProgramFile eventTrigProgram = Parse("when event \"respect\" arrives\n  set Got to 1");
            Check("when event arrives parses",
                eventTrigProgram.Events[0].Trigger.Count == 3 &&
                eventTrigProgram.Events[0].Trigger[0].Text == "event" &&
                eventTrigProgram.Events[0].Trigger[1].Text == "respect");
            TriggerDescriptor eventExtraTrigger = TriggerClassifier.Classify(Triggers("event \"respect\" arrives and my Gang is \"Loonies\""));
            Check("an event trigger takes an extra condition",
                eventExtraTrigger.Kind == TriggerKind.EventArrives &&
                eventExtraTrigger.RequireName == "respect" &&
                eventExtraTrigger.ExtraConditions.Count == 1);
            var eventMatchRuntime = new EventRuntime(new NullEventWorld());
            var eventMatches = typeof(EventRuntime).GetMethod("Matches",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var eventMatchSheet = new SheetInstance();
            Check("an event trigger matches its name without case and rejects another",
                (bool)eventMatches.Invoke(eventMatchRuntime, new object[] { eventMatchSheet, eventTrigger, new PushSignal { Kind = TriggerKind.EventArrives, Name = "Respect" } }) &&
                !(bool)eventMatches.Invoke(eventMatchRuntime, new object[] { eventMatchSheet, eventTrigger, new PushSignal { Kind = TriggerKind.EventArrives, Name = "other" } }) &&
                !(bool)eventMatches.Invoke(eventMatchRuntime, new object[] { eventMatchSheet, eventTrigger, new PushSignal { Kind = TriggerKind.MessageArrives, Name = "respect" } }));
            var eventVarsStore = new EventVariables();
            var eventActor = new object();
            eventVarsStore.SetLocal(eventActor, "DamageTaken", ValueBox.OfNumber(99));
            EventRuntime.WriteEventFields(eventVarsStore, eventActor, new List<KeyValuePair<string, ValueBox>>
            {
                new KeyValuePair<string, ValueBox>("gang", ValueBox.OfText("Loonies")),
                new KeyValuePair<string, ValueBox>("amount", ValueBox.OfNumber(5)),
                new KeyValuePair<string, ValueBox>("loud", ValueBox.OfBoolean(true)),
            });
            Check("event fields land as typed event_ locals",
                eventVarsStore.GetLocal(eventActor, "event_gang").Kind == ValueKind.Text &&
                eventVarsStore.GetLocal(eventActor, "event_gang").AsText() == "Loonies" &&
                eventVarsStore.GetLocal(eventActor, "event_amount").Kind == ValueKind.Number &&
                eventVarsStore.GetLocal(eventActor, "event_amount").Number == 5 &&
                eventVarsStore.GetLocal(eventActor, "event_loud").Kind == ValueKind.Boolean &&
                eventVarsStore.GetLocal(eventActor, "event_loud").AsBoolean());
            Check("event fields leave DamageTaken alone",
                eventVarsStore.GetLocal(eventActor, "DamageTaken").Number == 99);
            ProgramFile eventBodyProgram = Parse("when event \"respect\" arrives\n  set Seen to 1");
            Check("the event body parses", eventBodyProgram.Events[0].Body.Count == 1);

            // ---- GTA2 language upgrade 2: `or` conditions and grouping ----
            ConditionNode orNode = Conditions.Parse(Cond("WantedLevel is higher than 3 or AlarmRaised is true"));
            Check("a condition with `or` parses as an or group",
                orNode.Kind == ConditionKind.Group && orNode.IsAny && orNode.Children != null &&
                orNode.Children.Count == 2 &&
                orNode.Children[0].Kind == ConditionKind.Higher &&
                orNode.Children[1].Kind == ConditionKind.Equal);
            ConditionNode precedenceNode = Conditions.Parse(Cond("FlagA is 1 or FlagB is 2 and FlagC is 3"));
            Check("`and` binds tighter than `or`",
                precedenceNode.Kind == ConditionKind.Group && precedenceNode.IsAny &&
                precedenceNode.Children.Count == 2 &&
                precedenceNode.Children[0].Kind == ConditionKind.Equal &&
                precedenceNode.Children[1].Kind == ConditionKind.Group && !precedenceNode.Children[1].IsAny &&
                precedenceNode.Children[1].Children.Count == 2);
            ConditionNode parenNode = Conditions.Parse(Cond("(FlagA is 1 or FlagB is 2) and FlagC is 3"));
            Check("parentheses group an or inside an and",
                parenNode.Kind == ConditionKind.Group && !parenNode.IsAny && parenNode.Children.Count == 2 &&
                parenNode.Children[0].Kind == ConditionKind.Group && parenNode.Children[0].IsAny &&
                parenNode.Children[0].Children.Count == 2 &&
                parenNode.Children[1].Kind == ConditionKind.Equal);
            ConditionNode nestedParen = Conditions.Parse(Cond("((FlagA is 1 or FlagB is 2)) and FlagC is 3"));
            Check("double parentheses unwrap",
                nestedParen.Kind == ConditionKind.Group && !nestedParen.IsAny &&
                nestedParen.Children[0].Kind == ConditionKind.Group && nestedParen.Children[0].IsAny);
            ConditionNode singleParen = Conditions.Parse(Cond("(FlagA is 1)"));
            Check("a single condition in parentheses reads as that condition",
                singleParen.Kind == ConditionKind.Equal && singleParen.Target.Name == "FlagA");

            var groupVars = new EventVariables();
            var groupContext = new EventContext { Sheet = new SheetInstance { Variables = groupVars } };
            groupVars.SetGlobal("FlagA", ValueBox.OfNumber(1));
            groupVars.SetGlobal("FlagB", ValueBox.OfNumber(2));
            groupVars.SetGlobal("FlagC", ValueBox.OfNumber(3));
            Func<string, bool> evalCond = source => Conditions.Evaluate(Conditions.Parse(Cond(source)), groupContext);
            Check("or is true when either side is true",
                evalCond("FlagA is 1 or FlagB is 9") && evalCond("FlagA is 9 or FlagB is 2") &&
                evalCond("FlagA is 1 or FlagB is 2") && !evalCond("FlagA is 9 or FlagB is 8"));
            Check("and is true only when both sides are true",
                evalCond("FlagA is 1 and FlagB is 2") && !evalCond("FlagA is 1 and FlagB is 8") &&
                !evalCond("FlagA is 9 and FlagB is 2"));
            Check("A or B and C reads as A or (B and C)",
                evalCond("FlagA is 1 or FlagB is 2 and FlagC is 8") &&
                !evalCond("FlagA is 9 or FlagB is 2 and FlagC is 8") &&
                evalCond("FlagA is 1 or FlagB is 8 and FlagC is 3"));
            Check("parentheses change the grouping",
                !evalCond("(FlagA is 9 or FlagB is 2) and FlagC is 8") &&
                evalCond("(FlagA is 9 or FlagB is 2) and FlagC is 3") &&
                evalCond("(FlagA is 1) and (FlagB is 2 or FlagC is 8)"));
            Check("nested groups evaluate",
                evalCond("((FlagA is 1 or FlagB is 8) and (FlagC is 3 or FlagC is 9))"));
            var unknownLeaf = new ConditionNode { Kind = ConditionKind.Unknown };
            var unknownGroup = new ConditionNode
            {
                Kind = ConditionKind.Group,
                IsAny = true,
                Children = new List<ConditionNode> { unknownLeaf },
            };
            Check("an unknown leaf inside a group is found and evaluates false",
                Conditions.HasUnknown(unknownGroup) && !Conditions.Evaluate(unknownGroup, groupContext));

            ProgramFile orIfFile = Parse(@"
when scene starts
  if FlagA is 9 or FlagB is 2
    set BranchResult to 2
  otherwise
    set BranchResult to 0");
            branchSheetVars.SetGlobal("FlagA", ValueBox.OfNumber(9));
            branchSheetVars.SetGlobal("FlagB", ValueBox.OfNumber(2));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            runBranch(orIfFile);
            Check("an if with or runs its block when one side is true", branchResult() == 2);
            branchSheetVars.SetGlobal("FlagA", ValueBox.OfNumber(8));
            branchSheetVars.SetGlobal("FlagB", ValueBox.OfNumber(8));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            runBranch(orIfFile);
            Check("an if with or falls through when both sides are false", branchResult() == 0);
            ProgramFile unlessOrFile = Parse(@"
when scene starts
  unless FlagA is 1 or FlagB is 2
    set BranchResult to 1");
            branchSheetVars.SetGlobal("FlagA", ValueBox.OfNumber(1));
            branchSheetVars.SetGlobal("FlagB", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            runBranch(unlessOrFile);
            Check("unless negates the whole or condition (false when one side is true)", branchResult() == -1);
            branchSheetVars.SetGlobal("FlagA", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("FlagB", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            runBranch(unlessOrFile);
            Check("unless negates the whole or condition (true when both are false)", branchResult() == 1);
            ProgramFile repeatOrFile = Parse(@"
when scene starts
  set LoopCount to 0
  repeat while LoopCount is lower than 2 or FlagA is 1
    add 1 to LoopCount");
            branchSheetVars.SetGlobal("LoopCount", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("FlagA", ValueBox.OfNumber(0));
            runBranch(repeatOrFile);
            Check("repeat while takes an or condition and stops when it goes false",
                branchSheetVars.GetGlobal("LoopCount").AsNumber() == 2);
            ProgramFile expectOrFile = Parse("when scene starts\n  expect FlagA is 1 or FlagB is 2");
            Check("expect takes a grouped condition",
                expectOrFile.Events[0].Body[0].Statement is ExpectNode);
            ProgramFile bareOrFile = Parse("when scene starts\n  FlagA is 1 or FlagB is 2\n  print \"x\"");
            Check("a bare condition with or is still a condition line",
                bareOrFile.Events[0].Body[0].IsCondition);
            TriggerDescriptor orExtra = TriggerClassifier.Classify(Triggers("me overlaps Enemy and FlagA is 1 or FlagB is 2"));
            Check("a trigger extra condition keeps or as one condition",
                orExtra.Kind != TriggerKind.Unknown && orExtra.ExtraConditions.Count == 1 &&
                orExtra.ExtraConditions[0].Kind == ConditionKind.Group && orExtra.ExtraConditions[0].IsAny &&
                orExtra.ExtraConditions[0].Children.Count == 2 &&
                Conditions.Evaluate(orExtra.ExtraConditions[0], groupContext));
            TriggerDescriptor parenExtra = TriggerClassifier.Classify(Triggers("me overlaps Enemy and (FlagA is 9 or FlagB is 2)"));
            Check("a trigger extra condition groups with parentheses",
                parenExtra.Kind != TriggerKind.Unknown && parenExtra.ExtraConditions.Count == 1 &&
                parenExtra.ExtraConditions[0].Kind == ConditionKind.Group && parenExtra.ExtraConditions[0].IsAny &&
                Conditions.Evaluate(parenExtra.ExtraConditions[0], groupContext));
            Check("a missing closing parenthesis fails at load",
                ParseFails("when scene starts\n  if (FlagA is 1 or FlagB is 2\n    set X to 1"));
            Check("an unmatched closing parenthesis fails at load",
                ParseFails("when scene starts\n  if FlagA is 1 or FlagB is 2)\n    set X to 1"));
            Check("empty parentheses fail at load",
                ParseFails("when scene starts\n  if ()\n    set X to 1"));
            Check("a leading or fails at load",
                ParseFails("when scene starts\n  if or FlagA is 1\n    set X to 1"));
            Check("a trailing or fails at load",
                ParseFails("when scene starts\n  if FlagA is 1 or\n    set X to 1"));
            Check("a double and fails at load",
                ParseFails("when scene starts\n  if FlagA is 1 and and FlagB is 2\n    set X to 1"));
            Check("bad grouping in expect fails at load",
                ParseFails("when scene starts\n  expect (FlagA is 1 or FlagB is 2"));
            Check("bad grouping in repeat while fails at load",
                ParseFails("when scene starts\n  repeat while (FlagA is 1 or FlagB is 2\n    set X to 1"));
            Check("bad grouping in a trigger extra condition fails at load",
                ParseFails("when me overlaps Enemy and (FlagA is 1 or FlagB is 2\n  print \"x\"\n"));
            ConditionNode runCond = Conditions.Parse(Cond("my Score is run \"bonus\" with FlagA and FlagB"));
            Check("a value-form run with and keeps its arguments in a condition",
                runCond.Kind == ConditionKind.Equal && runCond.Right is RunValue runCondValue &&
                runCondValue.Name == "bonus" && runCondValue.Args != null && runCondValue.Args.Count == 2);
            ConditionNode runOrCond = Conditions.Parse(Cond("my Score is run \"bonus\" with FlagA and FlagB or my Score is 0"));
            Check("a value-form run stays whole before a condition or",
                runOrCond.Kind == ConditionKind.Group && runOrCond.IsAny && runOrCond.Children.Count == 2 &&
                runOrCond.Children[0].Kind == ConditionKind.Equal &&
                runOrCond.Children[0].Right is RunValue runOrValue && runOrValue.Args.Count == 2);
            ConditionNode runAndCond = Conditions.Parse(Cond("my Score is run \"bonus\" with FlagA and FlagB and FlagC is 1"));
            Check("a condition and after a value-form run is a connector",
                runAndCond.Kind == ConditionKind.Group && !runAndCond.IsAny && runAndCond.Children.Count == 2 &&
                runAndCond.Children[0].Right is RunValue runAndValue && runAndValue.Args.Count == 2 &&
                runAndCond.Children[1].Kind == ConditionKind.Equal && runAndCond.Children[1].Target.Name == "FlagC");
            ProgramFile runCondFile = Parse("when scene starts\n  if Score is run \"check\" with FlagA and FlagB\n    set BranchResult to 1\n  otherwise\n    set BranchResult to 0\n\n== check with a and b ==\n  return my a + my b");
            branchSheetVars.SetGlobal("Score", ValueBox.OfNumber(3));
            branchSheetVars.SetGlobal("FlagA", ValueBox.OfNumber(1));
            branchSheetVars.SetGlobal("FlagB", ValueBox.OfNumber(2));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            runBranch(runCondFile);
            Check("a condition with a value-form run and and arguments runs", branchResult() == 1);
            branchSheetVars.SetGlobal("Score", ValueBox.OfNumber(99));
            branchSheetVars.SetGlobal("BranchResult", ValueBox.OfNumber(-1));
            runBranch(runCondFile);
            Check("the run value in a condition compares false when the block gives another value", branchResult() == 0);

            // ---- GTA2 language upgrade 1 follow-up: `repeat for each key in` ----
            ProgramFile keyLoopFile = Parse("when scene starts\n  repeat for each key in Respect\n    add 1 to Total");
            BodyLineNode keyLoopLine = keyLoopFile.Events[0].Body[0];
            EventRuntime.RepeatSpec keyLoopSpec = EventRuntime.ParseRepeat(keyLoopLine.Words);
            Check("repeat for each key in <table> parses a key loop",
                keyLoopLine.IsRepeat && keyLoopSpec.Kind == RepeatKind.ForEachKey &&
                keyLoopSpec.Table != null && keyLoopSpec.Table.Owner == "" && keyLoopSpec.Table.Name == "Respect");
            EventRuntime.RepeatSpec localKeySpec = EventRuntime.ParseRepeat(
                Body("when scene starts\n  repeat for each key in my Respect\n    add 1 to Total")[0].Words);
            Check("repeat for each key in my <table> keeps the local owner",
                localKeySpec.Kind == RepeatKind.ForEachKey && localKeySpec.Table != null &&
                localKeySpec.Table.Owner == "my" && localKeySpec.Table.Name == "Respect");
            EventRuntime.RepeatSpec otherKeySpec = EventRuntime.ParseRepeat(
                Body("when scene starts\n  repeat for each key in other's Respect\n    add 1 to Total")[0].Words);
            Check("repeat for each key in other's <table> keeps the other owner",
                otherKeySpec.Kind == RepeatKind.ForEachKey && otherKeySpec.Table != null &&
                otherKeySpec.Table.Owner == "other" && otherKeySpec.Table.Name == "Respect");
            Check("repeat for each key in with no table fails at load",
                ParseFails("when scene starts\n  repeat for each key in\n    add 1 to Total"));
            Check("repeat for each key in my with no name fails at load",
                ParseFails("when scene starts\n  repeat for each key in my\n    add 1 to Total"));
            Check("repeat for each key in a lowercase global fails at load",
                ParseFails("when scene starts\n  repeat for each key in respect\n    add 1 to Total"));
            Check("repeat for each key in with a trailing word fails at load",
                ParseFails("when scene starts\n  repeat for each key in Respect Extra\n    add 1 to Total"));
            branchSheetVars.SetGlobalKey("LoopRespect", "Zaibatsu", ValueBox.OfNumber(10));
            branchSheetVars.SetGlobalKey("LoopRespect", "Loonies", ValueBox.OfNumber(5));
            branchSheetVars.SetGlobalKey("LoopRespect", "Alpha", ValueBox.OfNumber(1));
            ProgramFile keyLoopRun = Parse("when scene starts\n  set LoopTotal to 0\n  repeat for each key in LoopRespect\n    add 1 to LoopTotal");
            branchSheetVars.SetGlobal("LoopTotal", ValueBox.OfNumber(0));
            runBranch(keyLoopRun);
            Check("repeat for each key in runs one pass per table key",
                branchSheetVars.GetGlobal("LoopTotal").AsNumber() == 3);
            ProgramFile keyLoopMissing = Parse("when scene starts\n  set LoopTotal to 0\n  repeat for each key in NoSuchTable\n    add 1 to LoopTotal");
            branchSheetVars.SetGlobal("LoopTotal", ValueBox.OfNumber(0));
            runBranch(keyLoopMissing);
            Check("repeat for each key in a missing table makes zero passes",
                branchSheetVars.GetGlobal("LoopTotal").AsNumber() == 0);
            ProgramFile keyLoopSnapshot = Parse("when scene starts\n  set LoopTotal to 0\n  repeat for each key in LoopRespect\n    add 1 to LoopTotal\n    remove key \"Alpha\" from LoopRespect\n    set LoopRespect key \"NewKey\" to 1");
            branchSheetVars.SetGlobal("LoopTotal", ValueBox.OfNumber(0));
            runBranch(keyLoopSnapshot);
            Check("repeat for each key in snapshots its keys at loop entry",
                branchSheetVars.GetGlobal("LoopTotal").AsNumber() == 3);

            // ---- GTA2 language upgrade 1 follow-up: bracket sugar `Respect["Zaibatsu"]` ----
            ProgramFile bracketReadFile = Parse("when scene starts\n  set BracketRead to Respect[\"Zaibatsu\"]");
            Check("a bracket read parses as a table key value",
                bracketReadFile.Events[0].Body[0].Statement is SetNode bracketReadSet &&
                bracketReadSet.Value is TableKeyValue bracketReadValue &&
                bracketReadValue.Table.Owner == "" && bracketReadValue.Table.Name == "Respect" &&
                bracketReadValue.Key is TextValue bracketReadKey && bracketReadKey.Text == "Zaibatsu");
            ProgramFile bracketFormsFile = Parse("when scene starts\n  set BracketForms to my Respect[my Gang] + other's Respect[my repeat key]\n  set BracketNumber to Respect[3]\n  set BracketBool to Respect[true]\n  set BracketVar to Respect[KeyName]");
            SetNode bracketFormsSet = bracketFormsFile.Events[0].Body[0].Statement as SetNode;
            TableKeyValue bracketFormsLeft = bracketFormsSet == null ? null : bracketFormsSet.Value as TableKeyValue;
            TableKeyValue bracketFormsRight = bracketFormsSet == null ? null : bracketFormsSet.Right as TableKeyValue;
            Check("a bracket read keeps the owner, local key and multiword key",
                bracketFormsSet != null && bracketFormsSet.Op == '+' &&
                bracketFormsLeft != null && bracketFormsLeft.Table.Owner == "my" &&
                bracketFormsLeft.Table.Name == "Respect" && bracketFormsLeft.Key is VariableValue bracketLeftKey &&
                bracketLeftKey.Owner == "my" && bracketLeftKey.Name == "Gang" &&
                bracketFormsRight != null && bracketFormsRight.Table.Owner == "other" &&
                bracketFormsRight.Key is VariableValue bracketRightKey &&
                bracketRightKey.Owner == "my" && bracketRightKey.Name == "repeat key");
            SetNode bracketNumberSet = bracketFormsFile.Events[0].Body[1].Statement as SetNode;
            SetNode bracketBoolSet = bracketFormsFile.Events[0].Body[2].Statement as SetNode;
            SetNode bracketVarSet = bracketFormsFile.Events[0].Body[3].Statement as SetNode;
            Check("a bracket read takes a number, true/false or a global key variable",
                bracketNumberSet != null && bracketNumberSet.Value is TableKeyValue bracketNumber &&
                bracketNumber.Key is NumberValue bracketNumberKey && Math.Abs(bracketNumberKey.Value - 3) < 1e-9 &&
                bracketBoolSet != null && bracketBoolSet.Value is TableKeyValue bracketBool &&
                bracketBool.Key is BooleanValue bracketBoolKey && bracketBoolKey.Value &&
                bracketVarSet != null && bracketVarSet.Value is TableKeyValue bracketVar &&
                bracketVar.Key is VariableValue bracketVarKey && bracketVarKey.Owner == "" && bracketVarKey.Name == "KeyName");
            ProgramFile bracketWriteFile = Parse("when scene starts\n  set Respect[\"Zaibatsu\"] to 10\n  set my Respect[3] to Score + 5\n  add 5 to Respect[\"Zaibatsu\"]\n  add 5 to my Respect[my repeat key]");
            Check("a bracket set writes a table key",
                bracketWriteFile.Events[0].Body[0].Statement is SetTableKeyNode bracketSetGlobal &&
                bracketSetGlobal.Target.Owner == "" && bracketSetGlobal.Target.Name == "Respect" &&
                bracketSetGlobal.Key is TextValue bracketSetKey && bracketSetKey.Text == "Zaibatsu" &&
                bracketSetGlobal.Value is NumberValue bracketSetNumber && Math.Abs(bracketSetNumber.Value - 10) < 1e-9);
            Check("a bracket local set takes arithmetic and a number key",
                bracketWriteFile.Events[0].Body[1].Statement is SetTableKeyNode bracketSetLocal &&
                bracketSetLocal.Target.Owner == "my" && bracketSetLocal.Target.Name == "Respect" &&
                bracketSetLocal.Key is NumberValue bracketLocalKey && Math.Abs(bracketLocalKey.Value - 3) < 1e-9 &&
                bracketSetLocal.Value is MathValue);
            Check("a bracket add writes a table key",
                bracketWriteFile.Events[0].Body[2].Statement is AddTableKeyNode bracketAddGlobal &&
                bracketAddGlobal.Target.Owner == "" && bracketAddGlobal.Target.Name == "Respect" &&
                bracketAddGlobal.Key is TextValue bracketAddKey && bracketAddKey.Text == "Zaibatsu" &&
                bracketAddGlobal.Amount is NumberValue bracketAddAmount && Math.Abs(bracketAddAmount.Value - 5) < 1e-9 &&
                bracketWriteFile.Events[0].Body[3].Statement is AddTableKeyNode bracketAddLocal &&
                bracketAddLocal.Target.Owner == "my" && bracketAddLocal.Key is VariableValue bracketAddLocalKey &&
                bracketAddLocalKey.Owner == "my" && bracketAddLocalKey.Name == "repeat key");
            ConditionNode bracketCondLeft = Conditions.Parse(Cond("Respect[\"Zaibatsu\"] is higher than 5"));
            ConditionNode bracketCondRight = Conditions.Parse(Cond("my BracketScore is Respect[\"Zaibatsu\"]"));
            Check("a bracket read parses on either side of a condition",
                bracketCondLeft.Kind == ConditionKind.Higher && bracketCondLeft.LeftValue is TableKeyValue bracketLeftCond &&
                bracketLeftCond.Table.Name == "Respect" && bracketLeftCond.Key is TextValue bracketLeftCondKey &&
                bracketLeftCondKey.Text == "Zaibatsu" &&
                bracketCondRight.Kind == ConditionKind.Equal && bracketCondRight.Right is TableKeyValue bracketRightCond &&
                bracketRightCond.Table.Name == "Respect" && bracketRightCond.Key is TextValue bracketRightCondKey &&
                bracketRightCondKey.Text == "Zaibatsu");
            List<Token> bracketTriggerTokens = new List<Token>();
            foreach (Token bracketToken in new EventLexer().Tokenize("Respect[\"Zaibatsu\"]"))
                if (bracketToken.Type == TokenType.Word || bracketToken.Type == TokenType.Str || bracketToken.Type == TokenType.Number)
                    bracketTriggerTokens.Add(bracketToken);
            ValueNode bracketTriggerValue = TriggerClassifier.ReadValue(bracketTriggerTokens, 0);
            Check("the trigger value reader reads a bracket key",
                bracketTriggerValue is TableKeyValue bracketTriggerTable && bracketTriggerTable.Table.Name == "Respect" &&
                bracketTriggerTable.Key is TextValue bracketTriggerKey && bracketTriggerKey.Text == "Zaibatsu");
            Check("a bracket key with no closing bracket fails at load",
                ParseFails("when scene starts\n  set BracketRead to Respect[\"Zaibatsu\""));
            Check("empty brackets fail at load",
                ParseFails("when scene starts\n  set BracketRead to Respect[]"));
            Check("a bracket key with only `my` fails at load",
                ParseFails("when scene starts\n  set BracketRead to Respect[my]"));
            Check("a lowercase global table in bracket read fails at load",
                ParseFails("when scene starts\n  set BracketRead to respect[\"Zaibatsu\"]"));
            Check("a bracket set with no `to` fails at load",
                ParseFails("when scene starts\n  set Respect[\"Zaibatsu\"] 10"));
            Check("a lowercase global table in bracket write fails at load",
                ParseFails("when scene starts\n  set respect[\"Zaibatsu\"] to 10"));
            Check("an unclosed bracket write fails at load",
                ParseFails("when scene starts\n  set Respect[\"Zaibatsu\" to 10"));
            Check("a stray closing bracket in a value fails at load",
                ParseFails("when scene starts\n  set BracketRead to ]"));
            branchSheetVars.SetGlobalKey("BracketRespect", "Zaibatsu", ValueBox.OfNumber(10));
            branchSheetVars.SetGlobal("BracketScore", ValueBox.OfNumber(15));
            ProgramFile bracketRun = Parse("when scene starts\n  set BracketRespect[\"Zaibatsu\"] to 10\n  add 5 to BracketRespect[\"Zaibatsu\"]\n  set BracketStanding to BracketRespect[\"Zaibatsu\"]\n  add 2 to BracketRespect[\"NewKey\"]\n  set BracketMissing to BracketRespect[\"NewKey\"]\n  set KeyName to \"Loonies\"\n  set BracketRespect[KeyName] to 7\n  set BracketVarRead to BracketRespect[KeyName]\n  set BracketRespect[\"TextKey\"] to \"hello\"\n  set BracketText to BracketRespect[\"TextKey\"]");
            runBranch(bracketRun);
            Check("bracket set and add run on a global table",
                branchSheetVars.GetGlobal("BracketStanding").AsNumber() == 15 &&
                branchSheetVars.GetGlobal("BracketMissing").AsNumber() == 2 &&
                branchSheetVars.GetGlobal("BracketVarRead").AsNumber() == 7 &&
                branchSheetVars.GetGlobal("BracketText").AsText() == "hello");
            ProgramFile bracketCondRun = Parse("when scene starts\n  if BracketRespect[\"Zaibatsu\"] is higher than 5\n    set BracketCondTrue to 1\n  if BracketRespect[\"Zaibatsu\"] is higher than 20\n    set BracketCondFalse to 1\n  if BracketScore is BracketRespect[\"Zaibatsu\"]\n    set BracketCondRight to 1");
            branchSheetVars.SetGlobal("BracketCondTrue", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("BracketCondFalse", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("BracketCondRight", ValueBox.OfNumber(0));
            runBranch(bracketCondRun);
            Check("bracket reads compare true and false in conditions",
                branchSheetVars.GetGlobal("BracketCondTrue").AsNumber() == 1 &&
                branchSheetVars.GetGlobal("BracketCondFalse").AsNumber() == 0 &&
                branchSheetVars.GetGlobal("BracketCondRight").AsNumber() == 1);

            // ---- GTA2 language upgrade 1 follow-up: bracket targets in remove key/deduct/increase ----
            ProgramFile bracketTargetsFile = Parse("when scene starts\n  remove key Respect[\"Zaibatsu\"]\n  remove key my Respect[my repeat key]\n  remove key other's Respect[3]\n  deduct 5 from Respect[\"Zaibatsu\"]\n  deduct MyDamage from my Respect[KeyName]\n  increase Respect[\"Zaibatsu\"] by 5\n  increase my Respect[KeyName] by MyBonus\n  remove key \"Old\" from Respect\n  deduct 10 from Minerals\n  increase Supply Max by 8");
            Check("bracket remove key parses a table key",
                bracketTargetsFile.Events[0].Body[0].Statement is RemoveTableKeyNode bracketRemoveGlobal &&
                bracketRemoveGlobal.Target.Owner == "" && bracketRemoveGlobal.Target.Name == "Respect" &&
                bracketRemoveGlobal.Key is TextValue bracketRemoveKey && bracketRemoveKey.Text == "Zaibatsu" &&
                bracketTargetsFile.Events[0].Body[1].Statement is RemoveTableKeyNode bracketRemoveLocal &&
                bracketRemoveLocal.Target.Owner == "my" && bracketRemoveLocal.Key is VariableValue bracketRemoveLocalKey &&
                bracketRemoveLocalKey.Owner == "my" && bracketRemoveLocalKey.Name == "repeat key" &&
                bracketTargetsFile.Events[0].Body[2].Statement is RemoveTableKeyNode bracketRemoveOther &&
                bracketRemoveOther.Target.Owner == "other" && bracketRemoveOther.Key is NumberValue bracketRemoveOtherKey &&
                Math.Abs(bracketRemoveOtherKey.Value - 3) < 1e-9);
            Check("bracket deduct parses a table key",
                bracketTargetsFile.Events[0].Body[3].Statement is DeductTableKeyNode bracketDeductGlobal &&
                bracketDeductGlobal.Target.Owner == "" && bracketDeductGlobal.Target.Name == "Respect" &&
                bracketDeductGlobal.Key is TextValue bracketDeductKey && bracketDeductKey.Text == "Zaibatsu" &&
                bracketDeductGlobal.Amount is NumberValue bracketDeductAmount && Math.Abs(bracketDeductAmount.Value - 5) < 1e-9 &&
                bracketTargetsFile.Events[0].Body[4].Statement is DeductTableKeyNode bracketDeductLocal &&
                bracketDeductLocal.Target.Owner == "my" && bracketDeductLocal.Key is VariableValue bracketDeductLocalKey &&
                bracketDeductLocalKey.Owner == "" && bracketDeductLocalKey.Name == "KeyName" &&
                bracketDeductLocal.Amount is VariableValue bracketDeductAmountVar && bracketDeductAmountVar.Name == "MyDamage");
            Check("bracket increase parses a table key",
                bracketTargetsFile.Events[0].Body[5].Statement is AddTableKeyNode bracketIncreaseGlobal &&
                bracketIncreaseGlobal.Target.Owner == "" && bracketIncreaseGlobal.Target.Name == "Respect" &&
                bracketIncreaseGlobal.Key is TextValue bracketIncreaseKey && bracketIncreaseKey.Text == "Zaibatsu" &&
                bracketIncreaseGlobal.Amount is NumberValue bracketIncreaseAmount && Math.Abs(bracketIncreaseAmount.Value - 5) < 1e-9 &&
                bracketTargetsFile.Events[0].Body[6].Statement is AddTableKeyNode bracketIncreaseLocal &&
                bracketIncreaseLocal.Target.Owner == "my" && bracketIncreaseLocal.Key is VariableValue bracketIncreaseLocalKey &&
                bracketIncreaseLocalKey.Name == "KeyName" &&
                bracketIncreaseLocal.Amount is VariableValue bracketIncreaseAmountVar && bracketIncreaseAmountVar.Name == "MyBonus");
            Check("word-form remove key, deduct and increase still parse",
                bracketTargetsFile.Events[0].Body[7].Statement is RemoveTableKeyNode bracketOldRemove &&
                bracketOldRemove.Target.Name == "Respect" &&
                bracketTargetsFile.Events[0].Body[8].Statement is DeductNode &&
                bracketTargetsFile.Events[0].Body[9].Statement is AddNode);
            Check("empty brackets in remove key fail at load",
                ParseFails("when scene starts\n  remove key Respect[]"));
            Check("an unclosed bracket in remove key fails at load",
                ParseFails("when scene starts\n  remove key Respect[\"Zaibatsu\""));
            Check("a lowercase global table in remove key fails at load",
                ParseFails("when scene starts\n  remove key respect[\"Zaibatsu\"]"));
            Check("a trailing word after bracket remove key fails at load",
                ParseFails("when scene starts\n  remove key Respect[\"Zaibatsu\"] from Respect"));
            Check("empty brackets in deduct fail at load",
                ParseFails("when scene starts\n  deduct 5 from Respect[]"));
            Check("a lowercase global table in deduct fails at load",
                ParseFails("when scene starts\n  deduct 5 from respect[\"Zaibatsu\"]"));
            Check("a stray word after bracket deduct fails at load",
                ParseFails("when scene starts\n  deduct 5 from Respect[\"Zaibatsu\"] extra"));
            Check("empty brackets in increase fail at load",
                ParseFails("when scene starts\n  increase Respect[] by 5"));
            Check("a bracket increase with no `by` fails at load",
                ParseFails("when scene starts\n  increase Respect[\"Zaibatsu\"] 5"));
            Check("a lowercase global table in increase fails at load",
                ParseFails("when scene starts\n  increase respect[\"Zaibatsu\"] by 5"));
            Check("a trailing word after bracket increase fails at load",
                ParseFails("when scene starts\n  increase Respect[\"Zaibatsu\"] by 5 extra"));
            branchSheetVars.SetGlobalKey("BracketTargets", "Zaibatsu", ValueBox.OfNumber(10));
            branchSheetVars.SetGlobalKey("BracketTargets", "DropMe", ValueBox.OfNumber(4));
            branchSheetVars.SetGlobal("TargetKeyName", ValueBox.OfText("Zaibatsu"));
            branchSheetVars.SetGlobal("TargetBonus", ValueBox.OfNumber(3));
            branchSheetVars.SetGlobal("TargetDamage", ValueBox.OfNumber(4));
            ProgramFile bracketTargetsRun = Parse("when scene starts\n  increase BracketTargets[\"Zaibatsu\"] by 5\n  increase BracketTargets[TargetKeyName] by TargetBonus\n  set BracketTargets[\"MissingKey\"] to 2\n  increase BracketTargets[\"MissingKey\"] by 3\n  set AfterIncrease to BracketTargets[\"Zaibatsu\"]\n  set MissingAfterIncrease to BracketTargets[\"MissingKey\"]\n  deduct 4 from BracketTargets[\"Zaibatsu\"]\n  set AfterDeduct to BracketTargets[\"Zaibatsu\"]\n  deduct 100 from BracketTargets[\"Zaibatsu\"]\n  set ClampedDeduct to BracketTargets[\"Zaibatsu\"]\n  deduct 100 from BracketTargets[\"NoSuchKey\"]\n  set MissingDeduct to BracketTargets[\"NoSuchKey\"]\n  deduct TargetDamage from BracketTargets[TargetKeyName]\n  set AfterDeductValue to BracketTargets[\"Zaibatsu\"]\n  remove key BracketTargets[\"DropMe\"]\n  set RemovedCount to count of BracketTargets\n  set BracketTargets[\"Keep\"] to 1");
            branchSheetVars.SetGlobal("AfterIncrease", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("MissingAfterIncrease", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("AfterDeduct", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("ClampedDeduct", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("MissingDeduct", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("AfterDeductValue", ValueBox.OfNumber(0));
            branchSheetVars.SetGlobal("RemovedCount", ValueBox.OfNumber(0));
            runBranch(bracketTargetsRun);
            Check("bracket increase adds to global keys",
                branchSheetVars.GetGlobal("AfterIncrease").AsNumber() == 18 &&
                branchSheetVars.GetGlobal("MissingAfterIncrease").AsNumber() == 5);
            Check("bracket deduct subtracts and clamps at 0",
                branchSheetVars.GetGlobal("AfterDeduct").AsNumber() == 14 &&
                branchSheetVars.GetGlobal("ClampedDeduct").AsNumber() == 0 &&
                branchSheetVars.GetGlobal("MissingDeduct").AsNumber() == 0 &&
                branchSheetVars.GetGlobal("AfterDeductValue").AsNumber() == 0);
            Check("bracket remove key drops the key",
                branchSheetVars.GetGlobal("RemovedCount").AsNumber() == 3);

            Check("a non-Level stat is not a runeword stat",
                ItemStats.CanonicalSkillLevel(new EventVariables(), "FireResist") == null);
            Check("a runeword stat needs a known skill",
                ItemStats.CanonicalSkillLevel(new EventVariables(), "NopeLevel") == null);

            string stepMaterial = null;
            foreach (BodyLineNode line in Body("when scene starts\n  play step sound \"Grass\""))
                if (line.Statement is PlayStepSoundNode stepNode)
                    stepMaterial = stepNode.Material;
            Check("play step sound parses its material", stepMaterial == "Grass");

            var tweenTrack = new TweenTrack
            {
                Kind = TweenKind.Position, FromX = 0, ToX = 10, Duration = 2, Easing = TweenEasing.Linear,
            };
            Check("a tween starts at its from value", tweenTrack.X == 0 && !tweenTrack.Done);
            Check("a tween reports done only when it finishes",
                !tweenTrack.Advance(1) && Math.Abs(tweenTrack.X - 5) < 1e-9);
            Check("a finished tween clamps at its target",
                tweenTrack.Advance(2) && Math.Abs(tweenTrack.X - 10) < 1e-9 && tweenTrack.Done);
            Check("a zero-duration tween is done at once", new TweenTrack { Duration = 0 }.Advance(0));
            Check("easing maps the ends",
                TweenMath.Ease(0, TweenEasing.EaseOut) == 0 && TweenMath.Ease(1, TweenEasing.EaseIn) == 1);
            ActionSpec tweenSpec = Actions.Parse(Raw("tween PausePanel alpha to 0 in 0.3"));
            Check("tween parses its property and duration",
                tweenSpec.Verb == ActionVerb.Tween && tweenSpec.HasTween &&
                tweenSpec.TweenProperty == TweenKind.Alpha && Math.Abs(tweenSpec.Duration - 0.3) < 1e-9);
            ActionSpec tweenEase = Actions.Parse(Raw("tween PausePanel position to CenterPoint in 0.5 easing ease out"));
            Check("tween parses its destination and easing",
                tweenEase.Verb == ActionVerb.Tween && tweenEase.TweenTarget == "CenterPoint" &&
                tweenEase.Easing == "ease out");
            Check("tween color keeps its quoted colour",
                Actions.Parse(Raw("tween Panel color to \"1 0 0\" in 0.2")).TweenColor == "1 0 0");
            Check("a tween of an unknown property is unknown",
                Actions.Parse(Raw("tween Panel spin to 1 in 1")).Verb == ActionVerb.Unknown);
            Check("when tween X ends classifies",
                TriggerClassifier.Classify(Triggers("tween PausePanel ends")).Kind == TriggerKind.TweenEnds);

            Check("when wheel scrolls up classifies",
                TriggerClassifier.Classify(Triggers("wheel scrolls up")).Kind == TriggerKind.WheelScrollUp);
            Check("when wheel scrolls down classifies",
                TriggerClassifier.Classify(Triggers("wheel scrolls down")).Kind == TriggerKind.WheelScrollDown);
            Check("a wheel trigger names no actor",
                TriggerClassifier.Classify(Triggers("wheel scrolls up")).RequireName == "" &&
                TriggerClassifier.Classify(Triggers("wheel scrolls down")).Kind != TriggerKind.WheelScrollUp);

            // ---- input / session extras: `when mouse moves` and `mouse delta x|y` ----
            Check("when mouse moves classifies",
                TriggerClassifier.Classify(Triggers("mouse moves")).Kind == TriggerKind.MouseMoved &&
                TriggerClassifier.Classify(Triggers("mouse moves")).RequireName == "");
            Check("mouse delta is right-positive on X and down-positive on Y",
                MouseInput.DeltaX(3f) == 3.0 && MouseInput.DeltaY(4f) == -4.0 &&
                MouseInput.Moved(0.0, 0.0) == false &&
                !MouseInput.Moved(0.00001, -0.00001) &&
                MouseInput.Moved(0.5, 0.0) && MouseInput.Moved(0.0, -0.5));
            ProgramFile mouseProgram = Parse(
                "when scene starts\n" +
                "  set X to mouse delta x\n" +
                "  set Y to mouse delta y\n" +
                "  set MX to my mouse delta x\n" +
                "  set MY to my mouse delta y\n");
            Check("mouse delta values parse with and without my",
                mouseProgram.Events[0].Body[0].Statement is SetNode mouseXSet &&
                mouseXSet.Value is VariableValue mouseXVar && mouseXVar.Owner == "" &&
                mouseXVar.Name == "mouse delta x" &&
                mouseProgram.Events[0].Body[1].Statement is SetNode mouseYSet &&
                mouseYSet.Value is VariableValue mouseYVar && mouseYVar.Name == "mouse delta y" &&
                mouseProgram.Events[0].Body[2].Statement is SetNode mouseMyXSet &&
                mouseMyXSet.Value is VariableValue mouseMyXVar && mouseMyXVar.Owner == "my" &&
                mouseMyXVar.Name == "mouse delta x" &&
                mouseProgram.Events[0].Body[3].Statement is SetNode mouseMyYSet &&
                mouseMyYSet.Value is VariableValue mouseMyYVar && mouseMyYVar.Owner == "my" &&
                mouseMyYVar.Name == "mouse delta y");

            // ---- input / session extras: player leave, pause and resume ----
            ActionSpec playerLeave = Actions.Parse(Raw("player 2 leaves"));
            Check("player <n> leaves parses as an action",
                playerLeave.Verb == ActionVerb.PlayerLeaves && playerLeave.Number == 2);
            TriggerDescriptor playerLeaveTrigger = TriggerClassifier.Classify(Triggers("player 2 leaves"));
            Check("when player <n> leaves classifies",
                playerLeaveTrigger.Kind == TriggerKind.PlayerLeaves && playerLeaveTrigger.PlayerId == 2);
            Check("the player leave edge fires on a version change after the baseline",
                !EventRuntime.PlayerLeaveEdgeFires(false, 0, 1) &&
                EventRuntime.PlayerLeaveEdgeFires(true, 0, 1) &&
                !EventRuntime.PlayerLeaveEdgeFires(true, 1, 1) &&
                EventRuntime.PlayerLeaveEdgeFires(true, 1, 2));
            Check("when game pauses and when game resumes classify",
                TriggerClassifier.Classify(Triggers("game pauses")).Kind == TriggerKind.GamePauses &&
                TriggerClassifier.Classify(Triggers("game resumes")).Kind == TriggerKind.GameResumes);
            Check("pause fires on a drop to 0 and resume fires on a rise from 0",
                !EventRuntime.GamePauseEdgeFires(TriggerKind.GamePauses, false, 1, 0) &&
                EventRuntime.GamePauseEdgeFires(TriggerKind.GamePauses, true, 1, 0) &&
                !EventRuntime.GamePauseEdgeFires(TriggerKind.GamePauses, true, 0, 0) &&
                !EventRuntime.GamePauseEdgeFires(TriggerKind.GamePauses, true, 1, 0.5) &&
                !EventRuntime.GamePauseEdgeFires(TriggerKind.GameResumes, true, 1, 0) &&
                EventRuntime.GamePauseEdgeFires(TriggerKind.GameResumes, true, 0, 1) &&
                EventRuntime.GamePauseEdgeFires(TriggerKind.GameResumes, true, 0, 0.5) &&
                !EventRuntime.GamePauseEdgeFires(TriggerKind.GameResumes, true, 0.5, 1) &&
                !EventRuntime.GamePauseEdgeFires(TriggerKind.GameResumes, false, 0, 1));

            TriggerDescriptor overlapTrigger = TriggerClassifier.Classify(Triggers("me overlaps Enemy"));
            Check("when me overlaps classifies",
                overlapTrigger.Kind == TriggerKind.Overlaps && overlapTrigger.RequireName == "Enemy" &&
                !overlapTrigger.HasDistance);
            TriggerDescriptor overlapReach = TriggerClassifier.Classify(Triggers("me overlaps Enemy by 2"));
            Check("overlaps keeps its reach",
                overlapReach.Kind == TriggerKind.Overlaps && overlapReach.RequireName == "Enemy" &&
                overlapReach.HasDistance && Math.Abs(overlapReach.Distance - 2) < 1e-9);
            Check("overlaps and touches are different edges",
                overlapTrigger.Kind != TriggerKind.Touches &&
                TriggerClassifier.Classify(Triggers("me touches Enemy")).Kind == TriggerKind.Touches);

            TriggerDescriptor middleTrigger = TriggerClassifier.Classify(Triggers("RestartButton is middle-clicked"));
            Check("when a thing is middle-clicked classifies",
                middleTrigger.Kind == TriggerKind.MiddleClicked && middleTrigger.RequireName == "RestartButton");
            TriggerDescriptor rightTrigger = TriggerClassifier.Classify(Triggers("RestartButton is right-clicked"));
            Check("a middle click is not a right click",
                rightTrigger.Kind == TriggerKind.RightClicked &&
                middleTrigger.Kind != rightTrigger.Kind && middleTrigger.RequireName == rightTrigger.RequireName);

            TriggerDescriptor becomesNot = TriggerClassifier.Classify(Triggers("my Count becomes not 3"));
            Check("when a var becomes not a value classifies",
                becomesNot.Kind == TriggerKind.VarBecomesNot && becomesNot.WatchOwner == "my" &&
                becomesNot.WatchName == "Count" && Math.Abs(becomesNot.Threshold - 3) < 1e-9);
            Check("a plain becomes is still its own kind",
                TriggerClassifier.Classify(Triggers("my Count becomes 3")).Kind == TriggerKind.VarBecomes);
            Check("becomes not fires when the value leaves its target",
                EventRuntime.BecomesFires(true, true, 3, 4, 3));
            Check("becomes not ignores a tick that is already away",
                !EventRuntime.BecomesFires(true, true, 4, 5, 3) &&
                !EventRuntime.BecomesFires(true, false, 0, 5, 3) &&
                !EventRuntime.BecomesFires(true, true, 3, 3, 3));
            Check("becomes fires on arrival, first tick included",
                EventRuntime.BecomesFires(false, false, 0, 3, 3) &&
                EventRuntime.BecomesFires(false, true, 4, 3, 3) &&
                !EventRuntime.BecomesFires(false, true, 3, 4, 3));

            TriggerDescriptor liftOff = TriggerClassifier.Classify(Triggers("Barracks lifts off"));
            TriggerDescriptor ownLiftOff = TriggerClassifier.Classify(Triggers("me lifts off"));
            Check("when a building lifts off classifies",
                liftOff.Kind == TriggerKind.LiftOff && liftOff.RequireName == "Barracks" &&
                ownLiftOff.Kind == TriggerKind.LiftOff &&
                string.Equals(ownLiftOff.RequireName, "me", StringComparison.OrdinalIgnoreCase));
            TriggerDescriptor textChanged = TriggerClassifier.Classify(Triggers("NameBox text changes"));
            TriggerDescriptor textOfChanged = TriggerClassifier.Classify(Triggers("text of NameBox changes"));
            Check("when a field's text changes classifies both ways",
                textChanged.Kind == TriggerKind.TextChanged && textChanged.RequireName == "NameBox" &&
                textOfChanged.Kind == TriggerKind.TextChanged && textOfChanged.RequireName == "NameBox");
            TriggerDescriptor focused = TriggerClassifier.Classify(Triggers("NameBox is focused"));
            TriggerDescriptor lostFocus = TriggerClassifier.Classify(Triggers("NameBox loses focus"));
            TriggerDescriptor submits = TriggerClassifier.Classify(Triggers("NameBox submits"));
            Check("the focus and submit shapes classify",
                focused.Kind == TriggerKind.FieldFocused && focused.RequireName == "NameBox" &&
                lostFocus.Kind == TriggerKind.FieldLostFocus && lostFocus.RequireName == "NameBox" &&
                submits.Kind == TriggerKind.FieldSubmitted && submits.RequireName == "NameBox");

            TriggerDescriptor animHit = TriggerClassifier.Classify(Triggers("anim \"Attack\" hits \"impact\""));
            Check("when an anim hits a marker classifies",
                animHit.Kind == TriggerKind.AnimHits && animHit.RequireName == "Attack" &&
                string.Equals(animHit.Marker, "impact", StringComparison.OrdinalIgnoreCase));
            ActionSpec markerPlay = Actions.Parse(Raw("play anim \"Attack\" length 1 hits \"impact\" at 60%"));
            Check("a play can write the marker's time",
                markerPlay.Verb == ActionVerb.PlayAnimation && markerPlay.HasLength &&
                Math.Abs(markerPlay.Length - 1) < 1e-9 && markerPlay.HasMarker &&
                string.Equals(markerPlay.Marker, "impact", StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(markerPlay.MarkerPercent - 60) < 1e-9);
            ActionSpec plainPlay = Actions.Parse(Raw("play anim \"Attack\" length 1"));
            Check("a play with no marker writes none",
                plainPlay.Verb == ActionVerb.PlayAnimation && plainPlay.HasLength && !plainPlay.HasMarker);
            Check("a marker fires when the play passes its time",
                EventRuntime.MarkerReached("impact", "impact", 60, 2.0, 1.3) &&
                !EventRuntime.MarkerReached("impact", "impact", 60, 2.0, 1.1) &&
                !EventRuntime.MarkerReached("impact", "kick", 60, 2.0, 1.5) &&
                !EventRuntime.MarkerReached("impact", "impact", 60, 0, 5));

            TriggerDescriptor lands = TriggerClassifier.Classify(Triggers("Barracks lands"));
            TriggerDescriptor ownLands = TriggerClassifier.Classify(Triggers("me lands"));
            TriggerDescriptor destroyed = TriggerClassifier.Classify(Triggers("Barracks is destroyed"));
            TriggerDescriptor ownDestroyed = TriggerClassifier.Classify(Triggers("me is destroyed"));
            Check("when a building is destroyed classifies",
                destroyed.Kind == TriggerKind.BuildingDestroyed && destroyed.RequireName == "Barracks" &&
                ownDestroyed.Kind == TriggerKind.BuildingDestroyed &&
                string.Equals(ownDestroyed.RequireName, "me", StringComparison.OrdinalIgnoreCase));
            Check("when a building lands classifies, and is not a lift-off",
                lands.Kind == TriggerKind.Lands && lands.RequireName == "Barracks" &&
                ownLands.Kind == TriggerKind.Lands &&
                string.Equals(ownLands.RequireName, "me", StringComparison.OrdinalIgnoreCase));

            string expectText = null;
            foreach (BodyLineNode line in Body("when scene starts\n  expect my Count is 3"))
                if (line.Statement is ExpectNode expectNode)
                    expectText = expectNode.Text;
            Check("expect keeps its condition text", expectText == "my Count is 3");
            Check("when self test ends classifies",
                TriggerClassifier.Classify(Triggers("self test ends")).Kind == TriggerKind.SelfTestEnds);
            SelfTest.Reset();
            var caseOne = new CaseRecord { Label = "one" };
            SelfTest.Register(caseOne);
            SelfTest.Pass(caseOne);
            SelfTest.Pass(caseOne);
            Check("a pass settles a case once",
                caseOne.State == CaseState.Passed && SelfTest.TestPassed == 1);
            var caseTwo = new CaseRecord { Label = "two" };
            SelfTest.Register(caseTwo);
            SelfTest.Fail(caseTwo, "expect failed: my Count is 3");
            Check("a failed case keeps its reason",
                caseTwo.State == CaseState.Failed && SelfTest.TestFailed == 1 &&
                caseTwo.FailureReason.Contains("expect failed"));
            SelfTest.Reset();

            // `wait random <a> to <b> seconds` + the `my state` read (enemy-actions fix 2026-12-11):
            // the range is kept on the spec and rolled fresh when the wait runs; `my state` reads
            // the sheet's live CurrentState ("default" unset), as Flax EventRuntime.cs:79-83.
            ActionSpec waitRandom = Actions.Parse(Raw("wait random 0.5 to 2 seconds"));
            Check("wait random parses as a wait range",
                waitRandom.Verb == ActionVerb.Wait && waitRandom.WaitNode is RandomRangeValue);
            bool waitInRange = waitRandom.WaitNode != null;
            if (waitInRange)
                for (int i = 0; i < 20; i++)
                {
                    double rolled = ValueEvaluator.Evaluate(waitRandom.WaitNode, null).AsNumber();
                    if (rolled < 0.5 || rolled > 2.0)
                        waitInRange = false;
                }
            Check("wait random rolls inside its range", waitInRange);
            ActionSpec plainWait = Actions.Parse(Raw("wait 0.5 seconds"));
            Check("a plain wait still reads its number",
                plainWait.Verb == ActionVerb.Wait && plainWait.HasNumber && plainWait.Number == 0.5 &&
                plainWait.WaitNode == null);

            var stateSheet = new SheetInstance { CurrentState = "retreat" };
            var stateContext = new EventContext { Sheet = stateSheet, Me = null };
            Check("my state reads the current state", stateContext.ReadMy("state").AsText() == "retreat");
            Check("my state is \"retreat\" evaluates",
                Conditions.Evaluate(Conditions.Parse(Cond("my state is \"retreat\"")), stateContext));
            Check("my state is not the previous state",
                !Conditions.Evaluate(Conditions.Parse(Cond("my state is \"fight\"")), stateContext));
            var freshContext = new EventContext { Sheet = new SheetInstance(), Me = null };
            Check("my state reads default before any set state",
                freshContext.ReadMy("state").AsText() == "default");
            // The doc pause trap: a bare `state is paused` is a global comparison (both sides
            // unset globals read 0), never the sheet's state — `my state is "paused"` is the read.
            Check("a bare `state is paused` compares unset globals, not the sheet state",
                Conditions.Evaluate(Conditions.Parse(Cond("state is paused")), freshContext));
            // Text reads need the quoted form: a bare right-hand word is a global-variable read
            // (unset globals read ""/0), so it never equals the mirror's text. Shown on `my state`,
            // whose read needs no actor; the order mirror (`my current order`) reads the same way.
            var idleContext = new EventContext { Sheet = new SheetInstance { CurrentState = "idle" }, Me = null };
            Check("`my state is \"idle\"` reads the sheet state as text",
                Conditions.Evaluate(Conditions.Parse(Cond("my state is \"idle\"")), idleContext));
            Check("a bare `my state is idle` compares the global idle, not the sheet state",
                !Conditions.Evaluate(Conditions.Parse(Cond("my state is idle")), idleContext));
            // State names are one bare word in every spelling: quoted and multi-word forms refuse.
            foreach (string refused in new[]
            {
                "when state becomes \"boss\"\n  print \"x\"",
                "when state is \"chase\"\n  print \"x\"",
                "when P is pressed state \"paused\"\n  print \"x\"",
                "when scene starts\n  set state \"chase\"",
                "when scene starts\n  set state boss fight",
            })
            {
                bool refusedOk = false;
                try { Parse(refused); }
                catch (ParseException) { refusedOk = true; }
                Check("state spelling refuses: " + refused.Split('\n')[0], refusedOk);
            }
            // The modifier extracts one bare state and leaves the `when state is` trigger itself alone.
            ProgramFile gated = Parse("when P is pressed state paused\n  print \"x\"");
            ProgramFile entry = Parse("when state is paused\n  print \"x\"");
            Check("the `state <name>` modifier lands on RequiredState",
                gated.Events[0].RequiredState == "paused" &&
                TriggerClassifier.Classify(gated.Events[0].Trigger).Kind == TriggerKind.KeyPressed);
            Check("`when state is <name>` stays a StateIs trigger, not a modifier",
                entry.Events[0].RequiredState == "" &&
                TriggerClassifier.Classify(entry.Events[0].Trigger).Kind == TriggerKind.StateIs);
            // `default` is only the read fallback: a gate on it is unset until a sheet writes it.
            ProgramFile defaultGate = Parse("when state is default\n  print \"x\"");
            Check("a `state default` gate is reported unset on a sheet that never sets it",
                StateCheck.Unset(defaultGate).Exists(f => f.State == "default"));
            ProgramFile defaultSet = Parse("when scene starts\n  set state default\nwhen state is default\n  print \"x\"");
            Check("an explicit `set state default` satisfies the same gate",
                !StateCheck.Unset(defaultSet).Exists(f => f.State == "default"));

            // ---- GTA2 gameplay trigger upgrade: state exit / timing ----
            TriggerDescriptor stateChangesTrigger = TriggerClassifier.Classify(Triggers("state changes"));
            Check("when state changes classifies",
                stateChangesTrigger.Kind == TriggerKind.StateChanges && stateChangesTrigger.RequireName == "");
            TriggerDescriptor stateLeavesTrigger = TriggerClassifier.Classify(Triggers("state leaves chase"));
            Check("when state leaves <name> classifies",
                stateLeavesTrigger.Kind == TriggerKind.StateLeaves &&
                stateLeavesTrigger.RequireName == "chase");
            TriggerDescriptor stateForTrigger = TriggerClassifier.Classify(Triggers("state is search for 4 seconds"));
            Check("when state is <name> for <n> seconds classifies",
                stateForTrigger.Kind == TriggerKind.StateIsFor && stateForTrigger.RequireName == "search" &&
                Math.Abs(stateForTrigger.Seconds - 4) < 1e-9);
            TriggerDescriptor stateForMulti = TriggerClassifier.Classify(Triggers("state is patrol wait for 2.5 seconds"));
            Check("a state dwell keeps a multiword state name",
                stateForMulti.Kind == TriggerKind.StateIsFor && stateForMulti.RequireName == "patrol wait" &&
                Math.Abs(stateForMulti.Seconds - 2.5) < 1e-9);
            TriggerDescriptor stateForGate = TriggerClassifier.Classify(Triggers("state is search for 4 seconds and my HP is higher than 0"));
            Check("a state dwell takes an `and` condition",
                stateForGate.Kind == TriggerKind.StateIsFor && stateForGate.RequireName == "search" &&
                stateForGate.ExtraConditions.Count == 1);
            ProgramFile stateTiming = Parse("when state changes\n  print \"changed\"\nwhen state leaves chase\n  print \"left\"\nwhen state is search for 4 seconds\n  print \"held\"");
            Check("state timing triggers parse without a state modifier",
                stateTiming.Events.Count == 3 &&
                stateTiming.Events[0].RequiredState == "" &&
                TriggerClassifier.Classify(stateTiming.Events[0].Trigger).Kind == TriggerKind.StateChanges &&
                stateTiming.Events[1].RequiredState == "" &&
                TriggerClassifier.Classify(stateTiming.Events[1].Trigger).Kind == TriggerKind.StateLeaves &&
                stateTiming.Events[2].RequiredState == "" &&
                TriggerClassifier.Classify(stateTiming.Events[2].Trigger).Kind == TriggerKind.StateIsFor);
            Check("a state dwell without a number of seconds fails at load",
                ParseFails("when state is search for my Wait seconds\n  print \"x\""));
            ProgramFile stateLeafGate = Parse("when state leaves chase\n  print \"x\"");
            Check("a `state leaves` gate on a state the sheet never sets is reported unset",
                StateCheck.Unset(stateLeafGate).Exists(f => f.State == "chase"));
            Check("a dwell on a state the sheet never sets is reported unset",
                StateCheck.Unset(Parse("when state is search for 4 seconds\n  print \"x\""))
                    .Exists(f => f.State == "search"));
            Check("setting the state satisfies its leaves and dwell gates",
                StateCheck.Unset(Parse("when scene starts\n  set state chase\nwhen state leaves chase\n  print \"x\"\nwhen state is chase for 2 seconds\n  print \"y\"")).Count == 0);
            var timingSheet = new SheetInstance { CurrentState = "chase", PreviousState = "patrol", StateSince = 10 };
            var timingRuntime = new EventRuntime(new NullEventWorld()) { Time = 13.5 };
            var timingContext = new EventContext { Sheet = timingSheet, Runtime = timingRuntime, Me = null };
            Check("my old state reads the previous state", timingContext.ReadMy("old state").AsText() == "patrol");
            Check("my previous state is the same read", timingContext.ReadMy("previous state").AsText() == "patrol");
            Check("my state time reads seconds in the state",
                Math.Abs(timingContext.ReadMy("state time").AsNumber() - 3.5) < 1e-9);
            Check("my state time works in a condition",
                Conditions.Evaluate(Conditions.Parse(Cond("my state time is higher than 3")), timingContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("my state time is higher than 4")), timingContext));
            Check("my old state works in a condition",
                Conditions.Evaluate(Conditions.Parse(Cond("my old state is \"patrol\"")), timingContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("my old state is \"chase\"")), timingContext));
            var signalOldContext = new EventContext { Sheet = timingSheet, Runtime = timingRuntime, Me = null, StateBefore = "idle" };
            Check("a state-edge push carries its own old state",
                signalOldContext.ReadMy("old state").AsText() == "idle");
            timingSheet.StateSince = -1;
            Check("my state time is 0 before any state was set",
                timingContext.ReadMy("state time").AsNumber() == 0);
            timingSheet.PreviousState = "";
            Check("my old state reads default before any change",
                timingContext.ReadMy("old state").AsText() == "default");
            Check("state dwell fires once after the time is reached",
                EventRuntime.StateDwellFires("search", "search", 4, 4, false) &&
                !EventRuntime.StateDwellFires("search", "search", 3.9, 4, false) &&
                !EventRuntime.StateDwellFires("search", "search", 4, 4, true) &&
                !EventRuntime.StateDwellFires("patrol", "search", 5, 4, false) &&
                EventRuntime.StateDwellFires("SEARCH", "search", 5, 4, false));
            ProgramFile stateTimeSet = Parse("when scene starts\n  set my T to my state time");
            Check("my state time parses as a set value",
                stateTimeSet.Events.Count == 1 && stateTimeSet.Events[0].Body.Count == 1 &&
                stateTimeSet.Events[0].Body[0].Statement is SetNode stateTimeNode &&
                stateTimeNode.Target.Name == "T" && stateTimeNode.Value is VariableValue stateTimeValue &&
                stateTimeValue.Owner == "my" && stateTimeValue.Name == "state time");

            // ---- GTA2 gameplay trigger upgrade: dwell / sustained-condition triggers ----
            TriggerDescriptor staysNearTrigger = TriggerClassifier.Classify(Triggers("me stays near Player for 3 seconds"));
            Check("when me stays near <thing> for <n> seconds classifies",
                staysNearTrigger.Kind == TriggerKind.StaysNear && staysNearTrigger.RequireName == "Player" &&
                Math.Abs(staysNearTrigger.Seconds - 3) < 1e-9 && staysNearTrigger.Subject == "me" &&
                !staysNearTrigger.HasDistance);
            TriggerDescriptor staysNearBy = TriggerClassifier.Classify(Triggers("me stays near Safe House by 4 for 2.5 seconds"));
            Check("a near dwell keeps a multiword target and takes `by <dist>`",
                staysNearBy.Kind == TriggerKind.StaysNear && staysNearBy.RequireName == "Safe House" &&
                staysNearBy.HasDistance && Math.Abs(staysNearBy.Distance - 4) < 1e-9 &&
                Math.Abs(staysNearBy.Seconds - 2.5) < 1e-9);
            TriggerDescriptor staysNearVar = TriggerClassifier.Classify(Triggers("me stays near Player by my Reach for 2 seconds"));
            Check("a near dwell reads `by my <var>` live",
                staysNearVar.Kind == TriggerKind.StaysNear && staysNearVar.HasDistance &&
                staysNearVar.DistanceOwner == "my" && staysNearVar.DistanceName == "Reach");
            TriggerDescriptor staysAway = TriggerClassifier.Classify(Triggers("me stays away from Police by 12 for 10 seconds"));
            Check("when me stays away from <thing> by <dist> for <n> seconds classifies",
                staysAway.Kind == TriggerKind.StaysAwayFrom && staysAway.RequireName == "Police" &&
                staysAway.HasDistance && Math.Abs(staysAway.Distance - 12) < 1e-9 &&
                Math.Abs(staysAway.Seconds - 10) < 1e-9);
            TriggerDescriptor conditionDwell = TriggerClassifier.Classify(Triggers("WantedLevel is 0 for 10 seconds"));
            Check("when <condition> for <n> seconds classifies as a condition dwell",
                conditionDwell.Kind == TriggerKind.ConditionStays && Math.Abs(conditionDwell.Seconds - 10) < 1e-9 &&
                conditionDwell.DwellCondition != null && !Conditions.HasUnknown(conditionDwell.DwellCondition));
            TriggerDescriptor conditionStaysTrue = TriggerClassifier.Classify(Triggers("my Health is higher than 50 stays true for 4 seconds"));
            Check("a condition dwell accepts `stays true` too",
                conditionStaysTrue.Kind == TriggerKind.ConditionStays &&
                Math.Abs(conditionStaysTrue.Seconds - 4) < 1e-9 && conditionStaysTrue.DwellCondition != null);
            TriggerDescriptor conditionCompound = TriggerClassifier.Classify(Triggers("WantedLevel is 0 and AlarmRaised is false or my Score is higher than 5 stays true for 2 seconds"));
            Check("a condition dwell keeps `and`/`or` inside its condition",
                conditionCompound.Kind == TriggerKind.ConditionStays &&
                conditionCompound.DwellCondition != null &&
                conditionCompound.DwellCondition.Kind == ConditionKind.Group &&
                conditionCompound.ExtraConditions.Count == 0 &&
                Math.Abs(conditionCompound.Seconds - 2) < 1e-9);
            TriggerDescriptor dwellExtra = TriggerClassifier.Classify(Triggers("me stays near Player for 3 seconds and WantedLevel is 0"));
            Check("a near dwell still takes an `and` condition",
                dwellExtra.Kind == TriggerKind.StaysNear && dwellExtra.RequireName == "Player" &&
                dwellExtra.ExtraConditions.Count == 1);
            ProgramFile dwellFile = Parse("when me stays near Payphone by 3 for 5 seconds\n  print \"held\"\nwhen me stays away from Police by 12 for 10 seconds\n  print \"clear\"\nwhen WantedLevel is 0 for 10 seconds\n  print \"calm\"\nwhen my Health is higher than 50 stays true for 4 seconds\n  print \"healthy\"");
            Check("the three dwell forms parse without a state modifier",
                dwellFile.Events.Count == 4 &&
                TriggerClassifier.Classify(dwellFile.Events[0].Trigger).Kind == TriggerKind.StaysNear &&
                dwellFile.Events[0].RequiredState == "" &&
                TriggerClassifier.Classify(dwellFile.Events[1].Trigger).Kind == TriggerKind.StaysAwayFrom &&
                TriggerClassifier.Classify(dwellFile.Events[2].Trigger).Kind == TriggerKind.ConditionStays &&
                TriggerClassifier.Classify(dwellFile.Events[3].Trigger).Kind == TriggerKind.ConditionStays);
            Check("a dwell without a number of seconds fails at load",
                ParseFails("when me stays near Player for my Wait seconds\n  print \"x\"") &&
                ParseFails("when WantedLevel is 0 for five seconds\n  print \"x\"") &&
                ParseFails("when WantedLevel is 0 for 10\n  print \"x\""));
            Check("a dwell with an unknown condition fails at load",
                ParseFails("when blah blah frobnicate for 3 seconds\n  print \"x\"") &&
                ParseFails("when me is wearing a hat for 3 seconds\n  print \"x\""));
            Check("a dwell with a bad condition group fails at load",
                ParseFails("when (WantedLevel is 0 for 3 seconds\n  print \"x\"") &&
                ParseFails("when WantedLevel is 0 and for 3 seconds\n  print \"x\""));
            Check("a near dwell without a thing fails at load",
                ParseFails("when me stays near by 3 for 2 seconds\n  print \"x\""));
            var dwellRuntime = new EventRuntime(new NullEventWorld());
            var dwellSheet = new SheetInstance();
            dwellSheet.Variables.SetGlobal("WantedLevel", ValueBox.OfNumber(0));
            var dwellContext = new EventContext { Sheet = dwellSheet, Runtime = dwellRuntime, Me = null };
            Check("a dwell condition evaluates every tick",
                Conditions.Evaluate(conditionDwell.DwellCondition, dwellContext));
            dwellSheet.Variables.SetGlobal("WantedLevel", ValueBox.OfNumber(2));
            Check("a dwell condition turns false when the value changes",
                !Conditions.Evaluate(conditionDwell.DwellCondition, dwellContext));
            Check("dwell fires once after the hold time is reached",
                !EventRuntime.DwellFires(true, 10, 3, -1, false, out double dwellSince, out bool dwellFired) &&
                Math.Abs(dwellSince - 10) < 1e-9 && !dwellFired &&
                !EventRuntime.DwellFires(true, 12.9, 3, 10, false, out dwellSince, out dwellFired) &&
                !dwellFired &&
                EventRuntime.DwellFires(true, 13, 3, 10, false, out dwellSince, out dwellFired) &&
                Math.Abs(dwellSince - 10) < 1e-9 && dwellFired &&
                !EventRuntime.DwellFires(true, 20, 3, 10, true, out dwellSince, out dwellFired) &&
                dwellFired);
            Check("dwell re-arms when the condition turns false",
                !EventRuntime.DwellFires(false, 20, 3, 10, true, out double dwellReset, out bool resetFired) &&
                dwellReset < 0 && !resetFired &&
                !EventRuntime.DwellFires(true, 21, 3, dwellReset, false, out dwellSince, out dwellFired) &&
                Math.Abs(dwellSince - 21) < 1e-9 && !dwellFired &&
                EventRuntime.DwellFires(true, 24, 3, dwellSince, dwellFired, out _, out dwellFired) && dwellFired);
            Check("a zero-second dwell fires on the first holding poll",
                EventRuntime.DwellFires(true, 5, 0, -1, false, out _, out bool zeroFired) && zeroFired);

            // ---- GTA2 gameplay trigger upgrade: observer-side perception & sound source ----
            TriggerDescriptor seenByTrigger = TriggerClassifier.Classify(Triggers("me is seen by Police"));
            Check("when me is seen by <thing> classifies",
                seenByTrigger.Kind == TriggerKind.SeenBy && seenByTrigger.RequireName == "Police" &&
                seenByTrigger.Subject == "me");
            TriggerDescriptor seenByDist = TriggerClassifier.Classify(Triggers("me is seen by Police by 12"));
            Check("when me is seen by <thing> takes a distance",
                seenByDist.Kind == TriggerKind.SeenBy && seenByDist.RequireName == "Police" &&
                seenByDist.HasDistance && Math.Abs(seenByDist.Distance - 12) < 1e-9);
            TriggerDescriptor hearsFrom = TriggerClassifier.Classify(Triggers("me hears \"gunshot\" from Player1"));
            Check("when me hears <name> from <thing> classifies",
                hearsFrom.Kind == TriggerKind.MeHears && hearsFrom.RequireName == "gunshot" &&
                hearsFrom.RequireSource == "Player1" && !hearsFrom.HasDistance);
            TriggerDescriptor hearsFromDist = TriggerClassifier.Classify(Triggers("me hears \"gunshot\" from Player1 by 12"));
            Check("when me hears <name> from <thing> takes a distance",
                hearsFromDist.Kind == TriggerKind.MeHears && hearsFromDist.RequireSource == "Player1" &&
                hearsFromDist.HasDistance && Math.Abs(hearsFromDist.Distance - 12) < 1e-9);
            Check("when me makes noise classifies",
                TriggerClassifier.Classify(Triggers("me makes noise")).Kind == TriggerKind.MakesNoise);
            TriggerDescriptor inShadowTrigger = TriggerClassifier.Classify(Triggers("me is in shadow"));
            TriggerDescriptor inLightTrigger = TriggerClassifier.Classify(Triggers("me is in light"));
            Check("when me is in shadow / in light classify",
                inShadowTrigger.Kind == TriggerKind.InShadow && inLightTrigger.Kind == TriggerKind.InLight);
            ProgramFile perception = Parse("when me is seen by Police\n  print \"seen\"\nwhen me hears \"gunshot\" from Player1\n  print \"heard\"\nwhen me makes noise\n  print \"noise\"\nwhen me is in shadow\n  print \"dark\"\nwhen me is in light\n  print \"lit\"");
            Check("perception triggers parse without a state modifier",
                perception.Events.Count == 5 &&
                perception.Events[0].RequiredState == "" &&
                TriggerClassifier.Classify(perception.Events[0].Trigger).Kind == TriggerKind.SeenBy &&
                TriggerClassifier.Classify(perception.Events[1].Trigger).Kind == TriggerKind.MeHears &&
                TriggerClassifier.Classify(perception.Events[2].Trigger).Kind == TriggerKind.MakesNoise &&
                TriggerClassifier.Classify(perception.Events[3].Trigger).Kind == TriggerKind.InShadow &&
                TriggerClassifier.Classify(perception.Events[4].Trigger).Kind == TriggerKind.InLight);
            ConditionNode shadowCond = Conditions.Parse(Cond("me is in shadow"));
            ConditionNode lightCond = Conditions.Parse(Cond("me is in light"));
            ConditionNode notShadowCond = Conditions.Parse(Cond("me is not in shadow"));
            ConditionNode notLightCond = Conditions.Parse(Cond("me is not in light"));
            Check("me is in shadow / in light parse as conditions",
                shadowCond.Kind == ConditionKind.InShadow && !shadowCond.Negated &&
                lightCond.Kind == ConditionKind.InLight && !lightCond.Negated &&
                notShadowCond.Kind == ConditionKind.InShadow && notShadowCond.Negated &&
                notLightCond.Kind == ConditionKind.InLight && notLightCond.Negated);
            ProgramFile noiseSet = Parse("when scene starts\n  set my noise level to 2\nwhen me makes noise\n  print my noise level");
            Check("my noise level parses as a set value",
                noiseSet.Events.Count == 2 && noiseSet.Events[0].Body.Count == 1 &&
                noiseSet.Events[0].Body[0].Statement is SetNode noiseNode &&
                noiseNode.Target.Owner == "my" && noiseNode.Target.Name == "noise level");
            Check("my noise level reads 0 before it is set",
                new EventContext { Sheet = timingSheet, Runtime = timingRuntime, Me = null }
                    .ReadMy("noise level").AsNumber() == 0);
            EventRuntime.RecordSound("observe_shot", new Misty.Vector3(1, 0, 1), null, "Player1");
            object heardSource = null;
            Check("a sound is heard from its named source",
                EventRuntime.HeardNew(new SheetInstance(), "observe_shot", new Misty.Vector3(1, 0, 1), 5f,
                    "Player1", out heardSource) &&
                EventRuntime.HeardNew(new SheetInstance(), "observe_shot", new Misty.Vector3(1, 0, 1), 5f,
                    "player1", out heardSource));
            Check("a sound from another source is not heard from the named source",
                !EventRuntime.HeardNew(new SheetInstance(), "observe_shot", new Misty.Vector3(1, 0, 1), 5f,
                    "Police", out heardSource));
            Check("a sound without a source filter is heard as before",
                EventRuntime.HeardNew(new SheetInstance(), "observe_shot", new Misty.Vector3(1, 0, 1), 5f) &&
                !EventRuntime.HeardNew(new SheetInstance(), "observe_shot", new Misty.Vector3(9, 0, 9), 5f));

            // ---- GTA2 gameplay trigger upgrade, item 7: vehicle triggers & conditions ----
            TriggerDescriptor entersVehicle = TriggerClassifier.Classify(Triggers("me enters vehicle"));
            Check("when me enters vehicle classifies as any vehicle",
                entersVehicle.Kind == TriggerKind.EntersVehicle && entersVehicle.RequireName == "");
            TriggerDescriptor entersCar = TriggerClassifier.Classify(Triggers("me enters Car"));
            Check("when me enters <thing> names the vehicle",
                entersCar.Kind == TriggerKind.EntersVehicle && entersCar.RequireName == "Car");
            TriggerDescriptor exitsVehicle = TriggerClassifier.Classify(Triggers("me exits vehicle"));
            TriggerDescriptor exitsCar = TriggerClassifier.Classify(Triggers("me exits Car"));
            Check("when me exits vehicle / <thing> classify",
                exitsVehicle.Kind == TriggerKind.ExitsVehicle && exitsVehicle.RequireName == "" &&
                exitsCar.Kind == TriggerKind.ExitsVehicle && exitsCar.RequireName == "Car");
            Check("when my vehicle is destroyed classifies",
                TriggerClassifier.Classify(Triggers("my vehicle is destroyed")).Kind == TriggerKind.VehicleDestroyed);
            TriggerDescriptor driverIs = TriggerClassifier.Classify(Triggers("driver is Player1"));
            Check("when driver is <actor> classifies",
                driverIs.Kind == TriggerKind.DriverIs && driverIs.RequireName == "Player1");
            Check("when me lands is still the Lands edge, and me enters fog is still fog",
                TriggerClassifier.Classify(Triggers("me enters fog")).Kind == TriggerKind.EntersFog &&
                TriggerClassifier.Classify(Triggers("me lands")).Kind == TriggerKind.Lands);
            ProgramFile vehicleTriggers = Parse("when me enters vehicle\n  print \"in\"\nwhen me exits vehicle\n  print \"out\"\nwhen my vehicle is destroyed\n  print \"wreck\"\nwhen driver is Player1\n  print \"p1\"");
            Check("vehicle triggers parse without a state modifier",
                vehicleTriggers.Events.Count == 4 &&
                vehicleTriggers.Events[0].RequiredState == "" &&
                TriggerClassifier.Classify(vehicleTriggers.Events[0].Trigger).Kind == TriggerKind.EntersVehicle &&
                TriggerClassifier.Classify(vehicleTriggers.Events[1].Trigger).Kind == TriggerKind.ExitsVehicle &&
                TriggerClassifier.Classify(vehicleTriggers.Events[2].Trigger).Kind == TriggerKind.VehicleDestroyed &&
                TriggerClassifier.Classify(vehicleTriggers.Events[3].Trigger).Kind == TriggerKind.DriverIs);
            ConditionNode inVehicleCond = Conditions.Parse(Cond("me is in vehicle"));
            ConditionNode drivingCond = Conditions.Parse(Cond("me is driving"));
            ConditionNode notInVehicleCond = Conditions.Parse(Cond("me is not in vehicle"));
            Check("me is in vehicle / me is driving parse as conditions",
                inVehicleCond.Kind == ConditionKind.InVehicle && !inVehicleCond.Negated &&
                drivingCond.Kind == ConditionKind.Driving && !drivingCond.Negated &&
                notInVehicleCond.Kind == ConditionKind.InVehicle && notInVehicleCond.Negated);
            ConditionNode vehicleSpeedCond = Conditions.Parse(Cond("my vehicle speed is higher than 15"));
            Check("my vehicle speed compares like a number",
                vehicleSpeedCond.Target.Owner == "my" && vehicleSpeedCond.Target.Name == "vehicle speed");
            ConditionNode fuelCond = Conditions.Parse(Cond("my fuel is lower than 10"));
            Check("my fuel compares like a number",
                fuelCond.Target.Owner == "my" && fuelCond.Target.Name == "fuel");
            ActionSpec enterLine = Actions.Parse(Raw("enter Car"));
            ActionSpec exitLine = Actions.Parse(Raw("exit vehicle"));
            Check("enter <thing> and exit vehicle parse",
                enterLine.Verb == ActionVerb.EnterVehicle && enterLine.Thing == "Car" &&
                enterLine.Leftover == "" &&
                exitLine.Verb == ActionVerb.ExitVehicle && exitLine.Leftover == "" &&
                Actions.Parse(Raw("exit")).Verb == ActionVerb.ExitVehicle &&
                Actions.Parse(Raw("enter")).Verb == ActionVerb.Unknown);
            ProgramFile vehicleSheet = Parse("when me enters vehicle\n  enter Car\n  exit vehicle\nwhen scene starts\n  set my fuel to 40");
            Check("enter, exit and fuel lines parse in a sheet",
                vehicleSheet.Events.Count == 2 &&
                vehicleSheet.Events[0].Body.Count == 2 &&
                vehicleSheet.Events[1].Body.Count == 1);
            var vehicleRuntime = new CaptureRuntime();
            var driverObj = new object();
            var passengerObj = new object();
            var carObj = new object();
            Check("enter binds the first occupant as driver",
                vehicleRuntime.EnterVehicle(driverObj, carObj) &&
                vehicleRuntime.IsInVehicle(driverObj) && vehicleRuntime.IsDriving(driverObj) &&
                ReferenceEquals(vehicleRuntime.DriverOf(carObj), driverObj) &&
                vehicleRuntime.Pushes.Count == 1 &&
                vehicleRuntime.Pushes[0].Kind == TriggerKind.EntersVehicle &&
                ReferenceEquals(vehicleRuntime.Pushes[0].Other, carObj));
            Check("a second occupant is a passenger",
                vehicleRuntime.EnterVehicle(passengerObj, carObj) &&
                vehicleRuntime.IsInVehicle(passengerObj) && !vehicleRuntime.IsDriving(passengerObj) &&
                ReferenceEquals(vehicleRuntime.DriverOf(carObj), driverObj));
            Check("exiting the driver promotes the passenger",
                vehicleRuntime.ExitVehicle(driverObj) &&
                !vehicleRuntime.IsInVehicle(driverObj) &&
                ReferenceEquals(vehicleRuntime.DriverOf(carObj), passengerObj) &&
                vehicleRuntime.IsDriving(passengerObj) &&
                vehicleRuntime.Pushes[vehicleRuntime.Pushes.Count - 1].Kind == TriggerKind.ExitsVehicle);
            Check("exiting the last occupant clears the driver and a second exit is a no-op",
                vehicleRuntime.ExitVehicle(passengerObj) &&
                !vehicleRuntime.IsInVehicle(passengerObj) &&
                vehicleRuntime.DriverOf(carObj) == null &&
                !vehicleRuntime.ExitVehicle(passengerObj));
            Check("entering the same vehicle twice is not a second enter",
                vehicleRuntime.EnterVehicle(driverObj, carObj) &&
                !vehicleRuntime.EnterVehicle(driverObj, carObj) &&
                vehicleRuntime.IsDriving(driverObj));
            Check("entering a new vehicle leaves the old one first",
                vehicleRuntime.EnterVehicle(driverObj, passengerObj) &&
                ReferenceEquals(vehicleRuntime.VehicleOf(driverObj), passengerObj) &&
                vehicleRuntime.DriverOf(carObj) == null);
            var speedSheet = new SheetInstance { Vehicle = new VehicleState { Speed = 2.25, YawSpeed = -60.0 } };
            var speedContext = new EventContext { Sheet = speedSheet, Me = null };
            Check("my vehicle speed reads the vehicle state",
                Math.Abs(speedContext.ReadMy("vehicle speed").AsNumber() - 2.25) < 1e-9 &&
                new EventContext { Sheet = new SheetInstance() }.ReadMy("vehicle speed").AsNumber() == 0);
            Check("my fuel reads 100 before it is set",
                new EventContext { Sheet = new SheetInstance(), Me = null }.ReadMy("fuel").AsNumber() == 100);
            ProgramFile speedSet = Parse("when scene starts\n  set my SpeedNow to my vehicle speed\n  set my fuel to 40");
            Check("my vehicle speed parses as a value",
                speedSet.Events.Count == 1 && speedSet.Events[0].Body.Count == 2 &&
                speedSet.Events[0].Body[0].Statement is SetNode speedNode &&
                speedNode.Value is VariableValue speedValue && speedValue.Name == "vehicle speed" &&
                speedSet.Events[0].Body[1].Statement is SetNode fuelNode &&
                fuelNode.Target.Name == "fuel");

            // ---- GTA2 §7 Part A: `respray me` ----
            ActionSpec resprayLine = Actions.Parse(Raw("respray me"));
            ActionSpec resprayNamed = Actions.Parse(Raw("respray Car"));
            Check("respray me / respray <thing> parse",
                resprayLine.Verb == ActionVerb.Respray && resprayLine.Thing == "me" && resprayLine.Leftover == "" &&
                resprayNamed.Verb == ActionVerb.Respray && resprayNamed.Thing == "Car" &&
                Actions.Parse(Raw("respray")).Verb == ActionVerb.Unknown);
            ProgramFile respraySheetProgram = Parse("when scene starts\n  respray me");
            Check("respray me parses in a sheet",
                respraySheetProgram.Events.Count == 1 && respraySheetProgram.Events[0].Body.Count == 1);
            var resprayRuntime = new CaptureRuntime();
            var resprayActor = new object();
            var resprayCar = new object();
            resprayRuntime.Variables.SetLocal(resprayCar, "Health", ValueBox.OfNumber(10));
            resprayRuntime.Variables.SetLocal(resprayCar, "MaxHealth", ValueBox.OfNumber(100));
            resprayRuntime.Variables.SetLocal(resprayActor, "Health", ValueBox.OfNumber(5));
            resprayRuntime.Variables.SetLocal(resprayActor, "MaxHealth", ValueBox.OfNumber(50));
            resprayRuntime.Variables.SetGlobal("WantedLevel", ValueBox.OfNumber(4));
            resprayRuntime.EnterVehicle(resprayActor, resprayCar);
            Check("respray restores actor and vehicle health and clears WantedLevel",
                resprayRuntime.Respray(resprayActor, null) &&
                HealthManager.Read(resprayRuntime.Variables, resprayCar, HealthManager.Health) == 100 &&
                HealthManager.Read(resprayRuntime.Variables, resprayActor, HealthManager.Health) == 50 &&
                resprayRuntime.Variables.GetGlobal("WantedLevel").AsNumber() == 0);
            var respraySheet = new SheetInstance { Vehicle = new VehicleState { Speed = 5, YawSpeed = 30 } };
            Check("respray stops the vehicle",
                resprayRuntime.Respray(resprayCar, respraySheet) &&
                respraySheet.Vehicle.Speed == 0 && respraySheet.Vehicle.YawSpeed == 0);
            Check("respray on an actor with no health does nothing",
                !resprayRuntime.Respray(new object(), null));

            // ---- GTA2 §7 Part B: vehicle health and wrecks ----
            var wreckRuntime = new CaptureRuntime();
            var wreckDriver = new object();
            var wreckPassenger = new object();
            var wreckCar = new object();
            wreckRuntime.Variables.SetLocal(wreckCar, "Health", ValueBox.OfNumber(0));
            wreckRuntime.Variables.SetLocal(wreckCar, "MaxHealth", ValueBox.OfNumber(100));
            wreckRuntime.EnterVehicle(wreckDriver, wreckCar);
            wreckRuntime.EnterVehicle(wreckPassenger, wreckCar);
            Check("wreck marks the vehicle and drops every occupant with exit pushes",
                wreckRuntime.Wreck(wreckCar) && wreckRuntime.IsWrecked(wreckCar) &&
                !wreckRuntime.IsInVehicle(wreckDriver) && !wreckRuntime.IsInVehicle(wreckPassenger) &&
                wreckRuntime.DriverOf(wreckCar) == null &&
                wreckRuntime.Pushes[wreckRuntime.Pushes.Count - 1].Kind == TriggerKind.ExitsVehicle);
            Check("a second wreck of the same vehicle is a no-op", !wreckRuntime.Wreck(wreckCar));
            Check("a wreck cannot be entered",
                !wreckRuntime.EnterVehicle(wreckDriver, wreckCar) &&
                !wreckRuntime.IsInVehicle(wreckDriver));
            wreckRuntime.Variables.SetLocal(wreckCar, "Health", ValueBox.OfNumber(30));
            Check("respray clears the wreck and restores health",
                wreckRuntime.Respray(wreckCar, null) && !wreckRuntime.IsWrecked(wreckCar) &&
                HealthManager.Read(wreckRuntime.Variables, wreckCar, HealthManager.Health) == 100);
            Check("a vehicle that is not wrecked reads false", !wreckRuntime.IsWrecked(new object()));
            var vhRuntime = new CaptureRuntime();
            var vhActor = new object();
            var vhCar = new object();
            vhRuntime.Variables.SetLocal(vhCar, "Health", ValueBox.OfNumber(37));
            vhRuntime.Variables.SetLocal(vhCar, "MaxHealth", ValueBox.OfNumber(90));
            vhRuntime.EnterVehicle(vhActor, vhCar);
            var vhSheet = new SheetInstance { Vehicle = new VehicleState() };
            Check("my vehicle health / max health read the bound vehicle stats",
                vhRuntime.VehicleStatOf(vhActor, null, HealthManager.Health) == 37 &&
                vhRuntime.VehicleStatOf(vhActor, null, HealthManager.MaxHealth) == 90 &&
                vhRuntime.VehicleStatOf(vhCar, vhSheet, HealthManager.Health) == 37 &&
                vhRuntime.VehicleStatOf(new object(), null, HealthManager.Health) == 0);
            ProgramFile vehicleHealthRead = Parse("when scene starts\n  set my VH to my vehicle health\n  set my VMH to my vehicle max health");
            Check("my vehicle health / max health parse as values",
                vehicleHealthRead.Events.Count == 1 && vehicleHealthRead.Events[0].Body.Count == 2 &&
                vehicleHealthRead.Events[0].Body[0].Statement is SetNode vhSet &&
                vhSet.Value is VariableValue vhValue && vhValue.Name == "vehicle health" &&
                vehicleHealthRead.Events[0].Body[1].Statement is SetNode vmhSet &&
                vmhSet.Value is VariableValue vmhValue && vmhValue.Name == "vehicle max health");
            ConditionNode vehicleHealthCond = Conditions.Parse(Cond("my vehicle health is lower than 20"));
            Check("my vehicle health compares like a number",
                vehicleHealthCond.Target.Owner == "my" && vehicleHealthCond.Target.Name == "vehicle health");

            // ---- GTA2 §7 Part D: seat placement ----
            Check("driver seat is the vehicle centre",
                VehicleSeats.Offset(true, -1) == new Misty.Vector3(0f, 0f, 0f) &&
                VehicleSeats.Offset(true, 3) == new Misty.Vector3(0f, 0f, 0f));
            Check("passenger seats go left, right, then the back row",
                VehicleSeats.Offset(false, 0) == new Misty.Vector3(-0.8f, 0f, 0f) &&
                VehicleSeats.Offset(false, 1) == new Misty.Vector3(0.8f, 0f, 0f) &&
                VehicleSeats.Offset(false, 2) == new Misty.Vector3(-0.8f, 0f, -0.9f));
            Check("exit point is 1.2 m to the vehicle's right",
                VehicleSeats.ExitOffset() == new Misty.Vector3(1.2f, 0f, 0f));

            // ---- GTA2 §7 Part F: `set my control "vehicle"` ----
            ProgramFile controlSheet = Parse("when scene starts\n  set my control \"vehicle\"\n  set my control \"normal\"\n  set my control to \"vehicle\"");
            Check("set my control vehicle / normal parse",
                controlSheet.Events.Count == 1 && controlSheet.Events[0].Body.Count == 3 &&
                controlSheet.Events[0].Body[0].Statement is SetControlModeNode controlVehicle &&
                controlVehicle.Mode == "vehicle" &&
                controlSheet.Events[0].Body[1].Statement is SetControlModeNode controlNormal &&
                controlNormal.Mode == "normal" &&
                controlSheet.Events[0].Body[2].Statement is SetControlModeNode controlTo &&
                controlTo.Mode == "vehicle");
            Check("an unknown control name is a load error",
                ParseFails("when scene starts\n  set my control \"walk\"") &&
                ParseFails("when scene starts\n  set my control"));
            Check("set my control group to 1 still parses",
                !ParseFails("when scene starts\n  set my control group to 1"));
            var controlRuntime = new CaptureRuntime();
            var controlActor = new object();
            var controlCar = new object();
            controlRuntime.EnterVehicle(controlActor, controlCar);
            controlRuntime.SetControl(controlActor, "vehicle");
            Check("set my control vehicle reads back",
                controlRuntime.ControlsVehicle(controlActor) &&
                controlRuntime.ControlOf(controlActor) == "vehicle");
            Check("exiting the vehicle puts control back to normal",
                controlRuntime.ExitVehicle(controlActor) &&
                controlRuntime.ControlOf(controlActor) == "normal" &&
                !controlRuntime.ControlsVehicle(controlActor));
            controlRuntime.EnterVehicle(controlActor, controlCar);
            controlRuntime.SetControl(controlActor, "vehicle");
            Check("a wreck puts control back to normal",
                controlRuntime.Wreck(controlCar) && controlRuntime.ControlOf(controlActor) == "normal");
            var controlOwn = new SheetInstance();
            var controlVehicleSheet = new SheetInstance();
            Check("control normal drives the own sheet, vehicle drives the bound vehicle's sheet",
                ReferenceEquals(VehicleControlRule.DriveSheet("normal", true, controlOwn, controlVehicleSheet), controlOwn) &&
                ReferenceEquals(VehicleControlRule.DriveSheet("vehicle", true, controlOwn, controlVehicleSheet), controlVehicleSheet) &&
                VehicleControlRule.DriveSheet("vehicle", false, controlOwn, controlVehicleSheet) == null &&
                VehicleControlRule.Normalize(" VEHICLE ") == "vehicle" &&
                VehicleControlRule.Normalize("bogus") == "normal");

            // ---- GTA2 §7 Part G: VehicleController physics helpers ----
            Check("vehicle tuning order: line value, then component, then default",
                VehiclePhysics.Tuning(7, 9, 3) == 7 &&
                VehiclePhysics.Tuning(0, 9, 3) == 9 &&
                VehiclePhysics.Tuning(0, 0, 3) == 3 &&
                VehiclePhysics.Tuning(-1, 0, 3) == 3 &&
                VehiclePhysics.Tuning(double.NaN, 4, 3) == 4);
            Misty.Vector3 physicsVelocity = VehiclePhysics.Velocity(new Misty.Vector3(0f, 0f, 1f), 4.5, 1.5);
            Check("vehicle velocity goes along forward and keeps the body's Y",
                Math.Abs(physicsVelocity.x) < 1e-6f &&
                Math.Abs(physicsVelocity.y - 1.5f) < 1e-6f &&
                Math.Abs(physicsVelocity.z - 4.5f) < 1e-6f);
            Misty.Quaternion physicsYaw = VehiclePhysics.Yaw(Misty.Quaternion.identity, 90.0);
            Check("vehicle yaw turns a quarter turn about Y",
                Math.Abs(physicsYaw.x) < 1e-5f &&
                Math.Abs(physicsYaw.y - 0.70710678f) < 1e-4f &&
                Math.Abs(physicsYaw.z) < 1e-5f &&
                Math.Abs(physicsYaw.w - 0.70710678f) < 1e-4f);

            // ---- 62c: `particle "<name>" is playing` (a state, not the `ends` edge) ----
            ConditionNode particleOn = Conditions.Parse(Cond("particle \"smoke\" is playing"));
            Check("particle \"smoke\" is playing names the system",
                particleOn.Kind == ConditionKind.ParticlePlaying && particleOn.Thing == "smoke" &&
                !particleOn.Negated);
            ConditionNode particleOff = Conditions.Parse(Cond("particle \"smoke\" is not playing"));
            Check("particle \"smoke\" is not playing negates",
                particleOff.Kind == ConditionKind.ParticlePlaying && particleOff.Thing == "smoke" &&
                particleOff.Negated);
            Check("a bare `smoke is playing` is not the particle test",
                Conditions.Parse(Cond("smoke is playing")).Kind != ConditionKind.ParticlePlaying);
            var noRuntime = new EventContext { Sheet = null, Me = null };
            Check("with no runtime a particle is not playing",
                !Conditions.Evaluate(particleOn, noRuntime));
            Check("with no runtime `is not playing` reads true",
                Conditions.Evaluate(particleOff, noRuntime));

            // ---- 62c: the production and construction state reads ----
            ConditionNode underBuild = Conditions.Parse(Cond("Barracks is under construction"));
            Check("<building> is under construction names the building",
                underBuild.Kind == ConditionKind.UnderConstruction &&
                underBuild.Subject == "Barracks" && !underBuild.Negated);
            Check("me is under construction reads the actor",
                Conditions.Parse(Cond("me is under construction")).Subject == "me");
            Check("is not under construction negates",
                Conditions.Parse(Cond("Barracks is not under construction")).Negated);
            Check("Barracks is idle parses as the production read",
                Conditions.Parse(Cond("Barracks is idle")).Kind == ConditionKind.ProductionIdle);
            Check("me is idle reads the actor",
                Conditions.Parse(Cond("me is idle")).Subject == "me");
            Check("me is producing parses",
                Conditions.Parse(Cond("me is producing")).Kind == ConditionKind.ProductionProducing);
            Check("me has build queue parses",
                Conditions.Parse(Cond("me has build queue")).Kind == ConditionKind.HasBuildQueue);
            Check("me has no build queue negates",
                Conditions.Parse(Cond("me has no build queue")).Negated);
            Check("my state is idle stays a variable comparison",
                Conditions.Parse(Cond("my state is idle")).Kind != ConditionKind.ProductionIdle);

            // The evaluation half asks the managers the condition reads. An actor here is a plain
            // object: the engine's own Object.Equals calls into native code with an id, so a
            // fabricated GameObject would fault, and the maps are keyed by the actor object.
            var stateRuntime = new EventRuntime(new NullEventWorld());
            var stateActor = new object();
            Check("a building that never trained is idle", stateRuntime.Production.IsIdle(stateActor));
            Check("a building that never trained has no build queue",
                !stateRuntime.Production.HasQueue(stateActor));
            Check("an unplaced building is not under construction",
                !stateRuntime.Construction.IsUnderConstruction(stateActor));
            stateRuntime.Construction.SetProgress(null, stateActor, 40);
            Check("progress below complete reads under construction",
                stateRuntime.Construction.IsUnderConstruction(stateActor));
            stateRuntime.Construction.SetProgress(null, stateActor, 100);
            Check("a finished building is no longer under construction",
                !stateRuntime.Construction.IsUnderConstruction(stateActor));
            Check("with no runtime the construction read is false",
                !Conditions.Evaluate(Conditions.Parse(Cond("me is under construction")), noRuntime));

            // ---- 62c: the player conditions ----
            ConditionNode playerThere = Conditions.Parse(Cond("player 2 exists"));
            Check("player 2 exists names the slot",
                playerThere.Kind == ConditionKind.PlayerExists && playerThere.PlayerId == 2 &&
                !playerThere.Negated);
            ConditionNode playerGone = Conditions.Parse(Cond("player 2 does not exist"));
            Check("player 2 does not exist negates",
                playerGone.Kind == ConditionKind.PlayerExists && playerGone.PlayerId == 2 &&
                playerGone.Negated);
            ConditionNode playerTag = Conditions.Parse(Cond("player 1 has tag \"Player\""));
            Check("player 1 has tag \"Player\" names the slot and the tag",
                playerTag.Kind == ConditionKind.PlayerHasTag && playerTag.PlayerId == 1 &&
                playerTag.Tag == "Player" && !playerTag.Negated);
            Check("player 1 has no tag \"Player\" negates",
                Conditions.Parse(Cond("player 1 has no tag \"Player\"")).Negated);
            Check("all players dead parses",
                Conditions.Parse(Cond("all players dead")).Kind == ConditionKind.AllPlayersDead);
            // No scene here, so no slot has joined: that must not read as "all dead".
            Check("a world with no joined player is not all dead", !EventRuntime.AllJoinedPlayersDead());
            Check("with an empty scene player 2 does not exist",
                !Conditions.Evaluate(playerThere, noRuntime));
            Check("`player 2 does not exist` reads true there",
                Conditions.Evaluate(playerGone, noRuntime));
            Check("a slot with no body has no tag",
                !Conditions.Evaluate(playerTag, noRuntime));

            // ---- 62c: `my type is <name>` and `me is melee` / `me is ranged` ----
            ConditionNode myType = Conditions.Parse(Cond("my type is Zombie"));
            Check("my type is Zombie names the type",
                myType.Kind == ConditionKind.MyTypeIs && myType.Thing == "Zombie" && !myType.Negated);
            Check("my type is not Zombie negates",
                Conditions.Parse(Cond("my type is not Zombie")).Kind == ConditionKind.MyTypeIs &&
                Conditions.Parse(Cond("my type is not Zombie")).Negated);
            Check("my type is \"Zombie\" reads the string",
                Conditions.Parse(Cond("my type is \"Zombie\"")).Kind == ConditionKind.MyTypeIs &&
                Conditions.Parse(Cond("my type is \"Zombie\"")).Thing == "Zombie");
            Check("my type is higher than 3 stays a comparison",
                Conditions.Parse(Cond("my type is higher than 3")).Kind != ConditionKind.MyTypeIs);

            var typeVars = new EventVariables();
            var typedActor = new object();
            Check("a sheet with no type reads no type", EnemyTypes.TypeOf(typeVars, typedActor) == "");
            Check("with no type `my type is Zombie` is false",
                !Conditions.Evaluate(Conditions.Parse(Cond("my type is Zombie")), noRuntime));
            Check("with no type `my type is not Zombie` is true",
                Conditions.Evaluate(Conditions.Parse(Cond("my type is not Zombie")), noRuntime));
            typeVars.SetLocal(typedActor, "Type", ValueBox.OfText("Zombie"));
            Check("the type `enemy type` wrote reads back",
                EnemyTypes.TypeOf(typeVars, typedActor) == "Zombie");
            typeVars.RemoveLocal(typedActor, "Type");
            typeVars.SetLocal(typedActor, "type", ValueBox.OfText("Turret"));
            Check("a sheet's own `my type` write reads back too",
                EnemyTypes.TypeOf(typeVars, typedActor) == "Turret");
            Check("a bare type lookup without an actor is empty", EnemyTypes.TypeOf(typeVars, null) == "");

            ConditionNode meleeCond = Conditions.Parse(Cond("me is melee"));
            Check("me is melee parses",
                meleeCond.Kind == ConditionKind.AttackTypeIs && meleeCond.Thing == "melee" &&
                !meleeCond.Negated);
            Check("me is not ranged negates",
                Conditions.Parse(Cond("me is not ranged")).Kind == ConditionKind.AttackTypeIs &&
                Conditions.Parse(Cond("me is not ranged")).Negated);
            // No actor, so no `my attack type` is written: melee is the default, as in the range rule.
            var bareContext = new EventContext { Sheet = new SheetInstance(), Me = null };
            Check("a unit with no attack type is melee",
                Conditions.Evaluate(meleeCond, bareContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("me is ranged")), bareContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("me is not ranged")), bareContext));

            // ---- 62c: the five UI widget conditions ----
            ConditionNode textIs = Conditions.Parse(Cond("text of NameBox is \"Player\""));
            Check("text of NameBox is \"Player\" parses",
                textIs.Kind == ConditionKind.TextIs && textIs.Thing == "NameBox" && !textIs.Negated);
            Check("text of ... is not negates",
                Conditions.Parse(Cond("text of NameBox is not \"Player\"")).Kind == ConditionKind.TextIs &&
                Conditions.Parse(Cond("text of NameBox is not \"Player\"")).Negated);
            ConditionNode progressIs = Conditions.Parse(Cond("progress of HealthBar is 1"));
            Check("progress of HealthBar is 1 parses",
                progressIs.Kind == ConditionKind.ProgressIs && progressIs.Thing == "HealthBar" &&
                !progressIs.Negated);
            ConditionNode sliderIs = Conditions.Parse(Cond("slider HealthBar is 50"));
            Check("slider HealthBar is 50 parses",
                sliderIs.Kind == ConditionKind.SliderIs && sliderIs.Thing == "HealthBar" &&
                !sliderIs.Negated);
            ConditionNode disabled = Conditions.Parse(Cond("RestartButton is disabled"));
            Check("RestartButton is disabled parses",
                disabled.Kind == ConditionKind.ButtonDisabled && disabled.Thing == "RestartButton" &&
                !disabled.Negated);
            Check("RestartButton is not disabled negates",
                Conditions.Parse(Cond("RestartButton is not disabled")).Negated);
            ConditionNode focusCond = Conditions.Parse(Cond("NameBox is focused"));
            Check("NameBox is focused parses",
                focusCond.Kind == ConditionKind.Focused && focusCond.Thing == "NameBox" &&
                !focusCond.Negated);
            Check("NameBox is not focused negates",
                Conditions.Parse(Cond("NameBox is not focused")).Negated);
            Check("text of ... is higher than 3 is not the text read",
                Conditions.Parse(Cond("text of NameBox is higher than 3")).Kind != ConditionKind.TextIs);
            // No scene here: no label, field, image, slider or Event System.
            Check("with no scene the text read is false", !Conditions.Evaluate(textIs, noRuntime));
            Check("with no scene the text read negates",
                Conditions.Evaluate(Conditions.Parse(Cond("text of NameBox is not \"Player\"")), noRuntime));
            Check("with no scene the progress read is false",
                !Conditions.Evaluate(progressIs, noRuntime));
            Check("with no scene the slider read is false", !Conditions.Evaluate(sliderIs, noRuntime));
            Check("with no scene a missing Button reads disabled",
                Conditions.Evaluate(disabled, noRuntime));
            Check("with no scene nothing holds focus", !Conditions.Evaluate(focusCond, noRuntime));

            // ---- 62c: `<thing> is pressed` / `is released` and the per-button down state ----
            ConditionNode pressCond = Conditions.Parse(Cond("RestartButton is pressed"));
            Check("RestartButton is pressed parses",
                pressCond.Kind == ConditionKind.ButtonPressed && pressCond.Thing == "RestartButton" &&
                !pressCond.Negated);
            ConditionNode releaseCond = Conditions.Parse(Cond("RestartButton is released"));
            Check("RestartButton is released parses",
                releaseCond.Kind == ConditionKind.ButtonReleased && releaseCond.Thing == "RestartButton" &&
                !releaseCond.Negated);
            Check("is not pressed / is not released negate",
                Conditions.Parse(Cond("RestartButton is not pressed")).Negated &&
                Conditions.Parse(Cond("RestartButton is not released")).Negated);
            Check("a key stays the key read",
                Conditions.Parse(Cond("E is pressed")).Kind == ConditionKind.KeyPressed);
            Check("with no scene a button is not pressed", !Conditions.Evaluate(pressCond, noRuntime));
            Check("with no scene a button is not released", !Conditions.Evaluate(releaseCond, noRuntime));
            Check("with no scene `is not pressed` reads true",
                Conditions.Evaluate(Conditions.Parse(Cond("RestartButton is not pressed")), noRuntime));

            var presses = new ButtonPressState();
            var buttonKey = new object();
            Check("a button with no click is neither pressed nor released",
                !presses.IsPressed(buttonKey, 3) && !presses.IsReleased(buttonKey, 3));
            presses.MarkDown(buttonKey, 3);
            Check("the click frame is pressed", presses.IsPressed(buttonKey, 3));
            Check("the click frame is not released", !presses.IsReleased(buttonKey, 3));
            Check("the next frame is released, not pressed",
                !presses.IsPressed(buttonKey, 4) && presses.IsReleased(buttonKey, 4));
            presses.MarkDown(buttonKey, 7);
            Check("a later click moves the down state",
                presses.IsPressed(buttonKey, 7) && !presses.IsReleased(buttonKey, 7) &&
                presses.IsReleased(buttonKey, 8));
            Check("a gap still releases on the next frame only", !presses.IsReleased(buttonKey, 9));
            Check("an unknown button and a null key are quiet",
                !presses.IsPressed(new object(), 7) && !presses.IsPressed(null, 7) &&
                !presses.IsReleased(null, 8));
            presses.Clear();
            Check("clear forgets the down state", !presses.IsPressed(buttonKey, 7));
        }

        // ---- Selection boxes (62f, Flax Runtime/SelectionBoxes.cs) ----
        {
            var unitBox = new BoxSelectCandidate
            {
                Actor = new object(), X = 100, Y = 100, Selectable = true, Friendly = true, OnScreen = true,
            };
            Check("a unitBox at the minimum size keeps it",
                SelectionBoxes.TryBox(unitBox, 800, 600, SelectionBoxes.MinimumSize, out BoxScreenRect small) &&
                Math.Abs(small.Width - SelectionBoxes.MinimumSize) < 0.001 &&
                Math.Abs(small.MinX - (100 - SelectionBoxes.MinimumSize / 2)) < 0.001);
            Check("a unitBox is centred on its projected point",
                Math.Abs(small.MinY - (100 - SelectionBoxes.MinimumSize / 2)) < 0.001);

            var buildingCandidate = new BoxSelectCandidate
            {
                Actor = new object(), X = 400, Y = 300, Selectable = true, Friendly = true, OnScreen = true,
                Building = true,
            };
            buildingCandidate.AddCorner(380, 260);
            buildingCandidate.AddCorner(420, 340);
            Check("a building is its bounds plus the margin",
                SelectionBoxes.TryBox(buildingCandidate, 800, 600, SelectionBoxes.MinimumSize, out BoxScreenRect frame) &&
                Math.Abs(frame.MinX - (380 - SelectionBoxes.Margin)) < 0.001 &&
                Math.Abs(frame.MaxY - (340 + SelectionBoxes.Margin)) < 0.001);

            var edge = new BoxSelectCandidate
            {
                Actor = new object(), X = 799, Y = 5, Selectable = true, Friendly = true, OnScreen = true,
            };
            Check("a box at the edge is slid inside the viewport",
                SelectionBoxes.TryBox(edge, 800, 600, 18, out BoxScreenRect slid) &&
                slid.MaxX <= 800.0001 && slid.MinY >= -0.0001);

            var enemy = new BoxSelectCandidate { Actor = new object(), Friendly = false, Selectable = true, OnScreen = true };
            var hidden = new BoxSelectCandidate { Actor = new object(), Friendly = true, Selectable = true, OnScreen = false };
            var locked = new BoxSelectCandidate { Actor = new object(), Friendly = true, Selectable = false, OnScreen = true };
            Check("an enemy, an off-screen actor and an unselectable one get no box",
                !SelectionBoxes.TryBox(enemy, 800, 600, 18, out _) &&
                !SelectionBoxes.TryBox(hidden, 800, 600, 18, out _) &&
                !SelectionBoxes.TryBox(locked, 800, 600, 18, out _) &&
                !SelectionBoxes.TryBox(null, 800, 600, 18, out _));
            Check("a viewport with no size draws nothing",
                !SelectionBoxes.TryBox(unitBox, 0, 600, 18, out _));
            Check("an oversized box shrinks to the viewport",
                SelectionBoxes.Clamp(new BoxScreenRect { MinX = -50, MinY = -50, MaxX = 900, MaxY = 700 }, 800, 600)
                    .Width == 800 &&
                SelectionBoxes.Clamp(new BoxScreenRect { MinX = -50, MinY = -50, MaxX = 900, MaxY = 700 }, 800, 600)
                    .Height == 600);

            var bars = new List<BoxScreenRect>();
            SelectionBoxes.Bars(new BoxScreenRect { MinX = 10, MinY = 20, MaxX = 60, MaxY = 70 }, 2, bars);
            Check("a box is four bars", bars.Count == 4);
            Check("the top and bottom bars span the full width",
                bars[0].MinX == 10 && bars[0].MaxX == 60 && bars[0].MinY == 20 && Math.Abs(bars[0].Height - 2) < 0.001 &&
                bars[1].MinY == 68 && bars[1].MaxY == 70);
            Check("the side bars span the full height",
                bars[2].MinY == 20 && bars[2].MaxY == 70 && bars[2].MaxX == 12 &&
                bars[3].MinX == 58 && bars[3].MaxX == 60);
            var tiny = new List<BoxScreenRect>();
            SelectionBoxes.Bars(new BoxScreenRect { MinX = 0, MinY = 0, MaxX = 4, MaxY = 3 }, 5, tiny);
            Check("a bar thicker than the box is clamped to it",
                tiny.Count == 4 && tiny[0].Height <= 3.0001 && tiny[2].Width <= 4.0001);
            var none = new List<BoxScreenRect>();
            SelectionBoxes.Bars(new BoxScreenRect { MinX = 5, MinY = 5, MaxX = 5, MaxY = 5 }, 1, none);
            Check("an empty box draws nothing", none.Count == 0);

            Check("the overlay depth is twice the near clip plane",
                SelectionBoxes.OverlayDepth(0.3) == 0.6 && SelectionBoxes.OverlayDepth(5.0) == 10.0);
            Check("the overlay depth is always past the near plane",
                SelectionBoxes.OverlayDepth(5.0) > 5.0 && SelectionBoxes.OverlayDepth(0.01) > 0.01 &&
                SelectionBoxes.OverlayDepth(100.0) > 100.0);
            Check("a camera with no usable near plane gets the fallback depth",
                SelectionBoxes.OverlayDepth(0) == SelectionBoxes.DefaultOverlayDepth &&
                SelectionBoxes.OverlayDepth(-2) == SelectionBoxes.DefaultOverlayDepth &&
                SelectionBoxes.OverlayDepth(double.NaN) == SelectionBoxes.DefaultOverlayDepth);

            double wpp = SelectionBoxes.WorldPerPixel(1.0, 60.0, 1080.0);
            Check("one pixel at 1 m with a 60 degree view is about 1.07 mm",
                Math.Abs(wpp - 0.0010695) < 0.0001);
            Check("the whole view height at 1 m is 2*tan(30)",
                Math.Abs(wpp * 1080.0 - 2.0 * Math.Tan(Math.PI / 6.0)) < 0.00001);
            Check("a zero distance or height has no scale",
                SelectionBoxes.WorldPerPixel(0, 60, 1080) == 0 && SelectionBoxes.WorldPerPixel(1, 60, 0) == 0);
        }

        // ---- UI hit test and tooltip targets (62f, Flax Runtime/UiHitTest.cs and UiTooltipTargets.cs) ----
        {
            var panel = new List<UiRect> { new UiRect(0, 0, 100, 100), new UiRect(10, 10, 50, 50) };
            Check("a point inside the control and its clips is clickable",
                UiHitTest.IsClickablePoint(new UiRect(0, 0, 100, 100), panel, 20, 20));
            Check("a point clipped out by a parent is not clickable",
                !UiHitTest.IsClickablePoint(new UiRect(0, 0, 100, 100), panel, 70, 30));
            Check("a point outside the control is not clickable",
                !UiHitTest.IsClickablePoint(new UiRect(0, 0, 10, 10), panel, 20, 20));
            Check("a collapsed rectangle holds nothing",
                !new UiRect(0, 0, 0, 50).Contains(0, 10) && !new UiRect(0, 0, -5, 50).Contains(-1, 10));
            Check("an empty clip list changes nothing",
                UiHitTest.IsClickablePoint(new UiRect(0, 0, 10, 10), null, 5, 5));

            var tree = new Dictionary<string, List<string>>
            {
                { "root", new List<string> { "a", "b" } },
                { "a", new List<string> { "a1" } },
                { "b", new List<string>() },
                { "a1", new List<string>() },
            };
            List<string> targets = UiTooltipTargets.Collect("root", name => tree[name]);
            Check("tooltip targets walk the whole subtree, parents first",
                targets.Count == 4 && targets[0] == "root" && targets[1] == "a" &&
                targets[2] == "a1" && targets[3] == "b");
            Check("a null root has no targets and a leaf is its own target",
                UiTooltipTargets.Collect<string>(null, null).Count == 0 &&
                UiTooltipTargets.Collect("leaf", null).Count == 1);
        }

        // ---- Levels and AttackTypes (62f ports) ----
        {
            var levelWords = new List<Token>
            {
                new Token { Type = TokenType.Word, Text = "kills" },
                new Token { Type = TokenType.Word, Text = "Zombie" },
            };
            Check("`kills Zombie` reads a level statistic and uses two words",
                Levels.TryReadStatName(levelWords, 0, out string killStat, out int killUsed) &&
                killStat == "Kills Zombie" && killUsed == 2);
            levelWords[1].Text = "total";
            Check("`kills total` is the total statistic",
                Levels.TryReadStatName(levelWords, 0, out string totalStat, out _) && totalStat == "Kills Total");
            var levelWords2 = new List<Token>
            {
                new Token { Type = TokenType.Word, Text = "level" },
                new Token { Type = TokenType.Word, Text = "number" },
            };
            Check("`level number` and `level name` read their statistics",
                Levels.TryReadStatName(levelWords2, 0, out string numberStat, out _) && numberStat == "LevelNumber");
            levelWords2[1].Text = "name";
            Check("`level name` is the name statistic",
                Levels.TryReadStatName(levelWords2, 0, out string nameStat, out _) && nameStat == "LevelName");
            var accuracyWords = new List<Token> { new Token { Type = TokenType.Word, Text = "accuracy" } };
            Check("`accuracy` is one word",
                Levels.TryReadStatName(accuracyWords, 0, out _, out int accuracyUsed) && accuracyUsed == 1);
            var notStat = new List<Token> { new Token { Type = TokenType.Word, Text = "Health" } };
            Check("an ordinary word is not a level statistic",
                !Levels.TryReadStatName(notStat, 0, out _, out _));
            Check("a statistic reads its zero before anything writes it",
                Levels.IsStatName("Kills Zombie") && Levels.IsStatName("Accuracy") &&
                Levels.DefaultFor("Kills Zombie").AsNumber() == 0 &&
                Levels.DefaultFor("LevelName").AsText() == "");

            var levelVars = new EventVariables();
            var levelRun = new Levels();
            levelRun.Start("Level 1", levelVars, 10);
            Check("a level start writes its name and a clock zero",
                levelRun.Current == "Level 1" &&
                levelVars.GetGlobal("LevelName").AsText() == "Level 1" &&
                levelVars.GetGlobal("Time Elapsed").AsNumber() == 0);
            Check("a level outside the order has number 0", levelRun.Number == 0);
            levelRun.Tick(13, levelVars);
            Check("the level clock counts from the start",
                Math.Abs(levelVars.GetGlobal("Time Elapsed").AsNumber() - 3) < 0.001);
            levelRun.CountShot(levelVars);
            levelRun.CountShot(levelVars);
            levelRun.CountHit(levelVars);
            levelRun.Tick(13, levelVars);
            Check("accuracy is hits over shots as a percentage",
                Math.Abs(levelVars.GetGlobal("Accuracy").AsNumber() - 50) < 0.001);
            levelRun.CountKill("Zombie", 1, levelVars);
            Check("a kill counts for its type and for the total",
                levelVars.GetGlobal("Kills Zombie").AsNumber() == 1 &&
                levelVars.GetGlobal("Kills Total").AsNumber() == 1);
            levelRun.CountKill("", 1, levelVars);
            Check("an empty type leaves the total alone",
                levelVars.GetGlobal("Kills Total").AsNumber() == 1);

            var ordered = new Levels();
            ordered.SetOrder(new[] { "Level 1", "Level 2", "Level 3" });
            ordered.Start("Level 1", levelVars, 0);
            Check("a level in the order is 1-based", ordered.Number == 1);
            Check("the next name follows the order", ordered.NextName() == "Level 2");
            ordered.SetNumber(3, levelVars);
            Check("`set level to 3` records the name and number",
                ordered.Number == 3 && levelVars.GetGlobal("LevelName").AsText() == "Level 3" &&
                ordered.NextName() == null);
            ordered.SetNumber(9, levelVars);
            Check("a number past the order has no name and no next level",
                ordered.Number == 9 && ordered.Current == "" && ordered.NextName() == null);

            var attackVars = new EventVariables();
            var fighter = new object();
            Check("a unit with no attack type is melee",
                AttackTypes.TypeOf(attackVars, fighter) == AttackTypes.Melee &&
                !AttackTypes.IsRanged(AttackTypes.TypeOf(attackVars, fighter)));
            attackVars.SetLocal(fighter, "attack type", ValueBox.OfText("Ranged"));
            Check("a ranged unit reads ranged in either case",
                AttackTypes.TypeOf(attackVars, fighter) == AttackTypes.Ranged &&
                AttackTypes.IsRanged(AttackTypes.TypeOf(attackVars, fighter)));
            Check("an unknown type is melee, and canonical spellings are known",
                AttackTypes.TypeOf(attackVars, new object()) == AttackTypes.Melee &&
                AttackTypes.Canonical("MELEE") == AttackTypes.Melee &&
                AttackTypes.Canonical("magic") == null &&
                AttackTypes.IsVariableName("AttackType"));
        }

        // ---- 62f: the parser now reads level stats and set level ----
        {
            Check("the parser turns `kills total` into the statistic name",
                FirstSet("when scene starts\n  set KillLabel to kills total") != null &&
                FirstSet("when scene starts\n  set KillLabel to kills total").Value is VariableValue killValue &&
                killValue.Name == "Kills Total");
            Check("`add 1 to kills Zombie` parses as a kill statement",
                Body("when scene starts\n  add 1 to kills Zombie")[0].Statement is AddKillNode killNode &&
                killNode.EnemyType == "Zombie");
            Check("`set level to 2` parses as a level action",
                Raw("set level to 2").Count > 0 &&
                global::Actions.Parse(Raw("set level to 2")).Verb == ActionVerb.SetLevel &&
                global::Actions.Parse(Raw("set level to 2")).Number == 2);
        }

        // ---- 62f: one death counts one kill, not two ----
        {
            var deathVars = new EventVariables();
            var deathRun = new Levels();
            var zombie = new object();
            // The runtime counts the death, then the victim's own death block runs its line.
            deathRun.CountKill("Zombie", 1, deathVars);
            deathRun.NoteAutoKill(zombie, "Zombie");
            Check("the victim's own `add 1 to kills my Type` is the death already counted",
                deathRun.AbsorbsAuthoredKill(zombie, "zombie", 1) &&
                deathVars.GetGlobal("Kills Zombie").AsNumber() == 1 &&
                deathVars.GetGlobal("Kills Total").AsNumber() == 1);
            Check("the death record is used up, so a second line is not absorbed",
                !deathRun.AbsorbsAuthoredKill(zombie, "Zombie", 1));
            deathRun.NoteAutoKill(zombie, "Zombie");
            Check("another actor's kill line is not absorbed",
                !deathRun.AbsorbsAuthoredKill(new object(), "Zombie", 1));
            deathRun.NoteAutoKill(zombie, "Zombie");
            Check("another type or another amount is not absorbed",
                !deathRun.AbsorbsAuthoredKill(zombie, "Orc", 1) &&
                !deathRun.AbsorbsAuthoredKill(zombie, "Zombie", 3));
            Check("a kill line with no death before it counts normally",
                !deathRun.AbsorbsAuthoredKill(new object(), "Zombie", 1));
        }

        // ---- 62f: only a changed level global is copied ----
        {
            Check("two equal numbers are the same value",
                ValueBox.Same(ValueBox.OfNumber(3), ValueBox.OfNumber(3)));
            Check("a changed number is not the same value",
                !ValueBox.Same(ValueBox.OfNumber(3), ValueBox.OfNumber(4)));
            Check("the same text is the same value and a change is not",
                ValueBox.Same(ValueBox.OfText("Level 1"), ValueBox.OfText("Level 1")) &&
                !ValueBox.Same(ValueBox.OfText("Level 1"), ValueBox.OfText("Level 2")));
            Check("a number and text are never the same value",
                !ValueBox.Same(ValueBox.OfNumber(1), ValueBox.OfText("1")) &&
                !ValueBox.Same(ValueBox.OfBoolean(true), ValueBox.OfNumber(1)));
            Check("a null box matches only another null box",
                ValueBox.Same(null, null) && !ValueBox.Same(ValueBox.OfNumber(1), null) &&
                !ValueBox.Same(null, ValueBox.OfNumber(0)));
        }

        // ---- PlayerInput (62f port of Runtime/PlayerInput.cs) ----
        {
            Check("the action catalogue finds an action by name and by id",
                PlayerInput.Find("shoot") != null && PlayerInput.Find("Shoot").Name == "Shoot" &&
                PlayerInput.Find("TurnLeft").Name == "Turn Left");
            Check("short forms read as the action they mean",
                PlayerInput.TryReadAction("fire", out string fireAction) && fireAction == "Shoot" &&
                PlayerInput.TryReadAction("forward", out string forwardAction) && forwardAction == "Move Forward" &&
                !PlayerInput.TryReadAction("teleport", out _));
            Check("a setting name is `Player<n> <Action>Key`",
                PlayerInput.SettingName(1, "Shoot") == "Player1 ShootKey" &&
                PlayerInput.SettingName(2, "Turn Left") == "Player2 TurnLeftKey" &&
                PlayerInput.SettingName(2, "Move Forward") == "Player2 ForwardKey");
            Check("a setting name reads back into player and action",
                PlayerInput.TryReadSettingName("Player1", "ShootKey", out int settingPlayer, out string settingAction) &&
                settingPlayer == 1 && settingAction == "Shoot" &&
                !PlayerInput.TryReadSettingName("Player1", "Health", out _, out _) &&
                !PlayerInput.TryReadSettingName("Player1", "BogusKey", out _, out _) &&
                !PlayerInput.TryReadSettingName("Nowhere", "ShootKey", out _, out _));
            Check("a pad setting name is `Player<n> <Action>Button`",
                PlayerInput.ButtonSettingName(2, "Move Forward") == "Player2 ForwardButton" &&
                PlayerInput.ButtonSettingName(1, "Shoot") == "Player1 ShootButton");
            Check("a pad setting name reads back into player and action",
                PlayerInput.TryReadSettingName("Player2", "ForwardButton", out int buttonSettingPlayer, out string buttonSettingAction, out bool buttonRow) &&
                buttonSettingPlayer == 2 && buttonSettingAction == "Move Forward" && buttonRow &&
                !PlayerInput.TryReadSettingName("Player1", "BogusButton", out _, out _));

            var bindings = new PlayerInput();
            Check("a fresh map answers no key",
                bindings.KeyFor(1, "Shoot") == "" && bindings.KeyFor(1, "nonsense") == "");
            bindings.SetBinding(1, "shoot", "F");
            bindings.SetBinding(2, "Shoot", "NumPad0");
            Check("a binding is stored per player and read by alias",
                bindings.KeyFor(1, "Shoot") == "F" && bindings.KeyFor(2, "Shoot") == "NumPad0" &&
                bindings.KeyFor(3, "Shoot") == "");
            Check("a written action resolves to this player's key",
                bindings.Resolve(2, "shoot") == "NumPad0" && bindings.Resolve(1, "shoot") == "F");
            bindings.SetBinding(1, "Turn Left", "Left Arrow");
            bindings.SetBinding(2, "Turn Left", "A");
            Check("a written key resolves to the player's own action key",
                bindings.Resolve(2, "Left Arrow") == "A" && bindings.TryActionFor("Left Arrow", out string keyAction) &&
                keyAction == "Turn Left");
            bindings.SetBinding(1, "Weapon 1", "4");
            Check("D4 and 4 are the same key when the owner is asked",
                bindings.OwnerOf("D4") == 1 && bindings.OwnerOf("P") == 0);
            Check("a gamepad button has a default and can be overridden",
                PlayerInput.DefaultButtonFor("Shoot") == "A" && bindings.ButtonFor(1, "Shoot") == "A");
            bindings.SetButton(1, "Shoot", "X");
            Check("the captured button wins for that player only",
                bindings.ButtonFor(1, "Shoot") == "X" && bindings.ButtonFor(2, "Shoot") == "A" &&
                PlayerInput.GamepadFor(2) == 1);

            var bindingVars = new EventVariables();
            bindings.SaveTo(bindingVars);
            Check("bindings save as `Player1 ShootKey` globals",
                bindingVars.GetGlobal("Player1 ShootKey").AsText() == "F" &&
                bindingVars.GetGlobal("Player2 TurnLeftKey").AsText() == "A" &&
                bindingVars.GetGlobal("Player1 ShootButton").AsText() == "X" &&
                bindingVars.GetGlobal("Player2 ShootButton").AsText() == "A");
            var loaded = new PlayerInput();
            loaded.LoadFrom(bindingVars);
            Check("bindings load back from the same globals",
                loaded.KeyFor(1, "Shoot") == "F" && loaded.KeyFor(2, "Turn Left") == "A" &&
                loaded.ButtonFor(1, "Shoot") == "X");
            var padVars = new EventVariables();
            padVars.SetGlobal(PlayerInput.ButtonSettingName(2, "Move Forward"), ValueBox.OfText("DPadUp"));
            padVars.SetGlobal(PlayerInput.ButtonSettingName(2, "Sprint"), ValueBox.OfText("RightStickLeft"));
            padVars.SetGlobal(PlayerInput.ButtonSettingName(1, "Shoot"), ValueBox.OfText("Nonsense"));
            var padLoaded = new PlayerInput();
            padLoaded.LoadFrom(padVars);
            Check("pad setting globals load as captured buttons and a bad spelling keeps the default",
                padLoaded.ButtonFor(2, "Move Forward") == "DPadUp" &&
                padLoaded.ButtonFor(2, "Sprint") == "RightStickLeft" &&
                padLoaded.ButtonFor(1, "Shoot") == "A");
            loaded.Reset();
            Check("a reset forgets every binding",
                loaded.KeyFor(1, "Shoot") == "" && loaded.KeyFor(2, "Turn Left") == "" &&
                loaded.ButtonFor(1, "Shoot") == "A");

            SetNode bindSetting = FirstSet("when scene starts\n  set KeyLabel to Player2 ShootKey");
            Check("the parser reads `Player2 ShootKey` through the real class",
                bindSetting != null && bindSetting.Value is VariableValue bindValue &&
                bindValue.Name == "Player2 ShootKey");
            SetNode padLabelSetting = FirstSet("when scene starts\n  set PadLabel to Player2 ForwardButton");
            Check("the parser reads `Player2 ForwardButton` through the real class",
                padLabelSetting != null && padLabelSetting.Value is VariableValue padLabelValue &&
                padLabelValue.Name == "Player2 ForwardButton");
        }

        // ---- 62g: the music mix (fade, duck, crossfade, volume groups) ----
        {
            var mix = new Game.AudioMix();
            mix.SetMusicVolume(0.5);
            mix.FadeMusicTo(0, 2);
            mix.Update(1);
            Check("a fade moves the music level over its own time",
                Math.Abs(mix.Music - 0.25) < 1e-6 && mix.Fading);
            mix.Update(2);
            Check("a fade out lands on 0 and keeps the authored level",
                Math.Abs(mix.Music) < 1e-9 && Math.Abs(mix.MusicSetting - 0.5) < 1e-9 && !mix.Fading);

            mix.StartMusic("theme", true);
            mix.Update(Game.AudioMix.CrossfadeSeconds);
            Check("a new track fades back to the authored level",
                Math.Abs(mix.Music - 0.5) < 1e-9 && mix.Playing && mix.Track == "theme" && mix.TrackLooping);

            mix.SetMasterVolume(0.5);
            mix.SetSoundVolume(0.5);
            Check("a one-shot plays at master times the sound level",
                Math.Abs(mix.EffectiveSoundVolume - 0.25) < 1e-9);

            mix.SetMusicVolume(1);
            mix.DuckMusic(0.6, 4);
            mix.Update(0.125);
            Check("a duck ramps down instead of dipping at once",
                Math.Abs(mix.DuckMultiplier - 0.7) < 1e-9 && mix.Ducking);
            mix.Update(0.175);
            Check("a duck holds its depth", Math.Abs(mix.EffectiveMusicVolume - 0.2) < 1e-9);
            mix.Update(3.45);
            Check("a duck ramps back up before its time is out",
                Math.Abs(mix.DuckMultiplier - 0.7) < 1e-9);
            mix.Update(0.3);
            Check("a duck ends and restores the music",
                !mix.Ducking && Math.Abs(mix.DuckMultiplier - 1) < 1e-9 &&
                Math.Abs(mix.EffectiveMusicVolume - 0.5) < 1e-9);

            mix.StopMusic();
            Check("stop music keeps the level for the next track",
                !mix.Playing && mix.Track == "" && Math.Abs(mix.Music - 1) < 1e-9);

            var choices = Game.AudioMix.SplitChoices("menu, level1,,");
            Check("a music list is split, trimmed and drops its empties",
                choices.Count == 2 && choices[0] == "menu" && choices[1] == "level1");
            Check("a roll of 1 picks the last track, and a bad roll picks the first",
                Game.AudioMix.PickChoice(choices, 1) == "level1" &&
                Game.AudioMix.PickChoice(choices, 0) == "menu" &&
                Game.AudioMix.PickChoice(choices, double.NaN) == "menu" &&
                Game.AudioMix.PickChoice(new System.Collections.Generic.List<string>(), 0.5) == "");
            Check("a volume clamps to 0-1 and a bad number reads 0",
                Math.Abs(Game.AudioMix.Clamp01(3) - 1) < 1e-9 &&
                Math.Abs(Game.AudioMix.Clamp01(-1)) < 1e-9 &&
                Math.Abs(Game.AudioMix.Clamp01(double.NaN)) < 1e-9);
        }

        // ---- 62g: UI images are scene actors named Sprite_<name> ----
        {
            Check("a sprite name maps to its actor name",
                UiSprites.ActorNameFor("innkeeper") == "Sprite_innkeeper" &&
                UiSprites.ActorNameFor("  Full ") == "Sprite_Full");
            Check("a sprite actor name gives its sprite back",
                UiSprites.TrySpriteOf("Sprite_full", out string fullSprite) && fullSprite == "full" &&
                !UiSprites.TrySpriteOf("Sprite_", out string emptySprite) && emptySprite == "" &&
                !UiSprites.TrySpriteOf("HeartIcon", out string notSprite) && notSprite == "");
            Check("a sprite matches its actor without case, and an empty name matches none",
                UiSprites.Matches("Full", "Sprite_full") &&
                UiSprites.Matches("FULL", "Sprite_Full") &&
                !UiSprites.Matches("Full", "Sprite_empty") &&
                !UiSprites.Matches("", "Sprite_full") &&
                UiSprites.IsClear("  "));
        }

        // ---- 62g: the save carries the transform scale and the scene overlays ----
        {
            var scaleView = new SaveActorView
            {
                Host = new object(),
                Source = "ScaleTest",
                Actor = "Scaling",
                Transform = new SaveTransform
                {
                    Position = new SaveVector { X = 1, Y = 2, Z = 3 },
                    Orientation = new SaveQuaternion { X = 0, Y = 0, Z = 0, W = 1 },
                    Scale = new SaveVector { X = 2, Y = 3, Z = 4 },
                },
            };
            SaveActor capturedScale = SaveActors.CaptureOne(new EventVariables(), scaleView);
            Check("a saved actor carries its transform scale",
                capturedScale.Transform.Scale != null &&
                capturedScale.Transform.Scale.X == 2 &&
                capturedScale.Transform.Scale.Y == 3 &&
                capturedScale.Transform.Scale.Z == 4);

            string scaleRoot = Path.Combine(Path.GetTempPath(), "em-scale-" + Guid.NewGuid().ToString("N"));
            try
            {
                var scaleData = new SaveData();
                scaleData.Actors.Add(capturedScale);
                scaleData.EnsureSections();
                SaveFile.Write(scaleRoot, "scale", scaleData);
                SaveFileResult scaleRead = SaveFile.TryRead(scaleRoot, "scale");
                Check("the transform scale survives the save file",
                    scaleRead.Status == SaveFileStatus.Ok && scaleRead.Data.Actors.Count == 1 &&
                    scaleRead.Data.Actors[0].Transform.Scale.X == 2 &&
                    scaleRead.Data.Actors[0].Transform.Scale.Y == 3 &&
                    scaleRead.Data.Actors[0].Transform.Scale.Z == 4);
            }
            finally
            {
                if (Directory.Exists(scaleRoot))
                    Directory.Delete(scaleRoot, true);
            }

            var sceneIn = new SaveScene { Name = "Main" };
            sceneIn.Additive.Add("HUD");
            sceneIn.Additive.Add("Menu");
            sceneIn.Additive.Add("HUD");
            SaveScene sceneOut = SaveSnapshot.CaptureScene(new EventVariables(), sceneIn);
            Check("the scene section keeps the level and lists each overlay once",
                sceneOut.Name == "Main" && sceneOut.Additive.Count == 2 &&
                sceneOut.Additive[0] == "HUD" && sceneOut.Additive[1] == "Menu");

            // A Misty scene load finishes between frames, so the runtime reloads first and asks for
            // the state afterwards: that second pass must not reload the scene again.
            var deferredBridge = new StubSaveBridge();
            var deferredData = new SaveData { Scene = new SaveScene { Name = "Main" } };
            deferredData.EnsureSections();
            bool deferredLoaded = SaveSnapshot.Load(new EventVariables(), new ItemAffixes(),
                deferredData, deferredBridge, null, true);
            Check("a load whose scene is already up applies without reloading it again",
                deferredLoaded && deferredBridge.Looks.Count == 0);

            var plainBridge = new StubSaveBridge();
            var plainData = new SaveData { Scene = new SaveScene { Name = "Main" } };
            plainData.EnsureSections();
            bool plainLoaded = SaveSnapshot.Load(new EventVariables(), new ItemAffixes(),
                plainData, plainBridge);
            Check("a plain load still reloads the scene it names",
                plainLoaded && plainBridge.Looks.Count == 1 && plainBridge.Looks[0] == "Main");

            Check("a load into another level leaves the runtime in that level",
                SceneNaming.AfterLoad("RTS_Camera", "MinimapTest") == "RTS_Camera");
            Check("a save with no level name leaves the current level name alone",
                SceneNaming.AfterLoad("", "MinimapTest") == "MinimapTest" &&
                SceneNaming.AfterLoad(null, null) == "");
        }

        // ---- 62g: the camera shake, ported from the source ----
        {
            Check("a shake falls to zero over its duration",
                Math.Abs(CameraShake.Amplitude(0.5, 1.0, 0.0) - 0.5) < 1e-12 &&
                Math.Abs(CameraShake.Amplitude(0.5, 1.0, 0.5) - 0.25) < 1e-12 &&
                CameraShake.Amplitude(0.5, 1.0, 1.0) == 0.0 &&
                CameraShake.Amplitude(0.5, 1.0, 9.0) == 0.0 &&
                CameraShake.Amplitude(0.5, 0.0, 0.1) == 0.0 &&
                Math.Abs(CameraShake.Amplitude(-0.5, 1.0, 0.0) - 0.5) < 1e-12);

            var shakeKeys = new HashSet<string>();
            bool insideAmplitude = true;
            for (long tick = 0; tick < 20; tick++)
            {
                CameraShake.Offset(0.1, 7, tick, out double ox, out double oy, out double oz);
                if (Math.Abs(ox) > 0.1 || Math.Abs(oy) > 0.1 || Math.Abs(oz) > 0.1)
                    insideAmplitude = false;
                shakeKeys.Add(ox + "," + oy + "," + oz);
            }
            CameraShake.Offset(0.1, 7, 3, out double shakeX, out double shakeY, out double shakeZ);
            CameraShake.Offset(0.1, 7, 3, out double againX, out double againY, out double againZ);
            Check("a shake offset stays inside the amplitude and repeats for one seed and tick",
                insideAmplitude && shakeKeys.Count == 20 &&
                shakeX == againX && shakeY == againY && shakeZ == againZ);
            CameraShake.Offset(0.0, 7, 3, out double calmX, out double calmY, out double calmZ);
            Check("a zero amplitude is exactly zero",
                calmX == 0.0 && calmY == 0.0 && calmZ == 0.0);

            CameraShake.Merge(0.2, 0.3, 0.6, 0.5, 0.1, out double mergeStrength, out double mergeDuration);
            Check("a second shake keeps the stronger pull and the longer time",
                Math.Abs(mergeStrength - 0.5) < 1e-12 && Math.Abs(mergeDuration - 0.3) < 1e-12);
            CameraShake.Merge(0.6, 0.1, 0.2, 0.2, 0.9, out double weakStrength, out double longDuration);
            Check("a weaker second shake only lengthens the wobble",
                Math.Abs(weakStrength - 0.6) < 1e-12 && Math.Abs(longDuration - 0.9) < 1e-12);

            var shakeState = new CameraState();
            shakeState.Shake = new CameraState.ShakeState
            {
                Strength = 0.2,
                Duration = 0.4,
                Offset = new CameraPoint(1, 2, 3),
            };
            Check("a camera state keeps the shake offset and gives each shake a fresh seed",
                shakeState.IsShaking && shakeState.ShakeOffset.X == 1 &&
                shakeState.ShakeOffset.Y == 2 && shakeState.ShakeOffset.Z == 3 &&
                shakeState.NextShakeSeed() == 1 && shakeState.NextShakeSeed() == 2);
            shakeState.Release();
            Check("releasing the camera stops the shake",
                !shakeState.IsShaking && shakeState.ShakeOffset.X == 0.0);
        }

        // ---- 62g: fog drawing ----
        {
            var fogGrid = new FogOfWarManager();
            var fogRects = new List<FogRect>();
            FogDraw.Rows(fogGrid, 0, 100, fogRects);
            Check("a grid that knows no cell draws no fog", fogRects.Count == 0);

            var scout = new object();
            fogGrid.SetActor(scout, 0, 1.0, 1.0, 1.0);
            fogGrid.Tick(null);
            FogDraw.Rows(fogGrid, 0, 100, fogRects);
            Check("a grid whose every cell is in live vision draws nothing", fogRects.Count == 0);

            // Move the scout away: its old cells are now explored, the box around them unexplored.
            fogGrid.SetActor(scout, 0, 6.0, 6.0, 1.0);
            fogGrid.Tick(null);
            FogDraw.Rows(fogGrid, 0, 100, fogRects);
            bool anyExplored = false;
            bool anyUnexplored = false;
            bool anyVisible = false;
            int widestCells = 0;
            foreach (FogRect fogRect in fogRects)
            {
                if (fogRect.State == FogState.Explored) anyExplored = true;
                if (fogRect.State == FogState.Unexplored) anyUnexplored = true;
                if (fogRect.State == FogState.Visible) anyVisible = true;
                int cellsWide = (int)Math.Round(fogRect.Width / fogGrid.CellSize);
                if (cellsWide > widestCells) widestCells = cellsWide;
            }
            Check("a cell seen before draws explored and the untouched box unexplored",
                anyExplored && anyUnexplored && !anyVisible);
            Check("a row of cells in one state is one quad", fogRects.Count > 0 && fogRects.Count < 40);
            Check("a merged quad is as wide as the cells it covers", widestCells >= 2);

            var capped = new List<FogRect>();
            FogDraw.Rows(fogGrid, 0, 1, capped);
            Check("the fog rectangle count is capped", capped.Count == 1);

            fogGrid.Enabled = false;
            FogDraw.Rows(fogGrid, 0, 100, fogRects);
            Check("fog off draws nothing", fogRects.Count == 0);
            fogGrid.Enabled = true;
        }

        // ---- 62f: a player action fires from a gamepad button ----
        {
            Check("button names map to the pad reading they mean",
                PlayerInput.ButtonOf("A") == PadButton.South &&
                PlayerInput.ButtonOf("cross") == PadButton.South &&
                PlayerInput.ButtonOf("DPadUp") == PadButton.DpadUp &&
                PlayerInput.ButtonOf("DPadDown") == PadButton.DpadDown &&
                PlayerInput.ButtonOf("RightStickLeft") == PadButton.RightStickLeft &&
                PlayerInput.ButtonOf("Teleport") == PadButton.None &&
                PlayerInput.ButtonOf("") == PadButton.None);
            var padMap = new PlayerInput();
            padMap.SetButton(2, "Shoot", "B");
            Check("a captured button is the one that is asked for",
                padMap.ButtonFor(2, "Shoot") == "B" && padMap.ButtonFor(1, "Shoot") == "A");

            var padStore = new PlayerInput();
            padStore.SetButton(2, "Shoot", "B");
            padStore.SetButton(2, "Sprint", "RightStickLeft");
            var padRestored = new PlayerInput();
            var padWarnings = KeyboardFile.Parse(KeyboardFile.Format(padStore), padRestored);
            Check("a pad store round-trips its captured buttons",
                padWarnings.Count == 0 &&
                padRestored.ButtonFor(2, "Shoot") == "B" &&
                padRestored.ButtonFor(2, "Sprint") == "RightStickLeft" &&
                padRestored.ButtonFor(1, "Shoot") == "A");
            Check("a pad section with an unknown button is warned and skipped",
                KeyboardFile.Parse("[player1pad]\nshoot = JoypadThing\n", new PlayerInput()).Count == 1);

            var gateMap = new PlayerInput();
            Check("a player starts on both input devices",
                gateMap.DeviceFor(1) == PlayerDevice.Both &&
                gateMap.AllowsKeyboard(1) && gateMap.AllowsGamepad(1));
            gateMap.SetDevice(2, PlayerDevice.Keyboard);
            Check("a keyboard-only player blocks the gamepad",
                gateMap.DeviceFor(2) == PlayerDevice.Keyboard &&
                gateMap.AllowsKeyboard(2) && !gateMap.AllowsGamepad(2));
            gateMap.SetDevice(2, PlayerDevice.Gamepad);
            Check("a gamepad-only player blocks the keyboard",
                gateMap.DeviceFor(2) == PlayerDevice.Gamepad &&
                !gateMap.AllowsKeyboard(2) && gateMap.AllowsGamepad(2));
            gateMap.SetDevice(3, PlayerDevice.Keyboard);
            Check("a device gate ignores an out-of-range player", gateMap.DeviceFor(3) == PlayerDevice.Both);
            Check("the device words read keyboard, gamepad and both",
                PlayerInput.TryReadDevice("keyboard", out PlayerDevice readKeyboard) && readKeyboard == PlayerDevice.Keyboard &&
                PlayerInput.TryReadDevice("gamepad", out PlayerDevice readGamepad) && readGamepad == PlayerDevice.Gamepad &&
                PlayerInput.TryReadDevice("both", out PlayerDevice readBoth) && readBoth == PlayerDevice.Both &&
                !PlayerInput.TryReadDevice("mouse", out _));

            ActionSpec usesKeyboard = Actions.Parse(Raw("player 1 uses keyboard"));
            ActionSpec usesGamepad = Actions.Parse(Raw("player 2 uses gamepad"));
            Check("`player <n> uses <device>` parses the slot and device",
                usesKeyboard.Verb == ActionVerb.PlayerUses && usesKeyboard.Number == 1 &&
                usesKeyboard.Thing == "keyboard" &&
                usesGamepad.Verb == ActionVerb.PlayerUses && usesGamepad.Number == 2 &&
                usesGamepad.Thing == "gamepad");
            Check("an unknown device word is not a device action",
                Actions.Parse(Raw("player 1 uses mouse")).Verb == ActionVerb.Unknown);

            var stickEdges = new PadEdgeTracker();
            Check("a stick direction edges only on the first tick past half way",
                !stickEdges.Update("p1:Left", 10, false) &&
                stickEdges.Update("p1:Left", 11, true) &&
                stickEdges.Update("p1:Left", 11, true) &&
                !stickEdges.Update("p1:Left", 12, true) &&
                !stickEdges.Update("p1:Left", 13, false) &&
                stickEdges.Update("p1:Left", 14, true));
            Check("stick edges are kept per pad and direction",
                stickEdges.Update("p1:Right", 14, true) &&
                !stickEdges.Update("p1:Right", 15, true) &&
                stickEdges.Update("p2:Left", 15, true));

            Func<int, string, bool, bool> previousPad = EventRuntime.GamepadRead;
            int seenPlayer = -1;
            string seenButton = "";
            bool seenEdge = false;
            EventRuntime.GamepadRead = (player, button, edge) =>
            {
                seenPlayer = player;
                seenButton = button;
                seenEdge = edge;
                return true;
            };
            Check("a pad press fires the player action edge",
                EventRuntime.PlayerActionDown(2, "Shoot") && seenPlayer == 2 &&
                seenButton == "A" && seenEdge);
            Check("the held read asks for the held state",
                EventRuntime.PlayerActionHeld(1, "Shoot") && !seenEdge);
            EventRuntime.GamepadRead = (player, button, edge) => false;
            Check("no pad press and no key is not a press",
                !EventRuntime.PlayerActionDown(1, "Shoot") && !EventRuntime.PlayerActionHeld(1, "Shoot"));
            EventRuntime.GamepadRead = (player, button, edge) => true;
            PlayerInput liveBindings = EventRuntime.PlayerBindings;
            PlayerDevice before1 = liveBindings.DeviceFor(1);
            PlayerDevice before2 = liveBindings.DeviceFor(2);
            liveBindings.SetDevice(2, PlayerDevice.Keyboard);
            Check("a keyboard-only player ignores a held gamepad action",
                !EventRuntime.PlayerActionDown(2, "Shoot") && !EventRuntime.PlayerActionHeld(2, "Shoot"));
            liveBindings.SetDevice(2, PlayerDevice.Gamepad);
            Check("a gamepad-only player reads the gamepad action",
                EventRuntime.PlayerActionDown(2, "Shoot") && EventRuntime.PlayerActionHeld(2, "Shoot"));
            liveBindings.SetDevice(2, before2);
            liveBindings.SetDevice(1, before1);
            EventRuntime.GamepadRead = previousPad;

            Check("a player binding target reads the slot and action",
                EventRuntime.TryParseBindingTarget("player 2 Move Forward", out int targetPlayer2, out string targetAction2) &&
                targetPlayer2 == 2 && targetAction2 == "Move Forward" &&
                EventRuntime.TryParseBindingTarget("player 1 shoot", out int targetPlayer1, out string targetAction1) &&
                targetPlayer1 == 1 && targetAction1 == "Shoot" &&
                !EventRuntime.TryParseBindingTarget("player 3 shoot", out _, out _));

            TriggerDescriptor shootPress = TriggerClassifier.Classify(Triggers("shoot is pressed"));
            Check("`when shoot is pressed` is a player action, not a UI button",
                shootPress.Kind == TriggerKind.PlayerPressed && shootPress.RequireName == "Shoot" &&
                shootPress.PlayerId == 0);
            Check("`when fire is pressed` reads the alias as the same action",
                TriggerClassifier.Classify(Triggers("fire is pressed")).RequireName == "Shoot");
            Check("`when turn left is held` is a held player action",
                TriggerClassifier.Classify(Triggers("turn left is held")).Kind == TriggerKind.PlayerHeld);
            Check("a key press and a UI button press keep their own shapes",
                TriggerClassifier.Classify(Triggers("Space is pressed")).Kind == TriggerKind.KeyPressed &&
                TriggerClassifier.Classify(Triggers("Submit is pressed")).Kind == TriggerKind.ButtonPressed);
        }

        // ---- 32a-2: `focus` / `unfocus` and the logical focus model ----
        {
            ActionSpec focusSpec = Actions.Parse(Raw("focus NameBox"));
            Check("`focus NameBox` parses with its target",
                focusSpec.Verb == ActionVerb.Focus && focusSpec.Thing == "NameBox" && focusSpec.Leftover == "");
            ActionSpec unfocusSpec = Actions.Parse(Raw("unfocus NameBox"));
            Check("`unfocus NameBox` parses with its target",
                unfocusSpec.Verb == ActionVerb.Unfocus && unfocusSpec.Thing == "NameBox");
            // A bare `focus` parses as an action line but names nothing, so it stays unknown
            // and the runtime's warning fires instead of a focus on an empty name.
            Check("a bare `focus` with no target is not the verb",
                Actions.Parse(Raw("focus")).Verb != ActionVerb.Focus &&
                Actions.Parse(Raw("unfocus")).Verb != ActionVerb.Unfocus);
            Check("the two focus triggers and the condition still classify",
                TriggerClassifier.Classify(Triggers("PausePanel is focused")).Kind == TriggerKind.FieldFocused &&
                TriggerClassifier.Classify(Triggers("PausePanel loses focus")).Kind == TriggerKind.FieldLostFocus &&
                Conditions.Parse(Cond("PausePanel is focused")).Kind == ConditionKind.Focused);

            var focus = new UiFocus();
            Check("nothing is focused before a sheet focuses something",
                focus.Focused == "" && !focus.IsFocused("NameBox"));
            Check("focus names the actor", focus.Focus("NameBox") && focus.IsFocused("NameBox") &&
                focus.IsFocused("namebox"));
            Check("focusing the same actor again is not a change", !focus.Focus("NameBox"));
            Check("focus on another actor replaces the first",
                focus.Focus("PausePanel") && focus.IsFocused("PausePanel") && !focus.IsFocused("NameBox"));
            Check("unfocus only clears the actor that holds the focus",
                !focus.Unfocus("NameBox") && focus.IsFocused("PausePanel"));
            Check("unfocus clears it", focus.Unfocus("PausePanel") && focus.Focused == "");
            Check("an empty focus name is refused", !focus.Focus(""));

            focus.Focus("NameBox");
            Check("an empty selection leaves the logical focus alone",
                !focus.SelectionMoved("") && focus.IsFocused("NameBox"));
            Check("a selection on the focused actor keeps it",
                !focus.SelectionMoved("NameBox") && focus.IsFocused("NameBox"));
            Check("a selection on another actor takes the focus from the model",
                focus.SelectionMoved("PausePanel") && focus.Focused == "");

            // A logical focus taken while another control was already selected must survive: that
            // selection has not moved, so it is not a reason to lose the focus (the bug this
            // check pins down — a panel focused by `focus PausePanel` used to be cleared on the
            // very next tick).
            var pre = new UiFocus();
            pre.Focus("PausePanel", "NameBox");
            Check("a selection that was already there does not clear the focus",
                !pre.SelectionMoved("NameBox") && pre.IsFocused("PausePanel"));
            Check("a selection that moves afterwards does clear it",
                pre.SelectionMoved("OKButton") && pre.Focused == "" && pre.SelectionWhenFocused == "");
            var unf = new UiFocus();
            unf.Focus("PausePanel", "NameBox");
            Check("unfocus forgets the remembered selection",
                unf.Unfocus("PausePanel") && unf.SelectionWhenFocused == "");
            var again = new UiFocus();
            again.Focus("PausePanel", "NameBox");
            again.Focus("PausePanel", "OKButton");
            Check("refocusing the same actor remembers the newer selection",
                again.SelectionWhenFocused == "OKButton");
        }

        // ---- 32a-3: `navigate` and the ported FocusNavigation rule ----
        {
            Check("a direction word parses both ways",
                FocusNavigation.ParseDirection("up") == FocusDirection.Up &&
                FocusNavigation.ParseDirection("Down") == FocusDirection.Down &&
                FocusNavigation.ParseDirection("left") == FocusDirection.Left &&
                FocusNavigation.ParseDirection("right") == FocusDirection.Right &&
                FocusNavigation.ParseDirection("sideways") == null &&
                FocusNavigation.DirectionName(FocusDirection.Left) == "left");

            ActionSpec navigateDown = Actions.Parse(Raw("navigate down"));
            Check("`navigate down` parses with its direction",
                navigateDown.Verb == ActionVerb.Navigate && navigateDown.Dir == "down" &&
                navigateDown.Leftover == "");
            Check("every direction is a navigate step",
                Actions.Parse(Raw("navigate up")).Dir == "up" &&
                Actions.Parse(Raw("navigate left")).Dir == "left" &&
                Actions.Parse(Raw("navigate right")).Dir == "right");
            Check("a navigate word that is not a direction is unknown",
                Actions.Parse(Raw("navigate sideways")).Verb != ActionVerb.Navigate &&
                Actions.Parse(Raw("navigate")).Verb != ActionVerb.Navigate);

            // Screen y grows downward, so `down` is the larger y, as the runtime projects it.
            // Each candidate needs a real Subject: the rule skips a candidate whose Subject is the
            // current one, and every null subject would look like the same control.
            FocusCandidate top = new FocusCandidate { Subject = new object(), Name = "Top", CenterY = 0, CenterX = 0, HalfWidth = 10, HalfHeight = 10 };
            FocusCandidate below = new FocusCandidate { Subject = new object(), Name = "Below", CenterY = 100, CenterX = 0, HalfWidth = 10, HalfHeight = 10 };
            FocusCandidate right = new FocusCandidate { Subject = new object(), Name = "Right", CenterY = 0, CenterX = 100, HalfWidth = 10, HalfHeight = 10 };
            FocusCandidate left = new FocusCandidate { Subject = new object(), Name = "Left", CenterY = 0, CenterX = -100, HalfWidth = 10, HalfHeight = 10 };
            var navigation = new List<FocusCandidate> { top, below, right, left };
            Check("the step goes to the nearest control in each direction",
                FocusNavigation.Choose(navigation, top, FocusDirection.Down) == below &&
                FocusNavigation.Choose(navigation, top, FocusDirection.Up) == null &&
                FocusNavigation.Choose(navigation, top, FocusDirection.Right) == right &&
                FocusNavigation.Choose(navigation, top, FocusDirection.Left) == left);
            Check("nothing ahead is nothing to focus",
                FocusNavigation.Choose(navigation, right, FocusDirection.Right) == null &&
                FocusNavigation.Choose(navigation, below, FocusDirection.Down) == null);
            Check("the current control is never its own target",
                FocusNavigation.Choose(new List<FocusCandidate> { top }, top, FocusDirection.Down) == null);

            // The top row here holds Top, Right and Left, so the leftmost of that row comes first;
            // the topmost row beats a lower one.
            FocusCandidate first = FocusNavigation.First(navigation);
            Check("with nothing focused the topmost, then leftmost, control is first",
                first == left &&
                FocusNavigation.First(new List<FocusCandidate> { below, right }) == right &&
                FocusNavigation.First(null) == null &&
                FocusNavigation.Choose(navigation, null, FocusDirection.Down) == left);

            // A control in the same row beats a nearer one far off the row: the perpendicular
            // gap is penalised, which is the Flax rule that keeps a stacked menu predictable.
            FocusCandidate sameRow = new FocusCandidate { Subject = new object(), Name = "SameRow", CenterX = 120, CenterY = 0, HalfWidth = 10, HalfHeight = 10 };
            FocusCandidate offRow = new FocusCandidate { Subject = new object(), Name = "OffRow", CenterX = 100, CenterY = 40, HalfWidth = 10, HalfHeight = 10 };
            Check("a straight row beats a nearer control off the row",
                FocusNavigation.Choose(new List<FocusCandidate> { top, offRow, sameRow }, top, FocusDirection.Right) == sameRow);
        }

        // ---- 62j: the dialogue audit (unreachable nodes, jump circles, gate variables) ----
        {
            DialogueProgram ParseDialog(string source)
            {
                return new DialogueFileParser().Parse(source, "test.dialog");
            }

            Check("a conversation whose nodes all lead somewhere audits clean", DialogueAudit.Warnings(ParseDialog("== a ==\n> Stay. -> a\n> Leave. -> end\n")).Count == 0);

            DialogueProgram leftover = ParseDialog("== a ==\nHello.\n-> end\n\n== leftover ==\nNobody comes here.\n-> end\n");
            List<string> leftoverWarnings = DialogueAudit.Warnings(leftover);
            Check("an unreachable node warns by name instead of failing the load", leftoverWarnings.Count == 1 && leftoverWarnings[0].Contains("leftover"));
            Check("the audit names the nodes no path reaches, so an editor can point at them", DialogueAudit.Unreachable(leftover).Count == 1 &&
                  DialogueAudit.Unreachable(leftover)[0].Name == "leftover");

            DialogueProgram circle = ParseDialog("== a ==\n-> b\n\n== b ==\n-> a\n");
            List<string> circleWarnings = DialogueAudit.Warnings(circle);
            Check("a jump-only circle is warned about once at load, as the loop it is", circleWarnings.Count == 1 && circleWarnings[0].Contains("a -> b -> a"));
            Check("a jump chain that ends at `end` is not a circle", DialogueAudit.Warnings(ParseDialog("== a ==\n-> b\n\n== b ==\nLast words.\n-> end\n")).Count == 0);
            Check("a choice back to a node already seen is a conversation loop, not a jump circle", DialogueAudit.JumpCycles(ParseDialog("== a ==\n> Back. -> a\n> Leave. -> end\n")).Count == 0);

            DialogueProgram gateAudit = ParseDialog(
                "== a ==\n" +
                "@if my RentedRoom is true\n" +
                "The room is yours.\n" +
                "> Pay. if my Gold is higher than 2 -> end\n");
            List<string> gateNames = DialogueAudit.GateVariables(gateAudit);
            Check("the audit reads which `my` values a conversation's gates ask about", gateNames.Count == 2 && gateNames.Contains("RentedRoom") && gateNames.Contains("Gold"));
            List<string> unknownGates = DialogueAudit.UnknownGateVariables(gateAudit, new[] { "RentedRoom" });
            Check("a gate over a `my` value nothing sets is the one reported, like a typo'd word", unknownGates.Count == 1 && unknownGates[0] == "Gold");
            Check("a gate that is not about a `my` value is not a variable the audit can check", DialogueAudit.GateVariables(ParseDialog("== a ==\n@if me is on ground\nJumping is easy.\n")).Count == 0);

            // The load surfaces those warnings beside the file they came from, and still plays the tree.
            string auditFolder = Path.Combine(Path.GetTempPath(), "event-manager-dialog-audit-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(auditFolder);
                File.WriteAllText(Path.Combine(auditFolder, "Orphan.dialog"),
                    "== only ==\nHello.\n-> end\n\n== stranded ==\nNobody comes here.\n-> end\n");
                File.WriteAllText(Path.Combine(auditFolder, "Neat.dialog"), "== only ==\nHello.\n-> end\n");
                var auditLibrary = new DialogueLibrary();
                List<string> loadWarnings = auditLibrary.Load(auditFolder);
                Check("a load reports an unreachable node once, naming the file", loadWarnings.Count == 1 && loadWarnings[0].Contains("Orphan.dialog") &&
                      loadWarnings[0].Contains("stranded"));
                Check("a conversation with only audit warnings still loads and can be talked to", auditLibrary.Find("Orphan") != null && auditLibrary.Find("Neat") != null &&
                      auditLibrary.ErrorFor("Orphan").Length == 0);
            }
            finally
            {
                if (Directory.Exists(auditFolder))
                    Directory.Delete(auditFolder, true);
            }
        }

        // ---- 62j: DialogueState (what `clear dialogue` takes back, per sheet) ----
        {
            var dialogue = new DialogueState();
            object innkeeper = new object();
            object quiet = new object();

            dialogue.RememberLabel(innkeeper, "DialogLabel");
            dialogue.RememberLabel(innkeeper, "DialogLabel");
            dialogue.RememberLabel(innkeeper, "SubLabel");
            dialogue.RememberLabel(quiet, "OtherLabel");
            dialogue.RememberLabel(null, "NoOwner");
            dialogue.RememberLabel(innkeeper, "");
            Check("a sheet's dialogue remembers its labels once, in written order",
                dialogue.LabelsFor(innkeeper).Count == 2 &&
                dialogue.LabelsFor(innkeeper)[0] == "DialogLabel" &&
                dialogue.LabelsFor(innkeeper)[1] == "SubLabel");
            Check("labels are remembered per sheet, not shared",
                dialogue.LabelsFor(quiet).Count == 1 && dialogue.LabelsFor(quiet)[0] == "OtherLabel");
            Check("a sheet that never typed remembers nothing",
                dialogue.LabelsFor(new object()).Count == 0 && dialogue.LabelsFor(null).Count == 0);

            Check("no sheet has spoken before it sets the speaker",
                !dialogue.Spoke(innkeeper) && !dialogue.Spoke(quiet) && !dialogue.Spoke(null));
            dialogue.MarkSpeaker(innkeeper);
            dialogue.MarkSpeaker(null);
            Check("only the sheet that wrote the speaker is recorded",
                dialogue.Spoke(innkeeper) && !dialogue.Spoke(quiet));

            dialogue.Forget(innkeeper);
            Check("forgetting a sheet drops its labels and its speaker together",
                dialogue.LabelsFor(innkeeper).Count == 0 && !dialogue.Spoke(innkeeper) &&
                dialogue.LabelsFor(quiet).Count == 1);
            dialogue.Clear();
            Check("clearing the state forgets every sheet",
                dialogue.LabelsFor(quiet).Count == 0);
        }

        // ---- 62j: the backlog (history, cap, recent lines) ----
        {
            var backlogVars = new EventVariables();
            var backlog = new BacklogManager();
            object chronicler = new object();

            Check("no BacklogLimit written means the default cap",
                BacklogManager.LimitOf(backlogVars) == BacklogManager.DefaultLimit);
            backlogVars.SetGlobal("BacklogLimit", ValueBox.OfNumber(2));
            Check("a positive BacklogLimit is the cap in force",
                BacklogManager.LimitOf(backlogVars) == 2);
            backlogVars.SetGlobal("BacklogLimit", ValueBox.OfNumber(0));
            Check("a BacklogLimit of 0 falls back to the default",
                BacklogManager.LimitOf(backlogVars) == BacklogManager.DefaultLimit);
            backlogVars.SetGlobal("BacklogLimit", ValueBox.OfNumber(2));

            backlog.Add(backlogVars, chronicler, "Innkeeper: Welcome.");
            backlog.Add(backlogVars, chronicler, "Hero: A room, please.");
            Check("backlog lines keep the order they were written, with their owner",
                backlog.Count == 2 &&
                backlog.Lines[0].Text == "Innkeeper: Welcome." && backlog.Lines[0].Owner == chronicler &&
                backlog.Lines[1].Text == "Hero: A room, please.");

            backlog.Add(backlogVars, chronicler, "Innkeeper: Third door.");
            Check("BacklogLimit keeps only the newest lines",
                backlog.Count == 2 &&
                backlog.Lines[0].Text == "Hero: A room, please." &&
                backlog.Lines[1].Text == "Innkeeper: Third door.");

            List<BacklogLine> recentOne = backlog.Recent(1);
            Check("Recent(1) is the newest line alone",
                recentOne.Count == 1 && recentOne[0].Text == "Innkeeper: Third door.");
            Check("Recent past the end is the whole history, and Recent(0) is empty",
                backlog.Recent(9).Count == 2 && backlog.Recent(0).Count == 0);

            var uncapped = new BacklogManager();
            var uncappedVars = new EventVariables();
            for (int i = 1; i <= BacklogManager.DefaultLimit + 5; i++)
                uncapped.Add(uncappedVars, chronicler, "line " + i);
            Check("the default cap keeps the newest 100 lines",
                uncapped.Count == BacklogManager.DefaultLimit &&
                uncapped.Lines[0].Text == "line 6" &&
                uncapped.Lines[uncapped.Count - 1].Text == "line " + (BacklogManager.DefaultLimit + 5));

            backlog.Clear();
            Check("clearing the backlog forgets every line",
                backlog.Count == 0 && backlog.Recent(3).Count == 0);
        }

        // ---- 64d: a variable tick interval (`when every my Tick seconds`) ----
        {
            TriggerDescriptor literalEvery = TriggerClassifier.Classify(Triggers("every 2 seconds"));
            Check("a literal interval still classifies with its seconds and no value target",
                literalEvery.Kind == TriggerKind.EverySeconds && literalEvery.Seconds == 2 &&
                literalEvery.WatchTarget == null);

            TriggerDescriptor varEvery = TriggerClassifier.Classify(Triggers("every my Tick seconds"));
            VariableValue tickVar = varEvery.WatchTarget as VariableValue;
            Check("`every my Tick seconds` classifies as a variable interval the poll re-reads",
                varEvery.Kind == TriggerKind.EverySeconds && tickVar != null &&
                tickVar.Owner == "my" && tickVar.Name == "Tick");

            TriggerDescriptor bareEvery = TriggerClassifier.Classify(Triggers("every Tick seconds"));
            VariableValue bareTick = bareEvery.WatchTarget as VariableValue;
            Check("`every Tick seconds` reads the bare name as the global",
                bareEvery.Kind == TriggerKind.EverySeconds && bareTick != null &&
                bareTick.Owner == "" && bareTick.Name == "Tick");
        }

        // ---- optimization task 4: `when think` and `change state` ----
        {
            Check("`when think` classifies as the think trigger",
                TriggerClassifier.Classify(Triggers("think")).Kind == TriggerKind.Think);
            EventNode thinkEvent = Parse("when think\n  change state patrol").Events[0];
            Check("`when think` parses an event",
                TriggerClassifier.Classify(thinkEvent.Trigger).Kind == TriggerKind.Think);
            EventNode thinkGated = Parse("when think state active\n  change state attack").Events[0];
            Check("`when think state active` keeps the state gate",
                thinkGated.RequiredState == "active" &&
                TriggerClassifier.Classify(thinkGated.Trigger).Kind == TriggerKind.Think);
            Check("`when think strategy` is not a trigger (named clocks are not in yet)",
                ParseFails("when think strategy\n  print \"x\""));

            var thinkVars = new EventVariables();
            object thinkActor = new object();
            Check("think rate defaults to 0.2 when nothing is set",
                EventRuntime.ThinkInterval(thinkVars, thinkActor) == 0.2);
            thinkVars.SetGlobal("ThinkRate", ValueBox.OfNumber(0.1));
            Check("think rate falls back to the global ThinkRate",
                EventRuntime.ThinkInterval(thinkVars, thinkActor) == 0.1);
            thinkVars.SetLocal(thinkActor, "ThinkRate", ValueBox.OfNumber(0.5));
            Check("a local ThinkRate beats the global",
                EventRuntime.ThinkInterval(thinkVars, thinkActor) == 0.5);
            thinkVars.SetLocal(thinkActor, "ThinkRate", ValueBox.OfNumber(0));
            Check("a zero ThinkRate uses the default, not every poll",
                EventRuntime.ThinkInterval(thinkVars, thinkActor) == 0.2);
            thinkVars.SetLocal(thinkActor, "ThinkRate", ValueBox.OfNumber(-1));
            Check("a negative ThinkRate uses the default",
                EventRuntime.ThinkInterval(thinkVars, thinkActor) == 0.2);
            thinkVars.SetLocal(thinkActor, "ThinkRate", ValueBox.OfNumber(double.NaN));
            Check("a NaN ThinkRate uses the default",
                EventRuntime.ThinkInterval(thinkVars, thinkActor) == 0.2);

            ProgramFile changeFile = Parse("when think\n  change state chase\n  set state patrol");
            var changeNode = changeFile.Events[0].Body[0].Statement as SetStateNode;
            var setNode = changeFile.Events[0].Body[1].Statement as SetStateNode;
            Check("`change state chase` parses as a state write marked only-when-different",
                changeNode != null && changeNode.State == "chase" && changeNode.OnlyIfDifferent);
            Check("`set state patrol` stays the always-write form",
                setNode != null && setNode.State == "patrol" && !setNode.OnlyIfDifferent);
            Check("`change state` with no name is a load error",
                ParseFails("when think\n  change state"));
            Check("`change` before anything but `state` is not an action",
                ParseFails("when think\n  change stance"));
        }

        // ---- 64c: gone-edges (`is destroyed`, `all … are gone`, `no … is left`) ----
        {
            Check("a single-word `is destroyed` still classifies as the building edge",
                TriggerClassifier.Classify(Triggers("Barracks is destroyed")).Kind == TriggerKind.BuildingDestroyed);
            TriggerDescriptor destroyedMulti = TriggerClassifier.Classify(Triggers("Player 1 is destroyed"));
            Check("a multiword `is destroyed` classifies as the generic destroyed poll",
                destroyedMulti.Kind == TriggerKind.ThingDestroyed && destroyedMulti.RequireName == "Player 1");
            TriggerDescriptor allGone = TriggerClassifier.Classify(Triggers("all Pellet are gone"));
            Check("`when all Pellet are gone` classifies as the all-gone edge",
                allGone.Kind == TriggerKind.AllGone && allGone.RequireName == "Pellet");
            TriggerDescriptor noLeft = TriggerClassifier.Classify(Triggers("no Pellet is left"));
            Check("`when no Pellet is left` is the same all-gone edge",
                noLeft.Kind == TriggerKind.AllGone && noLeft.RequireName == "Pellet");

            Check("destroyed fires once on the loss, not before the actor ever existed",
                EventRuntime.DestroyedEdgeFires(true, false) &&
                !EventRuntime.DestroyedEdgeFires(true, true) &&
                !EventRuntime.DestroyedEdgeFires(false, false));
            Check("all-gone fires on reaching zero after presence, not on an empty scene",
                EventRuntime.AllGoneEdgeFires(true, 0) &&
                !EventRuntime.AllGoneEdgeFires(true, 2) &&
                !EventRuntime.AllGoneEdgeFires(false, 0));
        }

        // ---- 64a: tile movement (`step <n> cells`, `snap to grid`) ----
        {
            ActionSpec stepLeft = Actions.Parse(Raw("step 2 cells left"));
            Check("`step 2 cells left` parses its count and direction",
                stepLeft.Verb == ActionVerb.Step && stepLeft.Number == 2 && stepLeft.Dir == "left");
            ActionSpec stepBare = Actions.Parse(Raw("step cells"));
            Check("`step cells` is one cell forward",
                stepBare.Verb == ActionVerb.Step && stepBare.Number == 1 && stepBare.Dir == "forward");
            Check("`snap to grid` parses, and a bare `snap` stays unknown",
                Actions.Parse(Raw("snap to grid")).Verb == ActionVerb.SnapToGrid &&
                Actions.Parse(Raw("snap")).Verb == ActionVerb.Unknown);

            var arcadeVars = new EventVariables();
            object tileActor = new object();
            Check("no cell size written anywhere defaults to one metre",
                EventRuntime.ArcadeCellSize(arcadeVars, tileActor) == 1.0);
            arcadeVars.SetGlobal(ConstructionManager.GridSizeVariable, ValueBox.OfNumber(0.64));
            Check("the building grid's global sizes arcade cells when nothing nearer is set",
                EventRuntime.ArcadeCellSize(arcadeVars, tileActor) == 0.64);
            arcadeVars.SetGlobal("GridSize", ValueBox.OfNumber(2));
            Check("the `GridSize` global beats the building grid's",
                EventRuntime.ArcadeCellSize(arcadeVars, tileActor) == 2);
            arcadeVars.SetLocal(tileActor, "CellSize", ValueBox.OfNumber(3));
            Check("this actor's `my CellSize` beats every global",
                EventRuntime.ArcadeCellSize(arcadeVars, tileActor) == 3);
            arcadeVars.SetLocal(tileActor, "CellSize", ValueBox.OfNumber(0));
            Check("a CellSize of 0 falls through to the globals",
                EventRuntime.ArcadeCellSize(arcadeVars, tileActor) == 2);

            Check("cells index by floor in cell units, negatives included",
                EventRuntime.CellIndexOf(0.2, 1) == 0 && EventRuntime.CellIndexOf(1.2, 1) == 1 &&
                EventRuntime.CellIndexOf(-0.2, 1) == -1 && EventRuntime.CellIndexOf(2.9, 2) == 1 &&
                EventRuntime.CellIndexOf(5, 0) == 0);
        }

        // ---- 64b: collider-event triggers (`collides with`, `stops colliding with`) ----
        {
            TriggerDescriptor collides = TriggerClassifier.Classify(Triggers("me collides with Pellet"));
            Check("`when me collides with Pellet` classifies with its thing",
                collides.Kind == TriggerKind.Collides && collides.RequireName == "Pellet");
            TriggerDescriptor collidesAny = TriggerClassifier.Classify(Triggers("me collides with any"));
            Check("`with any` takes every contact (empty name)",
                collidesAny.Kind == TriggerKind.Collides && collidesAny.RequireName == "");
            TriggerDescriptor stops = TriggerClassifier.Classify(Triggers("me stops colliding with wall"));
            Check("`when me stops colliding with wall` is the exit edge",
                stops.Kind == TriggerKind.StopsColliding && stops.RequireName == "wall");
            TriggerDescriptor touchesKept = TriggerClassifier.Classify(Triggers("me touches Pellet"));
            Check("the `touches` distance poll still classifies as it did",
                touchesKept.Kind == TriggerKind.Touches && touchesKept.RequireName == "Pellet");

            // `when other touches me` (GTA_Token.events): the mirror touch trigger on the actor
            // being touched.
            TriggerDescriptor otherTouches = TriggerClassifier.Classify(Triggers("other touches me"));
            Check("`when other touches me` classifies as OtherTouchesMe",
                otherTouches.Kind == TriggerKind.OtherTouchesMe);
            TriggerDescriptor otherTouchesAnd = TriggerClassifier.Classify(Triggers("other touches me and me is moving"));
            Check("`when other touches me and <condition>` keeps the trigger kind",
                otherTouchesAnd.Kind == TriggerKind.OtherTouchesMe && otherTouchesAnd.ExtraConditions.Count == 1);
            var otherTouchWorld = new TouchTagWorld();
            object tokenActor = otherTouchWorld.Add("Token", "", 0, 0);
            object touchingActor = otherTouchWorld.Add("Player", "", 0.2, 0);
            object farActor = otherTouchWorld.Add("Far", "", 5, 0);
            object ownPart = otherTouchWorld.Add("TokenPart", "", 0.1, 0);
            otherTouchWorld.SetParent(ownPart, tokenActor);
            object foundToucher = ActorRefs.FirstOtherTouching(otherTouchWorld, tokenActor,
                candidate => otherTouchWorld.IsTouching(candidate, tokenActor));
            Check("`when other touches me` finds the touching actor and skips self, child parts and far actors",
                ReferenceEquals(foundToucher, touchingActor) &&
                farActor != null && ownPart != null && !ReferenceEquals(foundToucher, farActor));
            Check("`when other touches me` finds nobody when no actor is in contact",
                ActorRefs.FirstOtherTouching(otherTouchWorld, farActor,
                    candidate => otherTouchWorld.IsTouching(candidate, farActor)) == null);
        }

        // ---- Optimization 1: trigger-volume enter / exit edges ----
        {
            TriggerDescriptor enters = TriggerClassifier.Classify(Triggers("me enters trigger Zone_A"));
            Check("`when me enters trigger Zone_A` classifies as EntersTrigger",
                enters.Kind == TriggerKind.EntersTrigger && enters.RequireName == "Zone_A" &&
                enters.RequireMaterial == "Zone_A");
            TriggerDescriptor entersTag = TriggerClassifier.Classify(Triggers("me enters trigger any Enemy"));
            Check("`when me enters trigger any Enemy` classifies with the tag",
                entersTag.Kind == TriggerKind.EntersTrigger && entersTag.RequireTag == "Enemy" &&
                entersTag.RequireName == "");
            TriggerDescriptor exits = TriggerClassifier.Classify(Triggers("me exits trigger DangerZone"));
            Check("`when me exits trigger DangerZone` classifies as ExitsTrigger",
                exits.Kind == TriggerKind.ExitsTrigger && exits.RequireName == "DangerZone");
            TriggerDescriptor exitsTag = TriggerClassifier.Classify(Triggers("me exits trigger any Enemy"));
            Check("`when me exits trigger any Enemy` classifies with the tag",
                exitsTag.Kind == TriggerKind.ExitsTrigger && exitsTag.RequireTag == "Enemy");
            TriggerDescriptor multiword = TriggerClassifier.Classify(Triggers("me enters trigger Danger Zone"));
            Check("a multiword trigger name joins into one name",
                multiword.Kind == TriggerKind.EntersTrigger && multiword.RequireName == "Danger Zone");
            TriggerDescriptor vehicle = TriggerClassifier.Classify(Triggers("me enters Car"));
            Check("`when me enters Car` still classifies as a vehicle",
                vehicle.Kind == TriggerKind.EntersVehicle && vehicle.RequireName == "Car");
            TriggerDescriptor vehicleAny = TriggerClassifier.Classify(Triggers("me enters vehicle"));
            Check("`when me enters vehicle` still takes any vehicle",
                vehicleAny.Kind == TriggerKind.EntersVehicle && vehicleAny.RequireName == "");
            TriggerDescriptor vehicleExit = TriggerClassifier.Classify(Triggers("me exits Car"));
            Check("`when me exits Car` still classifies as leaving a vehicle",
                vehicleExit.Kind == TriggerKind.ExitsVehicle && vehicleExit.RequireName == "Car");
            TriggerDescriptor overlapTag = TriggerClassifier.Classify(Triggers("me overlaps any Enemy"));
            Check("`when me overlaps any Enemy` classifies with the tag",
                overlapTag.Kind == TriggerKind.Overlaps && overlapTag.RequireTag == "Enemy");
            TriggerDescriptor overlapTagReach = TriggerClassifier.Classify(Triggers("me overlaps any Enemy by 3"));
            Check("`when me overlaps any Enemy by 3` keeps the reach",
                overlapTagReach.Kind == TriggerKind.Overlaps && overlapTagReach.RequireTag == "Enemy" &&
                overlapTagReach.HasDistance && overlapTagReach.Distance == 3);
            TriggerDescriptor stopOverlapTag = TriggerClassifier.Classify(Triggers("me stops overlapping any Enemy"));
            Check("`when me stops overlapping any Enemy` classifies with the tag",
                stopOverlapTag.Kind == TriggerKind.StopsOverlapping && stopOverlapTag.RequireTag == "Enemy");
            TriggerDescriptor collideTag = TriggerClassifier.Classify(Triggers("me collides with any Enemy"));
            Check("`when me collides with any Enemy` classifies with the tag",
                collideTag.Kind == TriggerKind.Collides && collideTag.RequireTag == "Enemy");
            TriggerDescriptor collideMaterial = TriggerClassifier.Classify(Triggers("me collides with Pellet"));
            Check("`when me collides with Pellet` also matches the material name",
                collideMaterial.Kind == TriggerKind.Collides && collideMaterial.RequireName == "Pellet" &&
                collideMaterial.RequireMaterial == "Pellet");
            TriggerDescriptor overlapNamedStill = TriggerClassifier.Classify(Triggers("me overlaps Enemy"));
            Check("`when me overlaps Enemy` stays the named 3-D poll",
                overlapNamedStill.Kind == TriggerKind.Overlaps && overlapNamedStill.RequireName == "Enemy" &&
                overlapNamedStill.RequireTag == "");

            // Contact filter shared by trigger, collide and overlap forms.
            var tagWorld = new TouchTagWorld();
            object enemy = tagWorld.Add("Grunt", "Enemy", 0, 0);
            object slab = tagWorld.Add("Slab", "Grass", 2, 0, "Grass");
            TriggerDescriptor byTag = TriggerClassifier.Classify(Triggers("me enters trigger any Enemy"));
            TriggerDescriptor byName = TriggerClassifier.Classify(Triggers("me enters trigger Grunt"));
            TriggerDescriptor byMaterial = TriggerClassifier.Classify(Triggers("me enters trigger Grass"));
            TriggerDescriptor anyThing = TriggerClassifier.Classify(Triggers("me enters trigger any"));
            TriggerDescriptor wallThing = TriggerClassifier.Classify(Triggers("me collides with wall"));
            Check("trigger tag filter matches the tag only",
                EventRuntime.ContactMatches(tagWorld, byTag, enemy) &&
                !EventRuntime.ContactMatches(tagWorld, byTag, slab));
            Check("trigger name filter matches the actor name",
                EventRuntime.ContactMatches(tagWorld, byName, enemy) &&
                !EventRuntime.ContactMatches(tagWorld, byName, slab));
            Check("trigger name filter also matches the collider material",
                EventRuntime.ContactMatches(tagWorld, byMaterial, slab) &&
                !EventRuntime.ContactMatches(tagWorld, byMaterial, enemy));
            Check("trigger `any` takes every contact",
                EventRuntime.ContactMatches(tagWorld, anyThing, enemy) &&
                EventRuntime.ContactMatches(tagWorld, anyThing, slab));
            Check("`collides with wall` matches a wall-tagged actor only",
                EventRuntime.ContactMatches(tagWorld, wallThing, tagWorld.Add("Brick", "Wall", 4, 0)) &&
                !EventRuntime.ContactMatches(tagWorld, wallThing, enemy));

            // Per-trigger contact-set rule: first member in, last member out.
            Check("an enter trigger fires on the first member only",
                EventRuntime.TriggerContactEdge(TriggerKind.EntersTrigger, true, 1) &&
                !EventRuntime.TriggerContactEdge(TriggerKind.EntersTrigger, true, 2) &&
                !EventRuntime.TriggerContactEdge(TriggerKind.EntersTrigger, false, 0));
            Check("an exit trigger fires on the last member leaving only",
                EventRuntime.TriggerContactEdge(TriggerKind.ExitsTrigger, false, 0) &&
                !EventRuntime.TriggerContactEdge(TriggerKind.ExitsTrigger, false, 1) &&
                !EventRuntime.TriggerContactEdge(TriggerKind.ExitsTrigger, true, 1));

            // Edge case 1: an enter callback must never fire `exits trigger`, and an exit
            // callback must never fire `enters trigger` (the contact set still updates so the
            // matching callback later sees the real occupancy).
            {
                var mismatchSet = new HashSet<object>();
                object mismatchZone = new object();
                TriggerKind? enterOnExit = EventRuntime.UpdateTriggerContact(
                    TriggerKind.ExitsTrigger, true, mismatchZone, mismatchSet);
                Check("an enter callback never fires `exits trigger any <tag>`",
                    enterOnExit == null && mismatchSet.Contains(mismatchZone));
                TriggerKind? exitOnExit = EventRuntime.UpdateTriggerContact(
                    TriggerKind.ExitsTrigger, false, mismatchZone, mismatchSet);
                Check("the matching exit callback then fires `exits trigger any <tag>`",
                    exitOnExit == TriggerKind.ExitsTrigger && mismatchSet.Count == 0);
                var enterSetMismatch = new HashSet<object>();
                TriggerKind? enterOnEnter = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, true, mismatchZone, enterSetMismatch);
                TriggerKind? exitOnEnter = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, false, mismatchZone, enterSetMismatch);
                Check("an exit callback never fires `enters trigger any <tag>`",
                    enterOnEnter == TriggerKind.EntersTrigger && exitOnEnter == null &&
                    enterSetMismatch.Count == 0);
                Check("the pure edge rule rejects the mismatched callback kind",
                    !EventRuntime.TriggerContactEdge(TriggerKind.ExitsTrigger, true, 1) &&
                    !EventRuntime.TriggerContactEdge(TriggerKind.EntersTrigger, false, 0));
            }

            // Edge case 2: two overlapping trigger zones fire the enter edge once.
            {
                var overlapZones = new HashSet<object>();
                object overlapZoneA = new object();
                object overlapZoneB = new object();
                TriggerKind? enterA = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, true, overlapZoneA, overlapZones);
                TriggerKind? enterB = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, true, overlapZoneB, overlapZones);
                Check("overlapping trigger zones fire `enters trigger any <tag>` once",
                    enterA == TriggerKind.EntersTrigger && enterB == null && overlapZones.Count == 2);
                TriggerKind? repeated = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, true, overlapZoneA, overlapZones);
                Check("a repeated enter callback for the same zone does not fire again", repeated == null);
                TriggerKind? leaveA = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, false, overlapZoneA, overlapZones);
                Check("leaving one overlapping zone does not fire the enter edge again",
                    leaveA == null && overlapZones.Count == 1);
                TriggerKind? leaveB = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, false, overlapZoneB, overlapZones);
                TriggerKind? reenterB = EventRuntime.UpdateTriggerContact(
                    TriggerKind.EntersTrigger, true, overlapZoneB, overlapZones);
                Check("the enter trigger re-arms only after the last zone is left",
                    leaveB == null && reenterB == TriggerKind.EntersTrigger);
                var exitZones = new HashSet<object>();
                EventRuntime.UpdateTriggerContact(TriggerKind.ExitsTrigger, true, overlapZoneA, exitZones);
                EventRuntime.UpdateTriggerContact(TriggerKind.ExitsTrigger, true, overlapZoneB, exitZones);
                TriggerKind? exitA = EventRuntime.UpdateTriggerContact(
                    TriggerKind.ExitsTrigger, false, overlapZoneA, exitZones);
                TriggerKind? exitB = EventRuntime.UpdateTriggerContact(
                    TriggerKind.ExitsTrigger, false, overlapZoneB, exitZones);
                Check("`exits trigger any <tag>` fires only when the last overlapping zone is left",
                    exitA == null && exitB == TriggerKind.ExitsTrigger && exitZones.Count == 0);
            }

            // Edge case 3: `overlaps any <tag>` / `stops overlapping any <tag>` keep the actor
            // that actually left last as `other`, even when another member left earlier.
            {
                var pollSet = new HashSet<object>();
                object pollFirst = new object();
                object pollSecond = new object();
                object pollLast = null;
                EventRuntime.OverlapContactEdge pollEnter = EventRuntime.UpdateOverlapTag(
                    TriggerKind.Overlaps, new[] { pollFirst, pollSecond }, pollSet, ref pollLast);
                Check("`overlaps any <tag>` fires once on the first member and keeps both",
                    pollEnter.Kind == TriggerKind.Overlaps && pollSet.Count == 2 &&
                    (ReferenceEquals(pollEnter.Other, pollFirst) || ReferenceEquals(pollEnter.Other, pollSecond)));
                EventRuntime.OverlapContactEdge stillBoth = EventRuntime.UpdateOverlapTag(
                    TriggerKind.Overlaps, new[] { pollFirst, pollSecond }, pollSet, ref pollLast);
                Check("a second member joining does not fire the enter edge again", stillBoth.Kind == null);
                EventRuntime.OverlapContactEdge pollPartial = EventRuntime.UpdateOverlapTag(
                    TriggerKind.StopsOverlapping, new[] { pollSecond }, pollSet, ref pollLast);
                Check("`stops overlapping any <tag>` stays silent while one member remains",
                    pollPartial.Kind == null && ReferenceEquals(pollLast, pollSecond));
                EventRuntime.OverlapContactEdge pollExit = EventRuntime.UpdateOverlapTag(
                    TriggerKind.StopsOverlapping, new object[0], pollSet, ref pollLast);
                Check("`stops overlapping any <tag>` reports the remaining member as `other` when it leaves",
                    pollExit.Kind == TriggerKind.StopsOverlapping && ReferenceEquals(pollExit.Other, pollSecond) &&
                    pollSet.Count == 0);
                var reverseSet = new HashSet<object>();
                object reverseLast = null;
                EventRuntime.UpdateOverlapTag(
                    TriggerKind.StopsOverlapping, new[] { pollFirst, pollSecond }, reverseSet, ref reverseLast);
                EventRuntime.UpdateOverlapTag(
                    TriggerKind.StopsOverlapping, new[] { pollFirst }, reverseSet, ref reverseLast);
                EventRuntime.OverlapContactEdge reverseExit = EventRuntime.UpdateOverlapTag(
                    TriggerKind.StopsOverlapping, new object[0], reverseSet, ref reverseLast);
                Check("the exit `other` is the member that actually left last in either order",
                    reverseExit.Kind == TriggerKind.StopsOverlapping && ReferenceEquals(reverseExit.Other, pollFirst));
            }
        }

        // ---- Bomber blast: `explode cross <n>` vs the radius sphere ----
        {
            ActionSpec cross = Actions.Parse(Raw("explode cross 2"));
            Check("`explode cross 2` parses as the grid blast over two cells",
                cross.Verb == ActionVerb.Explode && cross.CrossBlast && cross.Number == 2);
            ActionSpec sphere = Actions.Parse(Raw("explode radius 2"));
            Check("`explode radius 2` stays the spherical blast",
                sphere.Verb == ActionVerb.Explode && !sphere.CrossBlast && sphere.Number == 2);
        }

        // ---- 65.2: loops (`repeat`, `repeat for each`, `repeat while`) ----
        {
            List<BodyLineNode> counted = Body("when scene starts\n  repeat 3 times\n    print \"x\"");
            Check("a repeat line owns its indented block like an if does",
                counted.Count == 1 && counted[0].IsRepeat && counted[0].Body != null && counted[0].Body.Count == 1);
            EventRuntime.RepeatSpec countSpec = EventRuntime.ParseRepeat(counted[0].Words);
            Check("`repeat 3 times` reads a literal count of three",
                countSpec.Kind == RepeatKind.Count && countSpec.CountNode is NumberValue three && three.Value == 3);

            List<BodyLineNode> varCount = Body("when scene starts\n  repeat my Count times\n    print \"x\"");
            EventRuntime.RepeatSpec varSpec = EventRuntime.ParseRepeat(varCount[0].Words);
            VariableValue countVar = varSpec.CountNode as VariableValue;
            Check("`repeat my Count times` reads the count as this sheet's variable",
                varSpec.Kind == RepeatKind.Count && countVar != null &&
                countVar.Owner == "my" && countVar.Name == "Count");

            List<BodyLineNode> each = Body("when scene starts\n  repeat for each Enemy\n    print \"x\"");
            EventRuntime.RepeatSpec eachSpec = EventRuntime.ParseRepeat(each[0].Words);
            Check("`repeat for each Enemy` names the iterated actors",
                eachSpec.Kind == RepeatKind.ForEach && eachSpec.Thing == "Enemy");

            List<BodyLineNode> whileBody = Body("when scene starts\n  repeat while my Health is higher than 0\n    print \"x\"");
            EventRuntime.RepeatSpec whileSpec = EventRuntime.ParseRepeat(whileBody[0].Words);
            Check("`repeat while …` keeps the condition's words for per-pass reads",
                whileSpec.Kind == RepeatKind.While && whileSpec.ConditionWords.Count == 6);

            List<BodyLineNode> nested = Body("when scene starts\n  if my Health is higher than 0\n    repeat 2 times\n      print \"x\"");
            Check("a repeat inside an if block parses and attaches",
                nested.Count == 1 && nested[0].Body != null && nested[0].Body.Count == 1 &&
                nested[0].Body[0].IsRepeat && nested[0].Body[0].Body != null);

            bool bareRefused = false;
            try
            {
                Parse("when scene starts\n  repeat\n    print \"x\"\n");
            }
            catch (ParseException)
            {
                bareRefused = true;
            }
            Check("a bare `repeat` fails at load with the shapes named", bareRefused);

            bool eachRefused = false;
            try
            {
                Parse("when scene starts\n  repeat for Enemy\n    print \"x\"\n");
            }
            catch (ParseException)
            {
                eachRefused = true;
            }
            Check("`repeat for Enemy` without `each` fails at load", eachRefused);
        }

        // ---- 62e / 58: animator parameters ----
        {
            Check("parameter kind words",
                AnimParams.KindOfWord("float") == AnimParamKind.Float &&
                AnimParams.KindOfWord("integer") == AnimParamKind.Integer &&
                AnimParams.KindOfWord("int") == AnimParamKind.Integer &&
                AnimParams.KindOfWord("bool") == AnimParamKind.Bool &&
                AnimParams.KindOfWord("trigger") == AnimParamKind.Trigger &&
                AnimParams.KindOfWord("speed") == AnimParamKind.Unknown);

            ActionSpec floatSet = Actions.Parse(Raw("set anim float \"Speed\" to 1.5"));
            Check("`set anim float` parses the name and the number",
                floatSet.Verb == ActionVerb.SetAnimParam && floatSet.ParamKind == AnimParamKind.Float &&
                floatSet.Thing == "Speed" && floatSet.HasNumber && floatSet.Number == 1.5);
            ActionSpec intSet = Actions.Parse(Raw("set anim integer \"Weapon\" to 2"));
            Check("`set anim integer` parses",
                intSet.Verb == ActionVerb.SetAnimParam && intSet.ParamKind == AnimParamKind.Integer &&
                intSet.Thing == "Weapon" && intSet.Number == 2);
            ActionSpec boolOn = Actions.Parse(Raw("set anim bool \"Grounded\" to on"));
            Check("`set anim bool … to on` parses as true",
                boolOn.Verb == ActionVerb.SetAnimParam && boolOn.ParamKind == AnimParamKind.Bool &&
                boolOn.Thing == "Grounded" && boolOn.HasBool && boolOn.BoolValue);
            ActionSpec boolOff = Actions.Parse(Raw("set anim bool \"Grounded\" to off"));
            Check("`set anim bool … to off` parses as false",
                boolOff.Verb == ActionVerb.SetAnimParam && boolOff.HasBool && !boolOff.BoolValue);
            ActionSpec triggerSet = Actions.Parse(Raw("set anim trigger \"Attack\""));
            Check("`set anim trigger` parses without a value",
                triggerSet.Verb == ActionVerb.SetAnimParam &&
                triggerSet.ParamKind == AnimParamKind.Trigger && triggerSet.Thing == "Attack" &&
                !triggerSet.HasNumber && !triggerSet.HasBool);
            ActionSpec floatVar = Actions.Parse(Raw("set anim float \"Speed\" to my WalkSpeed"));
            Check("a float parameter can follow a variable",
                floatVar.Verb == ActionVerb.SetAnimParam && floatVar.AmountNode != null);
            ActionSpec animSpeed = Actions.Parse(Raw("set anim speed to 1.5"));
            Check("`set anim speed` is the playback-speed verb, not a parameter write",
                animSpeed.Verb == ActionVerb.SetAnimSpeed && animSpeed.HasNumber && animSpeed.Number == 1.5);
            ActionSpec animSpeedVar = Actions.Parse(Raw("set anim speed to my WalkSpeed"));
            Check("`set anim speed` can follow a variable", animSpeedVar.Verb == ActionVerb.SetAnimSpeed &&
                animSpeedVar.AmountNode != null);
            ActionSpec stopAnim = Actions.Parse(Raw("stop anim"));
            Check("`stop anim` is its own verb, not the RTS cancel",
                stopAnim.Verb == ActionVerb.StopAnimation && stopAnim.Verb != ActionVerb.StopOrder);
            ActionSpec stopAnimOn = Actions.Parse(Raw("stop anim on Player"));
            Check("`stop anim on <thing>` parses its target",
                stopAnimOn.Verb == ActionVerb.StopAnimation && stopAnimOn.To == "Player");
            ActionSpec stopUpper = Actions.Parse(Raw("stop anim upper body"));
            Check("`stop anim upper body` stays unsupported (no slot API)",
                stopUpper.Verb == ActionVerb.Unknown);
            ActionSpec rootOn = Actions.Parse(Raw("set root motion on"));
            Check("`set root motion on` parses as its own verb",
                rootOn.Verb == ActionVerb.SetRootMotion && rootOn.HasBool && rootOn.BoolValue);
            ActionSpec rootOff = Actions.Parse(Raw("set root motion off"));
            Check("`set root motion off` parses as false",
                rootOff.Verb == ActionVerb.SetRootMotion && rootOff.HasBool && !rootOff.BoolValue);
            Check("the backend choice prefers an Animator, then a legacy Animation",
                AnimParams.Choose(true, true) == AnimBackend.Animator &&
                AnimParams.Choose(true, false) == AnimBackend.Animator &&
                AnimParams.Choose(false, true) == AnimBackend.Animation &&
                AnimParams.Choose(false, false) == AnimBackend.Unknown);
            Check("enumerated parameter type codes map to sheet kinds",
                AnimParams.KindOfTypeCode(1) == AnimParamKind.Float &&
                AnimParams.KindOfTypeCode(3) == AnimParamKind.Integer &&
                AnimParams.KindOfTypeCode(4) == AnimParamKind.Bool &&
                AnimParams.KindOfTypeCode(9) == AnimParamKind.Trigger &&
                AnimParams.KindOfTypeCode(2) == AnimParamKind.Unknown);
            Check("normalized time reads as loop progress",
                Math.Abs(AnimParams.FractionalTime(0.25, false) - 0.25) < 1e-9 &&
                AnimParams.FractionalTime(1.5, false) == 1.0 &&
                Math.Abs(AnimParams.FractionalTime(1.5, true) - 0.5) < 1e-9 &&
                AnimParams.FractionalTime(2.0, true) == 1.0 &&
                AnimParams.FractionalTime(-3, true) == 0 &&
                AnimParams.LoopIndex(2.7) == 2 && AnimParams.LoopIndex(0.5) == 0);

            ProgramFile animSheet = Parse("when scene starts\n  set anim float \"Speed\" to 1\n");
            Check("the parser routes `set anim` to an action, not a variable called anim",
                animSheet.Events[0].Body[0].Statement is RawActionNode);

            ConditionNode animFloat = Conditions.Parse(Cond("my anim \"Speed\" is 1.5"));
            Check("`my anim \"Speed\" is 1.5` is an animation read",
                animFloat.Kind == ConditionKind.AnimIs && animFloat.Thing == "Speed" &&
                animFloat.Subject == "my" && !animFloat.Negated);
            ConditionNode animBool = Conditions.Parse(Cond("my anim \"Grounded\" is not on"));
            Check("the `is not` form parses",
                animBool.Kind == ConditionKind.AnimIs && animBool.Negated);
            ConditionNode animOther = Conditions.Parse(Cond("other anim \"Speed\" is 1"));
            Check("the subject is whatever names the actor",
                animOther.Kind == ConditionKind.AnimIs && animOther.Subject == "other");
            Check("a comparison is still a comparison, not an animation read",
                Conditions.Parse(Cond("my anim \"Speed\" is higher than 1")).Kind != ConditionKind.AnimIs);

            Check("a bool value asks for the bool read",
                AnimParams.WantsBoolean(ValueBox.OfText("on")) &&
                AnimParams.WantsBoolean(ValueBox.OfText("off")) &&
                AnimParams.WantsBoolean(ValueBox.OfBoolean(true)) &&
                !AnimParams.WantsBoolean(ValueBox.OfNumber(1)));
            Check("a number parameter matches within a float tolerance",
                AnimParams.Same(ValueBox.OfNumber(1.5), ValueBox.OfNumber(1.5)) &&
                AnimParams.Same(ValueBox.OfNumber(2), ValueBox.OfNumber(2.00001)) &&
                !AnimParams.Same(ValueBox.OfNumber(1.5), ValueBox.OfNumber(2)));
            Check("a bool parameter matches the word the sheet wrote",
                AnimParams.Same(ValueBox.OfBoolean(true), ValueBox.OfText("on")) &&
                !AnimParams.Same(ValueBox.OfBoolean(true), ValueBox.OfText("off")) &&
                AnimParams.Same(ValueBox.OfBoolean(false), ValueBox.OfText("off")));
            Check("a parameter that answered nothing never matches",
                !AnimParams.Same(new ValueBox(), ValueBox.OfNumber(0)));

            // 58c — the parameter names a sheet uses against what the controllers declare.
            ProgramFile paramSheet = Parse(
                "when scene starts\n" +
                "  set anim float \"Speed\" to 1\n" +
                "  set anim bool \"Grounded\" to on\n" +
                "  if my anim \"Grounded\" is on\n" +
                "    set anim trigger \"Attack\"\n" +
                "  set my n to 1\n");
            List<AnimParamCheck.Use> paramUses = AnimParamCheck.Uses(paramSheet);
            Check("the check collects every parameter a sheet writes and reads, nested blocks included",
                paramUses.Count == 3 &&
                paramUses.Exists(u => u.Name == "Speed") &&
                paramUses.Exists(u => u.Name == "Grounded") &&
                paramUses.Exists(u => u.Name == "Attack"));
            Check("a name used twice is one use, at its first line",
                paramUses.Find(u => u.Name == "Grounded").Line == 3);

            var controllers = new List<string>
            {
                "{ \"parameters\": [ { \"name\": \"Speed\", \"type\": \"float\" }, { \"name\": \"Grounded\" } ], \"states\": [] }",
                "{ \"parameters\": [ \"Attack\" ], \"states\": [] }",
                "{ \"parameters\": [], \"states\": [] }",
            };
            HashSet<string> declared = AnimParamCheck.Declared(controllers);
            Check("the declared names come from every controller, both entry shapes",
                declared.SetEquals(new[] { "Speed", "Grounded", "Attack" }));
            Check("a controller with no parameters adds nothing",
                AnimParamCheck.Declared(new[] { "{ \"parameters\": [], \"states\": [] }" }).Count == 0);

            Check("a sheet whose names are all declared has no finding",
                AnimParamCheck.Missing(paramSheet, declared).Count == 0);
            ProgramFile typoSheet = Parse("when scene starts\n" +
                "  set anim float \"Speedy\" to 1\n" +
                "  set anim float \"Speed\" to 1\n");
            List<AnimParamCheck.Finding> typoFindings = AnimParamCheck.Missing(typoSheet, declared);
            Check("an undeclared name is a finding, with the near miss named",
                typoFindings.Count == 1 && typoFindings[0].Name == "Speedy" &&
                typoFindings[0].Closest == "Speed" && typoFindings[0].Line == 2);
            Check("nothing is reported when no controller declares anything",
                AnimParamCheck.Missing(typoSheet, new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Count == 0);

            // One folder scan for both the runtime and the sweep, checked on a real folder.
            string animFolder = Path.Combine(Path.GetTempPath(), "event-manager-anim-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(animFolder);
                File.WriteAllText(Path.Combine(animFolder, "one.controller"),
                    "{ \"parameters\": [ { \"name\": \"Speed\" } ], \"states\": [] }");
                File.WriteAllText(Path.Combine(animFolder, "two.controller"),
                    "{ \"parameters\": [], \"states\": [] }");
                File.WriteAllText(Path.Combine(animFolder, "notes.txt"), "{ \"parameters\": [ { \"name\": \"Ignored\" } ] }");
                AnimParamCheck.Controllers loaded = AnimParamCheck.LoadControllers(animFolder);
                Check("the folder scan reads every .controller and nothing else",
                    loaded.Count == 2 && loaded.Parameters.Count == 1 && loaded.Parameters.Contains("Speed"));
                AnimParamCheck.Controllers missing = AnimParamCheck.LoadControllers(Path.Combine(animFolder, "nope"));
                Check("a missing folder is an empty answer, not a failure",
                    missing.Count == 0 && missing.Parameters.Count == 0);
            }
            finally
            {
                if (Directory.Exists(animFolder))
                    Directory.Delete(animFolder, true);
            }
        }

        // ---- 65.2 follow-up: `stop repeating` parses as its own verb ----
        {
            Check("`stop repeating` parses as the loop break, not a stop order",
                Actions.Parse(Raw("stop repeating")).Verb == ActionVerb.StopRepeat &&
                Actions.Parse(Raw("stop this event")).Verb == ActionVerb.StopEvent &&
                Actions.Parse(Raw("stop")).Verb == ActionVerb.StopOrder);
        }

        // ---- round 2 §10.4: `my level` reads the level chain live ----
        {
            var levelVars = new EventVariables();
            int levelWarnings = 0;
            levelVars.OnWarning = _ => levelWarnings++;
            var levelSheet = new SheetInstance { Variables = levelVars };
            var levelContext = new EventContext { Sheet = levelSheet, Me = null, Runtime = null };
            Check("`my level` reads 0 before any level is written, without warning",
                levelContext.Read(new VariableValue { Owner = "my", Name = "level" }).AsNumber() == 0 &&
                levelWarnings == 0);
            levelVars.SetGlobal(Levels.NumberVariable, ValueBox.OfNumber(4));
            Check("`my level` reads the level chain's number",
                levelContext.Read(new VariableValue { Owner = "my", Name = "level" }).AsNumber() == 4);
            Check("a condition can scale on `my level`",
                Conditions.Evaluate(Conditions.Parse(Cond("my level is higher than 3")), levelContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("my level is higher than 4")), levelContext));
        }

        // ---- round 2 §11.3: `watch <value>` parses its watched value ----
        {
            ActionSpec watched = Actions.Parse(Raw("watch my Health"));
            VariableValue watchedVar = watched.AmountNode as VariableValue;
            Check("`watch my Health` parses as a watch over this sheet's Health",
                watched.Verb == ActionVerb.Watch && watched.Thing == "my Health" &&
                watchedVar != null && watchedVar.Owner == "my" && watchedVar.Name == "Health");
            Check("a bare `watch` stays unknown",
                Actions.Parse(Raw("watch")).Verb == ActionVerb.Unknown);
            // Known single-token limit (documented in the Debugging examples): a multi-word
            // `my` name watched here reads only its first word, under the full written label.
            ActionSpec watchedLong = Actions.Parse(Raw("watch my build progress"));
            VariableValue watchedLongVar = watchedLong.AmountNode as VariableValue;
            Check("`watch my build progress` reads the single-token name `build` under its full label",
                watchedLong.Verb == ActionVerb.Watch && watchedLong.Thing == "my build progress" &&
                watchedLongVar != null && watchedLongVar.Owner == "my" && watchedLongVar.Name == "build");
        }

        // ---- print substitution: `print "…" + <value>` parts, legacy literal otherwise ----
        {
            ActionSpec legacy = Actions.Parse(Raw("print \"W is held\""));
            Check("a plain print stays the legacy literal",
                legacy.Verb == ActionVerb.Print && legacy.Thing == "W is held" && legacy.PrintParts == null);

            ActionSpec exprPrint = Actions.Parse(Raw("print \"Score \" + my Score"));
            TextValue firstPart = exprPrint.PrintParts != null && exprPrint.PrintParts.Count == 2
                ? exprPrint.PrintParts[0] as TextValue : null;
            VariableValue scorePart = firstPart != null ? exprPrint.PrintParts[1] as VariableValue : null;
            Check("`print \"Score \" + my Score` splits into a text part and a live value part",
                exprPrint.PrintParts != null && exprPrint.PrintParts.Count == 2 &&
                firstPart != null && firstPart.Text == "Score " &&
                scorePart != null && scorePart.Owner == "my" && scorePart.Name == "Score");

            ActionSpec quotedPlus = Actions.Parse(Raw("print \"a + b\""));
            Check("a `+` inside a quoted string does not start substitution",
                quotedPlus.PrintParts == null && quotedPlus.Thing == "a + b");

            // Known limits, documented in the Debugging examples (no bare-value print form):
            // without a `+` even a value-shaped line stays literal, and the `debug` alias
            // never substitutes. Print parts keep a multiword value whole (Task 65.1 Play run
            // fix: `count of Block` and `my cell x` read as one name, like a condition does).
            ActionSpec barePrint = Actions.Parse(Raw("print my Health"));
            Check("a bare `print my Health` stays the literal words (no bare-value form)",
                barePrint.Verb == ActionVerb.Print && barePrint.Thing == "my Health" && barePrint.PrintParts == null);
            ActionSpec longPart = Actions.Parse(Raw("print \"x \" + Player1 Score"));
            VariableValue longPartVar = longPart.PrintParts != null && longPart.PrintParts.Count == 2
                ? longPart.PrintParts[1] as VariableValue : null;
            Check("a multi-word print part stays whole (`Player1 Score` reads `Player1 Score`)",
                longPartVar != null && longPartVar.Name == "Player1 Score");
            ActionSpec debugPlus = Actions.Parse(Raw("debug \"hp \" + my Health"));
            Check("the `debug` alias does not substitute: `debug \"hp \" + my Health` logs only `hp `",
                debugPlus.Verb == ActionVerb.Print && debugPlus.Thing == "hp " && debugPlus.PrintParts == null);
        }

        // ---- round 2 §10.3: high score (`set best score to …`, `when new high score`) ----
        {
            Check("`when new high score` classifies as the best-score edge",
                TriggerClassifier.Classify(Triggers("new high score")).Kind == TriggerKind.NewHighScore);
            ActionSpec best = Actions.Parse(Raw("set best score to my Score"));
            VariableValue bestVar = best.AmountNode as VariableValue;
            Check("`set best score to my Score` parses as the gated write over this sheet's Score",
                best.Verb == ActionVerb.SetBestScore && bestVar != null &&
                bestVar.Owner == "my" && bestVar.Name == "Score");
            Check("a plain `set` of a variable called best score is the gated write, not a var",
                best.Verb != ActionVerb.Set);
        }

        // ---- round 2 §12.1: top-of-file declarations parse in order ----
        {
            ProgramFile declared = Parse(
                "var Score = 0\nconst Star Count = 12\nvar Greeting = \"hi\"\n" +
                "when scene starts\n  print \"x\"");
            Check("var and const declarations parse at the top of the file, in order",
                declared.Declarations.Count == 3 &&
                !declared.Declarations[0].IsConst && declared.Declarations[0].Name == "Score" &&
                declared.Declarations[1].IsConst && declared.Declarations[1].Name == "Star Count" &&
                !declared.Declarations[2].IsConst && declared.Declarations[2].Name == "Greeting");
            Check("declaration values read as ordinary values",
                declared.Declarations[0].Value is NumberValue zero && zero.Value == 0 &&
                declared.Declarations[2].Value is TextValue greeting && greeting.Text == "hi");

            bool noEquals = false;
            try
            {
                Parse("var Score 0\nwhen scene starts\n  print \"x\"\n");
            }
            catch (ParseException)
            {
                noEquals = true;
            }
            Check("a declaration without `=` fails at load", noEquals);

            bool noValue = false;
            try
            {
                Parse("const Score =\nwhen scene starts\n  print \"x\"\n");
            }
            catch (ParseException)
            {
                noValue = true;
            }
            Check("a declaration without a value fails at load", noValue);
        }

        // ---- round 2 §9.2: `set local` scratch (parse + context read/write-through) ----
        {
            ActionSpec scratchSpec = Actions.Parse(Raw("set local Row to 0"));
            Check("`set local Row to 0` parses as the scratch write",
                scratchSpec.Verb == ActionVerb.SetLocal && scratchSpec.Thing == "Row" &&
                scratchSpec.HasNumber && scratchSpec.Number == 0);
            ActionSpec scratchMulti = Actions.Parse(Raw("set local Star Count to my Lives"));
            VariableValue scratchVar = scratchMulti.AmountNode as VariableValue;
            Check("a multiword scratch name and a variable value parse",
                scratchMulti.Verb == ActionVerb.SetLocal && scratchMulti.Thing == "Star Count" &&
                scratchVar != null && scratchVar.Owner == "my" && scratchVar.Name == "Lives");

            var scratchVars = new EventVariables();
            var scratchSheet = new SheetInstance { Variables = scratchVars };
            var scratchContext = new EventContext
            {
                Sheet = scratchSheet,
                Me = null,
                Runtime = null,
                Scratch = new Dictionary<string, ValueBox>(),
            };
            scratchContext.Scratch[EventContext.ScratchKey("Star Count")] = ValueBox.OfNumber(7);
            Check("`my` reads the scratch slot (spacing-insensitive) before the sheet local",
                scratchContext.Read(new VariableValue { Owner = "my", Name = "StarCount" }).AsNumber() == 7 &&
                scratchContext.Read(new VariableValue { Owner = "my", Name = "Star Count" }).AsNumber() == 7);
            scratchContext.Write(new VariableValue { Owner = "my", Name = "Star Count" }, ValueBox.OfNumber(9));
            Check("a plain `set my` writes through to the live scratch slot",
                scratchContext.Scratch[EventContext.ScratchKey("Star Count")].AsNumber() == 9);
        }

        // ---- round 2 §9.3 remainder: arithmetic in conditions, amounts, every-interval ----
        {
            ConditionNode exprCond = Conditions.Parse(Cond("my Health is higher than my MaxHealth / 2"));
            ExpressionValue condExpr = exprCond.Right as ExpressionValue;
            Check("a condition's right side folds an arithmetic tail",
                exprCond.Kind == ConditionKind.Higher && condExpr != null &&
                condExpr.Parts.Count == 2 && condExpr.Ops.Count == 1 && condExpr.Ops[0] == '/' &&
                condExpr.Parts[0] is VariableValue condVar && condVar.Owner == "my" && condVar.Name == "MaxHealth" &&
                condExpr.Parts[1] is NumberValue divisor && divisor.Value == 2);
            Check("the condition expression evaluates with precedence (100 / 2 = 50)",
                condExpr != null &&
                ValueEvaluator.Evaluate(condExpr, v => ValueBox.OfNumber(v.Name == "MaxHealth" ? 100 : 0)).AsNumber() == 50);
            ConditionNode plainCond = Conditions.Parse(Cond("my Health is higher than 3"));
            Check("a plain condition number stays a plain number",
                plainCond.Right is NumberValue plainThree && plainThree.Value == 3);

            ActionSpec exprAmount = Actions.Parse(Raw("jump strength my Power + 2"));
            Check("an amount folds its arithmetic tail into one expression",
                exprAmount.AmountNode is ExpressionValue amountExpr &&
                amountExpr.Parts.Count == 2 && amountExpr.Ops.Count == 1 && amountExpr.Ops[0] == '+');
            ActionSpec plainAmount = Actions.Parse(Raw("jump strength 4"));
            Check("a plain amount keeps its literal shape",
                plainAmount.AmountNode == null && plainAmount.HasNumber && plainAmount.Number == 4);

            TriggerDescriptor everyExpr = TriggerClassifier.Classify(Triggers("every 20 - my level seconds"));
            Check("an every interval folds its arithmetic tail",
                everyExpr.Kind == TriggerKind.EverySeconds &&
                everyExpr.WatchTarget is ExpressionValue everyValue &&
                everyValue.Ops.Count == 1 && everyValue.Ops[0] == '-');
        }

        // ---- round 2 §9.5: list verbs (`add … to list`, `remove … from list`, row reads) ----
        {
            StatementNode addToList = Body("when scene starts\n  add \"Find the key\" to list QuestList")[0].Statement;
            Check("`add <value> to list <thing>` parses as a list append",
                addToList is AddListRowNode addRow && addRow.Thing == "QuestList" &&
                addRow.Value is TextValue keyText && keyText.Text == "Find the key");
            StatementNode removeRow = Body("when scene starts\n  remove my Quest from list QuestList")[0].Statement;
            Check("`remove <value> from list <thing>` parses as a list removal",
                removeRow is RemoveListRowNode removedRow && removedRow.Thing == "QuestList" &&
                removedRow.Value is VariableValue questVar && questVar.Owner == "my" && questVar.Name == "Quest");
            StatementNode rowRead = Body("when scene starts\n  set X to row 2 of list BagList")[0].Statement;
            Check("`row <n> of list <thing>` reads as one carried value in a set",
                rowRead is SetNode setRow && setRow.Value is VariableValue rowVar &&
                rowVar.Name == "row 2 of list BagList");
            ActionSpec rowAmount = Actions.Parse(Raw("jump strength row 1 of list BagList"));
            Check("a row read works in an amount position too",
                rowAmount.AmountNode is VariableValue rowAmountVar &&
                rowAmountVar.Name == "row 1 of list BagList");

            bool rowParsed = EventRuntime.TryParseListRowName("row 12 of list BagList", out int rowIndex, out string rowList);
            Check("the carried row name parses back to its row and list",
                rowParsed && rowIndex == 12 && rowList == "BagList");
            Check("ordinary names that start with `row` are not row reads",
                !EventRuntime.TryParseListRowName("row boat", out _, out _) &&
                !EventRuntime.TryParseListRowName("row 0 of list BagList", out _, out _) &&
                !EventRuntime.TryParseListRowName("Score", out _, out _));
            var listRuntime = new EventRuntime(new NullEventWorld());
            Check("a row read outside any list is empty, and creates nothing",
                listRuntime.ListRowText("BagList", 1) == "" && listRuntime.ListRowText("BagList", 0) == "");
        }

        // ---- round 2 §9.4: named blocks (`== name ==`, `run`) + audit ----
        {
            ProgramFile blocks = Parse(
                "when scene starts\n  run \"cleanup\"\n\n== cleanup ==\n  print \"done\"\n");
            Check("a named block parses under its label, and `run` names it",
                blocks.NamedBlocks.TryGetValue("cleanup", out NamedBlock cleanupBlock) &&
                cleanupBlock.Body.Count == 1 &&
                blocks.Events[0].Body[0].Statement is RunBlockNode runNode && runNode.Name == "cleanup");

            bool dupLabel = false;
            try
            {
                Parse("== cleanup ==\n  print \"a\"\n\n== Cleanup ==\n  print \"b\"\n");
            }
            catch (ParseException)
            {
                dupLabel = true;
            }
            Check("two blocks with one name (any case) fail at load", dupLabel);

            ProgramFile cyclic = Parse(
                "when scene starts\n  run \"a\"\n\n== a ==\n  run \"b\"\n\n== b ==\n  run \"a\"\n\n== orphan ==\n  print \"never\"\n");
            List<string> cycles = NamedBlockAudit.Cycles(cyclic);
            Check("a run cycle is reported as its loop",
                cycles.Count == 1 && cycles[0].Contains("a") && cycles[0].Contains("b"));
            List<string> unreachable = NamedBlockAudit.Unreachable(cyclic);
            Check("a block nothing reachable runs is unreachable; the cycle pair is not",
                unreachable.Count == 1 && unreachable[0] == "orphan");

            ProgramFile clean = Parse(
                "when scene starts\n  run \"a\"\n\n== a ==\n  print \"x\"\n  run \"b\"\n\n== b ==\n  print \"y\"\n");
            Check("a clean run chain audits clean",
                NamedBlockAudit.Cycles(clean).Count == 0 && NamedBlockAudit.Unreachable(clean).Count == 0);
        }

        // ---- GTA2 language upgrade 5: parameterized subroutines ----
        {
            ProgramFile paramParse = Parse(
                "when scene starts\n  run \"award respect\" with \"Zaibatsu\" and 5\n\n== award respect with gang and amount ==\n  add my amount to RespectZaibatsu\n");
            Check("a block header with parameters parses its parameter names",
                paramParse.NamedBlocks.TryGetValue("award respect", out NamedBlock awardBlock) &&
                awardBlock.Parameters.Count == 2 && awardBlock.Parameters[0] == "gang" &&
                awardBlock.Parameters[1] == "amount");
            Check("a `run ... with ... and ...` line parses its argument values",
                paramParse.Events[0].Body[0].Statement is RunBlockNode awardCall &&
                awardCall.Name == "award respect" && awardCall.Args.Count == 2 &&
                awardCall.Args[0] is TextValue gangText && gangText.Text == "Zaibatsu" &&
                awardCall.Args[1] is NumberValue amountValue && amountValue.Value == 5);

            ProgramFile valueCall = Parse(
                "when scene starts\n  set Bonus to run \"bonus\" with my Multiplier\n\n== bonus with m ==\n  return 500 * my m\n");
            Check("value-form `run` parses as a value node with its argument",
                valueCall.Events[0].Body[0].Statement is SetNode setBonus &&
                setBonus.Value is RunValue bonusRun && bonusRun.Name == "bonus" && bonusRun.Args.Count == 1 &&
                bonusRun.Args[0] is VariableValue bonusArg && bonusArg.Owner == "my" && bonusArg.Name == "Multiplier");
            Check("`return <value>` parses with its arithmetic",
                valueCall.NamedBlocks.TryGetValue("bonus", out NamedBlock bonusBlock) &&
                bonusBlock.Body[0].Statement is ReturnNode bonusReturn &&
                bonusReturn.Value is MathValue returnMath && returnMath.Op == '*' &&
                returnMath.Left is NumberValue returnLeft && returnLeft.Value == 500 &&
                returnMath.Right is VariableValue returnVar && returnVar.Owner == "my" && returnVar.Name == "m");

            bool returnOutside = false;
            try { Parse("when scene starts\n  return 5\n"); }
            catch (ParseException) { returnOutside = true; }
            Check("`return` outside a named block fails at load", returnOutside);

            bool returnNoValue = false;
            try { Parse("== cleanup ==\n  return\n"); }
            catch (ParseException) { returnNoValue = true; }
            Check("`return` with no value fails at load", returnNoValue);

            bool arityFew = false;
            try { Parse("when scene starts\n  run \"a\" with 1\n\n== a with x and y ==\n  print \"x\"\n"); }
            catch (ParseException) { arityFew = true; }
            Check("a call with too few values fails at load", arityFew);

            bool arityMany = false;
            try { Parse("when scene starts\n  run \"a\" with 1 and 2 and 3\n\n== a with x and y ==\n  print \"x\"\n"); }
            catch (ParseException) { arityMany = true; }
            Check("a call with too many values fails at load", arityMany);

            bool valueArity = false;
            try { Parse("when scene starts\n  set X to run \"a\" with 1\n\n== a with x and y ==\n  return 1\n"); }
            catch (ParseException) { valueArity = true; }
            Check("a value-form call with the wrong value count fails at load", valueArity);

            bool dupParam = false;
            try { Parse("== a with x and x ==\n  print \"x\"\n"); }
            catch (ParseException) { dupParam = true; }
            Check("a block header naming a parameter twice fails at load", dupParam);

            bool missingAnd = false;
            try { Parse("== a with x y ==\n  print \"x\"\n"); }
            catch (ParseException) { missingAnd = true; }
            Check("block parameters need `and` between them", missingAnd);

            bool helperArg = false;
            try { Parse("when scene starts\n  run \"a\" with min 1 and 2\n\n== a with x and y ==\n  print \"x\"\n"); }
            catch (ParseException) { helperArg = true; }
            Check("a helper word in an argument is refused with a hint", helperArg);

            bool helperArg2 = false;
            try { Parse("when scene starts\n  run \"a\" with round 2\n\n== a with x ==\n  print \"x\"\n"); }
            catch (ParseException) { helperArg2 = true; }
            Check("a single-word helper call in an argument is refused", helperArg2);

            bool arithmeticArg = false;
            try { Parse("when scene starts\n  run \"a\" with 1 + 2\n\n== a with x ==\n  print \"x\"\n"); }
            catch (ParseException) { arithmeticArg = true; }
            Check("arithmetic inside a number argument fails at load", arithmeticArg);

            bool variableArithmeticArg = false;
            try { Parse("when scene starts\n  run \"a\" with Base + 1\n\n== a with x ==\n  print \"x\"\n"); }
            catch (ParseException) { variableArithmeticArg = true; }
            Check("arithmetic after a variable inside an argument fails at load", variableArithmeticArg);

            System.Reflection.MethodInfo runBodyCheck = typeof(EventRuntime).GetMethod("RunBody",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var namedVars = new EventVariables();
            var namedRuntime = new EventRuntime(new NullEventWorld());
            var namedSheet = new SheetInstance { Variables = namedVars };
            Func<ProgramFile, EventContext> runNamedProgram = program =>
            {
                namedSheet.Program = program;
                var namedContext = new EventContext
                {
                    Runtime = namedRuntime,
                    Sheet = namedSheet,
                    Scratch = new Dictionary<string, ValueBox>(),
                };
                runBodyCheck.Invoke(namedRuntime,
                    new object[] { namedSheet, 0, program.Events[0].Body, 0, true, true, namedContext });
                return namedContext;
            };

            ProgramFile addProgram = Parse(
                "when scene starts\n  run \"award\" with 5 and 2\n\n== award with amount and other ==\n  set Total to Total + my amount * my other\n");
            namedVars.SetGlobal("Total", ValueBox.OfNumber(1));
            runNamedProgram(addProgram);
            Check("a parameterized call binds its arguments as block params",
                namedVars.GetGlobal("Total").AsNumber() == 11);

            // ---- `run ... with other` / `with me`: actor arguments (language upgrade 5) ----
            ProgramFile actorArgProgram = Parse(
                "when scene starts\n  run \"mark\" with other and me\n\n== mark with target and source ==\n  set Captured to my target\n");
            Check("`run ... with other and me` parses actor arguments",
                actorArgProgram.Events[0].Body[0].Statement is RunBlockNode actorArgCall &&
                actorArgCall.Args.Count == 2 &&
                actorArgCall.Args[0] is ActorValue otherArgValue && otherArgValue.Which == "other" &&
                actorArgCall.Args[1] is ActorValue meArgValue && meArgValue.Which == "me");

            object boundOther = new object();
            namedVars.SetGlobal("Captured", new ValueBox());
            namedSheet.Program = actorArgProgram;
            var actorArgContext = new EventContext
            {
                Runtime = namedRuntime,
                Sheet = namedSheet,
                Scratch = new Dictionary<string, ValueBox>(),
                Other = boundOther,
            };
            runBodyCheck.Invoke(namedRuntime,
                new object[] { namedSheet, 0, actorArgProgram.Events[0].Body, 0, true, true, actorArgContext });
            Check("`run ... with other` binds the calling actor as an actor value",
                namedVars.GetGlobal("Captured").Kind == ValueKind.Actor &&
                ReferenceEquals(namedVars.GetGlobal("Captured").Actor, boundOther));

            System.Reflection.MethodInfo resolveActorCheck = typeof(EventRuntime).GetMethod("ResolveActor",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Misty.GameObject boundBody = (Misty.GameObject)Activator.CreateInstance(typeof(Misty.GameObject),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { 1UL }, null);
            var actorTargetContext = new EventContext
            {
                Runtime = namedRuntime,
                Scratch = new Dictionary<string, ValueBox>(),
            };
            actorTargetContext.Scratch[EventContext.ScratchKey("target")] = ValueBox.OfActor(boundBody, "Block1");
            Check("an action target resolves a block parameter that holds an actor",
                ReferenceEquals(resolveActorCheck.Invoke(null, new object[] { actorTargetContext, "target" }), boundBody));

            var paramWorld = new TouchTagWorld();
            paramWorld.Add("Player", "", 0, 0);
            object paramBlock = paramWorld.Add("Block1", "Block", 0.2, 0);
            var paramContext = new EventContext
            {
                Runtime = new EventRuntime(paramWorld),
                Scratch = new Dictionary<string, ValueBox>(),
            };
            paramContext.Scratch[EventContext.ScratchKey("target")] = ValueBox.OfActor(paramBlock, "Block1");
            Check("a condition reads a block parameter that holds an actor",
                Conditions.Evaluate(Conditions.Parse(Cond("Player is touching target")), paramContext));

            // ---- transform fields, math helpers and `delta time` (transform task) ----
            Check("transform names parse with their axis and angle aliases",
                TransformValues.TryParseName("position y", out TransformField posField, out int posAxis) &&
                posField == TransformField.Position && posAxis == 1 &&
                TransformValues.TryParseName("rotation z", out TransformField rotField, out int rotAxis) &&
                rotField == TransformField.Rotation && rotAxis == 2 &&
                TransformValues.TryParseName("scale x", out TransformField sclField, out int sclAxis) &&
                sclField == TransformField.Scale && sclAxis == 0 &&
                TransformValues.TryParseName("yaw", out TransformField yawField, out int yawAxis) &&
                yawField == TransformField.Rotation && yawAxis == 1 &&
                TransformValues.TryParsePossessive("Tank1's position x", out string ownActor,
                    out TransformField ownField, out int ownAxis) &&
                ownActor == "Tank1" && ownField == TransformField.Position && ownAxis == 0 &&
                TransformValues.TryParsePossessive("yaw of Tank1", out string ofActor,
                    out TransformField ofField, out int ofAxis) &&
                ofActor == "Tank1" && ofField == TransformField.Rotation && ofAxis == 1);
            Check("a null actor reads 0 from every transform component",
                TransformValues.Read(null, TransformField.Position, 0) == 0 &&
                TransformValues.Read(null, TransformField.Rotation, 1) == 0 &&
                TransformValues.Read(null, TransformField.Scale, 2) == 0);

            ProgramFile transformProgram = Parse(
                "when scene starts\n" +
                "  set my position x to 1\n" +
                "  set my yaw to 45\n" +
                "  set my scale z to 2\n" +
                "  set A to my position x + 2\n" +
                "  set B to Tank1's position x\n" +
                "  set C to position y of Tank1\n" +
                "  set D to other's rotation y\n" +
                "  set E to delta time\n");
            Check("my position/rotation/scale parse as transform targets",
                transformProgram.Events[0].Body[0].Statement is SetNode posSet &&
                posSet.Target.Owner == "my" && posSet.Target.Name == "position x" &&
                transformProgram.Events[0].Body[1].Statement is SetNode yawSet &&
                yawSet.Target.Owner == "my" && yawSet.Target.Name == "yaw" &&
                transformProgram.Events[0].Body[2].Statement is SetNode scaleSet &&
                scaleSet.Target.Owner == "my" && scaleSet.Target.Name == "scale z");
            Check("a transform component works inside a set expression",
                transformProgram.Events[0].Body[3].Statement is SetNode posAdd &&
                posAdd.Op == '+' && posAdd.Value is VariableValue posRead &&
                posRead.Owner == "my" && posRead.Name == "position x" &&
                posAdd.Right is NumberValue posTwo && posTwo.Value == 2);
            Check("cross-actor transform reads parse both shapes",
                transformProgram.Events[0].Body[4].Statement is SetNode fromActor &&
                fromActor.Value is VariableValue actorPos && actorPos.Owner == "Tank1" &&
                actorPos.Name == "position x" &&
                transformProgram.Events[0].Body[5].Statement is SetNode ofActorSet &&
                ofActorSet.Value is VariableValue actorPosY && actorPosY.Owner == "" &&
                actorPosY.Name == "position y of Tank1" &&
                transformProgram.Events[0].Body[6].Statement is SetNode otherRot &&
                otherRot.Value is VariableValue otherRotY && otherRotY.Owner == "other" &&
                otherRotY.Name == "rotation y");
            var deltaRuntime = new EventRuntime(new NullEventWorld()) { DeltaTime = 0.25 };
            var deltaContext = new EventContext
            {
                Runtime = deltaRuntime,
                Sheet = new SheetInstance { Variables = new EventVariables() },
            };
            Check("delta time parses and reads the runtime's scaled tick step",
                transformProgram.Events[0].Body[7].Statement is SetNode deltaSet &&
                deltaSet.Value is VariableValue deltaVar && deltaVar.Owner == "" &&
                deltaVar.Name == "delta time" &&
                System.Math.Abs(deltaContext.Evaluate(deltaSet.Value).AsNumber() - 0.25) < 1e-12);

            ProgramFile mathProgram = Parse(
                "when scene starts\n" +
                "  set A to sqrt(16)\n" +
                "  set B to sqrt 16\n" +
                "  set C to atan2(1, 0)\n" +
                "  set D to atan2 1 and 0\n" +
                "  set E to sin(30) + cos(60) + lerp(0, 10, 0.5) + sqrt(9)\n");
            var mathContext = new EventContext
            {
                Runtime = new EventRuntime(new NullEventWorld()),
                Sheet = new SheetInstance { Variables = new EventVariables() },
            };
            Func<int, double> mathValue = index =>
                mathContext.Evaluate(((SetNode)mathProgram.Events[0].Body[index].Statement).Value).AsNumber();
            Check("sqrt, atan2 and lerp work in word and call form",
                System.Math.Abs(mathValue(0) - 4) < 1e-9 && System.Math.Abs(mathValue(1) - 4) < 1e-9 &&
                System.Math.Abs(mathValue(2) - 90) < 1e-9 && System.Math.Abs(mathValue(3) - 90) < 1e-9 &&
                System.Math.Abs(mathValue(4) - 9) < 1e-9);
            Check("a helper call parses inside an if comparison",
                Conditions.Parse(Cond("A is higher than atan2(1, 0)")).Right is HelperValue condAtan &&
                condAtan.Kind == ValueHelper.Atan2);
            var condMathVars = new EventVariables();
            condMathVars.SetGlobal("A", ValueBox.OfNumber(100));
            var condMathContext = new EventContext
            {
                Runtime = new EventRuntime(new NullEventWorld()),
                Sheet = new SheetInstance { Variables = condMathVars },
            };
            Check("atan2(...) evaluates in an if comparison",
                Conditions.Evaluate(Conditions.Parse(Cond("A is higher than atan2(1, 0)")), condMathContext));

            // ---- facing / relative geometry conditions and values (GTA2 gameplay trigger upgrade) ----
            ConditionNode behindCond = Conditions.Parse(Cond("me is behind Guard"));
            ConditionNode inFrontCond = Conditions.Parse(Cond("me is in front of Guard"));
            ConditionNode facingCond = Conditions.Parse(Cond("me is facing Guard"));
            ConditionNode facingAwayCond = Conditions.Parse(Cond("me is facing away from Guard"));
            ConditionNode otherBehindCond = Conditions.Parse(Cond("other is behind me"));
            ConditionNode notBehindCond = Conditions.Parse(Cond("me is not behind Guard"));
            ConditionNode nearestFacingCond = Conditions.Parse(Cond("me is facing nearest Enemy"));
            Check("facing conditions parse their shapes",
                behindCond.Kind == ConditionKind.Behind && behindCond.Subject == "me" &&
                behindCond.Thing == "Guard" && !behindCond.Negated &&
                inFrontCond.Kind == ConditionKind.InFrontOf && inFrontCond.Thing == "Guard" &&
                facingCond.Kind == ConditionKind.Facing && facingCond.Thing == "Guard" &&
                facingAwayCond.Kind == ConditionKind.FacingAway && facingAwayCond.Thing == "Guard" &&
                otherBehindCond.Kind == ConditionKind.Behind && otherBehindCond.Subject == "other" &&
                otherBehindCond.Thing == "me" &&
                notBehindCond.Kind == ConditionKind.Behind && notBehindCond.Negated &&
                nearestFacingCond.Kind == ConditionKind.Facing && nearestFacingCond.Thing == "nearest Enemy");
            Check("angle to is a signed bearing from the forward (positive right)",
                Math.Abs(FacingGeometry.AngleTo(0, 0, 0, 0, 5)) < 1e-9 &&
                Math.Abs(FacingGeometry.AngleTo(0, 0, 0, 5, 0) - 90) < 1e-9 &&
                Math.Abs(FacingGeometry.AngleTo(0, 0, 0, 0, -5) - 180) < 1e-9 &&
                Math.Abs(FacingGeometry.AngleTo(0, 0, 0, -5, 0) + 90) < 1e-9 &&
                Math.Abs(FacingGeometry.AngleTo(0, 0, 90, 5, 0)) < 1e-9 &&
                FacingGeometry.AngleTo(2, 2, 45, 2, 2) == 0);
            Check("forward follows yaw (0 = +Z, positive turns right)",
                FacingGeometry.IsBehind(0, -3, 0, 0, 0) && !FacingGeometry.IsBehind(0, 3, 0, 0, 0) &&
                FacingGeometry.IsInFrontOf(0, 3, 0, 0, 0) &&
                FacingGeometry.IsInFrontOf(3, 0, 0, 0, 90) &&
                FacingGeometry.IsFacing(0, 0, 0, 0, 3) &&
                FacingGeometry.IsFacingAway(0, 0, 0, 0, -3) &&
                !FacingGeometry.IsFacing(0, 0, 90, 0, 3));

            var facingWorld = new FacingWorld();
            facingWorld.Add("Player", 0, -3, 0);
            facingWorld.Add("Guard", 0, 0, 0);
            facingWorld.Add("Front", 0, 3, 0);
            facingWorld.Add("Away", 0, -5, 180);
            var facingRuntime = new EventRuntime(facingWorld) { CapturedWarnings = new List<string>() };
            var facingContext = new EventContext
            {
                Runtime = facingRuntime,
                Sheet = new SheetInstance { Variables = new EventVariables() },
            };
            Check("behind and in front of read the target's facing",
                Conditions.Evaluate(Conditions.Parse(Cond("Player is behind Guard")), facingContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("Player is in front of Guard")), facingContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("Front is in front of Guard")), facingContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("Player is not in front of Guard")), facingContext));
            Check("facing and facing away read the subject's own forward",
                Conditions.Evaluate(Conditions.Parse(Cond("Player is facing Guard")), facingContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("Player is facing away from Guard")), facingContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("Away is facing away from Guard")), facingContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("Away is not facing Guard")), facingContext));
            Check("a facing condition with no target or the same actor reads false, its negation true",
                !Conditions.Evaluate(Conditions.Parse(Cond("Player is behind Nobody")), facingContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("Player is not behind Nobody")), facingContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("Guard is behind Guard")), facingContext));

            Misty.GameObject facingMe = (Misty.GameObject)Activator.CreateInstance(typeof(Misty.GameObject),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { 11UL }, null);
            facingWorld.Track(facingMe, 0, 0, 0, 0, 1.5);
            object facingEnemy = facingWorld.Add("Enemy", 3, 4, 0);
            facingWorld.Track(facingEnemy, 3, 2, 4, 0, 0);
            var facingValueContext = new EventContext
            {
                Runtime = facingRuntime,
                Me = facingMe,
                Sheet = new SheetInstance { Variables = new EventVariables() },
            };
            ProgramFile relativeProgram = Parse(
                "when scene starts\n" +
                "  set my D to distance to Enemy\n" +
                "  set my A to angle to Enemy + 360\n" +
                "  set my H to height above ground\n" +
                "  set my X to position x of nearest Enemy\n" +
                "  set my Z to position z of Enemy\n" +
                "  if distance to Enemy is lower than 10\n" +
                "    set my Near to 1\n" +
                "  if me is behind Guard\n" +
                "    set my Behind to 1\n");
            SetNode relDist = relativeProgram.Events[0].Body[0].Statement as SetNode;
            SetNode relAngle = relativeProgram.Events[0].Body[1].Statement as SetNode;
            SetNode relHeight = relativeProgram.Events[0].Body[2].Statement as SetNode;
            SetNode relPosX = relativeProgram.Events[0].Body[3].Statement as SetNode;
            SetNode relPosZ = relativeProgram.Events[0].Body[4].Statement as SetNode;
            VariableValue relDistVar = relDist != null ? relDist.Value as VariableValue : null;
            VariableValue relAngleVar = relAngle != null ? relAngle.Value as VariableValue : null;
            VariableValue relHeightVar = relHeight != null ? relHeight.Value as VariableValue : null;
            VariableValue relPosXVar = relPosX != null ? relPosX.Value as VariableValue : null;
            VariableValue relPosZVar = relPosZ != null ? relPosZ.Value as VariableValue : null;
            Check("relative values parse in set lines and if lines",
                relDistVar != null && relDistVar.Owner == "" && relDistVar.Name == "distance to Enemy" &&
                relAngleVar != null && relAngleVar.Name == "angle to Enemy" && relAngle.Op == '+' &&
                relHeightVar != null && relHeightVar.Name == "height above ground" &&
                relPosXVar != null && relPosXVar.Name == "position x of nearest Enemy" &&
                relPosZVar != null && relPosZVar.Name == "position z of Enemy");
            Check("relative values read live from the world pose",
                Math.Abs(facingValueContext.Evaluate(relDistVar).AsNumber() - 5.0) < 1e-9 &&
                Math.Abs(facingValueContext.Evaluate(relAngleVar).AsNumber() -
                    Math.Atan2(3.0, 4.0) * 180.0 / Math.PI) < 1e-9 &&
                Math.Abs(facingValueContext.Evaluate(relHeightVar).AsNumber() - 1.5) < 1e-9 &&
                Math.Abs(facingValueContext.Evaluate(relPosZVar).AsNumber() - 4.0) < 1e-9 &&
                Math.Abs(facingValueContext.Evaluate(new VariableValue { Name = "position y of Enemy" }).AsNumber() - 2.0) < 1e-9);
            Check("relative values and conditions evaluate in comparisons",
                Conditions.Evaluate(Conditions.Parse(Cond("distance to Enemy is lower than 10")), facingValueContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("distance to Enemy is lower than 5")), facingValueContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("distance to Nobody is lower than 5")), facingValueContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("position x of Enemy is 3")), facingValueContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("angle to Enemy is higher than 30")), facingValueContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("height above ground is 1.5")), facingValueContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("me is facing Enemy")), facingValueContext));

            // ---- `turn toward <thing> [at <deg/s>]` (optional transform task convenience) ----
            ActionSpec turnAt = Actions.Parse(Raw("turn toward Player at 90"));
            ActionSpec turnNearest = Actions.Parse(Raw("turn toward nearest Enemy"));
            ActionSpec turnPlain = Actions.Parse(Raw("turn toward Tank1"));
            ActionSpec turnValue = Actions.Parse(Raw("turn toward Player at my TurnRate"));
            ActionSpec turnByStill = Actions.Parse(Raw("turn by 90 on grid"));
            Check("turn toward parses its target and optional at rate",
                turnAt.Verb == ActionVerb.TurnToward && turnAt.Thing == "Player" &&
                turnAt.HasNumber && System.Math.Abs(turnAt.Number - 90) < 1e-12 &&
                turnNearest.Verb == ActionVerb.TurnToward && turnNearest.Thing == "nearest Enemy" &&
                turnPlain.Verb == ActionVerb.TurnToward && turnPlain.Thing == "Tank1" &&
                !turnPlain.HasNumber && turnPlain.AmountNode == null &&
                turnValue.Verb == ActionVerb.TurnToward && turnValue.AmountNode is VariableValue turnRateVar &&
                turnRateVar.Owner == "my" && turnRateVar.Name == "TurnRate" &&
                turnByStill.Verb == ActionVerb.Turn && turnByStill.OnGrid);
            bool faceTurned = TurnToward.Step(new Misty.Vector3(0f, 0f, 0f), new Misty.Vector3(0f, 0f, 10f),
                90, 0, TurnToward.DefaultRate, 0.5, out double towardZ_Yaw, out double towardZ_Pitch);
            bool towardX = TurnToward.Step(new Misty.Vector3(0f, 0f, 0f), new Misty.Vector3(10f, 0f, 0f),
                0, 0, TurnToward.DefaultRate, 0.5, out double towardX_Yaw, out double towardX_Pitch);
            bool towardUp = TurnToward.Step(new Misty.Vector3(0f, 0f, 0f), new Misty.Vector3(0f, 10f, 10f),
                0, 0, TurnToward.DefaultRate, 0.5, out double towardUp_Yaw, out double towardUp_Pitch);
            Check("turn toward points yaw at the target and pitches up at a higher target",
                faceTurned && System.Math.Abs(towardZ_Yaw) < 1e-6 && System.Math.Abs(towardZ_Pitch) < 1e-6 &&
                towardX && System.Math.Abs(towardX_Yaw - 90) < 1e-6 && System.Math.Abs(towardX_Pitch) < 1e-6 &&
                towardUp && System.Math.Abs(towardUp_Pitch + 45) < 1e-6);
            TurnToward.Step(new Misty.Vector3(0f, 0f, 0f), new Misty.Vector3(10f, 0f, 0f),
                0, 0, 60, 0.5, out double limitedYaw, out double limitedPitch);
            TurnToward.Step(new Misty.Vector3(0f, 0f, 0f), new Misty.Vector3(0f, 100f, 0f),
                0, 0, 5000, 1.0, out double upYaw, out double upPitch);
            Check("turn toward steps at the rate and stops pitch at 89 degrees",
                System.Math.Abs(limitedYaw - 30) < 1e-6 && System.Math.Abs(limitedPitch) < 1e-6 &&
                System.Math.Abs(upYaw) < 1e-6 && System.Math.Abs(upPitch + 89) < 1e-6);
            double wrapX = System.Math.Sin(-170.0 * System.Math.PI / 180.0) * 10.0;
            double wrapZ = System.Math.Cos(-170.0 * System.Math.PI / 180.0) * 10.0;
            TurnToward.Step(new Misty.Vector3(0f, 0f, 0f), new Misty.Vector3((float)wrapX, 0f, (float)wrapZ),
                170, 0, 40, 0.25, out double wrapYaw, out double wrapPitch);
            TurnToward.Step(new Misty.Vector3(0f, 0f, 0f), new Misty.Vector3(10f, 0f, 0f),
                0, 0, 0, 1.0, out double zeroRateYaw, out double zeroRatePitch);
            Check("turn toward takes the short way around yaw and holds facing at rate 0",
                System.Math.Abs(System.Math.Abs(wrapYaw) - 180) < 1e-6 &&
                System.Math.Abs(zeroRateYaw) < 1e-6 && System.Math.Abs(zeroRatePitch) < 1e-6 &&
                !TurnToward.Step(new Misty.Vector3(1f, 2f, 3f), new Misty.Vector3(1f, 2f, 3f),
                    45, 10, 90, 0.5, out double sameYaw, out double samePitch) &&
                System.Math.Abs(sameYaw - 45) < 1e-9 && System.Math.Abs(samePitch - 10) < 1e-9);
            Misty.GameObject turnKeeper = (Misty.GameObject)Activator.CreateInstance(typeof(Misty.GameObject),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { 1UL }, null);
            var positionWriteSheet = new SheetInstance
            {
                TurnTarget = turnKeeper,
                TurnRate = 120,
                Wander = Wanderer.Start(1, 0),
                Still = true,
                FaceTarget = turnKeeper,
            };
            EventRuntime.ClearMotionForTransformWrite(positionWriteSheet, TransformField.Position);
            Check("a position write keeps the turn toward tracker and drops the other motion",
                ReferenceEquals(positionWriteSheet.TurnTarget, turnKeeper) &&
                System.Math.Abs(positionWriteSheet.TurnRate - 120) < 1e-12 &&
                positionWriteSheet.Wander == null && !positionWriteSheet.Still &&
                positionWriteSheet.FaceTarget == null);
            var rotationWriteSheet = new SheetInstance
            {
                TurnTarget = turnKeeper,
                TurnRate = 120,
                Wander = Wanderer.Start(1, 0),
            };
            EventRuntime.ClearMotionForTransformWrite(rotationWriteSheet, TransformField.Rotation);
            Check("a rotation write drops the turn toward tracker",
                rotationWriteSheet.TurnTarget == null && rotationWriteSheet.Wander == null);

            namedSheet.Program = addProgram;
            var restoreContext = new EventContext
            {
                Runtime = namedRuntime,
                Sheet = namedSheet,
                Scratch = new Dictionary<string, ValueBox>(),
            };
            restoreContext.Scratch[EventContext.ScratchKey("amount")] = ValueBox.OfNumber(99);
            namedVars.SetGlobal("Total", ValueBox.OfNumber(1));
            runBodyCheck.Invoke(namedRuntime,
                new object[] { namedSheet, 0, addProgram.Events[0].Body, 0, true, true, restoreContext });
            Check("a call restores the caller's own scratch entry for a parameter name",
                restoreContext.Scratch.TryGetValue(EventContext.ScratchKey("amount"), out ValueBox restored) &&
                restored.AsNumber() == 99 && namedVars.GetGlobal("Total").AsNumber() == 11);

            ProgramFile bonusProgram = Parse(
                "when scene starts\n  set Result to run \"bonus\" with 4\n\n== bonus with base ==\n  set my base to my base + 1\n  return my base * 10\n");
            namedVars.SetGlobal("Result", ValueBox.OfNumber(-1));
            runNamedProgram(bonusProgram);
            Check("a value-form `run` returns the block's `return` value and params are writable",
                namedVars.GetGlobal("Result").AsNumber() == 50);

            ProgramFile shadowProgram = Parse(
                "when scene starts\n  set Base to 3\n  set Result to run \"double\" with Base\n\n== double with Base ==\n  return my Base * 2\n");
            namedVars.SetGlobal("Base", ValueBox.OfNumber(3));
            namedVars.SetGlobal("Result", ValueBox.OfNumber(-1));
            runNamedProgram(shadowProgram);
            Check("a call reads the caller's variable before its param shadows the name",
                namedVars.GetGlobal("Result").AsNumber() == 6 &&
                namedVars.GetGlobal("Base").AsNumber() == 3);

            ProgramFile noReturn = Parse(
                "when scene starts\n  set Result to run \"nothing\"\n\n== nothing ==\n  set Side to 7\n");
            namedVars.SetGlobal("Side", ValueBox.OfNumber(0));
            namedVars.SetGlobal("Result", ValueBox.OfNumber(-1));
            runNamedProgram(noReturn);
            Check("a value-form `run` of a block with no `return` gives 0",
                namedVars.GetGlobal("Result").AsNumber() == 0 && namedVars.GetGlobal("Side").AsNumber() == 7);

            ProgramFile discard = Parse(
                "when scene starts\n  run \"early\"\n  set After to 1\n\n== early ==\n  return 5\n");
            namedVars.SetGlobal("After", ValueBox.OfNumber(0));
            runNamedProgram(discard);
            Check("a statement `run` discards `return` and the caller continues",
                namedVars.GetGlobal("After").AsNumber() == 1);

            ProgramFile valueAudit = Parse(
                "when scene starts\n  set X to run \"helper\"\n\n== helper ==\n  return 1\n");
            Check("a block called only as a value is reachable for the audit",
                NamedBlockAudit.Unreachable(valueAudit).Count == 0);

            Check("the value-form wait/stop warnings say the call gives 0",
                EventRuntime.RunValueWaitWarning.Contains("wait") && EventRuntime.RunValueWaitWarning.Contains("0") &&
                EventRuntime.RunValueStopWarning.Contains("stop this event") && EventRuntime.RunValueStopWarning.Contains("0"));

            // Headless warnings: CapturedWarnings keeps WarnOnce away from the native log, so
            // the refused wait/stop path runs in the harness without crashing.
            var waitLog = new List<string>();
            var waitRuntime = new EventRuntime(new NullEventWorld()) { CapturedWarnings = waitLog };
            var waitSheet = new SheetInstance { Variables = new EventVariables() };
            ProgramFile waitProgram = Parse(
                "when scene starts\n  set Result to run \"pause\"\n  set After to 1\n\n== pause ==\n  wait 1 seconds\n  return 5\n");
            waitSheet.Program = waitProgram;
            Func<EventContext> runWaitProgram = () =>
            {
                var waitContext = new EventContext
                {
                    Runtime = waitRuntime,
                    Sheet = waitSheet,
                    Scratch = new Dictionary<string, ValueBox>(),
                };
                runBodyCheck.Invoke(waitRuntime,
                    new object[] { waitSheet, 0, waitProgram.Events[0].Body, 0, true, true, waitContext });
                return waitContext;
            };
            waitSheet.Variables.SetGlobal("Result", ValueBox.OfNumber(-1));
            waitSheet.Variables.SetGlobal("After", ValueBox.OfNumber(0));
            runWaitProgram();
            Check("a value-form `run` with `wait` warns once, gives 0 and the caller continues",
                waitSheet.Variables.GetGlobal("Result").AsNumber() == 0 &&
                waitSheet.Variables.GetGlobal("After").AsNumber() == 1 &&
                waitLog.Count == 1 && waitLog[0].Contains("wait") && waitLog[0].Contains("0"));
            waitSheet.Variables.SetGlobal("Result", ValueBox.OfNumber(-1));
            waitSheet.Variables.SetGlobal("After", ValueBox.OfNumber(0));
            runWaitProgram();
            Check("a second value-form `run` with `wait` still gives 0 and does not warn again",
                waitSheet.Variables.GetGlobal("Result").AsNumber() == 0 &&
                waitSheet.Variables.GetGlobal("After").AsNumber() == 1 && waitLog.Count == 1);

            var stopLog = new List<string>();
            var stopRuntime = new EventRuntime(new NullEventWorld()) { CapturedWarnings = stopLog };
            var stopSheet = new SheetInstance { Variables = new EventVariables() };
            ProgramFile stopProgram = Parse(
                "when scene starts\n  set Result to run \"halt\"\n  set After to 1\n\n== halt ==\n  stop this event\n  return 5\n");
            stopSheet.Program = stopProgram;
            Func<EventContext> runStopProgram = () =>
            {
                var stopContext = new EventContext
                {
                    Runtime = stopRuntime,
                    Sheet = stopSheet,
                    Scratch = new Dictionary<string, ValueBox>(),
                };
                runBodyCheck.Invoke(stopRuntime,
                    new object[] { stopSheet, 0, stopProgram.Events[0].Body, 0, true, true, stopContext });
                return stopContext;
            };
            stopSheet.Variables.SetGlobal("Result", ValueBox.OfNumber(-1));
            stopSheet.Variables.SetGlobal("After", ValueBox.OfNumber(0));
            runStopProgram();
            Check("a value-form `run` with `stop this event` warns once, gives 0 and the caller continues",
                stopSheet.Variables.GetGlobal("Result").AsNumber() == 0 &&
                stopSheet.Variables.GetGlobal("After").AsNumber() == 1 &&
                stopLog.Count == 1 && stopLog[0].Contains("stop this event") && stopLog[0].Contains("0"));
            stopSheet.Variables.SetGlobal("Result", ValueBox.OfNumber(-1));
            stopSheet.Variables.SetGlobal("After", ValueBox.OfNumber(0));
            runStopProgram();
            Check("a second value-form `run` with `stop this event` still gives 0 and does not warn again",
                stopSheet.Variables.GetGlobal("Result").AsNumber() == 0 &&
                stopSheet.Variables.GetGlobal("After").AsNumber() == 1 && stopLog.Count == 1);
        }

        // ---- GTA2 language upgrade 7: helper/expression call sugar ----
        {
            Func<string, ValueNode> setLineValue = line =>
            {
                ProgramFile file = Parse("when scene starts\n  " + line + "\n");
                var set = (SetNode)file.Events[0].Body[0].Statement;
                if (set.Op != '\0')
                    return new MathValue { Line = set.Line, Left = set.Value, Op = set.Op, Right = set.Right };
                return set.Value;
            };
            VariableResolver helperResolve = v =>
            {
                switch (v.Name)
                {
                    case "A": return ValueBox.OfNumber(10);
                    case "B": return ValueBox.OfNumber(20);
                    case "WantedLevel": return ValueBox.OfNumber(5);
                    case "TextA": return ValueBox.OfText("Gold: ");
                }
                return ValueBox.OfNumber(0);
            };
            Func<string, ValueBox> evalSetLine = line =>
                ValueEvaluator.Evaluate(setLineValue(line), helperResolve);
            Func<string, double> evalSetNumber = line => evalSetLine(line).AsNumber();
            Func<string, bool> badSetLine = line =>
            {
                try
                {
                    setLineValue(line);
                    return false;
                }
                catch (ParseException)
                {
                    return true;
                }
            };

            Check("word helper operands take inline arithmetic",
                evalSetNumber("set X to clamp WantedLevel + 1 to 0 and 4") == 4 &&
                evalSetNumber("set X to min A + 5 and B * 2") == 15 &&
                evalSetNumber("set X to max A * 3 and B + 1") == 30);
            Check("inline arithmetic in a helper operand keeps `*` before `+`",
                evalSetNumber("set X to round A + B * 2") == 50);
            Check("word helpers still nest with arithmetic operands",
                evalSetNumber("set X to clamp min A + 5 and B to 0 and 12") == 12 &&
                evalSetNumber("set X to clamp max(A, B) + 1 to 0 and 100") == 21);
            Check("the last word-helper operand takes the arithmetic after it",
                evalSetNumber("set X to clamp WantedLevel to 0 and 6 + 1") == 5);

            Check("function-call helper syntax parses and evaluates",
                evalSetNumber("set X to clamp(WantedLevel + 1, 0, 4)") == 4 &&
                evalSetNumber("set X to min(A, B)") == 10 &&
                evalSetNumber("set X to max(A, B)") == 20 &&
                evalSetNumber("set X to round(A / 4)") == 3 &&
                evalSetNumber("set X to floor(A / 4)") == 2 &&
                evalSetNumber("set X to ceil(A / 4)") == 3 &&
                evalSetNumber("set X to abs(0 - 7)") == 7);
            Check("call helpers nest and allow spaces around the parentheses",
                evalSetNumber("set X to clamp(min(A + 15, B), 0, 12)") == 12 &&
                evalSetNumber("set X to clamp ( A + 1 , 0 , 4 )") == 4);
            Check("parentheses group a whole value expression",
                evalSetNumber("set X to (A + B) * 2") == 60 &&
                evalSetNumber("set X to ((A + B)) * 2") == 60 &&
                evalSetNumber("set X to (A + B) * (B - A)") == 300);
            Check("a grouped `+` still joins text", evalSetLine("set X to (TextA + \"done\")").AsText() == "Gold: done");

            Check("a call helper with too few values fails at load", badSetLine("set X to clamp(1, 2)"));
            Check("a call helper with too many values fails at load", badSetLine("set X to clamp(1, 2, 3, 4)"));
            Check("a call helper with an empty value after a comma fails at load", badSetLine("set X to min(A, )"));
            Check("a call helper missing its `)` fails at load", badSetLine("set X to clamp(A, 0, 6"));
            Check("a grouping `(` that never closes fails at load", badSetLine("set X to (A + 1"));
            Check("a comma inside grouping parentheses fails at load", badSetLine("set X to (A, B)"));
            Check("a `)` with no `(` fails at load", badSetLine("set X to )"));
            Check("more than three operators in a helper operand fails at load",
                badSetLine("set X to min A + 1 + 2 + 3 + 4 and B"));
            bool callHelperInRunArg = false;
            try { Parse("when scene starts\n  run \"a\" with clamp(1, 0, 2)\n\n== a with x ==\n  print \"x\"\n"); }
            catch (ParseException) { callHelperInRunArg = true; }
            Check("a call helper in a `run` argument fails at load", callHelperInRunArg);
        }

        // ---- round 2 §10.5: parameterised camera follow (`at height`, `depth`) ----
        {
            ActionSpec heightDepth = Actions.Parse(Raw("camera follow me at height 2 depth 7"));
            Check("`camera follow me at height 2 depth 7` parses both named axes",
                heightDepth.Verb == ActionVerb.CameraFollow && heightDepth.Thing == "me" &&
                heightDepth.HasFollowHeight && heightDepth.FollowHeight == 2 &&
                heightDepth.HasFollowDepth && heightDepth.FollowDepth == 7 &&
                !heightDepth.HasOffset);
            ActionSpec reversed = Actions.Parse(Raw("camera follows Player depth 7 at height 2"));
            Check("the named axes read in either order",
                reversed.HasFollowHeight && reversed.FollowHeight == 2 &&
                reversed.HasFollowDepth && reversed.FollowDepth == 7);
            ActionSpec xyz = Actions.Parse(Raw("camera follows Player by 1 5 -8"));
            Check("the xyz offset form still parses as before",
                xyz.Verb == ActionVerb.CameraFollow && xyz.HasOffset &&
                xyz.OffsetX == 1 && xyz.OffsetY == 5 && xyz.OffsetZ == -8 &&
                !xyz.HasFollowHeight && !xyz.HasFollowDepth);
        }

        // ---- split camera: layout rules and parse shapes ----
        {
            ActionSpec splitVertical = Actions.Parse(Raw("camera split vertical"));
            Check("`camera split vertical` parses the columns layout",
                splitVertical.Verb == ActionVerb.CameraSplit && splitVertical.Dir == "vertical");
            ActionSpec splitRows = Actions.Parse(Raw("camera split horizontal"));
            Check("`camera split horizontal` parses the rows layout",
                splitRows.Verb == ActionVerb.CameraSplit && splitRows.Dir == "horizontal");
            ActionSpec splitOff = Actions.Parse(Raw("camera split off"));
            Check("`camera split off` parses", splitOff.Verb == ActionVerb.CameraSplitOff);
            Check("the vertical split is two columns",
                SplitCamera.TryLayout("vertical", out ViewRect colLeft, out ViewRect colRight) &&
                colLeft.X == 0 && colLeft.Y == 0 && colLeft.Width == 0.5 && colLeft.Height == 1 &&
                colRight.X == 0.5 && colRight.Y == 0 && colRight.Width == 0.5 && colRight.Height == 1);
            Check("the horizontal split is two rows",
                SplitCamera.TryLayout("horizontal", out ViewRect rowTop, out ViewRect rowBottom) &&
                rowTop.X == 0 && rowTop.Y == 0.5 && rowTop.Width == 0.5 && rowTop.Height == 1 &&
                rowBottom.X == 0 && rowBottom.Y == 0 && rowBottom.Width == 0.5 && rowBottom.Height == 0.5);
            SplitCamera.TryLayout("vertical", out ViewRect splitL, out ViewRect splitR);
            Check("a pointer picks the left or right column",
                SplitCamera.ViewForPoint(100, 300, 800, 600, splitL, splitR) == 1 &&
                SplitCamera.ViewForPoint(600, 300, 800, 600, splitL, splitR) == 2 &&
                SplitCamera.ViewForPoint(-5, 300, 800, 600, splitL, splitR) == 0);
            SplitCamera.TryLayout("horizontal", out ViewRect splitT, out ViewRect splitB);
            Check("a pointer picks the top or bottom row",
                SplitCamera.ViewForPoint(400, 500, 800, 600, splitT, splitB) == 1 &&
                SplitCamera.ViewForPoint(400, 100, 800, 600, splitT, splitB) == 2);
            Check("a zero screen size has no view",
                SplitCamera.ViewForPoint(0, 0, 0, 0, splitL, splitR) == 0);
        }

        // ---- 62f: AssetNames, DistanceValue, SpawnNames, GameFile, KeyboardDefaults/KeyboardFile ----
        {
            Check("an asset key drops the folder, the audio suffix and the case",
                AssetNames.Key("sounds/hurt.wav") == "hurt");
            Check("a Windows path and an upper-case suffix give the same key",
                AssetNames.Key("Content\\Hurt.WAV") == "hurt");
            Check("the .flax wrapper comes off before the suffix is read", AssetNames.Key("walk.flax") == "walk");
            Check("a blank name has no key", AssetNames.Key("   ") == "");
            Check("a bare name is its own key, lowered", AssetNames.Key("Hurt") == "hurt");

            var suffixes = new List<string>(AssetNames.Suffixes("bge dragon animation walk"));
            Check("the suffixes run from the whole key to its last word",
                suffixes.Count == 4 && suffixes[0] == "bge dragon animation walk" && suffixes[3] == "walk");
            Check("a key with no space has one suffix",
                new List<string>(AssetNames.Suffixes("walk")).Count == 1);
            Check("no key has no suffix", new List<string>(AssetNames.Suffixes("")).Count == 0);
        }
        {
            var byNumber = new List<Token>
            {
                new Token { Type = TokenType.Word, Text = "by" },
                new Token { Type = TokenType.Number, Text = "40", Number = 40 },
            };
            DistanceValue.Reading literal = DistanceValue.Read(byNumber, 0);
            Check("a literal distance reads as its number", !literal.IsVariable && literal.Number == 40);
            Check("a qualifier with nothing after it reads as 0",
                !DistanceValue.Read(byNumber, 5).IsVariable && DistanceValue.Read(byNumber, 5).Number == 0);

            var byMine = new List<Token>
            {
                new Token { Type = TokenType.Word, Text = "by" },
                new Token { Type = TokenType.Word, Text = "my" },
                new Token { Type = TokenType.Word, Text = "Reach" },
            };
            DistanceValue.Reading own = DistanceValue.Read(byMine, 0);
            Check("`by my Reach` names the actor's own variable",
                own.IsVariable && own.Owner == "my" && own.Name == "Reach");

            var byName = new List<Token>
            {
                new Token { Type = TokenType.Word, Text = "by" },
                new Token { Type = TokenType.Word, Text = "Sight" },
            };
            DistanceValue.Reading named = DistanceValue.Read(byName, 0);
            Check("a bare name is a global", named.IsVariable && named.Owner == "global" && named.Name == "Sight");

            var reachVars = new EventVariables();
            reachVars.SetLocal(unit, "Reach", ValueBox.OfNumber(3.5));
            reachVars.SetGlobal("Sight", ValueBox.OfNumber(9));
            Check("a live read follows the actor's own variable",
                DistanceValue.Resolve("my", "Reach", reachVars, unit) == 3.5);
            Check("an unset variable reads 0", DistanceValue.Resolve("my", "Nothing", reachVars, unit) == 0);
            Check("a global read answers the global",
                DistanceValue.Resolve("global", "Sight", reachVars, unit) == 9);
            Check("a literal has no variable to resolve",
                DistanceValue.Resolve("", "Sight", reachVars, unit) == 0);
        }
        {
            Check("a free name is used as it is", SpawnNames.Unique("Hero", _ => false) == "Hero");
            Check("a taken name takes the next number",
                SpawnNames.Unique("Hero", name => name == "Hero") == "Hero 2");
            Check("a taken 2 goes on to 3",
                SpawnNames.Unique("Hero", name => name == "Hero" || name == "Hero 2") == "Hero 3");
            Check("an empty name becomes Spawned", SpawnNames.Unique("  ", _ => false) == "Spawned");
        }
        {
            Check("the .events suffix comes off a game file name",
                GameFile.Normalize("rpg_game.events") == "rpg_game");
            Check("quotes and spaces are trimmed", GameFile.Normalize("  \"rpg_game\" ") == "rpg_game");
            Check("a blank game file name is the default", GameFile.Normalize("") == GameFile.Default);

            var gameVars = new EventVariables();
            Check("an unset GameFile global reads as the default", GameFile.NameFrom(gameVars) == "Game");
            gameVars.SetGlobal("GameFile", ValueBox.OfText("rpg_game.events"));
            Check("the written name is the configured sheet", GameFile.NameFrom(gameVars) == "rpg_game");
            Check("a file name in any case is that sheet", GameFile.IsGlobalSheet("RPG_Game", gameVars));
            Check("an actor named after the sheet is the global sheet",
                GameFile.IsGlobalActorName("rpg_game", gameVars));
            Check("another file name is not the global sheet", !GameFile.IsGlobalSheet("Player", gameVars));
            Check("the GameFile variable answers its own name", GameFile.IsVariableName("gamefile"));
        }
        {
            var keys = new PlayerInput();
            var keyVars = new EventVariables();
            var keyWarnings = KeyboardFile.Parse(
                "[player1]\nshoot = F\n[player2]\nsprint = Left Shift\n", keys, keyVars);
            Check("a sectioned keyboard file binds player 1", keys.KeyFor(1, "Shoot") == "F");
            Check("the second section binds player 2", keys.KeyFor(2, "Sprint") == "Left Shift");
            Check("an applied key also writes its setting global",
                keyVars.GetGlobal(PlayerInput.SettingName(1, "Shoot")).AsText() == "F");
            Check("a clean keyboard file warns about nothing", keyWarnings.Count == 0);

            Check("a section the store does not know is warned",
                KeyboardFile.Parse("[player3]\n", new PlayerInput()).Count == 1);
            Check("an action that is not in the catalogue is warned",
                KeyboardFile.Parse("[player1]\njump = F\n", new PlayerInput()).Count == 1);
            Check("a key the input scan never polls is warned",
                KeyboardFile.Parse("[player1]\nshoot = F13\n", new PlayerInput()).Count == 1);
            Check("a line before any section is warned",
                KeyboardFile.Parse("shoot = F\n", new PlayerInput()).Count == 1);

            var legacy = new PlayerInput();
            KeyboardFile.Parse("player 2 move forward=W\n", legacy);
            Check("the one-line shape an earlier save wrote still binds",
                legacy.KeyFor(2, "Move Forward") == "W");

            var written = new PlayerInput();
            written.SetBinding(1, "Shoot", "F");
            written.SetBinding(2, "Reload", "R");
            var reloaded = new PlayerInput();
            KeyboardFile.Parse(KeyboardFile.Format(written), reloaded);
            Check("a written store reads back as it was",
                reloaded.KeyFor(1, "Shoot") == "F" && reloaded.KeyFor(2, "Reload") == "R");
        }
        {
            ProgramFile factory = Parse(
                "when game starts\n  set Player1 ShootKey to \"F\"\n" +
                "  set Player2 MoveForwardKey to \"W\"\n" +
                "  set Player2 ForwardButton to \"DPadUp\"\n" +
                "  set Player2 SprintButton to \"RightStickLeft\"\n  set my Score to 5\n");
            var factoryVars = new EventVariables();
            int bound = KeyboardDefaults.Apply(factory, factoryVars);
            Check("the factory sheet writes its two player keys and two pad buttons", bound == 4);
            Check("a factory key lands in its setting global",
                factoryVars.GetGlobal("Player1 ShootKey").AsText() == "F");
            Check("a factory pad button lands in its setting global",
                factoryVars.GetGlobal("Player2 ForwardButton").AsText() == "DPadUp" &&
                factoryVars.GetGlobal("Player2 SprintButton").AsText() == "RightStickLeft");
            Check("a stray set in the factory sheet writes no gameplay global",
                !factoryVars.HasGlobal("Score"));
            var factoryPad = new PlayerInput();
            factoryPad.LoadFrom(factoryVars);
            Check("factory pad globals become captured buttons",
                factoryPad.ButtonFor(2, "Move Forward") == "DPadUp" &&
                factoryPad.ButtonFor(2, "Sprint") == "RightStickLeft");

            string missing;
            Check("a project with no Keyboard sheet answers null, not an exception",
                KeyboardDefaults.Load("", out missing) == null && missing.Length > 0);
        }

        // ---- 62f: the drawn cursor (CursorArt) and the camera peek (CoverPeek) ----
        {
            Check("a cursor name names its actor", CursorArt.ActorName("Attack") == "Cursor_Attack");
            Check("a blank name has no art", !CursorArt.IsDrawable("") && CursorArt.ActorName("  ") == "");
            Check("the hidden name has no art", !CursorArt.IsDrawable(CursorArt.HiddenName));

            Check("a still cursor shows frame 0", CursorArt.FrameIndexAt(12, 1, 1.3) == 0);
            Check("a one-frame-a-second cursor steps once a second",
                CursorArt.FrameIndexAt(1, 4, 0.9) == 0 && CursorArt.FrameIndexAt(1, 4, 1.1) == 1);
            Check("the frames loop round the end", CursorArt.FrameIndexAt(10, 4, 0.45) == 0);
            Check("a zero or negative fps holds frame 0", CursorArt.FrameIndexAt(0, 4, 9) == 0 &&
                CursorArt.FrameIndexAt(-3, 4, 9) == 0);
            Check("no frames means no art", CursorArt.FrameIndexAt(12, 0, 1) == -1);
            Check("a time before zero wraps instead of going negative", CursorArt.FrameIndexAt(2, 4, -0.3) >= 0);

            Check("a hotspot reads as Flax wrote it",
                CursorArt.TryHotspot("4, 4", out double hx, out double hy) && hx == 4 && hy == 4);
            Check("a space between the numbers is the same hotspot",
                CursorArt.TryHotspot("2 6", out double sx, out double sy) && sx == 2 && sy == 6);
            Check("one number is a square hotspot",
                CursorArt.TryHotspot("3", out double singleX, out double singleY) &&
                singleX == 3 && singleY == 3);
            Check("an unreadable hotspot reads as none",
                !CursorArt.TryHotspot("wide", out _, out _) && !CursorArt.TryHotspot("", out _, out _));
            Check("three numbers are not a hotspot", !CursorArt.TryHotspot("1, 2, 3", out _, out _));

            Check("the six fallback words are read in any case",
                CursorArt.FallbackName("Hand") == "hand" && CursorArt.FallbackName(" HIDDEN ") == "hidden");
            Check("a word that is not a fallback reads as none", CursorArt.FallbackName("arrow") == "");

            Check("the hotspot pulls the art left and lifts it up the screen",
                OffsetOf(4, 4, 0.5) == (-2.0, 2.0));
            Check("no hotspot leaves the art under the pointer", OffsetOf(0, 0, 0.5) == (0.0, 0.0));
        }
        {
            Check("a full right peek slides the whole distance", CoverPeek.Target(1, 1, 0.4) == 0.4);
            Check("out of cover the camera wants its centre", CoverPeek.Target(1, 0, 0.4) == 0);
            Check("a peek past the end is clamped", CoverPeek.Target(4, 1, 0.4) == 0.4 &&
                CoverPeek.Target(-4, 1, 0.4) == -0.4);
            Check("a negative distance slides nothing", CoverPeek.Target(1, 1, -0.4) == 0);

            Check("a step lands exactly on the target when it is close enough",
                CoverPeek.Step(0.3, 0.4, 1.2, 0.1) == 0.4);
            Check("a step moves at most speed times the tick",
                Math.Abs(CoverPeek.Step(0, 1, 1.2, 0.1) - 0.12) < 0.0001);
            Check("a step backwards moves the same way",
                Math.Abs(CoverPeek.Step(0, -1, 1.2, 0.1) + 0.12) < 0.0001);
            Check("a zero speed or a zero tick does not move the camera",
                CoverPeek.Step(0.2, 0.4, 0, 0.1) == 0.2 && CoverPeek.Step(0.2, 0.4, 1.2, 0) == 0.2);
        }

        // ---- 62f: separation, wall steering and the nav-route answers ----
        {
            var none = new SeparationNeighbour[0];
            Check("a chaser with no neighbours is not pushed",
                !Separation.Push(0, 0, 0.25, none, 0, 1, out _, out _, out _));
            Check("a neighbour out of reach is not pushed",
                !Separation.Push(0, 0, 0.25,
                    new[] { new SeparationNeighbour { X = 0, Z = 2, Radius = 0.25 } }, 0, 1,
                    out _, out _, out _));
            Check("a neighbour behind the actor is not reacted to",
                !Separation.Push(0, 0, 0.25,
                    new[] { new SeparationNeighbour { X = 0, Z = -0.1, Radius = 0.25 } }, 0, 1,
                    out _, out _, out _));
            Check("a push needs a heading to judge front from back",
                !Separation.Push(0, 0, 0.25,
                    new[] { new SeparationNeighbour { X = 0, Z = 0.1, Radius = 0.25 } }, 0, 0,
                    out _, out _, out _));
            Check("two bodies on one spot still separate, to the actor's right",
                Separation.Push(0, 0, 0.25,
                    new[] { new SeparationNeighbour { X = 0, Z = 0, Radius = 0.25 } }, 0, 1,
                    out double stackX, out double stackZ, out double stackWeight) &&
                Math.Abs(stackX - 1) < 1e-9 && Math.Abs(stackZ) < 1e-9 && stackWeight == 1);
            Check("a neighbour dead ahead makes the actor sidestep right",
                Separation.Push(0, 0, 0.25,
                    new[] { new SeparationNeighbour { X = 0, Z = 0.1, Radius = 0.25 } }, 0, 1,
                    out double aheadX, out double aheadZ, out double aheadWeight) &&
                Math.Abs(aheadX - 1) < 1e-9 && Math.Abs(aheadZ) < 1e-9 && aheadWeight > 0.8);
            Check("a grazing neighbour bends the path less than a touching one",
                Separation.Push(0, 0, 0.25,
                    new[] { new SeparationNeighbour { X = 0, Z = 0.5, Radius = 0.25 } }, 0, 1,
                    out _, out _, out double graze) &&
                Separation.Push(0, 0, 0.25,
                    new[] { new SeparationNeighbour { X = 0, Z = 0.1, Radius = 0.25 } }, 0, 1,
                    out _, out _, out double touch) && graze < touch);
            Check("the breathing room is 6 cm in metres", Separation.Gap == 0.06);

            Separation.BlendHeading(0, 1, 1, 0, 0, out double stillX, out double stillZ);
            Check("a zero push leaves the heading exactly as it was", stillX == 0 && stillZ == 1);
            Separation.BlendHeading(0, 1, 1, 0, 1, out double bentX, out double bentZ);
            Check("a full push bends the heading by 0.8 and stays a unit heading",
                Math.Abs(bentX - 0.6247) < 0.001 && Math.Abs(bentZ - 0.7809) < 0.001 &&
                Math.Abs(bentX * bentX + bentZ * bentZ - 1) < 1e-9);
        }
        {
            List<double> rightFan = WallSteering.FanCandidates(SteerSide.Right, WallSteering.MaxRaysPerTick);
            Check("the fan picks the smallest turn first, right side first",
                rightFan.Count == 6 && rightFan[0] == 15 && rightFan[1] == -15 && rightFan[2] == 30);
            Check("a committed left side samples left first",
                WallSteering.FanCandidates(SteerSide.Left, 7)[0] == -15);
            Check("the ray budget caps the fan, the probe included",
                WallSteering.FanCandidates(SteerSide.Right, 3).Count == 2 &&
                WallSteering.FanCandidates(SteerSide.Right, 1).Count == 0);

            WallSteering.Heading(0, out double steerZeroX, out double steerZeroZ);
            WallSteering.Heading(90, out double steerNinetyX, out double steerNinetyZ);
            Check("bearing 0 faces +Z and bearing 90 faces +X",
                Math.Abs(steerZeroZ - 1) < 1e-9 && Math.Abs(steerZeroX) < 1e-9 &&
                Math.Abs(steerNinetyX - 1) < 1e-9 && Math.Abs(steerNinetyZ) < 1e-9);
            Check("the bearing of a direction reads back in degrees",
                WallSteering.Bearing(0, 1) == 0 && Math.Abs(WallSteering.Bearing(1, 0) - 90) < 1e-9);
            Check("a right turn is a positive deviation",
                Math.Abs(WallSteering.DeviationDegrees(0, 1, 1, 0) - 90) < 1e-9 &&
                Math.Abs(WallSteering.DeviationDegrees(0, 1, -1, 0) + 90) < 1e-9);

            WallSteering.WallTangent(0, 1, 0, 1, out double tangentX, out double tangentZ);
            Check("the wall tangent runs along the surface",
                Math.Abs(tangentX - 1) < 1e-9 && Math.Abs(tangentZ) < 1e-9);
            WallSteering.WallTangent(0, 0, 0, 1, out double flatX, out double flatZ);
            Check("a degenerate normal leaves the heading alone", flatX == 0 && flatZ == 1);

            var steering = new WallSteering();
            Check("a missing query steers nothing", !steering.Step(null).Steer);
            Check("a clear way spends the probe and steers nothing",
                !steering.Step(new SteerQuery { Actor = "clear", DeltaTime = 0.1, DirectClear = true }).Steer);

            SteerChoice corner = steering.Step(new SteerQuery
            {
                Actor = "corner", DeltaTime = 0.1, BearingX = 0, BearingZ = 1, DirectClear = false,
                IsClear = deviation => Math.Abs(deviation - 30) < 1e-9,
            });
            Check("the first clear fan ray wins",
                corner.Steer && !corner.Tangent && Math.Abs(corner.DeviationDegrees - 30) < 1e-9);
            Check("the fan spends one ray per try plus the probe", corner.RaysCast == 4);
            Check("the steered heading is the bearing turned by the deviation",
                Math.Abs(corner.HeadingX - 0.5) < 1e-9 && Math.Abs(corner.HeadingZ - 0.8660254) < 1e-6);

            SteerChoice tangent = steering.Step(new SteerQuery
            {
                Actor = "tangent", DeltaTime = 0.1, BearingX = 0, BearingZ = 1, DirectClear = false,
                HasHitNormal = true, HitNormalX = 0, HitNormalZ = 1,
                IsClear = deviation => false,
            });
            Check("with no clear ray the wall tangent is driven",
                tangent.Steer && tangent.Tangent && Math.Abs(tangent.DeviationDegrees - 90) < 1e-6 &&
                tangent.RaysCast == WallSteering.MaxRaysPerTick);
            Check("a wall with no normal and no clear ray steers nothing",
                !steering.Step(new SteerQuery
                {
                    Actor = "stuck-wall", DeltaTime = 0.1, DirectClear = false,
                    IsClear = deviation => false,
                }).Steer);
            Check("a trimmed budget tries fewer rays",
                steering.Step(new SteerQuery
                {
                    Actor = "budget", DeltaTime = 0.1, DirectClear = false, MaxRays = 3,
                    IsClear = deviation => Math.Abs(deviation - 30) < 1e-9,
                }).RaysCast == 3);

            var stuckSteering = new WallSteering();
            var standing = new SteerQuery { Actor = "standing", DeltaTime = 0.2, DirectClear = true };
            SteerChoice firstStep = stuckSteering.Step(standing);
            SteerChoice secondStep = stuckSteering.Step(standing);
            SteerChoice thirdStep = stuckSteering.Step(standing);
            Check("an actor that cannot move is called stuck after 0.4 s",
                !firstStep.Stuck && !secondStep.Stuck && thirdStep.Stuck);

            var biasSteering = new WallSteering();
            SteerChoice leftTurn = biasSteering.Step(new SteerQuery
            {
                Actor = "bias", DeltaTime = 0.1, DirectClear = false,
                IsClear = deviation => Math.Abs(deviation + 30) < 1e-9,
            });
            SteerChoice heldTurn = biasSteering.Step(new SteerQuery
            {
                Actor = "bias", DeltaTime = 0.1, DirectClear = false,
                IsClear = deviation => Math.Abs(Math.Abs(deviation) - 15) < 1e-9,
            });
            Check("a committed side holds when both sides are clear",
                leftTurn.Side == SteerSide.Left && Math.Abs(heldTurn.DeviationDegrees + 15) < 1e-9);
            bool wasSteering = biasSteering.IsSteering("bias");
            biasSteering.Clear("bias");
            Check("steering reads back until it is cleared",
                wasSteering && !biasSteering.IsSteering("bias") &&
                biasSteering.StateOf("bias").Side == SteerSide.None);
            Check("the tie goes to the side the actor already faces",
                WallSteering.TieBreakSide(new SteerQuery { BearingX = 0.1, BearingZ = 0.995, ForwardX = 0, ForwardZ = 1 }) == SteerSide.Left &&
                WallSteering.TieBreakSide(new SteerQuery { BearingX = -0.1, BearingZ = 0.995, ForwardX = 0, ForwardZ = 1 }) == SteerSide.Right);
        }
        {
            Check("a found route ignores the rest of the answers",
                NavRoute.Classify(false, true, false, 9, false, 9, false) == NavRouteAnswer.Found);
            Check("a mesh still building cannot answer",
                NavRoute.Classify(true, false, true, 0, true, 0, false) == NavRouteAnswer.Unavailable);
            Check("a point with no mesh under it cannot answer",
                NavRoute.Classify(false, false, false, 0, true, 0, false) == NavRouteAnswer.Unavailable);
            Check("a point too far off the mesh cannot answer",
                NavRoute.Classify(false, false, true, 0.02, true, 0, true) == NavRouteAnswer.Unavailable);
            Check("a route between the snapped points is a route",
                NavRoute.Classify(false, false, true, 0.005, true, 0.005, true) == NavRouteAnswer.Found);
            Check("both ends on a built mesh with no way through is a block",
                NavRoute.Classify(false, false, true, 0, true, 0, false) == NavRouteAnswer.Blocked);
            Check("only an unavailable mesh walks the straight line",
                NavRoute.WalksStraight(NavRouteAnswer.Unavailable) &&
                !NavRoute.WalksStraight(NavRouteAnswer.Blocked) &&
                !NavRoute.WalksStraight(NavRouteAnswer.Found));
            Check("only a block stops the unit",
                NavRoute.Stops(NavRouteAnswer.Blocked) &&
                !NavRoute.Stops(NavRouteAnswer.Unavailable) && !NavRoute.Stops(NavRouteAnswer.Found));
            Check("the off-mesh distance is horizontal", NavRoute.OffMesh(0, 0, 3, 4) == 5);
        }
        {
            ActionSpec chase = Actions.Parse(Raw("move toward Player speed 2 around walls facing forward"));
            Check("move toward is the chase verb, not a one-step walk",
                chase.Verb == ActionVerb.MoveToward && chase.Thing == "Player");
            Check("the chase reads its speed", chase.HasNumber && chase.Number == 2);
            Check("the chase reads around walls and facing forward", chase.AroundWalls && chase.Facing);
            ActionSpec bareChase = Actions.Parse(Raw("move toward Enemy"));
            Check("a chase with no extras keeps the straight bearing",
                bareChase.Verb == ActionVerb.MoveToward && bareChase.Thing == "Enemy" &&
                !bareChase.AroundWalls && !bareChase.HasNumber && !bareChase.Facing);
            ActionSpec variableChase = Actions.Parse(Raw("move toward Player speed my ChaseSpeed around walls"));
            Check("a chase speed may be a variable",
                variableChase.Verb == ActionVerb.MoveToward && variableChase.AmountNode != null &&
                variableChase.AroundWalls && !variableChase.Facing);
            ActionSpec walk = Actions.Parse(Raw("move forward speed 5"));
            Check("a plain move is still a move",
                walk.Verb == ActionVerb.Move && walk.Dir == "forward" && walk.Number == 5);
        }
        {
            // ---- FPS Phase 4: aim down sights (AimDownSights) ----
            Check("aiming narrows the view to the zoom factor",
                AimDownSights.FieldOfView(60, 0.75) == 45);
            Check("a zero or negative zoom uses the default quarter narrower",
                AimDownSights.FieldOfView(60, 0) == 45 && AimDownSights.FieldOfView(60, -1) == 45);
            Check("an aim never widens the view", AimDownSights.FieldOfView(60, 2) == 60);
            Check("a tiny zoom is held at the floor",
                Math.Abs(AimDownSights.FieldOfView(60, 0.001) - 3) < 1e-9);
            Check("a hip view of zero stays zero", AimDownSights.FieldOfView(0, 0.75) == 0);
            Check("aiming halves the spread", AimDownSights.Spread(12, 0.5) == 6);
            Check("a zero spread factor is a tight shot and a big one is the weapon's own spread",
                AimDownSights.Spread(12, 0) == 0 && AimDownSights.Spread(12, 2) == 12 &&
                AimDownSights.Spread(12, -1) == 0 && AimDownSights.Spread(0, 0.5) == 0);

            Check("aim down sights is its own verb",
                Actions.Parse(Raw("aim down sights")).Verb == ActionVerb.AimDownSights);
            Check("stop aiming is its own verb",
                Actions.Parse(Raw("stop aiming")).Verb == ActionVerb.StopAiming);
            Check("the ability aim and the other stop words are unchanged",
                Actions.Parse(Raw("aim \"psi storm\"")).Verb == ActionVerb.Aim &&
                Actions.Parse(Raw("cancel aim")).Verb == ActionVerb.CancelAim &&
                Actions.Parse(Raw("stop")).Verb == ActionVerb.StopOrder &&
                Actions.Parse(Raw("stop moving")).Verb == ActionVerb.StopMoving);
        }
        {
            // ---- FPS Phase 1: the look feel words ----
            Check("a written sensitivity keeps a positive number", MouseLook.Sensitivity(0.2) == 0.2);
            Check("a zero or negative sensitivity falls back to the default",
                MouseLook.Sensitivity(0) == MouseLook.DefaultSensitivity &&
                MouseLook.Sensitivity(-1) == MouseLook.DefaultSensitivity);
            ActionSpec sens = Actions.Parse(Raw("set look sensitivity to 0.2"));
            Check("set look sensitivity is its own verb with its value",
                sens.Verb == ActionVerb.SetLookSensitivity && sens.HasNumber && sens.Number == 0.2);
            ActionSpec sensVar = Actions.Parse(Raw("set look sensitivity to my Sens"));
            Check("a look sensitivity may come from a variable",
                sensVar.Verb == ActionVerb.SetLookSensitivity && sensVar.AmountNode != null);
            ActionSpec invertX = Actions.Parse(Raw("set look invert x to true"));
            ActionSpec invertY = Actions.Parse(Raw("set look invert y to false"));
            Check("set look invert reads its axis and its on or off",
                invertX.Verb == ActionVerb.SetLookInvert && invertX.Dir == "x" && invertX.HasBool && invertX.BoolValue &&
                invertY.Verb == ActionVerb.SetLookInvert && invertY.Dir == "y" && invertY.HasBool && !invertY.BoolValue);
            Check("an invert word also reads 1, 0, on and off",
                Actions.Parse(Raw("set look invert x to 1")).BoolValue &&
                !Actions.Parse(Raw("set look invert y to 0")).BoolValue &&
                Actions.Parse(Raw("set look invert y to on")).BoolValue &&
                !Actions.Parse(Raw("set look invert x to off")).BoolValue);
            Check("a plain set is still a variable write",
                Actions.Parse(Raw("set Speed to 3")).Verb == ActionVerb.Unknown);
        }
        {
            // ---- 65.1: grid/board queries — cell reads, occupied/free, counts, move to cell ----
            ConditionNode cellOcc = Conditions.Parse(Cond("cell 0,3 is occupied"));
            var occX = cellOcc.CellX as NumberValue;
            var occZ = cellOcc.CellZ as NumberValue;
            Check("cell 0,3 is occupied parses with its literal pair",
                cellOcc.Kind == ConditionKind.CellOccupied && !cellOcc.Negated && cellOcc.Thing == "" &&
                occX != null && occX.Value == 0 && occZ != null && occZ.Value == 3);
            ConditionNode cellFree = Conditions.Parse(Cond("cell 0, 3 is free"));
            var freeX = cellFree.CellX as NumberValue;
            var freeZ = cellFree.CellZ as NumberValue;
            Check("cell 0, 3 is free parses with a spaced comma and negates",
                cellFree.Kind == ConditionKind.CellOccupied && cellFree.Negated &&
                freeX != null && freeX.Value == 0 && freeZ != null && freeZ.Value == 3);
            ConditionNode cellAny = Conditions.Parse(Cond("cell 1,2 is occupied by any"));
            Check("by any drops the filter",
                cellAny.Kind == ConditionKind.CellOccupied && cellAny.Thing == "");
            ConditionNode cellBy = Conditions.Parse(Cond("cell 1, 2 is occupied by Block"));
            Check("by Block keeps the filter",
                cellBy.Kind == ConditionKind.CellOccupied && cellBy.Thing == "Block");
            ConditionNode cellMy = Conditions.Parse(Cond("cell my X, my Z is occupied"));
            var cellMyX = cellMy.CellX as VariableValue;
            var cellMyZ = cellMy.CellZ as VariableValue;
            Check("cell my X, my Z parses variables on both sides",
                cellMy.Kind == ConditionKind.CellOccupied && cellMyX != null && cellMyX.Owner == "my" &&
                cellMyX.Name == "X" && cellMyZ != null && cellMyZ.Owner == "my" && cellMyZ.Name == "Z");
            ConditionNode cellTight = Conditions.Parse(Cond("cell my X,my Z is occupied"));
            var tightZ = cellTight.CellZ as VariableValue;
            Check("cell my X,my Z keeps both sides with no spaces",
                cellTight.Kind == ConditionKind.CellOccupied && tightZ != null && tightZ.Name == "Z");
            ConditionNode cellNeg = Conditions.Parse(Cond("cell -1, 2 is occupied"));
            var negX = cellNeg.CellX as NumberValue;
            Check("a negative cell coordinate parses",
                cellNeg.Kind == ConditionKind.CellOccupied && negX != null && negX.Value == -1);
            ConditionNode cellExpr = Conditions.Parse(Cond("cell my X + 1, my Z is occupied"));
            Check("a cell coordinate takes arithmetic", cellExpr.Kind == ConditionKind.CellOccupied &&
                cellExpr.CellX is ExpressionValue);
            Check("malformed cell conditions stay unknown",
                Conditions.Parse(Cond("cell 0 3 is occupied")).Kind == ConditionKind.Unknown &&
                Conditions.Parse(Cond("cell 0,3 is full")).Kind == ConditionKind.Unknown);
            Check("a variable called cell still compares",
                Conditions.Parse(Cond("cell is 3")).Kind == ConditionKind.Equal);

            // Cell values evaluate live (variables and arithmetic).
            var cellVars = new EventVariables();
            var cellSheet = new SheetInstance { Variables = cellVars };
            Misty.GameObject gridGhost = (Misty.GameObject)Activator.CreateInstance(typeof(Misty.GameObject),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[] { 0UL }, null);
            cellVars.SetLocal(gridGhost, "X", ValueBox.OfNumber(2));
            cellVars.SetLocal(gridGhost, "Z", ValueBox.OfNumber(5));
            var gridCtx = new EventContext
            {
                Runtime = new EventRuntime(new NullEventWorld()),
                Me = gridGhost,
                Sheet = cellSheet,
            };
            Check("cell my X, my Z evaluate live to 2 and 5",
                EventRuntime.CellCoordinate(cellMy.CellX, gridCtx) == 2 &&
                EventRuntime.CellCoordinate(cellMy.CellZ, gridCtx) == 5);
            Check("cell my X + 1 evaluates to 3",
                EventRuntime.CellCoordinate(cellExpr.CellX, gridCtx) == 3);

            // `my cell x` / `my cell z` parse as one variable read.
            SetNode cellXSet = FirstSet("when scene starts\n  set CX to my cell x");
            SetNode cellZSet = FirstSet("when scene starts\n  set CZ to my cell z");
            var cellXValue = cellXSet != null ? cellXSet.Value as VariableValue : null;
            var cellZValue = cellZSet != null ? cellZSet.Value as VariableValue : null;
            Check("my cell x / my cell z parse as one variable read",
                cellXValue != null && cellXValue.Owner == "my" && cellXValue.Name == "cell x" &&
                cellZValue != null && cellZValue.Owner == "my" && cellZValue.Name == "cell z");

            // `count of <thing>` and its row/column forms parse into one variable name.
            SetNode countSet = FirstSet("when scene starts\n  set N to count of Block");
            SetNode countRow = FirstSet("when scene starts\n  set N to count of Block in row 0");
            SetNode countCol = FirstSet("when scene starts\n  set N to count of Block in column my C");
            SetNode countExpr = FirstSet("when scene starts\n  set N to count of Block in row my R + 1");
            var countV = countSet != null ? countSet.Value as VariableValue : null;
            var rowV = countRow != null ? countRow.Value as VariableValue : null;
            var colV = countCol != null ? countCol.Value as VariableValue : null;
            var exprV = countExpr != null ? countExpr.Value as VariableValue : null;
            Check("count of Block parses",
                countV != null && countV.Owner == "" && countV.Name == "count of Block");
            Check("count of Block in row 0 parses",
                rowV != null && rowV.Name == "count of Block in row 0");
            Check("count of Block in column my C parses",
                colV != null && colV.Name == "count of Block in column my C");
            Check("count of Block in row my R + 1 keeps the operator outside",
                countExpr != null && countExpr.Op == '+' && exprV != null &&
                exprV.Name == "count of Block in row my R");
            ConditionNode countCond = Conditions.Parse(Cond("count of Block is higher than 8"));
            Check("count of Block in a condition is its left side",
                countCond.Kind == ConditionKind.Higher && countCond.Target.Name == "count of Block");

            // Counts and occupancy over a fake world of plain actors.
            var boardWorld = new GridWorld();
            object blockA = boardWorld.Add("Block", 0, 0, "");
            object blockB = boardWorld.Add("Block 2", 4, 0, "");
            object wallA = boardWorld.Add("Wall", 0, 1, "wall");
            var boardRuntime = new EventRuntime(boardWorld);
            var boardCtx = new EventContext
            {
                Runtime = boardRuntime,
                Me = gridGhost,
                Sheet = cellSheet,
            };
            Check("count of Block counts the numbered clone too",
                boardRuntime.CountOfValue(boardCtx, "count of Block").AsNumber() == 2);
            Check("count of wall counts by tag as well",
                boardRuntime.CountOfValue(boardCtx, "count of wall").AsNumber() == 1);
            Check("count of Missing reads 0",
                boardRuntime.CountOfValue(boardCtx, "count of Missing").AsNumber() == 0);
            var occupants = new List<(long X, long Z, object Actor)>
            {
                (0, 0, blockA), (4, 0, blockB), (0, 1, wallA),
            };
            Check("row 0 holds both Blocks",
                EventRuntime.CountThingInLine(occupants, boardWorld, "Block", 0, false) == 2);
            Check("row 1 holds no Block",
                EventRuntime.CountThingInLine(occupants, boardWorld, "Block", 1, false) == 0);
            Check("column 0 holds the Block and the Wall by name or tag",
                EventRuntime.CountThingInLine(occupants, boardWorld, "Block", 0, true) == 1 &&
                EventRuntime.CountThingInLine(occupants, boardWorld, "wall", 0, true) == 1);
            Check("cell 0,0 is occupied",
                EventRuntime.CellOccupiedCore(occupants, boardWorld, gridGhost, 0, 0, ""));
            Check("the acting actor in the cell does not occupy it",
                !EventRuntime.CellOccupiedCore(occupants, boardWorld, blockA, 0, 0, ""));
            Check("by Block matches a numbered clone",
                EventRuntime.CellOccupiedCore(occupants, boardWorld, gridGhost, 4, 0, "Block"));
            Check("by wall tag matches",
                EventRuntime.CellOccupiedCore(occupants, boardWorld, gridGhost, 0, 1, "wall"));
            Check("by Wall name misses the Block cell",
                !EventRuntime.CellOccupiedCore(occupants, boardWorld, gridGhost, 0, 0, "Wall"));
            Check("empty cell 2,2 is free",
                !EventRuntime.CellOccupiedCore(occupants, boardWorld, gridGhost, 2, 2, "any"));

            // `move <thing> to cell <x>,<z>` parse shapes.
            ActionSpec moveCell = Actions.Parse(Raw("move Block to cell 2,0"));
            var moveCellX = moveCell.CellX as NumberValue;
            var moveCellZ = moveCell.CellZ as NumberValue;
            Check("move Block to cell 2,0 parses as a cell placement",
                moveCell.Verb == ActionVerb.MoveToCell && moveCell.Thing == "Block" &&
                moveCellX != null && moveCellX.Value == 2 && moveCellZ != null && moveCellZ.Value == 0);
            ActionSpec moveSpaced = Actions.Parse(Raw("move Blue Block to cell 0, 3"));
            Check("a spaced comma and a multiword thing work in move to cell",
                moveSpaced.Verb == ActionVerb.MoveToCell && moveSpaced.Thing == "Blue Block");
            ActionSpec moveVar = Actions.Parse(Raw("move me to cell my X, my Z + 1"));
            Check("move me to cell my X, my Z + 1 keeps the values",
                moveVar.Verb == ActionVerb.MoveToCell && moveVar.Thing == "me" &&
                moveVar.CellX is VariableValue && moveVar.CellZ is ExpressionValue);
            Check("a malformed move to cell stays unknown",
                Actions.Parse(Raw("move Block to cell 2")).Verb == ActionVerb.Unknown);
            Check("move forward speed 4 still parses as the walk",
                Actions.Parse(Raw("move forward speed 4")).Verb == ActionVerb.Move);
            Check("move toward Player still parses as the chase",
                Actions.Parse(Raw("move toward Player speed 2")).Verb == ActionVerb.MoveToward);
            // Print parts keep a multiword value whole (found in the 65.1 Play run: the print
            // read took only the first word, so `print "blocks " + count of Block` was blank).
            ActionSpec countPrint = Actions.Parse(Raw("print \"blocks \" + count of Block + \" / \" + my cell x"));
            var printedCount = countPrint.PrintParts != null && countPrint.PrintParts.Count == 4
                ? countPrint.PrintParts[1] as VariableValue
                : null;
            var printedCell = countPrint.PrintParts != null && countPrint.PrintParts.Count == 4
                ? countPrint.PrintParts[3] as VariableValue
                : null;
            Check("print keeps `count of Block` whole",
                printedCount != null && printedCount.Owner == "" && printedCount.Name == "count of Block");
            Check("print keeps `my cell x` whole",
                printedCell != null && printedCell.Owner == "my" && printedCell.Name == "cell x");

            // ---- Task 65.3: piece rotation (Tetris) ----
            ActionSpec turnGrid = Actions.Parse(Raw("turn by 90 on grid"));
            Check("turn by 90 on grid parses as a grid quarter turn",
                turnGrid.Verb == ActionVerb.Turn && turnGrid.Dir == "by" && turnGrid.HasNumber &&
                turnGrid.Number == 90 && turnGrid.OnGrid);
            ActionSpec turnNeg = Actions.Parse(Raw("turn by -90"));
            Check("turn by -90 parses as a plain relative turn",
                turnNeg.Verb == ActionVerb.Turn && turnNeg.Dir == "by" && turnNeg.Number == -90 &&
                !turnNeg.OnGrid);
            ActionSpec turnLeft = Actions.Parse(Raw("turn left degrees 90"));
            Check("turn left degrees 90 is unchanged",
                turnLeft.Verb == ActionVerb.Turn && turnLeft.Dir == "left" && turnLeft.Number == 90 &&
                !turnLeft.OnGrid);
            Check("turn by with no number stays unknown", Actions.Parse(Raw("turn by")).Verb == ActionVerb.Unknown);
            Check("quarter-turn yaw lands on exact multiples of 90",
                EventRuntime.QuarterTurnYaw(0, 90) == 90 && EventRuntime.QuarterTurnYaw(90, 90) == 180 &&
                EventRuntime.QuarterTurnYaw(270, 90) == 0 && EventRuntime.QuarterTurnYaw(0, -90) == 270 &&
                EventRuntime.QuarterTurnYaw(30, 90) == 90 && EventRuntime.QuarterTurnYaw(46, 90) == 180 &&
                EventRuntime.QuarterTurnYaw(350, 180) == 180 && EventRuntime.QuarterTurnYaw(360, 90) == 90);

            var tFootprint = new List<(long DX, long DZ)> { (0, 0), (1, 0), (2, 0), (0, 1) };
            var tOccupied = new List<(long X, long Z)> { (3, 0), (0, 4) };
            Check("me fits: the T piece fits on an empty part of the board",
                EventRuntime.FitsCore(tOccupied, tFootprint, 0, 0, 10, 10));
            Check("me fits: blocked when a footprint cell is taken",
                !EventRuntime.FitsCore(tOccupied, tFootprint, 2, 0, 10, 10));
            Check("me fits: blocked at the right wall",
                !EventRuntime.FitsCore(tOccupied, tFootprint, 8, 0, 10, 10));
            Check("me fits: blocked past the left wall",
                !EventRuntime.FitsCore(tOccupied, tFootprint, -1, 0, 10, 10));
            Check("me fits: a depth bound blocks a footprint sticking out the back",
                !EventRuntime.FitsCore(tOccupied, tFootprint, 4, 9, 10, 10));
            Check("me fits: no bounds leaves negative cells open when free",
                EventRuntime.FitsCore(tOccupied, tFootprint, -5, 0, 0, 0));
            Check("me fits: an empty footprint never fits",
                !EventRuntime.FitsCore(tOccupied, new List<(long DX, long DZ)>(), 0, 0, 10, 10));
            ConditionNode fitNow = Conditions.Parse(Cond("me fits"));
            Check("me fits parses as a footprint trial at the current cell",
                fitNow.Kind == ConditionKind.Fits && !fitNow.HasTargetCell && !fitNow.Negated);
            ConditionNode fitAt = Conditions.Parse(Cond("me fits at cell 2, 3"));
            Check("me fits at cell 2, 3 parses with its target cell",
                fitAt.Kind == ConditionKind.Fits && fitAt.HasTargetCell && !fitAt.Negated &&
                fitAt.CellX is NumberValue fitX && fitX.Value == 2 &&
                fitAt.CellZ is NumberValue fitZ && fitZ.Value == 3);
            ConditionNode fitNot = Conditions.Parse(Cond("me does not fit at cell my X + 1, my Z"));
            Check("me does not fit at cell reads variables and arithmetic",
                fitNot.Kind == ConditionKind.Fits && fitNot.Negated && fitNot.HasTargetCell &&
                fitNot.CellX is ExpressionValue && fitNot.CellZ is VariableValue);
            Check("a malformed me fits stays unknown",
                Conditions.Parse(Cond("if me fits at cell 2")).Kind == ConditionKind.Unknown &&
                Conditions.Parse(Cond("if me fits somewhere")).Kind == ConditionKind.Unknown);

            // ---- Task 65.4: falling pieces (Tetris) ----
            ActionSpec fall2 = Actions.Parse(Raw("fall 2 cells"));
            Check("fall 2 cells parses as an instant drop",
                fall2.Verb == ActionVerb.Fall && fall2.FallCells == 2 && fall2.FallSpeedNode == null);
            ActionSpec fallPace = Actions.Parse(Raw("fall 3 cells speed 4"));
            Check("fall 3 cells speed 4 keeps the pace",
                fallPace.Verb == ActionVerb.Fall && fallPace.FallCells == 3 &&
                fallPace.FallSpeedNode is NumberValue fallSpeed && fallSpeed.Value == 4);
            ActionSpec fallVar = Actions.Parse(Raw("fall cell speed my FallSpeed"));
            Check("fall cell speed my FallSpeed reads the variable",
                fallVar.Verb == ActionVerb.Fall && fallVar.FallCells == 1 &&
                fallVar.FallSpeedNode is VariableValue fallVarNode && fallVarNode.Owner == "my" &&
                fallVarNode.Name == "FallSpeed");
            ActionSpec fallBare = Actions.Parse(Raw("fall"));
            Check("a bare fall drops one cell", fallBare.Verb == ActionVerb.Fall && fallBare.FallCells == 1);
            Check("fall with leftover words stays unknown",
                Actions.Parse(Raw("fall 2 cells fast")).Verb == ActionVerb.Unknown);
            Check("lock to grid parses", Actions.Parse(Raw("lock to grid")).Verb == ActionVerb.LockToGrid);
            Check("lock door stays unknown", Actions.Parse(Raw("lock door")).Verb == ActionVerb.Unknown);
            Check("lock cursor is not the grid lock",
                Actions.Parse(Raw("lock cursor")).Verb != ActionVerb.LockToGrid);
            TriggerDescriptor landTrigger = TriggerClassifier.Classify(Triggers("me lands"));
            Check("when me lands classifies as the Lands push on this actor",
                landTrigger.Kind == TriggerKind.Lands && landTrigger.RequireName == "me");
            Check("the locked tag is named Locked", EventRuntime.LockedTag == "Locked");
        }
        {
            // ---- Task 67: vehicle motion — drive / steer / coast / brake ----
            ActionSpec driveLine = Actions.Parse(Raw("drive forward speed my Speed accel my Accel drag my Drag"));
            Check("drive forward reads speed, accel and drag variables",
                driveLine.Verb == ActionVerb.Drive && driveLine.Dir == "forward" &&
                driveLine.VehicleSpeedNode is VariableValue dsv && dsv.Owner == "my" && dsv.Name == "Speed" &&
                driveLine.VehicleAccelNode is VariableValue dav && dav.Name == "Accel" &&
                driveLine.VehicleDragNode is VariableValue ddv && ddv.Name == "Drag" &&
                driveLine.Leftover == "");
            ActionSpec driveReorder = Actions.Parse(Raw("drive back drag 3 speed 3 accel 5"));
            Check("drive back reads qualifiers in any order as numbers",
                driveReorder.Verb == ActionVerb.Drive && driveReorder.Dir == "back" &&
                driveReorder.VehicleSpeedNode is NumberValue dsn && dsn.Value == 3 &&
                driveReorder.VehicleAccelNode is NumberValue dan && dan.Value == 5 &&
                driveReorder.VehicleDragNode is NumberValue ddn && ddn.Value == 3);
            Check("drive without qualifiers parses",
                Actions.Parse(Raw("drive forward")).Verb == ActionVerb.Drive);
            Check("drive with a bad tail stays unknown",
                Actions.Parse(Raw("drive sideways speed 3")).Verb == ActionVerb.Unknown &&
                Actions.Parse(Raw("drive forward fast 3")).Verb == ActionVerb.Unknown &&
                Actions.Parse(Raw("drive forward speed")).Verb == ActionVerb.Unknown);
            ActionSpec steerLine = Actions.Parse(Raw("steer left speed my TurnSpeed accel my TurnAccel"));
            Check("steer left reads turn speed and turn accel variables",
                steerLine.Verb == ActionVerb.Steer && steerLine.Dir == "left" &&
                steerLine.VehicleSpeedNode is VariableValue ssv && ssv.Name == "TurnSpeed" &&
                steerLine.VehicleAccelNode is VariableValue sav && sav.Name == "TurnAccel" &&
                steerLine.VehicleDragNode == null);
            ActionSpec steerRight = Actions.Parse(Raw("steer right speed 120 accel 360 drag 180"));
            Check("steer right reads numbers",
                steerRight.Verb == ActionVerb.Steer && steerRight.Dir == "right" &&
                steerRight.VehicleSpeedNode is NumberValue ssn && ssn.Value == 120 &&
                steerRight.VehicleAccelNode is NumberValue san && san.Value == 360 &&
                steerRight.VehicleDragNode is NumberValue sdn && sdn.Value == 180);
            Check("steer with a bad tail stays unknown",
                Actions.Parse(Raw("steer forward speed 120")).Verb == ActionVerb.Unknown &&
                Actions.Parse(Raw("steer left speed")).Verb == ActionVerb.Unknown);
            Check("coast and brake parse alone and refuse a tail",
                Actions.Parse(Raw("coast")).Verb == ActionVerb.Coast &&
                Actions.Parse(Raw("brake")).Verb == ActionVerb.Brake &&
                Actions.Parse(Raw("coast now")).Verb == ActionVerb.Unknown &&
                Actions.Parse(Raw("brake hard")).Verb == ActionVerb.Unknown);
            Check("move and turn parsing is unchanged",
                Actions.Parse(Raw("move forward speed 3")).Verb == ActionVerb.Move &&
                Actions.Parse(Raw("turn left degrees 2")).Verb == ActionVerb.Turn);

            // Pure model: ramps, caps, coast, turn ramp and dt independence.
            var car = new VehicleState();
            car.ThrottleRequest = 1;
            VehicleMotion.Step(car, 0.1);
            Check("drive ramps speed at accel and clears the request",
                Math.Abs(car.Speed - 0.5) < 1e-9 && car.ThrottleRequest == 0);
            foreach (double fps in new[] { 30.0, 60.0, 144.0 })
            {
                var cart = new VehicleState();
                double dt = 1.0 / fps;
                int steps = (int)Math.Round(fps * 0.5);
                for (int i = 0; i < steps; i++)
                {
                    cart.ThrottleRequest = 1;
                    VehicleMotion.Step(cart, dt);
                }
                Check("drive speed after 0.5 s at " + fps + " fps is 2.5 m/s",
                    Math.Abs(cart.Speed - 2.5) < 1e-6);
            }
            var cap = new VehicleState();
            for (int i = 0; i < 120; i++)
            {
                cap.ThrottleRequest = 1;
                VehicleMotion.Step(cap, 1.0 / 60.0);
            }
            Check("drive speed stops at the top speed", Math.Abs(cap.Speed - 3.0) < 1e-9);
            var reverse = new VehicleState();
            for (int i = 0; i < 120; i++)
            {
                reverse.ThrottleRequest = -1;
                VehicleMotion.Step(reverse, 1.0 / 60.0);
            }
            Check("drive back reaches negative top speed", Math.Abs(reverse.Speed + 3.0) < 1e-9);
            var coast = new VehicleState { Speed = 3.0 };
            for (int i = 0; i < 30; i++)
                VehicleMotion.Step(coast, 1.0 / 60.0);
            Check("coast loses drag x time and stops at zero",
                Math.Abs(coast.Speed - 1.5) < 1e-6);
            for (int i = 0; i < 120; i++)
                VehicleMotion.Step(coast, 1.0 / 60.0);
            Check("coast stops at zero without going negative", coast.Speed == 0.0);
            var turn = new VehicleState();
            turn.SteerRequest = 1;
            VehicleMotion.Step(turn, 1.0 / 60.0);
            Check("steer ramps turn rate at turn accel",
                Math.Abs(turn.YawSpeed - 6.0) < 1e-9 && turn.SteerRequest == 0);
            for (int i = 0; i < 120; i++)
            {
                turn.SteerRequest = 1;
                VehicleMotion.Step(turn, 1.0 / 60.0);
            }
            Check("steer turn rate stops at turn speed", Math.Abs(turn.YawSpeed - 120.0) < 1e-9);
            for (int i = 0; i < 12; i++)
                VehicleMotion.Step(turn, 1.0 / 60.0);
            Check("steer released slows turn rate at turn accel",
                Math.Abs(turn.YawSpeed - 48.0) < 1e-6);
            var brake = new VehicleState { Speed = 3.0, BrakeRequest = true };
            VehicleMotion.Step(brake, 0.2);
            Check("brake stops faster than coasting and clears the request",
                Math.Abs(brake.Speed - 2.0) < 1e-9 && !brake.BrakeRequest);
            var paused = new VehicleState { Speed = 2.0, YawSpeed = 30.0 };
            VehicleMotion.Step(paused, 0.0);
            Check("a zero tick changes nothing",
                paused.Speed == 2.0 && paused.YawSpeed == 30.0);
            var readSheet = new SheetInstance { Vehicle = new VehicleState { Speed = 2.25, YawSpeed = -60.0 } };
            var readContext = new EventContext { Sheet = readSheet, Me = null };
            Check("my current speed and my turn speed read the vehicle state",
                Math.Abs(readContext.ReadMy("current speed").AsNumber() - 2.25) < 1e-9 &&
                Math.Abs(readContext.ReadMy("turn speed").AsNumber() + 60.0) < 1e-9 &&
                new EventContext { Sheet = new SheetInstance() }.ReadMy("current speed").AsNumber() == 0);
        }
        // ---- GTA2 language upgrade 1: keyed tables (arrays / tables / dictionaries) ----
        {
            StatementNode tableSet = Body("when scene starts\n  set Respect key \"Zaibatsu\" to 10")[0].Statement;
            Check("`set Respect key ... to ...` parses as a table key write",
                tableSet is SetTableKeyNode tableSetNode &&
                tableSetNode.Target.Owner == "" && tableSetNode.Target.Name == "Respect" &&
                tableSetNode.Key is TextValue tableSetKey && tableSetKey.Text == "Zaibatsu" &&
                tableSetNode.Value is NumberValue tableSetValue && tableSetValue.Value == 10);
            StatementNode localTableSet = Body("when scene starts\n  set my Respect key \"Zaibatsu\" to 10")[0].Statement;
            Check("`set my Respect key ...` parses as a local table key write",
                localTableSet is SetTableKeyNode localSet && localSet.Target.Owner == "my" &&
                localSet.Target.Name == "Respect");
            StatementNode tableAdd = Body("when scene starts\n  add 5 to Respect key \"Zaibatsu\"")[0].Statement;
            Check("`add 5 to Respect key ...` parses as a table key add",
                tableAdd is AddTableKeyNode addTable && addTable.Target.Name == "Respect" &&
                addTable.Key is TextValue addKey && addKey.Text == "Zaibatsu" &&
                addTable.Amount is NumberValue addAmount && addAmount.Value == 5);
            StatementNode tableRemove = Body("when scene starts\n  remove key \"Zaibatsu\" from Respect")[0].Statement;
            Check("`remove key ... from ...` parses as a table key removal",
                tableRemove is RemoveTableKeyNode removeTable && removeTable.Target.Name == "Respect" &&
                removeTable.Key is TextValue removeKey && removeKey.Text == "Zaibatsu");
            StatementNode tableClear = Body("when scene starts\n  clear Respect")[0].Statement;
            Check("`clear Respect` parses as a table clear",
                tableClear is ClearTableNode clearTable && clearTable.Target.Name == "Respect");
            Check("`clear orders` stays an ordinary action",
                Body("when scene starts\n  clear orders")[0].Statement is RawActionNode);
            SetNode tableRead = FirstSet("when scene starts\n  set Total to Respect key \"Zaibatsu\"");
            Check("a table key read parses as a value",
                tableRead != null && tableRead.Value is TableKeyValue tableReadNode &&
                tableReadNode.Table.Name == "Respect" && tableReadNode.Key is TextValue readKey &&
                readKey.Text == "Zaibatsu");
            SetNode dynamicKeyRead = FirstSet("when scene starts\n  set Total to my Respect key my Gang");
            Check("a table key read takes a variable key and a local table",
                dynamicKeyRead != null && dynamicKeyRead.Value is TableKeyValue dynamicTableNode &&
                dynamicTableNode.Table.Owner == "my" && dynamicTableNode.Table.Name == "Respect" &&
                dynamicTableNode.Key is VariableValue dynamicKey && dynamicKey.Owner == "my" &&
                dynamicKey.Name == "Gang");
            SetNode tablePickSet = FirstSet("when scene starts\n  set GangPick to random key of Respect");
            Check("`random key of Respect` parses as a value",
                tablePickSet != null && tablePickSet.Value is RandomTableKeyValue pickNode &&
                pickNode.Table.Name == "Respect");
            ConditionNode tableHas = Conditions.Parse(Cond("Respect has key \"Zaibatsu\""));
            Check("`Respect has key ...` parses as a condition",
                tableHas.Kind == ConditionKind.TableHasKey && tableHas.Target.Name == "Respect" &&
                !tableHas.Negated && tableHas.Right is TextValue hasKey && hasKey.Text == "Zaibatsu");
            ConditionNode tableNotHas = Conditions.Parse(Cond("Respect does not have key \"Zaibatsu\""));
            Check("`does not have key` negates the table key condition",
                tableNotHas.Kind == ConditionKind.TableHasKey && tableNotHas.Negated);
            ConditionNode tableCountCond = Conditions.Parse(Cond("count of Respect is higher than 1"));
            Check("count of a table parses as an ordinary condition",
                tableCountCond.Kind == ConditionKind.Higher);

            bool tableSetNoTo = false;
            try { Parse("when scene starts\n  set Respect key \"Zaibatsu\" 10"); }
            catch (ParseException) { tableSetNoTo = true; }
            Check("a table key write without `to` fails at load", tableSetNoTo);
            bool tableSetNoKey = false;
            try { Parse("when scene starts\n  set Respect key to 10"); }
            catch (ParseException) { tableSetNoKey = true; }
            Check("a table key write with no key fails at load", tableSetNoKey);
            bool tableRemoveNoFrom = false;
            try { Parse("when scene starts\n  remove key \"Zaibatsu\" Respect"); }
            catch (ParseException) { tableRemoveNoFrom = true; }
            Check("`remove key` without `from` fails at load", tableRemoveNoFrom);
            bool tableReadLowerName = false;
            try { Parse("when scene starts\n  set Total to respect key \"x\""); }
            catch (ParseException) { tableReadLowerName = true; }
            Check("a lowercase word is not a global table", tableReadLowerName);

            System.Reflection.MethodInfo tableRunBody = typeof(EventRuntime).GetMethod("RunBody",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var tableLog = new List<string>();
            var tableRuntime = new EventRuntime(new NullEventWorld()) { CapturedWarnings = tableLog };
            var tableVars = new EventVariables();
            var tableSheet = new SheetInstance { Variables = tableVars };
            ProgramFile tableProgram = Parse(@"
when scene starts
  set Respect key ""Zaibatsu"" to 10
  set Total to Respect key ""Zaibatsu""
  set PickName to random key of Respect
  add 5 to Respect key ""Zaibatsu""
  add 2 to Respect key ""Loonies""
  set TotalAfterAdd to Respect key ""Zaibatsu""
  set LooniesAfterAdd to Respect key ""Loonies""
  set CountAfterAdd to count of Respect
  if Respect has key ""Loonies""
    set HasLoonies to 1
  if Respect does not have key ""Rednecks""
    set NoRednecks to 1
  set MissingKey to Respect key ""Rednecks""
  set MissingKeyAgain to Respect key ""Rednecks""
  remove key ""Loonies"" from Respect
  set CountAfterRemove to count of Respect
  clear Respect
  set CountAfterClear to count of Respect
  if Respect has key ""Zaibatsu""
    set StillThere to 1");
            tableSheet.Program = tableProgram;
            var tableContext = new EventContext
            {
                Runtime = tableRuntime,
                Sheet = tableSheet,
                Scratch = new Dictionary<string, ValueBox>(),
            };
            tableRunBody.Invoke(tableRuntime,
                new object[] { tableSheet, 0, tableProgram.Events[0].Body, 0, true, true, tableContext });
            Check("headless: set, get, add, count, has-key, remove and clear run on a table",
                tableVars.GetGlobal("Total").AsNumber() == 10 &&
                tableVars.GetGlobal("TotalAfterAdd").AsNumber() == 15 &&
                tableVars.GetGlobal("LooniesAfterAdd").AsNumber() == 2 &&
                tableVars.GetGlobal("CountAfterAdd").AsNumber() == 2 &&
                tableVars.GetGlobal("HasLoonies").AsNumber() == 1 &&
                tableVars.GetGlobal("NoRednecks").AsNumber() == 1 &&
                tableVars.GetGlobal("MissingKey").AsNumber() == 0 &&
                tableVars.GetGlobal("MissingKeyAgain").AsNumber() == 0 &&
                tableVars.GetGlobal("CountAfterRemove").AsNumber() == 1 &&
                tableVars.GetGlobal("CountAfterClear").AsNumber() == 0 &&
                !tableVars.HasGlobal("StillThere") &&
                tableVars.GetGlobal("PickName").AsText() == "Zaibatsu");
            Check("headless: a missing table key warns once",
                tableLog.Count == 1 && tableLog[0].Contains("Rednecks"));
            var scalarTableLog = new List<string>();
            var scalarTableVars = new EventVariables();
            scalarTableVars.SetGlobal("Plain", ValueBox.OfNumber(5));
            var scalarTableContext = new EventContext
            {
                Runtime = new EventRuntime(new NullEventWorld()) { CapturedWarnings = scalarTableLog },
                Sheet = new SheetInstance { Variables = scalarTableVars },
            };
            scalarTableContext.Evaluate(new TableKeyValue
            {
                Table = new VariableValue { Name = "Plain" },
                Key = new TextValue { Text = "K" },
            });
            scalarTableContext.Evaluate(new TableKeyValue
            {
                Table = new VariableValue { Name = "Plain" },
                Key = new TextValue { Text = "K" },
            });
            Check("reading a plain variable as a table warns once",
                scalarTableLog.Count == 1 && scalarTableLog[0].Contains("plain variable"));

            var localTableVars = new EventVariables();
            var localHost = new object();
            localTableVars.SetLocalKey(localHost, "Inventory", "Sword", ValueBox.OfNumber(2));
            localTableVars.SetLocalKey(localHost, "Inventory", "Shield", ValueBox.OfText("Wood"));
            Check("local table keys set and read per host",
                localTableVars.TryGetLocalKey(localHost, "Inventory", "Sword", out ValueBox swordBox) && swordBox.AsNumber() == 2 &&
                localTableVars.TryGetLocalKey(localHost, "Inventory", "Shield", out ValueBox shieldBox) && shieldBox.AsText() == "Wood" &&
                localTableVars.LocalKeyCount(localHost, "Inventory") == 2 &&
                localTableVars.HasLocalTable(localHost, "Inventory"));
            localTableVars.SetLocal(localHost, "Health", ValueBox.OfNumber(50));
            var localNames = new List<string>(localTableVars.LocalNames(localHost));
            Check("a save's local name list includes tables and plain locals",
                localNames.Contains("Health") && localNames.Contains("Inventory"));
            localTableVars.SetLocalKey(localHost, "Health", "Max", ValueBox.OfNumber(100));
            Check("writing a key to a plain local turns it into a table",
                !localTableVars.HasLocal(localHost, "Health") && localTableVars.HasLocalTable(localHost, "Health"));
            localTableVars.RemoveLocalKey(localHost, "Inventory", "Sword");
            Check("remove key drops one local key",
                localTableVars.LocalKeyCount(localHost, "Inventory") == 1 &&
                !localTableVars.HasLocalKey(localHost, "Inventory", "Sword"));
            localTableVars.ClearLocalTable(localHost, "Inventory");
            Check("clear drops a local table",
                !localTableVars.HasLocalTable(localHost, "Inventory") &&
                localTableVars.LocalKeyCount(localHost, "Inventory") == 0);

            var warnVars = new EventVariables();
            var warnMessages = new List<string>();
            warnVars.OnWarning += message => warnMessages.Add(message);
            warnVars.GetGlobalKey("Respect", "Missing");
            warnVars.GetGlobalKey("Respect", "Missing");
            Check("a missing key warns once through the variable store",
                warnMessages.Count == 1 && warnMessages[0].Contains("Missing"));

            var saveTableVars = new EventVariables();
            saveTableVars.SetGlobal("Score", ValueBox.OfNumber(7));
            saveTableVars.SetGlobalKey("Respect", "Zaibatsu", ValueBox.OfNumber(10));
            saveTableVars.SetGlobalKey("Respect", "Loonies", ValueBox.OfNumber(-5));
            var tableSave = SaveSnapshot.Capture(saveTableVars, new SaveScene { Name = "" });
            SaveVariable savedTableVar = Saved(tableSave, "Respect");
            Check("capture saves a global table with its keys sorted",
                savedTableVar != null && savedTableVar.Kind == "table" &&
                savedTableVar.Entries.Count == 2 && savedTableVar.Entries[0].Name == "Loonies" &&
                savedTableVar.Entries[1].Name == "Zaibatsu");
            string tableTemp = Path.Combine(Path.GetTempPath(),
                "table-save-" + Guid.NewGuid().ToString("N") + ".json");
            SaveFile.WritePath(tableTemp, tableSave);
            SaveFileResult tableReadBack = SaveFile.TryReadPath(tableTemp);
            string tableJson = File.Exists(tableTemp) ? File.ReadAllText(tableTemp) : "";
            try { if (File.Exists(tableTemp)) File.Delete(tableTemp); } catch { }
            SaveVariable readTableVar = tableReadBack.Data != null ? Saved(tableReadBack.Data, "Respect") : null;
            Check("a table survives the save file round trip",
                tableReadBack.Loaded && readTableVar != null && readTableVar.Kind == "table" &&
                readTableVar.Entries.Count == 2 && tableJson.Contains("\"entries\""));
            var restoredVars = new EventVariables();
            SaveSnapshot.RestoreGlobals(restoredVars, tableSave);
            Check("restoring globals puts a table back",
                restoredVars.TryGetGlobalKey("Respect", "Zaibatsu", out ValueBox restoredZ) && restoredZ.AsNumber() == 10 &&
                restoredVars.TryGetGlobalKey("Respect", "Loonies", out ValueBox restoredL) && restoredL.AsNumber() == -5 &&
                !restoredVars.HasGlobal("Respect") && restoredVars.GetGlobal("Score").AsNumber() == 7);
            var shareTarget = new EventVariables();
            SaveSnapshot.ShareGlobals(saveTableVars, new[] { shareTarget });
            Check("ShareGlobals copies tables to every sheet store",
                shareTarget.TryGetGlobalKey("Respect", "Zaibatsu", out ValueBox sharedZ) && sharedZ.AsNumber() == 10);
            var carryVars = new EventVariables();
            carryVars.CarryValuesFrom(saveTableVars, name => name == "Respect");
            Check("hot reload carry copies a surviving table",
                carryVars.HasGlobalTable("Respect") && carryVars.GlobalKeyCount("Respect") == 2 &&
                !carryVars.HasGlobal("Score"));
            saveTableVars.SaveStats();
            saveTableVars.SetGlobalKey("Respect", "Zaibatsu", ValueBox.OfNumber(99));
            saveTableVars.LoadStats();
            Check("save stats / load stats restores tables",
                saveTableVars.TryGetGlobalKey("Respect", "Zaibatsu", out ValueBox statsZ) && statsZ.AsNumber() == 10);
            saveTableVars.WipeGlobals();
            Check("wipe game variables clears tables",
                !saveTableVars.HasGlobalTable("Respect") && saveTableVars.GlobalKeyCount("Respect") == 0);

            var condVars = new EventVariables();
            condVars.SetGlobalKey("Respect", "Zaibatsu", ValueBox.OfNumber(1));
            var condContext = new EventContext { Sheet = new SheetInstance { Variables = condVars } };
            Check("the table has-key condition evaluates true and false",
                Conditions.Evaluate(Conditions.Parse(Cond("Respect has key \"Zaibatsu\"")), condContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("Respect has key \"Loonies\"")), condContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("Respect does not have key \"Loonies\"")), condContext));
            Check("a table key value evaluates through the context",
                condContext.Evaluate(new TableKeyValue { Table = new VariableValue { Name = "Respect" }, Key = new TextValue { Text = "Zaibatsu" } }).AsNumber() == 1 &&
                condContext.Evaluate(new RandomTableKeyValue { Table = new VariableValue { Name = "Respect" } }).AsText() == "Zaibatsu" &&
                condContext.Evaluate(new TableKeyValue { Table = new VariableValue { Name = "Respect" }, Key = new TextValue { Text = "Missing" } }).AsNumber() == 0);
        }

        // ---- GTA2 language upgrade 8: variables by text name (dynamic lookup) ----
        {
            StatementNode namedSet = Body("when scene starts\n  set variable named my StatName to 5")[0].Statement;
            Check("`set variable named my StatName to 5` parses as a named write",
                namedSet is SetVariableNamedNode namedSetNode && namedSetNode.Owner == "" &&
                namedSetNode.Name is VariableValue namedSetName && namedSetName.Owner == "my" &&
                namedSetName.Name == "StatName" &&
                namedSetNode.Value is NumberValue namedSetValue && namedSetValue.Value == 5);
            StatementNode localNamedSet = Body("when scene starts\n  set my variable named \"Score\" to 5")[0].Statement;
            Check("`set my variable named ...` parses as a local named write",
                localNamedSet is SetVariableNamedNode localNamedSetNode &&
                localNamedSetNode.Owner == "my" && localNamedSetNode.Name is TextValue localNamedName &&
                localNamedName.Text == "Score");
            StatementNode namedAdd = Body("when scene starts\n  add 5 to variable named my StatName")[0].Statement;
            Check("`add 5 to variable named ...` parses as a named add",
                namedAdd is AddVariableNamedNode namedAddNode && namedAddNode.Owner == "" &&
                namedAddNode.Name is VariableValue namedAddName && namedAddName.Name == "StatName" &&
                namedAddNode.Amount is NumberValue namedAddAmount && namedAddAmount.Value == 5);
            StatementNode localNamedAdd = Body("when scene starts\n  add 5 to my variable named my StatName")[0].Statement;
            Check("`add ... to my variable named ...` parses as a local named add",
                localNamedAdd is AddVariableNamedNode localNamedAddNode && localNamedAddNode.Owner == "my");
            SetNode namedRead = FirstSet("when scene starts\n  set Total to get variable named my StatName");
            Check("`get variable named ...` parses as a value",
                namedRead != null && namedRead.Value is VariableNamedValue namedReadNode &&
                namedReadNode.Owner == "" && namedReadNode.Name is VariableValue namedReadName &&
                namedReadName.Owner == "my" && namedReadName.Name == "StatName");
            SetNode bareNamedRead = FirstSet("when scene starts\n  set Total to variable named \"Score\"");
            Check("`variable named ...` works without `get`",
                bareNamedRead != null && bareNamedRead.Value is VariableNamedValue bareNamedNode &&
                bareNamedNode.Name is TextValue bareNamedText && bareNamedText.Text == "Score");
            SetNode localNamedRead = FirstSet("when scene starts\n  set Total to my variable named my StatName");
            Check("`my variable named ...` reads one actor's local",
                localNamedRead != null && localNamedRead.Value is VariableNamedValue localNamedReadNode &&
                localNamedReadNode.Owner == "my");
            SetNode joinedNamedRead = FirstSet("when scene starts\n  set Total to get variable named (my Prefix + \"Score\")");
            Check("a joined name uses parentheses",
                joinedNamedRead != null && joinedNamedRead.Value is VariableNamedValue joinedNamedNode &&
                joinedNamedNode.Name is ExpressionValue);
            ConditionNode namedRightCond = Conditions.Parse(Cond("Score is get variable named my Goal"));
            Check("a dynamic name works on the right of a condition",
                namedRightCond.Kind == ConditionKind.Equal && namedRightCond.Right is VariableNamedValue);
            ConditionNode namedLeftCond = Conditions.Parse(Cond("get variable named my StatName is higher than 3"));
            Check("a dynamic name works on the left of a condition",
                namedLeftCond.Kind == ConditionKind.Higher &&
                namedLeftCond.LeftValue is VariableNamedValue namedLeftNode &&
                namedLeftNode.Owner == "" && namedLeftNode.Name is VariableValue namedLeftName &&
                namedLeftName.Name == "StatName");
            EventRuntime.RepeatSpec namedRepeat = EventRuntime.ParseRepeat(
                Body("when scene starts\n  repeat get variable named my RepeatCount times")[0].Words);
            Check("a repeat count accepts a variable named read",
                namedRepeat.Kind == RepeatKind.Count && namedRepeat.CountNode is VariableNamedValue);
            List<Token> namedTriggerWords = Body("when scene starts\n  set Score to get variable named my Goal")[0].Words;
            ValueNode namedTriggerValue = TriggerClassifier.ReadValue(namedTriggerWords, 3);
            Check("the trigger value reader accepts a variable named read",
                namedTriggerValue is VariableNamedValue);

            bool namedNoTo = false;
            try { Parse("when scene starts\n  set variable named my StatName 5"); }
            catch (ParseException) { namedNoTo = true; }
            Check("a named write without `to` fails at load", namedNoTo);
            bool namedNoName = false;
            try { Parse("when scene starts\n  set variable named to 5"); }
            catch (ParseException) { namedNoName = true; }
            Check("a named write with no name fails at load", namedNoName);
            bool namedReadNoName = false;
            try { Parse("when scene starts\n  set Total to get variable named"); }
            catch (ParseException) { namedReadNoName = true; }
            Check("a named read with no name fails at load", namedReadNoName);
            bool namedAddNoName = false;
            try { Parse("when scene starts\n  add 5 to variable named"); }
            catch (ParseException) { namedAddNoName = true; }
            Check("a named add with no name fails at load", namedAddNoName);

            System.Reflection.MethodInfo namedRunBody = typeof(EventRuntime).GetMethod("RunBody",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var dynLog = new List<string>();
            var dynRuntime = new EventRuntime(new NullEventWorld()) { CapturedWarnings = dynLog };
            var dynVars = new EventVariables();
            var dynSheet = new SheetInstance { Variables = dynVars };
            ProgramFile dynProgram = Parse(@"
when scene starts
  set StatName to ""Score""
  set Score to 7
  set Total to get variable named StatName
  set variable named StatName to 20
  add 5 to variable named StatName
  set variable named ""score"" to 30
  set TotalLower to get variable named ""score""
  set MissingTotal to get variable named ""NoSuch""
  set MissingTotalAgain to get variable named ""NoSuch""
  set NewName to ""Fresh""
  set variable named NewName to 9
  add 2 to variable named NewName
  set variable named """" to 1");
            dynSheet.Program = dynProgram;
            var dynContext = new EventContext
            {
                Runtime = dynRuntime,
                Sheet = dynSheet,
                Scratch = new Dictionary<string, ValueBox>(),
            };
            namedRunBody.Invoke(dynRuntime,
                new object[] { dynSheet, 0, dynProgram.Events[0].Body, 0, true, true, dynContext });
            bool sawMissingWarning = false;
            bool sawEmptyWarning = false;
            foreach (string warning in dynLog)
            {
                if (warning.Contains("NoSuch")) sawMissingWarning = true;
                if (warning.Contains("empty name")) sawEmptyWarning = true;
            }
            Check("headless: named read, write and add run on globals",
                dynVars.GetGlobal("Total").AsNumber() == 7 &&
                dynVars.GetGlobal("Score").AsNumber() == 30 &&
                dynVars.GetGlobal("TotalLower").AsNumber() == 30 &&
                dynVars.GetGlobal("MissingTotal").AsNumber() == 0 &&
                dynVars.GetGlobal("MissingTotalAgain").AsNumber() == 0 &&
                dynVars.GetGlobal("Fresh").AsNumber() == 11 &&
                !dynVars.HasGlobal(""));
            Check("headless: a missing or empty named variable warns once each",
                dynLog.Count == 2 && sawMissingWarning && sawEmptyWarning);

            var condNamedVars = new EventVariables();
            condNamedVars.SetGlobal("Score", ValueBox.OfNumber(10));
            condNamedVars.SetGlobal("StatName", ValueBox.OfText("Score"));
            condNamedVars.SetGlobal("Goal", ValueBox.OfText("Score"));
            var condNamedContext = new EventContext { Sheet = new SheetInstance { Variables = condNamedVars } };
            Check("a dynamic name condition compares true and false on the left",
                Conditions.Evaluate(Conditions.Parse(Cond("get variable named StatName is higher than 3")), condNamedContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("get variable named StatName is higher than 20")), condNamedContext));
            Check("a dynamic name condition compares on the right",
                Conditions.Evaluate(Conditions.Parse(Cond("Score is get variable named StatName")), condNamedContext) &&
                Conditions.Evaluate(Conditions.Parse(Cond("Score is get variable named Goal")), condNamedContext) &&
                !Conditions.Evaluate(Conditions.Parse(Cond("Score is get variable named NoName")), condNamedContext));
            Check("a variable named value evaluates through the context",
                condNamedContext.Evaluate(new VariableNamedValue
                {
                    Owner = "",
                    Name = new TextValue { Text = "score" },
                }).AsNumber() == 10 &&
                condNamedContext.Evaluate(new VariableNamedValue
                {
                    Owner = "",
                    Name = new TextValue { Text = "Nosuch" },
                }).IsNone());
        }

        {
            // ---- Inventory drag (task 68): the pure rules ----
            var dragBoxes = new List<DragSlotBox>
            {
                new DragSlotBox { Slot = 1, MinX = 10, MinY = 10, MaxX = 20, MaxY = 20 },
                new DragSlotBox { Slot = 2, MinX = 20, MinY = 10, MaxX = 30, MaxY = 20 },
            };
            Check("inventory drag: a point inside a slot box hits its cell",
                InventoryDrag.SlotAt(dragBoxes, 15, 15) == 1 &&
                InventoryDrag.SlotAt(dragBoxes, 25, 15) == 2);
            Check("inventory drag: a slot box edge counts as inside",
                InventoryDrag.SlotAt(dragBoxes, 10, 10) == 1 &&
                InventoryDrag.SlotAt(dragBoxes, 30, 20) == 2);
            Check("inventory drag: a point outside every slot box hits nothing",
                InventoryDrag.SlotAt(dragBoxes, 9.9, 15) == 0 &&
                InventoryDrag.SlotAt(dragBoxes, 15, 20.1) == 0 &&
                InventoryDrag.SlotAt(new List<DragSlotBox>(), 15, 15) == 0 &&
                InventoryDrag.SlotAt(null, 15, 15) == 0);
            Check("inventory drag: a slot box with slot 0 is skipped",
                InventoryDrag.SlotAt(new List<DragSlotBox>
                {
                    new DragSlotBox { Slot = 0, MinX = 0, MinY = 0, MaxX = 100, MaxY = 100 },
                }, 50, 50) == 0);

            Check("inventory drag: the drag threshold is BoxSelect's 4 px",
                !InventoryDrag.IsDrag(100, 100, 104, 100) &&
                InventoryDrag.IsDrag(100, 100, 104.1, 100) &&
                !InventoryDrag.IsDrag(100, 100, 102, 102));

            var dragGrid = new GridInventory(4, 2);
            dragGrid.TryPlace("Sword", 0, 0, 1, 2, 1, out _);
            dragGrid.TryPlace("Ring", 2, 0, 1, 1, 1, out _);
            // Slots are 1-based, row-major: 1=(0,0) 2=(1,0) 3=(2,0) 4=(3,0) 5=(0,1) ...
            Check("inventory drag: a drop on an empty cell moves the item",
                InventoryDrag.ResolveDrop(dragGrid, 5, 2, out GridRefusal moveRefusal) == InventoryDropKind.Move &&
                moveRefusal == GridRefusal.None &&
                ReferenceEquals(dragGrid.ItemAt(0), dragGrid.ItemAt(4)));
            Check("inventory drag: a drop on the item's own footprint cancels",
                InventoryDrag.ResolveDrop(dragGrid, 5, 1, out _) == InventoryDropKind.Cancel &&
                InventoryDrag.ResolveDrop(dragGrid, 1, 5, out _) == InventoryDropKind.Cancel &&
                InventoryDrag.ResolveDrop(dragGrid, 5, 5, out _) == InventoryDropKind.Cancel);
            Check("inventory drag: a drop on another item is refused and leaves the grid unchanged",
                InventoryDrag.ResolveDrop(dragGrid, 5, 3, out GridRefusal taken) == InventoryDropKind.Refused &&
                taken == GridRefusal.CellTaken &&
                ReferenceEquals(dragGrid.ItemAt(0), dragGrid.ItemAt(4)) &&
                dragGrid.ItemAt(2).Name == "Ring");
            Check("inventory drag: a drop outside the grid cancels",
                InventoryDrag.ResolveDrop(dragGrid, 5, 0, out _) == InventoryDropKind.Cancel &&
                InventoryDrag.ResolveDrop(dragGrid, 5, 99, out _) == InventoryDropKind.Cancel);
            Check("inventory drag: an empty source cancels",
                InventoryDrag.ResolveDrop(dragGrid, 4, 2, out _) == InventoryDropKind.Cancel);

            var offGrid = new GridInventory(4, 2);
            offGrid.TryPlace("Crate", 0, 0, 2, 2, 1, out _);
            Check("inventory drag: a footprint that would run off the grid is refused and kept",
                InventoryDrag.ResolveDrop(offGrid, 1, 4, out GridRefusal outOfBounds) == InventoryDropKind.Refused &&
                outOfBounds == GridRefusal.OutOfBounds &&
                ReferenceEquals(offGrid.ItemAt(0), offGrid.ItemAt(5)) &&
                offGrid.ItemAt(3) == null);
            Check("inventory drag: a 2x2 item's own footprint cancels wherever it is grabbed",
                InventoryDrag.IsOwnFootprint(offGrid, 6, 2) &&
                InventoryDrag.IsOwnFootprint(offGrid, 2, 5) &&
                !InventoryDrag.IsOwnFootprint(offGrid, 1, 3));

            var movedGrid = new GridInventory(4, 2);
            movedGrid.TryPlace("Sword", 0, 0, 1, 2, 1, out _);
            Check("inventory drag: a 1x2 Sword moves as one footprint from its bottom cell",
                movedGrid.Move(4, 1) &&
                ReferenceEquals(movedGrid.ItemAt(1), movedGrid.ItemAt(5)) &&
                movedGrid.ItemAt(0) == null && movedGrid.ItemAt(4) == null);

            Check("inventory drag: Escape while dragging cancels",
                InventoryDrag.CancelRequested(true, true) &&
                !InventoryDrag.CancelRequested(true, false) &&
                !InventoryDrag.CancelRequested(false, true));

            InventoryDrag.GhostOffset(110, 220, 100, 200, out double ghostDx, out double ghostDy);
            InventoryDrag.GhostOffset(50, 70, 50, 70, out double centeredDx, out double centeredDy);
            Check("inventory drag: the ghost keeps the press offset inside the cell",
                ghostDx == -10 && ghostDy == -20 && centeredDx == 0 && centeredDy == 0);

            Check("inventory drag: the Canvas screen-box layout parses into slot boxes",
                InventoryDrag.TryParseScreenRects("-360,100,64,64; -291,100,64,64", 800, 800, 600,
                    out List<DragSlotBox> screenBoxes) &&
                screenBoxes.Count == 2 &&
                screenBoxes[0].Slot == 1 && screenBoxes[0].MinX == 8 && screenBoxes[0].MaxX == 72 &&
                screenBoxes[0].MinY == 368 && screenBoxes[0].MaxY == 432 &&
                screenBoxes[1].Slot == 2 && screenBoxes[1].MinX == 77 && screenBoxes[1].MaxX == 141 &&
                InventoryDrag.SlotAt(screenBoxes, 40, 400) == 1 &&
                InventoryDrag.SlotAt(screenBoxes, 108, 400) == 2 &&
                InventoryDrag.SlotAt(screenBoxes, 40, 200) == 0);
            Check("inventory drag: the Canvas screen-box layout scales by screen width",
                InventoryDrag.TryParseScreenRects("-360,100,64,64", 800, 1600, 1200,
                    out List<DragSlotBox> scaledBoxes) &&
                scaledBoxes[0].MinX == 16 && scaledBoxes[0].MaxX == 144 &&
                scaledBoxes[0].MinY == 736 && scaledBoxes[0].MaxY == 864);
            Check("inventory drag: a bad or empty Canvas layout is rejected",
                !InventoryDrag.TryParseScreenRects("", 800, 800, 600, out _) &&
                !InventoryDrag.TryParseScreenRects("-360,100,64", 800, 800, 600, out _) &&
                !InventoryDrag.TryParseScreenRects("-360,x,64,64", 800, 800, 600, out _) &&
                !InventoryDrag.TryParseScreenRects("-360,100,64,64", 0, 800, 600, out _));

            // ---- Inventory drag (task 68): the sheet-facing triggers and readbacks ----
            TriggerDescriptor dragStartTrigger = TriggerClassifier.Classify(
                Triggers("slot 2 of grid InventoryGrid starts being dragged"));
            Check("inventory drag: `slot <n> of grid <thing> starts being dragged` classifies",
                dragStartTrigger.Kind == TriggerKind.SlotDragStarted &&
                dragStartTrigger.Slot == 2 && dragStartTrigger.Grid == "InventoryGrid");
            TriggerDescriptor dragStartAny = TriggerClassifier.Classify(
                Triggers("any slot of grid InventoryGrid starts being dragged"));
            Check("inventory drag: `any slot ... starts being dragged` is the wildcard",
                dragStartAny.Kind == TriggerKind.SlotDragStarted &&
                dragStartAny.Slot == 0 && dragStartAny.Grid == "InventoryGrid");
            TriggerDescriptor dragDropTrigger = TriggerClassifier.Classify(
                Triggers("slot 2 of grid InventoryGrid is dropped on slot 6 of grid InventoryGrid"));
            Check("inventory drag: `slot <n> ... is dropped on slot <m> ...` classifies",
                dragDropTrigger.Kind == TriggerKind.SlotDropped &&
                dragDropTrigger.Slot == 2 && dragDropTrigger.Grid == "InventoryGrid" &&
                dragDropTrigger.TargetSlot == 6 && dragDropTrigger.TargetGrid == "InventoryGrid");
            TriggerDescriptor dragDropAny = TriggerClassifier.Classify(
                Triggers("any slot of grid InventoryGrid is dropped"));
            Check("inventory drag: `any slot ... is dropped` is the wildcard",
                dragDropAny.Kind == TriggerKind.SlotDropped &&
                dragDropAny.Slot == 0 && dragDropAny.Grid == "InventoryGrid" &&
                dragDropAny.TargetSlot == 0 && dragDropAny.TargetGrid == "");

            var dragMatchRuntime = new EventRuntime(new NullEventWorld());
            var dragMatches = typeof(EventRuntime).GetMethod("Matches",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var dragMatchSheet = new SheetInstance();
            var dragStartSignal = new PushSignal
            {
                Kind = TriggerKind.SlotDragStarted, Grid = "InventoryGrid", Slot = 2,
            };
            var dragDropSignal = new PushSignal
            {
                Kind = TriggerKind.SlotDropped, Grid = "InventoryGrid", Slot = 2,
                TargetGrid = "InventoryGrid", TargetSlot = 6,
            };
            Check("inventory drag: the drag start trigger matches its slot and grid",
                (bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragStartTrigger, dragStartSignal }) &&
                !(bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragStartTrigger, new PushSignal { Kind = TriggerKind.SlotDragStarted, Grid = "InventoryGrid", Slot = 3 } }) &&
                !(bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragStartTrigger, new PushSignal { Kind = TriggerKind.SlotDragStarted, Grid = "OtherGrid", Slot = 2 } }));
            Check("inventory drag: the drop trigger matches both slots and grids",
                (bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragDropTrigger, dragDropSignal }) &&
                !(bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragDropTrigger, new PushSignal { Kind = TriggerKind.SlotDropped, Grid = "InventoryGrid", Slot = 2, TargetGrid = "InventoryGrid", TargetSlot = 7 } }) &&
                !(bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragDropTrigger, new PushSignal { Kind = TriggerKind.SlotDropped, Grid = "InventoryGrid", Slot = 1, TargetGrid = "InventoryGrid", TargetSlot = 6 } }));
            Check("inventory drag: the wildcard drop matches any source and target slot",
                (bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragDropAny, dragDropSignal }) &&
                !(bool)dragMatches.Invoke(dragMatchRuntime, new object[] { dragMatchSheet, dragDropAny, dragStartSignal }));

            var dragReadVars = new EventVariables();
            var dragReadActor = new object();
            EventRuntime.WriteDragReads(dragReadVars, dragReadActor, dragDropSignal);
            Check("inventory drag: the drop writes my DraggedSlot and my DropSlot",
                dragReadVars.GetLocal(dragReadActor, "DraggedSlot").AsNumber() == 2 &&
                dragReadVars.GetLocal(dragReadActor, "DropSlot").AsNumber() == 6);
            var dragStartReadVars = new EventVariables();
            EventRuntime.WriteDragReads(dragStartReadVars, dragReadActor, dragStartSignal);
            Check("inventory drag: the drag start writes my DraggedSlot only",
                dragStartReadVars.GetLocal(dragReadActor, "DraggedSlot").AsNumber() == 2 &&
                !dragStartReadVars.HasLocal(dragReadActor, "DropSlot"));

            // ---- Built exe: the GameFiles snapshot (GameFilesEmbedded) ----
            // A build output folder has no Assets/EventManager/GameFiles under it, so LoadAll must
            // still come up with the sheets from the embedded copies. Point the manager at a
            // folder that does not exist and load for real.
            Check("the embedded sheets include FPSLookTest",
                GameFilesEmbedded.TryGetEvent("FPSLookTest", out string fpsText) && fpsText != null);
            Check("the embedded FPSLookTest parses and still binds W",
                fpsText != null && new EventParser().Parse(fpsText) != null &&
                fpsText.Contains("when W is held"));
            Check("the embedded FPSLookTest lists six grass step clips",
                fpsText != null && fpsText.Contains("footstep_grass_01.wav") &&
                fpsText.Contains("footstep_grass_06.wav") &&
                !fpsText.Contains("GrassStepSound"));
            // LoadAll itself logs through the engine (its Debug calls are native in the shim),
            // so the merge is checked at its inputs instead: every embedded sheet parses, and
            // TryGetProgram — the save words' on-demand loader — resolves from the snapshot
            // alone when the folder does not exist.
            string parseFailure = null;
            foreach (string embeddedName in GameFilesEmbedded.EventNames)
            {
                GameFilesEmbedded.TryGetEvent(embeddedName, out string sheetText);
                try
                {
                    new EventParser().Parse(sheetText);
                }
                catch (Exception problem)
                {
                    parseFailure = embeddedName + ": " + problem.Message;
                    break;
                }
            }
            Check("every embedded sheet parses" +
                  (parseFailure == null ? "" : " (" + parseFailure + ")"), parseFailure == null);
            var builtManager = new EventManager();
            typeof(EventManager).GetField("folder",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(builtManager,
                    Path.Combine(Path.GetTempPath(), "misty-no-gamefiles-" + Guid.NewGuid().ToString("N")));
            Check("TryGetProgram falls back to the embedded sheet with no folder",
                builtManager.TryGetProgram("FPSLookTest") != null);
            Check("the embedded dialogues parse",
                GameFilesEmbedded.DialogueEntries.Length > 0 &&
                DialogueFiles.LoadEmbeddedText(GameFilesEmbedded.DialogueEntries[0].Name,
                    GameFilesEmbedded.DialogueEntries[0].Text).Error.Length == 0);
        }

        // ---- Runtime audio clips (Misty 0.5.4 AudioClip API) ----
        List<string> stepSplit = AudioClips.Split("a.wav, b.wav; c.wav ,, ;");
        Check("audio clip list splits on comma and semicolon",
            stepSplit.Count == 3 && stepSplit[0] == "a.wav" && stepSplit[1] == "b.wav" && stepSplit[2] == "c.wav");
        Check("an empty audio clip list has no choices", AudioClips.Split(" , ; ").Count == 0);
        Check("audio pick on an empty list is -1", AudioClips.Pick(0, -1, 0.5) == -1);
        Check("audio pick with one clip always returns 0",
            AudioClips.Pick(1, -1, 0.9) == 0 && AudioClips.Pick(1, 0, 0.1) == 0);
        bool pickStayedInRange = true;
        bool pickNeverRepeated = true;
        for (int last = 0; last < 6; last++)
        {
            for (int step = 0; step <= 20; step++)
            {
                double roll = step / 20.0;
                int picked = AudioClips.Pick(6, last, roll);
                if (picked < 0 || picked >= 6)
                    pickStayedInRange = false;
                if (picked == last)
                    pickNeverRepeated = false;
            }
        }
        Check("audio pick stays in range for every roll", pickStayedInRange);
        Check("audio pick never repeats the previous clip", pickNeverRepeated);
        Check("audio pick handles an invalid previous index",
            AudioClips.Pick(3, 99, 0.5) >= 0 && AudioClips.Pick(3, 99, 0.5) < 3);
        Check("footstep pitch varies around 1 by 6 percent",
            Math.Abs(AudioClips.Pitch(0) - 0.94) < 1e-9 &&
            Math.Abs(AudioClips.Pitch(0.5) - 1.0) < 1e-9 &&
            Math.Abs(AudioClips.Pitch(1) - 1.06) < 1e-9);
        Check("footstep volume varies around the level by 15 percent and clamps",
            Math.Abs(AudioClips.VaryVolume(0.5, 0.5) - 0.5) < 1e-9 &&
            Math.Abs(AudioClips.VaryVolume(0.5, 0) - 0.425) < 1e-9 &&
            Math.Abs(AudioClips.VaryVolume(0.5, 1) - 0.575) < 1e-9 &&
            Math.Abs(AudioClips.VaryVolume(1.0, 1) - 1.0) < 1e-9);
        var fakeClips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "hurt", "Assets/sounds/hurt.wav" },
            { "hit", "Assets/sounds/WAVS/HIT.WAV" },
            { "walk", "Assets/sounds/bge dragon 2.07 animation walk.wav" },
        };
        Check("audio loose name ignores folder and extension",
            AudioClips.MatchKey(fakeClips, "sounds/hurt.wav") == "Assets/sounds/hurt.wav");
        Check("audio full path resolves to the indexed clip",
            AudioClips.MatchKey(fakeClips, "Assets/sounds/WAVS/HIT.WAV") == "Assets/sounds/WAVS/HIT.WAV");
        Check("audio loose name tries the filename suffix",
            AudioClips.MatchKey(fakeClips, "bge dragon 2.07 animation walk") == "Assets/sounds/bge dragon 2.07 animation walk.wav");
        Check("audio loose name misses when no clip matches", AudioClips.MatchKey(fakeClips, "nope") == null);
        AudioClips.ResetIndex();
        IReadOnlyDictionary<string, string> realClips = AudioClips.Index;
        bool foundGrassSteps = true;
        for (int i = 1; i <= 6; i++)
        {
            string fileName = "footstep_grass_0" + i;
            string expected = "Assets/sounds/Footsteps/" + fileName + ".wav";
            if (!realClips.TryGetValue(fileName, out string indexedPath) || indexedPath != expected)
                foundGrassSteps = false;
        }
        Check("the audio index finds the six grass step clips", foundGrassSteps);
        List<string> looseGrass = AudioClips.CandidatePaths("footstep_grass_01");
        Check("a loose audio name tries its indexed project path first",
            looseGrass.Count > 0 && looseGrass[0] == "Assets/sounds/Footsteps/footstep_grass_01.wav");
        List<string> pathGrass = AudioClips.CandidatePaths("Assets/sounds/Footsteps/footstep_grass_02.wav");
        Check("an explicit audio path stays first",
            pathGrass.Count > 0 && pathGrass[0] == "Assets/sounds/Footsteps/footstep_grass_02.wav");

        // ---- shared actor reference resolution helper (ActorRefs) ----
        var refWorld = new TouchTagWorld();
        object refMe = refWorld.Add("Player1", "Player", 0, 0);
        object refOther = refWorld.Add("Block1", "Block", 20, 0);
        refWorld.Add("Waypoint", "", 5, 0);
        object refWaypointNear = refWorld.Add("Waypoint", "", 2, 0);
        object refGoal = refWorld.Add("Goal", "goal", 3, 0);
        var refWarnings = new List<string>();
        Action<string, bool> refWarn = (n, r) => refWarnings.Add(n + (r ? " random" : " nearest"));
        Func<int, object> refSlot = n => n == 1 ? refMe : n == 2 ? refOther : null;
        object refNearestOwner = null;
        Func<object, object> refNearestPlayer = owner => { refNearestOwner = owner; return refOther; };
        Func<string, ValueBox> refScratch = name =>
            name == "target" ? ValueBox.OfActor(refOther, "Block1") : null;

        Check("subject resolves me, empty, other and a scene name",
            ReferenceEquals(ActorRefs.ResolveSubject(refWorld, refMe, refOther, "me", null), refMe) &&
            ReferenceEquals(ActorRefs.ResolveSubject(refWorld, refMe, refOther, "", null), refMe) &&
            ReferenceEquals(ActorRefs.ResolveSubject(refWorld, refMe, refOther, "other", null), refOther) &&
            ReferenceEquals(ActorRefs.ResolveSubject(refWorld, refMe, refOther, "Block1", null), refOther));
        Check("subject resolves a scratch block actor holding an actor",
            ReferenceEquals(ActorRefs.ResolveSubject(refWorld, refMe, refOther, "target", refScratch), refOther));
        Check("subject does not resolve players, nearest or random (current rule)",
            ActorRefs.ResolveSubject(refWorld, refMe, refOther, "player 1", null) == null &&
            ActorRefs.ResolveSubject(refWorld, refMe, refOther, "nearest Waypoint", null) == null &&
            ActorRefs.ResolveSubject(refWorld, refMe, refOther, "random goal", null) == null);

        Check("target resolves player 1, Player1 and player 2 through the slot table",
            ReferenceEquals(ActorRefs.ResolveTarget(refWorld, refMe, refOther, "player 1", null, refSlot, refNearestPlayer, refWarn), refMe) &&
            ReferenceEquals(ActorRefs.ResolveTarget(refWorld, refMe, refOther, "Player1", null, refSlot, refNearestPlayer, refWarn), refMe) &&
            ReferenceEquals(ActorRefs.ResolveTarget(refWorld, refMe, refOther, "player 2", null, refSlot, refNearestPlayer, refWarn), refOther));
        Check("target resolves nearest player through the runtime pick",
            ReferenceEquals(ActorRefs.ResolveTarget(refWorld, refMe, refOther, "nearest player", null, refSlot, refNearestPlayer, refWarn), refOther) &&
            ReferenceEquals(refNearestOwner, refMe));
        Check("target resolves a scratch block actor",
            ReferenceEquals(ActorRefs.ResolveTarget(refWorld, refMe, refOther, "target", refScratch, refSlot, refNearestPlayer, refWarn), refOther));
        Check("nearest <name> picks the closest actor with that name",
            ReferenceEquals(ActorRefs.ResolveThing(refWorld, refMe, "nearest Waypoint", refSlot, refNearestPlayer, refWarn), refWaypointNear));
        Check("nearest falls back from name to a tag pick",
            ReferenceEquals(ActorRefs.ResolveThing(refWorld, refMe, "nearest goal", refSlot, refNearestPlayer, refWarn), refGoal));
        object refHidden = refWorld.Add("HiddenThing", "", 1, 0);
        refWorld.HideFromActors(refHidden);
        Check("nearest falls back from name and tag to FindActor",
            ReferenceEquals(ActorRefs.ResolveThing(refWorld, refMe, "nearest HiddenThing", refSlot, refNearestPlayer, refWarn), refHidden));
        refWarnings.Clear();
        Check("nearest of nothing returns null and warns",
            ActorRefs.ResolveThing(refWorld, refMe, "nearest NoSuchThing", refSlot, refNearestPlayer, refWarn) == null &&
            refWarnings.Count == 1 && refWarnings[0] == "nearest NoSuchThing nearest");
        object refRandomName = ActorRefs.ResolveThing(refWorld, refMe, "random Waypoint", refSlot, refNearestPlayer, refWarn);
        Check("random <name> picks one of the named actors",
            refRandomName != null && !ReferenceEquals(refRandomName, refMe));
        Check("random falls back from name to a tag pick",
            ReferenceEquals(ActorRefs.ResolveThing(refWorld, refMe, "random goal", refSlot, refNearestPlayer, refWarn), refGoal));
        Check("random falls back to FindActor",
            ReferenceEquals(ActorRefs.ResolveThing(refWorld, refMe, "random HiddenThing", refSlot, refNearestPlayer, refWarn), refHidden));
        Check("ResolveThing falls back to other and a scratch block actor",
            ReferenceEquals(ActorRefs.ResolveThing(refWorld, refMe, "other", refSlot, refNearestPlayer, refWarn, refOther, refScratch), refOther) &&
            ReferenceEquals(ActorRefs.ResolveThing(refWorld, refMe, "target", refSlot, refNearestPlayer, refWarn, refOther, refScratch), refOther));

        // self/descendant exclusion on the tag scan
        var refTagWorld = new TouchTagWorld();
        object refCenter = refTagWorld.Add("Center", "goal", 0, 0);
        object refGoalNear = refTagWorld.Add("Goal2", "goal", 2, 0);
        object refGoalChild = refTagWorld.Add("Goal3", "goal", 0.2, 0);
        refTagWorld.SetParent(refGoalChild, refCenter);
        Check("nearest tag fallback skips self and still scans tagged descendants (current rule)",
            ReferenceEquals(ActorRefs.ResolveThing(refTagWorld, refCenter, "nearest goal", null, null, refWarn), refGoalChild));
        object refRandomPick = ActorRefs.ResolveThing(refTagWorld, refCenter, "random goal", null, null, refWarn);
        Check("random tag fallback skips self",
            ReferenceEquals(refRandomPick, refGoalNear) || ReferenceEquals(refRandomPick, refGoalChild));
        List<object> refTagged = ActorRefs.TagCandidates(refTagWorld, "goal", refCenter, true);
        Check("tag candidates skip self and descendants, and keep everyone with no exclusion",
            refTagged.Count == 1 && ReferenceEquals(refTagged[0], refGoalNear) &&
            ActorRefs.TagCandidates(refTagWorld, "goal", null, false).Count == 3);
        object refTouched;
        bool refTouch = ActorRefs.TryTagContact(refTagWorld, "goal", refCenter,
            candidate => refTagWorld.Distance2D(refCenter, candidate) < 0.5, out refTouched);
        Check("TryTagContact skips a tagged self and a tagged descendant", !refTouch && refTouched == null);

        // condition target/subject via the runtime context
        Misty.GameObject refMeGo = (Misty.GameObject)Activator.CreateInstance(typeof(Misty.GameObject),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            null, new object[] { 2UL }, null);
        refWorld.AddExisting(refMeGo, "Hero", "", 0, 0);
        object refCrate = refWorld.Add("Crate1", "blocks", 4, 0);
        var refRuntime = new EventRuntime(refWorld);
        var refContext = new EventContext
        {
            Runtime = refRuntime,
            Me = refMeGo,
            Other = refOther,
            Sheet = new SheetInstance { Variables = new EventVariables() },
            Scratch = new Dictionary<string, ValueBox>(),
        };
        refContext.Scratch[EventContext.ScratchKey("target")] = ValueBox.OfActor(refOther, "Block1");
        Check("condition subject resolves me, other, scratch and a scene name, not player 1",
            ReferenceEquals(Conditions.ResolveSubject("me", refContext), refMeGo) &&
            ReferenceEquals(Conditions.ResolveSubject("other", refContext), refOther) &&
            ReferenceEquals(Conditions.ResolveSubject("target", refContext), refOther) &&
            ReferenceEquals(Conditions.ResolveSubject("Block1", refContext), refOther) &&
            Conditions.ResolveSubject("player 1", refContext) == null);
        Check("condition target resolves nearest <name> and tag, and does not resolve player 1",
            ReferenceEquals(Conditions.ResolveRangeTarget(refContext, "nearest Waypoint"), refWaypointNear) &&
            ReferenceEquals(Conditions.ResolveRangeTarget(refContext, "nearest blocks"), refCrate) &&
            Conditions.ResolveRangeTarget(refContext, "player 1") == null);
        refWorld.Place(refCrate, 0.2, 0);
        Check("me is touching nearest <tag> resolves the nearest tagged actor",
            Conditions.Evaluate(Conditions.Parse(Cond("me is touching nearest blocks")), refContext));
        refWorld.Place(refCrate, 4, 0);
        Check("me is touching nearest <tag> is false when far",
            !Conditions.Evaluate(Conditions.Parse(Cond("me is touching nearest blocks")), refContext));
        refWorld.Place(refOther, 0.2, 0);
        Check("me is touching other resolves `other`",
            Conditions.Evaluate(Conditions.Parse(Cond("me is touching other")), refContext));
        refWorld.Place(refOther, 20, 0);
        Check("me is touching other is false while they are apart",
            !Conditions.Evaluate(Conditions.Parse(Cond("me is touching other")), refContext));
        var refTagRuntime = new EventRuntime(refTagWorld);
        var refTagContext = new EventContext { Runtime = refTagRuntime };
        Check("Center is touching any goal skips its own tagged descendant",
            !Conditions.Evaluate(Conditions.Parse(Cond("Center is touching any goal")), refTagContext));
        refTagWorld.Place(refGoalNear, 0.3, 0);
        Check("Center is touching any goal is true for a tagged actor in reach",
            Conditions.Evaluate(Conditions.Parse(Cond("Center is touching any goal")), refTagContext));

        // trigger tag touch, named touch and exit `other`
        System.Reflection.MethodInfo refPollTouch = typeof(EventRuntime).GetMethod("PollTouchContact",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        System.Reflection.MethodInfo refExitOther = typeof(EventRuntime).GetMethod("ExitOther",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var refTriggerRuntime = new EventRuntime(refTagWorld);
        var refTriggerContext = new EventContext
        {
            Runtime = refTriggerRuntime,
            Me = null,
            Sheet = new SheetInstance { Variables = new EventVariables() },
        };
        TriggerDescriptor refTagTouch = TriggerClassifier.Classify(Triggers("me touches any goal"));
        object[] refTagArgs = { refCenter, refTagTouch, refTriggerContext, null };
        bool refTagHit = refPollTouch != null && (bool)refPollTouch.Invoke(refTriggerRuntime, refTagArgs);
        Check("me touches any <tag> hits the nearby tagged actor and not self or a descendant",
            refTagHit && ReferenceEquals(refTagArgs[3], refGoalNear));
        TriggerDescriptor refNamedTouch = TriggerClassifier.Classify(Triggers("me touches Hero"));
        refWorld.Place(refMe, 0, 0);
        object[] refNamedArgs = { refMe, refNamedTouch, refContext, null };
        bool refNamedHit = refPollTouch != null && (bool)refPollTouch.Invoke(refRuntime, refNamedArgs);
        Check("a named touch resolves through the shared helper", refNamedHit && ReferenceEquals(refNamedArgs[3], refMeGo));
        TriggerDescriptor refOtherTouch = TriggerClassifier.Classify(Triggers("me touches other"));
        refWorld.Place(refMe, 0, 0);
        refWorld.Place(refMeGo, 0.2, 0);
        refContext.Other = refMeGo;
        object[] refOtherArgs = { refMe, refOtherTouch, refContext, null };
        bool refOtherHit = refPollTouch != null && (bool)refPollTouch.Invoke(refRuntime, refOtherArgs);
        Check("a touch trigger naming other resolves it through ResolveThing",
            refOtherHit && ReferenceEquals(refOtherArgs[3], refMeGo));
        refContext.Other = refOther;
        TriggerDescriptor refNamedExit = TriggerClassifier.Classify(Triggers("me stops touching Block1"));
        TriggerDescriptor refTagExit = TriggerClassifier.Classify(Triggers("me stops touching any goal"));
        TriggerDescriptor refWallExit = TriggerClassifier.Classify(Triggers("me stops touching wall"));
        Check("exit other keeps the named target when it is still in the scene",
            ReferenceEquals(refExitOther.Invoke(refRuntime, new object[] { refNamedExit, refWaypointNear }), refOther));
        Check("exit other for a tag or wall keeps previous/empty as today",
            ReferenceEquals(refExitOther.Invoke(refTriggerRuntime, new object[] { refTagExit, refGoalNear }), refGoalNear) &&
            refExitOther.Invoke(refTriggerRuntime, new object[] { refWallExit, refGoalNear }) == null);
        TriggerDescriptor refGhostExit = TriggerClassifier.Classify(Triggers("me stops touching Ghost"));
        Check("exit other drops a previous actor with no name",
            refExitOther.Invoke(refRuntime, new object[] { refGhostExit, new object() }) == null);

        // name-or-tag and numbered-clone matching
        var refCloneWorld = new TouchTagWorld();
        object refClone = refCloneWorld.Add("Pellet 2", "", 0, 0);
        object refPlain = refCloneWorld.Add("Pellet2", "", 0, 0);
        object refTagOnly = refCloneWorld.Add("TagThing", "pelletTag", 0, 0);
        Check("MatchesThingOrTag matches a numbered clone, not a run-together name, and a tag",
            ActorRefs.MatchesThingOrTag(refCloneWorld, refClone, "Pellet") &&
            !ActorRefs.MatchesThingOrTag(refCloneWorld, refPlain, "Pellet") &&
            ActorRefs.MatchesThingOrTag(refCloneWorld, refTagOnly, "pelletTag") &&
            EventRuntime.MatchesThingOrTag(refCloneWorld, refClone, "Pellet") &&
            !ActorRefs.MatchesThingOrTag(refCloneWorld, refTagOnly, "TagThing2"));

        // ---- shared data-table names split into spaced `<Row> <Field>` globals ----
        ProgramFile splitData = Parse("when game starts\n" +
            "  set TankHeavy SightDistance to 10\n" +
            "  set TankHeavySightDistance to 7\n" +
            "  set Fireball Mana to 10\n" +
            "  set Fire Mastery Cost to 2\n");
        Check("a spaced `<Row> <Field>` set parses as one global name",
            ((SetNode)splitData.Events[0].Body[0].Statement).Target.Name == "TankHeavy SightDistance" &&
            ((SetNode)splitData.Events[0].Body[1].Statement).Target.Name == "TankHeavySightDistance" &&
            ((SetNode)splitData.Events[0].Body[2].Statement).Target.Name == "Fireball Mana" &&
            ((SetNode)splitData.Events[0].Body[3].Statement).Target.Name == "Fire Mastery Cost");

        EnemyTypes.LoadData(Parse("when game starts\n" +
            "  set TestType SightDistance to 3.5\n" +
            "  set TestType Health to 25\n" +
            "  set TestType Hostile to true\n"));
        var spacedVars = new EventVariables();
        Check("DataTable.LoadData reads spaced rows into EnemyTypes",
            EnemyTypes.TryStat(spacedVars, "TestType", "SightDistance", out ValueBox spacedSight) &&
            spacedSight.AsNumber() == 3.5 &&
            EnemyTypes.TryStat(spacedVars, "TestType", "Health", out ValueBox spacedHealth) &&
            spacedHealth.AsNumber() == 25 &&
            EnemyTypes.TryStat(spacedVars, "TestType", "Hostile", out ValueBox spacedHostile) &&
            spacedHostile.AsBoolean());

        SpellData.LoadData(Parse("when game starts\n" +
            "  set Fireball Mana to 10\n  set Fireball Cooldown to 1.2\n"));
        var fireballVars = new EventVariables();
        fireballVars.SetGlobal("FireballMana", ValueBox.OfNumber(4));
        Check("a legacy compact live global still reads as the spaced table field",
            SpellData.TryGet(fireballVars, "Fireball", out SpellStats legacySpell) &&
            legacySpell.Mana == 4 && legacySpell.Cooldown == 1.2);
        fireballVars.SetGlobal("Fireball Mana", ValueBox.OfNumber(9));
        Check("a spaced live global wins over the legacy compact alias",
            SpellData.TryGet(fireballVars, "Fireball", out SpellStats spacedSpell) &&
            spacedSpell.Mana == 9);

        var splitVars = new EventVariables();
        var splitCtx = new EventContext { Sheet = new SheetInstance { Variables = splitVars } };
        splitCtx.Write(new VariableValue { Name = "TankHeavy SightDistance" }, ValueBox.OfNumber(10));
        Check("a spaced table write stores the spaced global key",
            splitVars.HasGlobal("TankHeavy SightDistance") &&
            splitCtx.Read(new VariableValue { Name = "TankHeavy SightDistance" }).AsNumber() == 10);
        splitCtx.Write(new VariableValue { Name = "TankHeavySightDistance" }, ValueBox.OfNumber(4));
        Check("a legacy compact table write is an alias for the spaced global",
            splitCtx.Read(new VariableValue { Name = "TankHeavy SightDistance" }).AsNumber() == 4 &&
            !splitVars.HasGlobal("TankHeavySightDistance"));
        splitVars.SetGlobal("TankHeavySightDistance", ValueBox.OfNumber(99));
        Check("a spaced global beats a legacy compact global on read",
            splitCtx.Read(new VariableValue { Name = "TankHeavy SightDistance" }).AsNumber() == 4 &&
            splitCtx.Read(new VariableValue { Name = "TankHeavySightDistance" }).AsNumber() == 4);

        EnemyTypes.LoadData(Parse("when game starts\n  set Zombie SightDistance to 2\n"));
        var overrideVars = new EventVariables();
        overrideVars.SetGlobal("Zombie SightDistance", ValueBox.OfNumber(5));
        Check("a spaced live override wins over the file row",
            EnemyTypes.TryStat(overrideVars, "Zombie", "SightDistance", out ValueBox liveSight) &&
            liveSight.AsNumber() == 5);
        overrideVars.SetGlobal("ZombieSightDistance", ValueBox.OfNumber(1));
        Check("a spaced live override still wins over a legacy compact one",
            EnemyTypes.TryStat(overrideVars, "Zombie", "SightDistance", out ValueBox spacedWins) &&
            spacedWins.AsNumber() == 5);
        Check("field lookup reads the spaced live table global",
            FieldLookup.TryRead(overrideVars, "EnemyTypes", "Zombie", "SightDistance", out ValueBox fieldSight, out _) &&
            fieldSight.AsNumber() == 5);
        var overrideCtx = new EventContext { Sheet = new SheetInstance { Variables = overrideVars } };
        Check("a condition reads the spaced live table global",
            Conditions.Evaluate(Conditions.Parse(Cond("Zombie SightDistance is higher than 4")), overrideCtx) &&
            !Conditions.Evaluate(Conditions.Parse(Cond("Zombie SightDistance is higher than 5")), overrideCtx));

        Console.WriteLine(failures == 0 ? "ALL OK" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>The two metre offsets <see cref="CursorArt.Offset"/> gives, as a pair.</summary>
    private static (double, double) OffsetOf(double hotspotX, double hotspotY, double worldPerPixel)
    {
        CursorArt.Offset(hotspotX, hotspotY, worldPerPixel, out double right, out double up);
        return (Math.Round(right, 4), Math.Round(up, 4));
    }

    private static ProgramFile Parse(string source)
    {
        return new EventParser().Parse(source);
    }

    private static bool ParseFails(string source)
    {
        try
        {
            Parse(source);
            return false;
        }
        catch (ParseException)
        {
            return true;
        }
    }

    private static List<BodyLineNode> Body(string source)
    {
        return Parse(source).Events[0].Body;
    }

    private static SetNode FirstSet(string source)
    {
        foreach (BodyLineNode line in Body(source))
            if (line.Statement is SetNode set)
                return set;
        return null;
    }

    private static List<Token> Triggers(string source)
    {
        return Parse("when " + source + "\n  print \"x\"").Events[0].Trigger;
    }

    private static List<Token> Cond(string source)
    {
        return Body("when scene starts\n  if " + source + "\n  print \"x\"")[0].Words;
    }

    private static List<Token> Raw(string source)
    {
        foreach (BodyLineNode line in Body("when scene starts\n  " + source))
            if (line.Statement is RawActionNode raw)
                return raw.Words;
        return new List<Token>();
    }

    private static SetControlGroupNode FirstGroup(string source)
    {
        foreach (BodyLineNode line in Body(source))
            if (line.Statement is SetControlGroupNode group)
                return group;
        return null;
    }

    private static SaveVariable Saved(SaveData data, string name)
    {
        foreach (SaveVariable variable in data.Globals)
            if (variable != null && variable.Name == name)
                return variable;
        return null;
    }

    private static void Check(string label, bool ok)
    {
        if (!ok)
            failures++;
        Console.WriteLine((ok ? "ok   " : "FAIL ") + label);
    }

    /// <summary>One live sheet in the harness: the state a save records, held in plain fields.</summary>
    private sealed class FakeSheet
    {
        public object Host;
        public string Name = "";
        public string Source = "";
        public int Player;
        public bool Physics;
        public bool Active = true;
        public string State = "";
        public string LastState = "";
        public string SpawnedFrom = "";
        public bool HasSheet = true;
        public int Pushes;
        public SaveTransform Transform = new SaveTransform();
        public readonly Inventory Bag = new Inventory();
    }

    /// <summary>The actor half of a load with no engine: plain sheets and bags the harness can
    /// read back, so the merge and replace rules can be checked without a scene.</summary>
    private sealed class FakeSaveWorld : ISaveActorWorld
    {
        public readonly List<FakeSheet> Sheets = new List<FakeSheet>();

        public FakeSheet Add(string name, string source, bool hasSheet = true)
        {
            var sheet = new FakeSheet { Host = new object(), Name = name, Source = source, HasSheet = hasSheet };
            Sheets.Add(sheet);
            return sheet;
        }

        public FakeSheet SheetOf(object host)
        {
            foreach (FakeSheet sheet in Sheets)
                if (ReferenceEquals(sheet.Host, host))
                    return sheet;
            return null;
        }

        public IEnumerable<SaveActorView> Actors()
        {
            var views = new List<SaveActorView>();
            foreach (FakeSheet sheet in Sheets)
            {
                var view = new SaveActorView
                {
                    Host = sheet.Host, Source = sheet.Source, Actor = sheet.Name,
                    Player = sheet.Player, Physics = sheet.Physics, Active = sheet.Active,
                    State = sheet.State, SpawnedFrom = sheet.SpawnedFrom, Transform = sheet.Transform,
                };
                foreach (string name in sheet.Bag.Names())
                    view.Bag.Add(new SaveBagEntry { Thing = name, Count = sheet.Bag.CountOf(name) });
                views.Add(view);
            }
            return views;
        }

        public object FindActor(string name)
        {
            foreach (FakeSheet sheet in Sheets)
                if (sheet.Name == name)
                    return sheet.Host;
            return null;
        }

        public void Place(object actor, SaveActor saved)
        {
            FakeSheet sheet = SheetOf(actor);
            if (sheet == null)
                return;
            sheet.Active = saved.Active;
            sheet.SpawnedFrom = saved.SpawnedFrom;
            sheet.Transform = saved.Transform;
        }

        public bool WriteSheet(object actor, SaveActor saved)
        {
            FakeSheet sheet = SheetOf(actor);
            if (sheet == null || !sheet.HasSheet)
                return false;
            sheet.Player = saved.Player;
            sheet.Physics = saved.Physics;
            sheet.State = string.IsNullOrEmpty(saved.State) ? "default" : saved.State;
            sheet.LastState = sheet.State;
            sheet.Pushes = 0;
            return true;
        }

        public bool RebuildSheet(object actor, string source)
        {
            FakeSheet sheet = SheetOf(actor);
            if (sheet == null || source != "Player")
                return false;
            sheet.HasSheet = true;
            return true;
        }

        public void ReplaceBag(object actor, List<SaveBagEntry> bag)
        {
            FakeSheet sheet = SheetOf(actor);
            if (sheet == null)
                return;
            sheet.Bag.Clear();
            foreach (SaveBagEntry entry in bag)
            {
                if (entry == null || string.IsNullOrEmpty(entry.Thing))
                    continue;
                for (int i = 0; i < entry.Count; i++)
                    sheet.Bag.Add(entry.Thing);
            }
            sheet.Bag.FillGrid();
        }

        public void ReplaceEquipment(object actor, List<string> equipped)
        {
        }
    }

    /// <summary>A scene bridge with no engine: it records what the load asked for, and can say
    /// that a scene is not in the project so the refusal path can be checked.</summary>
    private sealed class StubSaveBridge : ISaveSceneBridge
    {
        public readonly List<string> Looks = new List<string>();
        public Func<string, bool> OnLoad;
        public Action<string> OnAdd;
        public bool CanLoad = true;

        public bool LoadScene(string name)
        {
            Looks.Add(name);
            if (!CanLoad)
                return false;
            return OnLoad == null || OnLoad(name);
        }

        public void AddScene(string name)
        {
            if (OnAdd != null)
                OnAdd(name);
        }
    }

    /// <summary>A world with named actors on the XZ plane, for the `is in range of` checks.
    /// The actors are plain objects: the engine's own Object compares through native code.
    /// Only the two reads the range condition asks are replaced.</summary>
    /// <summary>A world of name/pose actors on the ground plane for the facing / relative
    /// geometry checks: `TryPose` returns the stored x, y, z and yaw, `HeightAboveGround` the
    /// stored height, and `Distance2D` the XZ distance.</summary>
    private sealed class FacingWorld : NullEventWorld, IEventWorld
    {
        private readonly Dictionary<string, object> byName = new Dictionary<string, object>();
        // x, y, z, yaw, height above ground; reference equality, so a stand-in GameObject key
        // never reaches Misty's native Object.Equals.
        private readonly Dictionary<object, double[]> poses =
            new Dictionary<object, double[]>(ReferenceEqualityComparer.Instance);

        public object Add(string name, double x, double z, double yaw)
        {
            var actor = new object();
            byName[name] = actor;
            poses[actor] = new[] { x, 0.0, z, yaw, 0.0 };
            return actor;
        }

        public void Track(object actor, double x, double y, double z, double yaw, double height)
        {
            if (actor != null)
                poses[actor] = new[] { x, y, z, yaw, height };
        }

        public new object FindActor(string name)
        {
            object actor;
            return name != null && byName.TryGetValue(name, out actor) ? actor : null;
        }

        public new double Distance2D(object from, object to)
        {
            double[] a, b;
            if (from == null || to == null || !poses.TryGetValue(from, out a) || !poses.TryGetValue(to, out b))
                return double.MaxValue;
            double dx = a[0] - b[0];
            double dz = a[2] - b[2];
            return Math.Sqrt(dx * dx + dz * dz);
        }

        public new bool TryPose(object actor, out double x, out double y, out double z, out double yaw)
        {
            x = 0;
            y = 0;
            z = 0;
            yaw = 0;
            double[] p;
            if (actor == null || !poses.TryGetValue(actor, out p))
                return false;
            x = p[0];
            y = p[1];
            z = p[2];
            yaw = p[3];
            return true;
        }

        public new double HeightAboveGround(object actor)
        {
            double[] p;
            return actor != null && poses.TryGetValue(actor, out p) ? p[4] : 0.0;
        }
    }

    private sealed class RangeWorld : NullEventWorld, IEventWorld
    {
        private readonly Dictionary<string, object> byName = new Dictionary<string, object>();
        private readonly Dictionary<object, double[]> spots = new Dictionary<object, double[]>();

        public object Add(string name, double x, double z)
        {
            var actor = new object();
            byName[name] = actor;
            spots[actor] = new[] { x, z };
            return actor;
        }

        public void Place(object actor, double x, double z)
        {
            spots[actor] = new[] { x, z };
        }

        public new object FindActor(string name)
        {
            object actor;
            return name != null && byName.TryGetValue(name, out actor) ? actor : null;
        }

        public new double Distance2D(object from, object to)
        {
            double[] a, b;
            if (from == null || to == null || !spots.TryGetValue(from, out a) || !spots.TryGetValue(to, out b))
                return double.MaxValue;
            double dx = a[0] - b[0];
            double dz = a[1] - b[1];
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>A world of name/tag actors on the XZ plane for the `me is touching any <tag>`
    /// checks: `IsTouching` is the game world's 0.5 m 2-D reach, and a `by <d>` reach reads
    /// `Distance2D`.</summary>
    private sealed class TouchTagWorld : NullEventWorld, IEventWorld
    {
        private readonly Dictionary<string, object> byName = new Dictionary<string, object>();
        private readonly List<object> actors = new List<object>();
        private readonly Dictionary<object, string> names = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, string> tags = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, string> materials = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, double[]> spots = new Dictionary<object, double[]>(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, object> parents = new Dictionary<object, object>(ReferenceEqualityComparer.Instance);

        public object Add(string name, string tag, double x, double z, string material = null)
        {
            var actor = new object();
            byName[name] = actor;
            names[actor] = name;
            actors.Add(actor);
            tags[actor] = tag ?? "";
            materials[actor] = material ?? "";
            spots[actor] = new[] { x, z };
            return actor;
        }

        public new string NameOf(object actor)
        {
            return actor != null && names.TryGetValue(actor, out string name) ? name : "";
        }

        public void Place(object actor, double x, double z)
        {
            if (actor != null)
                spots[actor] = new[] { x, z };
        }

        public void AddExisting(object actor, string name, string tag, double x, double z)
        {
            byName[name] = actor;
            names[actor] = name;
            actors.Add(actor);
            tags[actor] = tag ?? "";
            materials[actor] = "";
            spots[actor] = new[] { x, z };
        }

        /// <summary>Removes the actor from the `Actors()` scan while keeping it reachable by `FindActor`.</summary>
        public void HideFromActors(object actor)
        {
            actors.Remove(actor);
        }

        public void SetParent(object child, object parent)
        {
            if (child != null)
                parents[child] = parent;
        }

        public new bool IsDescendantOf(object child, object root)
        {
            object current = child;
            int guard = 0;
            while (current != null && guard++ < 64)
            {
                if (ReferenceEquals(current, root))
                    return true;
                object next;
                if (!parents.TryGetValue(current, out next))
                    break;
                current = next;
            }
            return false;
        }

        public new object FindActor(string name)
        {
            object actor;
            return name != null && byName.TryGetValue(name, out actor) ? actor : null;
        }

        public new IReadOnlyList<object> Actors()
        {
            return actors;
        }

        public new IReadOnlyList<object> ActorsWithTag(string tag)
        {
            var found = new List<object>();
            for (int i = 0; i < actors.Count; i++)
                if (string.Equals(tags[actors[i]], tag ?? "", StringComparison.OrdinalIgnoreCase))
                    found.Add(actors[i]);
            return found;
        }

        public new bool HasTag(object target, string tag)
        {
            return target != null && tags.ContainsKey(target) &&
                   string.Equals(tags[target], tag ?? "", StringComparison.OrdinalIgnoreCase);
        }

        public new string MaterialOf(object actor)
        {
            return actor != null && materials.TryGetValue(actor, out string material) ? material : "";
        }

        public new IReadOnlyList<object> ActorsNear(object actor, double radius)
        {
            var found = new List<object>();
            if (actor == null || !spots.ContainsKey(actor))
                return found;
            for (int i = 0; i < actors.Count; i++)
            {
                if (actors[i] == actor)
                    continue;
                if (Distance2D(actor, actors[i]) <= radius)
                    found.Add(actors[i]);
            }
            return found;
        }

        public new double Distance2D(object from, object to)
        {
            double[] a, b;
            if (from == null || to == null || !spots.TryGetValue(from, out a) || !spots.TryGetValue(to, out b))
                return double.MaxValue;
            double dx = a[0] - b[0];
            double dz = a[1] - b[1];
            return Math.Sqrt(dx * dx + dz * dz);
        }

        public new bool IsTouching(object a, object b)
        {
            return Distance2D(a, b) < 0.5;
        }
    }

    /// <summary>A world of name/tag actors as plain objects, for the 65.1 grid query checks.
    /// The interface is re-listed so the interface calls reach the new methods.</summary>
    private sealed class GridWorld : NullEventWorld, IEventWorld
    {
        private readonly List<object> actors = new List<object>();
        private readonly Dictionary<object, string> names = new Dictionary<object, string>();
        private readonly Dictionary<object, string> tags = new Dictionary<object, string>();

        public object Add(string name, double x, double z, string tag)
        {
            var actor = new object();
            actors.Add(actor);
            names[actor] = name;
            tags[actor] = tag ?? "";
            return actor;
        }

        public new string NameOf(object actor)
        {
            return actor != null && names.TryGetValue(actor, out string name) ? name : "";
        }

        public new bool HasTag(object target, string tag)
        {
            return target != null && !string.IsNullOrEmpty(tag) &&
                   tags.TryGetValue(target, out string found) &&
                   string.Equals(found, tag, StringComparison.OrdinalIgnoreCase);
        }

        public new IReadOnlyList<object> Actors()
        {
            return actors;
        }
    }

    /// <summary>An EventRuntime with no scene whose only job is to record the pushes the order
    /// layer raises, so the start/complete/path-blocked edges can be checked headlessly.</summary>
    private sealed class CaptureRuntime : EventRuntime
    {
        public readonly List<PushSignal> Pushes = new List<PushSignal>();

        public CaptureRuntime() : base(new NullEventWorld())
        {
        }

        public override void RaisePush(object actor, PushSignal signal)
        {
            if (signal != null)
                Pushes.Add(signal);
        }

        public override void RaisePush(PushSignal signal)
        {
            if (signal != null)
                Pushes.Add(signal);
        }
    }
}
