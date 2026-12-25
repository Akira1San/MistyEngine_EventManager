using System;
using System.Collections.Generic;
using System.IO;
using Game;
using Misty;

public class EventManager : MonoBehaviour
{
    public static EventManager Instance;

    public string SceneName = "";

    private static readonly List<EventSheet> pending = new List<EventSheet>();

    private readonly Dictionary<string, ProgramFile> programs =
        new Dictionary<string, ProgramFile>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> stamps =
        new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

    public IEventWorld World { get; private set; }
    public EventRuntime Runtime { get; private set; }
    public int ProgramCount { get { return programs.Count; } }

    /// <summary>
    /// The parsed program for one <c>.events</c> source, read the way <see cref="LoadAll"/> reads
    /// it: the cached one when the game loaded it at start, else parsed from the GameFiles folder
    /// on demand. Null when there is no such file — a save whose source this project no longer has.
    /// The save words use it to rebuild a missing sheet (62g).
    /// </summary>
    public ProgramFile TryGetProgram(string source)
    {
        if (string.IsNullOrEmpty(source))
            return null;
        ProgramFile program;
        if (programs.TryGetValue(source, out program))
            return program;
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            // No folder at all (a built exe): the copy embedded in the build by
            // GameFilesEmbedder is the same sheet.
            string embedded;
            return GameFilesEmbedded.TryGetEvent(source, out embedded) ? ParseText(source, embedded) : null;
        }
        string path = Path.Combine(folder, source + ".events");
        return File.Exists(path) ? ParseFile(path) : null;
    }
    public int SheetCount { get { return Runtime.Sheets.Count; } }

    private string folder;
    private double lastPoll;
    private double scaledTime;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(Instance.gameObject);
        }
        Instance = this;
        pending.Clear();
        DontDestroyOnLoad(gameObject);
        World = new MistyWorld();
        Runtime = new EventRuntime(World);
        Runtime.SceneName = SceneName;
        folder = ResolveGameFilesFolder();
        // Saves live at <project root>/Saves, beside Assets, so the words have a folder before
        // any sheet can ask for one (40e).
        SaveGames.ProjectFolder = ResolveProjectFolder(folder);
        Runtime.LoadDialogues(folder);
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        pending.Clear();
    }

    void Start()
    {
        LoadAll();
        for (int i = 0; i < pending.Count; i++)
            RegisterInternal(pending[i]);
        pending.Clear();
        var sheets = FindObjectsOfType<EventSheet>();
        for (int i = 0; i < sheets.Length; i++)
            RegisterInternal(sheets[i]);
        // The factory player keys (62f): read here, applied on the first tick before the scene's
        // `when game starts` blocks and the player's saved keys. The loaded program doubles as
        // the embedded fallback for a build with no GameFiles folder on disk.
        ProgramFile keyboardDefaults;
        Runtime.LoadKeyboardDefaults(folder,
            programs.TryGetValue(KeyboardDefaults.FileName, out keyboardDefaults) ? keyboardDefaults : null);
        Debug.Log("EventManager: loaded " + programs.Count + " program(s)");
    }

    void Update()
    {
        Runtime.PollKeyEdges();
        scaledTime += Time.unscaledDeltaTime * Runtime.TimeScale;
        Tick(scaledTime);
        double now = Time.time;
        if (now - lastPoll >= 0.25)
        {
            lastPoll = now;
            CheckHotReload();
        }
    }

    public void Tick(double time)
    {
        Runtime.Tick(time);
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
        for (int i = 0; i < Runtime.Sheets.Count; i++)
        {
            if (Runtime.Sheets[i].Actor == sheet.gameObject)
                return;
        }
        var inst = new SheetInstance
        {
            Actor = sheet.gameObject,
            ActorName = sheet.gameObject.name,
            Source = string.IsNullOrEmpty(sheet.EventFile) ? sheet.gameObject.name : sheet.EventFile,
            FirstPerson = sheet.FirstPerson,
            StealthAware = sheet.StealthAware,
            SecurityCamera = sheet.SecurityCamera,
            VentVolume = sheet.VentVolume,
            AlwaysActive = sheet.AlwaysActive,
            GateDistance = sheet.GateDistance,
        };
        ProgramFile program;
        if (programs.TryGetValue(inst.Source, out program))
            inst.Program = program;
        Runtime.Add(inst);
    }

    private void UnregisterInternal(EventSheet sheet)
    {
        for (int i = Runtime.Sheets.Count - 1; i >= 0; i--)
        {
            if (Runtime.Sheets[i].Actor == sheet.gameObject)
                Runtime.Remove(Runtime.Sheets[i]);
        }
    }

    private void LoadAll()
    {
        programs.Clear();
        stamps.Clear();
        // A fresh load re-reads the controllers, so a parameter authored since the last Play is
        // seen and its warnings are reported again (58c).
        declaredAnimParams = null;
        warnedAnimParams.Clear();
        // The GameFiles folder when it is there (the editor, hot reload, a folder shipped beside
        // the exe) is the whole truth — deleting a sheet there removes it. GameFilesEmbedded's
        // snapshot stands in only when there is no folder at all: a built exe finds none beside
        // it (the walk-up in ResolveGameFilesFolder is a project-layout assumption), so without
        // the embedded copies it loaded zero programs while the C#-driven mouse look kept working.
        var diskPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool folderThere = !string.IsNullOrEmpty(folder) && Directory.Exists(folder);
        if (folderThere)
        {
            foreach (string path in Directory.GetFiles(folder, "*.events"))
                diskPaths[Path.GetFileNameWithoutExtension(path)] = path;
        }
        var names = folderThere
            ? new List<string>(diskPaths.Keys)
            : new List<string>(GameFilesEmbedded.EventNames);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0)
        {
            Debug.LogWarning("EventManager: GameFiles folder not found: " + folder +
                             " (and no embedded sheets — regenerate with Tools/GameFilesEmbedder)");
            return;
        }
        if (!folderThere)
            Debug.Log("EventManager: GameFiles folder not found (" + folder + "); using the " +
                      GameFilesEmbedded.EventNames.Length + " embedded sheet(s) from the build");
        // The economy's names are data (13.7b): Resources.events is read before the other sheets
        // are parsed, so `set Supply Used to 5` and `increase Supply Max by 8` canonicalise through
        // the table the file declares — Flax loads it first for the same reason.
        ProgramFile resources = null;
        foreach (string name in names)
        {
            if (!IsResourceName(name))
                continue;
            resources = LoadSource(name, diskPaths);
            break;
        }
        ResourceManager.LoadData(resources);
        foreach (string name in names)
        {
            if (IsResourceName(name))
                continue;
            LoadSource(name, diskPaths);
        }
        // Weapon stats come from the data file too, so `spawn Bullet` already knows the
        // numbers before any actor's `me appears` runs (Task 38b).
        ProgramFile weaponData;
        WeaponData.LoadData(programs.TryGetValue("WeaponData", out weaponData) ? weaponData : null);
        // Spell rows are data for the same reason (38e): `cast` must know a spell's mana,
        // cooldown and projectile before the first key press.
        SpellData.LoadData(programs.TryGetValue(SpellData.FileName, out ProgramFile spellData) ? spellData : null);
        // The skill tree is data too (39a): `spend skill point` reads a node's cost, cap,
        // prerequisite and effect before any sheet runs.
        SkillData.LoadData(programs.TryGetValue(SkillData.FileName, out ProgramFile skillData) ? skillData : null);
        // Typed enemy stats and the attack matchups are data for the same reason: they have to
        // exist before any actor's `me appears` runs (13.7f).
        EnemyTypes.LoadData(programs.TryGetValue("EnemyTypes", out ProgramFile enemyTypes) ? enemyTypes : null);
        Matchups.LoadData(programs.TryGetValue("Matchups", out ProgramFile matchups) ? matchups : null);
        // Upgrade rows are data too (13.7d research): times, costs, the building allowed to
        // research each one and its level cap, read before any sheet runs `research`.
        Upgrades.LoadData(programs.TryGetValue("Upgrades", out ProgramFile upgrades) ? upgrades : null);
        // Item bases are data for the same reason (59a): slot/damage/armor/value and the grid
        // footprint fields exist before any sheet inspects an item.
        ItemData.LoadData(programs.TryGetValue(ItemData.FileName, out ProgramFile itemData) ? itemData : null);
        // Vendor prices are data for the same reason (Part D): buy/sell read the row (or the
        // base's Value) before any sheet trades.
        VendorData.LoadData(programs.TryGetValue(VendorData.FileName, out ProgramFile vendorData) ? vendorData : null);
        // Crafting rows are data the same way (Part E): combine reads them at load/hot reload.
        RecipeData.LoadData(programs.TryGetValue(RecipeData.FileName, out ProgramFile recipeData) ? recipeData : null);
        // Affix pool + rarities are data the same way (affix layer): rolls read them at spawn.
        AffixData.LoadData(programs.TryGetValue(AffixData.FileName, out ProgramFile affixData) ? affixData : null);
        // Weighted loot tables are data too (38f): `spawn item from "…"` reads them at load.
        Loot.LoadData(programs.TryGetValue(Loot.FileName, out ProgramFile lootData) ? lootData : null);
        for (int i = 0; i < Runtime.Sheets.Count; i++)
        {
            ProgramFile program;
            if (programs.TryGetValue(Runtime.Sheets[i].Source, out program))
                Runtime.SwapSheetProgram(Runtime.Sheets[i], program);
        }
    }

    /// <summary>Loads one named sheet from the disk map when the folder has it (stamped, so hot
    /// reload keeps working), else from the embedded snapshot; null when it fails to parse.</summary>
    private ProgramFile LoadSource(string name, Dictionary<string, string> diskPaths)
    {
        string path;
        if (diskPaths.TryGetValue(name, out path))
            return ParseFile(path);
        string embedded;
        return GameFilesEmbedded.TryGetEvent(name, out embedded) ? ParseText(name, embedded) : null;
    }

    /// <summary>Parses one <c>.events</c> file and registers it; null when it fails to parse.
    /// The failure is logged once, here, so a broken sheet never reaches the runtime.</summary>
    private ProgramFile ParseFile(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e)
        {
            Debug.LogError("EventManager: " + name + " " + e.Message);
            return null;
        }
        ProgramFile program = ParseText(name, text);
        if (program != null)
            stamps[name] = File.GetLastWriteTime(path);
        return program;
    }

    /// <summary>Parses one sheet's text and registers it under its name; null when it fails to
    /// parse. The disk and embedded loaders both end here, so a broken sheet is reported once
    /// and never reaches the runtime.</summary>
    private ProgramFile ParseText(string name, string text)
    {
        try
        {
            var program = new EventParser().Parse(text);
            programs[name] = program;
            WarnUnsetStates(name, program);
            WarnRunCycles(name, program);
            WarnUnknownAnimParams(name, program);
            return program;
        }
        catch (Exception e)
        {
            Debug.LogError("EventManager: " + ErrorLocation(name, e) + " " + e.Message);
            return null;
        }
    }

    private static bool IsResourceName(string name)
    {
        return string.Equals(name, ResourceManager.FileName, StringComparison.OrdinalIgnoreCase);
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
            stamps[key] = write;
            try
            {
                var program = new EventParser().Parse(File.ReadAllText(path));
                programs[key] = program;
                WarnUnsetStates(key, program);
                WarnRunCycles(key, program);
                WarnUnknownAnimParams(key, program);
                if (string.Equals(key, "WeaponData", StringComparison.OrdinalIgnoreCase))
                    WeaponData.LoadData(program);
                else if (string.Equals(key, SpellData.FileName, StringComparison.OrdinalIgnoreCase))
                    SpellData.LoadData(program);
                else if (string.Equals(key, SkillData.FileName, StringComparison.OrdinalIgnoreCase))
                    SkillData.LoadData(program);
                else if (string.Equals(key, "EnemyTypes", StringComparison.OrdinalIgnoreCase))
                    EnemyTypes.LoadData(program);
                else if (string.Equals(key, "Matchups", StringComparison.OrdinalIgnoreCase))
                    Matchups.LoadData(program);
                else if (string.Equals(key, ResourceManager.FileName, StringComparison.OrdinalIgnoreCase))
                    ResourceManager.LoadData(program);
                else if (string.Equals(key, ItemData.FileName, StringComparison.OrdinalIgnoreCase))
                    ItemData.LoadData(program);
                else if (string.Equals(key, VendorData.FileName, StringComparison.OrdinalIgnoreCase))
                    VendorData.LoadData(program);
                else if (string.Equals(key, RecipeData.FileName, StringComparison.OrdinalIgnoreCase))
                    RecipeData.LoadData(program);
                else if (string.Equals(key, AffixData.FileName, StringComparison.OrdinalIgnoreCase))
                    AffixData.LoadData(program);
                else if (string.Equals(key, Loot.FileName, StringComparison.OrdinalIgnoreCase))
                    Loot.LoadData(program);
                for (int s = 0; s < Runtime.Sheets.Count; s++)
                {
                    if (string.Equals(Runtime.Sheets[s].Source, key, StringComparison.OrdinalIgnoreCase))
                        Runtime.SwapSheetProgram(Runtime.Sheets[s], program);
                }
                Debug.Log("EventManager: reloaded " + key + ".events");
            }
            catch (Exception e)
            {
                Debug.LogError("EventManager: " + ErrorLocation(key, e) + " " + e.Message);
            }
        }
    }

    /// <summary>
    /// A `when state is &lt;name&gt;` or a `state &lt;name&gt;` gate naming a state the sheet never
    /// sets can never fire, because `CurrentState` starts empty and only `set state` writes it
    /// (Task 57b). One warning per unknown state, at load and again when a hot reload replaces
    /// the program.
    /// </summary>
    // 58c: the parameter names every controller under Assets/anim declares, read once per load.
    // This offline check stays project-wide (a name passes when some controller declares it);
    // the runtime additionally verifies each actor's own Animator via `Animator.parameters`.
    private static HashSet<string> declaredAnimParams;
    private static int animControllerCount;
    private static readonly HashSet<string> warnedAnimParams = new HashSet<string>();

    private static void LoadAnimControllers()
    {
        if (declaredAnimParams != null)
            return;
        declaredAnimParams = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        animControllerCount = 0;
        string root = SaveGames.ProjectFolder;
        if (string.IsNullOrEmpty(root))
            return;
        // The folder scan and the parameter scan live in one place beside the check, so the
        // runtime and SheetSweep cannot disagree about what a controller declares.
        AnimParamCheck.Controllers controllers = AnimParamCheck.LoadControllers(
            Path.Combine(root, "Assets", "anim"));
        animControllerCount = controllers.Count;
        declaredAnimParams = controllers.Parameters;
    }

    /// <summary>
    /// 58c — warn when a sheet writes or reads an animator parameter name no controller declares.
    /// The check is project-wide, because nothing at run time links a sheet to its actor's
    /// controller. When no controller declares any parameter at all (a project that has not
    /// authored one yet), one line says so instead of one warning per name: nothing could be
    /// checked, and that is worth knowing once.
    /// </summary>
    private static void WarnUnknownAnimParams(string name, ProgramFile program)
    {
        List<AnimParamCheck.Use> uses = AnimParamCheck.Uses(program);
        if (uses.Count == 0)
            return;
        LoadAnimControllers();
        if (declaredAnimParams.Count == 0)
        {
            if (warnedAnimParams.Add("no-controllers"))
                Debug.LogWarning("EventManager: 58c — no .controller under Assets/anim declares an animator parameter (" +
                                 animControllerCount + " controller(s) read), so the " + uses.Count +
                                 " parameter name(s) this sheet uses cannot be checked");
            return;
        }
        List<AnimParamCheck.Finding> findings = AnimParamCheck.Missing(program, declaredAnimParams);
        for (int i = 0; i < findings.Count; i++)
        {
            AnimParamCheck.Finding finding = findings[i];
            if (!warnedAnimParams.Add(name + ":" + finding.Name))
                continue;
            string hint = string.IsNullOrEmpty(finding.Closest)
                ? ""
                : " (did you mean \"" + finding.Closest + "\"?)";
            Debug.LogWarning("EventManager: " + name + ":" + finding.Line + " the animator parameter \"" +
                             finding.Name + "\" is in no controller under Assets/anim" + hint +
                             " — the line will warn once at play and do nothing");
        }
    }

    /// <summary>`run` cycles (round 2 §9.4), warned at load like the unset states: the runtime
    /// depth cap stops the hang, this names the loop.</summary>
    private static void WarnRunCycles(string name, ProgramFile program)
    {
        foreach (string cycle in NamedBlockAudit.Cycles(program))
            Debug.LogWarning("EventManager: " + name + " run cycle " + cycle +
                             " — blocks that run each other need an exit, or the depth cap stops them");
    }

    private static void WarnUnsetStates(string name, ProgramFile program)
    {
        List<StateCheck.Finding> findings = StateCheck.Unset(program);
        for (int i = 0; i < findings.Count; i++)
        {
            StateCheck.Finding finding = findings[i];
            string hint = string.IsNullOrEmpty(finding.Closest)
                ? ""
                : " (did you mean \"" + finding.Closest + "\"?)";
            Debug.LogWarning("EventManager: " + name + ":" + finding.Line + " the state \"" + finding.State +
                             "\" is gated on but this sheet never sets it" + hint +
                             " — a state starts empty, so that event can never run");
        }
    }

    private static string ErrorLocation(string name, Exception e)
    {
        if (e is ParseException parse)
            return name + ":" + parse.Line;
        if (e is LexException lex)
            return name + ":" + lex.Line;
        return name;
    }

    /// <summary>The project root, three levels above the GameFiles folder. Empty when it cannot
    /// be found, so the save words say "there is nowhere to keep saves" instead of throwing.</summary>
    private static string ResolveProjectFolder(string gameFilesFolder)
    {
        if (string.IsNullOrEmpty(gameFilesFolder))
            return "";
        try
        {
            string root = Path.GetFullPath(Path.Combine(gameFilesFolder, "..", "..", ".."));
            return Directory.Exists(root) ? root : "";
        }
        catch (Exception)
        {
            return "";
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