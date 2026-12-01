using Misty;

public class WorldProbe : MonoBehaviour
{
    public string probeActor = "Player";

    private IEventWorld world;
    private bool lastW;

    void Start()
    {
        world = new MistyWorld();
        object found = world.FindActor(probeActor);
        string foundName = found == null ? "(none)" : world.NameOf(found);
        int count = world.Actors().Count;
        bool onGround = world.IsOnGround(gameObject);
        Debug.Log("WorldProbe: FindActor(\"" + probeActor + "\")= " + foundName
            + "  Actors=" + count
            + "  IsOnGround=" + onGround);
    }

    void Update()
    {
        if (world == null)
            return;
        bool w = world.IsKeyHeld("w");
        if (w != lastW)
        {
            lastW = w;
            Debug.Log("WorldProbe: IsKeyHeld(\"w\")=" + w);
        }
    }
}