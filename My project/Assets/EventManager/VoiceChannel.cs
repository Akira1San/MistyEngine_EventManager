using System;

namespace Game
{
    /// <summary>
    /// The one voice-over channel (Task 50 Part C): <c>@voice &lt;name&gt;</c> in a dialogue file
    /// starts a clip when its line begins, and there is exactly one channel, so a new clip replaces
    /// whatever was playing. A click-to-skip, <c>clear dialogue</c> or the close of the
    /// conversation cuts it. Flax-free — the bridge owns the actual audio source — so the rules are
    /// unit tested.
    /// </summary>
    public class VoiceChannel
    {
        /// <summary>The clip playing, or empty when the channel is silent.</summary>
        public string Clip = "";

        /// <summary>The actor whose sheet started that clip, so a skip or a close only cuts its own
        /// voice.</summary>
        public object Owner;

        public bool Playing => Clip.Length > 0;

        /// <summary>
        /// Starts a clip on the channel, replacing the one playing. Returns true when this is a new
        /// sound (a different clip, or the same clip for another actor) so the bridge plays it; a
        /// line whose <c>@voice</c> did not change never reaches here, which is what lets one clip
        /// carry across a node's lines.
        /// </summary>
        public bool Start(object owner, string clip)
        {
            string name = (clip ?? "").Trim();
            if (name.Length == 0)
                return Cut(owner);
            bool changed = !string.Equals(Clip, name, StringComparison.Ordinal) ||
                           !ReferenceEquals(Owner, owner);
            Clip = name;
            Owner = owner;
            return changed;
        }

        /// <summary>Cuts the channel, or leaves it alone when it is playing someone else's clip
        /// (<paramref name="owner"/> null cuts whoever is talking). True when it stopped.</summary>
        public bool Cut(object owner = null)
        {
            if (!Playing)
                return false;
            if (owner != null && !ReferenceEquals(Owner, owner))
                return false;
            Clip = "";
            Owner = null;
            return true;
        }

        /// <summary>Forgets the channel without asking who owned it (a new scene).</summary>
        public void Clear()
        {
            Clip = "";
            Owner = null;
        }
    }
}
