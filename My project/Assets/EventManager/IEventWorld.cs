using System.Collections.Generic;
using Misty;

public interface IEventWorld
{
    bool IsKeyHeld(string key);
    double Distance(object from, object to);
    double Distance2D(object from, object to);
    bool HasTag(object target, string tag);
    /// <summary>The physics-material name of the actor's colliders (the asset file name
    /// without its extension, e.g. "Grass"), or empty when it has no collider or no material
    /// assigned. Misty 0.5.4 exposes Collider.sharedPhysicMaterial; `when me touches
    /// &lt;material&gt;` reads it.</summary>
    string MaterialOf(object actor);
    /// <summary>Every actor with a collider overlapping the sphere around the actor's position
    /// (radius in metres), or an empty list when it has no transform. The surface-material scan
    /// needs this because Actors() lists only scripted actors, not collider-only ground.</summary>
    IReadOnlyList<object> ActorsNear(object actor, double radius);
    string NameOf(object actor);
    bool IsTouching(object a, object b);
    bool CanSee(object from, object to);
    bool SetDestination(object actor, Vector3 target, double speed, double stopDistance);
    bool PathBlocked(object actor);
    Vector3 GroundPoint();

    /// <summary>The point under the pointer, or false when there is nothing under it (no camera,
    /// or the ray hit nothing). <see cref="GroundPoint"/> cannot tell those two apart from a real
    /// hit at the origin, which is why a word that must not invent a spot asks this instead.</summary>
    bool TryGroundPoint(out Vector3 point);
    bool IsMoving(object actor);
    /// <summary>Per-frame sampling hook the runtime calls at the top of every tick, so
    /// movement reads (<see cref="IsMoving"/>) can measure sustained displacement instead
    /// of depending on how often conditions happen to ask. No-op worlds do nothing.</summary>
    void TickMoveTracks();
    bool IsOnGround(object actor);

    /// <summary>True when something solid is within reach of the actor's sides; the heading it
    /// reports points away from the wall, which is the direction `wall jump` springs along. This is
    /// the humanoid reach, for `me is touching wall`.</summary>
    bool IsTouchingWall(object actor, out double headingX, out double headingZ);

    /// <summary>True when a wall is within <paramref name="margin"/> of the actor's own surface —
    /// the size-aware answer `when me touches wall` needs, so a bullet registers contact where it
    /// visually touches instead of a metre short.</summary>
    bool IsTouchingWallWithin(object actor, double margin, out double headingX, out double headingZ);
    double Height(object actor);
    /// <summary>The actor's world position and yaw in degrees (yaw 0 = +Z, positive turns right),
    /// for the facing / relative-geometry conditions and values. False when the actor is gone or
    /// hidden.</summary>
    bool TryPose(object actor, out double x, out double y, out double z, out double yaw);
    /// <summary>How many metres the actor stands above the ground under it, for
    /// `height above ground`.</summary>
    double HeightAboveGround(object actor);
    object FindActor(string name);
    IReadOnlyList<object> Actors();
    IReadOnlyList<object> ActorsWithTag(string tag);
    bool IsDescendantOf(object child, object root);
    object ParentOf(object actor);
}