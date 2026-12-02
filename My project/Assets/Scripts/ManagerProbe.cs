using Game;
using Misty;

public class ManagerProbe : MonoBehaviour
{
    private double nextLog;

    void Start()
    {
        var manager = EventManager.Instance;
        int programs = manager != null ? manager.ProgramCount : 0;
        int sheets = manager != null ? manager.SheetCount : 0;
        Debug.Log("ManagerProbe: programs=" + programs + " sheets=" + sheets);
    }

    void Update()
    {
        var manager = EventManager.Instance;
        if (manager == null || manager.Runtime == null)
            return;
        if (Time.time < nextLog)
            return;
        nextLog = Time.time + 1.0;
        var sheets = manager.Runtime.Sheets;
        for (int i = 0; i < sheets.Count; i++)
        {
            var sheet = sheets[i];
            if (sheet.Source == "RuntimeTest")
            {
                ValueBox step = sheet.Variables.GetLocal(sheet.Actor, "step");
                Debug.Log("ManagerProbe: my step=" + step.AsNumber());
            }
            else if (sheet.Source == "TriggerTest")
            {
                ValueBox hits = sheet.Variables.GetLocal(sheet.Actor, "hits");
                ValueBox flag = sheet.Variables.GetLocal(sheet.Actor, "flag");
                Debug.Log("ManagerProbe: my hits=" + hits.AsNumber() + " my flag=" + flag.AsText());
            }
            else if (sheet.Source == "ActionTest")
            {
                ValueBox n = sheet.Variables.GetLocal(sheet.Actor, "n");
                Vector3 pos = sheet.Actor.transform.position;
                Debug.Log("ManagerProbe: my n=" + n.AsNumber() + " pos=" + pos.x + "," + pos.y + "," + pos.z);
            }
            else if (sheet.Source == "ConditionTest")
            {
                ValueBox hp = sheet.Variables.GetLocal(sheet.Actor, "hp");
                ValueBox gate = sheet.Variables.GetLocal(sheet.Actor, "gate");
                Debug.Log("ManagerProbe: my hp=" + hp.AsNumber() + " my gate=" + gate.AsText());
            }
            else if (sheet.Source == "StateTest")
            {
                ValueBox note = sheet.Variables.GetLocal(sheet.Actor, "note");
                Debug.Log("ManagerProbe: state=" + sheet.CurrentState + " my note=" + note.AsText());
            }
            else if (sheet.Source == "SoundTest")
            {
                ValueBox plays = sheet.Variables.GetLocal(sheet.Actor, "plays");
                Debug.Log("ManagerProbe: my plays=" + plays.AsNumber());
            }
            else if (sheet.Source == "AnimationTest")
            {
                ValueBox anims = sheet.Variables.GetLocal(sheet.Actor, "anims");
                Debug.Log("ManagerProbe: my anims=" + anims.AsNumber());
            }
            else if (sheet.Source == "UITest")
            {
                ValueBox shows = sheet.Variables.GetLocal(sheet.Actor, "shows");
                string labelText = "";
                GameObject labelGo = GameObject.Find("Label");
                if (labelGo != null)
                {
                    Text label = labelGo.GetComponent<Text>();
                    if (label != null)
                        labelText = label.text;
                }
                bool gameTextActive = false;
                GameObject gameText = GameObject.Find("GameText");
                if (gameText != null)
                    gameTextActive = gameText.activeSelf;
                Debug.Log("ManagerProbe: my shows=" + shows.AsNumber() + " Label=\"" + labelText + "\" GameTextActive=" + gameTextActive);
            }
        }
    }
}