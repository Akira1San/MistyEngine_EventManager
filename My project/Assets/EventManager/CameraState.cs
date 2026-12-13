using System;

/// <summary>
/// An engine-free point in camera space (Flax Task 26, sub-slice 60c), ported from
/// <c>Runtime/CameraState.cs</c>: the shape the camera rules use so they stay testable, which the
/// bridge turns into a world position when it places the real camera.
/// </summary>
public struct CameraPoint
{
    public double X;
    public double Y;
    public double Z;

    public CameraPoint(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public static readonly CameraPoint Zero = new CameraPoint(0, 0, 0);

    public CameraPoint Scaled(double by) => new CameraPoint(X * by, Y * by, Z * by);

    public CameraPoint Plus(CameraPoint other)
        => new CameraPoint(X + other.X, Y + other.Y, Z + other.Z);
}

/// <summary>
/// The camera's ownership rules (Flax sub-slice 60d), ported from the <c>CameraState</c> class in
/// <c>Runtime/CameraState.cs</c>: three position sources compete for the camera — <c>camera follows</c>,
/// <c>camera at</c> and <c>camera free</c> — and an aim (<c>camera looks at</c>) can run alongside a
/// position source, so each verb clears exactly what it must not fight with. No engine types live
/// here: targets are plain handles, and the bridge decides liveness with <see cref="ForgetDead"/>.
///
/// <b>Ported:</b> the ownership rules, the shake state (<see cref="ShakeState"/>), so a running
/// <c>shake camera</c> is an offset on top of whichever rig places the camera, never a saved position,
/// and the first-person slot (<see cref="FirstPerson"/>, 62f): a sheet with First Person ticked owns
/// the camera and its look angles, so the rigs stay quiet while it is on.
/// </summary>
public sealed class CameraState
{
    /// <summary>What places the camera this tick, in priority order.</summary>
    public enum PositionSource
    {
        /// <summary>No verb owns the camera; it stays where the scene authored it.</summary>
        None,
        /// <summary><c>camera follows &lt;thing&gt;</c>.</summary>
        Follow,
        /// <summary><c>camera at &lt;thing&gt;</c>.</summary>
        At,
        /// <summary>A first-person player (a sheet with First Person ticked): the camera is the
        /// player's own camera child and the mouse aims it. It owns the camera like the other
        /// modes do, so the follow / snap / aim / free rigs stay quiet while it is on.</summary>
        FirstPerson,
        /// <summary><c>camera free</c>, steered by the panning input.</summary>
        Free,
    }

    /// <summary>Actor the camera keeps centred (<c>camera follows &lt;thing&gt;</c>).</summary>
    public object FollowTarget;
    /// <summary>Offset from the followed actor, captured when the follow started.</summary>
    public CameraPoint FollowOffset;

    /// <summary>Actor the camera snaps to each tick (<c>camera at &lt;thing&gt;</c>).</summary>
    public object AtTarget;
    /// <summary>Top-down offset applied to the snapped actor, captured when the snap started.</summary>
    public CameraPoint AtOffset;

    /// <summary>Actor the camera aims at (<c>camera looks at &lt;thing&gt;</c>).</summary>
    public object LookAtTarget;

    /// <summary>The first-person player, or null when no sheet drives a first-person camera.</summary>
    public object FirstPersonSubject;
    /// <summary>Look angles in degrees: yaw turns the body (world Y), pitch tilts the camera
    /// child (local X). Positive yaw is to the right, positive pitch is downward.</summary>
    public double LookYaw;
    public double LookPitch;

    public bool IsFirstPerson => FirstPersonSubject != null;

    /// <summary>
    /// One running <c>shake camera</c> (ported from the source's <c>ShakeState</c>): its strength and
    /// length, how far in it is, the seed its wobble comes from, the framing it started over, and the
    /// displacement this tick produced.
    /// </summary>
    public sealed class ShakeState
    {
        public double Strength;
        public double Duration;
        public double Elapsed;
        public int Seed;
        public long Tick;
        public CameraPoint BasePosition;
        public CameraPoint Offset;
    }

    /// <summary>Null when nothing is shaking. There is one shake, refreshed rather than stacked, so
    /// two slams in a row cannot make the view drift.</summary>
    public ShakeState Shake;

    private int shakeSeed;

    public bool IsShaking => Shake != null;

    /// <summary>The offset to layer on the rig's framing this tick (zero when calm).</summary>
    public CameraPoint ShakeOffset => Shake != null ? Shake.Offset : CameraPoint.Zero;

    /// <summary>A fresh seed per shake, so two shakes never wobble identically.</summary>
    public int NextShakeSeed() => ++shakeSeed;

    public void ClearShake() => Shake = null;

    /// <summary>Which word places the camera right now. A follow outranks a snap (they clear each
    /// other, so this is a safety net), and free-pan only owns the camera when nothing else does.</summary>
    public PositionSource PositionFor(bool freeArmed)
    {
        if (FollowTarget != null)
            return PositionSource.Follow;
        if (AtTarget != null)
            return PositionSource.At;
        if (FirstPersonSubject != null)
            return PositionSource.FirstPerson;
        return freeArmed ? PositionSource.Free : PositionSource.None;
    }

    public bool OwnsPosition(bool freeArmed) => PositionFor(freeArmed) != PositionSource.None;

    /// <summary>True when free-pan mode is what places the camera: it is armed and no follow, snap,
    /// aim or first-person player has taken the camera back.</summary>
    public bool FreeOwns(bool freeArmed)
        => freeArmed && FollowTarget == null && AtTarget == null && LookAtTarget == null &&
           FirstPersonSubject == null;

    /// <summary>
    /// Takes the camera for a first-person player (Flax <c>Task_FPS</c> Phase 1). Like every other
    /// mode it releases the rigs it must not fight, and it starts from the player's own facing so
    /// the view does not jump when the mode comes on.
    /// </summary>
    public void EnterFirstPerson(object subject, double yaw, double pitch)
    {
        FollowTarget = null;
        AtTarget = null;
        AtOffset = CameraPoint.Zero;
        LookAtTarget = null;
        FirstPersonSubject = subject;
        LookYaw = MouseLook.WrapYaw(yaw);
        LookPitch = MouseLook.ClampPitch(pitch);
    }

    /// <summary>This frame's look answer, already wrapped and clamped by <see cref="MouseLook"/>.</summary>
    public void SetLook(double yaw, double pitch)
    {
        LookYaw = yaw;
        LookPitch = pitch;
    }

    /// <summary>The first-person player left the scene, the sheet stopped driving it, or another
    /// camera verb took the camera back.</summary>
    public void EndFirstPerson()
    {
        FirstPersonSubject = null;
        LookYaw = 0.0;
        LookPitch = 0.0;
    }

    /// <summary><c>camera follows &lt;thing&gt;</c>: takes the position and releases both the snap
    /// and the aim — following and aiming must not fight each tick.</summary>
    public void Follow(object target, CameraPoint offset)
    {
        FollowTarget = target;
        FollowOffset = offset;
        AtTarget = null;
        AtOffset = CameraPoint.Zero;
        LookAtTarget = null;
        EndFirstPerson();
    }

    /// <summary><c>camera at &lt;thing&gt;</c>: takes the position and releases the follow, but keeps a
    /// live aim — position and aim are separate.</summary>
    public void SnapTo(object target, CameraPoint offset)
    {
        AtTarget = target;
        AtOffset = offset;
        FollowTarget = null;
        EndFirstPerson();
    }

    /// <summary><c>camera looks at &lt;thing&gt;</c>: takes the aim and releases the follow so the aim
    /// is not overwritten each tick.</summary>
    public void LookAt(object target)
    {
        LookAtTarget = target;
        FollowTarget = null;
        EndFirstPerson();
    }

    /// <summary>Drops every target the caller reports as gone. Each slot is forgotten on its own:
    /// losing the followed actor must not silently cancel an aim that still has a live target.</summary>
    public void ForgetDead(Func<object, bool> dead)
    {
        if (dead == null)
            return;
        if (FollowTarget != null && dead(FollowTarget))
            FollowTarget = null;
        if (AtTarget != null && dead(AtTarget))
            AtTarget = null;
        if (LookAtTarget != null && dead(LookAtTarget))
            LookAtTarget = null;
        if (FirstPersonSubject != null && dead(FirstPersonSubject))
            EndFirstPerson();
    }

    /// <summary><c>camera free</c> / <c>camera switch</c> / teardown: every target goes and the shake
    /// stops, so the next verb starts from a clean camera.</summary>
    public void Release()
    {
        FollowTarget = null;
        FollowOffset = CameraPoint.Zero;
        AtTarget = null;
        AtOffset = CameraPoint.Zero;
        LookAtTarget = null;
        FirstPersonSubject = null;
        LookYaw = 0.0;
        LookPitch = 0.0;
        Shake = null;
    }

    public void Reset() => Release();
}
