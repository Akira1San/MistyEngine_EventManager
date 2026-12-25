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
    /// <summary>Tick this on a duct: the runtime clamps a crawling body to the actor's own box,
    /// forces the crawl posture inside it and refuses `stand` until the body leaves (Flax
    /// `Task_FPS` Phase 9 Part A). A volume without the tick is inert.</summary>
    public bool VentVolume = false;
    /// <summary>Tick this to keep a sheet running everywhere: the camera gate (optimization task
    /// 2) never skips it. Use it on controllers, UI and other sheets whose actor moves off screen
    /// but must keep working. A sheet whose actor or child has no Renderer is never gated anyway.</summary>
    public bool AlwaysActive = false;
    /// <summary>Distance limit in metres in front of the camera for the camera gate, or 0 to use
    /// the global `CameraGateDistance` setting (itself 0 = no limit). Only matters while the
    /// `CameraGate` global is on and this sheet is not Always Active.</summary>
    public float GateDistance = 0f;

    void Awake()
    {
        EventManager.Register(this);
    }

    void OnDestroy()
    {
        EventManager.Unregister(this);
    }

    /// <summary>Root-motion callback (delivered per object by the engine): forwards this
    /// actor's frame of root motion to the runtime, which applies it manually when the actor
    /// has no Character Controller to receive it.</summary>
    void OnAnimatorMove()
    {
        EventManager.Instance?.Runtime?.ApplyRootMotion(gameObject);
    }
}