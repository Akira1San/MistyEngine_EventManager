using System;

namespace Game
{
    /// <summary>
    /// The rules behind the drawn cursor (62f port of Flax <c>Bridge/CursorView.cs</c> and
    /// <c>Bridge/CursorCatalog.cs</c>, Task 48 Parts B and C).
    ///
    /// An operating system has one static pointer, so an animated cursor has to be drawn by the
    /// game. This engine has no canvas and no custom cursor image — <c>Cursor</c> exposes only
    /// <c>visible</c> and <c>lockState</c> — so a cursor's art is scene content: an actor named
    /// <c>Cursor_&lt;Name&gt;</c>, with one child actor per frame in child order. Nothing here
    /// touches an engine type; the drawing half is <c>EventRuntime.CursorArt.cs</c>.
    ///
    /// Which cursor is right is not decided here either: the runtime already resolves it and
    /// mirrors it in the <c>cursor</c> global (<c>push cursor</c>, <c>pop cursor</c>,
    /// <c>hide cursor</c>), and this file only turns that name into art.
    /// </summary>
    public static class CursorArt
    {
        /// <summary>Prefix of the scene actor that draws one cursor (<c>Cursor_Attack</c>).</summary>
        public const string ActorPrefix = "Cursor_";

        /// <summary>The name the runtime reports while `hide cursor` is on: no art, no pointer.</summary>
        public const string HiddenName = "hidden";

        /// <summary>The frames a second an authored cursor falls back to when it names none.</summary>
        public const double DefaultFps = 12.0;

        /// <summary>The actor that draws one cursor, or "" for a name that has no art.</summary>
        public static string ActorName(string cursorName)
        {
            if (string.IsNullOrWhiteSpace(cursorName))
                return "";
            string name = cursorName.Trim();
            if (string.Equals(name, HiddenName, StringComparison.OrdinalIgnoreCase))
                return "";
            return ActorPrefix + name;
        }

        /// <summary>True while that cursor name asks for art to be drawn.</summary>
        public static bool IsDrawable(string cursorName)
        {
            return ActorName(cursorName).Length > 0;
        }

        /// <summary>
        /// The frame shown at <paramref name="time"/>: the frames run in a loop at
        /// <paramref name="fps"/>, so a still cursor (one frame, or a zero/negative fps) always
        /// shows frame 0. -1 means there is no art to show. A time before zero cannot happen from
        /// the clock, but it is wrapped anyway so a test or a paused scene cannot index out.
        /// </summary>
        public static int FrameIndexAt(double fps, int frames, double time)
        {
            if (frames <= 0)
                return -1;
            if (frames == 1 || fps <= 0.0)
                return 0;
            double step = Math.Floor(time * fps);
            long index = (long)step % frames;
            if (index < 0)
                index += frames;
            return (int)index;
        }

        /// <summary>
        /// The hotspot a sheet wrote, in pixels: <c>4, 4</c> (Flax's shape), or two numbers
        /// separated by a space. A single number is a square hotspot. Nothing readable reads as
        /// no hotspot, so a typo cannot move the art off the pointer.
        /// </summary>
        public static bool TryHotspot(string text, out double x, out double y)
        {
            x = 0;
            y = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string[] parts = text.Replace(",", " ").Split(new[] { ' ', '\t' },
                StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Length > 2)
                return false;
            if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double first))
                return false;
            double second = first;
            if (parts.Length == 2 && !double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out second))
                return false;
            x = first;
            y = second;
            return true;
        }

        /// <summary>
        /// The OS cursor type a sheet asked for, or "" when the word is not one of the six.
        /// Flax could set these on the platform pointer; this engine's <c>Cursor</c> has no type
        /// at all, so the answer exists only so the runtime can say once that scene art is the
        /// route (the same rule `set image` follows without a sprite type).
        /// </summary>
        public static string FallbackName(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "";
            string word = text.Trim().ToLowerInvariant();
            switch (word)
            {
                case "default":
                case "hand":
                case "cross":
                case "no":
                case "hidden":
                case "image":
                    return word;
                default:
                    return "";
            }
        }

        /// <summary>
        /// Where the frame goes from the point under the pointer, in metres along the camera's
        /// right and up axes. The hotspot is measured from the frame's top-left corner, downward,
        /// so it pulls the art left by its X and up the screen by its Y — which is <b>up</b> in
        /// this engine's mouse space, where Y grows upward (Flax's Y grew down, which is why the
        /// source subtracted both).
        /// </summary>
        public static void Offset(double hotspotX, double hotspotY, double worldPerPixel,
            out double right, out double up)
        {
            double scale = worldPerPixel > 0.0 ? worldPerPixel : 0.0;
            right = -hotspotX * scale;
            up = hotspotY * scale;
        }
    }
}
