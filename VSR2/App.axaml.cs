using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using VSR.Views.Mobile;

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
            // Nếu truyền cờ --mobile thì mở khung giả lập điện thoại ngay trên máy tính
            bool runMobile = desktop.Args != null && Array.Exists(desktop.Args, a => a.Equals("--mobile", StringComparison.OrdinalIgnoreCase));
            if (runMobile)
            {
                desktop.MainWindow = new MobileSimulatorWindow();
            }
            else
            {
                desktop.MainWindow = new MainWindow();
            }

            desktop.Exit += (_, _) =>
            {
                Services.UpdateService.CleanupIncompleteDownloads();
            };
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            // Điểm khởi chạy chính khi ứng dụng chạy trên nền tảng di động (Android / iOS)
            singleView.MainView = new MobileMainView();
        }

        base.OnFrameworkInitializationCompleted();
    }
}