using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The security-camera half of the runtime (Flax <c>Task_FPS</c> Phase 5 Part C), ported from
/// <c>Bridge/SecurityCamera.cs</c>. Flax put that code on a scene component; this port has none, so
/// the same work runs from the runtime and is switched on per sheet by the <c>Security Camera</c>
/// tick box, exactly like <c>First Person</c> and <c>Stealth Aware</c>.
///
/// Each tick, for every ticked sheet, it:
/// <list type="bullet">
/// <item>reads the lens actor's own forward vector (the actor's local +Z, as in the source);</item>
/// <item>asks <see cref="SecurityCone"/> whether the nearest player's chest is inside the cone;</item>
/// <item>asks the world whether a wall blocks the view, when the camera wants walls to count;</item>
/// <item>steps the meter and writes it to the global the sheet watches.</item>
/// </list>
///
/// <b>The numbers live on the lens actor</b>, not in inspector fields, so a sheet authors them with
/// the ordinary words: <c>my CameraFOV</c> (70 degrees), <c>my CameraRange</c> (9 m),
/// <c>my CameraFillSeconds</c> (2.5), <c>my CameraDrainSeconds</c> (4), <c>my CameraTargetHeight</c>
/// (0.9 m), <c>my CameraWalls</c> (1 = a wall blocks the sight, the default) and
/// <c>my CameraMeter</c> (a meter name, empty for the shared <c>CameraDetection</c>).
///
/// <b>The kill switch</b> is the global <c>CamerasLive</c>: at 0 every camera stops seeing and drains
/// what it had. An unset flag counts as live, so a scene with no switch at all still has working
/// cameras.
///
/// The write is skipped while the number has not moved, so a camera that watches nothing does not
/// churn the variable table (and does not wake every <c>when CameraDetection changes</c> block) sixty
/// times a second.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The lens actor's cone width in degrees.</summary>
    public const string CameraFieldOfViewVariable = "CameraFOV";
    /// <summary>The lens actor's reach in metres.</summary>
    public const string CameraRangeVariable = "CameraRange";
    /// <summary>Seconds a body must stay in the cone to fill the meter from empty to full.</summary>
    public const string CameraFillVariable = "CameraFillSeconds";
    /// <summary>Seconds out of the cone for a full meter to empty.</summary>
    public const string CameraDrainVariable = "CameraDrainSeconds";
    /// <summary>Height above the body's feet that the camera watches, in metres.</summary>
    public const string CameraTargetHeightVariable = "CameraTargetHeight";
    /// <summary>1 while a wall blocks the sight; 0 for a camera that sees through geometry.</summary>
    public const string CameraWallsVariable = "CameraWalls";
    /// <summary>The meter this camera writes; empty for the shared <c>CameraDetection</c>.</summary>
    public const string CameraMeterVariable = "CameraMeter";

    /// <summary>
    /// One tick of the security cameras: the cone, the wall and the meter for every ticked sheet.
    /// With no ticked sheet it costs one pass over the sheets and stops, so a scene with no cameras
    /// pays almost nothing.
    /// </summary>
    private void TickSecurityCameras(double delta)
    {
        List<SheetInstance> cameras = null;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || !sheet.SecurityCamera || sheet.Actor == null)
                continue;
            (cameras ??= new List<SheetInstance>()).Add(sheet);
        }
        if (cameras == null)
            return;

        EventVariables variables = Variables;
        // An unset kill switch means live: a scene that never authors one keeps its cameras, and a
        // scene that does sets the flag to 0 to cut them.
        bool live = !variables.HasGlobal(SecurityCone.LiveVariable) ||
                    variables.GetGlobal(SecurityCone.LiveVariable).AsNumber() != 0;
        GameObject player = live ? NearestPlayer(null) : null;

        foreach (SheetInstance sheet in cameras)
        {
            GameObject lens = sheet.Actor;
            if (lens == null)
                continue;

            string meterName = LocalText(variables, lens, CameraMeterVariable);
            if (meterName.Length == 0)
                meterName = SecurityCone.DetectionVariable;
            double current = variables.HasGlobal(meterName)
                ? variables.GetGlobal(meterName).AsNumber()
                : 0;

            bool seen = false;
            if (live && player != null)
            {
                Vector3 lensAt = lens.transform.position;
                Vector3 forward = lens.transform.forward;
                Vector3 body = player.transform.position;
                double height = LocalNumber(variables, lens, CameraTargetHeightVariable,
                    SecurityCone.DefaultTargetHeight);
                double fieldOfView = LocalNumber(variables, lens, CameraFieldOfViewVariable,
                    SecurityCone.DefaultFieldOfView);
                double range = LocalNumber(variables, lens, CameraRangeVariable, SecurityCone.DefaultRange);
                bool inCone = SecurityCone.InCone(
                    body.x - lensAt.x,
                    body.y + height - lensAt.y,
                    body.z - lensAt.z,
                    forward.x, forward.y, forward.z, fieldOfView, range);
                bool clear = !WallsBlock(variables, lens) || World.CanSee(lens, player);
                seen = SecurityCone.Seen(inCone, clear);
            }

            double fill = LocalNumber(variables, lens, CameraFillVariable, SecurityCone.DefaultFillSeconds);
            double drain = LocalNumber(variables, lens, CameraDrainVariable, SecurityCone.DefaultDrainSeconds);
            double next = SecurityCone.Meter(current, seen, delta, fill, drain);
            if (Math.Abs(next - current) > 1e-6)
                variables.SetGlobal(meterName, ValueBox.OfNumber(next));
        }
    }

    /// <summary>True while this camera counts walls as blockers (the default, and 1).</summary>
    private static bool WallsBlock(EventVariables variables, GameObject lens)
    {
        if (variables == null || !variables.HasLocal(lens, CameraWallsVariable))
            return true;
        return variables.GetLocal(lens, CameraWallsVariable).AsNumber() != 0;
    }

    /// <summary>One of the lens actor's numbers, or <paramref name="fallback"/> when it never wrote one.</summary>
    private static double LocalNumber(EventVariables variables, GameObject actor, string name,
        double fallback)
    {
        if (variables == null || actor == null || !variables.HasLocal(actor, name))
            return fallback;
        return variables.GetLocal(actor, name).AsNumber();
    }
}
