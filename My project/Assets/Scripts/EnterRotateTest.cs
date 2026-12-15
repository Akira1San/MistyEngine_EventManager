using Misty;

// Diagnostic only: proves whether plain C# input works in a built exe, with no
// EventManager / .events sheet involved. Attach to a cube, build, press ENTER:
// the cube turns 45 degrees per press and logs one line. The Start line also
// reports how many .events programs EventManager loaded — 0 in a build means
// the GameFiles folder was not found next to the exe (see EventManager.cs
// ResolveGameFilesFolder), which is why every `when W is held` / mouse word in
// FPSLookTest.events is dead in the exe while the C#-driven mouse look works.
public class EnterRotateTest : MonoBehaviour
{
    void Start()
    {
        EventManager manager = EventManager.Instance;
        string programs = manager == null ? "no EventManager" : manager.ProgramCount.ToString();
        string sheets = manager == null ? "?" : manager.SheetCount.ToString();
        Debug.Log("EnterRotateTest: started on " + gameObject.name +
                  " — press ENTER to rotate. EventManager programs=" + programs +
                  " sheets=" + sheets);
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Return))
        {
            transform.Rotate(0f, 45f, 0f);
            Debug.Log("EnterRotateTest: ENTER seen — rotated");
        }
    }
}
