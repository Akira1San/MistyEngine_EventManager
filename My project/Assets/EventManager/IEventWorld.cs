using System.Collections.Generic;

public interface IEventWorld
{
    bool IsKeyHeld(string key);
    double Distance(object from, object to);
    double Distance2D(object from, object to);
    bool HasTag(object target, string tag);
    string NameOf(object actor);
    bool IsTouching(object a, object b);
    bool CanSee(object from, object to);
    bool IsMoving(object actor);
    bool IsOnGround(object actor);
    double Height(object actor);
    object FindActor(string name);
    IReadOnlyList<object> Actors();
    IReadOnlyList<object> ActorsWithTag(string tag);
    bool IsDescendantOf(object child, object root);
    object ParentOf(object actor);
}