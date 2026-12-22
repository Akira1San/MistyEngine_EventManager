using System.Globalization;

namespace Game
{
    public enum ValueKind
    {
        None,
        Number,
        Text,
        Boolean,
        /// <summary>An actor reference (GTA2 language upgrade 5, `run ... with other`).
        /// Runtime-only: it lives in the run's scratch table and never in a saved variable.</summary>
        Actor,
    }

    public class ValueBox
    {
        public ValueKind Kind = ValueKind.None;
        public string Text = "";
        public double Number;
        public bool Boolean;
        /// <summary>The actor an <see cref="ValueKind.Actor"/> box holds; null otherwise.</summary>
        public object Actor;

        public static ValueBox OfNumber(double value)
            => new ValueBox { Kind = ValueKind.Number, Number = value };

        public static ValueBox OfText(string value)
            => new ValueBox { Kind = ValueKind.Text, Text = value };

        public static ValueBox OfBoolean(bool value)
            => new ValueBox { Kind = ValueKind.Boolean, Boolean = value };

        /// <summary>Wraps one actor reference; <paramref name="name"/> is its display text.</summary>
        public static ValueBox OfActor(object actor, string name = "")
            => new ValueBox { Kind = ValueKind.Actor, Actor = actor, Text = name ?? "" };

        /// <summary>
        /// True when two boxes hold the same value and kind, so a copy step can skip an unchanged
        /// one. A null box equals only another null box.
        /// </summary>
        public static bool Same(ValueBox a, ValueBox b)
        {
            if (a == null || b == null)
                return a == null && b == null;
            if (a.Kind != b.Kind)
                return false;
            switch (a.Kind)
            {
                case ValueKind.Number:
                    return a.Number == b.Number;
                case ValueKind.Text:
                    return string.Equals(a.Text, b.Text, System.StringComparison.Ordinal);
                case ValueKind.Boolean:
                    return a.Boolean == b.Boolean;
                case ValueKind.Actor:
                    return ReferenceEquals(a.Actor, b.Actor);
                default:
                    return true;
            }
        }

        public static ValueBox Copy(ValueBox value)
        {
            if (value == null)
                return new ValueBox();
            return new ValueBox { Kind = value.Kind, Text = value.Text, Number = value.Number, Boolean = value.Boolean, Actor = value.Actor };
        }

        public double AsNumber()
        {
            switch (Kind)
            {
                case ValueKind.Number:
                    return this.Number;
                case ValueKind.Text:
                    return double.TryParse(this.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : 0;
                case ValueKind.Boolean:
                    return this.Boolean ? 1 : 0;
                default:
                    return 0;
            }
        }

        public string AsText()
        {
            switch (Kind)
            {
                case ValueKind.Number:
                    return this.Number.ToString("0.################", CultureInfo.InvariantCulture);
                case ValueKind.Text:
                    return this.Text;
                case ValueKind.Boolean:
                    return this.Boolean ? "true" : "false";
                case ValueKind.Actor:
                    return this.Text ?? "";
                default:
                    return "";
            }
        }

        public bool AsBoolean()
        {
            switch (Kind)
            {
                case ValueKind.Boolean:
                    return this.Boolean;
                case ValueKind.Number:
                    return this.Number != 0;
                case ValueKind.Text:
                    return this.Text.Length > 0;
                case ValueKind.Actor:
                    return this.Actor != null;
                default:
                    return false;
            }
        }

        public bool IsNone()
        {
            return Kind == ValueKind.None;
        }
    }
}
