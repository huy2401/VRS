using System.IO.Compression;
using ClosedXML.Excel;
using VSR.Helpers;
using VSR.Models;
using VSR.Services;
using VSR.ViewModels;

internal static class CleanupTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static async Task RunAsync()
    {
        await ToastReplacement();
        ClipboardCopy();
        ClipboardPaste();
        ClearSelectedCells();
        await ExcelExport();
        await OptionalParentCodeColumn();
        await ZipExport();
    }

    private static async Task ToastReplacement()
    {
        var deadlines = new List<TaskCompletionSource>();
        var tokens = new List<CancellationToken>();
        using var lifetime = new ToastLifetime((_, token) =>
        {
            var deadline = new TaskCompletionSource();
            deadlines.Add(deadline);
            tokens.Add(token);
            return deadline.Task; // Deliberately complete stale callbacks even after cancellation.
        });
        int hidden = 0;
        var first = lifetime.RestartAsync(TimeSpan.FromSeconds(3), () => hidden++);
        var second = lifetime.RestartAsync(TimeSpan.FromSeconds(3), () => hidden++);
        Check(tokens[0].IsCancellationRequested, "Replacing a toast did not cancel its timer");
        deadlines[0].SetResult();
        await first;
        Check(hidden == 0, "Old toast hid the replacement before its deadline");
        deadlines[1].SetResult();
        await second;
        Check(hidden == 1, "Current toast did not expire exactly once");
        var closing = lifetime.RestartAsync(TimeSpan.FromSeconds(3), () => hidden++);
        lifetime.Dispose();
        deadlines[2].SetResult();
        await closing;
        Check(tokens[2].IsCancellationRequested && hidden == 1, "Closed window received a toast callback");
        Console.WriteLine("PASS: Toast replacement and window disposal ignore stale hide callbacks");
    }

    private static IndicatorItem Row(string code) => new() { IndId = code, IndCode = code, IndType = "1", IndName = code };

    private static void ClipboardCopy()
    {
        var one = Row("one");
        one.SetColumnValue("FN01", "00123");
        one.SetColumnValue("FN02", "a\r\nb");
        var two = Row("two");
        two.SetColumnValue("FN02", "12,5");
        Check(ReportClipboard.ToTsv(new[] { one }, new[] { "FN01" }) == "00123" + Environment.NewLine,
            "Single-cell copy included the rest of the row");
        Check(ReportClipboard.ToTsv(new[] { one, two }, new[] { "FN01", "FN02" }) ==
            "00123\ta b" + Environment.NewLine + "\t12,5" + Environment.NewLine,
            "Rectangle copy lost a blank cell, column position or line flattening");
        Console.WriteLine("PASS: Clipboard copies one cell or a rectangular region with blank cells intact");
    }

    private static void ClipboardPaste()
    {
        var rows = new[] { Row("first"), new IndicatorItem { IndType = "2", IndName = "group" }, Row("third") };
        var headers = new[] { new ColumnHeaderInfo { FldCode = "FN01", DataType = "String" },
            new ColumnHeaderInfo { FldCode = "FN02", DataType = "Real" } };
        rows[0].SetColumnValue("FN01", "old");
        var (edits, count) = ReportClipboard.PlanPaste("00123\t1.234\r\nignored\t99\r\nthird\t12,5\r\n",
            rows, new[] { "FN01", "FN02" }, headers, 0, 0);
        Check(count == 4 && edits.Count == 4 && edits.All(e => e.Item != rows[1]), "Paste shifted around a read-only group");
        Check(edits[0].OldValue == "old" && edits[0].NewValue == "00123" && edits[2].Item == rows[2]
            && edits[2].NewValue == "third", "Paste lost original text or row alignment");
        Check(rows[0].GetColumnValue("FN01") == "old", "Planning a paste mutated the model before undo capture");
        var single = ReportClipboard.PlanPaste("one", rows, new[] { "FN01", "FN02" }, headers, 2, 0);
        Check(single.Edits.Single().Item == rows[2] && single.CellCount == 1, "Single-cell paste started at the wrong row");
        var vm = new ReportEditViewModel(new ReportItem(), new AuthSession());
        foreach (var header in headers) vm.DynamicHeaders.Add(header);
        foreach (var row in rows) { vm.AllIndicators.Add(row); vm.FilteredIndicators.Add(row); }
        vm.PasteFromClipboard("00123\t1.234\r\nignored\t99\r\nthird\t12,5\r\n", rows[0], "FN01");
        Check(rows[0].GetColumnValue("FN01") == "00123" && rows[2].GetColumnValue("FN01") == "third", "View model did not apply the paste plan");
        Check(vm.Undo() && rows[0].GetColumnValue("FN01") == "old" && rows[2].GetColumnValue("FN01") == "", "Paste undo did not restore the whole batch");
        Check(vm.Redo() && rows[2].GetColumnValue("FN01") == "third", "Paste redo did not restore the batch");
        Console.WriteLine("PASS: Clipboard paste preserves read-only row alignment and undo input");
    }

    private static void ClearSelectedCells()
    {
        var editable = Row("editable");
        editable.SetColumnValue("FN01", "5");
        editable.SetColumnValue("FN02", "6");
        var group = new IndicatorItem { IndType = "2", IndName = "group" };
        group.SetColumnValue("FN01", "must remain");
        var child = Row("child");
        child.IsSubInd = true;
        child.SttDisplay = "1.1";
        child.IndName = "Child name";
        child.SetColumnValue("FN01", "7");

        var planned = ReportClipboard.PlanClear(new[] { editable, group, child },
            new[] { "STT", "IndName", "FN01", "FN02" });
        Check(planned.Count == 5 && planned.All(edit => edit.Item != group),
            "Clear plan included read-only cells or missed editable cells");

        var vm = new ReportEditViewModel(new ReportItem(), new AuthSession());
        foreach (var row in new[] { editable, group, child })
        {
            vm.AllIndicators.Add(row);
            vm.FilteredIndicators.Add(row);
        }
        var count = vm.ClearCells(new[] { editable, group, child },
            new[] { "STT", "IndName", "FN01", "FN02" });
        Check(count == 5 && editable.GetColumnValue("FN01") == "" && editable.GetColumnValue("FN02") == ""
            && child.SttDisplay == "" && child.IndName == "" && child.GetColumnValue("FN01") == ""
            && group.GetColumnValue("FN01") == "must remain",
            "Selected-cell clear changed the wrong cells");
        Check(vm.Undo() && editable.GetColumnValue("FN01") == "5" && editable.GetColumnValue("FN02") == "6"
            && child.SttDisplay == "1.1" && child.IndName == "Child name" && child.GetColumnValue("FN01") == "7",
            "One-step undo did not restore the cleared range");
        Check(vm.Redo() && editable.GetColumnValue("FN01") == "" && child.SttDisplay == "",
            "One-step redo did not clear the range again");
        Console.WriteLine("PASS: Delete/Backspace clears only editable selected cells with one-step undo");
    }

    private static async Task ExcelExport()
    {
        var directory = Path.Combine(Path.GetTempPath(), "VSR-test-excel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "test.xlsx");
        try
        {
            var parent = new IndicatorItem { IndId = "10", IndCode = "PARENT", IndName = "Nhóm", IndType = "2" };
            var child = Row("child");
            child.ParentId = "10";
            child.IsSubInd = true;
            child.SetColumnValue("FN01", "001.234");
            child.SetColumnValue("FN02", "1.234,5");
            var headers = new List<ColumnHeaderInfo> { new() { FldCode = "FN01", DataType = "String", HeaderName = "Chuỗi" },
                new() { FldCode = "FN02", DataType = "Real", HeaderName = "Số" } };
            var (ok, message) = await ReportExcelExporter.ExportAsync(path, new() { parent, child }, headers);
            Check(ok, message);
            using var workbook = new XLWorkbook(path);
            var sheet = workbook.Worksheet(1);
            Check(sheet.Cell(1, 5).GetString() == "Chuỗi" && sheet.Cell(3, 5).DataType == XLDataType.Text
                && sheet.Cell(3, 5).GetString() == "001.234", "Excel string column was converted to a number");
            Check(sheet.Cell(3, 6).GetDouble() == 1234.5 && sheet.Cell(3, 7).GetString() == "PARENT",
                "Excel number/parent mapping changed after extraction");
            Check(sheet.Cell(2, 3).Style.Font.Bold && sheet.Cell(3, 5).Style.Alignment.WrapText,
                "Excel group/text formatting changed");
            Console.WriteLine("PASS: Extracted Excel writer preserves column types, group style and parent mapping");
        }
        finally { if (File.Exists(path)) File.Delete(path); Directory.Delete(directory); }
    }

    private static async Task OptionalParentCodeColumn()
    {
        var path = Path.Combine(Path.GetTempPath(), "VSR-parent-column-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            foreach (var mode in new[] { "fixed", "can-add", "existing-child" })
            {
                var parent = new IndicatorItem { IndId = "10", IndCode = "P", IndType = "2", AllowAddRow = mode == "can-add" };
                var child = Row("C");
                child.ParentId = "10";
                child.IsSubInd = mode == "existing-child";
                child.SetColumnValue("FN01", "25");
                var (ok, error) = await ReportExcelExporter.ExportAsync(path, new() { parent, child }, new());
                Check(ok, error);
                using var workbook = new XLWorkbook(path);
                var sheet = workbook.Worksheet(1);
                Check(sheet.LastColumnUsed(XLCellsUsedOptions.All)!.ColumnNumber() == (mode == "fixed" ? 5 : 6),
                    "Unexpected parent column or formatted empty column: " + mode);
                Check(sheet.Cell(1, 5).GetString() == "Giá trị" && sheet.Cell(3, 5).GetDouble() == 25,
                    "Optional parent column shifted data");
                if (mode != "fixed")
                    Check(sheet.Cell(1, 6).GetString() == "Mã chỉ tiêu cha" && sheet.Cell(3, 6).GetString() == "P",
                        "Dynamic-child report lost parent mapping");
            }
            Console.WriteLine("PASS: Excel parent-code column appears only for reports supporting dynamic child rows");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static async Task ZipExport()
    {
        var directory = Path.Combine(Path.GetTempPath(), "VSR-test-zip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, "Báo cáo.zip");
        var reports = new[] { new ReportItem { ObjName = "Trùng/tên", TimeName = "Quý 1" },
            new ReportItem { ObjName = "Trùng/tên", TimeName = "Quý 1" }, new ReportItem { ObjName = "fails" } };
        string temporaryZip = "";
        try
        {
            using (var archive = await ReportArchiveExporter.CreateAsync(reports, (report, path) =>
            {
                if (report.ObjName == "fails") throw new IOException("synthetic export failure");
                return File.WriteAllTextAsync(path, "synthetic workbook");
            }))
            {
                temporaryZip = archive.ZipPath;
                Check(archive.ExportedCount == 2 && archive.Errors.Count == 1, "Batch export lost partial-success accounting");
                using (var zip = ZipFile.OpenRead(archive.ZipPath))
                    Check(zip.Entries.Count == 2 && zip.Entries.Select(e => e.Name).Distinct().Count() == 2
                        && zip.Entries.All(e => e.FullName == e.Name && e.Name.EndsWith(".xlsx")), "Duplicate or invalid ZIP entry names");
                await File.WriteAllTextAsync(destination, "existing ZIP must survive");
                bool denied = false;
                try { await archive.SaveAsync(destination, overwrite: false); } catch (IOException) { denied = true; }
                Check(denied && await File.ReadAllTextAsync(destination) == "existing ZIP must survive", "ZIP overwritten without permission");
                using (var locked = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    denied = false;
                    try { await archive.SaveAsync(destination, overwrite: true); } catch (IOException) { denied = true; }
                    Check(denied, "Locked ZIP was overwritten");
                }
                Check(await File.ReadAllTextAsync(destination) == "existing ZIP must survive", "Failed save damaged the original ZIP");
                await archive.SaveAsync(destination, overwrite: true);
                using var saved = ZipFile.OpenRead(destination);
                Check(saved.Entries.Count == 2 && Directory.GetFiles(directory, ".vsr-*.tmp").Length == 0,
                    "Retry failed or left destination staging files");
            }
            Check(!Directory.Exists(Path.GetDirectoryName(temporaryZip)), "Export workspace not cleaned up");
            Console.WriteLine("PASS: ZIP handles duplicate names, partial failures, overwrite refusal, locks and retry safely");
        }
        finally { if (File.Exists(destination)) File.Delete(destination); Directory.Delete(directory); }
    }
}
