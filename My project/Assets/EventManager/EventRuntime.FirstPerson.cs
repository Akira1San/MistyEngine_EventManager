using System;
using Game;
using Misty;

/// <summary>
/// The first-person look (Flax <c>Task_FPS</c> Phase 1), ported from
/// <c>Bridge/EventsManager.cs</c> (<c>UpdateFirstPersonCamera</c>). The rules live in
/// <c>MouseLook.cs</c> and the camera slot in <c>CameraState.cs</c>; this file reads the mouse, finds
/// the one sheet with First Person ticked, and puts yaw on the player and pitch on its camera child.
///
/// <b>Yaw on the body</b> (world Y) is what makes the existing movement words view-relative —
/// <c>move forward</c> walks where the player looks and strafing never rotates the body. <b>Pitch on
/// the camera child</b> (local X) is the only thing the mouse tilts.
///
/// <b>It enters and leaves the mode on its own:</b> the tick the flag disappears (a scene change, a
/// destroyed actor, the sheet unticked) the camera is released, and free-pan is switched off on
/// entry so the RTS rig cannot move the view underneath a player.
///
/// <b>One player per scene:</b> one mouse delta cannot turn two bodies, so the first flagged sheet is
/// driven and the rest are named in one warning — the same rule the source uses.
/// </summary>
public partial class EventRuntime
{
    /// <summary>True while a first-person sheet owns the camera (for tests and HUDs).</summary>
    public bool FirstPersonLive => cameraState != null && cameraState.IsFirstPerson;

    /// <summary>
    /// Writes a look-feel global (`LookSensitivity`, `LookInvertX`, `LookInvertY`) into the store
    /// the first-person tick reads — the first live sheet's globals — and into the acting sheet's
    /// own store, so `set look …` on any sheet changes the view and a sheet that reads the global
    /// back sees the same number (62f, FPS Phase 1).
    /// </summary>
    private void WriteLookGlobal(EventContext context, string name, ValueBox value)
    {
        EventVariables controller = sheetsControllerVariables;
        if (controller != null)
            controller.SetGlobal(name, value);
        EventVariables own = context != null && context.Sheet != null ? context.Sheet.Variables : null;
        if (own != null && !ReferenceEquals(own, controller))
            own.SetGlobal(name, value);
    }

    /// <summary>
    /// The first-person tick: find the flagged sheet, enter or leave the mode, step the look and
    /// place the answer. Runs before <see cref="TickCamera"/>, which keeps quiet while a first-person
    /// player owns the camera.
    /// </summary>
    private void TickFirstPersonCamera(double delta)
    {
        SheetInstance sheet = null;
        string ignoredPlayer = null;
        int firstPersonSheets = 0;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance candidate = Sheets[s];
            if (!candidate.FirstPerson || candidate.Actor == null)
                continue;
            firstPersonSheets++;
            if (sheet == null)
                sheet = candidate;
            else if (ignoredPlayer == null)
                ignoredPlayer = candidate.ActorName;
        }
        if (firstPersonSheets > 1 && warnedActions.Add("first-person-many"))
        {
            Debug.Log("Event sheet: " + firstPersonSheets + " sheets have First Person ticked, so only \u201C" +
                sheet.ActorName + "\u201D is driven and \u201C" + ignoredPlayer + "\u201D is ignored. " +
                "Tick First Person on one player per scene.");
        }
        if (sheet == null)
        {
            if (cameraState != null)
                cameraState.EndFirstPerson();
            return;
        }

        GameObject player = sheet.Actor;
        if (cameraState == null)
            cameraState = new CameraState();
        if (!ReferenceEquals(cameraState.FirstPersonSubject, player))
        {
            // Entering look mode takes the camera like any other rig: free-pan off, no follow /
            // snap / aim, and the view starts level from the body's own facing.
            DisarmFreeCamera(null);
            cameraState.EnterFirstPerson(player, player.transform.eulerAngles.y, 0.0);
        }

        Vector2 mouse = Input.mouseDelta;
        // MouseLook keeps the source's convention (yaw/pitch from deltas growing right and down);
        // Misty's mouseDelta grows up, so the Y is flipped here and the rules stay verbatim.
        MouseLook.Step(cameraState.LookYaw, cameraState.LookPitch, mouse.x, -mouse.y,
            MouseLook.SensitivityFrom(sheetsControllerVariables),
            MouseLook.InvertFrom(sheetsControllerVariables, MouseLook.InvertXVariable),
            MouseLook.InvertFrom(sheetsControllerVariables, MouseLook.InvertYVariable),
            out double yaw, out double pitch);
        cameraState.SetLook(yaw, pitch);

        player.transform.rotation = Quaternion.Euler(0f, (float)yaw, 0f);

        // The player's own camera, not whatever camera happens to be in the scene: aiming a
        // fallback camera would silently tilt somebody else's shot. A player without eyes warns
        // once and keeps the body turn, which still makes movement view-relative.
        Camera camera = player.GetComponentInChildren<Camera>();
        if (camera == null)
        {
            if (warnedActions.Add("first-person-no-camera"))
            {
                Debug.Log("Event sheet: \u201C" + sheet.ActorName + "\u201D has First Person ticked but no " +
                    "Camera under it, so the mouse turns the body but has nothing to pitch. " +
                    "Add a Camera as a child of the player at eye height.");
            }
            return;
        }
        camera.transform.localRotation = Quaternion.Euler((float)pitch, 0f, 0f);
    }
}
