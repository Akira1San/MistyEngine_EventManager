using System.Collections.Generic;
using Game;
using Misty;

public partial class EventRuntime
{
    /// <summary>One warning per unknown spell and per missing bullet template.</summary>
    private readonly HashSet<string> warnedSpells = new HashSet<string>();

    /// <summary>
    /// Executes `cast "&lt;spell&gt;" [at &lt;thing&gt;]` (38e, Flax `FlaxActions.CastSpell`): the
    /// decision is made by <see cref="SpellCasting.Decide"/> — mana spent and timer started there —
    /// and this only carries out the verdict.
    ///
    /// An unknown spell warns once with the known names. Every refusal is silent on screen and
    /// raises `when cast fails "&lt;spell&gt;"` on the caster's own sheet. A cast plays the spell's
    /// sound, then either sends the message `"cast &lt;Spell&gt;"` (a spell with no bullet) or clones
    /// the bullet template with the spell's numbers stamped on it.
    /// </summary>
    internal void ExecuteCast(EventContext context, ActionSpec spec)
    {
        if (context.Me == null)
        {
            if (warnedSpells.Add("no-actor"))
                Debug.Log("EventRuntime: `cast` needs an actor — run it on the caster's own sheet.");
            return;
        }

        CastDecision decision = SpellCasting.Decide(context.Sheet.Variables, Timers, context.Me, spec.Thing);
        if (decision.Outcome == CastOutcome.UnknownSpell)
        {
            if (warnedSpells.Add("unknown:" + spec.Thing))
                Debug.Log("EventRuntime: I don't know the spell \"" + spec.Thing + "\" — known spells: " +
                          SpellData.KnownNames() +
                          ". A spell is its own <Spell> <Field> variables, like `set Fireball Mana to 10` in SpellData.events.");
            return;
        }
        if (!decision.Cast)
        {
            // Silent on screen: a live timer or a short purse is normal play. The sheet hears it.
            CastFeedback.RaiseFailed(this, context.Me, decision.Spell.Name);
            return;
        }

        SpellStats spell = decision.Spell;
        GameObject target = ResolveActor(context, spec.To);
        if (target == null)
            target = context.Me;

        if (!string.IsNullOrEmpty(spell.Sound))
            EmitShotSound(spell.Sound, context.Me.transform.position, context.Me, context.Me.name);

        if (string.IsNullOrEmpty(spell.Bullet))
        {
            // No projectile: the events decide what the spell does (a heal, a buff, a teleport).
            SendMessage("cast " + spell.Name, target.name, context.Me);
            return;
        }

        GameObject template = GameObject.Find(spell.Bullet);
        if (template == null)
        {
            if (warnedSpells.Add("template:" + spell.Bullet))
                Debug.Log("EventRuntime: the spell \"" + spell.Name + "\" wants the bullet template \"" +
                          spell.Bullet + "\", but no scene object has that name — place one away from the action.");
            return;
        }

        Vector3 at = target.transform.position;
        GameObject clone = Misty.Object.Instantiate(template, at, context.Me.transform.rotation);
        if (clone == null)
            return;
        MarkSpawnedRoot(clone, spell.Bullet, SaveSpawned.KindClone);
        if (target != context.Me)
        {
            Vector3 look = target.transform.position - clone.transform.position;
            if (look.sqrMagnitude > 0.0001f)
                clone.transform.rotation = Quaternion.LookRotation(look);
        }
        StampSpell(context, clone, spell);
    }

    /// <summary>
    /// Copies the spell's numbers onto a freshly spawned projectile, so its own sheet can act on
    /// them: `my BulletSpeed`, `my Life`, `my TimeLeft`, `my damage`, `my blast`, `my Element`,
    /// `my Spell` and `my shooter` (spelled as the Flax bridge spelled them).
    /// </summary>
    private void StampSpell(EventContext context, GameObject clone, SpellStats spell)
    {
        SetCloneVariable(context, clone, "shooter", ValueBox.OfText(context.Me != null ? context.Me.name : ""));
        SetCloneVariable(context, clone, "BulletSpeed", ValueBox.OfNumber(spell.Speed));
        SetCloneVariable(context, clone, "Life", ValueBox.OfNumber(spell.Life));
        SetCloneVariable(context, clone, "TimeLeft", ValueBox.OfNumber(spell.Life));
        SetCloneVariable(context, clone, "damage", ValueBox.OfNumber(spell.Damage));
        SetCloneVariable(context, clone, "blast", ValueBox.OfNumber(spell.Blast));
        SetCloneVariable(context, clone, "Element", ValueBox.OfText(spell.Element));
        SetCloneVariable(context, clone, "Spell", ValueBox.OfText(spell.Name));
    }
}
