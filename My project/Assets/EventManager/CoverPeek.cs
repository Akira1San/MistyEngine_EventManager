using System;

namespace Game
{
    /// <summary>
    /// A camera-only peek (62f port of Flax <c>Bridge/CoverCamera.cs</c>, Task_FPS Phase 3 Part D).
    ///
    /// The sheet owns <c>my Peek</c> (-1 left, 0 centre, 1 right) and <c>my InCover</c> (1 while in
    /// cover), and the runtime slides the player's camera child along the view's right axis. A peek
    /// must move the eyes and leave the body — and the shot — where they are, which is why this is
    /// a camera rule and not a `move`: a bullet leaves the body (`spawn Bullet at me offset 30`) and
    /// there is no spread term to penalise.
    ///
    /// The numbers are engine-free: <see cref="Target"/> is where the camera wants to be and
    /// <see cref="Step"/> is how far it may travel this tick, so the easing lands exactly on the
    /// target instead of creeping past it.
    /// </summary>
    public static class CoverPeek
    {
        /// <summary>The sheet's own peek amount, -1 left to 1 right.</summary>
        public const string PeekVariable = "Peek";

        /// <summary>The sheet's own cover flag: 0 returns the camera to its authored centre.</summary>
        public const string CoverVariable = "InCover";

        /// <summary>
        /// The slide the camera wants, in metres: the peek clamped to -1..1, times the authored
        /// distance, and 0 whenever the actor is not in cover (a peek left at 1 cannot keep the
        /// camera off centre after cover ends). A negative distance is treated as 0.
        /// </summary>
        public static double Target(double peek, double cover, double distance)
        {
            if (cover <= 0.0 || distance <= 0.0)
                return 0.0;
            double amount = peek < -1.0 ? -1.0 : peek > 1.0 ? 1.0 : peek;
            return amount * distance;
        }

        /// <summary>
        /// One tick of the slide: it moves at most <paramref name="speed"/> ×
        /// <paramref name="delta"/> metres, and lands exactly on the target when that is close
        /// enough. A zero or negative speed, or a zero tick, leaves the camera where it is.
        /// </summary>
        public static double Step(double current, double target, double speed, double delta)
        {
            if (speed <= 0.0 || delta <= 0.0)
                return current;
            double room = speed * delta;
            double travel = target - current;
            if (Math.Abs(travel) <= room)
                return target;
            return current + (travel > 0 ? room : -room);
        }
    }
}
