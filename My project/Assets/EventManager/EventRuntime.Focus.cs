using System;
using System.Collections.Generic;
using Game;
using Misty;

/// <summary>
/// `navigate up/down/left/right` (Task 32a-3): one focus step through the focusable controls in
/// the scene. The rule itself is the engine-free <see cref="FocusNavigation"/> (ported from Flax);
/// this half builds the screen boxes and applies the choice through the same path `focus` uses.
///
/// Differences from Flax, stated where they change behaviour:
///
/// - **No frame poll.** Flax moved focus on the arrow keys and the D-pad every frame. Misty has no
///   action map to poll, so the step belongs to a sheet: `when Up is pressed` → `navigate up`.
/// - **Box from the transform, not a control rect.** A Misty UI control is an ordinary actor with
///   no layout rectangle, so the box is the actor's projected centre plus its half scale in metres
///   projected along the camera's right and up axes. Two controls whose scripts are attached to
///   differently sized actors therefore rank by their sizes, which is the honest reading available.
/// - **What is focusable.** An active actor (or a child of one) carrying an Input Field, Button or
///   Slider, the same three controls `focus` can hand the engine's selection to. Flax's
///   `AutoFocus` opt-in has no counterpart; pointing at one of the three is the rule here.
/// </summary>
public partial class EventRuntime
{
    /// <summary>
    /// `navigate &lt;direction&gt;`: moves the focus to the nearest focusable control that way.
    /// Returns false only when the direction word is not a direction or the scene has nothing
    /// focusable; a step with nothing in that direction is a used press, as in Flax.
    /// </summary>
    internal bool NavigateUiFocus(string directionWord)
    {
        FocusDirection? direction = FocusNavigation.ParseDirection(directionWord);
        if (!direction.HasValue)
            return false;
        Camera camera = Camera.main;
        if (camera == null)
        {
            if (warnedActions.Add("navigate-camera"))
                Debug.Log("EventRuntime: navigate needs a camera tagged MainCamera to place the controls on the screen");
            return false;
        }
        List<FocusCandidate> candidates = FocusCandidates(camera);
        if (candidates.Count == 0)
        {
            if (warnedActions.Add("navigate-nothing"))
                Debug.Log("EventRuntime: navigate needs a Button, Slider or Input Field in the scene — none is active");
            return false;
        }

        FocusCandidate current = null;
        if (Focus.Focused.Length > 0)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                if (string.Equals(candidates[i].Name, Focus.Focused, StringComparison.OrdinalIgnoreCase))
                {
                    current = candidates[i];
                    break;
                }
            }
        }

        FocusCandidate next = FocusNavigation.Choose(candidates, current, direction.Value);
        if (next == null && current == null)
            next = FocusNavigation.First(candidates);
        if (next == null)
            return true; // Nothing that way: the press is used, and the focus stays.
        FocusActor(next.Subject as GameObject, true);
        return true;
    }

    /// <summary>
    /// Every active actor whose control the engine can select, as a screen box. A control behind
    /// the camera is skipped, because its projected point has no useful place on the screen.
    /// </summary>
    private List<FocusCandidate> FocusCandidates(Camera camera)
    {
        var candidates = new List<FocusCandidate>();
        Transform view = camera.transform;
        IReadOnlyList<object> actors = World.Actors();
        for (int i = 0; i < actors.Count; i++)
        {
            GameObject go = actors[i] as GameObject;
            if (go == null || !go.activeInHierarchy || SelectableOn(go) == null)
                continue;
            Vector3 position = go.transform.position;
            Vector3 center = camera.WorldToScreenPoint(position);
            if (center.z <= 0)
                continue;
            Vector3 scale = go.transform.localScale;
            Vector3 rightEdge = camera.WorldToScreenPoint(position + view.right * (Math.Abs(scale.x) * 0.5f));
            Vector3 topEdge = camera.WorldToScreenPoint(position + view.up * (Math.Abs(scale.y) * 0.5f));
            candidates.Add(new FocusCandidate
            {
                Subject = go,
                Name = go.name,
                CenterX = center.x,
                CenterY = center.y,
                HalfWidth = Math.Abs(rightEdge.x - center.x),
                HalfHeight = Math.Abs(topEdge.y - center.y),
            });
        }
        return candidates;
    }
}
