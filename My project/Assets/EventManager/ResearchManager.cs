using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Game;

namespace Game
{
    /// <summary>One upgrade in a building's research queue.</summary>
    public class ResearchOrder
    {
        /// <summary>The upgrade as the sheet spelled it, for signals and warnings.</summary>
        public string Upgrade = "";
        /// <summary>The whitespace-free spelling, which is also the level global's suffix.</summary>
        public string LevelName = "";
        public double Duration;
        public double Elapsed;
        /// <summary>The player whose level the finished upgrade raises.</summary>
        public int Player;
        /// <summary>What was actually spent, per resource, so a cancel can refund exactly that.</summary>
        public Dictionary<string, double> Paid = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The research queue of one building, oldest order first.</summary>
    public class ResearchQueue
    {
        public string Building = "";
        /// <summary>The store the upgrade was ordered from, so the level global and the bank the
        /// tick touches are the ones the sheet that said `research` reads (Misty keeps a global
        /// table per sheet, Flax had one).</summary>
        public EventVariables Variables;
        public readonly List<ResearchOrder> Items = new List<ResearchOrder>();

        public bool IsEmpty { get { return Items.Count == 0; } }
        public ResearchOrder Current { get { return Items.Count > 0 ? Items[0] : null; } }
    }

    /// <summary>Why an upgrade could not be queued, so the caller can say which.</summary>
    public enum ResearchStartResult
    {
        Invalid,
        Started,
        WrongBuilding,
        AlreadyQueued,
        AtMaxLevel,
        CannotAfford,
    }

    /// <summary>One row of <c>Upgrades.events</c>.</summary>
    public class UpgradeData
    {
        public string Name = "";
        public double? Time;
        public double? Cost;
        /// <summary>The building allowed to research it; empty means any.</summary>
        public string Requires = "";
        public double MaxLevel = 1;
    }

    /// <summary>
    /// The research table, read from <c>Upgrades.events</c> (port of Flax <c>Runtime/ResearchManager.cs</c>'s
    /// <c>Upgrades</c> half): one row per upgrade, built from
    /// <c>set StimPackTime to 20</c> / <c>StimPackCost</c> / <c>StimPackRequires</c> /
    /// <c>StimPackMaxLevel</c> globals.
    /// </summary>
    public static class Upgrades
    {
        /// <summary>The data file's name, like <c>Matchups.events</c>.</summary>
        public const string FileName = "Upgrades";

        /// <summary>Seconds an upgrade takes when no time variable or file row says otherwise.</summary>
        public const double DefaultResearchTime = 20.0;

        /// <summary>Global that overrides every research time.</summary>
        public const string DefaultTimeVariable = "ResearchTime";

        /// <summary>Suffixes the data file uses, longest first so <c>MaxLevel</c> beats <c>Level</c>.</summary>
        private static readonly string[] Suffixes = { "MaxLevel", "Levels", "Requires", "Time", "Cost", "Level" };

        private static readonly Dictionary<string, UpgradeData> Rows =
            new Dictionary<string, UpgradeData>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Every upgrade the file declared, in file order.</summary>
        public static IReadOnlyList<UpgradeData> All
        {
            get
            {
                var rows = new List<UpgradeData>(Rows.Count);
                foreach (KeyValuePair<string, UpgradeData> pair in Rows)
                    rows.Add(pair.Value);
                return rows;
            }
        }

        /// <summary>The whitespace-free spelling used for globals and level names.</summary>
        public static string KeyOf(string upgrade)
        {
            if (string.IsNullOrWhiteSpace(upgrade))
                return "";
            if (Rows.TryGetValue(Key(upgrade), out UpgradeData row))
                return row.Name;
            var builder = new StringBuilder(upgrade.Length);
            foreach (char c in upgrade.Trim())
                if (!char.IsWhiteSpace(c))
                    builder.Append(c);
            return builder.ToString();
        }

        /// <summary>The upgrade's own name as authored/typed, used in signals and warnings.</summary>
        public static string DisplayName(string upgrade)
        {
            return string.IsNullOrWhiteSpace(upgrade) ? "" : upgrade.Trim();
        }

        /// <summary>The declared row, when the file has one.</summary>
        public static bool TryGet(string upgrade, out UpgradeData row)
        {
            row = null;
            return !string.IsNullOrWhiteSpace(upgrade) && Rows.TryGetValue(Key(upgrade), out row);
        }

        /// <summary>
        /// How long the upgrade takes: live <c>&lt;Upgrade&gt;Time</c>, then the file, then
        /// <c>&lt;Building&gt;ResearchTime</c>, then <c>ResearchTime</c>, then the default.
        /// </summary>
        public static double DurationOf(EventVariables variables, string upgrade, string building)
        {
            string name = KeyOf(upgrade);
            if (TryNumber(variables, name + "Time", out double seconds))
                return Math.Max(0, seconds);
            if (TryGet(upgrade, out UpgradeData row) && row.Time.HasValue)
                return Math.Max(0, row.Time.Value);
            if (!string.IsNullOrEmpty(building) && TryNumber(variables, building + "ResearchTime", out seconds))
                return Math.Max(0, seconds);
            if (TryNumber(variables, DefaultTimeVariable, out seconds))
                return Math.Max(0, seconds);
            return DefaultResearchTime;
        }

        /// <summary>The cost the file declares for the default cost resource (0 when none).</summary>
        public static double DeclaredCostOf(string upgrade)
        {
            return TryGet(upgrade, out UpgradeData row) && row.Cost.HasValue
                ? Math.Max(0, row.Cost.Value)
                : 0;
        }

        /// <summary>The building that may research this upgrade (empty for any building).</summary>
        public static string RequiresOf(string upgrade)
        {
            return TryGet(upgrade, out UpgradeData row) ? row.Requires : "";
        }

        /// <summary>Highest level research may reach; 0 means unlimited, and a row nobody wrote
        /// defaults to a single level.</summary>
        public static double MaxLevelOf(string upgrade)
        {
            if (!TryGet(upgrade, out UpgradeData row))
                return 1;
            return row.MaxLevel <= 0 ? 0 : row.MaxLevel;
        }

        /// <summary>
        /// Reads the rows out of <c>Upgrades.events</c>. Called once per load/reload by the
        /// bridge; pass <c>null</c> to forget the file and leave every scene untouched.
        /// </summary>
        public static void LoadData(ProgramFile file)
        {
            Rows.Clear();
            DataFile.ForEachLiteral(file, (name, value) =>
            {
                if (!TrySplit(name, out string upgrade, out string field))
                    return;
                string key = Key(upgrade);
                if (!Rows.TryGetValue(key, out UpgradeData row))
                {
                    row = new UpgradeData { Name = upgrade };
                    Rows[key] = row;
                }

                switch (field)
                {
                    case "Time":
                        row.Time = value.AsNumber();
                        break;
                    case "Cost":
                        row.Cost = value.AsNumber();
                        break;
                    case "Requires":
                        row.Requires = value.AsText();
                        break;
                    case "MaxLevel":
                    case "Levels":
                    case "Level":
                        row.MaxLevel = value.AsNumber();
                        break;
                }
            });
        }

        /// <summary>Forgets the file; the tests and a reload with no file both use this.</summary>
        public static void Reset()
        {
            Rows.Clear();
        }

        /// <summary>Splits <c>StimPackTime</c> into <c>StimPack</c> and <c>Time</c>.</summary>
        public static bool TrySplit(string variable, out string name, out string field)
        {
            name = "";
            field = "";
            if (string.IsNullOrWhiteSpace(variable))
                return false;
            foreach (string suffix in Suffixes)
            {
                if (variable.Length <= suffix.Length ||
                    !variable.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    continue;
                name = variable.Substring(0, variable.Length - suffix.Length);
                field = suffix == "Level" ? "Levels" : suffix;
                return name.Trim().Length > 0;
            }
            return false;
        }

        private static bool TryNumber(EventVariables variables, string name, out double value)
        {
            value = 0;
            if (variables == null || string.IsNullOrEmpty(name) || !variables.HasGlobal(name))
                return false;
            value = variables.GetGlobal(name).AsNumber();
            return true;
        }

        private static string Key(string name)
        {
            var builder = new StringBuilder(name == null ? 0 : name.Length);
            if (!string.IsNullOrEmpty(name))
                foreach (char c in name)
                    if (!char.IsWhiteSpace(c))
                        builder.Append(c);
            return builder.ToString();
        }
    }

    /// <summary>
    /// RTS research queues (13.7d, port of Flax <c>Runtime/ResearchManager.cs</c>): a per-building
    /// upgrade queue that mirrors <see cref="ProductionManager"/> — start / finish / empty edges, a
    /// cancel that refunds, progress a HUD can bind, and costs charged up front through
    /// <see cref="ResourceManager"/> against the building owner's bank.
    ///
    /// Finishing applies the upgrade through <see cref="Tech"/>: <c>Player2 StimPack</c> goes up by
    /// one, so an upgrade researched by one side never raises the other's tech. A scene that never
    /// writes `research` keeps every existing sheet's hand-rolled `wait` upgrade working.
    ///
    /// Pure logic with no engine types except the runtime it raises pushes through.
    /// </summary>
    public class ResearchManager
    {
        /// <summary>How much of what was paid comes back on a cancel; 1 is a full refund.</summary>
        public const string RefundVariable = "ResearchRefund";

        /// <summary>0–100 progress written on the building while it researches (`my research progress`).</summary>
        public const string ProgressVariable = "research progress";

        /// <summary>The upgrade being researched, written on the building (`my research name`).</summary>
        public const string NameVariable = "research name";

        private readonly Dictionary<object, ResearchQueue> _queues = new Dictionary<object, ResearchQueue>();
        /// <summary>Buildings whose research is on hold — a lifted-off building (27c-4).</summary>
        private readonly HashSet<object> _paused = new HashSet<object>();
        private double _lastTime;
        private bool _hasTime;

        /// <summary>True when this actor has ever been used to research, even after its queue
        /// drained.</summary>
        public bool HasQueue(object building)
        {
            return building != null && _queues.ContainsKey(building);
        }

        public int QueueCount(object building)
        {
            return building != null && _queues.TryGetValue(building, out ResearchQueue queue) ? queue.Items.Count : 0;
        }

        /// <summary>True when nothing is being researched. A building that never researched also
        /// counts as idle; <see cref="HasQueue"/> tells the two apart.</summary>
        public bool IsIdle(object building)
        {
            return building == null || !_queues.TryGetValue(building, out ResearchQueue queue) || queue.IsEmpty;
        }

        public string CurrentUpgrade(object building)
        {
            return building != null && _queues.TryGetValue(building, out ResearchQueue queue) && queue.Current != null
                ? queue.Current.Upgrade
                : "";
        }

        /// <summary>True when that upgrade is already waiting in this building's queue.</summary>
        public bool IsQueued(object building, string upgrade)
        {
            if (building == null || !_queues.TryGetValue(building, out ResearchQueue queue))
                return false;
            string wanted = Upgrades.KeyOf(upgrade);
            for (int i = 0; i < queue.Items.Count; i++)
                if (string.Equals(Upgrades.KeyOf(queue.Items[i].Upgrade), wanted, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>Seconds the active upgrade still needs, or 0 when the queue is empty.</summary>
        public double Remaining(object building)
        {
            if (building == null || !_queues.TryGetValue(building, out ResearchQueue queue) || queue.Current == null)
                return 0;
            return Math.Max(0, queue.Current.Duration - queue.Current.Elapsed);
        }

        /// <summary>Alias of <see cref="Remaining"/>, named like the production manager's reader.</summary>
        public double RemainingOf(object building)
        {
            return Remaining(building);
        }

        /// <summary>Active research progress 0–100 (0 when idle), the scale
        /// <c>ConstructionManager.ProgressOf</c> uses.</summary>
        public double ProgressOf(object building)
        {
            if (building == null || !_queues.TryGetValue(building, out ResearchQueue queue) || queue.Current == null)
                return 0;
            ResearchOrder order = queue.Current;
            if (order.Duration <= 0)
                return 100;
            double percent = order.Elapsed / order.Duration * 100;
            return percent < 0 ? 0 : percent > 100 ? 100 : percent;
        }

        /// <summary>
        /// The gate a Research button and the `research` verb share: the right building, not already
        /// queued, below its top level, and the player's bank covers its price — the four refusals
        /// <see cref="Enqueue"/> gives, in the same order. The button must not ask
        /// `can afford &lt;name&gt;`, which reads the sheet's own stockpile globals while the verb
        /// spends the player bank.
        /// </summary>
        public bool CanResearch(EventVariables variables, object building, string buildingName,
                                string upgrade, int player)
        {
            if (building == null || string.IsNullOrWhiteSpace(upgrade))
                return false;
            int owner = player < 0 ? 0 : player;

            string requires = Upgrades.RequiresOf(upgrade);
            if (requires.Length > 0 &&
                !string.Equals(requires.Trim(), buildingName, StringComparison.OrdinalIgnoreCase))
                return false;

            if (IsQueued(building, upgrade))
                return false;

            double maxLevel = Upgrades.MaxLevelOf(upgrade);
            if (maxLevel > 0 && Tech.LevelOf(variables, owner, Upgrades.KeyOf(upgrade)) >= maxLevel)
                return false;

            return CanPay(variables, owner, ResolveCosts(variables, upgrade));
        }

        /// <summary>
        /// Adds <paramref name="upgrade"/> to the building's queue, charging its cost up front so a
        /// cancel can refund and the bank cannot be spent twice. Starting an idle building raises
        /// <c>ResearchStarted</c> immediately; <see cref="Tick"/> raises the finish.
        /// </summary>
        public ResearchStartResult Enqueue(EventVariables variables, global::EventRuntime runtime, object building,
                                           string buildingName, string upgrade, int player)
        {
            if (building == null || string.IsNullOrWhiteSpace(upgrade))
                return ResearchStartResult.Invalid;

            ResearchQueue queue = EnsureQueue(building, buildingName);
            if (variables != null)
                queue.Variables = variables;
            string display = Upgrades.DisplayName(upgrade);
            string levelName = Upgrades.KeyOf(upgrade);

            string requires = Upgrades.RequiresOf(upgrade);
            if (requires.Length > 0 &&
                !string.Equals(requires.Trim(), queue.Building, StringComparison.OrdinalIgnoreCase))
                return ResearchStartResult.WrongBuilding;

            if (IsQueued(building, upgrade))
                return ResearchStartResult.AlreadyQueued;

            double maxLevel = Upgrades.MaxLevelOf(upgrade);
            if (maxLevel > 0 && Tech.LevelOf(variables, player, levelName) >= maxLevel)
                return ResearchStartResult.AtMaxLevel;

            List<(string Resource, double Amount)> costs = ResolveCosts(variables, upgrade);
            if (!CanPay(variables, player, costs))
                return ResearchStartResult.CannotAfford;

            var order = new ResearchOrder
            {
                Upgrade = display,
                LevelName = levelName,
                Duration = Upgrades.DurationOf(variables, upgrade, queue.Building),
                Player = player < 0 ? 0 : player,
            };
            order.Paid = Pay(variables, player, costs);
            queue.Items.Add(order);
            if (queue.Items.Count == 1)
                RaiseStarted(runtime, building, queue, order);
            WriteProgress(variables, building, queue);
            return ResearchStartResult.Started;
        }

        /// <summary>
        /// Cancels the matching upgrade (case-insensitive; an empty name means the active one) and
        /// refunds what was paid for it, scaled by <c>ResearchRefund</c>. Cancelling the active
        /// order starts the next one or raises <c>ResearchQueueEmpty</c>.
        /// </summary>
        public bool Cancel(EventVariables variables, global::EventRuntime runtime, object building, string upgrade)
        {
            if (building == null || !_queues.TryGetValue(building, out ResearchQueue queue) || queue.IsEmpty)
                return false;

            int index = 0;
            if (!string.IsNullOrWhiteSpace(upgrade))
            {
                string wanted = Upgrades.KeyOf(upgrade);
                index = -1;
                for (int i = 0; i < queue.Items.Count; i++)
                    if (string.Equals(Upgrades.KeyOf(queue.Items[i].Upgrade), wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                if (index < 0)
                    return false;
            }

            ResearchOrder order = queue.Items[index];
            queue.Items.RemoveAt(index);
            Refund(variables, order);
            if (index == 0)
            {
                if (queue.Items.Count > 0)
                {
                    RaiseStarted(runtime, building, queue, queue.Items[0]);
                    WriteProgress(variables, building, queue);
                }
                else
                {
                    ClearProgress(variables, building);
                    RaiseEmpty(runtime, building, queue);
                }
            }
            return true;
        }

        /// <summary>Holds or releases a building's research without refunding or dropping anything
        /// it queued (<c>lift off</c> / <c>land</c>).</summary>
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

        /// <summary>Drops a destroyed building's queue without refunding or raising edges — the
        /// investment goes with the building, exactly like a lost training queue.</summary>
        public void Destroyed(object building)
        {
            if (building == null)
                return;
            _queues.Remove(building);
            _paused.Remove(building);
        }

        /// <summary>Clears every queue for a scene restart / new session.</summary>
        public void Reset()
        {
            _queues.Clear();
            _paused.Clear();
            _lastTime = 0;
            _hasTime = false;
        }

        /// <summary>
        /// Advances the active order by the time since the previous tick. A finished upgrade raises
        /// <c>ResearchFinished</c> after applying its level, the next order raises
        /// <c>ResearchStarted</c>, and draining the last one raises <c>ResearchQueueEmpty</c>.
        /// Called from the runtime's tick, before push signals are drained.
        /// </summary>
        public void Tick(global::EventRuntime runtime, double time)
        {
            double delta = _hasTime ? Math.Max(0, time - _lastTime) : 0;
            _lastTime = time;
            _hasTime = true;
            if (delta <= 0 || _queues.Count == 0)
                return;

            // Misty keeps one global table per sheet, so a queue is ticked against the store its
            // own `research` line ran on — that is the store the finishing sheet reads back.
            List<(object Actor, ResearchQueue Queue, ResearchOrder Order)> finished = null;
            List<(object Actor, ResearchQueue Queue, ResearchOrder Order)> started = null;
            List<(object Actor, ResearchQueue Queue)> emptied = null;

            foreach (KeyValuePair<object, ResearchQueue> pair in _queues)
            {
                ResearchQueue queue = pair.Value;
                ResearchOrder order = queue.Current;
                if (order == null)
                    continue;
                // A lifted-off building's research waits with its production (27c-4).
                if (_paused.Contains(pair.Key))
                    continue;
                order.Elapsed += delta;
                if (order.Elapsed < order.Duration)
                {
                    WriteProgress(queue.Variables, pair.Key, queue);
                    continue;
                }

                EventVariables variables = queue.Variables;
                queue.Items.RemoveAt(0);
                if (finished == null)
                    finished = new List<(object, ResearchQueue, ResearchOrder)>();
                finished.Add((pair.Key, queue, order));
                if (queue.Items.Count > 0)
                {
                    if (started == null)
                        started = new List<(object, ResearchQueue, ResearchOrder)>();
                    started.Add((pair.Key, queue, queue.Items[0]));
                }
                else
                {
                    if (emptied == null)
                        emptied = new List<(object, ResearchQueue)>();
                    emptied.Add((pair.Key, queue));
                }
            }

            if (finished != null)
                for (int i = 0; i < finished.Count; i++)
                    RaiseFinished(finished[i].Queue.Variables, runtime, finished[i].Actor,
                        finished[i].Queue, finished[i].Order);
            if (started != null)
                for (int i = 0; i < started.Count; i++)
                    RaiseStarted(runtime, started[i].Actor, started[i].Queue, started[i].Order);
            if (emptied != null)
                for (int i = 0; i < emptied.Count; i++)
                    RaiseEmpty(runtime, emptied[i].Actor, emptied[i].Queue);
        }

        private ResearchQueue EnsureQueue(object building, string buildingName)
        {
            if (!_queues.TryGetValue(building, out ResearchQueue queue))
            {
                queue = new ResearchQueue { Building = buildingName != null ? buildingName : "" };
                _queues[building] = queue;
            }
            else if (string.IsNullOrEmpty(queue.Building) && !string.IsNullOrEmpty(buildingName))
                queue.Building = buildingName;
            return queue;
        }

        /// <summary>Raises one player's level by one, never past the upgrade's cap.</summary>
        private static void ApplyLevel(EventVariables variables, ResearchOrder order)
        {
            if (variables == null || order == null)
                return;
            double current = Tech.LevelOf(variables, order.Player, order.LevelName);
            double next = current + 1;
            double maxLevel = Upgrades.MaxLevelOf(order.Upgrade);
            if (maxLevel > 0 && next > maxLevel)
                next = maxLevel;
            Tech.SetLevel(variables, order.Player, order.LevelName, next);
        }

        /// <summary>
        /// The upgrade's price: a live <c>&lt;Upgrade&gt;&lt;Resource&gt;Cost</c> global per resource,
        /// plus the file's declared <c>Cost</c> when the default resource has no live price.
        /// </summary>
        private static List<(string Resource, double Amount)> ResolveCosts(EventVariables variables, string upgrade)
        {
            string name = Upgrades.KeyOf(upgrade);
            List<(string Resource, double Amount)> costs = ResourceManager.CostsOf(variables, name);
            double declared = Upgrades.DeclaredCostOf(upgrade);
            if (declared <= 0)
                return costs;

            string defaultResource = ResourceManager.DefaultCostName;
            for (int i = 0; i < costs.Count; i++)
                if (string.Equals(costs[i].Resource, defaultResource, StringComparison.OrdinalIgnoreCase))
                    return costs;

            costs.Add((defaultResource, declared));
            return costs;
        }

        private static bool CanPay(EventVariables variables, int player, List<(string Resource, double Amount)> costs)
        {
            for (int i = 0; i < costs.Count; i++)
            {
                if (costs[i].Amount <= 0)
                    continue;
                // `ResourceManager`'s banks are 1-based (`Player1 Minerals` is the bare global), so
                // the 0-based player index the level globals use shifts by one here.
                if (ResourceManager.BankValue(variables, player + 1, costs[i].Resource) < costs[i].Amount)
                    return false;
            }
            return true;
        }

        /// <summary>Spends the price and returns exactly what each bank lost.</summary>
        private static Dictionary<string, double> Pay(EventVariables variables, int player,
                                                     List<(string Resource, double Amount)> costs)
        {
            var paid = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < costs.Count; i++)
            {
                (string resource, double amount) = costs[i];
                if (amount <= 0)
                    continue;
                ResourceManager.WriteBank(variables, player + 1, resource,
                    ResourceManager.BankValue(variables, player + 1, resource) - amount);
                paid[resource] = amount;
            }
            return paid;
        }

        private static void Refund(EventVariables variables, ResearchOrder order)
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

        private static void WriteProgress(EventVariables variables, object building, ResearchQueue queue)
        {
            if (variables == null || building == null || queue.Current == null)
                return;
            double percent = queue.Current.Duration <= 0
                ? 100
                : Math.Max(0, Math.Min(100, queue.Current.Elapsed / queue.Current.Duration * 100));
            variables.SetLocal(building, ProgressVariable, ValueBox.OfNumber(percent));
            variables.SetLocal(building, NameVariable, ValueBox.OfText(queue.Current.Upgrade));
        }

        private static void ClearProgress(EventVariables variables, object building)
        {
            if (variables == null || building == null)
                return;
            variables.SetLocal(building, ProgressVariable, ValueBox.OfNumber(0));
            variables.SetLocal(building, NameVariable, ValueBox.OfText(""));
        }

        private static void RaiseStarted(global::EventRuntime runtime, object building, ResearchQueue queue, ResearchOrder order)
        {
            runtime?.RaisePush(new PushSignal
            {
                Kind = TriggerKind.ResearchStarted,
                Name = order.Upgrade,
                Other = building,
                Material = queue.Building,
            });
        }

        private static void RaiseFinished(EventVariables variables, global::EventRuntime runtime, object building,
                                          ResearchQueue queue, ResearchOrder order)
        {
            ApplyLevel(variables, order);
            if (queue.IsEmpty)
                ClearProgress(variables, building);
            else
                WriteProgress(variables, building, queue);
            runtime?.RaisePush(new PushSignal
            {
                Kind = TriggerKind.ResearchFinished,
                Name = order.Upgrade,
                Other = building,
                Material = queue.Building,
            });
        }

        private static void RaiseEmpty(global::EventRuntime runtime, object building, ResearchQueue queue)
        {
            runtime?.RaisePush(new PushSignal
            {
                Kind = TriggerKind.ResearchQueueEmpty,
                Name = queue.Building,
                Other = building,
                Material = queue.Building,
            });
        }
    }
}
