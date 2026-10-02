using VSR.Helpers;
using VSR.Models;

internal static class SaveMergeTests
{
    public static void Run()
    {
        var headers = new List<ColumnHeaderInfo>
        {
            new() { FldCode = "FN01", DataType = "Real" },
            new() { FldCode = "FN02", DataType = "String" },
            new() { FldCode = "FN03", DataType = "String" }
        };
        var row = new IndicatorItem { IndId = "10", IndType = "1", GroupId = "1" };
        row.SetColumnValue("FN01", "0");
        row.SetColumnValue("FN02", "old");
        row.SetColumnValue("FN03", "to delete");
        row.CaptureServerSnapshot(headers.Select(h => h.FldCode));
        row.SetColumnValue("FN01", "1");
        var latest = new Dictionary<string, Dictionary<string, string>>
        { ["10"] = new() { ["FN01"] = "2", ["FN02"] = "new from server", ["FN03"] = "" } };
        var conflicts = IndicatorSaveMerge.Apply(new[] { row }, headers, latest);
        Check(conflicts.Count == 1 && row.GetColumnValue("FN01") == "1" && row.GetConflictingServerValue("FN01") == "2", "Local conflict overlay lost");
        Check(row.GetColumnValue("FN02") == "new from server" && row.GetColumnValue("FN03") == "", "Untouched cells did not receive server changes/deletions");
        Check(!row.IsCellModified("FN02") && !row.IsCellModified("FN03"), "Server refresh became local edit");
        Check(IndicatorSaveMerge.Apply(new[] { row }, headers, latest).Count == 1, "Retry silently accepted unresolved conflict");
        row.ResolveConflictKeepingLocal("FN01");
        Check(IndicatorSaveMerge.Apply(new[] { row }, headers, latest).Count == 0 && row.GetColumnValue("FN01") == "1", "Keep-local resolution broken");
        latest["10"]["FN01"] = "3";
        Check(IndicatorSaveMerge.Apply(new[] { row }, headers, latest).Count == 1, "Further remote edit was missed");
        row.ResolveConflictKeepingServer("FN01");
        Check(row.GetColumnValue("FN01") == "3" && !row.IsCellModified("FN01"), "Keep-server resolution broken");
        Console.WriteLine("PASS: Save merge refreshes remote cells, overlays local edits and preserves explicit conflict resolution");

        row.SetColumnValue("FN01", "1,0");
        latest["10"]["FN01"] = "1";
        Check(IndicatorSaveMerge.Apply(new[] { row }, headers, latest).Count == 0 && !row.HasConflict("FN01"), "Equal numeric values conflicted");
        row.SetColumnValue("FN02", "same");
        latest["10"]["FN02"] = "same";
        Check(IndicatorSaveMerge.Apply(new[] { row }, headers, latest).Count == 0, "Equal text values conflicted");
        row.SetColumnValue("FN02", "1.234");
        latest["10"]["FN02"] = "1234";
        Check(IndicatorSaveMerge.Apply(new[] { row }, headers, latest).Count == 1, "Distinct text was normalized as numeric");
        var added = new IndicatorItem { IndId = "-1", IsNewSubIndicator = true, IsSubInd = true };
        added.SetColumnValue("FN01", "7");
        IndicatorSaveMerge.Apply(new[] { added }, headers, latest);
        Check(added.GetColumnValue("FN01") == "7" && !added.HasConflict("FN01"), "New row lost local value");
        Console.WriteLine("PASS: Save merge skips equal values, preserves text distinctions and retains unsaved new rows");
    }
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
