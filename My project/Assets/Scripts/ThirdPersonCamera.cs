using Misty;

/// <summary>
/// Third-person shoulder camera (task 66a). Attach to the Main Camera in a TPS scene.
///
/// Each frame it turns the view from the mouse (`Mouse X` / `Mouse Y` axes), puts the camera
/// behind the target with a shoulder offset, pulls it in when a wall is between the target and
/// the camera, and zooms the field of view with the scroll wheel.
///
/// It runs in LateUpdate, after EventManager's Update tick, so this script owns the camera
/// placement while it is attached: a `camera follows` sheet on the same camera is overridden.
/// Use CameraRig.events for a locked-follow camera with no script, not together with this one.
///
/// Writes the camera position and rotation only. It never moves the target.
/// </summary>
public class ThirdPersonCamera : MonoBehaviour
{
    /// <summary>Scene actor name the camera orbits (the Player).</summary>
    public string targetName = "Player";

    /// <summary>Degrees of turn per unit of the mouse axis (the axis is 0.1 per pixel by default,
    /// so 3.0 is 0.3 degrees per pixel).</summary>
    public float sensitivity = 3f;

    /// <summary>Lowest pitch in degrees. Negative looks up from behind the shoulder.</summary>
    public float minPitch = -30f;

    /// <summary>Highest pitch in degrees. Positive looks down from above.</summary>
    public float maxPitch = 60f;

    /// <summary>Metres behind the target at pitch 0 (the -3 of the (1.2, 1.0, -3.0) offset).</summary>
    public float distance = 3f;

    /// <summary>Metres above the target's position: the pivot the camera orbits and looks around.</summary>
    public float height = 1f;

    /// <summary>Metres to the right of the target (the over-the-shoulder offset).</summary>
    public float shoulder = 1.2f;

    /// <summary>The camera never comes closer to the pivot than this, in metres.</summary>
    public float minDistance = 0.4f;

    /// <summary>Gap kept between the camera and the wall it was pulled in front of, in metres.</summary>
    public float wallMargin = 0.2f;

    /// <summary>Field of view change, in degrees, per unit of scroll wheel.</summary>
    public float zoomSpeed = 8f;

    /// <summary>Field of view limits in degrees. The authored camera FOV starts the zoom.</summary>
    public float minFov = 40f;
    public float maxFov = 80f;

    private float yaw;
    private float pitch;
    private float fov;
    private GameObject target;
    private Camera camera;

    void Start()
    {
        // Start the orbit from the camera's authored rotation, so the scene decides the first shot.
        Vector3 euler = transform.eulerAngles;
        yaw = euler.y;
        pitch = euler.x > 180f ? euler.x - 360f : euler.x;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        camera = GetComponent<Camera>();
        if (camera == null)
            camera = Camera.main;
        if (camera != null)
            fov = Mathf.Clamp(camera.fieldOfView, minFov, maxFov);
    }

    void LateUpdate()
    {
        if (camera == null)
            camera = Camera.main;
        if (camera == null)
            return;
        if (target == null)
            target = GameObject.Find(targetName);
        if (target == null)
            return;

        // Mouse look: yaw turns around the target, pitch tilts the orbit and is clamped.
        yaw += Input.GetAxis("Mouse X") * sensitivity;
        pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * sensitivity, minPitch, maxPitch);

        // Scroll wheel zoom: scroll up zooms in (smaller field of view), clamped.
        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.0001f)
            fov = Mathf.Clamp(fov - scroll * zoomSpeed, minFov, maxFov);
        camera.fieldOfView = fov;

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = target.transform.position + Vector3.up * height;
        // The offset (shoulder, height, -distance) turned by yaw: the right arm stays level while
        // the camera tilts; the back arm follows the pitch, so looking down lifts the camera over
        // the target, like an orbit.
        Vector3 want = pivot
            + Quaternion.Euler(0f, yaw, 0f) * Vector3.right * shoulder
            + rotation * Vector3.back * distance;

        // Wall clip: pull the camera in front of the nearest wall between the pivot and where the
        // camera wants to be. The target's own colliders are skipped (IsChildOf). Trigger volumes
        // still block the ray (Physics.queries_hit_triggers is on and Misty's Collider has no
        // isTrigger read): put triggers on the Ignore Raycast layer (layer 2) and give the
        // Crosshair no collider.
        Vector3 arm = want - pivot;
        float armLength = arm.magnitude;
        if (armLength > 0.0001f)
        {
            Vector3 dir = arm / armLength;
            RaycastHit[] hits = Physics.RaycastAll(pivot, dir, armLength, Physics.DefaultRaycastLayers);
            float nearest = armLength;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null)
                    continue;
                if (collider.transform.IsChildOf(target.transform))
                    continue;
                if (hits[i].distance < nearest)
                    nearest = hits[i].distance;
            }
            if (nearest < armLength)
                want = pivot + dir * Mathf.Max(minDistance, nearest - wallMargin);
        }

        transform.position = want;
        transform.rotation = rotation;
    }
}
