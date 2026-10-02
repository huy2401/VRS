using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VSR.Models;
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
            }, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            // Dispatch completion can resume inline on the UI thread. Dispose waits
            // for that thread to exit, so always perform disposal on a worker.
            await Task.Run(session.Dispose).ConfigureAwait(false);
        }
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
