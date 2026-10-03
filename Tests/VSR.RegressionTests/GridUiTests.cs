using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VSR.Models;
using VSR.Services;
using VSR.ViewModels;
using VSR.Views;

internal static class GridUiTests
{
    public static async Task RunAsync()
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(TestApplication));
        try
        {
            await session.Dispatch(() =>
            {
                // Default constructors do not attach the IOC-loading handler in the editor.
                // The main window is never shown, so its login/update lifecycle cannot run.
                var main = new VSR.MainWindow { DataContext = new MainViewModel() };
                if (main.FindControl<DataGrid>("ReportsDataGrid") == null)
                    throw new InvalidOperationException("Main report grid did not load from XAML");
                main.Close();
                Console.WriteLine("PASS: Main window XAML constructs with composed view models");
    
                var vm = new ReportEditViewModel(new ReportItem(), new AuthSession());
                vm.DynamicHeaders.Add(new ColumnHeaderInfo { FldCode = "FN01", HeaderName = "Text", DataType = "String", ColWidth = 200 });
                vm.DynamicHeaders.Add(new ColumnHeaderInfo { FldCode = "FN02", HeaderName = "Number", DataType = "Real", ColWidth = 160 });
                var row = new IndicatorItem { IndId = "101", IndType = "1", IndCode = "A", IndName = "Fixture" };
                row.SetColumnValue("FN01", "1.234");
                row.SetColumnValue("FN02", "125");
                vm.AllIndicators.Add(row);
                vm.FilteredIndicators.Add(row);
                var window = new ReportEditWindow { DataContext = vm };
                var grid = window.FindControl<DataGrid>("IndicatorsGrid")!;
                var scroll = window.FindControl<ScrollViewer>("GridScrollViewer")!;
                using var interaction = new ReportGridInteraction(window, grid, scroll, () => vm, (_, _) => false, (_, _, _) => { });
                var builder = new ReportGridColumnBuilder(grid, () => vm, interaction);
                builder.Build();
                builder.Build();
                if (grid.Columns.Count != 7)
                    throw new InvalidOperationException("Rebuilding headers duplicated or lost columns");
                var column = (DataGridTemplateColumn)grid.Columns[5];
                var cell = column.CellTemplate!.Build(row)!;
                cell.DataContext = row;
                var text = cell.GetVisualDescendants().OfType<TextBox>().Single();
                if (text.Text != "1.234" || !Equals(text.Cursor, ReportGridCursors.ExcelCellCursor.Value))
                    throw new InvalidOperationException("String cell text or selection cursor changed");
                CheckFixedColumnCursors(grid);
                window.Close();
                Console.WriteLine("PASS: Editor column builder rebuilds safely and preserves string cell content/cursor");
                CheckHardLinkedCellIsReadOnly();
                CheckNumericCellEditing();
            }, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            // Dispatch completion can resume inline on the UI thread. Dispose waits
            // for that thread to exit, so always perform disposal on a worker.
            await Task.Run(session.Dispose).ConfigureAwait(false);
        }
    }

    private static void CheckHardLinkedCellIsReadOnly()
    {
        var vm = new ReportEditViewModel(new ReportItem(), new AuthSession());
        vm.DynamicHeaders.Add(new ColumnHeaderInfo { FldCode = "FC01", AttrCode = "NQ70_01", HeaderName = "Phương pháp", DataType = "String" });
        vm.DynamicHeaders.Add(new ColumnHeaderInfo { FldCode = "FN01", AttrCode = "NQ70_02", HeaderName = "Giá trị", DataType = "Real" });
        var row = new IndicatorItem { IndId = "6088943", IndType = "1", GroupId = "1", IndName = "Sản lượng điện" };
        row.SetColumnValue("FC01", "Tổng sản lượng điện thương phẩm thực tế bán ra");
        row.SetColumnValue("FN01", "163,143");
        row.MarkCellReadOnly("FC01");
        vm.AllIndicators.Add(row);
        vm.FilteredIndicators.Add(row);

        var grid = new DataGrid { ItemsSource = vm.FilteredIndicators, AutoGenerateColumns = false };
        for (var i = 0; i < 5; i++) grid.Columns.Add(new DataGridTextColumn());
        var scroll = new ScrollViewer { Content = grid };
        var host = new Window { Content = scroll, Width = 1100, Height = 350 };
        using var interaction = new ReportGridInteraction(host, grid, scroll, () => vm, (_, _) => false, (_, _, _) => { });
        new ReportGridColumnBuilder(grid, () => vm, interaction).Build();
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var readOnlyCell = ((DataGridTemplateColumn)grid.Columns[5]).CellTemplate!.Build(row)!;
            readOnlyCell.DataContext = row;
            var readOnlyEditor = readOnlyCell.GetVisualDescendants().OfType<TextBox>().Single();
            var readOnlyText = readOnlyCell.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.Contains("Tổng sản lượng") == true);
            if (readOnlyEditor.IsVisible || !readOnlyText.IsVisible || row.IsCellEditable("FC01"))
                throw new InvalidOperationException("Hard-linked IOC cell was still editable or its fixed value was hidden");

            var editableCell = ((DataGridTemplateColumn)grid.Columns[6]).CellTemplate!.Build(row)!;
            editableCell.DataContext = row;
            var editableEditor = editableCell.GetVisualDescendants().OfType<TextBox>().Single();
            if (!editableEditor.IsVisible || !row.IsCellEditable("FN01"))
                throw new InvalidOperationException("Normal cell beside hard-linked IOC cell became read-only");

            var clear = ReportClipboard.PlanClear(new[] { row }, new[] { "FC01", "FN01" });
            if (clear.Any(e => e.ColKey == "FC01") || clear.Count(e => e.ColKey == "FN01") != 1)
                throw new InvalidOperationException("Clear selection did not preserve the hard-linked IOC cell");

            var paste = ReportClipboard.PlanPaste("thay đổi\t200", new[] { row }, new[] { "FC01", "FN01" }, vm.DynamicHeaders.ToList(), 0, 0);
            if (paste.Edits.Any(e => e.ColKey == "FC01") || paste.Edits.Count(e => e.ColKey == "FN01") != 1)
                throw new InvalidOperationException("Clipboard paste did not skip the hard-linked IOC cell");
        }
        finally { host.Close(); }
        Console.WriteLine("PASS: IOC hard-linked cell stays visible/read-only while adjacent data remains editable; clear/paste skip the locked cell");
    }

    private static void CheckNumericCellEditing()
    {
        var vm = new ReportEditViewModel(new ReportItem(), new AuthSession());
        vm.DynamicHeaders.Add(new ColumnHeaderInfo
        {
            FldCode = "FN01", HeaderName = "Number", DataType = "Real", DecimalDigits = 4, ColWidth = 180
        });
        var row = new IndicatorItem { IndId = "104", IndType = "1", IndName = "Numeric fixture" };
        row.SetColumnValue("FN01", "104");
        vm.AllIndicators.Add(row);
        vm.FilteredIndicators.Add(row);
        var grid = new DataGrid { ItemsSource = vm.FilteredIndicators, AutoGenerateColumns = false };
        for (var i = 0; i < 5; i++)
            grid.Columns.Add(new DataGridTextColumn { Binding = new Avalonia.Data.Binding("IndName") });
        var scroll = new ScrollViewer { Content = grid };
        var host = new Window { Content = scroll, Width = 1200, Height = 400 };
        using var interaction = new ReportGridInteraction(host, grid, scroll, () => vm, (_, _) => false, (_, _, _) => { });
        new ReportGridColumnBuilder(grid, () => vm, interaction).Build();
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var editor = grid.GetVisualDescendants().OfType<TextBox>().Single(t => Equals(t.Tag, "FN01"));
            foreach (var (original, edit, committed) in new[]
            {
                ("104", "104", "104,2"),
                ("1.104", "1104", "1.104,2"),
                ("-104", "-104", "-104,2")
            })
            {
                row.SetColumnValue("FN01", original);
                Dispatcher.UIThread.RunJobs();
                var end = editor.TranslatePoint(new Point(editor.Bounds.Width - 9, editor.Bounds.Height / 2), host)!.Value;
                for (var click = 0; click < 2; click++)
                {
                    host.MouseDown(end, MouseButton.Left);
                    host.MouseUp(end, MouseButton.Left);
                    // The second click must place the caret before the next input,
                    // even when background dispatcher callbacks have not run yet.
                    if (click == 0) Dispatcher.UIThread.RunJobs();
                }
                if (!editor.IsFocused || editor.CaretIndex != edit.Length || editor.SelectionStart != editor.SelectionEnd)
                    throw new InvalidOperationException($"Double-click at end of {original} misplaced caret: focused={editor.IsFocused}, caret={editor.CaretIndex}, selection={editor.SelectionStart}:{editor.SelectionEnd}");
                host.KeyTextInput(",");
                if (editor.Text != edit + "," || editor.CaretIndex != edit.Length + 1)
                    throw new InvalidOperationException($"Appending decimal separator changed text/caret: '{editor.Text}', caret={editor.CaretIndex}");
                Dispatcher.UIThread.RunJobs();
                host.KeyTextInput("2");
                Dispatcher.UIThread.RunJobs();
                if (editor.Text != edit + ",2" || editor.CaretIndex != edit.Length + 2)
                    throw new InvalidOperationException($"Appending decimal digit failed: '{editor.Text}', caret={editor.CaretIndex}");
                grid.Focus();
                if (row.GetColumnValue("FN01") != committed)
                    throw new InvalidOperationException($"Decimal edit was not committed as {committed}");
                if (!vm.Undo(out _, out _) || row.GetColumnValue("FN01") != original)
                    throw new InvalidOperationException("Undo did not restore the original numeric cell");
                if (!vm.Redo(out _, out _) || row.GetColumnValue("FN01") != committed)
                    throw new InvalidOperationException("Redo did not restore the decimal edit");
            }

            row.SetColumnValue("FN01", "104");
            editor.Focus();
            Dispatcher.UIThread.RunJobs();
            host.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, null);
            host.KeyTextInput(",");
            host.KeyTextInput("2345");
            host.KeyTextInput("6");
            host.KeyTextInput(",");
            host.KeyTextInput("a");
            if (editor.Text != "104,2345")
                throw new InvalidOperationException("Keyboard editing or numeric precision/character validation regressed");
            grid.Focus();
            if (row.GetColumnValue("FN01") != "104,2345")
                throw new InvalidOperationException("Keyboard decimal edit was not committed");
        }
        finally { host.Close(); }
        Console.WriteLine("PASS: Double-click places the numeric caret before typing; decimal edits preserve grouping, signs, undo/redo and precision limits");
    }

    private static void CheckFixedColumnCursors(DataGrid grid)
    {
        var row = new IndicatorItem
        {
            IndId = "-1", IsSubInd = true, IndType = "1", IndCode = "NEW",
            IndName = "Chỉ tiêu mới", IndUnit = "Tấn"
        };
        var panel = new StackPanel();
        var selectionTarget = new Button { Content = "Leave editor", Focusable = true };
        panel.Children.Add(selectionTarget);
        var editors = new List<TextBox>();
        foreach (var index in new[] { 1, 2, 3, 4 })
        {
            var cell = ((DataGridTemplateColumn)grid.Columns[index]).CellTemplate!.Build(row)!;
            cell.DataContext = row;
            panel.Children.Add(cell);
            editors.Add(cell.GetVisualDescendants().OfType<TextBox>().Single());
        }
        var host = new Window { Content = panel, Width = 700, Height = 500 };
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            selectionTarget.Focus();
            foreach (var editor in editors)
            {
                var field = editor.Tag?.ToString() ?? "unknown";
                CheckCursor(editor, ReportGridCursors.ExcelCellCursor.Value, field + " before editing");
                var position = editor.TranslatePoint(new Point(10, 10), host)!.Value;
                host.MouseMove(position);
                CheckCursor(editor, ReportGridCursors.ExcelCellCursor.Value, field + " on hover");
                editor.Focus();
                CheckCursor(editor, ReportGridCursors.CellTextCursor.Value, field + " while editing");
                selectionTarget.Focus();
                CheckCursor(editor, ReportGridCursors.ExcelCellCursor.Value, field + " after editing");
                editor.DataContext = new IndicatorItem { IsSubInd = true, IndType = "1", IndName = "Reused row" };
                CheckCursor(editor, ReportGridCursors.ExcelCellCursor.Value, field + " after reuse");
            }
        }
        finally { host.Close(); }
        Console.WriteLine("PASS: All four fixed columns show cross on hover, I-beam during editing and cross after blur/reuse");
    }

    private static void CheckCursor(TextBox editor, Cursor expected, string context)
    {
        var children = editor.GetVisualDescendants().OfType<InputElement>().ToArray();
        if (children.Length == 0) throw new InvalidOperationException("TextBox theme was not applied: " + context);
        if (!Equals(editor.Cursor, expected) || children.Any(child => !Equals(child.Cursor, expected)))
            throw new InvalidOperationException("Wrong cursor on editor or theme child: " + context + "; focused=" + editor.IsFocused
                + "; editor=" + Equals(editor.Cursor, expected) + "; children="
                + string.Join(",", children.Where(child => !Equals(child.Cursor, expected)).Select(child => child.GetType().Name)));
    }
}

public sealed class TestApplication : Application
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApplication>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://VSR.RegressionTests/"))
        {
            Source = new Uri("avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml")
        });
    }
}
