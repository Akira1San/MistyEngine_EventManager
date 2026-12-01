using Misty;

public class ManagerProbe : MonoBehaviour
{
    void Start()
    {
        var manager = EventManager.Instance;
        int programs = manager != null ? manager.ProgramCount : 0;
        int sheets = manager != null ? manager.SheetCount : 0;
        Debug.Log("ManagerProbe: programs=" + programs + " sheets=" + sheets);
    }
}