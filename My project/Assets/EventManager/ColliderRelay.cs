using Game;
using Misty;

/// <summary>
/// The physics-contact bridge for `when me collides with …` (section 64b). The engine calls
/// these callbacks by name on MonoBehaviour scripts, so this component — attached at runtime
/// to sheet actors whose sheets use the collides triggers (see
/// `EventRuntime.AttachColliderRelay`) — forwards each enter/exit to the runtime, which
/// pushes it on the owning sheet. Solid collisions and trigger volumes (3D and 2D) all feed
/// the same two edges; Stay callbacks are not forwarded. Actors need colliders for any of
/// this to fire, the same prerequisite `sees` and order walks already have.
/// </summary>
public class ColliderRelay : MonoBehaviour
{
    public void OnCollisionEnter(Collision other) => Forward(true, other != null ? other.gameObject : null);

    public void OnCollisionExit(Collision other) => Forward(false, other != null ? other.gameObject : null);

    public void OnTriggerEnter(Collider other) => Forward(true, other != null ? other.gameObject : null);

    public void OnTriggerExit(Collider other) => Forward(false, other != null ? other.gameObject : null);

    public void OnCollisionEnter2D(Collision2D other) => Forward(true, other != null ? other.gameObject : null);

    public void OnCollisionExit2D(Collision2D other) => Forward(false, other != null ? other.gameObject : null);

    public void OnTriggerEnter2D(Collider2D other) => Forward(true, other != null ? other.gameObject : null);

    public void OnTriggerExit2D(Collider2D other) => Forward(false, other != null ? other.gameObject : null);

    private void Forward(bool entered, GameObject other)
    {
        EventManager manager = EventManager.Instance;
        if (manager == null || manager.Runtime == null)
            return;
        manager.Runtime.RaiseColliderContact(gameObject, other, entered);
    }
}
