using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MACleaner.Models;

public enum SystemToolGroup
{
    SystemRepair,
    NetworkRepair,
    QuickTools
}

public enum SystemToolExecutionMode
{
    ConsoleCommand,
    GuiLaunch,
    OpenFolder
}

public sealed class SystemToolCommand : INotifyPropertyChanged
{
    private string _statusText = "";
    private bool _isRunning;
    private string _displayName = "";
    private string _displayDescription = "";
    private string _groupLabel = "";
    private string _runButtonText = "Run";

    public string Id { get; init; } = "";
    public SystemToolGroup Group { get; init; }
    public SystemToolExecutionMode Mode { get; init; }
    public string Badge { get; init; } = "";
    public string NameEn { get; init; } = "";
    public string NameAr { get; init; } = "";
    public string DescriptionEn { get; init; } = "";
    public string DescriptionAr { get; init; } = "";
    public string DisplayCommand { get; init; } = "";
    public string Executable { get; init; } = "";
    public string Arguments { get; init; } = "";
    public bool RequiresAdmin { get; init; }
    public bool SuggestsRestart { get; init; }
    public bool IsLongRunning { get; init; }
    public bool UsesUnicodeOutput { get; init; }
    public int OrderNumber { get; init; }
    public bool IncludeInRunAll { get; init; }
    public string OrderBadge => OrderNumber > 0 ? $"#{OrderNumber}" : Badge;

    public string DisplayName
    {
        get => _displayName;
        private set { if (_displayName != value) { _displayName = value; OnPropertyChanged(); } }
    }

    public string DisplayDescription
    {
        get => _displayDescription;
        private set { if (_displayDescription != value) { _displayDescription = value; OnPropertyChanged(); } }
    }

    public string GroupLabel
    {
        get => _groupLabel;
        private set { if (_groupLabel != value) { _groupLabel = value; OnPropertyChanged(); } }
    }

    public string RunButtonText
    {
        get => _runButtonText;
        private set { if (_runButtonText != value) { _runButtonText = value; OnPropertyChanged(); } }
    }

    public string StatusText
    {
        get => _statusText;
        set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
    }

    public bool IsRunning
    {
        get => _isRunning;
        set { if (_isRunning != value) { _isRunning = value; OnPropertyChanged(); } }
    }

    public void ApplyLanguage(bool isArabic)
    {
        DisplayName = isArabic ? NameAr : NameEn;
        DisplayDescription = isArabic ? DescriptionAr : DescriptionEn;
        GroupLabel = Group switch
        {
            SystemToolGroup.SystemRepair => isArabic ? "إصلاح وصيانة النظام" : "System Repair",
            SystemToolGroup.NetworkRepair => isArabic ? "إصلاح الشبكة والإنترنت" : "Network Repair",
            SystemToolGroup.QuickTools => isArabic ? "أدوات ويندوز السريعة" : "Windows Quick Tools",
            _ => ""
        };
        RunButtonText = Mode switch
        {
            SystemToolExecutionMode.OpenFolder => isArabic ? "فتح" : "Open",
            SystemToolExecutionMode.GuiLaunch => isArabic ? "تشغيل" : "Launch",
            _ => isArabic ? "تنفيذ" : "Run"
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
