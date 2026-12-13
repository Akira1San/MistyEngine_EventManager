using System;

namespace Game
{
    /// <summary>
    /// The logical UI focus (Task 32a-2). Misty's Event System can select a Button, Slider or
    /// Input Field, and that selection is a real focus; it cannot focus anything else, and nothing
    /// reports which control is focused. So `focus &lt;thing&gt;` remembers the actor here, and every
    /// focus read (`when &lt;thing&gt; is focused`, `&lt;thing&gt; is focused`) answers this name or the
    /// engine's selection.
    ///
    /// The engine stays the owner when it has one: <see cref="SelectionMoved"/> clears this name
    /// as soon as the selection lands on another actor, so a click on a second control cannot leave
    /// two controls focused. An empty selection (a control the engine cannot select) keeps the
    /// logical focus, which is the whole reason the model exists.
    /// </summary>
    public sealed class UiFocus
    {
        /// <summary>The actor `focus &lt;thing&gt;` named, or empty when nothing is logically
        /// focused.</summary>
        public string Focused = "";

        /// <summary>
        /// The engine's selection at the moment the focus was taken (a control name, or empty).
        /// A selection that was already there before `focus` ran is not a reason to lose the
        /// focus — only a selection that moves to another actor afterwards is. Without this the
        /// very next tick would clear a logical focus set while some other control was selected.
        /// </summary>
        public string SelectionWhenFocused = "";

        /// <summary>True when `focus` named this actor.</summary>
        public bool IsFocused(string name)
        {
            if (string.IsNullOrEmpty(name) || Focused.Length == 0)
                return false;
            return string.Equals(Focused, name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>`focus &lt;thing&gt;`: makes the actor the logical focus. Returns whether the
        /// focus really moved, so a caller can raise an edge only once. `selection` is the
        /// engine's current selection, which a later tick compares against.</summary>
        public bool Focus(string name, string selection = "")
        {
            if (string.IsNullOrEmpty(name))
                return false;
            bool changed = !IsFocused(name);
            Focused = name;
            SelectionWhenFocused = selection ?? "";
            return changed;
        }

        /// <summary>`unfocus &lt;thing&gt;`: clears the focus only when the actor is the one that
        /// holds it, so unfocusing a control that never had it cannot steal the focus from
        /// another. Returns whether anything changed.</summary>
        public bool Unfocus(string name)
        {
            if (!IsFocused(name))
                return false;
            Focused = "";
            SelectionWhenFocused = "";
            return true;
        }

        /// <summary>
        /// The engine's selection landed on `selectedActor` (an empty name means nothing is
        /// selected). A selection on another actor drops this model's focus, because the engine
        /// now owns it; an empty selection leaves the logical focus alone.
        /// </summary>
        public bool SelectionMoved(string selectedActor)
        {
            if (Focused.Length == 0 || string.IsNullOrEmpty(selectedActor))
                return false;
            if (IsFocused(selectedActor))
                return false;
            // The selection is the one that was already there when `focus` ran: the sheet asked
            // for a logical focus on a control the engine cannot select, and the old selection
            // must not undo it on the next tick.
            if (SelectionWhenFocused.Length > 0 &&
                string.Equals(selectedActor, SelectionWhenFocused, StringComparison.OrdinalIgnoreCase))
                return false;
            Focused = "";
            SelectionWhenFocused = "";
            return true;
        }

        /// <summary>Forgets the focus (a scene change, or an actor that is gone).</summary>
        public void Clear()
        {
            Focused = "";
            SelectionWhenFocused = "";
        }
    }
}
