using System;

namespace Game
{
    public delegate ValueBox VariableResolver(VariableValue variable);

    /// <summary>Reads one <c>field "…" of "…" in "…"</c> (Task 29 Part C). The runtime supplies
    /// this so a lookup can warn and suggest; evaluation itself stays pure.</summary>
    public delegate ValueBox FieldResolver(FieldValue field);

    /// <summary>Runs one value-form <c>run "name" with …</c> (GTA2 language upgrade 5). The runtime
    /// supplies this, because running a named block needs the sheet context.</summary>
    public delegate ValueBox RunResolver(RunValue call);

    /// <summary>What one keyed-table read does (GTA2 language upgrade 1).</summary>
    public enum TableReadKind
    {
        /// <summary><c>Respect key "Zaibatsu"</c> — read one key.</summary>
        Key,
        /// <summary><c>random key of Respect</c> — pick one key at random.</summary>
        RandomKey,
    }

    /// <summary>Reads one keyed-table value (GTA2 language upgrade 1). The runtime supplies this,
    /// because the table lives in the sheet's variable store, with its owner.</summary>
    public delegate ValueBox TableReadResolver(VariableValue table, ValueBox key, TableReadKind kind);

    /// <summary>Reads one variable by text name (GTA2 language upgrade 8). The runtime supplies
    /// this, because the variable lives in the sheet's store, with its owner.</summary>
    public delegate ValueBox VariableNameResolver(string owner, string name);

    public static class Rng
    {
        private static Random random = new Random();

        public static void Seed(int seed)
        {
            random = new Random(seed);
        }

        public static double NextDouble()
        {
            return random.NextDouble();
        }
    }

    public static class ValueEvaluator
    {
        public static ValueBox Evaluate(ValueNode node, VariableResolver resolve, FieldResolver fieldLookup = null,
            RunResolver runLookup = null, TableReadResolver tableRead = null,
            VariableNameResolver variableNameLookup = null)
        {
            switch (node)
            {
                case NumberValue number:
                    return ValueBox.OfNumber(number.Value);
                case TextValue text:
                    return ValueBox.OfText(text.Text);
                case BooleanValue boolean:
                    return ValueBox.OfBoolean(boolean.Value);
                case FieldValue field:
                    return fieldLookup == null ? new ValueBox() : fieldLookup(field);
                case RunValue run:
                    return runLookup == null ? new ValueBox() : runLookup(run);
                case TableKeyValue tableKey:
                {
                    if (tableRead == null)
                        return new ValueBox();
                    ValueBox key = Evaluate(tableKey.Key, resolve, fieldLookup, runLookup, tableRead, variableNameLookup);
                    return tableRead(tableKey.Table, key, TableReadKind.Key);
                }
                case RandomTableKeyValue randomKey:
                    return tableRead == null
                        ? ValueBox.OfText("")
                        : tableRead(randomKey.Table, null, TableReadKind.RandomKey);
                case VariableNamedValue variableNamed:
                {
                    if (variableNameLookup == null)
                        return new ValueBox();
                    string name = Evaluate(variableNamed.Name, resolve, fieldLookup, runLookup, tableRead,
                        variableNameLookup).AsText();
                    return variableNameLookup(variableNamed.Owner, name);
                }
                case VariableValue variable:
                {
                    if (resolve == null)
                        return new ValueBox();
                    return resolve(variable);
                }
                case RandomFromValue pick:
                    return ValueBox.OfText(AudioMix.PickChoice(pick.Choices, Rng.NextDouble()));
                case RandomRowValue row:
                    return ValueBox.OfText(RandomTable.Pick(row.Table, row.WeightField, Rng.NextDouble(), out _));
                case RandomRangeValue range:
                {
                    double min = Evaluate(range.Min, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    double max = Evaluate(range.Max, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    if (min > max)
                    {
                        double swap = min;
                        min = max;
                        max = swap;
                    }
                    if (min == Math.Floor(min) && max == Math.Floor(max))
                    {
                        long low = (long)min;
                        long span = (long)max - low + 1;
                        if (span > 0)
                            return ValueBox.OfNumber(low + (long)(Rng.NextDouble() * span));
                        return ValueBox.OfNumber(min);
                    }
                    return ValueBox.OfNumber(min + Rng.NextDouble() * (max - min));
                }
                case MathValue math:
                {
                    double left = Evaluate(math.Left, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    double right = Evaluate(math.Right, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    switch (math.Op)
                    {
                        case '+':
                            return ValueBox.OfNumber(left + right);
                        case '-':
                            return ValueBox.OfNumber(left - right);
                        case '*':
                            return ValueBox.OfNumber(left * right);
                        case '/':
                            return right == 0 ? ValueBox.OfNumber(0) : ValueBox.OfNumber(left / right);
                        default:
                            return ValueBox.OfNumber(0);
                    }
                }
                case ExpressionValue expression:
                {
                    ValueBox box = Expressions.Fold(expression,
                        part => Evaluate(part, resolve, fieldLookup, runLookup, tableRead, variableNameLookup));
                    return box;
                }
                case HelperValue helper:
                    return EvaluateHelper(helper, resolve, fieldLookup, runLookup, tableRead, variableNameLookup);
                case FormatValue format:
                {
                    // `format "Health: {0}/{1}"` — numbered placeholders filled from the args.
                    var text = new System.Text.StringBuilder(format.Template.Length);
                    for (int i = 0; i < format.Template.Length; i++)
                    {
                        char c = format.Template[i];
                        if (c == '{')
                        {
                            int end = format.Template.IndexOf('}', i + 1);
                            if (end > i + 1 && int.TryParse(format.Template.Substring(i + 1, end - i - 1), out int argIndex) &&
                                argIndex >= 0 && argIndex < format.Args.Count)
                            {
                                text.Append(Evaluate(format.Args[argIndex], resolve, fieldLookup, runLookup,
                                    tableRead, variableNameLookup).AsText());
                                i = end;
                                continue;
                            }
                        }
                        text.Append(c);
                    }
                    return ValueBox.OfText(text.ToString());
                }
                default:
                    return new ValueBox();
            }
        }

        /// <summary>
        /// The numeric helpers (Task 29 Part B). <c>clamp</c> takes its bounds either way round, so
        /// writing them high-to-low still clamps instead of swallowing every value; <c>round</c>
        /// rounds halves away from zero (2.5 reads 3, -2.5 reads -3) because an author rounding gold
        /// or damage expects the bigger number; and <c>10% of X</c> is plain X times 0.1, left
        /// unrounded so a caller can decide with <c>round</c>.
        /// </summary>
        private static ValueBox EvaluateHelper(HelperValue helper, VariableResolver resolve, FieldResolver fieldLookup,
            RunResolver runLookup, TableReadResolver tableRead, VariableNameResolver variableNameLookup)
        {
            double first = Evaluate(helper.First, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
            switch (helper.Kind)
            {
                case ValueHelper.Clamp:
                {
                    double low = Evaluate(helper.Second, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    double high = Evaluate(helper.Third, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    if (low > high)
                    {
                        double swap = low;
                        low = high;
                        high = swap;
                    }
                    if (first < low)
                        return ValueBox.OfNumber(low);
                    if (first > high)
                        return ValueBox.OfNumber(high);
                    return ValueBox.OfNumber(first);
                }
                case ValueHelper.Min:
                {
                    double other = Evaluate(helper.Second, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    return ValueBox.OfNumber(first < other ? first : other);
                }
                case ValueHelper.Max:
                {
                    double other = Evaluate(helper.Second, resolve, fieldLookup, runLookup, tableRead, variableNameLookup).AsNumber();
                    return ValueBox.OfNumber(first > other ? first : other);
                }
                case ValueHelper.Round:
                    return ValueBox.OfNumber(Math.Round(first, MidpointRounding.AwayFromZero));
                case ValueHelper.Floor:
                    return ValueBox.OfNumber(Math.Floor(first));
                case ValueHelper.Ceil:
                    return ValueBox.OfNumber(Math.Ceiling(first));
                case ValueHelper.Abs:
                    return ValueBox.OfNumber(Math.Abs(first));
                case ValueHelper.PercentOf:
                    return ValueBox.OfNumber(first * Evaluate(helper.Second, resolve, fieldLookup, runLookup, tableRead,
                        variableNameLookup).AsNumber() / 100.0);
                case ValueHelper.Sqrt:
                    return ValueBox.OfNumber(first <= 0 ? 0 : Math.Sqrt(first));
                case ValueHelper.Sin:
                    return ValueBox.OfNumber(Math.Sin(first * Math.PI / 180.0));
                case ValueHelper.Cos:
                    return ValueBox.OfNumber(Math.Cos(first * Math.PI / 180.0));
                case ValueHelper.Atan2:
                {
                    // `atan2(y, x)` in degrees, the same unit rotation angles use.
                    double x = Evaluate(helper.Second, resolve, fieldLookup, runLookup, tableRead,
                        variableNameLookup).AsNumber();
                    return ValueBox.OfNumber(Math.Atan2(first, x) * 180.0 / Math.PI);
                }
                case ValueHelper.Lerp:
                {
                    double b = Evaluate(helper.Second, resolve, fieldLookup, runLookup, tableRead,
                        variableNameLookup).AsNumber();
                    double t = Evaluate(helper.Third, resolve, fieldLookup, runLookup, tableRead,
                        variableNameLookup).AsNumber();
                    return ValueBox.OfNumber(first + (b - first) * t);
                }
                default:
                    return ValueBox.OfNumber(0);
            }
        }
    }
}
