using Misty;

public class Rotator : MonoBehaviour
{
    public float speed = 90f;

    void Update()
    {
        float scale = 1f;
        EventManager manager = EventManager.Instance;
        if (manager != null && manager.Runtime != null)
            scale = (float)manager.Runtime.TimeScale;
        transform.Rotate(0f, speed * Time.unscaledDeltaTime * scale, 0f);
    }
}