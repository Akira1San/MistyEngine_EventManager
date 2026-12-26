using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Spawn and weapon verbs (section 63 step 2): `SpawnAction`, the item and bullet stamps, clone variables, and `set weapon` / `reload`. Moved unchanged from EventRuntime.cs.
/// </summary>
public partial class EventRuntime
{
    /// <summary>
    /// <c>spawn &lt;thing&gt; [at &lt;spot&gt;] [offset &lt;n&gt;]</c> (Task 38b): a bullet resolves the
    /// held weapon first, so `spawn Bullet` fires a pistol ball, six shotgun pellets or a rocket
    /// depending on what the sheet has equipped. Every clone is stamped with the weapon's numbers
    /// so the bullet's own sheet can act on them (`my BulletSpeed`, `my damage`, `my Blast`).
    /// </summary>
    private void SpawnAction(EventContext context, ActionSpec spec)
    {
        GameObject dest = ResolveActor(context, spec.To);
        if (dest == null)
        {
            if (warnedActions.Add("spawn-target:" + spec.To))
                Debug.Log("EventRuntime: spawn target not found: \"" + spec.To + "\"");
            return;
        }
        string templateName = spec.Thing;
        if (string.IsNullOrEmpty(templateName))
        {
            if (warnedActions.Add("spawn-noname"))
                Debug.Log("EventRuntime: spawn needs a thing — like \"spawn Bullet at me\"");
            return;
        }
        bool isBullet = string.Equals(templateName, "Bullet", StringComparison.OrdinalIgnoreCase);
        // One `spawn Bullet` on a player's sheet is a shot fired — the accuracy denominator (62f).
        if (isBullet)
            NoteLevelShot(context.Sheet);
        WeaponStats weapon = null;
        if (isBullet)
        {
            // The shooter's own player tech rides on the numbers (38g).
            weapon = WeaponData.Effective(context);
            if (weapon != null && !string.IsNullOrEmpty(weapon.Bullet))
                templateName = weapon.Bullet;
        }
        // A literal and a `my Reach` both arrive here: the parser writes the number straight into
        // `SpawnOffset` and keeps a value node beside it for anything read at run time.
        double offset = spec.AmountNode != null
            ? context.Evaluate(spec.AmountNode).AsNumber()
            : spec.HasSpawnOffset ? spec.SpawnOffset : 0;
        Vector3 spawnAt = dest.transform.position + dest.transform.forward * (float)offset;
        GameObject template = GameObject.Find(templateName);
        if (template == null)
        {
            if (warnedActions.Add("spawn:" + templateName))
                Debug.Log("EventRuntime: spawn template not found: \"" + templateName + "\" — the template must be a scene actor placed away from the action (spawn clones a scene actor, not a .prefab file)");
            return;
        }
        // `Multiplier` pellets per shot, fanned across `Spread` degrees around the aim. While the
        // shooter aims down sights the fan narrows by its `my AimSpread` factor (62f, FPS Phase 4).
        int pellets = weapon == null ? 1 : Math.Max(1, (int)Math.Round(weapon.Multiplier));
        double spread = weapon == null ? 0 : weapon.Spread;
        if (isBullet && Aiming(context, out double aimSpread))
            spread = AimDownSights.Spread(spread, aimSpread);
        double[] yaws = BulletMath.SpreadAngles(spread, pellets);
        Vector3 baseEuler = dest.transform.rotation.eulerAngles;
        for (int i = 0; i < pellets; i++)
        {
            GameObject clone = Misty.Object.Instantiate(template, spawnAt, dest.transform.rotation);
            if (clone == null)
                break;
            MarkSpawnedRoot(clone, templateName, SaveSpawned.KindClone);
            // A particle template is parked with Play On Awake off so it stays in the
            // scene; the clone starts its own burst here, and Stop Action Destroy
            // removes the clone when the burst ends.
            PlaySpawnedParticles(clone);
            // Every clone is marked so a template sheet can keep the parked template inert
            // (guard with `my IsClone is true`): the template runs its own sheet too.
            SetCloneVariable(context, clone, "IsClone", ValueBox.OfBoolean(true));
            if (Math.Abs(yaws[i]) > 0.0001)
                clone.transform.rotation = Quaternion.Euler(baseEuler + new Vector3(0f, (float)yaws[i], 0f));
            if (isBullet && weapon != null)
                StampBullet(context, clone, weapon, pellets > 1);
            else if (isBullet)
                SetCloneVariable(context, clone, "shooter", ValueBox.OfText(dest.name));
            else if (!string.IsNullOrEmpty(spec.Rarity))
                StampRolledItem(context, clone, templateName, spec);
            // A building with a rally point sends what spawns at it walking (13.7c-5's last half,
            // Flax `ApplyRally`). Every other spot answers null and costs one lookup.
            ApplySpawnRally(context, dest, clone);
        }
        // A shot is heard as well as seen, so enemies react to gunfire without the shooter's
        // sheet remembering a `play sound` line. One sound per shot, not one per pellet.
        if (weapon != null && !string.IsNullOrEmpty(weapon.Sound))
            EmitShotSound(weapon.Sound, spawnAt, dest, dest != null ? dest.name : null);
    }

    /// <summary>Starts every Particle System on a spawned clone (its own and its children).</summary>
    private static void PlaySpawnedParticles(GameObject root)
    {
        if (root == null)
            return;
        ParticleSystem own = root.GetComponent<ParticleSystem>();
        if (own != null)
            own.Play();
        Transform t = root.transform;
        for (int i = 0; i < t.childCount; i++)
            PlaySpawnedParticles(t.GetChild(i).gameObject);
    }

    /// <summary>
    /// `spawn Ring at me rarity "Rare" level 5` (affix slice): rolls the base with that rarity,
    /// remembers the roll on the clone and stamps the rolled stats onto it as its own `my`
    /// variables (plus `my ItemName` = the display name), so the clone's sheet — and the
    /// wearer, once equipped — reads real numbers. No rarity verb on a bullet spawn: bullets
    /// keep their weapon stamping above.
    /// </summary>
    private void StampRolledItem(EventContext context, GameObject clone, string baseName, ActionSpec spec)
    {
        double level = spec.Level > 0 ? spec.Level : 1;
        ItemRoll roll = ItemGenerator.Roll(context.Sheet.Variables, baseName, spec.Rarity, level);
        if (roll == null)
        {
            WarnOnce("spawn-rarity:" + spec.Rarity + ":" + baseName,
                "`spawn " + baseName + " ... rarity \"" + spec.Rarity + "\"` found no such rarity (known: " +
                string.Join(", ", AffixData.RarityNames(context.Sheet.Variables)) +
                ") or no item base named " + baseName + " \u2014 the clone is unrolled.");
            return;
        }
        affixes.Stamp(clone, roll);
        foreach (ItemStat stat in roll.Stats)
            SetCloneVariable(context, clone, stat.Stat, ValueBox.OfNumber(stat.Value));
        SetCloneVariable(context, clone, "ItemName", ValueBox.OfText(roll.DisplayName));
    }

    /// <summary>
    /// Copies the held weapon's projectile data onto a freshly spawned bullet, so the bullet's own
    /// sheet can act on it without looking the weapon up again: `my BulletSpeed`, `my Life`,
    /// `my damage`, `my knockback`, `my blast` and the `my Bounce` / `my Explosive` /
    /// `my Pierce` flags (Task 38b, spelled as the Flax bridge spelled them).
    /// </summary>
    private void StampBullet(EventContext context, GameObject clone, WeaponStats weapon, bool fromSpread)
    {
        SetCloneVariable(context, clone, "shooter", ValueBox.OfText(context.Me != null ? context.Me.name : ""));
        SetCloneVariable(context, clone, "BulletSpeed", ValueBox.OfNumber(weapon.Speed));
        SetCloneVariable(context, clone, "Life", ValueBox.OfNumber(weapon.Life));
        SetCloneVariable(context, clone, "TimeLeft", ValueBox.OfNumber(weapon.Life));
        // lowercase `damage` is what `other's damage` reads on the victim's sheet.
        SetCloneVariable(context, clone, "damage", ValueBox.OfNumber(weapon.Damage));
        SetCloneVariable(context, clone, "knockback", ValueBox.OfNumber(weapon.Knockback));
        SetCloneVariable(context, clone, "blast", ValueBox.OfNumber(weapon.Blast));
        SetCloneVariable(context, clone, "Bounce", ValueBox.OfBoolean(weapon.Bounce));
        SetCloneVariable(context, clone, "Explosive", ValueBox.OfBoolean(weapon.Explosive));
        SetCloneVariable(context, clone, "Pierce", ValueBox.OfBoolean(weapon.Pierce));
        // Marked so an explosion can skip its own siblings in the spread.
        SetCloneVariable(context, clone, "fromSpread", ValueBox.OfBoolean(fromSpread));
    }

    /// <summary>
    /// Writes one variable onto another actor. The port keeps one variable store per sheet, so the
    /// value goes into the clone's own store when it already has a sheet (a bullet template with an
    /// EventSheet has one the moment it is instantiated) and into the shooter's store otherwise.
    /// </summary>
    private void SetCloneVariable(EventContext context, GameObject clone, string name, ValueBox value)
    {
        if (clone == null || string.IsNullOrEmpty(name))
            return;
        SheetInstance target = SheetFor(clone);
        EventVariables variables = target != null ? target.Variables : context.Sheet.Variables;
        variables.SetLocal(clone, name, value);
    }

    /// <summary>
    /// `set weapon to "Pistol"` / `weapon "Pistol"` — records what the actor holds and drops a
    /// reload in progress, because the new gun is not the one that was reloading.
    /// </summary>
    private void ExecuteSetWeapon(EventContext context, SetWeaponNode node)
    {
        string name = context.Evaluate(node.Value).AsText();
        if (string.IsNullOrEmpty(name))
        {
            if (warnedActions.Add("setweapon-noname"))
                Debug.Log("EventRuntime: set weapon needs a name — like \"set weapon to \\\"Pistol\\\"\"");
            return;
        }
        string canonical = WeaponData.CanonicalFor(context.Sheet.Variables, name);
        if (canonical == null && warnedActions.Add("weapon:" + name))
            Debug.Log("EventRuntime: I don't know the weapon \"" + name + "\" — the built-in weapons are " +
                      WeaponData.KnownNames() +
                      ", and a new one needs its own <Weapon> <Field> variables (see WeaponData.events)");
        cooldowns.Forget(context.Me, Cooldowns.ReloadTimer);
        context.Write(new VariableValue { Owner = "my", Name = WeaponData.CurrentWeaponVariable },
            ValueBox.OfText(canonical ?? name));
    }

    /// <summary>
    /// `reload` — starts the held weapon's reload timer. The timer is what makes `reloading` true
    /// and later raises `when reload completes`.
    /// </summary>
    private void ExecuteReload(EventContext context, ReloadNode node)
    {
        // A bare `reload` reloads whatever is held; `reload Shotgun` names one.
        string weapon = string.IsNullOrEmpty(node.Weapon) && string.IsNullOrEmpty(node.WeaponVariable)
            ? context.ReadMy(WeaponData.CurrentWeaponVariable).AsText()
            : ResolveWeaponName(context, node.Weapon, node.WeaponVariable, "reload");
        double seconds = WeaponData.DefaultReload;
        if (weapon.Length > 0 && WeaponData.TryGet(context.Sheet.Variables, weapon, out WeaponStats stats))
            seconds = WeaponData.ApplyTech(stats, context.Sheet.Variables, Tech.PlayerIndexOf(context)).Reload;
        else if (warnedActions.Add("reload:" + weapon))
            Debug.Log("EventRuntime: I don't know the weapon \"" + weapon + "\", so `reload` uses " +
                      WeaponData.DefaultReload + " seconds");
        cooldowns.Start(context.Me, Cooldowns.ReloadTimer, seconds);
    }

    /// <summary>
    /// The weapon an ammo or reload line names. A blank name means `my Weapon` (whatever is held),
    /// and a sheet that has not set one gets a warning instead of silently doing nothing.
    /// </summary>
    private string ResolveWeaponName(EventContext context, string weapon, string variable, string line)
    {
        if (!string.IsNullOrEmpty(weapon))
            return weapon;
        string held = string.IsNullOrEmpty(variable)
            ? context.ReadMy(WeaponData.CurrentWeaponVariable).AsText()
            : context.ReadMy(variable).AsText();
        if (string.IsNullOrEmpty(held) && warnedActions.Add("weapon-none:" + line))
            Debug.Log("EventRuntime: `" + line + "` needs a weapon — set one first with \"set weapon to \\\"Pistol\\\"\"");
        return held ?? "";
    }
}
