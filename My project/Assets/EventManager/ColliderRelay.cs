using Game;
using Misty;

/// <summary>
/// The physics-contact bridge for `when me collides with …` (solid contacts) and
/// `when me enters/exits trigger …` (trigger volumes). The engine calls these callbacks by
/// name on MonoBehaviour scripts, so this component — attached at runtime to the sheet actor
/// and to every collider in its subtree by `EventRuntime.AttachColliderRelay` — forwards each
/// callback to the runtime, which pushes it on the owning sheet. Solid (`OnCollision*`) and
/// trigger (`OnTrigger*`) callbacks are kept apart so a trigger volume raises the trigger
/// kinds and a solid body raises the collide kinds; 3-D and 2-D both forward, and Stay
/// callbacks are not forwarded. At least one side needs a collider, and a trigger callback
/// needs a Rigidbody (kinematic is enough) or a CharacterController on one side.
/// </summary>
public class ColliderRelay : MonoBehaviour
{
    /// <summary>The sheet actor this relay reports for. Empty when the relay sits on the actor
    /// itself; set when the relay is attached to a collider on a child object, because Unity
    /// sends contact callbacks to the collider's GameObject, not to its parent.</summary>
    public GameObject SheetActor;

    public void OnCollisionEnter(Collision other) => Forward(false, true, other != null ? other.gameObject : null);

    public void OnCollisionExit(Collision other) => Forward(false, false, other != null ? other.gameObject : null);

    public void OnTriggerEnter(Collider other) => Forward(true, true, other != null ? other.gameObject : null);

    public void OnTriggerExit(Collider other) => Forward(true, false, other != null ? other.gameObject : null);

    public void OnCollisionEnter2D(Collision2D other) => Forward(false, true, other != null ? other.gameObject : null);

    public void OnCollisionExit2D(Collision2D other) => Forward(false, false, other != null ? other.gameObject : null);

    public void OnTriggerEnter2D(Collider2D other) => Forward(true, true, other != null ? other.gameObject : null);

    public void OnTriggerExit2D(Collider2D other) => Forward(true, false, other != null ? other.gameObject : null);

    private void Forward(bool trigger, bool entered, GameObject other)
    {
        EventManager manager = EventManager.Instance;
        if (manager == null || manager.Runtime == null)
            return;
        GameObject owner = SheetActor != null ? SheetActor : gameObject;
        manager.Runtime.RaiseColliderContact(owner, other, entered, trigger);
    }
}
