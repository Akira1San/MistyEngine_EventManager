using System;

/// <summary>
/// Mouse movement reads (input / session extras): `when mouse moves` and the values
/// `mouse delta x` / `mouse delta y` (also the `my` spelling). Misty's `Input.mouseDelta` grows
/// up, while the screen grows down, so Y is flipped here (<see cref="MouseLook"/> and
/// `EventRuntime.FirstPerson` do the same). X grows right. The rules live here so the harness
/// can check them without a pointer.
/// </summary>
public static class MouseInput
{
    /// <summary>Below this many pixels on both axes the pointer counts as still.</summary>
    public const double MoveEpsilon = 0.0001;

    /// <summary>Pixels moved right since the last tick (Misty's X is already right-positive).</summary>
    public static double DeltaX(float mouseDeltaX)
    {
        return mouseDeltaX;
    }

    /// <summary>Pixels moved down since the last tick (Misty's Y grows up, so it is flipped).</summary>
    public static double DeltaY(float mouseDeltaY)
    {
        return -mouseDeltaY;
    }

    /// <summary>True when the pointer moved on either axis this tick.</summary>
    public static bool Moved(double deltaX, double deltaY)
    {
        return Math.Abs(deltaX) > MoveEpsilon || Math.Abs(deltaY) > MoveEpsilon;
    }
}
