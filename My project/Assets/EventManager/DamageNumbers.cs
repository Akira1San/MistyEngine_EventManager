using System;
using System.Collections.Generic;
using System.Globalization;

namespace Game
{
    /// <summary>
    /// One damage number in flight (port of Flax <c>Runtime/DamageNumbers.cs</c>, Task 37 F15):
    /// where the hit landed, how much health the victim actually lost, and how far through its
    /// short life it is. Pure numbers — the runtime owns the scene labels that draw it, so this
    /// model is testable without a scene.
    /// </summary>
    public class DamageNumber
    {
        /// <summary>Health the victim lost (already through resistance, armour and shield).</summary>
        public double Amount;

        /// <summary>The world spot it pops over — the victim's position, a little above its feet.</summary>
        public double X;
        public double Y;
        public double Z;

        /// <summary>Seconds since it popped.</summary>
        public double Age;

        /// <summary>How long it stays up, in seconds.</summary>
        public double Lifetime = DamageNumbers.DefaultLifetime;

        /// <summary>Metres it drifts up over its whole life.</summary>
        public double Rise = DamageNumbers.DefaultRise;

        /// <summary>True when the hit crit, so the painter can tint it differently.</summary>
        public bool Critical;

        /// <summary>True once it has lived its whole life.</summary>
        public bool Expired { get { return Age >= Lifetime; } }

        /// <summary>1 at birth, 0 at expiry — the painter fades with it.</summary>
        public double Alpha { get { return Lifetime <= 0 ? 0 : Math.Max(0, 1 - Age / Lifetime); } }

        /// <summary>How far up the number has drifted so far.</summary>
        public double RiseOffset
        {
            get { return Lifetime <= 0 || Rise == 0 ? 0 : Rise * (Math.Min(Age, Lifetime) / Lifetime); }
        }

        /// <summary>The whole number the player reads; a hit of 12.6 shows 13.</summary>
        public string Text { get { return Math.Round(Amount).ToString(CultureInfo.InvariantCulture); } }
    }

    /// <summary>
    /// The "a hit of N at this spot" list (port of Flax <c>Runtime/DamageNumbers.cs</c>, Task 37 F15):
    /// every typed hit the damage words land adds a <see cref="DamageNumber"/>,
    /// <see cref="Step"/> ages the list, and the runtime paints the survivors into an authored
    /// label pool.
    ///
    /// All of it is data, so a project opts in and skins it from a sheet, not from code:
    /// <c>set DamageNumbers to 1</c> turns it on (off until then, so no existing scene changes),
    /// <c>set DamageNumberLabels to "Damage1, Damage2, Damage3"</c> names the scene text labels to
    /// borrow in order, <c>set DamageNumberLifetime to 0.9</c> is how long one stays up, and
    /// <c>set DamageNumberRise to 0.4</c> is how far it drifts up, in metres. Without authored
    /// labels the hits still happen — there is simply nothing to draw on.
    /// </summary>
    public class DamageNumbers
    {
        /// <summary>The global that turns the feature on; anything but 0 / "off" means on.</summary>
        public const string EnabledVariable = "DamageNumbers";

        /// <summary>The global holding the comma-separated label actor names, in pool order.</summary>
        public const string LabelsVariable = "DamageNumberLabels";

        /// <summary>The global holding one number's life in seconds.</summary>
        public const string LifetimeVariable = "DamageNumberLifetime";

        /// <summary>The global holding how far one drifts up, in metres.</summary>
        public const string RiseVariable = "DamageNumberRise";

        /// <summary>How long a number stays up when no sheet says otherwise.</summary>
        public const double DefaultLifetime = 0.9;

        /// <summary>How far a number drifts up when no sheet says otherwise, in metres
        /// (Flax's 40 cm).</summary>
        public const double DefaultRise = 0.4;

        /// <summary>The most numbers alive at once; the oldest falls off first, so a busy fight
        /// never exceeds the authored pool.</summary>
        public const int MaxLive = 24;

        private readonly List<DamageNumber> live = new List<DamageNumber>();

        /// <summary>The numbers still on screen, oldest first.</summary>
        public IReadOnlyList<DamageNumber> Live { get { return live; } }

        /// <summary>Whether the sheet turned the feature on (refreshed by <see cref="Sync"/>).</summary>
        public bool Enabled;

        /// <summary>The life a new number uses (refreshed by <see cref="Sync"/>).</summary>
        public double Life = DefaultLifetime;

        /// <summary>The rise a new number uses (refreshed by <see cref="Sync"/>).</summary>
        public double Rise = DefaultRise;

        /// <summary>Reads the toggle and the look from the globals, so a sheet can change them
        /// mid-run.</summary>
        public void Sync(EventVariables variables)
        {
            Enabled = ReadToggle(variables, EnabledVariable);
            Life = ReadNumber(variables, LifetimeVariable, DefaultLifetime);
            Rise = ReadNumber(variables, RiseVariable, DefaultRise);
        }

        /// <summary>
        /// Pops one number for a hit that took <paramref name="amount"/> health at a world spot.
        /// Does nothing while the feature is off, or for a hit that took no health — an absorbed
        /// hit has nothing to show.
        /// </summary>
        public void Add(EventVariables variables, double amount, double x, double y, double z,
            bool critical = false)
        {
            Sync(variables);
            if (!Enabled || amount <= 0)
                return;
            live.Add(new DamageNumber
            {
                Amount = amount,
                X = x,
                Y = y,
                Z = z,
                Lifetime = Life,
                Rise = Rise,
                Critical = critical,
            });
            while (live.Count > MaxLive)
                live.RemoveAt(0);
        }

        /// <summary>Ages every number and drops the expired ones. A negative or zero delta changes
        /// nothing, so a hitched frame cannot rewind a fade.</summary>
        public void Step(double delta)
        {
            if (delta <= 0)
                return;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                live[i].Age += delta;
                if (live[i].Expired)
                    live.RemoveAt(i);
            }
        }

        /// <summary>Drops every number — a scene unload or a load should not keep old pops.</summary>
        public void Clear()
        {
            live.Clear();
        }

        /// <summary>
        /// The authored label names, in pool order: the comma list in
        /// <c>DamageNumberLabels</c>, trimmed and with blanks dropped. An empty answer means the
        /// project has not authored a pool, so nothing paints.
        /// </summary>
        public static string[] Labels(EventVariables variables)
        {
            string list = ReadText(variables, LabelsVariable);
            if (string.IsNullOrWhiteSpace(list))
                return new string[0];
            var names = new List<string>();
            foreach (string part in list.Split(','))
            {
                string name = part.Trim();
                if (name.Length > 0)
                    names.Add(name);
            }
            return names.ToArray();
        }

        private static bool ReadToggle(EventVariables variables, string name)
        {
            if (variables == null || !variables.HasGlobal(name))
                return false;
            ValueBox value = variables.GetGlobal(name);
            if (value.Kind == ValueKind.Text)
            {
                string text = (value.Text ?? "").Trim().ToLowerInvariant();
                return text.Length > 0 && text != "0" && text != "off" && text != "false" && text != "no";
            }
            if (value.Kind == ValueKind.Boolean)
                return value.Boolean;
            return value.AsNumber() != 0;
        }

        private static double ReadNumber(EventVariables variables, string name, double fallback)
        {
            if (variables == null || !variables.HasGlobal(name))
                return fallback;
            double value = variables.GetGlobal(name).AsNumber();
            return value > 0 ? value : fallback;
        }

        private static string ReadText(EventVariables variables, string name)
        {
            return variables != null && variables.HasGlobal(name) ? variables.GetGlobal(name).AsText() : "";
        }
    }
}
