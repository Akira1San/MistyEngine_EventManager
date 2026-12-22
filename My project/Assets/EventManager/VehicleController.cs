using Misty;

/// <summary>
/// Tuning for a vehicle actor driven by `drive` / `steer` (GTA2 §7, Part G). Add this component
/// to a vehicle actor in the scene. A field left at 0 (the default) falls back to the value on
/// the drive line, then to the built-in default. The actor's Rigidbody (non-kinematic) or
/// CharacterController decides how the step moves it: <see cref="EventRuntime.Vehicle"/> sets
/// velocity and rotation on a Rigidbody, uses controller.Move on a CharacterController, and
/// writes the transform when it has neither.
/// </summary>
public class VehicleController : MonoBehaviour
{
    /// <summary>Top speed in metres per second (0 = the drive line's `speed`, else 3).</summary>
    public float MaxSpeed = 0f;
    /// <summary>Speed ramp in m/s² (0 = the drive line's `accel`, else 5).</summary>
    public float Accel = 0f;
    /// <summary>Coasting slow-down in m/s² (0 = the drive line's `drag`, else 3).</summary>
    public float Drag = 0f;
    /// <summary>Top turn rate in degrees per second (0 = the steer line's `speed`, else 120).</summary>
    public float TurnSpeed = 0f;
    /// <summary>Turn-rate ramp in degrees per second squared (0 = the steer line's `accel`, else 360).</summary>
    public float TurnAccel = 0f;
}
