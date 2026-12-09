using System;
using Game;
using Misty;

/// <summary>
/// The bridge half of the RTS free camera (Flax Task 26, sub-slice 60a): <c>camera free</c> arms
/// <see cref="CameraRig"/> and the tick moves the scene camera from it. The rules live in
/// <c>CameraRig.cs</c>; this file only measures the camera once, applies the height and depth each
/// tick, and keeps the four globals in step.
///
/// <b>What arming measures, once:</b> the ground point under the middle of the view (the plane
/// y = 0), the camera's height above it, and how far behind that point the camera stands. Those three
/// are enough to move the camera without changing the picture at arm time, and they make zoom a
/// scale of the first two rather than a field-of-view change.
///
/// <b>What a tick does while armed:</b> reads <c>CameraZoom</c> / <c>CameraPanX</c> /
/// <c>CameraPanZ</c>, takes a value a sheet changed, folds in the wheel, then puts the camera at
/// <c>focus + back * depth + up * height</c>. Height and depth scale together, so the camera's pitch
/// stays what it was and the focus stays in the middle of the view. The rig writes the globals back,
/// so a sheet reads the zoom and the focus it is looking at.
///
/// <b>FOV zoom stays:</b> `zoom camera by` still changes the field of view in a scene with no armed
/// rig, which is all a perspective scene has. While armed it changes the height and depth instead.
///
/// <b>Limits:</b> the ground is taken as the plane y = 0, so a scene whose ground sits elsewhere needs
/// 60c's framing globals. Pitch is kept, not authored, until 60c.
/// </summary>
public partial class EventRuntime
{
    private CameraRig freeCamera;
    private bool freeCameraArmed;

    /// <summary>The flat direction from the focus point back to the camera, unit length.</summary>
    private float freeCameraBackX;
    private float freeCameraBackZ = -1f;

    /// <summary>The values this runtime last wrote, so a sheet's own write can be told apart.</summary>
    private double freeCameraWrittenZoom;
    private double freeCameraWrittenPanX;
    private double freeCameraWrittenPanZ;
    private bool freeCameraWritten;

    /// <summary>The zoom and focus the camera was last placed for, so an idle tick leaves it be.</summary>
    private double freeCameraAppliedZoom;
    private double freeCameraAppliedPanX;
    private double freeCameraAppliedPanZ;

    /// <summary>The authored framing (60c), or null when the scene authored none of its globals.</summary>
    private CameraFraming freeFraming;

    /// <summary>The framing the camera was last placed for.</summary>
    private double freeFramingAppliedHeight;
    private double freeFramingAppliedDepth;
    private double freeFramingAppliedPitch;

    /// <summary>True while the free camera drives the scene camera — for tests and HUDs.</summary>
    public bool CameraRigArmed => freeCameraArmed;

    /// <summary>The rig's zoom, or the default before it is armed.</summary>
    public double CameraRigZoom => freeCamera != null ? freeCamera.Zoom : CameraRig.DefaultZoom;

    /// <summary>True when a scene camera exists and the rig is driving it.</summary>
    public bool CameraRigLive => freeCameraArmed && freeCamera != null && Camera.main != null;

    /// <summary>
    /// `camera free` arms the rig (60a): it measures the camera's height, its flat distance behind the
    /// point it looks at, and that point, so arming changes nothing on screen. From then on the wheel
    /// and `zoom camera by` scale the height and the depth, and the pan globals move the focus. A
    /// sheet can also start the rig by writing `CameraFree 1`; `CameraFree 0` lets go and leaves the
    /// camera where it stands.
    /// </summary>
    private void ArmCameraRig()
    {
        freeCamera = new CameraRig();

        EventVariables globals = sheetsControllerVariables;
        freeCamera.Zoom = CameraRig.ClampZoom(
            CameraRig.ReadGlobal(globals, CameraRig.ZoomVariable, CameraRig.DefaultZoom));
        freeCamera.PanX = CameraRig.ReadGlobal(globals, CameraRig.PanXVariable, 0);
        freeCamera.PanZ = CameraRig.ReadGlobal(globals, CameraRig.PanZVariable, 0);

        Camera cam = Camera.main;
        bool measured = false;
        double measuredFocusX = 0;
        double measuredFocusZ = 0;
        if (cam != null)
        {
            Vector3 p = cam.transform.position;
            Vector3 forward = cam.transform.forward;
            // The ground point under the middle of the view, on the plane y = 0.
            double t = Math.Abs(forward.y) > 0.0001f ? -p.y / forward.y : 0;
            if (t < 0)
                t = 0;
            double focusX = p.x + forward.x * t;
            double focusZ = p.z + forward.z * t;

            freeCamera.BaseHeight = Math.Max(CameraRig.MinHeight, p.y);
            double backX = p.x - focusX;
            double backZ = p.z - focusZ;
            double length = Math.Sqrt(backX * backX + backZ * backZ);
            freeCamera.BaseDepth = length;
            if (length > 0.0001)
            {
                freeCameraBackX = (float)(backX / length);
                freeCameraBackZ = (float)(backZ / length);
            }

            // A focus a sheet set before `camera free` wins, so a scene can start already framed.
            if (!CameraRig.HasGlobal(globals, CameraRig.PanXVariable))
                freeCamera.PanX = focusX;
            if (!CameraRig.HasGlobal(globals, CameraRig.PanZVariable))
                freeCamera.PanZ = focusZ;

            measured = true;
            measuredFocusX = focusX;
            measuredFocusZ = focusZ;
        }

        // Framing (60c): a scene that authored `CameraHeight`, `CameraDepth` or `CameraPitch` gets a
        // framed camera. The authored height and depth replace the measured ones, and the pitch puts
        // the focus in the middle of the view. With none of them the rig keeps the measured height,
        // depth and rotation, which is what 60a did.
        freeFraming = null;
        if (CameraFraming.HasAuthoring(globals))
        {
            freeFraming = new CameraFraming
            {
                HasHeight = CameraRig.HasGlobal(globals, CameraFraming.HeightVariable),
                HasDepth = CameraRig.HasGlobal(globals, CameraFraming.DepthVariable),
                HasPitch = CameraRig.HasGlobal(globals, CameraFraming.PitchVariable),
            };
            if (freeFraming.HasHeight)
                freeCamera.BaseHeight = Math.Max(CameraRig.MinHeight, CameraFraming.ReadHeight(globals));
            if (freeFraming.HasDepth)
                freeCamera.BaseDepth = CameraFraming.ReadDepth(globals);
            freeFraming.Height = freeCamera.BaseHeight;
            freeFraming.Depth = freeCamera.BaseDepth;
            freeFraming.Pitch = freeFraming.HasPitch
                ? CameraFraming.ReadPitch(globals)
                : CameraFraming.DefaultPitch;
        }

        freeCameraArmed = true;
        freeCameraWritten = false;
        // What the camera shows right now is the measured focus at zoom 1. If the rig's zoom or focus
        // differs from that — a sheet authored `CameraPanX` / `CameraPanZ` or `CameraZoom` before
        // `camera free` — place the camera once so the view really goes there. Otherwise the arm
        // leaves it alone, so an idle rig cannot undo `shake` or `look at`. Authored framing always
        // places once, because it sets the rotation as well as the position.
        freeCameraAppliedZoom = measured ? CameraRig.DefaultZoom : freeCamera.Zoom;
        freeCameraAppliedPanX = measured ? measuredFocusX : freeCamera.PanX;
        freeCameraAppliedPanZ = measured ? measuredFocusZ : freeCamera.PanZ;
        freeFramingAppliedHeight = freeFraming != null ? freeFraming.Height : 0;
        freeFramingAppliedDepth = freeFraming != null ? freeFraming.Depth : 0;
        freeFramingAppliedPitch = freeFraming != null ? freeFraming.Pitch : 0;
        WriteFreeCameraGlobals(true);
        if (freeFraming != null ||
            CameraRig.NeedsArmPlace(freeCamera.Zoom, freeCamera.PanX, freeCamera.PanZ,
                freeCameraAppliedPanX, freeCameraAppliedPanZ))
            ApplyFreeCamera();
    }

    /// <summary>
    /// The rig's tick, run after <see cref="TickCamera"/> so it has the last word on the camera while
    /// it is armed. With no rig it costs one check of the `CameraFree` global. The wheel zooms, a value
    /// a sheet wrote into a global is taken before ours is written back, and then the camera is placed.
    /// </summary>
    private void TickFreeCamera(double delta)
    {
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
        if (freeCamera == null)
            return;

        float wheel = Input.mouseScrollDelta.y;
        if (Math.Abs(wheel) > 0.0001f)
            freeCamera.Zoom = CameraRig.WheelZoom(freeCamera.Zoom, wheel);

        PanFreeCamera(globals, delta);
        // Only place the camera when the zoom or the focus really moved. An armed rig that is idle
        // then leaves the transform alone, so `shake`, `look at` and any other camera code still
        // work: a scene can call `camera free` just to drop a follow and never use the wheel.
        if (CameraRig.NeedsApply(freeCamera.Zoom, freeCamera.PanX, freeCamera.PanZ,
                freeCameraAppliedZoom, freeCameraAppliedPanX, freeCameraAppliedPanZ) ||
            FramingChanged())
            ApplyFreeCamera();
        WriteFreeCameraGlobals(false);
    }

    /// <summary>
    /// Edge pan and key pan (60b). Both give a direction in world XZ, the directions are added and
    /// made unit length, and the step is <see cref="CameraRig.PanSpeedFor"/> times the frame time — so a
    /// zoomed-in camera pans slower and a corner pans no faster than an edge. Edge pan is on unless a
    /// sheet sets `CameraEdgePan 0`, and the keys are WASD or the arrows.
    /// </summary>
    private void PanFreeCamera(EventVariables globals, double delta)
    {
        if (freeCamera == null)
            return;
        double dx = 0;
        double dz = 0;

        if (CameraRig.EdgePanEnabled(globals))
        {
            Camera cam = Camera.main;
            if (cam != null && cam.pixelWidth > 0 && cam.pixelHeight > 0)
            {
                Vector3 mouse = Input.mousePosition;
                double thickness = CameraRig.EdgeThicknessOf(globals);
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
        CameraRig.NormalizeDirection(ref dx, ref dz);
        double distance = CameraRig.Step(
            CameraRig.PanSpeedFor(CameraRig.PanSpeedOf(globals), freeCamera.Zoom), delta);
        if (distance <= 0)
            return;
        freeCamera.PanX += dx * distance;
        freeCamera.PanZ += dz * distance;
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

    /// <summary>Places the camera from the rig: the focus, plus the scaled back offset, plus the
    /// scaled height. The rotation is left alone, so the pitch the scene authored is kept.</summary>
    private void ApplyFreeCamera()
    {
        Camera cam = Camera.main;
        if (cam == null || freeCamera == null)
            return;
        double height = CameraRig.HeightFor(freeCamera.BaseHeight, freeCamera.Zoom);
        // With a pitch, the depth comes from the framing rule; without one, the depth is whatever the
        // scene or the camera had, scaled by the zoom.
        double depth = freeFraming != null && freeFraming.HasPitch
            ? CameraFraming.BackOffset(height, freeFraming.Pitch)
            : CameraRig.DepthFor(freeCamera.BaseDepth, freeCamera.Zoom);

        if (freeFraming != null)
        {
            CameraState state = CameraState.For(freeCamera.PanX, freeCamera.PanZ, height, depth,
                freeFraming.Pitch, freeCameraBackX, freeCameraBackZ);
            cam.transform.position = new Vector3((float)state.EyeX, (float)state.EyeY, (float)state.EyeZ);
            if (state.StraightDown)
                cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            else
                cam.transform.LookAt(new Vector3((float)state.LookX, (float)state.LookY, (float)state.LookZ));
        }
        else
        {
            cam.transform.position = new Vector3(
                (float)(freeCamera.PanX + freeCameraBackX * depth),
                (float)height,
                (float)(freeCamera.PanZ + freeCameraBackZ * depth));
        }
        freeCameraAppliedZoom = freeCamera.Zoom;
        freeCameraAppliedPanX = freeCamera.PanX;
        freeCameraAppliedPanZ = freeCamera.PanZ;
        freeFramingAppliedHeight = freeFraming != null ? freeFraming.Height : 0;
        freeFramingAppliedDepth = freeFraming != null ? freeFraming.Depth : 0;
        freeFramingAppliedPitch = freeFraming != null ? freeFraming.Pitch : 0;
    }

    /// <summary>
    /// Takes the framing a sheet changed since the camera was last placed. Framing is authored, not
    /// written back: the globals are the scene's, and the rig only reads them.
    /// </summary>
    private void AdoptFramingGlobals(EventVariables globals)
    {
        if (freeFraming == null || globals == null)
            return;
        if (freeFraming.HasHeight && CameraRig.HasGlobal(globals, CameraFraming.HeightVariable))
            freeFraming.Height = Math.Max(CameraRig.MinHeight, CameraFraming.ReadHeight(globals));
        if (freeFraming.HasDepth && CameraRig.HasGlobal(globals, CameraFraming.DepthVariable))
            freeFraming.Depth = CameraFraming.ReadDepth(globals);
        if (freeFraming.HasPitch && CameraRig.HasGlobal(globals, CameraFraming.PitchVariable))
            freeFraming.Pitch = CameraFraming.ReadPitch(globals);
        freeCamera.BaseHeight = freeFraming.HasHeight ? freeFraming.Height : freeCamera.BaseHeight;
        freeCamera.BaseDepth = freeFraming.HasDepth ? freeFraming.Depth : freeCamera.BaseDepth;
    }

    /// <summary>True when a framing value moved since the camera was last placed.</summary>
    private bool FramingChanged()
    {
        if (freeFraming == null)
            return false;
        return Math.Abs(freeFraming.Height - freeFramingAppliedHeight) > 0.0001 ||
               Math.Abs(freeFraming.Depth - freeFramingAppliedDepth) > 0.0001 ||
               Math.Abs(freeFraming.Pitch - freeFramingAppliedPitch) > 0.0001;
    }

    /// <summary>
    /// Takes a zoom or focus a sheet changed since this runtime last wrote it, and leaves our own values
    /// alone. Writing every tick would fight the sheet; comparing with the last write lets both sides
    /// set the camera.
    /// </summary>
    private void AdoptFreeCameraGlobals(EventVariables globals)
    {
        if (globals == null || freeCamera == null || !freeCameraWritten)
            return;

        double zoom = CameraRig.ReadGlobal(globals, CameraRig.ZoomVariable, freeCameraWrittenZoom);
        if (Math.Abs(zoom - freeCameraWrittenZoom) > 0.0001)
            freeCamera.Zoom = CameraRig.ClampZoom(zoom);

        double panX = CameraRig.ReadGlobal(globals, CameraRig.PanXVariable, freeCameraWrittenPanX);
        if (Math.Abs(panX - freeCameraWrittenPanX) > 0.0001)
            freeCamera.PanX = panX;

        double panZ = CameraRig.ReadGlobal(globals, CameraRig.PanZVariable, freeCameraWrittenPanZ);
        if (Math.Abs(panZ - freeCameraWrittenPanZ) > 0.0001)
            freeCamera.PanZ = panZ;
    }

    /// <summary>Writes the rig's state back, so a sheet reads the zoom and the focus. Only changed
    /// values are written, because a write copies through the native API; arming writes them all.</summary>
    private void WriteFreeCameraGlobals(bool force)
    {
        EventVariables globals = sheetsControllerVariables;
        if (globals == null || freeCamera == null)
            return;

        if (force)
        {
            CameraRig.WriteGlobal(globals, CameraRig.FreeVariable, 1);
            CameraRig.WriteGlobal(globals, CameraRig.ZoomVariable, freeCamera.Zoom);
        }
        else if (Math.Abs(freeCamera.Zoom - freeCameraWrittenZoom) > 0.0000001)
        {
            CameraRig.WriteGlobal(globals, CameraRig.ZoomVariable, freeCamera.Zoom);
        }

        if (force || Math.Abs(freeCamera.PanX - freeCameraWrittenPanX) > 0.0000001)
            CameraRig.WriteGlobal(globals, CameraRig.PanXVariable, freeCamera.PanX);
        if (force || Math.Abs(freeCamera.PanZ - freeCameraWrittenPanZ) > 0.0000001)
            CameraRig.WriteGlobal(globals, CameraRig.PanZVariable, freeCamera.PanZ);

        freeCameraWrittenZoom = freeCamera.Zoom;
        freeCameraWrittenPanX = freeCamera.PanX;
        freeCameraWrittenPanZ = freeCamera.PanZ;
        freeCameraWritten = true;
    }
}
