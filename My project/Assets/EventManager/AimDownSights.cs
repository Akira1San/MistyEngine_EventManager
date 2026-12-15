using System;

namespace Game
{
    /// <summary>
    /// The rules behind aim down sights (Flax <c>Task_FPS</c> Phase 4, which Flax never built;
    /// this port adds it). A sheet writes <c>aim down sights</c> while the button is held and
    /// <c>stop aiming</c> when it comes up: the actor's <c>my Aiming</c> flag rises, the eye's
    /// field of view narrows by <c>my AimZoom</c> (a factor of the hip view, 0.75 by default) and
    /// every bullet the actor spawns while aiming fans out by <c>my AimSpread</c> (a factor of the
    /// weapon's own spread, 0.5 by default).
    ///
    /// Pure numbers, so the harness checks them without a camera: the runtime half is
    /// <c>EventRuntime.Aim.cs</c>, which applies the field of view, and <c>SpawnAction</c>, which
    /// reads the spread factor when it fans the pellets.
    /// </summary>
    public static class AimDownSights
    {
        /// <summary>The sheet's own aim flag; `my Aiming is true` reads it.</summary>
        public const string AimingVariable = "Aiming";
        /// <summary>How much of the hip field of view an aim keeps, 0.05..1 (0.75 = a quarter narrower).</summary>
        public const string ZoomVariable = "AimZoom";
        /// <summary>How much of the weapon's spread an aim keeps, 0..1 (0.5 = half the fan).</summary>
        public const string SpreadVariable = "AimSpread";

        /// <summary>The zoom factor a sheet gets when it never wrote `my AimZoom`: 75% of the view.</summary>
        public const double DefaultZoom = 0.75;

        /// <summary>The spread factor a sheet gets when it never wrote `my AimSpread`: half the fan.</summary>
        public const double DefaultSpread = 0.5;

        /// <summary>Narrowest zoom factor allowed, so a written zero cannot pinch the view shut.</summary>
        public const double MinZoom = 0.05;

        /// <summary>
        /// The aimed field of view: the hip field of view times the zoom factor. A zoom that is
        /// zero or negative means "no setting written", so the default 0.75 is used; anything
        /// above 1 is clamped to 1 (an aim never widens the view), and the narrow floor is
        /// <see cref="MinZoom"/>. A hip view of zero or less stays zero.
        /// </summary>
        public static double FieldOfView(double hip, double zoom)
        {
            if (hip <= 0.0)
                return 0.0;
            double factor = zoom > 0.0 ? zoom : DefaultZoom;
            factor = Clamp(factor, MinZoom, 1.0);
            return hip * factor;
        }

        /// <summary>
        /// A weapon's spread while aiming: its own spread times the factor, clamped to 0..1. A
        /// zero factor means a perfectly tight shot; a negative one reads as zero. A spread of
        /// zero or less stays zero, because there is no fan to narrow.
        /// </summary>
        public static double Spread(double spread, double factor)
        {
            if (spread <= 0.0)
                return 0.0;
            double scale = Clamp(factor, 0.0, 1.0);
            return spread * scale;
        }

        private static double Clamp(double value, double low, double high)
        {
            if (value < low)
                return low;
            if (value > high)
                return high;
            return value;
        }
    }
}
