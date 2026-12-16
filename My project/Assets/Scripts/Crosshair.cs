using Misty;

/// <summary>
/// Screen-centre crosshair (task 66a). Attach to the world-space Crosshair actor: a small quad
/// or plane with a Renderer and NO Collider (a collider would sit on the camera's wall ray and
/// pull the camera in).
///
/// Each LateUpdate it puts the actor at the centre of the main camera's view, a fixed distance
/// in front of the camera, and turns it with the camera so it faces the player. This script only
/// pins the actor to the centre; the look (colour and scale on the range check) is the Crosshair
/// event sheet's job (`GameFiles/Crosshair.events`).
/// </summary>
public class Crosshair : MonoBehaviour
{
    /// <summary>Metres in front of the camera. Must be more than the camera's near clip plane and
    /// small enough that the actor sits in front of what the camera looks at.</summary>
    public float distanceFromCamera = 0.5f;

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return;
        transform.position = cam.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, distanceFromCamera));
        transform.rotation = cam.transform.rotation;
    }
}
