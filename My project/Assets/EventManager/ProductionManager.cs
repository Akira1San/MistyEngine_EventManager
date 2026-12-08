using System;
using System.Collections.Generic;
using Game;

namespace Game
{
    /// <summary>One unit in a building's training queue.</summary>
    public class ProductionOrder
    {
        public string Unit = "";
        /// <summary>Seconds the unit takes to train; <c>set build time</c> can change it.</summary>
        public double Duration;
        public double Elapsed;
        /// <summary>The player bank this unit was charged against (0-based), as research keeps.</summary>
        public int Player;
        /// <summary>Exactly what each resource bank lost when the unit was queued, so a cancel can
        /// refund it (<c>TrainingRefund</c>). Empty for a unit with no declared cost.</summary>
        public readonly Dictionary<string, double> Paid =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What <see cref="ProductionManager.Enqueue(EventVariables, global::EventRuntime, object, string, string, int)"/> decided.</summary>
    public enum ProductionStartResult
    {
        /// <summary>The unit joined the queue and its cost was paid.</summary>
        Started,
        /// <summary>No building, or no unit name.</summary>
        Invalid,
        /// <summary>The queue is at its cap.</summary>
        QueueFull,
        /// <summary>The building's player bank cannot pay the unit's declared cost.</summary>
        CannotAfford,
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
    /// RTS production queues (13.7d, port of Flax <c>Runtime/ProductionManager.cs</c>): a
    /// per-building training queue, the caps, and the start / finish / empty edges the tick raises.
    ///
    /// Nothing here spawns the trained unit — Flax left that to the training sheet, and so does
    /// this port: `when Barracks finishes training Marine` is the line that puts a Marine in the
    /// world, which keeps spawning a sheet concern exactly as `spawn` already is.
    ///
    /// Pure logic with no engine types except the runtime it raises pushes through, so the harness
    /// drives it directly. Seconds are seconds: Flax had no time unit to convert.
    /// </summary>
    public class ProductionManager
    {
        /// <summary>Seconds a unit takes when no build-time variable says otherwise.</summary>
        public const double DefaultBuildTime = 5.0;

        /// <summary>Global that overrides <see cref="DefaultBuildTime"/> for every unit.</summary>
        public const string DefaultBuildTimeVariable = "ProductionBuildTime";

        /// <summary>How many orders one building's queue holds when no cap variable says otherwise.</summary>
        public const double DefaultQueueCap = 5;

        /// <summary>Global that overrides <see cref="DefaultQueueCap"/> for every building.</summary>
        public const string DefaultQueueCapVariable = "ProductionQueueCap";

        /// <summary>The mirrored local <c>set build time</c> writes, read back as `my build time`.</summary>
        public const string TimeVariable = "build time";

        /// <summary>Global that scales a cancelled unit's refund: 1 is a full refund, 0 none
        /// (clamped), the same knob research uses as <c>ResearchRefund</c>.</summary>
        public const string RefundVariable = "TrainingRefund";

        private readonly Dictionary<object, ProductionQueue> _queues = new Dictionary<object, ProductionQueue>();
        /// <summary>Buildings whose work is on hold (a lifted-off building, 27c-4). A paused queue
        /// keeps its orders and its elapsed time; it just stops advancing.</summary>
        private readonly HashSet<object> _paused = new HashSet<object>();
        private double _lastTime;
        private bool _hasTime;

        /// <summary>True when this actor has ever been used as a production building, even after
        /// its queue drained. That is what `me has build queue` reports.</summary>
        public bool HasQueue(object building)
        {
            return building != null && _queues.ContainsKey(building);
        }

        public int QueueCount(object building)
        {
            return building != null && _queues.TryGetValue(building, out ProductionQueue queue) ? queue.Items.Count : 0;
        }

        /// <summary>True when nothing is being trained; a building that never trained anything also
        /// counts as idle.</summary>
        public bool IsIdle(object building)
        {
            return building == null || !_queues.TryGetValue(building, out ProductionQueue queue) || queue.IsEmpty;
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

        /// <summary>Seconds the current order still needs, or 0 when the queue is empty.</summary>
        public double RemainingOf(object building)
        {
            if (building == null || !_queues.TryGetValue(building, out ProductionQueue queue) || queue.Current == null)
                return 0;
            return Math.Max(0, queue.Current.Duration - queue.Current.Elapsed);
        }

        /// <summary>How long the current order takes in total (what `my train time` reads), or 0.</summary>
        public double CurrentDurationOf(object building)
        {
            if (building == null || !_queues.TryGetValue(building, out ProductionQueue queue) || queue.Current == null)
                return 0;
            return Math.Max(0, queue.Current.Duration);
        }

        /// <summary>
        /// The queue cap for one building: <c>&lt;Building&gt;QueueCap</c>, then
        /// <see cref="DefaultQueueCapVariable"/>, then <see cref="DefaultQueueCap"/> — the same
        /// data-first order the build time uses, so a game tunes both the same way.
        /// </summary>
        public static double ResolveQueueCap(EventVariables variables, string buildingName)
        {
            if (!string.IsNullOrEmpty(buildingName) &&
                TryNumber(variables, buildingName + "QueueCap", out double cap))
                return Math.Max(0, cap);
            if (TryNumber(variables, DefaultQueueCapVariable, out cap))
                return Math.Max(0, cap);
            return DefaultQueueCap;
        }

        /// <summary>The queue cap of the building <paramref name="building"/> trains at.</summary>
        public double QueueCapOf(EventVariables variables, object building)
        {
            string name = building != null && _queues.TryGetValue(building, out ProductionQueue queue)
                ? queue.Building
                : "";
            return ResolveQueueCap(variables, name);
        }

        /// <summary>True while the building's queue has room for one more order — what
        /// `queue has room` asks, so a card's Train button and its hotkey share one gate.</summary>
        public bool CanEnqueue(EventVariables variables, object building)
        {
            return building != null && QueueCount(building) < QueueCapOf(variables, building);
        }

        /// <summary>
        /// The gate a Train button and the `train` verb share (13.7d): the queue has room and the
        /// player's bank covers the unit's declared cost — exactly the two reasons
        /// <see cref="Enqueue(EventVariables, global::EventRuntime, object, string, string, int)"/>
        /// refuses with, asked in the same order. <paramref name="buildingName"/> is the template
        /// name the cap is keyed by, so a building that never queued anything still reads its own
        /// `&lt;Building&gt;QueueCap`.
        /// </summary>
        public bool CanStart(EventVariables variables, object building, string buildingName,
                             string unit, int player)
        {
            if (building == null || string.IsNullOrEmpty(unit))
                return false;
            if (QueueCount(building) >= ResolveQueueCap(variables, buildingName))
                return false;
            return CanPay(variables, player, unit);
        }

        /// <summary>
        /// Adds <paramref name="unit"/> to the building's queue. Starting a unit on an idle queue
        /// raises <c>TrainingStarted</c> immediately; the completion edge comes from
        /// <see cref="Tick"/>. Returns false when the order was refused, which today only happens
        /// at the queue cap.
        /// </summary>
        public bool Enqueue(EventVariables variables, global::EventRuntime runtime, object building,
                            string buildingName, string unit)
        {
            return Enqueue(variables, runtime, building, buildingName, unit, 0) == ProductionStartResult.Started;
        }

        /// <summary>
        /// Adds <paramref name="unit"/> to the building's queue, charging the unit's cost through
        /// <paramref name="player"/>'s bank up front (13.7d) so a cancel can refund it and the same
        /// stockpile cannot pay for two units. The price is <c>&lt;Unit&gt;&lt;Resource&gt;Cost</c>
        /// (default resource Minerals), read through <see cref="ResourceManager.CostsOf"/>, so a
        /// unit with no cost row is still free. Mirrors research's charge/refund pair.
        /// </summary>
        public ProductionStartResult Enqueue(EventVariables variables, global::EventRuntime runtime,
                                             object building, string buildingName, string unit, int player)
        {
            if (building == null || string.IsNullOrEmpty(unit))
                return ProductionStartResult.Invalid;
            ProductionQueue queue = EnsureQueue(building, buildingName);
            if (queue.Items.Count >= QueueCapOf(variables, building))
                return ProductionStartResult.QueueFull;

            int owner = player < 0 ? 0 : player;
            List<(string Resource, double Amount)> costs = ResourceManager.CostsOf(variables, unit);
            if (!CanPay(variables, owner, costs))
                return ProductionStartResult.CannotAfford;

            double duration = queue.DefaultDuration ?? ResolveBuildTime(variables, unit, queue.Building);
            var order = new ProductionOrder { Unit = unit, Duration = Math.Max(0, duration), Player = owner };
            Pay(variables, owner, costs, order);
            queue.Items.Add(order);
            if (queue.Items.Count == 1)
                RaiseStarted(runtime, building, queue, unit);
            return ProductionStartResult.Started;
        }

        /// <summary>
        /// Whether that player's bank covers the unit's declared cost. Public so the `train` verb can
        /// say "costs more than the bank holds" instead of reporting a full queue, and so a command
        /// card can grey its button out with the same answer.
        /// </summary>
        public static bool CanPay(EventVariables variables, int player, string unit)
        {
            return CanPay(variables, player, ResourceManager.CostsOf(variables, unit));
        }

        private static bool CanPay(EventVariables variables, int player,
                                   List<(string Resource, double Amount)> costs)
        {
            for (int i = 0; i < costs.Count; i++)
            {
                if (costs[i].Amount <= 0)
                    continue;
                // The banks are 1-based (`Player1 Minerals` is the bare global), as research's are.
                if (ResourceManager.BankValue(variables, player + 1, costs[i].Resource) < costs[i].Amount)
                    return false;
            }
            return true;
        }

        /// <summary>Spends the price and keeps exactly what each bank lost on the order.</summary>
        private static void Pay(EventVariables variables, int player,
                                List<(string Resource, double Amount)> costs, ProductionOrder order)
        {
            for (int i = 0; i < costs.Count; i++)
            {
                (string resource, double amount) = costs[i];
                if (amount <= 0)
                    continue;
                ResourceManager.WriteBank(variables, player + 1, resource,
                    ResourceManager.BankValue(variables, player + 1, resource) - amount);
                order.Paid[resource] = amount;
            }
        }

        /// <summary>
        /// Returns what the cancelled unit cost, scaled by <c>TrainingRefund</c> (1 is a full refund,
        /// 0 refunds nothing) — the same knob and the same clamp research uses.
        /// </summary>
        public static void Refund(EventVariables variables, ProductionOrder order)
        {
            if (variables == null || order == null || order.Paid.Count == 0)
                return;
            double factor = 1;
            if (variables.HasGlobal(RefundVariable))
                factor = variables.GetGlobal(RefundVariable).AsNumber();
            factor = factor < 0 ? 0 : factor > 1 ? 1 : factor;
            if (factor <= 0)
                return;
            foreach (KeyValuePair<string, double> pair in order.Paid)
                ResourceManager.WriteBank(variables, order.Player + 1, pair.Key,
                    ResourceManager.BankValue(variables, order.Player + 1, pair.Key) + pair.Value * factor);
        }

        /// <summary>
        /// Adds a ready-made order (a spawn's own timer, or a test): the same queue, without a
        /// duration lookup. Starting an idle queue raises <c>TrainingStarted</c>.
        /// </summary>
        public bool EnqueueOrder(global::EventRuntime runtime, object building, string buildingName,
                                 ProductionOrder order)
        {
            if (building == null || order == null || string.IsNullOrEmpty(order.Unit))
                return false;
            ProductionQueue queue = EnsureQueue(building, buildingName);
            bool starts = queue.Items.Count == 0;
            queue.Items.Add(order);
            if (starts)
                RaiseStarted(runtime, building, queue, order.Unit);
            return true;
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
        /// current order's duration, else 0 when nothing is queued. <see cref="ResolveBuildTime"/>
        /// is the data-driven number an order gets when it is enqueued.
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
        /// <see cref="DefaultBuildTime"/>.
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

        /// <summary>
        /// Cancels the matching order (case-insensitive unit name; an empty name means the current
        /// order). Cancelling the active unit starts the next one or raises
        /// <c>ProductionQueueEmpty</c> when that was the last order.
        /// </summary>
        public bool Cancel(global::EventRuntime runtime, object building, string unit)
        {
            return Cancel(null, runtime, building, unit);
        }

        /// <summary>
        /// Cancels the matching order (case-insensitive unit name; an empty name means the current
        /// order) and refunds what was paid for it, scaled by <see cref="RefundVariable"/>.
        /// Cancelling the active unit starts the next one or raises <c>ProductionQueueEmpty</c> when
        /// that was the last order.
        /// </summary>
        public bool Cancel(EventVariables variables, global::EventRuntime runtime, object building, string unit)
        {
            if (building == null || !_queues.TryGetValue(building, out ProductionQueue queue) || queue.IsEmpty)
                return false;
            int index = 0;
            if (!string.IsNullOrEmpty(unit))
            {
                index = -1;
                for (int i = 0; i < queue.Items.Count; i++)
                {
                    if (string.Equals(queue.Items[i].Unit, unit, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }
                if (index < 0)
                    return false;
            }
            ProductionOrder cancelled = queue.Items[index];
            queue.Items.RemoveAt(index);
            Refund(variables, cancelled);
            if (index != 0)
                return true;
            if (queue.Items.Count > 0)
                RaiseStarted(runtime, building, queue, queue.Items[0].Unit);
            else
                RaiseEmpty(runtime, building, queue);
            return true;
        }

        /// <summary>Holds or releases a building's training without dropping what it queued
        /// (`lift off` / `land`).</summary>
        public void SetPaused(object building, bool paused)
        {
            if (building == null)
                return;
            if (paused)
                _paused.Add(building);
            else
                _paused.Remove(building);
        }

        public bool IsPaused(object building)
        {
            return building != null && _paused.Contains(building);
        }

        /// <summary>
        /// Advances the active order by the time since the previous tick. Every finished unit
        /// raises <c>TrainingFinished</c>; the next queued unit raises <c>TrainingStarted</c>;
        /// draining the last unit raises <c>ProductionQueueEmpty</c>. Called from the runtime's
        /// tick, before the pushes are drained, so a sheet answers them the same frame.
        /// </summary>
        public void Tick(global::EventRuntime runtime, double time)
        {
            double delta = _hasTime ? Math.Max(0, time - _lastTime) : 0;
            _lastTime = time;
            _hasTime = true;
            if (delta <= 0 || _queues.Count == 0)
                return;

            List<(object Actor, ProductionQueue Queue, string Unit)> finished = null;
            List<(object Actor, ProductionQueue Queue, string Unit)> started = null;
            List<(object Actor, ProductionQueue Queue)> emptied = null;

            foreach (KeyValuePair<object, ProductionQueue> pair in _queues)
            {
                ProductionQueue queue = pair.Value;
                ProductionOrder order = queue.Current;
                if (order == null)
                    continue;
                // A lifted-off building's work waits: nothing is lost, no time passes.
                if (_paused.Contains(pair.Key))
                    continue;
                order.Elapsed += delta;
                if (order.Elapsed < order.Duration)
                    continue;

                queue.Items.RemoveAt(0);
                if (finished == null)
                    finished = new List<(object, ProductionQueue, string)>();
                finished.Add((pair.Key, queue, order.Unit));
                if (queue.Items.Count > 0)
                {
                    if (started == null)
                        started = new List<(object, ProductionQueue, string)>();
                    started.Add((pair.Key, queue, queue.Items[0].Unit));
                }
                else
                {
                    if (emptied == null)
                        emptied = new List<(object, ProductionQueue)>();
                    emptied.Add((pair.Key, queue));
                }
            }

            if (finished != null)
                for (int i = 0; i < finished.Count; i++)
                    RaiseFinished(runtime, finished[i].Actor, finished[i].Queue, finished[i].Unit);
            if (started != null)
                for (int i = 0; i < started.Count; i++)
                    RaiseStarted(runtime, started[i].Actor, started[i].Queue, started[i].Unit);
            if (emptied != null)
                for (int i = 0; i < emptied.Count; i++)
                    RaiseEmpty(runtime, emptied[i].Actor, emptied[i].Queue);
        }

        /// <summary>Forgets a destroyed building's queue and its pause state.</summary>
        public void Destroyed(object building)
        {
            if (building != null)
            {
                _queues.Remove(building);
                _paused.Remove(building);
            }
        }

        /// <summary>Clears every queue for a scene restart / new session.</summary>
        public void Reset()
        {
            _queues.Clear();
            _paused.Clear();
            _lastTime = 0;
            _hasTime = false;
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

        private static void RaiseStarted(global::EventRuntime runtime, object building, ProductionQueue queue, string unit)
        {
            runtime?.RaisePush(new PushSignal
            {
                Kind = TriggerKind.TrainingStarted,
                Name = unit,
                Other = building,
                Material = queue.Building,
            });
        }

        private static void RaiseFinished(global::EventRuntime runtime, object building, ProductionQueue queue, string unit)
        {
            runtime?.RaisePush(new PushSignal
            {
                Kind = TriggerKind.TrainingFinished,
                Name = unit,
                Other = building,
                Material = queue.Building,
            });
        }

        private static void RaiseEmpty(global::EventRuntime runtime, object building, ProductionQueue queue)
        {
            runtime?.RaisePush(new PushSignal
            {
                Kind = TriggerKind.ProductionQueueEmpty,
                Name = queue.Building,
                Other = building,
                Material = queue.Building,
            });
        }
    }
}
