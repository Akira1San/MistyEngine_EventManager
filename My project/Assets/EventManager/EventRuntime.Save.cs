using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The Misty half of the save system (port task 40e): the scene bridge, the actor world, the
/// engine calls a load needs, and the four words <c>save game</c>, <c>autosave</c>,
/// <c>load game</c> and <c>delete save</c>. The engine-free half (file, snapshot, actors, spawns,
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
    /// Reloads the saved level. Misty's <c>SceneManager</c> has no build-settings list and no
    /// active-scene query, so a name that is not in the build is only discovered when the loader
    /// fails; this answers true and the loader reports the miss. The refusal path is still the
    /// snapshot's, and the harness checks it with a bridge that answers false.
    /// </summary>
    public bool LoadScene(string name)
    {
        if (string.IsNullOrEmpty(name))
            return true;
        SceneManager.LoadScene(name);
        return true;
    }

    /// <summary>Puts one additive overlay (a HUD, a menu) back on top of the level.</summary>
    public void AddScene(string name)
    {
        if (!string.IsNullOrEmpty(name))
            SceneManager.LoadScene(name, LoadSceneMode.Additive);
    }

    /// <summary>
    /// The scene section for a save: the loaded level and its overlays. Misty gives no way to ask
    /// which scenes are loaded, so the level is the name the game was started with
    /// (<see cref="SceneName"/>) and the overlays are not known yet — a port gap, recorded in
    /// tasks.md 40e.
    /// </summary>
    private SaveScene SaveSceneNow()
    {
        var scene = new SaveScene { Name = SceneName ?? "" };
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
        sheet.PushQueue.Clear();
        sheet.Waiting.Clear();
        return true;
    }

    /// <summary>
    /// A saved actor whose sheet this scene cannot provide would have to be rebuilt from its
    /// source, and the programs live on <c>EventManager</c>, not on the runtime. Until a load can
    /// ask for one, the actor keeps its variables, bag and place and says so once.
    /// </summary>
    public bool RebuildSheet(object actor, string source)
    {
        if (warnedActions.Add("save-rebuild:" + source))
        {
            Debug.Log("EventRuntime: a load needs a sheet from \"" + source +
                      "\", but this build has no way to build one — the actor keeps its variables, bag and place");
        }
        return false;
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

    private void LoadGameWord(ActionSpec spec, EventContext context)
    {
        EventVariables store = context.Variables ?? SaveGlobals();
        SaveGames.Result result = SaveGames.Load(spec.Thing, store, affixes, this, SaveHooks(store));
        if (result.Outcome != SaveGames.Outcome.Loaded)
        {
            WarnSave(result.Message);
            return;
        }
        // Every sheet keeps its own copy of the globals, so a load hands the restored set to all
        // of them; otherwise the sheet that asked would be the only one that saw the run.
        ShareGlobals(store);
        RaisePushAll(new PushSignal { Kind = TriggerKind.GameLoads, Name = result.Slot });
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
            RestoreActors = records => SaveActors.Restore(store, DataWithActors(records), this, WarnSave),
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
        saved.Position = new SaveVector { X = position.x, Y = position.y, Z = position.z };
        saved.Orientation = new SaveQuaternion { X = rotation.x, Y = rotation.y, Z = rotation.z, W = rotation.w };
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
