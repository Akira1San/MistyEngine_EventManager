using Misty;

// Minimal reproduction for the UI Button.onClick bug.
//
// Setup:
//   1. Create a Canvas (ScreenSpaceOverlay) with a Graphic Raycaster.
//   2. Add an Event System to the scene.
//   3. Create a UI Button named "TestButton" (with a Text child is fine).
//   4. Add this script to any active GameObject.
//
// Expected: clicking TestButton logs "BUTTON CLICKED".
// Actual:   LMB down logs, but the onClick listener never fires.
public class ButtonClickBug : MonoBehaviour
{
    private Button button;

    void Start()
    {
        GameObject go = GameObject.Find("TestButton");
        if (go == null)
        {
            Debug.Log("ButtonClickBug: TestButton not found in scene");
            return;
        }
        button = go.GetComponent<Button>();
        if (button == null)
        {
            Debug.Log("ButtonClickBug: TestButton has no Button component");
            return;
        }
        button.onClick.AddListener(OnClicked);
        Debug.Log("ButtonClickBug: onClick listener added");
    }

    private void OnClicked()
    {
        Debug.Log("ButtonClickBug: BUTTON CLICKED");
    }

    void Update()
    {
        if (Input.GetMouseButtonDown(0))
            Debug.Log("ButtonClickBug: LMB down (input works)");
    }
}