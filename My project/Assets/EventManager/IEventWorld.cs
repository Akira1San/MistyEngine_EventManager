using System.Collections.Generic;
using Misty;

public interface IEventWorld
{
    bool IsKeyHeld(string key);
    double Distance(object from, object to);
    double Distance2D(object from, object to);
    bool HasTag(object target, string tag);
    string NameOf(object actor);
    bool IsTouching(object a, object b);
    bool CanSee(object from, object to);
    bool SetDestination(object actor, Vector3 target, double speed, double stopDistance);
    bool PathBlocked(object actor);
    Vector3 GroundPoint();
    bool IsMoving(object actor);
    bool IsOnGround(object actor);

    /// <summary>True when something solid is within reach of the actor's sides; the heading it
    /// reports points away from the wall, which is the direction `wall jump` springs along.</summary>
    bool IsTouchingWall(object actor, out double headingX, out double headingZ);
    double Height(object actor);
    object FindActor(string name);
    IReadOnlyList<object> Actors();
    IReadOnlyList<object> ActorsWithTag(string tag);
    bool IsDescendantOf(object child, object root);
    object ParentOf(object actor);
}