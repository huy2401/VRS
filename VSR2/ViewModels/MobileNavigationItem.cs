namespace VSR.ViewModels;

public sealed class MobileNavigationItem : ViewModelBase
{
    private string _badgeText = string.Empty;

    public MobileNavigationItem(int index, string icon, string label)
    {
        Index = index;
        Icon = icon;
        Label = label;
    }

    public int Index { get; }
    public string Icon { get; }
    public string Label { get; }

    public string BadgeText
    {
        get => _badgeText;
        set
        {
            if (SetProperty(ref _badgeText, value))
                OnPropertyChanged(nameof(HasBadge));
        }
    }

    public bool HasBadge => !string.IsNullOrWhiteSpace(BadgeText);
}
