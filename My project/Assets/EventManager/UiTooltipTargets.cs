using System;
using System.Collections.Generic;

/// <summary>
/// Which UI nodes carry a tooltip's text (Flax <c>Runtime/UiTooltipTargets.cs</c>, Task 34 part D
/// follow-up). Flax showed a tooltip from the control the pointer was over and offered the event to
/// the control's container too, never to a deeper label or image — so writing the text on the
/// actor's root control alone showed nothing while the pointer was over the slot's own art. The
/// text goes on the whole subtree instead, and the node the cursor hits answers.
///
/// Engine-free so the walk can be checked without a scene; the runtime has no control tree to walk
/// yet, so this is the rule kept ready for one.
/// </summary>
public static class UiTooltipTargets
{
    /// <summary>
    /// <paramref name="root"/> and every descendant, parents before children, so a caller can stamp
    /// the same text on each. A null root has no targets.
    /// </summary>
    public static List<T> Collect<T>(T root, Func<T, IReadOnlyList<T>> children) where T : class
    {
        var found = new List<T>();
        if (root == null)
            return found;
        if (children == null)
        {
            found.Add(root);
            return found;
        }
        var stack = new Stack<T>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            T node = stack.Pop();
            if (node == null)
                continue;
            found.Add(node);
            IReadOnlyList<T> childNodes = children(node);
            if (childNodes == null)
                continue;
            // Pushed in reverse so the stack pops them in authored order.
            for (int i = childNodes.Count - 1; i >= 0; i--)
                stack.Push(childNodes[i]);
        }
        return found;
    }
}
