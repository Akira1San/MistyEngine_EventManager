using System;
using Misty;

namespace Game
{
    /// <summary>One straight leg of a wander: a heading, its speed and the seconds left on it
    /// (Flax's <c>WanderLeg</c>).</summary>
    public class WanderLeg
    {
        public double AngleDegrees;
        public double Speed = Wanderer.DefaultSpeed;
        /// <summary>Seconds left on this leg; the leg ends when it reaches 0.</summary>
        public double SecondsRemaining;
    }

    /// <summary>
    /// The pure half of <c>wander</c> and <c>still</c> (Flax <c>Runtime/Wandering.cs</c>), in metres.
    ///
    /// <c>wander</c> picks a random heading (0–359°, 0 = forward) and walks it straight for a third
    /// of a second to a second, then picks another — so a wandering actor never looks like it is
    /// following a path. <c>still</c> parks it: any leg is dropped and the bridge keeps it facing its
    /// target. Both modes are cleared by a real move, so a sheet can switch between them freely.
    ///
    /// Legs are timed in <b>seconds</b>, not frames, so a <c>duration &lt;seconds&gt;</c> qualifier
    /// means the same distance at any frame rate (Flax made the same fix after a frame-counted leg
    /// read as a guard standing still).
    ///
    /// Only the pace moved to metres: Flax's default 5 cm/s is 0.05 m/s, a shuffle, and a sheet that
    /// wants the old guard's 50 cm/s writes <c>wander speed 0.5</c>.
    /// </summary>
    public static class Wanderer
    {
        /// <summary>The pace a bare <c>wander</c> walks at (Flax's 5 cm/s).</summary>
        public const double DefaultSpeed = 0.05;

        /// <summary>Shortest random leg (Flax's old 20-frame leg at 60 fps).</summary>
        public const double MinLegSeconds = 20.0 / 60.0;

        /// <summary>Longest random leg (Flax's old 60-frame leg at 60 fps).</summary>
        public const double MaxLegSeconds = 60.0 / 60.0;

        /// <summary>How far past the step the wall probe looks, so a body stops at a surface instead of
        /// walking into it (Flax's 2 cm).</summary>
        public const double ProbeMargin = 0.02;

        /// <summary>A whole-degree heading, 0–359 (0 = forward).</summary>
        public static double RandomAngle()
        {
            int degrees = (int)(Rng.NextDouble() * 360);
            return degrees >= 360 ? 359 : degrees;
        }

        /// <summary>Seconds for one leg: the authored duration, or a random short stretch.</summary>
        public static double LegSeconds(double durationSeconds)
        {
            if (durationSeconds <= 0.0)
                return MinLegSeconds + Rng.NextDouble() * (MaxLegSeconds - MinLegSeconds);
            return durationSeconds;
        }

        /// <summary>
        /// Start a leg (Flax <c>Wanderer.Start</c>): a fresh random heading, the authored pace — or the
        /// default when it is 0, which is what a missing <c>speed</c> leaves here — and the leg's life.
        /// </summary>
        public static WanderLeg Start(double speed, double durationSeconds)
        {
            return new WanderLeg
            {
                AngleDegrees = RandomAngle(),
                Speed = speed > 0.0 ? speed : DefaultSpeed,
                SecondsRemaining = LegSeconds(durationSeconds),
            };
        }

        /// <summary>
        /// Advance a leg by one tick. Returns true when this tick began a new leg, so the caller knows
        /// the heading changed. Time actually passed, so a hitched or fast frame moves the leg along
        /// by the same clock the walk itself uses.
        /// </summary>
        public static bool Advance(WanderLeg leg, double deltaTime)
        {
            if (leg == null)
                return false;
            leg.SecondsRemaining -= deltaTime > 0.0 ? deltaTime : 0.0;
            if (leg.SecondsRemaining > 0.0)
                return false;
            leg.AngleDegrees = RandomAngle();
            leg.SecondsRemaining = LegSeconds(0.0);
            return true;
        }

        /// <summary>The world heading for an angle: 0° is forward (+Z), and the heading is flat.</summary>
        public static Vector3 Direction(double angleDegrees)
        {
            double radians = angleDegrees * Math.PI / 180.0;
            return new Vector3((float)Math.Sin(radians), 0f, (float)Math.Cos(radians));
        }
    }
}
