using System;
using System.Collections.Generic;
using Game;

/// <summary>
/// One vendor row from `VendorData.events` (Task_FPS Phase 6 Part D), keyed by the item it
/// sells: <c>Sword Buy</c> is what the vendor charges for a Sword, <c>Sword Sell</c> what it
/// pays, and an optional <c>Sword Stock</c> how many it has.
/// </summary>
public class VendorRow
{
    public string Name = "";
    /// <summary>What the vendor charges for one; 0 when the row names no price, so the item's
    /// own `<Base> Value` (or the line's `for`) is used instead.</summary>
    public double Buy;
    /// <summary>What the vendor pays for one; 0 when the row names no price.</summary>
    public double Sell;
    /// <summary>How many the vendor has; -1 when the row says nothing, which means unlimited.
    /// A row that writes 0 sells nothing, which is how a vendor's shelf empties.</summary>
    public int Stock = -1;
}

/// <summary>
/// The vendor price table (Task 59d Part D; ported from Flax `Runtime/VendorData.cs`),
/// shaped like <see cref="ItemData"/>: a global named <c>&lt;Item&gt; &lt;Field&gt;</c> in
/// `VendorData.events` defines the row. Prices are data, so `buy Sword` needs no number in
/// the sheet and a project can rebalance by editing one file.
/// </summary>
public static class VendorData
{
    public const string FileName = "VendorData";

    // Longest first, the way every data table here reads its fields.
    public static readonly string[] FieldNames = { "Stock", "Buy", "Sell" };

    private static readonly DataTable Table = new DataTable(FileName, FieldNames);

    /// <summary>
    /// Bumped on every <see cref="LoadData"/>, so a runtime that seeded a shelf from the old
    /// file can tell the file changed underneath it and restock (Task_FPS Phase 6 Part D).
    /// A counter rather than an event: no subscription to leak, and every runtime instance
    /// (a test's, a scene's) notices on its own next read.
    /// </summary>
    public static int Version { get; private set; }

    public static void LoadData(ProgramFile file)
    {
        Table.LoadData(file);
        Version++;
    }

    public static List<string> AllNames()
    {
        return Table.SortedRowNames();
    }

    public static string KnownNames()
    {
        return Table.KnownNames();
    }

    /// <summary>The row for one item, or false when the file has no row for it.</summary>
    public static bool TryGet(EventVariables variables, string itemName, out VendorRow row)
    {
        row = null;
        if (string.IsNullOrEmpty(itemName) || !Table.HasRow(itemName))
            return false;
        string canonical = Table.CanonicalRow(itemName) ?? itemName;
        row = new VendorRow { Name = canonical };
        if (Table.TryRead(variables, canonical, "Buy", out ValueBox buy))
            row.Buy = Math.Max(0, buy.AsNumber());
        if (Table.TryRead(variables, canonical, "Sell", out ValueBox sell))
            row.Sell = Math.Max(0, sell.AsNumber());
        if (Table.TryRead(variables, canonical, "Stock", out ValueBox stock))
            row.Stock = Math.Max(0, (int)Math.Round(stock.AsNumber()));
        return true;
    }
}
