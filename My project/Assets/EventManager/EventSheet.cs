using Misty;

public class EventSheet : MonoBehaviour
{
    public string EventFile = "";
    public bool UsePhysicsMovement = false;

    void Awake()
    {
        EventManager.Register(this);
    }

    void OnDestroy()
    {
        EventManager.Unregister(this);
    }
}