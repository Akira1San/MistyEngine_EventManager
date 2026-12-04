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
                bool gameTextView = false;
                GameObject gameText = GameObject.Find("GameText");
                if (gameText != null)
                {
                    Text gt = gameText.GetComponent<Text>();
                    if (gt != null)
                        gameTextView = gt.enabled;
                }
                float sliderValue = 0f;
                float fill = 0f;
                GameObject bar = GameObject.Find("HealthBar");
                if (bar != null)
                {
                    Slider slider = bar.GetComponent<Slider>();
                    if (slider != null)
                        sliderValue = slider.value;
                }
                GameObject fillGo = GameObject.Find("Fill");
                if (fillGo != null)
                {
                    Image img = fillGo.GetComponent<Image>();
                    if (img != null)
                        fill = img.fillAmount;
                }
                float red = 0f;
                GameObject heart = GameObject.Find("HeartIcon");
                if (heart != null)
                {
                    Image img = heart.GetComponent<Image>();
                    if (img != null)
                        red = img.color.r;
                }
                Debug.Log("ManagerProbe: my shows=" + shows.AsNumber() + " Label=\"" + labelText + "\" GameTextView=" + gameTextView + " slider=" + sliderValue + " fill=" + fill + " red=" + red);
            }
            else if (sheet.Source == "PrintTest")
            {
                ValueBox prints = sheet.Variables.GetLocal(sheet.Actor, "prints");
                Debug.Log("ManagerProbe: my prints=" + prints.AsNumber());
            }
            else if (sheet.Source == "CollisionTest")
            {
                ValueBox hits = sheet.Variables.GetLocal(sheet.Actor, "hits");
                Debug.Log("ManagerProbe: my hits=" + hits.AsNumber());
            }
            else if (sheet.Source == "GotoTest")
            {
                ValueBox arrived = sheet.Variables.GetLocal(sheet.Actor, "arrived");
                Debug.Log("ManagerProbe: my arrived=" + arrived.AsNumber());
            }
            else if (sheet.Source == "MusicTest")
            {
                ValueBox tracks = sheet.Variables.GetLocal(sheet.Actor, "tracks");
                Debug.Log("ManagerProbe: my tracks=" + tracks.AsNumber());
            }
            else if (sheet.Source == "WalkTest")
            {
                ValueBox steps = sheet.Variables.GetLocal(sheet.Actor, "steps");
                ValueBox cursor = sheet.Variables.GetGlobal("cursor");
                Vector3 pos = sheet.Actor.transform.position;
                Debug.Log("ManagerProbe: my steps=" + steps.AsNumber() + " my cursor=" + cursor.AsText() + " pos=" + pos.x + "," + pos.y + "," + pos.z);
            }
            else if (sheet.Source == "BagTest")
            {
                Inventory bag = manager.Runtime.InventoryOf(sheet.Actor);
                string bagText = bag != null ? bag.BagText() : "";
                ValueBox hasSword = sheet.Variables.GetLocal(sheet.Actor, "hasSword");
                Debug.Log("ManagerProbe: my bag=\"" + bagText + "\" my hasSword=" + hasSword.AsText());
            }
            else if (sheet.Source == "DialogueTest")
            {
                ValueBox picked = sheet.Variables.GetLocal(sheet.Actor, "picked choice");
                ValueBox talking = sheet.Variables.GetLocal(sheet.Actor, "talkingTo");
                Debug.Log("ManagerProbe: my picked choice=" + picked.AsNumber() + " my talkingTo=" + talking.AsText());
            }
            else if (sheet.Source == "Innkeeper")
            {
                ValueBox met = sheet.Variables.GetLocal(sheet.Actor, "MetInnkeeper");
                ValueBox rented = sheet.Variables.GetLocal(sheet.Actor, "RentedRoom");
                Debug.Log("ManagerProbe: my MetInnkeeper=" + met.AsText() + " my RentedRoom=" + rented.AsText());
            }
            else if (sheet.Source == "UseTest")
            {
                Inventory bag = manager.Runtime.InventoryOf(sheet.Actor);
                string bagText = bag != null ? bag.BagText() : "";
                Debug.Log("ManagerProbe: my bag=\"" + bagText + "\"");
            }
            else if (sheet.Source == "CursorTest")
            {
                ValueBox cursor = sheet.Variables.GetGlobal("cursor");
                ValueBox fps = sheet.Variables.GetLocal(sheet.Actor, CursorVariables.FpsVariable);
                Debug.Log("ManagerProbe: my cursor=" + cursor.AsText() + " my Cursor fps=" + fps.AsNumber());
            }
            else if (sheet.Source == "LightTest")
            {
                ValueBox glow = sheet.Variables.GetLocal(sheet.Actor, "glow");
                float intensity = 0f;
                bool lit = false;
                Light light = sheet.Actor.GetComponent<Light>();
                if (light == null)
                    light = sheet.Actor.GetComponentInChildren<Light>();
                if (light != null)
                {
                    intensity = light.intensity;
                    lit = light.enabled;
                }
                bool smoking = false;
                ParticleSystem ps = sheet.Actor.GetComponentInChildren<ParticleSystem>();
                if (ps != null)
                    smoking = ps.isPlaying;
                Debug.Log("ManagerProbe: my glow=" + glow.AsNumber() + " intensity=" + intensity + " lit=" + lit + " smoking=" + smoking);
            }
            else if (sheet.Source == "TimeScaleTest")
            {
                ValueBox ts = sheet.Variables.GetLocal(sheet.Actor, "ts");
                Debug.Log("ManagerProbe: my ts=" + ts.AsNumber() + " timeScale=" + manager.Runtime.TimeScale);
            }
            else if (sheet.Source == "QuitTest")
            {
                ValueBox q = sheet.Variables.GetLocal(sheet.Actor, "q");
                Debug.Log("ManagerProbe: my q=" + q.AsNumber());
            }
            else if (sheet.Source == "SpawnTest")
            {
                ValueBox spawned = sheet.Variables.GetLocal(sheet.Actor, "spawned");
                Debug.Log("ManagerProbe: my spawned=" + spawned.AsNumber());
            }
        }
    }
}