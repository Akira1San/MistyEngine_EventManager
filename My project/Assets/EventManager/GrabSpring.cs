using System;

namespace Game
{
    /// <summary>
    /// The pure half of <c>grab</c> (Flax <c>Runtime/GrabSpring.cs</c>): the acceleration that pulls
    /// a held body onto its hold point, the lift that cancels gravity, and how far the body may be
    /// torn away before the hold gives up.
    ///
    /// One axis at a time, in metres and metres per second — Flax's centimetres divided by 100. The
    /// spring constants themselves are scale-free (1/s² and 1/s), so only the acceleration limit
    /// changes: Flax's 4000 cm/s² is 40 m/s². The spring is damped by the body's own velocity, so a
    /// crate settles in front of the player instead of orbiting the hold point, and every axis is
    /// clamped, because a body yanked a metre away must not get a frame's worth of runaway speed.
    ///
    /// The break is what makes a jammed crate let go instead of dragging the holder through the wall
    /// it is stuck behind: past <see cref="DefaultBreak"/> the hold ends by itself.
    /// </summary>
    public static class GrabSpring
    {
        /// <summary>The actor's own variable the held body's name is mirrored into, read as
        /// <c>my Grabbed</c>. Empty when nothing is held, so a gate reads
        /// <c>my Grabbed is not ""</c> and needs no condition word of its own.</summary>
        public const string Variable = "Grabbed";

        /// <summary>How far in front of the holder the body is held, in metres — <c>my GrabDistance</c>
        /// overrides it (Flax's 120 cm).</summary>
        public const string DistanceVariable = "GrabDistance";

        /// <summary>How far the body may drift from the hold point before the grab ends, in metres —
        /// <c>my GrabBreak</c> overrides it (Flax's 200 cm).</summary>
        public const string BreakVariable = "GrabBreak";

        /// <summary>Spring constant toward the hold point, in 1/s². With the default damping a 0.4 m
        /// error is already the whole acceleration limit.</summary>
        public const double DefaultStrength = 100.0;

        /// <summary>Damping of the body's own velocity, in 1/s — twice the square root of the default
        /// strength, so a held crate neither oscillates nor crawls.</summary>
        public const double DefaultDamping = 20.0;

        /// <summary>The acceleration limit, in m/s², applied to every axis on its own. 40 is about
        /// four g, which is a firm yank and still not a launch (Flax's 4000 cm/s²).</summary>
        public const double MaxAccel = 40.0;

        /// <summary>How far in front of the holder the body is held, in metres (Flax's 120 cm).</summary>
        public const double DefaultDistance = 1.2;

        /// <summary>How far the body may drift from the hold point before the grab ends, in metres
        /// (Flax's 200 cm).</summary>
        public const double DefaultBreak = 2.0;

        /// <summary>
        /// One axis of the spring: the pull toward <paramref name="holdPos"/> less the damping of the
        /// body's own velocity, clamped to <paramref name="maxAccel"/>. A negative strength or
        /// damping counts as none, so a mistyped tune cannot push a body away.
        /// </summary>
        public static double Acceleration(double bodyPos, double bodyVel, double holdPos,
            double strength, double damping, double maxAccel = MaxAccel)
        {
            double accel = (holdPos - bodyPos) * Math.Max(0.0, strength)
                         - bodyVel * Math.Max(0.0, damping);
            double limit = Math.Max(0.0, maxAccel);
            if (accel > limit)
                return limit;
            if (accel < -limit)
                return -limit;
            return accel;
        }

        /// <summary>
        /// The lift that cancels one axis of gravity, in m/s²: gravity itself stays on (so letting go
        /// drops the body) while the hold answers it, so a held crate neither sags nor floats. Gravity
        /// that already points up needs no compensation.
        /// </summary>
        public static double GravityCompensation(double gravity)
        {
            return Math.Max(0.0, -gravity);
        }

        /// <summary>How far a body is from its hold point, in metres.</summary>
        public static double Distance(double dx, double dy, double dz)
        {
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>
        /// True when the body has been torn further from the hold point than the break distance. A
        /// break of 0 ends any gap, but a body exactly on the point never breaks — so the tick before
        /// the spring has acted cannot let go on its own.
        /// </summary>
        public static bool IsBroken(double dx, double dy, double dz, double breakDistance)
        {
            return Distance(dx, dy, dz) > Math.Max(0.0, breakDistance);
        }

        /// <summary>
        /// A variable's value when it was authored, else the default. A distance or break of 0 (or a
        /// negative one) is a typo, not a hold inside the player's own head.
        /// </summary>
        public static double PositiveOr(double authored, double fallback)
        {
            return authored > 0.0 ? authored : fallback;
        }
    }
}
