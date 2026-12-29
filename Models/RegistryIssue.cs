using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Win32;

namespace MACleaner.Models;

public enum RegistryIssueCategory
{
    MuiCache,
    CompatStore,
    CompatLayers,
    AppPaths
}

public sealed class RegistryIssue : INotifyPropertyChanged
{
    private bool _isSelected = true;
    private string _categoryDisplay = "";
    private string _reasonDisplay = "";

    public RegistryIssueCategory Category { get; init; }
    public RegistryHive Hive { get; init; }
    public string SubKeyPath { get; init; } = "";
    public string? ValueName { get; init; } // null when deleting an entire safe leaf subkey (App Paths)
    public bool DeleteSubKey { get; init; }
    public string MissingTargetPath { get; init; } = "";
    public string DisplayKeyPath { get; init; } = "";
    public string Badge { get; init; } = "";

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public string CategoryDisplay
    {
        get => _categoryDisplay;
        private set { if (_categoryDisplay != value) { _categoryDisplay = value; OnPropertyChanged(); } }
    }

    public string ReasonDisplay
    {
        get => _reasonDisplay;
        private set { if (_reasonDisplay != value) { _reasonDisplay = value; OnPropertyChanged(); } }
    }

    public void ApplyLanguage(bool isArabic)
    {
        CategoryDisplay = Category switch
        {
            RegistryIssueCategory.MuiCache => isArabic ? "كاش أسماء البرامج (MUI Cache)" : "Stale App Name Cache (MUI Cache)",
            RegistryIssueCategory.CompatStore => isArabic ? "سجل التوافق القديم (Compat Store)" : "Old Compatibility Cache",
            RegistryIssueCategory.CompatLayers => isArabic ? "إعدادات توافق لبرامج محذوفة" : "Orphaned Compatibility Flags",
            RegistryIssueCategory.AppPaths => isArabic ? "مسار تطبيق محذوف (App Paths)" : "Orphaned App Path",
            _ => ""
        };

        ReasonDisplay = isArabic
            ? $"الملف غير موجود على القرص: {MissingTargetPath}"
            : $"Target file no longer exists: {MissingTargetPath}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
