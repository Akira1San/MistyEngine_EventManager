using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The running half of aim down sights (Flax <c>Task_FPS</c> Phase 4, added by this port). The
/// rules are engine-free in <see cref="AimDownSights"/>; this part writes the actor's
/// <c>my Aiming</c> flag and holds the eye's hip field of view, so `aim down sights` narrows it
/// and `stop aiming` puts it back. `TickAim` also puts it back when the flag goes false or is
/// dropped without `stop aiming`, and when the actor leaves the scene.
///
/// <b>Which eye:</b> the actor's own camera child, the same one the first-person look and the
/// crouch stance use. An actor with no camera still raises the flag, so spread narrows and the
/// sheet reads `my Aiming is true`, and one warning says nothing will zoom. The hip field of view
/// is captured once per aim, so a sheet that changes `my AimZoom` while aiming gets the new size
/// against the original width, and the view is always restored to what the scene set.
///
/// <b>What a sheet writes:</b> `aim down sights` while the button is held, `stop aiming` when it
/// comes up; optionally `my AimZoom` (0.75 by default — a quarter narrower) and `my AimSpread`
/// (0.5 by default — half the fan). The flag is written as a boolean, so `my Aiming is true`
/// reads it.
/// </summary>
public partial class EventRuntime
{
    /// <summary>One aiming actor's eye and the field of view it had before the aim.</summary>
    private sealed class AimState
    {
        public Camera Eye;
        public float HipFieldOfView;
    }

    private readonly Dictionary<SheetInstance, AimState> aimStates =
        new Dictionary<SheetInstance, AimState>();

    /// <summary>`aim down sights` / `stop aiming`: raise or drop the actor's aim.</summary>
    private void SetAiming(EventContext context, bool aiming)
    {
        GameObject me = context.Me;
        SheetInstance sheet = context.Sheet;
        if (me == null || sheet == null || sheet.Variables == null)
        {
            if (warnedActions.Add("aim:nome"))
                Debug.Log("EventRuntime: `aim down sights` needs to run on an actor's sheet — the global Game sheet has no body to aim.");
            return;
        }
        sheet.Variables.SetLocal(me, AimDownSights.AimingVariable, ValueBox.OfBoolean(aiming));
        aimStates.TryGetValue(sheet, out AimState state);
        if (!aiming)
        {
            if (state != null)
            {
                if (state.Eye != null)
                    state.Eye.fieldOfView = state.HipFieldOfView;
                aimStates.Remove(sheet);
            }
            return;
        }
        if (state == null)
        {
            Camera eye = me.GetComponentInChildren<Camera>();
            if (eye == null)
            {
                if (warnedActions.Add("aim-nocamera:" + sheet.ActorName))
                    Debug.Log("EventRuntime: \"" + sheet.ActorName + "\" aims with no Camera under it — `my Aiming` is set and spread narrows, but nothing zooms. Add a Camera as the actor's child.");
                return;
            }
            state = new AimState { Eye = eye, HipFieldOfView = eye.fieldOfView };
            aimStates[sheet] = state;
        }
        double zoom = sheet.Variables.HasLocal(me, AimDownSights.ZoomVariable)
            ? sheet.Variables.GetLocal(me, AimDownSights.ZoomVariable).AsNumber()
            : AimDownSights.DefaultZoom;
        if (state.Eye != null)
            state.Eye.fieldOfView = (float)AimDownSights.FieldOfView(state.HipFieldOfView, zoom);
    }

    /// <summary>
    /// True when the shooter is aiming, with the spread factor its `my AimSpread` reads (or the
    /// default). Read by <c>SpawnAction</c>, so every shot fired while aiming narrows its fan.
    /// </summary>
    private static bool Aiming(EventContext context, out double spreadFactor)
    {
        spreadFactor = AimDownSights.DefaultSpread;
        SheetInstance sheet = context.Sheet;
        if (sheet == null || sheet.Variables == null || context.Me == null)
            return false;
        EventVariables variables = sheet.Variables;
        if (!variables.HasLocal(context.Me, AimDownSights.AimingVariable) ||
            !variables.GetLocal(context.Me, AimDownSights.AimingVariable).AsBoolean())
            return false;
        if (variables.HasLocal(context.Me, AimDownSights.SpreadVariable))
            spreadFactor = variables.GetLocal(context.Me, AimDownSights.SpreadVariable).AsNumber();
        return true;
    }

    /// <summary>
    /// Puts the field of view back for an aiming actor whose aim ended without `stop aiming`:
    /// the sheet cleared or dropped `my Aiming`, or the actor left the scene. So a sheet that
    /// stops writing the aim words never leaves the view stuck at the aimed width.
    /// </summary>
    private void TickAim()
    {
        if (aimStates.Count == 0)
            return;
        var stale = new List<SheetInstance>();
        foreach (KeyValuePair<SheetInstance, AimState> pair in aimStates)
        {
            SheetInstance sheet = pair.Key;
            if (!Alive(sheet) || sheet.Actor == null)
            {
                stale.Add(sheet);
                continue;
            }
            object actor = sheet.Actor;
            EventVariables variables = sheet.Variables;
            // `aim down sights` raised `my Aiming`; if the sheet set it back to false or dropped
            // it (a `set my Aiming to 0`, or a line removed) without `stop aiming`, the aim is
            // over and the hip view comes back here.
            if (variables == null || !variables.HasLocal(actor, AimDownSights.AimingVariable) ||
                !variables.GetLocal(actor, AimDownSights.AimingVariable).AsBoolean())
                stale.Add(sheet);
        }
        for (int i = 0; i < stale.Count; i++)
        {
            AimState state = aimStates[stale[i]];
            if (state != null && state.Eye != null)
                state.Eye.fieldOfView = state.HipFieldOfView;
            aimStates.Remove(stale[i]);
        }
    }
}
