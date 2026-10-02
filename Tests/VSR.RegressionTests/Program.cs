using VSR.Helpers;
using VSR.Models;
using VSR.ViewModels;

var tests = new (string Name, Action Run)[]
{
    ("Three new rows survive ID assignment and reload reordering", NewRowsAfterReload),
    ("Existing rows match by ID even after code changes", ExistingRowById),
    ("Ambiguous codes cannot restore a different row", AmbiguousCodes),
    ("String rows reserve counter space without growing numeric rows", StringRowHeights),
    ("Adding child rows leaves STT blank and deletion preserves manually entered STT", BlankNewRowStt)
};
foreach (var test in tests)
{
    test.Run();
    Console.WriteLine($"PASS: {test.Name}");
}
await ReviewFixTests.RunAsync();
await CleanupTests.RunAsync();
await ArchitectureTests.RunAsync();
await OrganizationServiceTests.RunAsync();
await NotificationRetentionTests.RunAsync();
await NotificationInteractionTests.RunAsync();
await BatchCorrectionRequestTests.RunAsync();
SaveMergeTests.Run();
await GridUiTests.RunAsync();

static void Check(bool passed, string message)
{
    if (!passed) throw new InvalidOperationException(message);
}

static void BlankNewRowStt()
{
    var vm = new ReportEditViewModel(new ReportItem { ObjId = "100" }, new AuthSession { OrgId = "10" });
    var parent = new IndicatorItem { IndId = "50", IndCode = "P", AllowAddRow = true, SttDisplay = "I", IndType = "2" };
    vm.AllIndicators.Add(parent);
    var nextParent = new IndicatorItem { IndId = "60", IndCode = "P2", AllowAddRow = true, IndType = "2", SttDisplay = "II" };
    vm.AllIndicators.Add(nextParent);
    vm.AddSubIndicator(parent);
    var first = vm.AllIndicators[1];
    Check(first.SttDisplay == "", "New child STT was generated");
    first.SttDisplay = "A.1";
    vm.AddSubIndicator(first);
    var second = vm.AllIndicators[2];
    vm.AddSubIndicator(parent);
    var third = vm.AllIndicators[3];
    Check(vm.AllIndicators.SequenceEqual(new[] { parent, first, second, third, nextParent }), "Parent button did not append within its group");
    vm.AddSubIndicator(first);
    var inserted = vm.AllIndicators[2];
    Check(inserted.IsNewSubIndicator && inserted.SttDisplay == ""
        && vm.AllIndicators[3] == second, "Child button stopped inserting directly below its row");
    vm.AddSubIndicator(nextParent);
    Check(vm.AllIndicators.Last().ParentId == "60" && vm.AllIndicators.Last().SttDisplay == "", "Empty group insertion failed");
    Check(second.SttDisplay == "" && third.SttDisplay == "", "Adding via parent/child copied or numbered STT");
    Check(first.SttDisplay == "A.1" && parent.SttDisplay == "I", "Existing STT changed on insert");
    Check(new[] { first.IndCode, second.IndCode, third.IndCode }.Distinct().Count() == 3, "Generated row identities collided");
    vm.DeleteSubIndicator(third);
    Check(first.SttDisplay == "A.1" && second.SttDisplay == "", "Deletion renumbered manual/blank STT");
}

static IndicatorItem Row(string id, string code, bool isNew = false) => new()
{
    IndId = id, IndCode = code, IsSubInd = true, IsNewSubIndicator = isNew,
    IndType = "1", GroupId = "1"
};

static Dictionary<string, string> Values(IndicatorItem row) => new(StringComparer.OrdinalIgnoreCase)
{
    ["FN01"] = row.GetColumnValue("FN01"), ["FN02"] = row.GetColumnValue("FN02")
};

static void NewRowsAfterReload()
{
    var originals = Enumerable.Range(1, 3).Select(i => Row("-1", $"new_{i}", true)).ToArray();
    for (var i = 0; i < originals.Length; i++)
    {
        originals[i].CaptureServerSnapshot(new[] { "FN01", "FN02" });
        originals[i].SetColumnValue("FN01", $"row {i + 1}");
    }
    var before = new IndicatorSnapshotIndex<Dictionary<string, string>>(originals, Values);
    var modified = new IndicatorSnapshotIndex<Dictionary<string, string>>(originals,
        row => Values(row).Where(p => row.IsCellModified(p.Key)).ToDictionary(p => p.Key, p => p.Value));
    foreach (var i in new[] { 3, 1, 2 })
    {
        var reloaded = Row((100 + i).ToString(), $"NEW_{i}");
        reloaded.SetColumnValue("FN02", "updated on server");
        reloaded.CaptureServerSnapshot(new[] { "FN01", "FN02" });
        Check(before.TryGetValue(reloaded, out var prior) && prior["FN01"] == $"row {i}", "Wrong pre-save row");
        Check(modified.TryGetValue(reloaded, out var saved) && saved.Count == 1, "Wrong modified cells");
        foreach (var cell in saved) reloaded.RestoreSavedCellValue(cell.Key, cell.Value);
        Check(reloaded.GetColumnValue("FN01") == $"row {i}" && !reloaded.IsCellModified("FN01"), "Wrong saved value/baseline");
        Check(reloaded.GetColumnValue("FN02") == "updated on server", "Untouched cell was overwritten");
    }
    Check(originals.All(r => r.IndId == "-1" && r.IsNewSubIndicator), "Changed IOC temporary IDs");
}

static void ExistingRowById()
{
    var existing = Row("321", "old_code");
    existing.SetColumnValue("FN01", "saved");
    var snapshot = new IndicatorSnapshotIndex<Dictionary<string, string>>(new[] { existing }, Values);
    Check(snapshot.TryGetValue(Row("321", "new_code"), out var values) && values["FN01"] == "saved", "Persistent ID did not match");
}

static void AmbiguousCodes()
{
    var first = Row("-1", "same", true);
    var second = Row("-1", "SAME", true);
    var blank = Row("-1", "", true);
    var snapshot = new IndicatorSnapshotIndex<Dictionary<string, string>>(new[] { first, second, blank }, Values);
    Check(!snapshot.TryGetValue(Row("900", "same"), out _), "Ambiguous code matched a row");
    Check(!snapshot.TryGetValue(Row("901", ""), out _), "Empty code matched a row");
}

static void StringRowHeights()
{
    var vm = new ReportEditViewModel(new ReportItem(), new AuthSession());
    var header = new ColumnHeaderInfo { FldCode = "FN01", DataType = "String", ColWidth = 150 };
    vm.DynamicHeaders.Add(header);
    var row = Row("100", "test");
    vm.RecalculateRowHeight(row);
    Check(row.CalculatedRowHeight >= 52, "Empty string cell has no counter space");
    row.SetColumnValue("FN01", "12312");
    vm.RecalculateRowHeight(row);
    var shortHeight = row.CalculatedRowHeight;
    row.SetColumnValue("FN01", string.Join("\n", Enumerable.Repeat("Long text", 6)));
    vm.RecalculateRowHeight(row);
    Check(row.CalculatedRowHeight > shortHeight, "Multiline string did not grow");
    header.DataType = "Real";
    row.SetColumnValue("FN01", "12312");
    vm.RecalculateRowHeight(row);
    Check(row.CalculatedRowHeight == 38, "Numeric-only row changed height");
}
