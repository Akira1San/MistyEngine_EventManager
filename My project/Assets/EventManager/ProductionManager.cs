using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>One unit in a building's training queue.</summary>
    public class ProductionOrder
    {
        public string Unit = "";
        /// <summary>Seconds the unit takes to train; <c>set build time</c> can change it.</summary>
        public double Duration;
        public double Elapsed;
    }

    /// <summary>The training queue of one building, oldest order first.</summary>
    public class ProductionQueue
    {
        public string Building = "";
        public readonly List<ProductionOrder> Items = new List<ProductionOrder>();
        /// <summary>An explicit <c>set build time</c> for future orders, or null to use data.</summary>
        public double? DefaultDuration;

        public bool IsEmpty { get { return Items.Count == 0; } }
        public ProductionOrder Current { get { return Items.Count > 0 ? Items[0] : null; } }
    }

    /// <summary>
    /// RTS production queues (13.7d, port of Flax <c>Runtime/ProductionManager.cs</c>). This slice
    /// ports the queue container and the build-time half — the state <c>set build time</c> writes
    /// and <c>my build time</c> reads. The training half (<c>train</c> / <c>cancel</c> actually
    /// starting units, the tick that finishes them, and the start/finish/empty pushes) is the next
    /// slice of 13.7d, so nothing here spawns anything.
    ///
    /// Pure logic with no engine types, so the harness drives it directly. Seconds are seconds:
    /// Flax had no time unit to convert.
    /// </summary>
    public class ProductionManager
    {
        /// <summary>Seconds a unit takes when no build-time variable says otherwise.</summary>
        public const double DefaultBuildTime = 5.0;

        /// <summary>Global that overrides <see cref="DefaultBuildTime"/> for every unit.</summary>
        public const string DefaultBuildTimeVariable = "ProductionBuildTime";

        /// <summary>The mirrored local <c>set build time</c> writes, read back as `my build time`.</summary>
        public const string TimeVariable = "build time";

        private readonly Dictionary<object, ProductionQueue> _queues = new Dictionary<object, ProductionQueue>();

        /// <summary>True when this actor has ever been used as a production building.</summary>
        public bool HasQueue(object building)
        {
            return building != null && _queues.ContainsKey(building);
        }

        public int QueueCount(object building)
        {
            return building != null && _queues.TryGetValue(building, out ProductionQueue queue) ? queue.Items.Count : 0;
        }

        public string CurrentUnit(object building)
        {
            return building != null && _queues.TryGetValue(building, out ProductionQueue queue) && queue.Current != null
                ? queue.Current.Unit
                : "";
        }

        /// <summary>The template name the queue was created for, or "" when there is no queue.</summary>
        public string BuildingOf(object building)
        {
            return building != null && _queues.TryGetValue(building, out ProductionQueue queue) ? queue.Building : "";
        }

        /// <summary>
        /// <c>set build time to &lt;n&gt; seconds</c>: stores the default for later orders and
        /// changes the current order's duration. With no queue yet the value still sticks, so a
        /// building can be tuned before its first <c>train</c>. Mirrored as <c>my build time</c>.
        /// </summary>
        public void SetBuildTime(EventVariables variables, object building, string buildingName, double seconds)
        {
            if (building == null)
                return;
            ProductionQueue queue = EnsureQueue(building, buildingName);
            seconds = Math.Max(0, seconds);
            queue.DefaultDuration = seconds;
            if (queue.Current != null)
                queue.Current.Duration = seconds;
            variables?.SetLocal(building, TimeVariable, ValueBox.OfNumber(seconds));
        }

        /// <summary>
        /// The time the building will take next: its explicit <c>set build time</c>, else the
        /// current order's duration, else 0 when nothing is queued. This is the read-back 13.7d's
        /// command card shows; <see cref="ResolveBuildTime"/> is the data-driven number an order
        /// gets when it is enqueued.
        /// </summary>
        public double BuildTimeOf(object building)
        {
            if (building == null || !_queues.TryGetValue(building, out ProductionQueue queue))
                return 0;
            if (queue.DefaultDuration.HasValue)
                return Math.Max(0, queue.DefaultDuration.Value);
            return queue.Current != null ? Math.Max(0, queue.Current.Duration) : 0;
        }

        /// <summary>
        /// The data-driven training time: <c>&lt;Unit&gt;BuildTime</c>, then
        /// <c>&lt;Building&gt;BuildTime</c>, then <see cref="DefaultBuildTimeVariable"/>, then
        /// <see cref="DefaultBuildTime"/> — the same data-first order the queue cap uses.
        /// </summary>
        public static double ResolveBuildTime(EventVariables variables, string unit, string buildingName)
        {
            if (!string.IsNullOrEmpty(unit) && TryNumber(variables, unit + "BuildTime", out double seconds))
                return Math.Max(0, seconds);
            if (!string.IsNullOrEmpty(buildingName) && TryNumber(variables, buildingName + "BuildTime", out seconds))
                return Math.Max(0, seconds);
            if (TryNumber(variables, DefaultBuildTimeVariable, out seconds))
                return Math.Max(0, seconds);
            return DefaultBuildTime;
        }

        /// <summary>Forgets a destroyed building's queue.</summary>
        public void Destroyed(object building)
        {
            if (building != null)
                _queues.Remove(building);
        }

        /// <summary>Clears every queue for a scene restart / new session.</summary>
        public void Reset()
        {
            _queues.Clear();
        }

        private ProductionQueue EnsureQueue(object building, string buildingName)
        {
            if (!_queues.TryGetValue(building, out ProductionQueue queue))
            {
                queue = new ProductionQueue { Building = buildingName != null ? buildingName : "" };
                _queues[building] = queue;
            }
            else if (!string.IsNullOrEmpty(buildingName))
                queue.Building = buildingName;
            return queue;
        }

        private static bool TryNumber(EventVariables variables, string name, out double value)
        {
            value = 0;
            if (variables == null || !variables.HasGlobal(name))
                return false;
            value = variables.GetGlobal(name).AsNumber();
            return true;
        }
    }
}
