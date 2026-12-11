using System.Collections.Generic;

/// <summary>
/// The down state behind `&lt;thing&gt; is pressed` / `&lt;thing&gt; is released` (62c). Misty's
/// Button exposes only <c>onClick</c> — a completed click, with no press begin — so a press cannot
/// be held. One click marks the button down for the frame it arrived in: `is pressed` answers that
/// frame, and `is released` answers the frame after, which is the same one-frame edge the
/// `when &lt;thing&gt; is pressed` / `is released` triggers raise.
///
/// The map is keyed by the button itself and remembers the frame of its last click, so no per-frame
/// clearing pass is needed. A button clicked once holds one entry for the rest of the session.
/// </summary>
public sealed class ButtonPressState
{
    private readonly Dictionary<object, int> _downFrame = new Dictionary<object, int>();

    /// <summary>Record that this button was clicked in <paramref name="frame"/>.</summary>
    public void MarkDown(object button, int frame)
    {
        if (button == null)
            return;
        _downFrame[button] = frame;
    }

    /// <summary>True on the frame of the click.</summary>
    public bool IsPressed(object button, int frame)
    {
        return button != null &&
               _downFrame.TryGetValue(button, out int down) &&
               down == frame;
    }

    /// <summary>True on the frame after the click — the release edge.</summary>
    public bool IsReleased(object button, int frame)
    {
        return button != null &&
               _downFrame.TryGetValue(button, out int down) &&
               down == frame - 1;
    }

    /// <summary>Forget every button — used when the session's sheets are rebuilt.</summary>
    public void Clear()
    {
        _downFrame.Clear();
    }
}
