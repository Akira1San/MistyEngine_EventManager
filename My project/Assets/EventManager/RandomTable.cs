using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>What a <see cref="RandomTable.Pick"/> call did, for warnings and tests.</summary>
    public enum RandomRowOutcome
    {
        Picked,
        /// <summary>No loaded data table has that name.</summary>
        UnknownTable,
        /// <summary>The table is loaded but has no rows.</summary>
        EmptyTable,
        /// <summary>The weighted pick found no row with a weight above 0 (or no such field).</summary>
        NoWeight,
    }

    /// <summary>
    /// The loaded data tables by file name (GTA2 language upgrade 6), so a value can pick one row
    /// from any of them: <c>set my Enemy to random row in "EnemyTypes" weighted by "Weight"</c>.
    /// Every <see cref="DataTable"/> registers itself under its <see cref="DataTable.FileName"/>
    /// when it is built, and the loaded rows are read from the data file.
    /// </summary>
    public static class RandomTable
    {
        private static readonly Dictionary<string, DataTable> tables =
            new Dictionary<string, DataTable>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Remembers one data table under its file name (called by the DataTable constructor).</summary>
        public static void Register(DataTable table)
        {
            if (table == null || string.IsNullOrEmpty(table.FileName))
                return;
            tables[table.FileName] = table;
        }

        /// <summary>Forget every registered table (the tests use it).</summary>
        public static void Clear()
        {
            tables.Clear();
        }

        /// <summary>A snapshot of every registered data table, for lookups that search them all.</summary>
        public static List<DataTable> All()
        {
            var list = new List<DataTable>(tables.Count);
            foreach (KeyValuePair<string, DataTable> pair in tables)
                list.Add(pair.Value);
            return list;
        }

        /// <summary>Finds a registered data table by file name, ignoring case.</summary>
        public static bool TryFind(string table, out DataTable found)
        {
            found = null;
            if (string.IsNullOrEmpty(table))
                return false;
            return tables.TryGetValue(table.Trim(), out found);
        }

        /// <summary>The row names of one table, in file order; empty for an unknown table.</summary>
        public static List<string> Rows(string table)
        {
            var rows = new List<string>();
            if (!TryFind(table, out DataTable found))
                return rows;
            foreach (string row in found.RowNames)
                rows.Add(row);
            return rows;
        }

        /// <summary>
        /// Picks one row name from a loaded table with a roll in 0..1. Without
        /// <paramref name="weightField"/> every row has the same chance. With it, a row's weight
        /// is that field's number in the data file: a row with no such field or a weight of 0 or
        /// less never wins, and 1/3 is a 25% / 75% split like the loot tables. Returns the row
        /// name, or "" when nothing can win; <paramref name="outcome"/> says which.
        /// </summary>
        public static string Pick(string table, string weightField, double fraction, out RandomRowOutcome outcome)
        {
            outcome = RandomRowOutcome.UnknownTable;
            if (!TryFind(table, out DataTable found))
                return "";
            var rows = new List<string>();
            foreach (string row in found.RowNames)
                rows.Add(row);
            if (rows.Count == 0)
            {
                outcome = RandomRowOutcome.EmptyTable;
                return "";
            }
            if (double.IsNaN(fraction) || fraction < 0)
                fraction = 0;
            if (fraction > 1)
                fraction = 1;

            if (string.IsNullOrEmpty(weightField))
            {
                int index = (int)(fraction * rows.Count);
                if (index >= rows.Count)
                    index = rows.Count - 1;
                outcome = RandomRowOutcome.Picked;
                return rows[index] ?? "";
            }

            var weights = new List<double>(rows.Count);
            double total = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                double weight = 0;
                if (found.TryRead(null, rows[i], weightField, out ValueBox box) && box != null)
                    weight = box.AsNumber();
                if (double.IsNaN(weight) || weight < 0)
                    weight = 0;
                weights.Add(weight);
                total += weight;
            }
            if (total <= 0)
            {
                outcome = RandomRowOutcome.NoWeight;
                return "";
            }
            if (fraction >= 1)
                fraction = 0.999999999;
            double target = fraction * total;
            for (int i = 0; i < rows.Count; i++)
            {
                if (weights[i] <= 0)
                    continue;
                if (target < weights[i])
                {
                    outcome = RandomRowOutcome.Picked;
                    return rows[i] ?? "";
                }
                target -= weights[i];
            }
            for (int i = rows.Count - 1; i >= 0; i--)
                if (weights[i] > 0)
                {
                    outcome = RandomRowOutcome.Picked;
                    return rows[i] ?? "";
                }
            outcome = RandomRowOutcome.NoWeight;
            return "";
        }
    }
}
