using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.Linq;

namespace VSR.Views;

/// <summary>Con trỏ chữ thập khi chọn ô; chữ I khi TextBox đang nhận nhập liệu.</summary>
public sealed class ReportCellCursorBehavior : AvaloniaObject
{
    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<ReportCellCursorBehavior, TextBox, bool>("Enabled");

    public static bool GetEnabled(TextBox editor) => editor.GetValue(EnabledProperty);
    public static void SetEnabled(TextBox editor, bool value) => editor.SetValue(EnabledProperty, value);

    static ReportCellCursorBehavior()
    {
        EnabledProperty.Changed.AddClassHandler<TextBox>((editor, _) =>
        {
            if (GetEnabled(editor))
            {
                editor.TemplateApplied += OnTemplateApplied;
                editor.Loaded += OnFocusChanged;
                editor.PointerEntered += OnPointerEntered;
                editor.GotFocus += OnFocusChanged;
                editor.LostFocus += OnFocusChanged;
                Update(editor);
            }
            else
            {
                editor.TemplateApplied -= OnTemplateApplied;
                editor.Loaded -= OnFocusChanged;
                editor.PointerEntered -= OnPointerEntered;
                editor.GotFocus -= OnFocusChanged;
                editor.LostFocus -= OnFocusChanged;
                editor.ClearValue(InputElement.CursorProperty);
                foreach (var child in editor.GetVisualDescendants().OfType<InputElement>())
                    child.ClearValue(InputElement.CursorProperty);
            }
        });
    }

    private static void OnTemplateApplied(object? sender, TemplateAppliedEventArgs e) => Update((TextBox)sender!);
    private static void OnPointerEntered(object? sender, PointerEventArgs e) => Update((TextBox)sender!);
    private static void OnFocusChanged(object? sender, RoutedEventArgs e) => Update((TextBox)sender!);

    private static void Update(TextBox editor)
    {
        var cursor = editor.IsFocused ? ReportGridCursors.CellTextCursor.Value : ReportGridCursors.ExcelCellCursor.Value;
        editor.Cursor = cursor;
        // Fluent's TextBox template also sets Ibeam locally on its children.
        // Updating only TextBox.Cursor leaves the text area showing the wrong cursor.
        foreach (var child in editor.GetVisualDescendants().OfType<InputElement>())
            child.Cursor = cursor;
    }
}
