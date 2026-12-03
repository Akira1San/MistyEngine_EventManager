using System;
using System.Collections.Generic;
using Misty;

/// <summary>One numbered choice a dialogue is showing (Task 48 Part C, MVP).</summary>
public class ChoiceOption
{
    public int Index;
    public string Text = "";
    public string Button = "";

    public string Label
    {
        get { return Index + ". " + Text; }
    }
}

/// <summary>The choices one sheet is currently showing, in the order they were written.</summary>
public class ChoiceSet
{
    public GameObject Owner;
    public readonly List<ChoiceOption> Options = new List<ChoiceOption>();
}

/// <summary>
/// The numbered choices behind <c>show choice "…"</c> (Task 48 Part C, MVP). The buttons stay
/// ordinary scene actors — an authored <c>Choice1</c> (or <c>ChoiceA</c>) with a Button — so
/// their art, font and layout are editor content. The runtime only finds the next slot by name,
/// numbers it, paints its label, and remembers which index that button stands for.
/// </summary>
public class ChoiceManager
{
    public const int MaxChoices = 9;
    public const string PickedMessage = "choice picked";
    public const string PickedVariable = "picked choice";

    private readonly List<ChoiceSet> sets = new List<ChoiceSet>();

    public ChoiceSet For(GameObject owner)
    {
        for (int i = 0; i < sets.Count; i++)
        {
            if (ReferenceEquals(sets[i].Owner, owner))
                return sets[i];
        }
        return null;
    }

    public static string SlotName(int index)
    {
        return "Choice" + index;
    }

    /// <summary>The button a scene may author for that index: the numbered spelling first, then
    /// the letter one (`Choice1`, else `ChoiceA`). Empty when neither exists.</summary>
    public static string FindButton(IEventWorld world, int index)
    {
        if (world == null || index < 1)
            return "";
        string numeric = SlotName(index);
        if (world.FindActor(numeric) != null)
            return numeric;
        if (index <= 26)
        {
            string letter = "Choice" + (char)('A' + index - 1);
            if (world.FindActor(letter) != null)
                return letter;
        }
        return "";
    }

    /// <summary>Adds the next choice to what <paramref name="owner"/> is showing. Calls made while
    /// a set is still on screen append to it; a pick removes the set, so the next line starts a
    /// fresh numbered list.</summary>
    public ChoiceOption Add(GameObject owner, IEventWorld world, string text)
    {
        ChoiceSet set = For(owner);
        if (set == null)
        {
            set = new ChoiceSet { Owner = owner };
            sets.Add(set);
        }
        if (set.Options.Count >= MaxChoices)
            return null;
        int index = set.Options.Count + 1;
        string button = FindButton(world, index);
        if (button.Length == 0)
            return null;
        var option = new ChoiceOption { Index = index, Text = text, Button = button };
        set.Options.Add(option);
        return option;
    }

    public bool TryFind(string button, out ChoiceOption option, out ChoiceSet set)
    {
        option = null;
        set = null;
        if (string.IsNullOrEmpty(button))
            return false;
        for (int s = 0; s < sets.Count; s++)
        {
            ChoiceSet candidate = sets[s];
            for (int o = 0; o < candidate.Options.Count; o++)
            {
                if (string.Equals(candidate.Options[o].Button, button, StringComparison.Ordinal))
                {
                    option = candidate.Options[o];
                    set = candidate;
                    return true;
                }
            }
        }
        return false;
    }

    public void Remove(ChoiceSet set)
    {
        if (set != null)
            sets.Remove(set);
    }

    /// <summary>Removes and returns what the owner was showing, so `clear dialogue` can hide the
    /// buttons it was using.</summary>
    public ChoiceSet Take(GameObject owner)
    {
        ChoiceSet set = For(owner);
        if (set != null)
            sets.Remove(set);
        return set;
    }

    public void Clear()
    {
        sets.Clear();
    }
}