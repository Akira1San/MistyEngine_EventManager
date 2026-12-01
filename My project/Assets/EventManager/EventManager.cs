using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Misty;

public class EventManager : MonoBehaviour
{
    public static EventManager Instance;

    private static readonly List<EventSheet> pending = new List<EventSheet>();

    private readonly Dictionary<string, ProgramFile> programs =
        new Dictionary<string, ProgramFile>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> stamps =
        new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    private readonly List<SheetInstance> sheets = new List<SheetInstance>();

    public IEventWorld World { get; private set; }
    public int ProgramCount { get { return programs.Count; } }
    public int SheetCount { get { return sheets.Count; } }

    private string folder;
    private double lastPoll;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        World = new MistyWorld();
        folder = ResolveGameFilesFolder();
    }

    void Start()
    {
        LoadAll();
        for (int i = 0; i < pending.Count; i++)
            RegisterInternal(pending[i]);
        pending.Clear();
        Debug.Log("EventManager: loaded " + programs.Count + " program(s)");
    }

    void Update()
    {
        Tick(Time.time);
        double now = Time.time;
        if (now - lastPoll >= 0.25)
        {
            lastPoll = now;
            CheckHotReload();
        }
    }

    public void Tick(double time)
    {
        for (int i = 0; i < sheets.Count; i++)
            sheets[i].Tick(time);
    }

    public static void Register(EventSheet sheet)
    {
        if (Instance == null)
        {
            pending.Add(sheet);
            return;
        }
        Instance.RegisterInternal(sheet);
    }

    public static void Unregister(EventSheet sheet)
    {
        pending.Remove(sheet);
        if (Instance != null)
            Instance.UnregisterInternal(sheet);
    }

    private void RegisterInternal(EventSheet sheet)
    {
        var inst = new SheetInstance
        {
            Actor = sheet.gameObject,
            Source = string.IsNullOrEmpty(sheet.EventFile) ? sheet.gameObject.name : sheet.EventFile,
        };
        ProgramFile program;
        if (programs.TryGetValue(inst.Source, out program))
            inst.Program = program;
        sheets.Add(inst);
    }

    private void UnregisterInternal(EventSheet sheet)
    {
        for (int i = sheets.Count - 1; i >= 0; i--)
        {
            if (sheets[i].Actor == sheet.gameObject)
                sheets.RemoveAt(i);
        }
    }

    private void LoadAll()
    {
        programs.Clear();
        stamps.Clear();
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            Debug.LogWarning("EventManager: GameFiles folder not found: " + folder);
            return;
        }
        string[] files = Directory.GetFiles(folder, "*.events");
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < files.Length; i++)
        {
            string path = files[i];
            string name = Path.GetFileNameWithoutExtension(path);
            try
            {
                var program = new EventParser().Parse(File.ReadAllText(path));
                programs[name] = program;
                stamps[name] = File.GetLastWriteTime(path);
            }
            catch (Exception e)
            {
                Debug.LogError("EventManager: " + name + ": " + e.Message);
            }
        }
        for (int i = 0; i < sheets.Count; i++)
        {
            ProgramFile program;
            if (programs.TryGetValue(sheets[i].Source, out program))
                sheets[i].Program = program;
        }
    }

    private void CheckHotReload()
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return;
        var keys = new List<string>(stamps.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            string key = keys[i];
            string path = Path.Combine(folder, key + ".events");
            DateTime write;
            try
            {
                write = File.GetLastWriteTime(path);
            }
            catch
            {
                continue;
            }
            if (write == stamps[key])
                continue;
            try
            {
                var program = new EventParser().Parse(File.ReadAllText(path));
                programs[key] = program;
                stamps[key] = write;
                for (int s = 0; s < sheets.Count; s++)
                {
                    if (string.Equals(sheets[s].Source, key, StringComparison.OrdinalIgnoreCase))
                        sheets[s].Program = program;
                }
                Debug.Log("EventManager: reloaded " + key + ".events");
            }
            catch (Exception e)
            {
                Debug.LogError("EventManager: " + key + ": " + e.Message);
            }
        }
    }

    private static string ResolveGameFilesFolder()
    {
        string rel = Path.Combine("Assets", "EventManager", "GameFiles");
        string[] bases =
        {
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory(),
            Path.GetDirectoryName(typeof(EventManager).Assembly.Location),
        };
        for (int i = 0; i < bases.Length; i++)
        {
            string found = WalkUpFor(bases[i], rel);
            if (found != null)
                return found;
        }
        return rel;
    }

    private static string WalkUpFor(string start, string rel)
    {
        string current = start;
        while (!string.IsNullOrEmpty(current))
        {
            string candidate = Path.Combine(current, rel);
            if (Directory.Exists(candidate))
                return candidate;
            DirectoryInfo parent = Directory.GetParent(current);
            if (parent == null)
                break;
            current = parent.FullName;
        }
        return null;
    }
}