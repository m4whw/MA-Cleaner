using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MACleaner.Models;

public enum CleanCategoryKind
{
    MemoryCache,
    UserTemp,
    WindowsTemp,
    Prefetch,
    WindowsUpdateCache,
    ThumbnailCache,
    ShaderCache,
    ErrorReports,
    DeliveryOptimization,
    BrowserCache,
    DnsCache,
    RecycleBin
}

public sealed class CleanCategory : INotifyPropertyChanged
{
    private bool _isSelected;
    private long _sizeBytes;
    private int _itemCount;
    private string _statusText = "";
    private bool _isBusy;

    public CleanCategoryKind Kind { get; init; }
    public string NameEn { get; init; } = "";
    public string NameAr { get; init; } = "";
    public string DescriptionEn { get; init; } = "";
    public string DescriptionAr { get; init; } = "";
    public string Badge { get; init; } = "";
    public bool RequiresAdmin { get; init; }
    public bool IsMemoryCategory => Kind == CleanCategoryKind.MemoryCache;
    public bool IsActionOnly => Kind == CleanCategoryKind.DnsCache;

    public string DisplayName { get; set; } = "";
    public string DisplayDescription { get; set; } = "";

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public long SizeBytes
    {
        get => _sizeBytes;
        set
        {
            if (_sizeBytes != value)
            {
                _sizeBytes = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SizeDisplay));
            }
        }
    }

    public int ItemCount
    {
        get => _itemCount;
        set
        {
            if (_itemCount != value)
            {
                _itemCount = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SizeDisplay));
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set { if (_isBusy != value) { _isBusy = value; OnPropertyChanged(); } }
    }

    public string SizeDisplay =>
        IsActionOnly
            ? (string.IsNullOrEmpty(_statusText) ? "DNS" : _statusText)
            : Services.FormatHelper.FormatBytes(_sizeBytes);

    public void ApplyLanguage(bool isArabic)
    {
        DisplayName = isArabic ? NameAr : NameEn;
        DisplayDescription = isArabic ? DescriptionAr : DescriptionEn;
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(DisplayDescription));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
