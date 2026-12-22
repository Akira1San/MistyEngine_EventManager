using System;
using Misty;

namespace Game
{
    /// <summary>
    /// The live motion of one vehicle actor (Task 67): its signed forward speed (m/s), signed turn
    /// rate (degrees per second), and the requests the drive/steer lines made this tick. Settings
    /// carry the last values the sheet wrote, so a coast after a key release keeps the same drag.
    /// </summary>
    public class VehicleState
    {
        public double Speed;
        public double YawSpeed;
        /// <summary>Throttle asked for this tick (+1 forward, -1 back); 0 when no drive line ran.</summary>
        public double ThrottleRequest;
        /// <summary>Steer asked for this tick (+1 right, -1 left); 0 when no steer line ran.</summary>
        public double SteerRequest;
        public bool BrakeRequest;
        public double MaxSpeed = VehicleMotion.DefaultSpeed;
        public double Accel = VehicleMotion.DefaultAccel;
        public double Drag = VehicleMotion.DefaultDrag;
        public double TurnSpeed = VehicleMotion.DefaultTurnSpeed;
        public double TurnAccel = VehicleMotion.DefaultTurnAccel;
        /// <summary>Turn-rate drag (deg/s²) when no steer line runs; 0 means use <see cref="TurnAccel"/>.</summary>
        public double SteerDrag;

        /// <summary>Requests are for one tick only: a key that is no longer held leaves none behind.</summary>
        public void ClearRequests()
        {
            ThrottleRequest = 0;
            SteerRequest = 0;
            BrakeRequest = false;
        }
    }

    /// <summary>
    /// The pure half of vehicle motion: speed ramps up at accel, stops at max speed, coasts to rest
    /// on drag, and the turn rate ramps at turnAccel up to turn speed. All in seconds, so the same
    /// sheet drives the same at 30, 60 or 144 fps. <c>EventRuntime.Vehicle.cs</c> turns the result
    /// into movement and rotation on the actor.
    /// </summary>
    public static class VehicleMotion
    {
        public const double DefaultSpeed = 3.0;
        public const double DefaultAccel = 5.0;
        public const double DefaultDrag = 3.0;
        public const double DefaultTurnSpeed = 120.0;
        public const double DefaultTurnAccel = 360.0;

        /// <summary>A sheet value when it is a usable positive number, else the fallback. Zero, a
        /// negative number, NaN or infinity falls back, so a typo cannot freeze the vehicle.</summary>
        public static double Setting(double authored, double fallback)
        {
            if (double.IsNaN(authored) || double.IsInfinity(authored) || authored <= 0.0)
                return fallback;
            return authored;
        }

        /// <summary>Advance one tick: speed and turn rate, with the requests read and then cleared.</summary>
        public static void Step(VehicleState state, double deltaTime)
        {
            if (state == null || double.IsNaN(deltaTime) || deltaTime <= 0.0)
                return;
            double maxSpeed = Setting(state.MaxSpeed, DefaultSpeed);
            double accel = Setting(state.Accel, DefaultAccel);
            double drag = Setting(state.Drag, DefaultDrag);
            double turnSpeed = Setting(state.TurnSpeed, DefaultTurnSpeed);
            double turnAccel = Setting(state.TurnAccel, DefaultTurnAccel);
            double steerDrag = Setting(state.SteerDrag, turnAccel);

            if (state.BrakeRequest)
            {
                // Brake stops faster than coasting: the stronger of accel and drag for speed,
                // and the turn accel for the turn rate.
                double stopRate = Math.Max(accel, drag);
                state.Speed = MoveToward(state.Speed, 0.0, stopRate * deltaTime);
                state.YawSpeed = MoveToward(state.YawSpeed, 0.0, turnAccel * deltaTime);
            }
            else
            {
                double throttle = Clamp(state.ThrottleRequest, -1.0, 1.0);
                if (Math.Abs(throttle) > 1e-9)
                    state.Speed = MoveToward(state.Speed, throttle * maxSpeed, accel * deltaTime);
                else
                    state.Speed = MoveToward(state.Speed, 0.0, drag * deltaTime);

                double steer = Clamp(state.SteerRequest, -1.0, 1.0);
                if (Math.Abs(steer) > 1e-9)
                    state.YawSpeed = MoveToward(state.YawSpeed, steer * turnSpeed, turnAccel * deltaTime);
                else
                    state.YawSpeed = MoveToward(state.YawSpeed, 0.0, steerDrag * deltaTime);
            }

            state.Speed = Clamp(state.Speed, -maxSpeed, maxSpeed);
            state.YawSpeed = Clamp(state.YawSpeed, -turnSpeed, turnSpeed);
            state.ClearRequests();
        }

        /// <summary>Move a value toward a target by at most <paramref name="maxDelta"/>; never passes it.</summary>
        public static double MoveToward(double value, double target, double maxDelta)
        {
            if (maxDelta <= 0.0 || double.IsNaN(maxDelta))
                return value;
            if (value < target)
                return Math.Min(target, value + maxDelta);
            if (value > target)
                return Math.Max(target, value - maxDelta);
            return value;
        }

        private static double Clamp(double value, double low, double high)
        {
            if (value < low)
                return low;
            if (value > high)
                return high;
            return value;
        }
    }

    /// <summary>
    /// The pure half of the physics vehicle path (GTA2 §7, Part G): tuning precedence and the
    /// velocity / rotation a Rigidbody vehicle takes each tick.
    /// </summary>
    public static class VehiclePhysics
    {
        /// <summary>Tuning order: the drive line's value, then the component's, then the built-in default.</summary>
        public static double Tuning(double lineValue, double controllerValue, double fallback)
        {
            if (lineValue > 0.0 && !double.IsNaN(lineValue) && !double.IsInfinity(lineValue))
                return lineValue;
            if (controllerValue > 0.0 && !double.IsNaN(controllerValue) && !double.IsInfinity(controllerValue))
                return controllerValue;
            return fallback;
        }

        /// <summary>World velocity along <paramref name="forward"/> at <paramref name="speed"/>, keeping the body's Y.</summary>
        public static Vector3 Velocity(Vector3 forward, double speed, double keepY)
        {
            return new Vector3(forward.x * (float)speed, (float)keepY, forward.z * (float)speed);
        }

        /// <summary>Compose a rotation with a turn of <paramref name="yawDegrees"/> about world Y.
        /// Plain quaternion math, so the harness can run it without the engine.</summary>
        public static Quaternion Yaw(Quaternion rotation, double yawDegrees)
        {
            double half = yawDegrees * Math.PI / 360.0;
            float qy = (float)Math.Sin(half);
            float qw = (float)Math.Cos(half);
            float x = rotation.x, y = rotation.y, z = rotation.z, w = rotation.w;
            return new Quaternion(
                qw * x + qy * z,
                qw * y + qy * w,
                qw * z - qy * x,
                qw * w - qy * y);
        }
    }

    /// <summary>
    /// The control rule for `set my control "vehicle"` (GTA2 §7, Part F): which sheet the drive
    /// words act on, and how a control name is normalized.
    /// </summary>
    public static class VehicleControlRule
    {
        public const string Normal = "normal";
        public const string Vehicle = "vehicle";

        /// <summary>`"vehicle"` (any case, trimmed) stays `vehicle`; everything else is `normal`.</summary>
        public static string Normalize(string mode)
        {
            return mode != null && string.Equals(mode.Trim(), Vehicle, StringComparison.OrdinalIgnoreCase)
                ? Vehicle
                : Normal;
        }

        /// <summary>The own sheet under normal control; the vehicle's sheet under vehicle control (null when not in a vehicle).</summary>
        public static SheetInstance DriveSheet(string control, bool inVehicle, SheetInstance ownSheet, SheetInstance vehicleSheet)
        {
            if (Normalize(control) != Vehicle)
                return ownSheet;
            return inVehicle ? vehicleSheet : null;
        }
    }

    /// <summary>
    /// Seat and exit offsets for `enter` / `exit` (GTA2 §7, Part D). Pure numbers in the
    /// vehicle's local frame: the driver sits at the centre, passengers sit 0.8 m left, then
    /// right, then the back row. Exit steps 1.2 m out to the vehicle's right.
    /// </summary>
    public static class VehicleSeats
    {
        public const float SeatSide = 0.8f;
        public const float SeatRow = 0.9f;
        public const float ExitSide = 1.2f;

        /// <summary>Local seat offset: driver at the centre; passenger 0 left-front, 1 right-front, 2 left-back, ...</summary>
        public static Vector3 Offset(bool driver, int passengerIndex)
        {
            if (driver || passengerIndex < 0)
                return new Vector3(0f, 0f, 0f);
            float side = passengerIndex % 2 == 0 ? -1f : 1f;
            float row = passengerIndex / 2;
            return new Vector3(side * SeatSide, 0f, -row * SeatRow);
        }

        /// <summary>Local exit point: 1.2 m to the vehicle's right.</summary>
        public static Vector3 ExitOffset()
        {
            return new Vector3(ExitSide, 0f, 0f);
        }
    }
}
