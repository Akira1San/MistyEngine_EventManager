using Game;
using Misty;

/// <summary>
/// Camera verbs (section 63 follow-up): follow, look at, at, switch, free, zoom, pan and shake.
/// </summary>
public partial class EventRuntime
{
    private void ExecuteCamera(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.CameraFollow:
            {
                // `camera follows <thing>` (60d): the offset is the shot the scene authored, captured
                // now, and the tick eases the camera into it. Following releases the snap and the
                // aim, and gives the camera back from free-pan mode.
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = Camera.main;
                if (target != null)
                {
                    CameraPoint offset = spec.HasOffset
                        ? new CameraPoint(spec.OffsetX, spec.OffsetY, spec.OffsetZ)
                        : cam != null
                            ? new CameraPoint(cam.transform.position.x - target.transform.position.x,
                                cam.transform.position.y - target.transform.position.y,
                                cam.transform.position.z - target.transform.position.z)
                            : CameraPoint.Zero;
                    CameraOwners.Follow(target, offset);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraLooksAt:
            {
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = Camera.main;
                if (target != null)
                {
                    // The aim keeps tracking each tick and releases a follow; it also stops free pan.
                    CameraOwners.LookAt(target);
                    if (cam != null)
                        cam.transform.LookAt(target.transform.position);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraAt:
            {
                // `camera at <thing>` keeps a live aim next to the snap, and uses the authored top-down
                // offset and pitch so a snapped shot matches the follow framing (the source's rule).
                GameObject target = ResolveActor(context, spec.Thing);
                Camera cam = Camera.main;
                if (target != null)
                {
                    EventVariables globals = sheetsControllerVariables;
                    double height = CameraRig.ReadGlobal(globals, CameraFraming.HeightVariable, 0);
                    double depth = CameraRig.ReadGlobal(globals, CameraFraming.DepthVariable, 0);
                    double pitch = CameraFraming.ClampPitch(
                        CameraRig.ReadGlobal(globals, CameraFraming.PitchVariable, CameraFraming.DefaultPitch));
                    CameraOwners.SnapTo(target, new CameraPoint(0, height, depth));
                    if (cam != null)
                        cam.transform.rotation = Quaternion.Euler((float)pitch, 0f, 0f);
                    DisarmFreeCamera(context);
                }
                break;
            }
            case ActionVerb.CameraSwitch:
            {
                GameObject target = ResolveActor(context, spec.Thing);
                Camera next = target != null ? target.GetComponent<Camera>() : null;
                if (next != null)
                {
                    Camera cur = Camera.main;
                    if (cur != null && cur != next)
                        cur.enabled = false;
                    next.enabled = true;
                    // The switched camera is fully in control: every target goes (source rule).
                    CameraOwners.Release();
                }
                break;
            }
            case ActionVerb.CameraFree:
                // `camera free` releases every target and arms the rig: height and depth from now on.
                CameraOwners.Release();
                ArmCameraRig();
                break;
            case ActionVerb.ZoomCamera:
            {
                if (freeCameraArmed)
                {
                    // Armed, zoom scales the camera's height and depth, never the field of view.
                    // Positive moves closer; `camera zoom in` / `out` step by ZoomStep.
                    double zoom = freeZoom;
                    if (spec.HasNumber)
                        zoom = CameraRig.ZoomBy(zoom, spec.Number);
                    else if (spec.Dir == "out")
                        zoom = CameraRig.ZoomedOut(zoom);
                    else
                        zoom = CameraRig.ZoomedIn(zoom);
                    freeZoom = zoom;
                    break;
                }
                Camera cam = Camera.main;
                if (cam != null)
                {
                    if (spec.Dir == "in")
                        cam.fieldOfView -= 5f;
                    else if (spec.Dir == "out")
                        cam.fieldOfView += 5f;
                    else if (spec.HasNumber)
                        cam.fieldOfView -= (float)spec.Number;
                    if (cam.fieldOfView < 10f) cam.fieldOfView = 10f;
                    if (cam.fieldOfView > 120f) cam.fieldOfView = 120f;
                }
                break;
            }
            case ActionVerb.PanCamera:
            {
                if (freeCameraArmed)
                {
                    // Armed, a pan moves the rig's focus, or the rig would undo it next tick. A bare
                    // `pan camera left` moves a tenth of a second's worth, as the source does.
                    if (!CameraRig.TryDirection(spec.Dir, out double dirX, out double dirZ))
                        break;
                    double distance = spec.HasNumber ? spec.Number : CameraRig.DefaultPanSpeed / 10.0;
                    CameraRig.Step(freePanX, freePanZ, dirX, dirZ, distance,
                        out double x, out double z);
                    freePanX = x;
                    freePanZ = z;
                    break;
                }
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 d = spec.Dir == "left" ? Vector3.left : spec.Dir == "right" ? Vector3.right : spec.Dir == "forward" ? Vector3.forward : Vector3.back;
                    double amount = spec.HasNumber ? spec.Number : 1.0;
                    cam.transform.position += d * (float)amount;
                }
                break;
            }
            case ActionVerb.ShakeCamera:
                shakeStrength = spec.HasNumber ? (float)spec.Number : 0.2f;
                shakeDuration = spec.Duration > 0 ? spec.Duration : 0.3;
                shakeEnd = Time + shakeDuration;
                break;
            default:
                break;
        }
    }
}
