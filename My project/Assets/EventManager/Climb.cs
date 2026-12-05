using System;

namespace Game
{
    /// <summary>
    /// The pure half of <c>climb</c> (Flax <c>PhysicsMovement.ClimbStep</c> / <c>ClimbFinished</c>),
    /// in metres because this engine is metric: Flax's 150 cm/s ladder pace is 1.5 m/s and its 400 cm
    /// default ladder is 4 m.
    ///
    /// A climb owns the body's height while it lasts. The bridge pins the climber's X/Z to the ladder
    /// actor every tick and drives Y with <see cref="Step"/>, clamped to the ladder's span; reaching
    /// the end it was travelling toward ends the climb (<see cref="Finished"/>), so a sheet steps off
    /// the top with <c>move forward</c> instead of hanging there.
    /// </summary>
    public static class Climb
    {
        /// <summary>Climbing pace when the word gives none (Flax <c>DefaultClimbSpeed</c>, 150 cm/s):
        /// a little slower than a walk, so a ladder reads as a climb and not as a teleport.</summary>
        public const double DefaultSpeed = 1.5;

        /// <summary>Climbable span when the sheet sets no <c>my LadderHeight</c> (Flax
        /// <c>DefaultLadderHeight</c>, 400 cm). Misty's colliders carry no size, so unlike Flax there
        /// is nothing to measure a ladder prop with.</summary>
        public const double DefaultHeight = 4.0;

        /// <summary>The actor's own ladder height, in metres — Flax's <c>my LadderHeight</c>, converted
        /// from its centimetres.</summary>
        public const string HeightVariable = "LadderHeight";

        /// <summary>The actor's own climb pace, read when the sheet writes `speed my ClimbSpeed`.</summary>
        public const string SpeedVariable = "ClimbSpeed";

        /// <summary>How close to the span end counts as arrived, so a float step reaches the top
        /// instead of stopping a hair short (Flax's 0.001 m).</summary>
        public const double FinishedEpsilon = 0.001;

        /// <summary>
        /// The pace a written speed asks for: its magnitude, or the default when there was none or it
        /// is a typo. Flax treats anything under 1 cm/s as unset, which is 0.01 m/s here.
        /// </summary>
        public static double Pace(double authored)
        {
            double speed = Math.Abs(authored);
            return speed < 0.01 ? DefaultSpeed : speed;
        }

        /// <summary>How tall the ladder is: <c>my LadderHeight</c> when the sheet wrote one, else the
        /// 4 m default. The span runs from the ladder actor's own Y upward, which matches props
        /// pivoted at their base.</summary>
        public static double Height(double authored)
        {
            return authored > 0.0 ? authored : DefaultHeight;
        }

        /// <summary>
        /// One tick of a climb: <paramref name="speed"/> × dt in <paramref name="direction"/>
        /// (+1 up, −1 down), clamped to the span so a word held on a key can never leave the ladder.
        /// Speed is a magnitude; direction is separate.
        /// </summary>
        public static double Step(double y, double bottom, double top, double speed, int direction, double deltaTime)
        {
            if (top < bottom)
            {
                double swap = top;
                top = bottom;
                bottom = swap;
            }
            double step = Math.Abs(speed) * Math.Max(0.0, deltaTime) * (direction < 0 ? -1.0 : 1.0);
            double next = y + step;
            if (next > top)
                next = top;
            if (next < bottom)
                next = bottom;
            return next;
        }

        /// <summary>True once a climb has reached the end it was travelling toward.</summary>
        public static bool Finished(double y, double bottom, double top, int direction)
        {
            if (top < bottom)
            {
                double swap = top;
                top = bottom;
                bottom = swap;
            }
            return direction < 0 ? y <= bottom + FinishedEpsilon : y >= top - FinishedEpsilon;
        }
    }
}
