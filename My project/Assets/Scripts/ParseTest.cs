using Misty;
using System;
using System.IO;
using Game;

public class ParseTest : MonoBehaviour
{
    public string eventFile = "Test";
    public string eventFolder = "Assets/EventManager/GameFiles";

    void Start()
    {
        string path = Path.Combine(eventFolder, eventFile + ".events");
        if (!File.Exists(path))
        {
            Debug.LogError("ParseTest: file not found " + path);
            return;
        }
        var parser = new EventParser();
        ProgramFile file;
        try
        {
            file = parser.Parse(File.ReadAllText(path));
        }
        catch (Exception e)
        {
            Debug.LogError("ParseTest: parse threw " + e.Message);
            return;
        }
        Debug.Log("ParseTest: parsed \"" + eventFile + "\" -> " + file.Events.Count + " event(s)");
    }
}
