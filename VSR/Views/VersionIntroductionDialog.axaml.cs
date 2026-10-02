using Avalonia.Controls;
using Avalonia.Interactivity;
using VSR.Services;

namespace VSR.Views;

public partial class VersionIntroductionDialog : Window
{
    public VersionIntroductionDialog()
    {
        InitializeComponent();
    }

    public VersionIntroductionDialog(VersionIntroduction introduction) : this()
    {
        TxtTitle.Text = introduction.Title;
        TxtVersion.Text = $"Phiên bản {introduction.Version}";
        FeaturesList.ItemsSource = introduction.Features;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
