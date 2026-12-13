using Misty;

public class EventSheet : MonoBehaviour
{
    public string EventFile = "";
    public bool UsePhysicsMovement = false;
    /// <summary>Tick this on one player per scene: its own Camera child becomes the view and the
    /// mouse looks around (Flax <c>Task_FPS</c> Phase 1). The RTS camera verbs stay quiet while it
    /// is on.</summary>
    public bool FirstPerson = false;
    /// <summary>Tick this on a guard: the runtime reads its `my mode` / `my Zone`, raises the zone
    /// levels and narrows its `my SightDistance` by the shadow zones (Flax `Task_FPS` Phase 3). A sheet
    /// without the tick keeps its typed sight distance.</summary>
    public bool StealthAware = false;
    /// <summary>Tick this on a security camera: the runtime measures the cone around the actor's
    /// forward, asks the world about walls and fills the meter named by `my CameraMeter` (Flax
    /// `Task_FPS` Phase 5 Part C). A lens without the tick is inert.</summary>
    public bool SecurityCamera = false;

    void Awake()
    {
        EventManager.Register(this);
    }

    void OnDestroy()
    {
        EventManager.Unregister(this);
    }
}