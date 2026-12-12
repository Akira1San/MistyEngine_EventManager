using System;

/// <summary>
/// How a UI image swaps its art in Misty (port task 62g, the UI gaps of §40e's neighbour): the
/// engine's <c>Image</c> has a colour and a fill amount but <b>no sprite</b> — there is no
/// <c>Sprite</c> type, no <c>Resources</c> loader and no way to name an image asset from a sheet.
/// So the art is scene content, the way a cursor already is: an actor called
/// <c>Sprite_&lt;name&gt;</c>, child of the box the line names, hidden until its name is written.
///
/// <c>set image of PortraitBox to "innkeeper"</c> hides every <c>Sprite_*</c> child of
/// <c>PortraitBox</c> and shows <c>Sprite_innkeeper</c>; an empty name hides them all. The name
/// matches without case, so `Innkeeper` finds `Sprite_innkeeper`.
///
/// Engine-free, so the harness checks the naming rules without a scene.
/// </summary>
public static class UiSprites
{
    /// <summary>The prefix every sprite actor carries.</summary>
    public const string Prefix = "Sprite_";

    /// <summary>The actor name a sprite name means, trimmed: <c>innkeeper</c> gives
    /// <c>Sprite_innkeeper</c>. An empty sprite gives the bare prefix, which no actor should carry.</summary>
    public static string ActorNameFor(string sprite)
    {
        return Prefix + (sprite ?? "").Trim();
    }

    /// <summary>An empty or blank sprite name means "no art": every sprite child is hidden.</summary>
    public static bool IsClear(string sprite)
    {
        return string.IsNullOrWhiteSpace(sprite);
    }

    /// <summary>True when that actor name is a sprite actor, and hands back the sprite it holds.</summary>
    public static bool TrySpriteOf(string actorName, out string sprite)
    {
        sprite = "";
        if (string.IsNullOrEmpty(actorName) ||
            !actorName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            return false;
        sprite = actorName.Substring(Prefix.Length);
        return sprite.Length > 0;
    }

    /// <summary>True when a child actor carries the art of <paramref name="sprite"/>.</summary>
    public static bool Matches(string sprite, string actorName)
    {
        if (IsClear(sprite) || string.IsNullOrEmpty(actorName))
            return false;
        return string.Equals(actorName, ActorNameFor(sprite), StringComparison.OrdinalIgnoreCase);
    }
}
