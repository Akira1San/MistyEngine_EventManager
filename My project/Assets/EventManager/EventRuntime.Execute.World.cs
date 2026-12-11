using System;
using Game;
using Misty;

/// <summary>
/// World verbs (section 63 follow-up): terrain, fog, save/load, parenting, messages, sound,
/// bindings, level, music, animation, lights, scenes and tweens.
/// </summary>
public partial class EventRuntime
{
    private void ExecuteWorld(EventContext context, ActionSpec spec)
    {
        switch (spec.Verb)
        {
            case ActionVerb.MarkTerrain:
                ExecuteMarkTerrain(context, spec);
                break;
            case ActionVerb.RevealArea:
                ExecuteRevealArea(context, spec);
                break;
            case ActionVerb.HideArea:
                ExecuteHideArea(context, spec);
                break;
            case ActionVerb.SetVisibility:
                ExecuteSetVisibility(context, spec);
                break;
            case ActionVerb.SaveGame:
            case ActionVerb.Autosave:
                SaveGameWord(spec, context);
                break;
            case ActionVerb.LoadGame:
                LoadGameWord(spec, context);
                break;
            case ActionVerb.DeleteSave:
                DeleteSaveWord(spec);
                break;
            case ActionVerb.SaveCheckpoint:
            {
                // `save checkpoint` (40a, Flax `SaveCheckpoint`): the runtime cannot read a
                // transform, so the bridge takes the pose here and the engine-free half writes it
                // as four per-actor variables. The global Game sheet has no body to remember.
                if (context.Me == null || context.Sheet == null)
                {
                    if (warnedActions.Add("checkpoint:nome"))
                        Debug.Log("EventRuntime: `save checkpoint` needs to run on an actor's sheet — the global Game sheet has no body to remember.");
                    break;
                }
                Vector3 position = context.Me.transform.position;
                Quaternion rotation = context.Me.transform.rotation;
                var pose = new CheckpointPose
                {
                    X = position.x,
                    Y = position.y,
                    Z = position.z,
                    Yaw = Checkpoints.YawOf(rotation.x, rotation.y, rotation.z, rotation.w),
                };
                Checkpoints.Save(context.Sheet.Variables, context.Me, pose);
                break;
            }
            case ActionVerb.Parent:
            {
                GameObject child = ResolveActor(context, spec.Thing);
                GameObject parent = ResolveActor(context, spec.To);
                if (child == null || parent == null)
                {
                    if (warnedActions.Add("parent:" + spec.Thing + "->" + spec.To))
                        Debug.Log("EventRuntime: parent target not found: \"" + spec.Thing + "\" to \"" + spec.To + "\"");
                    break;
                }
                child.transform.parent = parent.transform;
                break;
            }
            case ActionVerb.Unparent:
            {
                GameObject child = ResolveActor(context, spec.Thing);
                if (child == null)
                {
                    if (warnedActions.Add("unparent:" + spec.Thing))
                        Debug.Log("EventRuntime: unparent target not found: \"" + spec.Thing + "\"");
                    break;
                }
                child.transform.parent = null;
                break;
            }
            case ActionVerb.SendMessage:
                // A target that names one player with no body is nobody: a private message must
                // not turn into a broadcast (13.7g).
                if (TryResolveMessageTarget(context, spec.To, out string messageTarget))
                    SendMessage(spec.Thing, messageTarget, context.Me);
                break;
            case ActionVerb.PlaySound:
            {
                GameObject target;
                if (!string.IsNullOrEmpty(spec.To))
                    target = ResolveActor(context, spec.To);
                else if (!string.IsNullOrEmpty(spec.Thing))
                {
                    target = GameObject.Find(spec.Thing);
                    if (target == null)
                        target = context.Me;
                }
                else
                    target = context.Me;
                if (target == null)
                    break;
                AudioSource source = target.GetComponent<AudioSource>();
                if (source != null)
                {
                    source.volume = soundVolume * masterVolume;
                    source.Play();
                }
                else if (warnedActions.Add("audio:" + spec.Thing))
                    Debug.Log("EventRuntime: no AudioSource on \"" + target.name + "\" for play sound \"" + spec.Thing + "\" — add a sound-bank object named after the clip with an AudioSource + clip");
                RecordSound(spec.Thing, target.transform.position);
                break;
            }
            case ActionVerb.Rebind:
                capturing = true;
                captureTarget = NormalizeBinding(spec.Thing);
                break;
            case ActionVerb.Bind:
            {
                string target = NormalizeBinding(spec.Thing);
                keyBindings[target] = (spec.To ?? "").Trim();
                if (capturing && string.Equals(captureTarget, target, StringComparison.OrdinalIgnoreCase))
                    capturing = false;
                bindingsVersion++;
                break;
            }
            case ActionVerb.SaveBindings:
            {
                var sb = new System.Text.StringBuilder();
                foreach (var kv in keyBindings)
                {
                    if (sb.Length > 0)
                        sb.Append('\n');
                    sb.Append(kv.Key).Append('=').Append(kv.Value);
                }
                PlayerPrefs.SetString("eventmanager.bindings", sb.ToString());
                PlayerPrefs.Save();
                break;
            }
            case ActionVerb.LoadBindings:
            {
                keyBindings.Clear();
                string raw = PlayerPrefs.GetString("eventmanager.bindings", "");
                foreach (string line in raw.Split('\n'))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0)
                        keyBindings[line.Substring(0, eq)] = line.Substring(eq + 1);
                }
                if (keyBindings.Count > 0)
                    bindingsVersion++;
                break;
            }
            case ActionVerb.NextLevel:
                levelCompletedVersion++;
                break;
            case ActionVerb.PlayMusic:
            case ActionVerb.LoopMusic:
            {
                string name = spec.Random ? PickRandom(spec.Thing) : spec.Thing;
                if (string.IsNullOrEmpty(name))
                {
                    if (warnedActions.Add("music-noname"))
                        Debug.Log("EventRuntime: play music needs a clip name — like \"play music \\\"theme\\\"\"");
                    break;
                }
                GameObject go = GameObject.Find(name);
                AudioSource source = go != null ? go.GetComponent<AudioSource>() : null;
                if (source == null)
                {
                    if (warnedActions.Add("music:" + name))
                        Debug.Log("EventRuntime: no AudioSource on \"" + name + "\" for play music — add a music-bank object named after the clip with an AudioSource + clip (loop)");
                    break;
                }
                if (currentMusic != null && currentMusic != source)
                    currentMusic.Stop();
                source.loop = true;
                source.volume = musicVolume * masterVolume;
                source.Play();
                currentMusic = source;
                break;
            }
            case ActionVerb.StopSound:
            {
                GameObject go = GameObject.Find(spec.Thing);
                AudioSource src = go != null ? go.GetComponent<AudioSource>() : null;
                if (src != null)
                    src.Stop();
                break;
            }
            case ActionVerb.StopMusic:
                if (currentMusic != null)
                {
                    currentMusic.Stop();
                    currentMusic = null;
                }
                musicFading = false;
                musicDucked = false;
                break;
            case ActionVerb.FadeMusic:
                if (currentMusic != null)
                {
                    musicFadeStart = currentMusic.volume;
                    musicFadeTarget = spec.HasNumber ? (float)spec.Number : 0f;
                    musicFadeDuration = (float)spec.Duration;
                    musicFadeElapsed = 0f;
                    musicFading = true;
                    musicDucked = false;
                }
                break;
            case ActionVerb.DuckMusic:
                if (currentMusic != null)
                {
                    musicDuckAmount = spec.HasNumber ? (float)spec.Number : 0f;
                    musicDuckRestoreAt = Misty.Time.time + (float)spec.Duration;
                    musicDucked = true;
                    musicFading = false;
                }
                break;
            case ActionVerb.SetVolume:
                if (spec.Thing == "music")
                {
                    musicVolume = spec.HasNumber ? (float)spec.Number : 1f;
                    musicFading = false;
                }
                else if (spec.Thing == "sound")
                    soundVolume = spec.HasNumber ? (float)spec.Number : 1f;
                else
                    masterVolume = spec.HasNumber ? (float)spec.Number : 1f;
                break;
            case ActionVerb.Explode:
            {
                // Flax `ExplodeProjectile`: the blast where this projectile stopped. The Explosion
                // actor shows it, the sound bus carries it, every sheet in the radius takes a
                // "damage" message whose sender is the projectile (so `other's damage` reads the
                // real number), and the projectile removes itself.
                if (context.Me == null)
                    break;
                GameObject me = context.Me;
                double blast = spec.AmountNode != null
                    ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
                    : spec.HasNumber ? spec.Number : context.ReadMy("blast").AsNumber();
                if (blast <= 0)
                    blast = DefaultBlast;
                Vector3 at = me.transform.position;
                GameObject template = GameObject.Find("Explosion");
                if (template != null)
                {
                    GameObject blastClone = Misty.Object.Instantiate(template, at, me.transform.rotation);
                    MarkSpawnedRoot(blastClone, "Explosion", SaveSpawned.KindClone);
                }
                EmitShotSound("explosion", at);
                for (int s = 0; s < Sheets.Count; s++)
                {
                    SheetInstance other = Sheets[s];
                    if (!Alive(other) || other.Actor == null || other.Actor == me)
                        continue;
                    // Don't chain-react through the rest of a spread or other projectiles.
                    if (context.Sheet.Variables != null &&
                        context.Sheet.Variables.HasLocal(other.Actor, "BulletSpeed"))
                        continue;
                    if (World.Distance(me, other.Actor) > blast)
                        continue;
                    other.PushQueue.Enqueue(new PushSignal
                    {
                        Kind = TriggerKind.MessageArrives,
                        Name = "damage",
                        Other = me,
                    });
                }
                Misty.Object.Destroy(me);
                spawnedRoots.Forget(me);
                break;
            }
            case ActionVerb.PlayAnimation:
            {
                GameObject target = string.IsNullOrEmpty(spec.To) ? context.Me : ResolveActor(context, spec.To);
                if (target == null)
                {
                    if (warnedActions.Add("animtarget:" + spec.To))
                        Debug.Log("EventRuntime: play anim target not found: \"" + spec.To + "\"");
                    break;
                }
                Animator animator = target.GetComponent<Animator>();
                if (animator != null)
                {
                    animator.Play(spec.Thing, -1, 0f);
                    Debug.Log("EventRuntime: play anim \"" + spec.Thing + "\" on " + target.name);
                    // Follow the play so `when anim "<name>" ends` / `reaches <n>%` / `hits` can
                    // answer it, and raise the `starts` edge. A new play of the same name replaces
                    // the old one, so the triggers track the latest clip (Flax's per-actor poll).
                    SheetInstance playSheet = context.Sheet;
                    if (playSheet != null)
                    {
                        for (int p = playSheet.AnimPlays.Count - 1; p >= 0; p--)
                        {
                            if (string.Equals(playSheet.AnimPlays[p].Name, spec.Thing, System.StringComparison.OrdinalIgnoreCase))
                                playSheet.AnimPlays.RemoveAt(p);
                        }
                        playSheet.AnimPlays.Add(new AnimPlayState
                        {
                            Name = spec.Thing,
                            // Misty's Animator cannot report a clip's length, so the sheet's
                            // `length <s>` qualifier is the only source (0 = unknown).
                            Length = spec.HasLength ? spec.Length : 0,
                            Marker = spec.Marker ?? "",
                            MarkerPercent = spec.HasMarker ? spec.MarkerPercent : -1,
                        });
                        playSheet.PushQueue.Enqueue(new PushSignal
                        {
                            Kind = TriggerKind.AnimStarts,
                            Name = spec.Thing,
                            Other = target,
                        });
                    }
                }
                else if (warnedActions.Add("anim:" + spec.Thing))
                    Debug.Log("EventRuntime: no Animator on \"" + target.name + "\" for play anim \"" + spec.Thing + "\" — add an Animator with that state");
                break;
            }
            case ActionVerb.PlayParticle:
            {
                ParticleSystem ps = FindParticle(context, spec.Thing);
                if (ps != null)
                    ps.Play();
                else if (warnedActions.Add("particle:" + spec.Thing))
                    Debug.Log("EventRuntime: no ParticleSystem for play particle \"" + spec.Thing + "\" — add a ParticleSystem named \"" + spec.Thing + "\" under this actor (or a scene actor of that name)");
                break;
            }
            case ActionVerb.StopParticle:
            {
                ParticleSystem ps = FindParticle(context, spec.Thing);
                if (ps != null)
                    ps.Stop();
                else if (warnedActions.Add("particle-stop:" + spec.Thing))
                    Debug.Log("EventRuntime: no ParticleSystem for stop particle \"" + spec.Thing + "\"");
                break;
            }
            case ActionVerb.SetLightIntensity:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-intensity"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light intensity — add a Light on this actor or a child");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("light-intensity-non"))
                        Debug.Log("EventRuntime: set light intensity needs a number — like \"set light intensity to 2\"");
                    break;
                }
                light.intensity = (float)spec.Number;
                break;
            }
            case ActionVerb.SetLightRange:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-range"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light range");
                    break;
                }
                if (!spec.HasNumber)
                {
                    if (warnedActions.Add("light-range-non"))
                        Debug.Log("EventRuntime: set light range needs a number — like \"set light range to 10\"");
                    break;
                }
                light.range = (float)spec.Number;
                break;
            }
            case ActionVerb.SetLightColor:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-color"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for set light color");
                    break;
                }
                if (!TryParseColor(spec.Thing, out Color parsed))
                {
                    if (warnedActions.Add("light-color-parse:" + spec.Thing))
                        Debug.Log("EventRuntime: couldn't parse \"" + spec.Thing + "\" as a light color — use \"r g b\" or \"r g b a\" with 0-1 floats");
                    break;
                }
                light.color = parsed;
                break;
            }
            case ActionVerb.EnableLight:
            case ActionVerb.DisableLight:
            case ActionVerb.ToggleLight:
            {
                Light light = FindLight(context.Me);
                if (light == null)
                {
                    if (warnedActions.Add("light-toggle"))
                        Debug.Log("EventRuntime: no Light on \"" + (context.Me != null ? context.Me.name : "?") + "\" for " + spec.Verb.ToString().ToLowerInvariant());
                    break;
                }
                if (spec.Verb == ActionVerb.EnableLight)
                    light.enabled = true;
                else if (spec.Verb == ActionVerb.DisableLight)
                    light.enabled = false;
                else
                    light.enabled = !light.enabled;
                break;
            }
            case ActionVerb.LoadScene:
                SceneManager.LoadScene(spec.Thing);
                break;
            case ActionVerb.RestartScene:
                if (string.IsNullOrEmpty(SceneName))
                {
                    if (warnedActions.Add("restart-noname"))
                        Debug.Log("EventRuntime: restart scene needs EventManager.SceneName set in the Inspector");
                }
                else
                    SceneManager.LoadScene(SceneName);
                break;
            case ActionVerb.Quit:
                Misty.Application.Quit();
                break;
            case ActionVerb.SpawnScene:
            case ActionVerb.AddScene:
                if (!string.IsNullOrEmpty(spec.Thing))
                {
                    // A loaded scene keeps its authored layout: Misty's SceneManager hands back no
                    // scene object, so there is nothing here to slide along a forward axis.
                    if (spec.HasSpawnOffset && spec.AmountNode == null && spec.SpawnOffset != 0 &&
                        warnedActions.Add("spawnscene-offset:" + spec.Thing))
                        Debug.Log("EventRuntime: `spawn scene` loads a scene where it was authored — an `offset` has no single body to move, so it is ignored");
                    SceneManager.LoadScene(spec.Thing, LoadSceneMode.Additive);
                }
                else if (warnedActions.Add("spawnscene-noname"))
                    Debug.Log("EventRuntime: spawn/add scene needs a name — like \"add scene \\\"HUD\\\"\"");
                break;
            case ActionVerb.UnloadScene:
                if (!string.IsNullOrEmpty(spec.Thing))
                    SceneManager.UnloadSceneAsync(spec.Thing);
                else if (warnedActions.Add("unloadscene-noname"))
                    Debug.Log("EventRuntime: unload scene needs a name — like \"unload scene \\\"HUD\\\"\"");
                break;
            case ActionVerb.Animate:
            {
                GameObject go = ResolveActor(context, spec.Thing);
                if (go == null)
                {
                    if (warnedActions.Add("animate:" + spec.Thing))
                        Debug.Log("EventRuntime: animate target not found: \"" + spec.Thing + "\"");
                    break;
                }
                if (!spec.HasNumber || spec.Duration <= 0)
                {
                    if (warnedActions.Add("animate-non"))
                        Debug.Log("EventRuntime: animate needs a value and a positive time — like \"animate Door rotate y 90 over 1\"");
                    break;
                }
                for (int i = animStates.Count - 1; i >= 0; i--)
                    if (ReferenceEquals(animStates[i].Subject, go))
                        animStates.RemoveAt(i);
                animStates.Add(new AnimState
                {
                    Subject = go,
                    Rotate = string.Equals(spec.To, "rotate", System.StringComparison.OrdinalIgnoreCase),
                    Axis = string.IsNullOrEmpty(spec.Dir) ? "y" : spec.Dir.ToLowerInvariant(),
                    Value = spec.Number,
                    Duration = spec.Duration,
                    Easing = string.IsNullOrEmpty(spec.Easing) ? "linear" : spec.Easing,
                    StartPos = go.transform.position,
                    Elapsed = 0.0,
                    PrevEased = 0.0,
                });
                break;
            }
            case ActionVerb.Tween:
                StartTween(context, spec);
                break;
            default:
                break;
        }
    }
}
