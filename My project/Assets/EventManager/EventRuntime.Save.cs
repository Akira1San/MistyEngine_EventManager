using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The Misty half of the save system (port task 40e): the scene bridge, the actor world, the
/// engine calls a load needs, and the four words <c>save game</c>, <c>autosave</c>,
/// <c>load game</c> and <c>delete save</c>. A load of a named level takes two steps, because a
/// Misty scene load finishes between frames: <c>LoadGameWord</c> starts the reload and
/// <c>TickPendingLoad</c> applies the save to the fresh scene afterwards — applying it in the same
/// tick would write onto the actors the reload replaces. The engine-free half (file, snapshot, actors, spawns,
/// items, coordinator) lives in <c>SaveFile.cs</c>, <c>SaveSnapshot.cs</c>, <c>SaveActors.cs</c>,
/// <c>SaveSpawns.cs</c>, <c>SaveItems.cs</c> and <c>SaveGames.cs</c>, so the harness can run it
/// without a scene.
/// </summary>
public partial class EventRuntime : ISaveSceneBridge, ISaveActorWorld
{
    /// <summary>One sentence about a save or load that could not finish. Never throws.</summary>
    private void WarnSave(string message)
    {
        if (!string.IsNullOrEmpty(message))
            Debug.Log("EventRuntime: " + message);
    }

    // ---- the scene half (ISaveSceneBridge) ----

    /// <summary>
    /// Reloads the saved level by name, the Misty way: <c>SceneManager.LoadScene</c> resolves the
    /// name against the build settings, so there is no list to read here. A name that is not in the
    /// build is reported by the loader itself when it fails, which is why this answers true; the
    /// refusal path is still the snapshot's, and the harness checks it with a bridge that answers
    /// false.
    /// </summary>
    public bool LoadScene(string name)
    {
        if (string.IsNullOrEmpty(name))
            return true;
        SceneManager.LoadScene(name);
        SceneName = SceneNaming.AfterLoad(name, SceneName);
        return true;
    }

    // The four words do not call `LoadScene` for a named level: they start the asynchronous load
    // themselves and wait for it (see `LoadGameWord`), because a Misty load finishes between frames
    // and a synchronous call would return while the old actors were still the live ones. This method
    // stays for the snapshot's own contract and for a bridge a test drives.

    /// <summary>The additive overlays this runtime knows it put on top of the level, in load order.</summary>
    private readonly List<string> saveOverlays = new List<string>();

    /// <summary>Puts one additive overlay (a HUD, a menu) back on top of the level, and remembers
    /// it so the next save lists it.</summary>
    public void AddScene(string name)
    {
        if (string.IsNullOrEmpty(name))
            return;
        SceneManager.LoadScene(name, LoadSceneMode.Additive);
        if (!saveOverlays.Contains(name))
            saveOverlays.Add(name);
    }

    /// <summary>
    /// The scene section for a save: the loaded level and its overlays.
    ///
    /// <b>The Misty rule:</b> there is no scene query and no build-settings list, and none is needed.
    /// A Misty scene names itself — the `EventManager` actor in that scene authors its `SceneName`,
    /// which is the same field `restart scene` already reloads by. A save takes that name, so it
    /// always names the scene the game is really in; a level loaded since then — by a load's own
    /// reload, on either the synchronous or the deferred path — becomes <c>SceneName</c> itself, so
    /// the next save names the new level and `restart scene` reloads it. A scene that leaves the field empty
    /// saves no level name, and a load then keeps the level it is already in instead of reloading
    /// one — a save that names no scene is still a complete save.
    ///
    /// The overlays are the additive scenes this runtime loaded (HUDs, menus). A scene the engine
    /// opened by itself is unknown, and does not need to be known: what a load must put back is what
    /// the runtime put on top, which is exactly this list.
    /// </summary>
    private SaveScene SaveSceneNow()
    {
        string name = SceneName ?? "";
        if (string.IsNullOrEmpty(name) && warnedActions.Add("save-no-scene"))
        {
            Debug.Log("EventRuntime: this scene has no `SceneName` on its EventManager, so a save keeps no level name and a load stays in the current scene. Set the field in the Inspector, the way `restart scene` uses it.");
        }
        var scene = new SaveScene { Name = name };
        for (int i = 0; i < saveOverlays.Count; i++)
        {
            if (!scene.Additive.Contains(saveOverlays[i]))
                scene.Additive.Add(saveOverlays[i]);
        }
        return scene;
    }

    // ---- the actor half (ISaveActorWorld) ----

    /// <summary>Every real sheet as a save view. The global Game host is not an actor in the run:
    /// its globals are the save's globals section, not a sheet.</summary>
    public IEnumerable<SaveActorView> Actors()
    {
        var views = new List<SaveActorView>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Actor == null)
                continue;
            string name = string.IsNullOrEmpty(sheet.ActorName) ? sheet.Actor.name : sheet.ActorName;
            if (string.Equals(name, "Game", StringComparison.OrdinalIgnoreCase))
                continue;
            var view = new SaveActorView
            {
                Host = sheet.Actor,
                Source = sheet.Source ?? "",
                Actor = name ?? "",
                State = sheet.CurrentState ?? "",
                Vehicle = VehicleOf(sheet.Actor) != null ? NameOfActor(VehicleOf(sheet.Actor)) : "",
                Driver = IsDriving(sheet.Actor),
                SpawnedFrom = SpawnedFrom(sheet.Actor),
                Active = sheet.Actor.activeSelf,
                Transform = ReadTransform(sheet.Actor),
            };
            Inventory bag = InventoryOf(sheet.Actor);
            if (bag != null)
            {
                foreach (string thing in bag.Names())
                {
                    var entry = new SaveBagEntry { Thing = thing, Count = bag.CountOf(thing) };
                    if (bagItems.TryGetValue(sheet.Actor, out Dictionary<string, List<GameObject>> carried) &&
                        carried.TryGetValue(thing, out List<GameObject> actors))
                        foreach (GameObject actor in actors)
                            entry.Instances.Add(SaveActorName(actor));
                    view.Bag.Add(entry);
                }
            }
            views.Add(view);
        }
        return views;
    }

    public object FindActor(string name)
    {
        return string.IsNullOrEmpty(name) ? null : World.FindActor(name);
    }

    /// <summary>Writes the saved place, active flag and spawned-from mark onto the live actor.</summary>
    public void Place(object actor, SaveActor saved)
    {
        GameObject body = actor as GameObject;
        if (body == null)
            return;
        if (!string.IsNullOrEmpty(saved.SpawnedFrom))
            MarkSpawned(body, saved.SpawnedFrom);
        body.SetActive(saved.Active);
        ApplyTransform(body, saved.Transform);
    }

    /// <summary>
    /// Puts the saved state on the actor's sheet. The reload's own pushes and pending waits are
    /// dropped, so a load is a moment in the run, not a new actor arriving. The port's sheet has no
    /// player or physics field (those live in variables), so the record's two are not written here.
    /// </summary>
    public bool WriteSheet(object actor, SaveActor saved)
    {
        SheetInstance sheet = SheetForActor(actor as GameObject);
        if (sheet == null)
            return false;
        sheet.CurrentState = string.IsNullOrEmpty(saved.State) ? "default" : saved.State;
        sheet.PreviousState = "";
        sheet.StateSince = Time;
        sheet.PushQueue.Clear();
        sheet.Waiting.Clear();
        RestoreOccupancy(actor, saved.Vehicle, saved.Driver);
        return true;
    }

    /// <summary>
    /// Builds a saved actor's sheet from its <c>.events</c> source when this scene has none: the
    /// programs live on <c>EventManager</c>, so the runtime asks it for the parsed program (it parses
    /// the file on demand when the file was not loaded at start), then attaches it to the actor —
    /// either to the sheet the actor already has or to a new one. The pushes a new sheet would
    /// start are dropped by the <c>WriteSheet</c> that follows, so a rebuild is a load, not a fresh
    /// `me appears`. False and one sentence when the source is gone.
    /// </summary>
    public bool RebuildSheet(object actor, string source)
    {
        GameObject body = actor as GameObject;
        if (body == null || string.IsNullOrEmpty(source))
            return false;
        EventManager manager = EventManager.Instance;
        ProgramFile program = manager != null ? manager.TryGetProgram(source) : null;
        if (program == null)
        {
            if (warnedActions.Add("save-rebuild:" + source))
            {
                Debug.Log("EventRuntime: a load needs a sheet from \"" + source +
                          "\", but this game has no program by that name — the actor keeps its variables, bag and place");
            }
            return false;
        }
        SheetInstance sheet = SheetForActor(body);
        if (sheet == null)
        {
            sheet = new SheetInstance
            {
                Actor = body,
                ActorName = body.name,
                Source = source,
                Program = program,
            };
            Add(sheet);
        }
        else
        {
            sheet.Source = source;
            SwapSheetProgram(sheet, program);
        }
        return true;
    }

    /// <summary>The bag is replaced, not merged: what the actor carried at save time is the truth.
    /// Carried-instance tracking is replaced with it: entries name their instance actors, re-found
    /// by name and re-tracked in bag order, so a rolled item taken after the load still equips
    /// with its roll (the rolls themselves restore in `RestoreItems`, after this).</summary>
    public void ReplaceBag(object actor, List<SaveBagEntry> bag)
    {
        GameObject owner = actor as GameObject;
        Inventory inventory = InventoryOf(owner);
        if (inventory == null)
            return;
        inventory.Clear();
        if (owner != null)
            bagItems.Remove(owner);
        if (bag != null)
        {
            foreach (SaveBagEntry entry in bag)
            {
                if (entry == null || string.IsNullOrEmpty(entry.Thing))
                    continue;
                for (int i = 0; i < entry.Count; i++)
                {
                    GameObject instance = entry.Instances != null && i < entry.Instances.Count
                        ? FindActor(entry.Instances[i]) as GameObject : null;
                    // Through the seam, so the footprint grid re-derives on load exactly as it
                    // was placed live (a name-only restore left the 2-D block painting empty).
                    // refuseWhenFull false: a save must never lose items, even ones saved
                    // under the old carry-overflow rules.
                    BagAdd(owner, Variables, entry.Thing, true, instance, false);
                }
            }
        }
        inventory.FillGrid();
    }

    /// <summary>Nothing to do: the port keeps gear in per-actor variables (`EquipSlots`,
    /// `&lt;Item&gt;Slot`), and those came back with the saved variables.</summary>
    public void ReplaceEquipment(object actor, List<string> equipped)
    {
    }

    /// <summary>
    /// Puts a saved in-vehicle binding back (GTA2 §7, Part E): silent (no `enters vehicle`
    /// push), the driver flag comes from the save, and the actor takes its seat again. A
    /// missing vehicle warns once and leaves the actor on foot.
    /// </summary>
    private void RestoreOccupancy(object actor, string vehicleName, bool driver)
    {
        if (actor == null || string.IsNullOrEmpty(vehicleName))
            return;
        object vehicle = World != null ? World.FindActor(vehicleName) : null;
        if (vehicle == null)
        {
            if (warnedActions.Add("vehicle-restore:" + vehicleName))
                Debug.Log("EventRuntime: the save puts \"" + NameOfActor(actor) + "\" in vehicle \"" + vehicleName + "\", but this scene has no such actor, so it stays on foot.");
            return;
        }
        vehicleOf[actor] = vehicle;
        if (driver || !driverOf.TryGetValue(vehicle, out object existing) || existing == null)
            driverOf[vehicle] = actor;
        SeatOccupant(actor, vehicle, driver, driver ? -1 : PassengerIndex(vehicle, actor));
    }

    // ---- the four words ----

    private void SaveGameWord(ActionSpec spec, EventContext context)
    {
        EventVariables store = SaveGlobals();
        SaveGames.Result result = SaveGames.Save(spec.Thing, store, SaveSceneNow(), SaveHooks(store));
        if (result.Outcome == SaveGames.Outcome.Saved)
            RaisePushAll(new PushSignal { Kind = TriggerKind.GameSaves, Name = result.Slot });
        else
            WarnSave(result.Message);
    }

    /// <summary>A scene reload in flight, with the save it belongs to and when it started.</summary>
    private AsyncOperation pendingSceneLoad;
    private SaveData pendingLoadData;
    private string pendingLoadSlot = "";
    /// <summary>The level this pending load is bringing in, held until it is up — the deferred path
    /// never goes through <see cref="LoadScene"/>, so it must name the new level itself.</summary>
    private string pendingLoadSceneName = "";
    private double pendingLoadStart;
    private bool pendingLoadSawDone;

    /// <summary>
    /// `load game`: reads the slot, then reloads the saved level and applies the state afterwards.
    ///
    /// <b>Why two steps:</b> a Misty scene load finishes <b>between frames</b>, so
    /// `SceneManager.LoadScene` returns before the new actors exist. Applying the save in the same
    /// tick would write the state onto the objects the reload is about to replace — they would be
    /// destroyed with it and the loaded game would come up as the authored scene. So the word starts
    /// `LoadSceneAsync`, remembers the save, and <see cref="TickPendingLoad"/> applies it once the
    /// fresh scene is up. A save with no level name reloads nothing and is applied at once.
    /// </summary>
    private void LoadGameWord(ActionSpec spec, EventContext context)
    {
        if (pendingSceneLoad != null)
        {
            WarnSave("a load is already in progress, so the new one was ignored");
            return;
        }
        SaveFileResult read = SaveGames.Read(spec.Thing);
        if (!read.Loaded)
        {
            WarnSave(read.Message);
            return;
        }
        SaveData data = read.Data;
        string sceneName = data != null && data.Scene != null ? data.Scene.Name ?? "" : "";
        string slot = SaveFile.NormalizeSlot(spec.Thing);
        if (sceneName.Length == 0)
        {
            CompleteLoad(data, slot);
            return;
        }
        pendingSceneLoad = SceneManager.LoadSceneAsync(sceneName);
        pendingLoadData = data;
        pendingLoadSlot = slot;
        pendingLoadSceneName = sceneName;
        pendingLoadStart = Time;
        pendingLoadSawDone = false;
    }

    /// <summary>
    /// Waits for a pending scene reload, then applies its save. The state is applied one tick after
    /// the load reports done, so the reloaded actors have run `Awake`/`Start` and registered their
    /// sheets first. A reload that never finishes (a scene name the build does not have) is dropped
    /// after ten seconds with one sentence, and the game keeps its current scene.
    /// </summary>
    private void TickPendingLoad()
    {
        if (pendingSceneLoad == null)
            return;
        if (!pendingSceneLoad.isDone)
        {
            if (Time - pendingLoadStart > 10.0)
            {
                WarnSave("the saved scene did not finish loading in 10 seconds, so the load was dropped and the current scene kept");
                pendingSceneLoad = null;
                pendingLoadData = null;
                pendingLoadSceneName = "";
                pendingLoadSawDone = false;
            }
            return;
        }
        if (!pendingLoadSawDone)
        {
            pendingLoadSawDone = true;
            return;
        }
        SaveData data = pendingLoadData;
        string slot = pendingLoadSlot;
        string sceneName = pendingLoadSceneName;
        pendingSceneLoad = null;
        pendingLoadData = null;
        pendingLoadSceneName = "";
        pendingLoadSawDone = false;
        // The new level is up: the runtime is in it now, so `restart scene` and the next save must
        // name it, not the level the game came from. This is the deferred path's own bookkeeping —
        // it never went through `LoadScene`.
        SceneName = SceneNaming.AfterLoad(sceneName, SceneName);
        if (data != null)
            CompleteLoad(data, slot);
    }

    /// <summary>
    /// Applies a save whose scene is already in place. Every sheet keeps its own copy of the globals,
    /// so a load hands the restored set to all of them; otherwise the sheet that asked would be the
    /// only one that saw the run.
    /// </summary>
    private void CompleteLoad(SaveData data, string slot)
    {
        if (data == null)
            return;
        EventVariables store = SaveGlobals();
        bool loaded;
        try
        {
            loaded = SaveSnapshot.Load(store, affixes, data, this, SaveHooks(store), true);
        }
        catch (Exception error)
        {
            WarnSave("I could not load the save (" + error.Message + "). The game may be partway through the load.");
            return;
        }
        if (!loaded)
        {
            WarnSave("the save could not be restored, so the current game was left alone");
            return;
        }
        ShareGlobals(store);
        RaisePushAll(new PushSignal { Kind = TriggerKind.GameLoads, Name = slot });
    }

    private void DeleteSaveWord(ActionSpec spec)
    {
        SaveGames.Result result = SaveGames.Delete(spec.Thing);
        if (!result.Ok)
            WarnSave(result.Message);
    }

    // ---- the hooks SaveSnapshot asks for ----

    private SaveSnapshotHooks SaveHooks(EventVariables store)
    {
        return new SaveSnapshotHooks
        {
            Warn = WarnSave,
            CaptureActors = () => SaveActors.Capture(store, Actors()),
            CaptureSpawns = () => SaveSpawns.Capture(CaptureSpawnViews()),
            CaptureItems = () => SaveItems.Capture(affixes, SaveActorName),
            RestoreSpawns = records => SaveSpawns.Restore(DataWithSpawns(records),
                CreateSavedSpawn, FinishSavedSpawn, ParentSavedSpawn, ApplyTransformTo, ApplyActiveTo,
                FindActor, MarkSavedSpawn, WarnSave),
            RestoreActors = records =>
            {
                // A load replaces the occupancy binding with the saved one (GTA2 §7, Part E).
                vehicleOf.Clear();
                driverOf.Clear();
                wrecked.Clear();
                controlOf.Clear();
                SaveActors.Restore(store, DataWithActors(records), this, WarnSave);
            },
            RestoreItems = records => SaveItems.Restore(affixes, DataWithItems(records), FindActor, WarnSave),
        };
    }

    private static SaveData DataWithSpawns(List<SaveSpawned> records)
    {
        var data = new SaveData();
        if (records != null)
            data.Spawned.AddRange(records);
        data.EnsureSections();
        return data;
    }

    private static SaveData DataWithActors(List<SaveActor> records)
    {
        var data = new SaveData();
        if (records != null)
            data.Actors.AddRange(records);
        data.EnsureSections();
        return data;
    }

    private static SaveData DataWithItems(List<SaveItemRoll> records)
    {
        var data = new SaveData();
        if (records != null)
            data.Items.AddRange(records);
        data.EnsureSections();
        return data;
    }

    private List<SaveSpawnedView> CaptureSpawnViews()
    {
        var views = new List<SaveSpawnedView>();
        foreach (GameObject root in SpawnedRoots())
        {
            if (root == null)
                continue;
            views.Add(new SaveSpawnedView
            {
                Kind = SpawnKindOf(root),
                Source = SpawnedFrom(root),
                Name = root.name ?? "",
                Parent = ParentNameOf(root),
                Active = root.activeSelf,
                Transform = ReadTransform(root),
            });
        }
        return views;
    }

    private static string ParentNameOf(GameObject body)
    {
        Transform parent = body.transform.parent;
        return parent != null && parent.gameObject != null ? parent.gameObject.name ?? "" : "";
    }

    private string SaveActorName(object actor)
    {
        GameObject body = actor as GameObject;
        return body != null ? body.name ?? "" : "";
    }

    /// <summary>Recreates a saved prefab or clone from the template the spawn word named. The port
    /// has no prefab assets, so both kinds come from a scene object.</summary>
    private object CreateSavedSpawn(SaveSpawned record)
    {
        if (record == null || string.IsNullOrEmpty(record.Source))
            return null;
        GameObject template = GameObject.Find(record.Source);
        if (template == null)
            return null;
        return Misty.Object.Instantiate(template, template.transform.position, template.transform.rotation);
    }

    /// <summary>Names the recreated root as the save names it and marks what it came from, so a
    /// second save of the same run still knows.</summary>
    private void FinishSavedSpawn(object actor, SaveSpawned record)
    {
        GameObject body = actor as GameObject;
        if (body == null || record == null)
            return;
        body.name = record.Name;
        MarkSpawnedRoot(body, record.Source, record.Kind);
    }

    private static void ParentSavedSpawn(object child, object parent)
    {
        GameObject body = child as GameObject;
        GameObject holder = parent as GameObject;
        if (body != null && holder != null)
            body.transform.SetParent(holder.transform, true);
    }

    private static void ApplyTransformTo(object actor, SaveTransform saved)
    {
        GameObject body = actor as GameObject;
        if (body != null)
            ApplyTransform(body, saved);
    }

    private static void ApplyActiveTo(object actor, bool active)
    {
        GameObject body = actor as GameObject;
        if (body != null)
            body.SetActive(active);
    }

    private void MarkSavedSpawn(object actor, SaveSpawned record)
    {
        GameObject body = actor as GameObject;
        if (body != null && record != null)
            MarkSpawnedRoot(body, record.Source, record.Kind);
    }

    // ---- transform and global helpers ----

    private static SaveTransform ReadTransform(GameObject body)
    {
        var saved = new SaveTransform();
        if (body == null)
            return saved;
        Vector3 position = body.transform.position;
        Quaternion rotation = body.transform.rotation;
        Vector3 scale = body.transform.localScale;
        saved.Position = new SaveVector { X = position.x, Y = position.y, Z = position.z };
        saved.Orientation = new SaveQuaternion { X = rotation.x, Y = rotation.y, Z = rotation.z, W = rotation.w };
        // The scale is written too (62g): a stretched barrier or a shrunk prop came back its
        // authored size without it.
        saved.Scale = new SaveVector { X = scale.x, Y = scale.y, Z = scale.z };
        return saved;
    }

    private static void ApplyTransform(GameObject body, SaveTransform saved)
    {
        if (body == null || saved == null)
            return;
        if (saved.Position != null)
            body.transform.position = new Vector3((float)saved.Position.X, (float)saved.Position.Y, (float)saved.Position.Z);
        if (saved.Orientation != null)
            body.transform.rotation = new Quaternion(
                (float)saved.Orientation.X, (float)saved.Orientation.Y,
                (float)saved.Orientation.Z, (float)saved.Orientation.W);
        if (saved.Scale != null)
            body.transform.localScale = new Vector3(
                (float)saved.Scale.X, (float)saved.Scale.Y, (float)saved.Scale.Z);
    }

    /// <summary>Every global the run has, merged from every sheet's store. Sheets share the one
    /// runtime store since the shared-store slice, so this is a copy of that store (kept as a
    /// merge so a sheet constructed outside `Add` still contributes its globals).</summary>
    private EventVariables SaveGlobals()
    {
        var merged = new EventVariables();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet == null || sheet.Variables == null)
                continue;
            foreach (string name in new List<string>(sheet.Variables.GlobalNames))
                merged.SetGlobal(name, sheet.Variables.GetGlobal(name));
            foreach (string name in new List<string>(sheet.Variables.GlobalTableNames))
                merged.SetGlobalTable(name, sheet.Variables.CopyGlobalTable(name));
        }
        return merged;
    }

    /// <summary>Hands the restored globals to every sheet's store, replacing what each one held —
    /// a global the save never had must not survive on a sheet the load did not read through.</summary>
    private void ShareGlobals(EventVariables store)
    {
        if (store == null)
            return;
        var stores = new List<EventVariables>();
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (sheet != null && sheet.Variables != null)
                stores.Add(sheet.Variables);
        }
        SaveSnapshot.ShareGlobals(store, stores);
    }
}
