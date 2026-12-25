using System;
using System.Collections.Generic;
using Misty;

/// <summary>
/// The camera gate half of the runtime (optimization task 2): each tick it sets
/// <see cref="SheetInstance.CameraGated"/> for every live sheet from the pure
/// <see cref="CameraGate.ShouldRun"/> rule, and resets proximity/condition dwell holds when a
/// sheet comes back so time spent off screen does not count toward `for &lt;s&gt; seconds`.
/// While gated, a sheet keeps its watch baselines, contact sets and queued pushes, like a hidden
/// actor: `when every n seconds` and `when state is &lt;name&gt; for &lt;s&gt; seconds` fire at most
/// once on return, and a change made while away answers on the first visible tick.
/// </summary>
public partial class EventRuntime
{
    /// <summary>
    /// Reads the gate settings once per tick and marks each sheet. Placed before DrainPushes, so
    /// the push drain and PollTriggers read the same answer for the tick.
    /// </summary>
    private void UpdateCameraGate(List<SheetInstance> snapshot)
    {
        bool enabled = ReadSetting(CameraGate.EnabledVariable, 0) != 0;
        double margin = CameraGate.Margin(ReadSetting(CameraGate.MarginVariable, CameraGate.DefaultMargin));
        double globalDistance = ReadSetting(CameraGate.DistanceVariable, 0);
        Camera cam = enabled ? Camera.main : null;
        bool hasCamera = cam != null;
        for (int s = 0; s < snapshot.Count; s++)
        {
            SheetInstance sheet = snapshot[s];
            bool hasRenderer = HasRenderer(sheet);
            bool gated;
            if (enabled && !sheet.AlwaysActive && hasRenderer && hasCamera && sheet.Actor != null)
            {
                Vector3 view = cam.WorldToViewportPoint(sheet.Actor.transform.position);
                double limit = CameraGate.DistanceLimit(sheet.GateDistance, globalDistance);
                gated = !CameraGate.ShouldRun(true, false, true, true, view.x, view.y, view.z, margin, limit);
            }
            else
            {
                gated = !CameraGate.ShouldRun(enabled, sheet.AlwaysActive, hasRenderer, hasCamera,
                    0.5, 0.5, 1, margin, 0);
            }
            if (sheet.CameraGated && !gated)
                ResetDwellAfterGate(sheet);
            sheet.CameraGated = gated;
        }
    }

    /// <summary>Whether the actor or a child has a Renderer, cached on the sheet: no Renderer
    /// means a logic actor, zone or controller, which the gate never skips.</summary>
    private static bool HasRenderer(SheetInstance sheet)
    {
        if (sheet.HasRendererState != 0)
            return sheet.HasRendererState == 1;
        GameObject actor = sheet.Actor;
        bool has = actor != null &&
                   (actor.GetComponent<Renderer>() != null ||
                    actor.GetComponentInChildren<Renderer>() != null);
        sheet.HasRendererState = has ? 1 : 2;
        return has;
    }

    /// <summary>On the tick a gated sheet runs again, restarts the hold clock of the proximity and
    /// condition dwell triggers so time off screen does not count toward their `for &lt;s&gt; seconds`.
    /// Other watches keep their baseline, so `becomes` / `changes` still answer a change made while
    /// away on this first visible tick.</summary>
    private static void ResetDwellAfterGate(SheetInstance sheet)
    {
        if (sheet == null || sheet.Watch == null || sheet.Triggers == null)
            return;
        int count = Math.Min(sheet.Watch.Length, sheet.Triggers.Count);
        for (int i = 0; i < count; i++)
        {
            TriggerKind kind = sheet.Triggers[i].Kind;
            if (kind != TriggerKind.StaysNear && kind != TriggerKind.StaysAwayFrom &&
                kind != TriggerKind.ConditionStays)
                continue;
            if (sheet.Watch[i] == null)
                continue;
            sheet.Watch[i].Since = -1;
            sheet.Watch[i].HasValue = false;
        }
    }
}
