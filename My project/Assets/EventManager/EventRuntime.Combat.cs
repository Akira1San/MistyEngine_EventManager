using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// The damage and target-pick half of the event language (port of Flax
/// <c>Bridge/FlaxActions/FlaxActions.Spells.cs</c> and <c>Runtime/Targeting.cs</c>, Task 38a).
///
/// <b>Words:</b>
/// <list type="bullet">
/// <item><c>damage &lt;target&gt; by &lt;n&gt; [&lt;type&gt;]</c> — one typed hit. The victim's
/// <c>&lt;Type&gt;Resist</c> takes its share, then armour → shield → health, and a
/// <c>"damage"</c> message still reaches the victim so its own effects run. That message carries
/// the hit itself (<see cref="PushSignal.CarriedDamage"/>): 0 when the victim's health already took
/// it, so a sheet that subtracts on the message — <c>Enemy.events</c> does — cannot take it twice,
/// and the hit when the victim has no health stat, so the message is where it lands.</item>
/// <item><c>damage area around &lt;spot&gt; by &lt;n&gt; [&lt;type&gt;] [for radius &lt;r&gt;]</c>
/// — every actor inside the radius takes the same hit from the caster. The caster is not spared
/// and is not destroyed.</item>
/// <item><c>aim "&lt;ability&gt;" [at a point|a unit|me] [for &lt;n&gt; seconds]</c> — arms target
/// pick mode; a left click resolves it, a right click / Escape / <c>cancel aim</c> drops it, and it
/// lapses after 8 s. The pick is read through <c>my aim x</c>, <c>my aim z</c>,
/// <c>my aim target</c> and <c>my aim is a unit</c>.</item>
/// <item><c>when my aim picks a target</c> / <c>when aim picks a target</c> — raised on the
/// caster's own sheet, carrying the ability name as <c>name</c> and the picked actor as
/// <c>other</c>.</item>
/// <item><c>when my Health is lower than &lt;n&gt;</c> — a polled downward edge on a per-unit health
/// stat (the one trigger the damage slice adds).</item>
/// </list>
///
/// <b>Units:</b> the radius default is 1.5 m (Flax's 150 cm), because this port measures the world
/// in metres.
/// </summary>
public partial class EventRuntime
{
    /// <summary>`damage area …` with no `for radius` covers this many metres around the spot.</summary>
    public const double DefaultDamageAreaRadius = 1.5;

    /// <summary>The live target-pick sessions (one per aiming caster).</summary>
    private readonly TargetingManager targeting = new TargetingManager();

    /// <summary>The target-pick table, for tests and for `my aim …` reads.</summary>
    public TargetingManager Targeting { get { return targeting; } }

    /// <summary>True when this tick's left or right click belonged to an aim, so the selection and
    /// the right-click order skip it.</summary>
    private bool aimAtePointer;

    public bool AimAtePointer { get { return aimAtePointer; } }

    /// <summary>The optional scene actor the pointer sits under while aiming, and whether it has
    /// already been looked for.</summary>
    public const string AimMarkerName = "AimMarker";
    private GameObject aimMarker;
    private bool aimMarkerMissing;
    private bool aimMarkerShown;

    /// <summary>
    /// One tick of the aim input. A left click resolves the pick, a right click or Escape cancels,
    /// and any of them is used up so the selection layer and the right-click order skip the same
    /// click (the way a minimap click is used up, 61c).
    /// </summary>
    private void TickAim(double delta)
    {
        aimAtePointer = false;
        UpdateAimMarker();
        if (targeting.Current == null)
            return;
        targeting.Tick(delta);
        TargetingSession session = targeting.Aiming;
        if (session == null)
            return;
        // Keep the reach honest while the caster walks or is pushed around.
        GameObject caster = session.Caster as GameObject;
        if (caster != null)
            targeting.MoveCaster(session.Caster, caster.transform.position.x, caster.transform.position.z);

        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
        {
            CancelAim(session.Caster);
            aimAtePointer = true;
            return;
        }
        if (!Input.GetMouseButtonDown(0))
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (!Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
            return;
        // A hit that belongs to no event sheet is bare ground, so it becomes a point pick. A
        // refused pick leaves the aim armed and lets the click keep its ordinary behaviour, as
        // Flax's bridge does; a landed pick is used up.
        GameObject picked = SheetActorOf(hit.collider.gameObject);
        if (picked != null)
        {
            if (PickAimActor(picked, picked.transform.position.x, picked.transform.position.z))
                aimAtePointer = true;
            return;
        }
        if (session.AcceptsPoint && PickAimPoint(hit.point.x, hit.point.z))
            aimAtePointer = true;
    }

    /// <summary>
    /// Shows the optional scene `AimMarker` under the pointer while an aim is armed, and hides it
    /// when the mode ends. A scene without the actor is not an error: the lookup happens once.
    /// </summary>
    private void UpdateAimMarker()
    {
        if (!targeting.IsAiming)
        {
            if (aimMarker != null && aimMarkerShown)
            {
                aimMarker.SetActive(false);
                aimMarkerShown = false;
            }
            return;
        }
        if (aimMarker == null && !aimMarkerMissing)
        {
            aimMarker = GameObject.Find(AimMarkerName);
            aimMarkerMissing = aimMarker == null;
        }
        if (aimMarker == null)
            return;
        Camera cam = Camera.main;
        Vector3 point = World.GroundPoint();
        if (cam != null)
        {
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastHit hit;
            if (Physics.Raycast(ray.origin, ray.direction, out hit, 1000f))
                point = hit.point;
        }
        aimMarker.SetActive(true);
        aimMarkerShown = true;
        aimMarker.transform.position = new Vector3(point.x, point.y + 0.02f, point.z);
    }

    /// <summary>A click landed on a unit while aiming. False when the aim refused it (wrong kind,
    /// out of reach, or the runtime's validity rule said no).</summary>
    public bool PickAimActor(object actor, double x, double z)
    {
        TargetingSession aiming = targeting.Aiming;
        if (aiming == null)
            return false;
        TargetingSession picked = targeting.TryPick(aiming.Caster, actor, x, z);
        if (picked == null)
            return false;
        RaisePush(picked.Caster, new PushSignal
        {
            Kind = TriggerKind.AimPicked,
            Name = picked.Ability,
            Other = actor,
        });
        return true;
    }

    /// <summary>A click landed on bare ground while aiming.</summary>
    public bool PickAimPoint(double x, double z)
    {
        TargetingSession aiming = targeting.Aiming;
        if (aiming == null)
            return false;
        TargetingSession picked = targeting.TryPick(aiming.Caster, x, z);
        if (picked == null)
            return false;
        RaisePush(picked.Caster, new PushSignal
        {
            Kind = TriggerKind.AimPicked,
            Name = picked.Ability,
        });
        return true;
    }

    /// <summary><c>cancel aim</c>, a right click or Escape while aiming.</summary>
    public bool CancelAim(object caster)
    {
        return targeting.Cancel(caster);
    }

    /// <summary>`aim "<ability>" ...` — arms the pick. A global sheet has no body, so it is told
    /// once instead of silently arming nothing.</summary>
    private void ExecuteAim(EventContext context, ActionSpec spec)
    {
        if (context.Me == null)
        {
            if (warnedActions.Add("aim-no-actor:" + spec.Ability))
                Debug.Log("EventRuntime: `aim \"" + spec.Ability + "\"` needs an actor — run it on the caster's own sheet.");
            return;
        }
        GameObject caster = context.Me;
        double range = OrderManager.AttackRangeOf(context);
        Func<object, bool> unitValid = delegate(object candidate)
        {
            GameObject other = candidate as GameObject;
            if (other == null)
                return false;
            if (ReferenceEquals(other, caster))
                return true;
            if (!other.activeInHierarchy)
                return false;
            // The local player cannot pick what its own fog hides (Flax's bridge rule).
            if (Fog.Enabled && !Fog.IsVisibleTo(Fog.LocalPlayer, other))
                return false;
            return Matchups.CanAttackBetween(Variables, caster, other);
        };
        targeting.Begin(caster, spec.Ability, spec.Accepts, range, spec.Duration,
            caster.transform.position.x, caster.transform.position.z, unitValid);
    }

    private void ExecuteCancelAim(EventContext context)
    {
        if (CancelAim(context.Me))
            return;
        if (warnedActions.Add("cancel-aim-none"))
            Debug.Log("EventRuntime: `cancel aim` found no armed aim to drop.");
    }

    /// <summary>`damage &lt;target&gt; by &lt;n&gt; [type]` — one typed hit on one actor.</summary>
    private void ExecuteDamage(EventContext context, ActionSpec spec)
    {
        GameObject victim = ResolveDamageVictim(context, spec.Thing);
        if (victim == null)
            return;
        double amount = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.Number;
        ApplyTypedDamage(context, victim, amount, spec.HasType ? spec.Type : "");
    }

    /// <summary>
    /// `damage area around &lt;spot&gt; by &lt;n&gt; [type] [for radius &lt;r&gt;]` — the same typed
    /// hit on every actor in the radius, the caster included. Splash never chains into bullets.
    /// </summary>
    private void ExecuteDamageArea(EventContext context, ActionSpec spec)
    {
        double amount = spec.AmountNode != null
            ? ValueEvaluator.Evaluate(spec.AmountNode, context.Resolve).AsNumber()
            : spec.Number;
        double radius = spec.RadiusNode != null
            ? ValueEvaluator.Evaluate(spec.RadiusNode, context.Resolve).AsNumber()
            : spec.HasRadius ? spec.Radius : DefaultDamageAreaRadius;
        if (radius <= 0)
            radius = DefaultDamageAreaRadius;
        if (!TryResolveAreaSpot(context, spec.Thing, out double x, out double z))
            return;

        IReadOnlyList<object> actors = World.Actors();
        for (int i = 0; i < actors.Count; i++)
        {
            GameObject other = actors[i] as GameObject;
            if (other == null || !other.activeInHierarchy)
                continue;
            // Splash never chains through a bullet clone's stamped speed.
            if (Variables.HasLocal(other, "BulletSpeed"))
                continue;
            double dx = other.transform.position.x - x;
            double dz = other.transform.position.z - z;
            if (Math.Sqrt(dx * dx + dz * dz) > radius)
                continue;
            ApplyTypedDamage(context, other, amount, spec.HasType ? spec.Type : "", false);
        }
    }

    /// <summary>
    /// One victim's typed hit: the attacker's crit/pierce/leech, then the victim's resistance and
    /// body, then the `"damage"` message so its own handlers still run.
    ///
    /// The message is marked <see cref="PushSignal.DamageApplied"/> with the number it carries.
    /// `Enemy.events` takes damage on the message (<c>add -other's damage to my hp</c>), so without
    /// the mark a `damage Enemy by 20` would take 20 off and then the attacker's own `my damage` off
    /// again. With it, that event still runs its effects and the health moves once:
    /// <list type="bullet">
    /// <item>the victim has a health stat, so the hit was already spent — the message carries 0;</item>
    /// <item>the victim has no health stat, so nothing could take the hit — the message carries the
    /// remainder (after resistance, armour and shield) and the victim's own handler takes it.</item>
    /// </list>
    internal void ApplyTypedDamage(EventContext context, object victim, double amount, string type,
        bool requireHealth = true)
    {
        if (victim == null)
            return;
        if (requireHealth && amount <= 0)
            return;
        // Block (66e): a victim whose own sheet holds `my Block` true stops the hit before
        // health moves, but only against an attacker whose sheet holds `my Attacking` true.
        // The enemy sheet sets `my Attacking` in `when anim "Attack" starts` and clears it
        // in `when anim "Attack" ends`, so a strike is only blockable while its attack play
        // runs. The `"damage"` message still arrives, marked Blocked with no carried damage,
        // and the victim's damage-message block plays blockstun instead of taking the hit.
        if (IsBlockingHit(victim, context.Me))
        {
            RaisePush(victim, new PushSignal
            {
                Kind = TriggerKind.MessageArrives,
                Name = "damage",
                Other = context.Me,
                DamageApplied = true,
                CarriedDamage = 0,
                Blocked = true,
            });
            return;
        }
        CombatHit hit = default(CombatHit);
        if (amount > 0)
        {
            hit = Combat.Apply(Variables, context.Me, victim, amount, type);
            // One floating number for the health the victim really lost (38a).
            RecordDamageNumber(victim, hit);
            // Level statistics (62f): a landed hit on an enemy feeds `accuracy`, and its death
            // counts one kill for that enemy type.
            if (hit.Result.HealthLost > 0 || hit.Result.Died)
                NoteLevelHit(victim);
            if (hit.Result.Died)
            {
                NoteLevelKill(victim);
                // A building that just lost its last health point goes, and the scene hears it (62b).
                DestroyBuildingAtDeath(victim);
            }
        }
        // A victim with no `Health` (or `MaxHealth`) cannot have taken the hit, so the message has
        // to carry it instead; otherwise the hit is already spent and the message carries nothing.
        bool spent = HealthManager.Exists(Variables, victim, HealthManager.Health) ||
                     HealthManager.Exists(Variables, victim, HealthManager.MaxHealth);
        double carried = spent ? 0 : Math.Max(0, hit.Result.Mitigated - hit.Result.AbsorbedByShield);
        RaisePush(victim, new PushSignal
        {
            Kind = TriggerKind.MessageArrives,
            Name = "damage",
            Other = context.Me,
            DamageApplied = true,
            CarriedDamage = carried,
        });
    }

    /// <summary>`my Block` and `my Attacking` (66e): a hit is blocked when the victim's sheet
    /// holds `my Block` true and the attacker's sheet holds `my Attacking` true. A sheet that
    /// never writes those variables reads false, so no existing sheet changes behaviour.</summary>
    internal bool IsBlockingHit(object victim, object attacker)
    {
        return BlockStopsHit(SheetFlag(victim, "Block"), SheetFlag(attacker, "Attacking"));
    }

    /// <summary>The pure rule behind <see cref="IsBlockingHit"/>: the victim holds the block
    /// flag and the attacker is inside an attack play.</summary>
    internal static bool BlockStopsHit(bool victimBlocking, bool attackerAttacking)
    {
        return victimBlocking && attackerAttacking;
    }

    private bool SheetFlag(object actor, string name)
    {
        // ReferenceEquals keeps the lookup off the native GameObject operators, so a
        // headless runtime can answer the same rule with plain actors.
        if (ReferenceEquals(actor, null))
            return false;
        SheetInstance sheet = null;
        for (int i = 0; i < Sheets.Count; i++)
        {
            if (ReferenceEquals(Sheets[i].Actor, actor))
            {
                sheet = Sheets[i];
                break;
            }
        }
        if (sheet == null || sheet.Variables == null || !sheet.Variables.HasLocal(actor, name))
            return false;
        return ClickSelect.ReadFlag(sheet.Variables.GetLocal(actor, name));
    }

    /// <summary>Resolves a `damage` target: an actor name, `other`, `me`, `nearest player`, or the
    /// unit an `aim` picked (`my aim target`).</summary>
    private GameObject ResolveDamageVictim(EventContext context, string target)
    {
        if (target == "my aim target" || target == "my aim" || target == "aim")
        {
            TargetingSession session = AimSessionOf(context.Me);
            if (session == null || !session.HasPick || session.PickActor == null)
            {
                if (warnedActions.Add("damage-aim-none"))
                    Debug.Log("EventRuntime: `damage my aim target` needs an `aim` pick on a unit first — click a target while aiming.");
                return null;
            }
            return session.PickActor as GameObject;
        }
        GameObject found = ResolveActor(context, target);
        if (found == null && warnedActions.Add("damage-missing:" + target))
            Debug.Log("EventRuntime: I couldn't find \"" + target + "\" to damage.");
        return found;
    }

    /// <summary>The world point `damage area` spreads from: the `aim` pick, `there`, or an actor's
    /// own position.</summary>
    private bool TryResolveAreaSpot(EventContext context, string spot, out double x, out double z)
    {
        x = 0;
        z = 0;
        if (spot == "my aim target" || spot == "my aim" || spot == "aim")
        {
            TargetingSession session = AimSessionOf(context.Me);
            if (session == null || !session.HasPick)
            {
                if (warnedActions.Add("damage-area-aim-none"))
                    Debug.Log("EventRuntime: `damage area around my aim` needs an `aim` pick first — click a target while aiming.");
                return false;
            }
            x = session.PickX;
            z = session.PickZ;
            return true;
        }
        if (string.IsNullOrEmpty(spot) || spot == "there" || spot == "Mouse" || spot == "mouse" || spot == "me")
        {
            Vector3 point = spot == "me" && context.Me != null
                ? context.Me.transform.position
                : World.GroundPoint();
            x = point.x;
            z = point.z;
            return true;
        }
        GameObject actor = ResolveActor(context, spot);
        if (actor == null)
        {
            if (warnedActions.Add("damage-area-missing:" + spot))
                Debug.Log("EventRuntime: I couldn't find \"" + spot + "\" to centre `damage area` on.");
            return false;
        }
        x = actor.transform.position.x;
        z = actor.transform.position.z;
        return true;
    }

    /// <summary>This actor's aim session, else the most recent one — what `my aim x`, `my aim z`,
    /// `my aim target` and `my aim is a unit` read.</summary>
    public TargetingSession AimSessionOf(object actor)
    {
        TargetingSession session = targeting.SessionOf(actor);
        return session != null ? session : targeting.Current;
    }

    /// <summary>
    /// `when my Health is lower than &lt;n&gt;` — a downward edge on a per-unit health stat. The
    /// first tick establishes the baseline, so loading a scene with a wounded unit does not fire
    /// it; it re-arms when the stat comes back above the threshold.
    /// </summary>
    private bool PollHealthLow(SheetInstance sheet, int eventIndex, TriggerDescriptor descriptor)
    {
        double current = HealthManager.Read(Variables, sheet.Actor, descriptor.WatchName);
        WatchState state = sheet.Watch[eventIndex];
        if (!state.HasValue)
        {
            state.LastValue = current;
            state.HasValue = true;
            return false;
        }
        double last = state.LastValue;
        state.LastValue = current;
        return last >= descriptor.Threshold && current < descriptor.Threshold;
    }
}
