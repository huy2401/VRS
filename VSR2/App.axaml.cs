using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace VSR;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Tự động dọn dẹp các file tải về cập nhật dang dở từ các phiên trước nếu có
        Services.UpdateService.CleanupIncompleteDownloads();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
            desktop.Exit += (_, _) =>
            {
                Services.UpdateService.CleanupIncompleteDownloads();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}