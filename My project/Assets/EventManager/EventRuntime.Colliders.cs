using Game;
using Misty;

/// <summary>
/// Collider-event triggers (section 64b): the runtime half of `ColliderRelay`.
/// `when me collides with &lt;thing&gt;` / `when me stops colliding with &lt;thing&gt;` are
/// pushed, never polled — the relay component raises them from the engine's contact
/// callbacks, and <see cref="Matches"/> does the name test. Port-native words: Flax's
/// `touches` is a poll and stays one, so existing sheets keep their meaning.
/// </summary>
public partial class EventRuntime
{
    /// <summary>One engine contact on `owner` with `other` (null when the callback carried no
    /// object): pushes the enter or exit edge on the owner's sheet, if it has one.</summary>
    public void RaiseColliderContact(GameObject owner, GameObject other, bool entered)
    {
        if (owner == null)
            return;
        RaisePush(owner, new PushSignal
        {
            Kind = entered ? TriggerKind.Collides : TriggerKind.StopsColliding,
            Name = other != null ? World.NameOf(other) : "",
            Other = other,
        });
    }

    /// <summary>Attaches the contact relay to a registering sheet's actor, but only when the
    /// sheet actually uses a collides trigger — scenes without those words never gain the
    /// component and see no behavior change. Called from `Add`.</summary>
    private void AttachColliderRelay(SheetInstance sheet)
    {
        if (sheet == null || sheet.Actor == null || sheet.Triggers == null)
            return;
        bool needed = false;
        foreach (TriggerDescriptor trigger in sheet.Triggers)
        {
            if (trigger.Kind == TriggerKind.Collides || trigger.Kind == TriggerKind.StopsColliding)
            {
                needed = true;
                break;
            }
        }
        if (!needed)
            return;
        if (!sheet.Actor.TryGetComponent<ColliderRelay>(out ColliderRelay _))
            sheet.Actor.AddComponent<ColliderRelay>();
    }
}
