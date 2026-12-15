using System;

/// <summary>
/// The pure half of the air motion a jump uses (Flax <c>PhysicsMovement</c>'s gravity step): how
/// fast a take-off slows, how far below the body the ground probe looks, and when a fall is over.
///
/// <b>Units:</b> metres and seconds, so Flax's 981 cm/s² is <b>9.81 m/s²</b>.
///
/// <c>EventRuntime.Body.cs</c> steps the <c>CharacterController</c> arc with these numbers, and
/// <c>MistyWorld</c> uses the probe length for `me is on ground`.
/// </summary>
public static class AirMotion
{
    /// <summary>Gravity for a take-off arc, m/s² — Flax's 981 cm/s². A sheet may set `my Gravity`
    /// to change it for that actor.</summary>
    public const double Gravity = 9.81;

    /// <summary>A `my` setting when the sheet gave a usable number, else the fallback. Zero, a
    /// negative number, NaN or infinity in the sheet falls back, so a typo cannot zero gravity or
    /// the carry cap.</summary>
    public static double Setting(double authored, double fallback)
    {
        if (double.IsNaN(authored) || double.IsInfinity(authored) || authored <= 0.0)
            return fallback;
        return authored;
    }

    /// <summary>A `my` frame count for the carry window: 0 is allowed (only the same frame counts a
    /// walk), a negative or broken number falls back.</summary>
    public static int WindowSetting(double authored, int fallback)
    {
        if (double.IsNaN(authored) || double.IsInfinity(authored) || authored < 0.0)
            return fallback;
        if (authored >= int.MaxValue)
            return int.MaxValue;
        return (int)Math.Floor(authored);
    }

    /// <summary>How far past the body's own bottom the ground probe reaches (m), so a body that
    /// stands on a surface reads as grounded instead of half a millimetre short of it.</summary>
    public const double GroundMargin = 0.15;

    /// <summary>The speed one tick later: the old speed less gravity × time. A zero or missing
    /// tick changes nothing, so a paused frame cannot drop a body.</summary>
    public static double VelocityAfter(double velocity, double deltaTime)
        => VelocityAfter(velocity, deltaTime, Gravity);

    /// <summary>The speed one tick later under a given gravity (m/s²): `my Gravity`, or the
    /// default. A zero or missing tick changes nothing.</summary>
    public static double VelocityAfter(double velocity, double deltaTime, double gravity)
    {
        if (deltaTime <= 0 || double.IsNaN(deltaTime))
            return velocity;
        return velocity - gravity * deltaTime;
    }

    /// <summary>How far down from the body's centre the ground probe looks: half the height plus
    /// the margin, never negative.</summary>
    public static double ProbeLength(double height, double margin)
    {
        return Math.Max(0.0, Math.Max(0.0, height) * 0.5) + Math.Max(0.0, margin);
    }

    /// <summary>A fall ends on the tick the body is on the ground and no longer rising.</summary>
    public static bool TouchesDown(double velocity, bool grounded)
    {
        return grounded && velocity <= 0.0;
    }

    /// <summary>The fastest a fall may go, m/s — Flax's 2000 cm/s terminal fall.</summary>
    public const double FallMax = 20.0;

    /// <summary>
    /// The fastest forward carry a take-off keeps, m/s. A jump is one fixed hop: the walk's own
    /// heading at the moment of take-off, at that pace, but never above this, so a 10 m/s walk or a
    /// sprint does not turn one press of jump into a long leap.
    /// </summary>
    public const double CarryMax = 3.0;

    /// <summary>
    /// The drift a take-off keeps from the walk that launched it: the walk's heading at the walk's
    /// own pace, kept at or below <see cref="CarryMax"/>. A walk with no length, or no pace at all,
    /// carries nothing, so a jump from a standstill is a jump straight up.
    /// </summary>
    public static void Carry(double walkX, double walkZ, double walkSpeed, out double x, out double z)
        => Carry(walkX, walkZ, walkSpeed, CarryMax, out x, out z);

    /// <summary>The same carry under a sheet's own cap (`my JumpCarryMax`). A cap that is zero,
    /// negative or broken falls back to <see cref="CarryMax"/>.</summary>
    public static void Carry(double walkX, double walkZ, double walkSpeed, double carryMax,
        out double x, out double z)
    {
        x = 0.0;
        z = 0.0;
        double length = Math.Sqrt(walkX * walkX + walkZ * walkZ);
        if (length < 1e-9 || walkSpeed <= 0.0)
            return;
        double pace = Math.Min(walkSpeed, Setting(carryMax, CarryMax));
        x = walkX / length * pace;
        z = walkZ / length * pace;
    }

    /// <summary>How many ticks an old walk still counts at take-off: the tick it ran and the one
    /// after, so the jump and the held-key move can be read in either order in one tick.</summary>
    public const int CarryWindow = 1;

    /// <summary>
    /// True when a walk recorded at <paramref name="lastWalkFrame"/> is still the walk the body is
    /// doing now, so a jump keeps its heading. A walk whose key came up many ticks ago no longer
    /// counts: pressing A, letting go and then jumping goes straight up instead of drifting left
    /// every jump. No walk yet (<c>int.MinValue</c>) is never fresh.
    /// </summary>
    public static bool CarryFresh(int nowFrame, int lastWalkFrame)
        => CarryFresh(nowFrame, lastWalkFrame, CarryWindow);

    /// <summary>The same freshness test with a sheet's own window (`my JumpCarryWindow`, in
    /// frames). A window of 0 keeps only a walk from the same frame; a negative window falls back
    /// to <see cref="CarryWindow"/>.</summary>
    public static bool CarryFresh(int nowFrame, int lastWalkFrame, int window)
    {
        if (lastWalkFrame == int.MinValue)
            return false;
        int limit = window >= 0 ? window : CarryWindow;
        int age = nowFrame - lastWalkFrame;
        return age >= 0 && age <= limit;
    }

    /// <summary>Take-off speed a plain `jump` uses when the sheet never wrote `my JumpStrength`,
    /// m/s — Flax's <c>DefaultJumpStrength</c> (350 cm/s).</summary>
    public const double DefaultJump = 3.5;

    /// <summary>Slowest take-off worth applying, m/s — Flax's <c>MinJumpStrength</c> floor. A sheet
    /// can raise or lower it with `my JumpMin`.</summary>
    public const double MinJump = 0.2;

    /// <summary>Sideways speed a `wall jump` springs away from the wall at, m/s — Flax's
    /// <c>WallJumpSpeed</c> (220 cm/s). A sheet can change it with `my WallJumpPush`.</summary>
    public const double WallJumpPush = 2.2;

    /// <summary>The strength of one take-off: the requested strength when the line gave one, else
    /// the sheet's `my JumpStrength` (or the default), and never below the sheet's `my JumpMin`
    /// (or the default floor). A requested strength below the floor still rises at the floor.</summary>
    public static double JumpStrength(double requested, bool hasRequested,
        double authoredDefault, double authoredFloor)
    {
        double fallback = Setting(authoredDefault, DefaultJump);
        double floor = Setting(authoredFloor, MinJump);
        return Math.Max(floor, hasRequested ? requested : fallback);
    }

    /// <summary>
    /// True when an ongoing move already drives the body's height, so a fall must stand down: a
    /// <c>climb</c> holds the climber on the ladder's axis, a duct clamps the crawling body, and a
    /// <c>grab</c> pulls the held body to the hold point. Two moves that write the same Y fight,
    /// and the one that loses drags the body down, so only one of them may run.
    /// </summary>
    public static bool MoveOwnsY(bool climbing, bool inDuct, bool held)
    {
        return climbing || inDuct || held;
    }

    /// <summary>
    /// One tick of a fall: gravity pulls the body down and the speed stops growing at the terminal
    /// value. A rising number is treated as a fall from rest, because the take-off arc owns a rise.
    /// </summary>
    public static double FallSpeed(double velocity, double deltaTime)
        => FallSpeed(velocity, deltaTime, Gravity);

    /// <summary>The same fall under a given gravity (`my Gravity`, or the default).</summary>
    public static double FallSpeed(double velocity, double deltaTime, double gravity)
    {
        if (velocity > 0)
            velocity = 0;
        return Math.Max(-FallMax, VelocityAfter(velocity, deltaTime, gravity));
    }
}
