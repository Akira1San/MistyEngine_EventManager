using System;
using Game;
using Misty;

/// <summary>
/// The bridge half of the RTS free camera (Flax Task 26, sub-slices 60a–60c), ported from
/// <c>Bridge/FlaxActions/FlaxActions.Camera.cs</c> and the per-tick pan in
/// <c>Bridge/EventsManager.cs</c>. The rules live in <c>CameraRig.cs</c> and <c>CameraFraming.cs</c>;
/// this file reads the scene camera once, applies the rules to it, and keeps the globals in step.
///
/// <b>The source's framing:</b> the camera stands at <c>(focusX, height, focusZ + depth)</c> with a
/// rotation of <c>Euler(pitch, 0, 0)</c>. The depth is negative — the camera sits behind the focus in
/// -Z — and <c>height / tan(pitch)</c> behind it is exactly where the focus lands in the middle of
/// the screen. Zoom <b>divides</b> the height and the depth, so a larger <c>CameraZoom</c> brings the
/// camera closer without changing the field of view.
///
/// <b>What arming measures, once</b> (only for globals the scene left alone): the ground point under
/// the middle of the view, the camera's height, its depth behind that point, and its pitch. So
/// `camera free` in a scene that authored nothing changes nothing on screen.
///
/// <b>What a tick does while armed:</b> reads <c>CameraZoom</c> / <c>CameraPanX</c> / <c>CameraPanZ</c>
/// and the framing globals, takes a value a sheet changed, folds in the wheel and the edge and key
/// pan, then places the camera — but <b>only when something moved</b> (<see cref="NeedsFreeCameraPlace"/>),
/// so an idle rig cannot undo `shake` or `look at`. That gate is a port decision; the source places
/// the camera every tick.
///
/// <b>FOV zoom stays:</b> `zoom camera by` still changes the field of view with no armed rig, which is
/// all a perspective scene has. While armed it moves the height and depth instead.
/// </summary>
public partial class EventRuntime
{
    private double freeZoom = CameraRig.DefaultZoom;
    private double freePanX;
    private double freePanZ;
    private bool freeCameraArmed;

    /// <summary>The framing the rig places: height above the focus, depth behind it (negative), pitch.</summary>
    private double freeHeight;
    private double freeDepth;
    private double freePitch = CameraFraming.DefaultPitch;

    /// <summary>True when the scene authored that framing global, so a sheet write is adopted.</summary>
    private bool freeAuthoredHeight;
    private bool freeAuthoredDepth;
    private bool freeAuthoredPitch;

    /// <summary>The values this runtime last wrote, so a sheet's own write can be told apart.</summary>
    private double freeCameraWrittenZoom;
    private double freeCameraWrittenPanX;
    private double freeCameraWrittenPanZ;
    private bool freeCameraWritten;

    /// <summary>The zoom, focus and framing the camera was last placed for, so an idle tick leaves it be.</summary>
    private double freeCameraAppliedZoom;
    private double freeCameraAppliedPanX;
    private double freeCameraAppliedPanZ;
    private double freeFramingAppliedHeight;
    private double freeFramingAppliedDepth;
    private double freeFramingAppliedPitch;

    /// <summary>True while the free camera drives the scene camera — for tests and HUDs.</summary>
    public bool CameraRigArmed => freeCameraArmed;

    /// <summary>The rig's zoom, or the default before it is armed.</summary>
    public double CameraRigZoom => freeZoom;

    /// <summary>True when a scene camera exists and the rig is driving it.</summary>
    public bool CameraRigLive => freeCameraArmed && Camera.main != null;

    /// <summary>
    /// Leaves free-pan mode: a follow, snap, aim or switch owns the camera again. The source writes
    /// `CameraFree 0` so a sheet sees it; this writes it to the acting sheet and the controller.
    /// </summary>
    private void DisarmFreeCamera(EventContext context)
    {
        freeCameraArmed = false;
        if (context != null && context.Sheet != null)
            CameraRig.WriteGlobal(context.Sheet.Variables, CameraRig.FreeVariable, 0);
        CameraRig.WriteGlobal(sheetsControllerVariables, CameraRig.FreeVariable, 0);
    }

    /// <summary>
    /// `camera free` arms the rig (60a): it reads the globals the scene authored — zoom, focus, height,
    /// depth, pitch — and measures whatever the scene left alone, so arming changes nothing on screen.
    /// From then on the wheel and `zoom camera by` scale the height and depth, the pan globals move the
    /// focus, and the framing globals set the pitch. A sheet can also start the rig by writing
    /// `CameraFree 1`; `CameraFree 0` lets go and leaves the camera where it stands.
    /// </summary>
    private void ArmCameraRig()
    {
        EventVariables globals = sheetsControllerVariables;
        freeZoom = CameraRig.ZoomFrom(globals);
        freePanX = CameraRig.ReadGlobal(globals, CameraRig.PanXVariable, 0);
        freePanZ = CameraRig.ReadGlobal(globals, CameraRig.PanZVariable, 0);

        freeAuthoredHeight = CameraRig.HasGlobal(globals, CameraFraming.HeightVariable);
        freeAuthoredDepth = CameraRig.HasGlobal(globals, CameraFraming.DepthVariable);
        freeAuthoredPitch = CameraRig.HasGlobal(globals, CameraFraming.PitchVariable);

        // What the camera shows right now: measured once, and used for every global the scene left
        // alone, so an un-authored framing keeps the picture exactly as it stands.
        double measuredHeight = 0;
        double measuredDepth = 0;
        double measuredPitch = CameraFraming.DefaultPitch;
        double measuredFocusX = 0;
        double measuredFocusZ = 0;
        bool measured = false;

        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 p = cam.transform.position;
            Vector3 forward = cam.transform.forward;
            // The ground point under the middle of the view, on the plane y = 0.
            double t = Math.Abs(forward.y) > 0.0001f ? -p.y / forward.y : 0;
            if (t < 0)
                t = 0;
            measuredFocusX = p.x + forward.x * t;
            measuredFocusZ = p.z + forward.z * t;
            measuredHeight = p.y;
            measuredDepth = p.z - measuredFocusZ;
            // A camera pitched down has forward.y < 0, so -forward.y is sin(pitch).
            double pitch = Math.Asin(Math.Max(-1, Math.Min(1, -forward.y))) * 180.0 / Math.PI;
            measuredPitch = CameraFraming.ClampPitch(pitch);
            measured = true;
        }

        freeHeight = freeAuthoredHeight
            ? CameraRig.ReadGlobal(globals, CameraFraming.HeightVariable, measuredHeight)
            : measuredHeight;
        freeDepth = freeAuthoredDepth
            ? CameraRig.ReadGlobal(globals, CameraFraming.DepthVariable, measuredDepth)
            : measuredDepth;
        freePitch = freeAuthoredPitch
            ? CameraFraming.ClampPitch(CameraRig.ReadGlobal(globals, CameraFraming.PitchVariable, measuredPitch))
            : measuredPitch;
        // A pitch with no depth would look past the focus, so the depth that centres it is used.
        if (freeAuthoredPitch && !freeAuthoredDepth)
            freeDepth = CameraFraming.CenteredDepth(freeHeight, freePitch);

        if (!CameraRig.HasGlobal(globals, CameraRig.PanXVariable) && measured)
            freePanX = measuredFocusX;
        if (!CameraRig.HasGlobal(globals, CameraRig.PanZVariable) && measured)
            freePanZ = measuredFocusZ;

        freeCameraArmed = true;
        // The rig places the camera from the pan focus, so a wobble must not be seeded from one.
        if (cameraState != null)
            cameraState.ClearShake();
        freeCameraWritten = false;
        // The camera shows the measured framing now; anything authored that differs is placed once.
        freeCameraAppliedZoom = measured ? CameraRig.DefaultZoom : freeZoom;
        freeCameraAppliedPanX = measured ? measuredFocusX : freePanX;
        freeCameraAppliedPanZ = measured ? measuredFocusZ : freePanZ;
        freeFramingAppliedHeight = measured ? measuredHeight : freeHeight;
        freeFramingAppliedDepth = measured ? measuredDepth : freeDepth;
        freeFramingAppliedPitch = measured ? measuredPitch : freePitch;
        WriteFreeCameraGlobals(true);
        if (measured && NeedsFreeCameraPlace())
            ApplyFreeCamera();
    }

    /// <summary>
    /// The rig's tick, run after <see cref="TickCamera"/> so it has the last word while it is armed.
    /// With no rig it costs one check of the `CameraFree` global.
    /// </summary>
    private void TickFreeCamera(double delta)
    {
        // A first-person player owns the view, so the pan rig never arms underneath it (62f).
        if (cameraState != null && cameraState.IsFirstPerson)
            return;
        EventVariables globals = sheetsControllerVariables;
        if (!freeCameraArmed)
        {
            // A sheet may start the rig without the verb.
            if (CameraRig.Free(globals))
                ArmCameraRig();
            return;
        }
        if (globals != null && globals.HasGlobal(CameraRig.FreeVariable) &&
            globals.GetGlobal(CameraRig.FreeVariable).AsNumber() == 0)
        {
            freeCameraArmed = false;
            return;
        }

        AdoptFreeCameraGlobals(globals);
        AdoptFramingGlobals(globals);

        float wheel = Input.mouseScrollDelta.y;
        if (Math.Abs(wheel) > 0.0001f)
            freeZoom = CameraRig.ZoomBy(freeZoom, wheel * CameraRig.ZoomStep);

        PanFreeCamera(globals, delta);
        // Only place the camera when something really moved: an idle rig then leaves the transform
        // alone, so `shake`, `look at` and any other camera code still work.
        if (NeedsFreeCameraPlace())
            ApplyFreeCamera();
        WriteFreeCameraGlobals(false);
    }

    /// <summary>
    /// Edge pan and key pan (60b), as the source's per-tick pan. Both give a unit direction in world
    /// XZ, the directions are added, and the step is <see cref="CameraRig.PanSpeedFor"/> times the frame
    /// time — so a zoomed-in camera pans slower. Edge pan is on unless a sheet sets `CameraEdgePan 0`
    /// and skips a pointer over the minimap; the keys are WASD or the arrows.
    /// </summary>
    private void PanFreeCamera(EventVariables globals, double delta)
    {

        double dx = 0;
        double dz = 0;

        if (CameraRig.EdgePanEnabled(globals))
        {
            Camera cam = Camera.main;
            if (cam != null && cam.pixelWidth > 0 && cam.pixelHeight > 0)
            {
                Vector3 mouse = Input.mousePosition;
                double thickness = CameraRig.ReadGlobal(globals,
                    CameraRig.EdgeThicknessVariable, CameraRig.DefaultEdgeThickness);
                // The pointer over the map is not an edge of the ground: skip it, or the view would
                // slide while someone reads or clicks the panel. The ray is only cast when the edge
                // rule fires, which is a narrow band.
                bool overMap = CameraRig.EdgeDirection(mouse.x, mouse.y, cam.pixelWidth,
                    cam.pixelHeight, thickness, out _, out _) && PointerOverMinimap(cam, mouse);
                if (CameraRig.EdgePanDirection(mouse.x, mouse.y, cam.pixelWidth, cam.pixelHeight,
                        thickness, overMap, out double edgeX, out double edgeZ))
                {
                    dx += edgeX;
                    dz += edgeZ;
                }
            }
        }

        if (CameraRig.KeyDirection(
                Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow),
                Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow),
                Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow),
                Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow),
                out double keyX, out double keyZ))
        {
            dx += keyX;
            dz += keyZ;
        }

        if (dx == 0 && dz == 0)
            return;
        double speed = CameraRig.PanSpeedFor(
            CameraRig.ReadGlobal(globals, CameraRig.PanSpeedVariable, CameraRig.DefaultPanSpeed),
            freeZoom);
        CameraRig.Step(freePanX, freePanZ, dx, dz, speed * delta,
            out double x, out double z);
        freePanX = x;
        freePanZ = z;
    }

    /// <summary>
    /// True when the pointer is over the minimap panel, a cell clone or a dot — the actors a click
    /// belongs to (61c). Edge pan skips those, so using the map never pans the view.
    /// </summary>
    private static bool PointerOverMinimap(Camera cam, Vector3 mouse)
    {
        Ray ray = cam.ScreenPointToRay(mouse);
        RaycastHit hit;
        if (!Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
            return false;
        return hit.collider != null && Minimap.IsPanelActor(hit.collider.gameObject.name);
    }

    /// <summary>Places the camera from the rig: the focus, the zoomed height and depth behind it, and
    /// the pitch — the source's own framing. A running shake is not handled here: this rig only
    /// places the camera when something moved, so nothing overwrites the shake's own offset.</summary>
    private void ApplyFreeCamera()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return;
        // Free-pan mode owns the framing absolutely, so a running shake is layered on top here
        // rather than being wiped by this write (the shake step runs before this tick).
        CameraPoint shake = cameraState != null ? cameraState.ShakeOffset : CameraPoint.Zero;
        cam.transform.position = FreeCameraFraming() + CameraVector(shake);
        cam.transform.rotation = Quaternion.Euler((float)freePitch, 0f, 0f);
        freeCameraAppliedZoom = freeZoom;
        freeCameraAppliedPanX = freePanX;
        freeCameraAppliedPanZ = freePanZ;
        freeFramingAppliedHeight = freeHeight;
        freeFramingAppliedDepth = freeDepth;
        freeFramingAppliedPitch = freePitch;
    }

    /// <summary>True when the zoom, the focus or the framing moved since the last placement.</summary>
    private bool NeedsFreeCameraPlace()
    {

        return CameraRig.NeedsApply(freeZoom, freePanX, freePanZ,
                   freeCameraAppliedZoom, freeCameraAppliedPanX, freeCameraAppliedPanZ) ||
               Math.Abs(freeHeight - freeFramingAppliedHeight) > 0.0001 ||
               Math.Abs(freeDepth - freeFramingAppliedDepth) > 0.0001 ||
               Math.Abs(freePitch - freeFramingAppliedPitch) > 0.0001;
    }

    /// <summary>
    /// Takes a zoom or focus a sheet changed since this runtime last wrote it, and leaves our own values
    /// alone. Writing every tick would fight the sheet; comparing with the last write lets both sides
    /// set the camera.
    /// </summary>
    private void AdoptFreeCameraGlobals(EventVariables globals)
    {
        if (globals == null || !freeCameraWritten)
            return;

        double zoom = CameraRig.ReadGlobal(globals, CameraRig.ZoomVariable, freeCameraWrittenZoom);
        if (Math.Abs(zoom - freeCameraWrittenZoom) > 0.0001)
            freeZoom = CameraRig.ClampZoom(zoom);

        double panX = CameraRig.ReadGlobal(globals, CameraRig.PanXVariable, freeCameraWrittenPanX);
        if (Math.Abs(panX - freeCameraWrittenPanX) > 0.0001)
            freePanX = panX;

        double panZ = CameraRig.ReadGlobal(globals, CameraRig.PanZVariable, freeCameraWrittenPanZ);
        if (Math.Abs(panZ - freeCameraWrittenPanZ) > 0.0001)
            freePanZ = panZ;
    }

    /// <summary>
    /// Takes the framing a sheet changed. The framing globals are the scene's, not the rig's, so they
    /// are only read, never written back.
    /// </summary>
    private void AdoptFramingGlobals(EventVariables globals)
    {
        if (globals == null)
            return;
        if (freeAuthoredHeight && CameraRig.HasGlobal(globals, CameraFraming.HeightVariable))
            freeHeight = CameraRig.ReadGlobal(globals, CameraFraming.HeightVariable, freeHeight);
        if (freeAuthoredDepth && CameraRig.HasGlobal(globals, CameraFraming.DepthVariable))
            freeDepth = CameraRig.ReadGlobal(globals, CameraFraming.DepthVariable, freeDepth);
        if (freeAuthoredPitch && CameraRig.HasGlobal(globals, CameraFraming.PitchVariable))
            freePitch = CameraFraming.ClampPitch(
                CameraRig.ReadGlobal(globals, CameraFraming.PitchVariable, freePitch));
        if (freeAuthoredPitch && !freeAuthoredDepth)
            freeDepth = CameraFraming.CenteredDepth(
                CameraRig.HeightFor(freeHeight, freeZoom), freePitch);
    }

    /// <summary>Writes the rig's state back, so a sheet reads the zoom and the focus. Only changed
    /// values are written, because a write copies through the native API; arming writes them all.</summary>
    private void WriteFreeCameraGlobals(bool force)
    {
        EventVariables globals = sheetsControllerVariables;
        if (globals == null)
            return;

        if (force)
        {
            CameraRig.WriteGlobal(globals, CameraRig.FreeVariable, 1);
            CameraRig.WriteGlobal(globals, CameraRig.ZoomVariable, freeZoom);
        }
        else if (Math.Abs(freeZoom - freeCameraWrittenZoom) > 0.0000001)
        {
            CameraRig.WriteGlobal(globals, CameraRig.ZoomVariable, freeZoom);
        }

        if (force || Math.Abs(freePanX - freeCameraWrittenPanX) > 0.0000001)
            CameraRig.WriteGlobal(globals, CameraRig.PanXVariable, freePanX);
        if (force || Math.Abs(freePanZ - freeCameraWrittenPanZ) > 0.0000001)
            CameraRig.WriteGlobal(globals, CameraRig.PanZVariable, freePanZ);

        freeCameraWrittenZoom = freeZoom;
        freeCameraWrittenPanX = freePanX;
        freeCameraWrittenPanZ = freePanZ;
        freeCameraWritten = true;
    }

    /// <summary>
    /// The camera's own tick (60d): a dead subject is forgotten, then the verb that owns the position
    /// places the camera. `camera at` snaps to the actor with its captured offset; `camera follows`
    /// eases <c>1 - exp(-damping * dt)</c> of the gap each tick, scaled by the zoom, so the camera
    /// trails a moving subject and settles into its authored shot when it stops. Free-pan mode owns
    /// the position itself and is placed by its own tick.
    /// </summary>
    private void TickCamera(double delta)
    {
        // A first-person player owns both the position and the rotation (its own camera child), so
        // there is no framing to ease or to wobble: the rigs and the shake stay out (62f).
        if (cameraState != null && cameraState.IsFirstPerson)
        {
            cameraState.ClearShake();
            return;
        }
        Camera cam = Camera.main;
        if (cam == null)
            return;
        if (cameraState != null)
        {
            cameraState.ForgetDead(target => target is GameObject go && go == null);
            if (!freeCameraArmed && cameraState.FollowTarget is GameObject follow && follow != null)
            {
                double scale = CameraRig.ScaleFor(CameraRig.ZoomFrom(sheetsControllerVariables));
                Vector3 want = follow.transform.position + new Vector3(
                    (float)cameraState.FollowOffset.X,
                    (float)(cameraState.FollowOffset.Y * scale),
                    (float)(cameraState.FollowOffset.Z * scale));
                double alpha = CameraFollow.Alpha(
                    CameraFollow.DampingFrom(sheetsControllerVariables), delta);
                if (alpha >= 1.0)
                    cam.transform.position = want;
                else if (alpha > 0.0)
                    cam.transform.position += (want - cam.transform.position) * (float)alpha;
            }
            else if (!freeCameraArmed && cameraState.AtTarget is GameObject at && at != null)
            {
                cam.transform.position = at.transform.position + new Vector3(
                    (float)cameraState.AtOffset.X, (float)cameraState.AtOffset.Y, (float)cameraState.AtOffset.Z);
            }
        }
        StepCameraShake(delta);
    }

    /// <summary>
    /// One tick of a running shake, ported from the source's <c>StepCameraShake</c>: decay the
    /// amplitude, add the tick's offset to the framing underneath the wobble, and put the camera
    /// exactly back where it was once the time runs out. The framing is the rig's while a rig places
    /// the camera (free-pan mode's own framing is rebuilt from the pan focus, not read off a wobbling
    /// transform), and the captured frame otherwise.
    /// </summary>
    private void StepCameraShake(double delta)
    {
        Camera cam = Camera.main;
        if (cameraState == null || !cameraState.IsShaking)
            return;
        if (cam == null)
        {
            cameraState.ClearShake();
            return;
        }
        CameraState.ShakeState shake = cameraState.Shake;
        Vector3 basePosition;
        if (freeCameraArmed)
            basePosition = FreeCameraFraming();
        else if (cameraState.FollowTarget != null || cameraState.AtTarget != null)
            basePosition = cam.transform.position;
        else
            basePosition = CameraVector(shake.BasePosition);

        shake.Elapsed += delta;
        shake.Tick++;
        double amplitude = CameraShake.Amplitude(shake.Strength, shake.Duration, shake.Elapsed);
        if (amplitude <= 0.0)
        {
            // Exact framing back, not an offset of zero.
            cam.transform.position = basePosition;
            cameraState.ClearShake();
            return;
        }
        CameraShake.Offset(amplitude, shake.Seed, shake.Tick,
            out double ox, out double oy, out double oz);
        shake.Offset = new CameraPoint(ox, oy, oz);
        cam.transform.position = basePosition + new Vector3((float)ox, (float)oy, (float)oz);
    }

    /// <summary>The framing free-pan mode wants, with no shake offset mixed in.</summary>
    private Vector3 FreeCameraFraming()
    {
        double height = CameraRig.HeightFor(freeHeight, freeZoom);
        double depth = CameraRig.DepthFor(freeDepth, freeZoom);
        return new Vector3((float)freePanX, (float)height, (float)(freePanZ + depth));
    }

    private static Vector3 CameraVector(CameraPoint point)
        => new Vector3((float)point.X, (float)point.Y, (float)point.Z);

    private static CameraPoint CameraPointOf(Vector3 value)
        => new CameraPoint(value.x, value.y, value.z);

    /// <summary>
    /// `shake camera strength &lt;n&gt; for &lt;s&gt;`, ported from the source's <c>StartCameraShake</c>:
    /// a bare call takes the default strength and length; a second call while one runs keeps the
    /// stronger strength and the longer remaining time, so a burst of slams lengthens the wobble
    /// instead of stacking amplitudes. The framing underneath is captured once, so the wobble can
    /// never accumulate into a drift.
    /// </summary>
    private void StartCameraShake(EventContext context, ActionSpec spec)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            if (warnedActions.Add("shake-camera"))
                Debug.Log("EventRuntime: `shake camera` needs a Camera in the scene.");
            return;
        }
        double written = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.HasNumber ? spec.Number : 0;
        double strength = Math.Abs(written);
        if (strength < 0.01)
            strength = CameraShake.DefaultStrength;
        double duration = spec.Duration > 0 ? spec.Duration : CameraShake.DefaultDuration;

        if (cameraState == null)
            cameraState = new CameraState();
        // A running shake has already displaced the camera: the framing underneath it is the captured
        // one, unless a rig owns the camera (then the rig writes it every tick).
        Vector3 basePosition = freeCameraArmed
            ? FreeCameraFraming()
            : cameraState.FollowTarget != null || cameraState.AtTarget != null
                ? cam.transform.position
                : cameraState.IsShaking ? CameraVector(cameraState.Shake.BasePosition) : cam.transform.position;

        if (cameraState.IsShaking)
        {
            CameraState.ShakeState running = cameraState.Shake;
            CameraShake.Merge(running.Strength, running.Elapsed, running.Duration, strength, duration,
                out double mergedStrength, out double mergedDuration);
            running.Strength = mergedStrength;
            running.Duration = running.Elapsed + mergedDuration;
            running.BasePosition = CameraPointOf(basePosition);
            return;
        }
        cameraState.Shake = new CameraState.ShakeState
        {
            Strength = strength,
            Duration = duration,
            Elapsed = 0.0,
            Seed = cameraState.NextShakeSeed(),
            Tick = 0,
            BasePosition = CameraPointOf(basePosition),
        };
    }

    /// <summary>
    /// True when the acting sheet set the `Move Relative To Camera` flag — `set my MoveRelative to 1`
    /// (or the full name). It turns `move forward/back/left/right` into a view-relative walk (60d).
    /// </summary>
    private static bool MoveRelative(EventContext context, GameObject actor)
    {
        EventVariables variables = context.Sheet != null ? context.Sheet.Variables : context.Variables;
        if (variables == null || actor == null)
            return false;
        return ClickSelect.IsSelectableFlag(variables, actor, CameraRelative.FlagName) ||
               ClickSelect.IsSelectableFlag(variables, actor, "Move Relative To Camera");
    }
}
