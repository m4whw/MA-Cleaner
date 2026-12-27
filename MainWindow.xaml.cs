using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MACleaner.Models;
using MACleaner.Services;
using WinForms = System.Windows.Forms;

namespace MACleaner;

public partial class MainWindow : Window
{
    private readonly MemoryCleanerService _memoryService = new();
    private readonly DiskCleanerService _diskService = new();
    private readonly ObservableCollection<CleanCategory> _categories = new();
    private readonly DispatcherTimer _ramTimer;

    private WinForms.NotifyIcon? _trayIcon;
    private bool _isArabic = true;
    private bool _isBusy;
    private bool _autoCleanEnabled;
    private DateTime _lastAutoCleanUtc = DateTime.MinValue;
    private bool _reallyExiting;

    public MainWindow()
    {
        InitializeComponent();

        foreach (var cat in DiskCleanerService.CreateDefaultCategories())
            _categories.Add(cat);

        CategoriesList.ItemsSource = _categories;

        _ramTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _ramTimer.Tick += (_, _) => UpdateMemoryStats();

        SourceInitialized += (_, _) => EnableDarkTitleBar();
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        SetupTrayIcon();
        ApplyLanguage();
        UpdateAdminBadge();
        UpdateMemoryStats();
        _ramTimer.Start();

        await RunScanAsync();
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_reallyExiting && _autoCleanEnabled)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _ramTimer.Stop();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }

    private void SetupTrayIcon()
    {
        try
        {
            Icon? appIcon = null;
            var uri = new Uri("pack://application:,,,/assets/favicon.ico");
            var streamInfo = System.Windows.Application.GetResourceStream(uri);
            if (streamInfo != null)
            {
                using var s = streamInfo.Stream;
                appIcon = new Icon(s);
            }

            _trayIcon = new WinForms.NotifyIcon
            {
                Icon = appIcon ?? SystemIcons.Application,
                Text = "MA Cleaner",
                Visible = true
            };

            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("Open MA Cleaner", null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
            menu.Items.Add("Purge RAM Cache", null, async (_, _) => await Dispatcher.InvokeAsync(() => RunRamOnlyCleanAsync()));
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(() =>
            {
                _reallyExiting = true;
                Close();
            }));

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
        }
        catch { /* ignore tray errors on restricted shells */ }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void UpdateAdminBadge()
    {
        bool isAdmin = MemoryCleanerService.IsAdministrator();
        if (isAdmin)
        {
            AdminBadgeText.Text = _isArabic ? "مسؤول (Admin)" : "Administrator";
            AdminBadge.Background = (System.Windows.Media.Brush)FindResource("SuccessSoft");
            AdminBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("SuccessGreen");
        }
        else
        {
            AdminBadgeText.Text = _isArabic ? "وضع محدود" : "Standard Mode";
            AdminBadge.Background = (System.Windows.Media.Brush)FindResource("GoldSoft");
            AdminBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("WarningAmber");
        }
    }

    private void UpdateMemoryStats()
    {
        var snap = _memoryService.GetSnapshot();

        ValInUse.Text = FormatHelper.FormatBytes(snap.InUseBytes);
        ValCached.Text = FormatHelper.FormatBytes(snap.CachedBytes);
        ValAvailable.Text = FormatHelper.FormatBytes(snap.AvailableBytes);
        ValTotal.Text = FormatHelper.FormatBytes(snap.TotalBytes);
        MemPctBadge.Text = $"{snap.UsagePercent}%";

        // Update Memory category live size
        var memCat = _categories.FirstOrDefault(c => c.Kind == CleanCategoryKind.MemoryCache);
        if (memCat != null && !memCat.IsBusy)
            memCat.SizeBytes = snap.CachedBytes;

        // Update segmented bar
        if (snap.TotalBytes > 0)
        {
            double inUsePct = Math.Clamp(snap.InUseBytes * 100.0 / snap.TotalBytes, 1, 98);
            double cachedPct = Math.Clamp(snap.CachedBytes * 100.0 / snap.TotalBytes, 0, Math.Max(0, 100 - inUsePct));
            double freePct = Math.Max(0, 100 - inUsePct - cachedPct);

            BarInUseCol.Width = new GridLength(inUsePct, GridUnitType.Star);
            BarCachedCol.Width = new GridLength(cachedPct, GridUnitType.Star);
            BarFreeCol.Width = new GridLength(freePct, GridUnitType.Star);
        }

        // Auto-clean RAM if enabled and usage > 80% (cooldown 5 minutes)
        if (_autoCleanEnabled && !_isBusy && snap.UsagePercent >= 80 &&
            (DateTime.UtcNow - _lastAutoCleanUtc) > TimeSpan.FromMinutes(5))
        {
            _lastAutoCleanUtc = DateTime.UtcNow;
            _ = RunRamOnlyCleanAsync(isAuto: true);
        }
    }

    private async Task RunScanAsync()
    {
        if (_isBusy) return;
        SetBusy(true);
        StatusBanner.Text = _isArabic ? "جاري فحص ملفات الكاش والذاكرة..." : "Analyzing memory and safe cache folders...";

        try
        {
            UpdateMemoryStats();
            long totalDiskBytes = 0;

            var diskCats = _categories.Where(c => !c.IsMemoryCategory).ToList();
            int idx = 0;

            foreach (var cat in diskCats)
            {
                cat.StatusText = _isArabic ? "فحص..." : "Scanning...";
                var res = await Task.Run(() => _diskService.ScanCategory(cat.Kind));
                cat.SizeBytes = res.TotalBytes;
                cat.ItemCount = res.FileCount;
                cat.StatusText = cat.IsActionOnly
                    ? (_isArabic ? "جاهز" : "Ready")
                    : (res.FileCount > 0
                        ? (_isArabic ? $"{res.FileCount:N0} ملف" : $"{res.FileCount:N0} files")
                        : (_isArabic ? "نظيف" : "Clean"));

                if (cat.IsSelected)
                    totalDiskBytes += res.TotalBytes;

                idx++;
                ActionProgress.Value = idx * 100.0 / diskCats.Count;
            }

            UpdateReclaimableSummary();
            StatusBanner.Text = _isArabic
                ? $"اكتمل الفحص — يمكن تحرير {FormatHelper.FormatBytes(totalDiskBytes)} من القرص + كاش الرام بأمان."
                : $"Analysis complete — {FormatHelper.FormatBytes(totalDiskBytes)} of safe disk cache + RAM cache ready.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RunRamOnlyCleanAsync(bool isAuto = false)
    {
        if (_isBusy) return;
        SetBusy(true);
        StatusBanner.Text = _isArabic ? "جاري تفريغ كاش الرام (Standby & Working Sets)..." : "Purging RAM Standby List & Working Sets...";

        try
        {
            var memCat = _categories.FirstOrDefault(c => c.Kind == CleanCategoryKind.MemoryCache);
            if (memCat != null) memCat.IsBusy = true;

            var res = await Task.Run(() => _memoryService.CleanMemoryCache());
            UpdateMemoryStats();

            if (memCat != null)
            {
                memCat.IsBusy = false;
                memCat.StatusText = res.Success
                    ? (_isArabic ? $"تم تحرير {FormatHelper.FormatBytes(res.FreedBytes)}" : $"Freed {FormatHelper.FormatBytes(res.FreedBytes)}")
                    : (_isArabic ? "يتطلب صلاحية مسؤول" : "Admin required");
            }

            StatusBanner.Text = res.Success
                ? (_isArabic
                    ? $"{(isAuto ? "[تنظيف تلقائي] " : "")}تم تنظيف كاش الرام بنجاح — الكاش انخفض من {FormatHelper.FormatBytes(res.CachedBeforeBytes)} إلى {FormatHelper.FormatBytes(res.CachedAfterBytes)}."
                    : $"{(isAuto ? "[Auto-clean] " : "")}RAM cache purged — cached memory reduced from {FormatHelper.FormatBytes(res.CachedBeforeBytes)} to {FormatHelper.FormatBytes(res.CachedAfterBytes)}.")
                : (_isArabic
                    ? $"تعذّر تفريغ كاش الرام: {res.Detail}"
                    : $"Could not purge RAM cache: {res.Detail}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void CleanBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy) return;
        var selected = _categories.Where(c => c.IsSelected).ToList();
        if (selected.Count == 0)
        {
            StatusBanner.Text = _isArabic ? "اختر عنصراً واحداً على الأقل للتنظيف." : "Select at least one category to clean.";
            return;
        }

        SetBusy(true);
        long totalDiskFreed = 0;
        int totalDeleted = 0;
        int totalSkipped = 0;
        long ramFreed = 0;

        try
        {
            int done = 0;
            foreach (var cat in selected)
            {
                cat.IsBusy = true;
                cat.StatusText = _isArabic ? "جاري التنظيف..." : "Cleaning...";
                StatusBanner.Text = _isArabic ? $"جاري تنظيف: {cat.DisplayName}..." : $"Cleaning: {cat.DisplayName}...";

                if (cat.IsMemoryCategory)
                {
                    var memRes = await Task.Run(() => _memoryService.CleanMemoryCache());
                    ramFreed = memRes.FreedBytes;
                    cat.StatusText = memRes.Success
                        ? (_isArabic ? $"تم تحرير {FormatHelper.FormatBytes(memRes.FreedBytes)}" : $"Freed {FormatHelper.FormatBytes(memRes.FreedBytes)}")
                        : (_isArabic ? "يتطلب مسؤول" : "Admin needed");
                    UpdateMemoryStats();
                }
                else
                {
                    var diskRes = await Task.Run(() => _diskService.CleanCategory(cat.Kind));
                    totalDiskFreed += diskRes.FreedBytes;
                    totalDeleted += diskRes.DeletedFiles;
                    totalSkipped += diskRes.SkippedFiles;

                    var rescan = await Task.Run(() => _diskService.ScanCategory(cat.Kind));
                    cat.SizeBytes = rescan.TotalBytes;
                    cat.ItemCount = rescan.FileCount;
                    cat.StatusText = cat.IsActionOnly
                        ? (_isArabic ? "تم التنظيف ✓" : "Flushed ✓")
                        : (_isArabic
                            ? $"تم مسح {FormatHelper.FormatBytes(diskRes.FreedBytes)} ✓"
                            : $"Freed {FormatHelper.FormatBytes(diskRes.FreedBytes)} ✓");
                }

                cat.IsBusy = false;
                done++;
                ActionProgress.Value = done * 100.0 / selected.Count;
            }

            UpdateReclaimableSummary();

            StatusBanner.Text = _isArabic
                ? $"تم التنظيف بنجاح! تم تحرير {FormatHelper.FormatBytes(totalDiskFreed)} من القرص ({totalDeleted:N0} ملف، تخطّي {totalSkipped:N0} قيد الاستخدام) + {FormatHelper.FormatBytes(ramFreed)} من الرام."
                : $"Cleanup complete! Freed {FormatHelper.FormatBytes(totalDiskFreed)} on disk ({totalDeleted:N0} files, {totalSkipped:N0} in-use skipped) + {FormatHelper.FormatBytes(ramFreed)} RAM.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void UpdateReclaimableSummary()
    {
        long diskSelected = _categories.Where(c => !c.IsMemoryCategory && c.IsSelected).Sum(c => c.SizeBytes);
        TotalReclaimableText.Text = _isArabic
            ? $"({FormatHelper.FormatBytes(diskSelected)} على القرص)"
            : $"({FormatHelper.FormatBytes(diskSelected)} on disk)";
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        ScanBtn.IsEnabled = !busy;
        CleanBtn.IsEnabled = !busy;
        CleanRamNowBtn.IsEnabled = !busy;
        ActionProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (!busy) ActionProgress.Value = 0;
    }

    private async void ScanBtn_Click(object sender, RoutedEventArgs e) => await RunScanAsync();

    private async void CleanRamNowBtn_Click(object sender, RoutedEventArgs e) => await RunRamOnlyCleanAsync();

    private void SelectSafeBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var cat in _categories)
            cat.IsSelected = cat.Kind != CleanCategoryKind.RecycleBin;
        UpdateReclaimableSummary();
    }

    private void SelectAllBtn_Click(object sender, RoutedEventArgs e)
    {
        bool allSelected = _categories.All(c => c.IsSelected);
        foreach (var cat in _categories)
            cat.IsSelected = !allSelected;
        UpdateReclaimableSummary();
    }

    private void AutoCleanCheck_Changed(object sender, RoutedEventArgs e)
    {
        _autoCleanEnabled = AutoCleanCheck.IsChecked == true;
    }

    private void TrayButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void LangButton_Click(object sender, RoutedEventArgs e)
    {
        _isArabic = !_isArabic;
        ApplyLanguage();
    }

    private void ApplyLanguage()
    {
        RootGrid.FlowDirection = _isArabic ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;
        LangButton.Content = _isArabic ? "EN" : "العربية";
        TrayButton.Content = _isArabic ? "تصغير للشريط" : "Minimize to Tray";
        SubtitleText.Text = _isArabic
            ? "برنامج سطح مكتب خفيف لتنظيف كاش الرام وملفات Temp والكاش غير الضروري بأمان"
            : "Lightweight Windows Memory & Safe Cache Cleaner";

        MemHeaderTitle.Text = _isArabic ? "مراقبة الذاكرة (RAM) مباشرة" : "Live Memory Monitor";
        AutoCleanCheck.Content = _isArabic ? "تنظيف تلقائي للرام عند تجاوز 80%" : "Auto-clean RAM > 80%";
        CleanRamNowBtn.Content = _isArabic ? "تفريغ كاش الرام الآن" : "Purge RAM Cache";

        LblInUse.Text = _isArabic ? "المستخدم (In Use)" : "In Use";
        LblCached.Text = _isArabic ? "الكاش (Cached)" : "Cached (Standby)";
        LblAvailable.Text = _isArabic ? "المتاح (Available)" : "Available";
        LblTotal.Text = _isArabic ? "إجمالي الرام" : "Total RAM";

        CategoriesTitle.Text = _isArabic ? "عناصر التنظيف الآمنة" : "Safe Cleanup Targets";
        SelectSafeBtn.Content = _isArabic ? "الوضع الآمن" : "Safe Defaults";
        SelectAllBtn.Content = _isArabic ? "تحديد الكل" : "Select All";
        ScanBtn.Content = _isArabic ? "فحص وتحليل" : "Analyze";
        CleanBtn.Content = _isArabic ? "تنظيف الآن" : "Clean Now";

        UpdateAdminBadge();
        foreach (var cat in _categories)
            cat.ApplyLanguage(_isArabic);

        UpdateReclaimableSummary();
    }

    private void EnableDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int useDark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int));
        }
        catch { /* ignore on older Windows builds */ }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
