using System;

/// <summary>
/// Fight spacing (task 66g, port of the Oni <c>Oni_AI2_Fight.c</c> idea): several attackers
/// walking to the same target do not stack on one point. Each attacker takes the next free
/// slot of a fixed ring around the target. Slot 0 is the target itself, so a single attacker
/// walks straight in; the other slots sit on a circle of the attacker's own <c>my Spacing</c>
/// metres. The ring is fixed (8 slots), so an attacker keeps its offset when another one
/// joins the fight.
///
/// Pure math with no engine types, so the headless harness checks it directly.
/// <c>EventRuntime.Fight.cs</c> assigns the slots when <c>goto &lt;actor&gt;</c> runs.
/// </summary>
public sealed class FightSpacing
{
    /// <summary>Slots on the ring: slot 0 is the target, the other seven fan out around it.</summary>
    public const int Slots = 8;

    /// <summary>Ring radius a sheet gets when it sets <c>my Spacing</c> to nothing useful.</summary>
    public const double DefaultRadius = 1.5;

    /// <summary>
    /// The ground offset of one slot around the target. Slot 0 (or a single-slot ring, or a
    /// radius of zero or less) has no offset.
    /// </summary>
    public static void SlotOffset(int slot, int slots, double radius, out double x, out double z)
    {
        x = 0;
        z = 0;
        if (slot <= 0 || slots <= 1 || radius <= 0)
            return;
        int ring = Math.Min(slot, slots - 1);
        double angle = 2.0 * Math.PI * (ring - 1) / (slots - 1);
        x = Math.Cos(angle) * radius;
        z = Math.Sin(angle) * radius;
    }

    /// <summary>True when two slots give different offsets.</summary>
    public static bool Distinct(int a, int b, double radius, int slots = Slots)
    {
        SlotOffset(a, slots, radius, out double ax, out double az);
        SlotOffset(b, slots, radius, out double bx, out double bz);
        return Math.Abs(ax - bx) > 1e-9 || Math.Abs(az - bz) > 1e-9;
    }
}
