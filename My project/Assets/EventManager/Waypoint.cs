using Misty;

/// <summary>
/// A bare marker for a patrol target: add it to a GameObject named `Waypoint` so
/// `goto random Waypoint` / `nearest Waypoint` can see it.
///
/// Misty's world lists actors by the MonoBehaviours on them (<see cref="MistyWorld.Actors"/> is
/// FindObjectsOfType&lt;MonoBehaviour&gt;), so a GameObject with only a Transform is invisible to
/// `random` — the runtime then falls back to a single name lookup and the dragon patrols to one
/// corner forever. It does nothing itself; it only exists to be found.
/// </summary>
public class Waypoint : MonoBehaviour
{
}
