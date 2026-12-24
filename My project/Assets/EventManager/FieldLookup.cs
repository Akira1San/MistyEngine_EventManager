using System;
using System.Collections.Generic;

namespace Game
{
    /// <summary>
    /// Reads one <c>field "&lt;field&gt;" of "&lt;row&gt;" in "&lt;table&gt;"</c> lookup (Task 29
    /// Part C). The live global <c>&lt;Row&gt; &lt;Field&gt;</c> (or its legacy compact spelling
    /// <c>&lt;Row&gt;&lt;Field&gt;</c>) wins first (case does not matter and spaces in the row are
    /// ignored), because a running sheet may set one. Otherwise the loaded
    /// data tables are searched, so <c>field "Damage" of "Sword" in "item"</c> reads
    /// <c>Sword Damage</c> from <c>ItemData.events</c> even when no sheet ever ran that file's
    /// <c>when game starts</c>. A missing field reads 0 and returns a warning sentence.
    /// </summary>
    public static class FieldLookup
    {
        public static bool TryRead(EventVariables variables, string table, string row, string field,
            out ValueBox value, out string warning)
        {
            value = new ValueBox();
            warning = null;
            string tableName = (table ?? "").Trim();
            string rowName = (row ?? "").Trim();
            string fieldName = (field ?? "").Trim();
            string globalName = rowName.Length > 0 && fieldName.Length > 0
                ? rowName + " " + fieldName
                : rowName.Replace(" ", "") + fieldName;

            // 1. The live `<Row> <Field>` (or legacy `<Row><Field>`) global a sheet or a data
            // declaration set.
            if (variables != null && DataTable.TryLiveGlobal(variables, rowName, fieldName, out ValueBox liveGlobal))
            {
                value = ValueBox.Copy(liveGlobal);
                return true;
            }

            // 2. The loaded data tables: the quoted table name first when it matches a file name.
            DataTable named = null;
            if (tableName.Length > 0 && RandomTable.TryFind(tableName, out DataTable found))
                named = found;
            if (named != null && TryReadTable(variables, named, rowName, fieldName, out value))
                return true;
            List<DataTable> all = RandomTable.All();
            for (int i = 0; i < all.Count; i++)
            {
                if (ReferenceEquals(all[i], named))
                    continue;
                if (TryReadTable(variables, all[i], rowName, fieldName, out value))
                    return true;
            }

            // 3. Nothing matched: say so once at the caller, list the rows when a table matched.
            string what = "field \"" + fieldName + "\" of \"" + rowName + "\" in \"" + tableName + "\"";
            if (named != null)
            {
                string rows = named.KnownNames();
                warning = rows.Length > 0
                    ? "I don't know " + what + " \u2014 no global `" + globalName + "` exists, and " +
                      named.FileName + " has no such field. Its rows: " + rows + "."
                    : "I don't know " + what + " \u2014 no global `" + globalName + "` exists, and " +
                      named.FileName + " has no rows.";
            }
            else
            {
                warning = "I don't know " + what + " \u2014 no global `" + globalName +
                          "` exists, and no loaded data table has that row and field.";
            }
            return false;
        }

        private static bool TryReadTable(EventVariables variables, DataTable table, string row, string field,
            out ValueBox value)
        {
            value = new ValueBox();
            if (table == null || row.Length == 0 || field.Length == 0)
                return false;
            string canonical = table.CanonicalRow(row) ?? row;
            string fieldName = field;
            if (!table.HasField(canonical, fieldName))
            {
                // Field names are one word in the data files; accept a quoted spelling with spaces.
                string compact = field.Replace(" ", "");
                foreach (string candidate in table.Fields)
                {
                    if (!string.Equals(candidate.Replace(" ", ""), compact, StringComparison.OrdinalIgnoreCase))
                        continue;
                    fieldName = candidate;
                    break;
                }
                if (!table.HasField(canonical, fieldName))
                    return false;
            }
            return table.TryRead(variables, canonical, fieldName, out value);
        }
    }
}
