using System;

/// <summary>
/// An engine-free point in camera space (Flax Task 26, sub-slice 60c), ported from
/// <c>Runtime/CameraState.cs</c>: the shape the camera rules use so they stay testable, which the
/// bridge turns into a world position when it places the real camera.
///
/// The source's <c>CameraState</c> class also owns which verb places the camera (follow, snap, aim,
/// first person or free). That ownership port belongs with the follow work (60d); this file carries
/// the point only, so the camera rules here have no engine types.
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
