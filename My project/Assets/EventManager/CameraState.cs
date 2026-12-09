using System;

/// <summary>
/// One camera placement in plain numbers (Flax's <c>Runtime/CameraState.cs</c>): where the eye is, the
/// ground point it looks at, and the pitch that framed it. The bridge turns it into a transform;
/// nothing here touches the engine, so the harness checks the geometry directly.
///
/// The eye is the focus plus the back offset along the flat direction the camera stands in, at the
/// framed height. At 90 degrees the back offset is zero, so the eye is straight above the focus and
/// <see cref="StraightDown"/> says the bridge should use a straight-down rotation instead of a look
/// direction (a look straight down has no roll to choose).
/// </summary>
public struct CameraState
{
    public double EyeX;
    public double EyeY;
    public double EyeZ;
    public double LookX;
    public double LookY;
    public double LookZ;

    /// <summary>The pitch in degrees, clamped to 1 to 90.</summary>
    public double Pitch;

    /// <summary>True at 90 degrees, where the camera is straight above the focus.</summary>
    public bool StraightDown;

    /// <summary>
    /// A placement for a focus point, a height, a depth and a pitch. <paramref name="backX"/> and
    /// <paramref name="backZ"/> are the unit flat direction from the focus back towards the camera.
    /// </summary>
    public static CameraState For(double focusX, double focusZ, double height, double depth,
        double pitch, double backX, double backZ)
    {
        double p = CameraFraming.ClampPitch(pitch);
        bool straightDown = CameraFraming.StraightDown(p);
        double back = straightDown ? 0 : Math.Max(0, depth);
        return new CameraState
        {
            EyeX = focusX + backX * back,
            EyeY = Math.Max(0, height),
            EyeZ = focusZ + backZ * back,
            LookX = focusX,
            LookY = 0,
            LookZ = focusZ,
            Pitch = p,
            StraightDown = straightDown,
        };
    }

    /// <summary>The unit direction the camera looks in — what the bridge feeds to a look call, and
    /// what a test reads to see that a 90 degree camera looks straight down.</summary>
    public void LookDirection(out double dx, out double dy, out double dz)
    {
        dx = LookX - EyeX;
        dy = LookY - EyeY;
        dz = LookZ - EyeZ;
        double length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (length < 0.0001)
        {
            dx = 0;
            dy = -1;
            dz = 0;
            return;
        }
        dx /= length;
        dy /= length;
        dz /= length;
    }
}
