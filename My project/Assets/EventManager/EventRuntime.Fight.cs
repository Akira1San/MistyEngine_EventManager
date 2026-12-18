using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// Engine-side fight helpers (task 66g):
/// <list type="bullet">
/// <item><b>Fight spacing</b> — when a sheet with <c>my Spacing</c> runs
/// <c>goto &lt;actor&gt;</c>, the runtime gives it the next free slot of the ring in
/// <see cref="FightSpacing"/> around that actor and walks to the slot point instead of the
/// target's centre.</item>
/// <item><b>Contact strength</b> — <c>sees</c> reports a full contact and <c>hears</c>
/// reports half; <see cref="ContactTable"/> decays both and keeps one current target, written
/// to <c>my Contact</c> and <c>my ContactStrength</c>.</item>
/// </list>
/// </summary>
public partial class EventRuntime
{
    private sealed class FightClaim
    {
        public GameObject Actor;
        public GameObject Target;
        public int Slot;
    }

    private readonly List<FightClaim> fightClaims = new List<FightClaim>();
    private readonly ContactTable contacts = new ContactTable();

    /// <summary>Gives the walking sheet its fight slot around <paramref name="dest"/> and shifts the walk point to it.</summary>
    private void ApplyFightSlot(EventContext context, GameObject me, GameObject dest, ref Vector3 target)
    {
        if (context == null || me == null || dest == null)
            return;
        double radius = context.Read(new VariableValue { Owner = "my", Name = "Spacing" }).AsNumber();
        if (radius <= 0)
            return;
        fightClaims.RemoveAll(c => c.Actor == null || !c.Actor.activeInHierarchy);
        FightClaim claim = fightClaims.Find(c => ReferenceEquals(c.Actor, me));
        if (claim == null || !ReferenceEquals(claim.Target, dest))
        {
            if (claim != null)
                fightClaims.Remove(claim);
            int slot = 0;
            while (slot < FightSpacing.Slots - 1 && SlotTaken(dest, slot))
                slot++;
            claim = new FightClaim { Actor = me, Target = dest, Slot = slot };
            fightClaims.Add(claim);
        }
        FightSpacing.SlotOffset(claim.Slot, FightSpacing.Slots, radius, out double dx, out double dz);
        target = new Vector3(target.x + (float)dx, target.y, target.z + (float)dz);
    }

    private bool SlotTaken(GameObject dest, int slot)
    {
        for (int i = 0; i < fightClaims.Count; i++)
            if (fightClaims[i].Slot == slot && ReferenceEquals(fightClaims[i].Target, dest))
                return true;
        return false;
    }

    private void ForgetFightClaims(SheetInstance sheet)
    {
        if (sheet == null)
            return;
        fightClaims.RemoveAll(c => ReferenceEquals(c.Actor, sheet.Actor));
        contacts.Forget(sheet.Actor);
    }

    /// <summary>Ages the contact table and writes each sheet's <c>Contact</c> and <c>ContactStrength</c>.</summary>
    private void TickContacts(List<SheetInstance> snapshot, double delta)
    {
        contacts.Tick(delta);
        for (int s = 0; s < snapshot.Count; s++)
        {
            SheetInstance sheet = snapshot[s];
            if (sheet == null || sheet.Actor == null || sheet.Variables == null)
                continue;
            object target = contacts.Strongest(sheet.Actor);
            string name = target == null ? "" : target as string ?? World.NameOf(target);
            if (name.Length == 0 && !sheet.Variables.HasLocal(sheet.Actor, "Contact"))
                continue;
            double strength = target == null ? 0 : contacts.StrengthOf(sheet.Actor, target);
            sheet.Variables.SetLocal(sheet.Actor, "Contact", ValueBox.OfText(name));
            sheet.Variables.SetLocal(sheet.Actor, "ContactStrength", ValueBox.OfNumber(strength));
        }
    }
}
