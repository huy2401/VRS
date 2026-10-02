using System.Globalization;
using ClosedXML.Excel;
using VSR.Helpers;
using VSR.Models;
using VSR.Services;
using VSR.ViewModels;

internal static class ArchitectureTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static void Pass(string text) => Console.WriteLine("PASS: " + text);
    private static IndicatorItem Indicator(string id, string type = "1", string parent = "", int level = 1) =>
        new() { IndId = id, IndCode = id, IndName = id, IndType = type, ParentId = parent, Level = level };
    private static List<ColumnHeaderInfo> Headers() => new() { new() { FldCode = "FN01", HeaderName = "Giá trị", DataType = "Real" } };
    private static ReportItem Report(string id, ReportCategoryType category, int state = 1) =>
        new() { ObjId = id, ObjName = "Report " + id, Category = category, StateId = state, Status = state.ToString(), TimeName = "Quý 1/2026" };
    private static ReportListFilter Filter(int tab, string status = "Tất cả trạng thái", string keyword = "") =>
        new(tab, "Tất cả biểu mẫu báo cáo", "Tất cả đơn vị báo cáo", "Tất cả kỳ", status, keyword);

    public static async Task RunAsync()
    {
        FormulaModes();
        FormulaEmptyAndInvalid();
        PeriodRollover();
        ReportFiltering();
        GroupSelectionLifecycle();
        UndoBranching();
        NavigationPresentation();
        await ExcelImportAndComparison();
    }

    private static void FormulaModes()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
            foreach (var (type, expected) in new[] { ("3", "6"), ("4", "3"), ("5", "4"), ("6", "2") })
            {
                var parent = Indicator("parent", type, level: 0);
                var first = Indicator("a", parent: "parent");
                var second = Indicator("b", parent: "parent");
                first.SetColumnValue("FN01", "2"); second.SetColumnValue("FN01", "4");
                var formula = Indicator("formula"); formula.Formula = "{a} + [b] / 2";
                var rows = new List<IndicatorItem> { parent, first, second, formula };
                IndicatorFormulaEngine.RecalculateParentSums(rows, Headers());
                Check(parent.GetColumnValue("FN01") == expected && formula.GetColumnValue("FN01") == "4", "Shared formula engine changed aggregation/arithmetic");
                var vm = new ReportEditViewModel(new ReportItem(), new AuthSession());
                foreach (var h in Headers()) vm.DynamicHeaders.Add(h);
                foreach (var row in rows) vm.AllIndicators.Add(row);
                first.SetColumnValue("FN01", "2,5");
                vm.RecalculateFormulas();
                Check(formula.GetColumnValue("FN01") == "4,5", "Editor no longer uses the same culture-independent formula engine");
            }
        }
        finally { CultureInfo.CurrentCulture = culture; }
        Pass("Shared formula engine handles SUM/AVG/MAX/MIN and editor formulas under Vietnamese locale");
    }

    private static void FormulaEmptyAndInvalid()
    {
        var empty = Indicator("empty");
        var calculated = Indicator("calc"); calculated.Formula = "{empty} / 0";
        var ordinaryParent = Indicator("ordinary"); ordinaryParent.SetColumnValue("FN01", "99");
        var child = Indicator("child", parent: "ordinary"); child.SetColumnValue("FN01", "5");
        var rows = new List<IndicatorItem> { empty, calculated, ordinaryParent, child };
        IndicatorFormulaEngine.RecalculateParentSums(rows, Headers());
        Check(calculated.GetColumnValue("FN01") == "" && ordinaryParent.GetColumnValue("FN01") == "99", "Empty formula became zero or undeclared parent was summed");
        empty.SetColumnValue("FN01", "1");
        Check(!IndicatorFormulaEngine.EvaluateFormula("{empty} / 0", new() { ["empty"] = empty }, "FN01").Value.HasValue,
            "Division by zero returned a finite value");
        Pass("Empty/invalid formulas stay empty and ordinary parents are not automatically summed");
    }

    private static void PeriodRollover()
    {
        foreach (var (current, kind, previous) in new[] { ("202601", "2", "202512"), ("20261", "3", "20254"),
            ("2026", "4", "2025"), ("20240301", "5", "20240229"), ("20261", "8", "20252") })
            Check(ReportMetadata.CalculatePreTimeId(current, kind) == previous, "Previous-period rollover changed for " + kind);
        Check(ReportMetadata.ResolveSubmitType("", "Quý 2/2026") == "3", "Quarter type no longer resolved");
        Pass("Period metadata preserves year rollover, quarters, half-years and leap days");
    }

    private static void ReportFiltering()
    {
        var input = Report("input", ReportCategoryType.Input);
        var submit = Report("submit", ReportCategoryType.Submit, 2);
        var tracking = Report("tracking", ReportCategoryType.Tracking, 3);
        var trackingExpired = Report("tracking-expired", ReportCategoryType.Tracking, 1);
        trackingExpired.EndDate = "01/01/2020";
        var approval = Report("approval", ReportCategoryType.Approval, 3);
        var correction = Report("correction", ReportCategoryType.Approval, 4); correction.CorrectionReq = 1;
        var aggregate = Report("aggregate", ReportCategoryType.Aggregate);
        var rows = new[] { input, submit, tracking, trackingExpired, approval, correction, aggregate };
        for (int tab = 0; tab < 6; tab++)
        {
            var result = ReportListBuilder.Build(rows, Filter(tab), Array.Empty<NotificationItem>(), null,
                Array.Empty<NotificationItem>(), new HashSet<string>(), new HashSet<string>());
            Check(result.ActualCount == (tab == 3 ? 2 : 1), "Category filter mixed report tabs");
        }
        Check(trackingExpired.DisplayStatusName == "Báo cáo đã hết hạn", "Tracking expired report status was not 'Báo cáo đã hết hạn'");
        Check(trackingExpired.DisplayDateColumn == "01/01/2020", "Tracking expired report should display EndDate in DisplayDateColumn");
        var sameDayExpired = Report("same-day-expired", ReportCategoryType.Tracking, 1);
        sameDayExpired.EndDate = DateTime.Now.AddHours(-1).ToString("dd/MM/yyyy HH:mm:ss");
        Check(sameDayExpired.IsExpired, "Same-day expired report with past time was not detected as expired");
        var sameDayFuture = Report("same-day-future", ReportCategoryType.Tracking, 1);
        sameDayFuture.EndDate = DateTime.Now.AddHours(2).ToString("dd/MM/yyyy HH:mm:ss");
        Check(!sameDayFuture.IsExpired, "Same-day future report was falsely detected as expired");
        var expiredFilter = ReportListBuilder.Build(rows, Filter(5, "Báo cáo đã hết hạn"), Array.Empty<NotificationItem>(), null,
            Array.Empty<NotificationItem>(), new HashSet<string>(), new HashSet<string>());
        Check(expiredFilter.ActualCount == 1 && expiredFilter.Rows.Single().GroupChildren.Single() == trackingExpired, "Tracking expired status filter failed");
        var pending = ReportListBuilder.Build(rows, Filter(3, "Báo cáo đã gửi & Yêu cầu đính chính"), Array.Empty<NotificationItem>(), null,
            Array.Empty<NotificationItem>(), new HashSet<string>(), new HashSet<string>());
        Check(pending.ActualCount == 2, "Approval filter lost correction requests");
        var search = ReportListBuilder.Build(rows, Filter(3, keyword: "correction"), Array.Empty<NotificationItem>(), null,
            Array.Empty<NotificationItem>(), new HashSet<string>(), new HashSet<string>());
        Check(search.ActualCount == 1 && search.Rows.Single().GroupChildren.Single() == correction, "Search selected an unrelated report");
        Pass("Report list builder isolates five tabs, search, expired tracking and pending-correction filtering");
    }

    private static void GroupSelectionLifecycle()
    {
        var rows = new[] { Report("same", ReportCategoryType.Input), Report("same", ReportCategoryType.Input) };
        rows[1].TimeName = "Quý 2/2026";
        var notices = new[] { new NotificationItem { MsgId = "1", ObjId = "same", ObjName = "Report same", MsgStatus = "1",
            TimeName = "Quý 1/2026", OrgName = "Unit" } };
        var result = ReportListBuilder.Build(rows, Filter(0), notices, null, Array.Empty<NotificationItem>(),
            new HashSet<string>(), new HashSet<string> { "Report same" });
        Check(result.Rows.Count == 1 && result.Rows[0].GroupChildren.Count == 2, "Explicitly collapsed group exposed its children");
        var list = new ReportListViewModel(() => { });
        list.ReplaceRows(result.Rows);
        list.IsAllSelected = true;
        Check(list.GetAllSelectedReports().Count == 2 && list.SelectedInputReportsCount == 2, "Hidden children were not selected");
        rows[0].IsSelected = false;
        Check(list.IsAllSelected == null && !result.Rows[0].IsSelected && list.SelectedInputReportsCount == 1, "Partial selection did not update parent/badge");
        list.Clear();
        int events = 0;
        list.PropertyChanged += (_, _) => events++;
        rows[0].IsSelected = true;
        Check(events == 0 && list.SelectedInputReportsCount == 0, "Removed rows still notify the active list");
        Pass("Collapsed-group selection, partial state and event detachment survive list replacement");
    }

    private static void UndoBranching()
    {
        var row = Indicator("one"); var history = new EditHistory();
        row.SetColumnValue("FN01", "a"); history.RecordSingleEdit(row, "FN01", "", "a");
        Check(history.Undo() && row.GetColumnValue("FN01") == "", "Undo failed");
        row.SetColumnValue("FN01", "b"); history.RecordSingleEdit(row, "FN01", "", "b");
        Check(!history.Redo() && row.GetColumnValue("FN01") == "b", "New edit retained obsolete redo branch");
        Check(history.Undo() && history.Redo() && row.GetColumnValue("FN01") == "b", "New history branch could not be replayed");
        Pass("Edit history clears obsolete redo branches after a new edit");
    }

    private static void NavigationPresentation()
    {
        var vm = new MainViewModel();
        vm.SelectedNavIndex = 4;
        Check(vm.Navigation.CurrentTabTitle.Contains("tổng hợp") && vm.Navigation.AggregateTabFontWeight == "Bold"
            && vm.Navigation.InputTabFontWeight == "Normal", "Navigation style bindings did not update");
        vm.SelectedNavIndex = 1;
        Check(vm.Navigation.CurrentTabTitle.Contains("gửi") && vm.Navigation.SubmitTabFontWeight == "Bold", "Navigation state did not follow selected tab");
        Pass("Navigation presentation tracks active tab independently of list state");
    }

    private static async Task ExcelImportAndComparison()
    {
        var directory = Path.Combine(Path.GetTempPath(), "VSR-test-architecture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "report.xlsx");
        try
        {
            var source = new List<IndicatorItem> { Indicator("a"), Indicator("b") };
            source[0].SetColumnValue("FN01", "12,5"); source[1].SetColumnValue("FN01", "7");
            Check((await ReportExcelExporter.ExportAsync(path, source, Headers())).Success, "Excel fixture failed");
            var target = new List<IndicatorItem> { Indicator("b"), Indicator("a") };
            var imported = await ReportExcelImporter.ImportAsync(path, target, Headers(), new ReportItem(), new AuthSession());
            Check(imported.Success && imported.MatchedCount == 2 && target[0].GetColumnValue("FN01") == "7"
                && target[1].GetColumnValue("FN01") == "12,5", "Import did not match reordered rows by indicator code");
            Check(ReportExcelComparer.ReadExcelHeaderColumns(path).Contains("Giá trị"), "Compare failed to read headers");
            target[0].SetColumnValue("FN01", "9");
            var differences = ReportExcelComparer.CompareWithExcelConfig(path, target, Headers(), false, true, false, false,
                new() { ["IndCode"] = "Mã chỉ tiêu" }, new() { ["FN01"] = "Giá trị" });
            Check(differences.Count == 1 && differences[0].Item == target[0] && target[0].GetColumnValue("FN01") == "9",
                "Comparison matched wrong row or modified local data");
            var before = target[0].GetColumnValue("FN01");
            var missing = await ReportExcelImporter.ImportAsync(path + ".missing", target, Headers(), new ReportItem(), new AuthSession());
            Check(!missing.Success && target[0].GetColumnValue("FN01") == before, "Missing import file changed data");
            Pass("Extracted Excel import matches reordered codes and comparison reports differences without mutation");
        }
        finally { if (File.Exists(path)) File.Delete(path); Directory.Delete(directory); }
    }
}

