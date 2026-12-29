using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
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
    private readonly SystemToolsService _toolsService = new();
    private readonly RegistryCleanerService _registryService = new();
    private readonly ResultAnalyzerService _analyzerService = new();

    private readonly ObservableCollection<CleanCategory> _categories = new();
    private readonly List<SystemToolCommand> _allTools = new();
    private readonly ObservableCollection<SystemToolCommand> _visibleTools = new();
    private readonly ObservableCollection<RegistryIssue> _registryIssues = new();
    private readonly DispatcherTimer _ramTimer;
    private readonly StringBuilder _consoleBuffer = new();

    private WinForms.NotifyIcon? _trayIcon;
    private CancellationTokenSource? _toolCts;
    private SmartAnalysisResult? _lastAnalysis;
    private string _activeToolFilter = "All";
    private bool _isArabic = true;
    private bool _isBusy;
    private bool _isToolRunning;
    private bool _isRegBusy;
    private bool _autoCleanEnabled;
    private DateTime _lastAutoCleanUtc = DateTime.MinValue;
    private bool _reallyExiting;

    public MainWindow()
    {
        InitializeComponent();

        foreach (var cat in DiskCleanerService.CreateDefaultCategories())
            _categories.Add(cat);

        foreach (var tool in SystemToolsService.CreateDefaultTools())
        {
            _allTools.Add(tool);
            _visibleTools.Add(tool);
        }

        CategoriesList.ItemsSource = _categories;
        ToolsList.ItemsSource = _visibleTools;
        RegistryIssuesList.ItemsSource = _registryIssues;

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

        try { _toolCts?.Cancel(); } catch { /* ignore */ }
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

        var memCat = _categories.FirstOrDefault(c => c.Kind == CleanCategoryKind.MemoryCache);
        if (memCat != null && !memCat.IsBusy)
            memCat.SizeBytes = snap.CachedBytes;

        if (snap.TotalBytes > 0)
        {
            double inUsePct = Math.Clamp(snap.InUseBytes * 100.0 / snap.TotalBytes, 1, 98);
            double cachedPct = Math.Clamp(snap.CachedBytes * 100.0 / snap.TotalBytes, 0, Math.Max(0, 100 - inUsePct));
            double freePct = Math.Max(0, 100 - inUsePct - cachedPct);

            BarInUseCol.Width = new GridLength(inUsePct, GridUnitType.Star);
            BarCachedCol.Width = new GridLength(cachedPct, GridUnitType.Star);
            BarFreeCol.Width = new GridLength(freePct, GridUnitType.Star);
        }

        if (_autoCleanEnabled && !_isBusy && snap.UsagePercent >= 80 &&
            (DateTime.UtcNow - _lastAutoCleanUtc) > TimeSpan.FromMinutes(5))
        {
            _lastAutoCleanUtc = DateTime.UtcNow;
            _ = RunRamOnlyCleanAsync(isAuto: true);
        }
    }

    // ==================== TAB NAVIGATION ====================

    private void SwitchTab(int tabIndex)
    {
        var active = (Style)FindResource("TabPillButtonActive");
        var normal = (Style)FindResource("TabPillButton");

        CleanerPanel.Visibility = tabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        ToolsPanel.Visibility = tabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        RegistryPanel.Visibility = tabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

        TabCleanerBtn.Style = tabIndex == 0 ? active : normal;
        TabToolsBtn.Style = tabIndex == 1 ? active : normal;
        TabRegistryBtn.Style = tabIndex == 2 ? active : normal;
    }

    private void TabCleanerBtn_Click(object sender, RoutedEventArgs e) => SwitchTab(0);
    private void TabToolsBtn_Click(object sender, RoutedEventArgs e) => SwitchTab(1);
    private void TabRegistryBtn_Click(object sender, RoutedEventArgs e) => SwitchTab(2);

    // ==================== TAB 1: SAFE CLEANER ====================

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
        bool hadFailure = false;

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
                    if (!memRes.Success) hadFailure = true;
                    cat.StatusText = memRes.Success
                        ? (_isArabic ? $"تم تحرير {FormatHelper.FormatBytes(memRes.FreedBytes)}" : $"Freed {FormatHelper.FormatBytes(memRes.FreedBytes)}")
                        : (_isArabic ? "يتطلب مسؤول" : "Admin needed");
                    UpdateMemoryStats();
                }
                else
                {
                    var diskRes = await Task.Run(() => _diskService.CleanCategory(cat.Kind));
                    if (!diskRes.ActionSucceeded) hadFailure = true;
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
            var analysis = _analyzerService.AnalyzeCleanup(totalDiskFreed, totalDeleted, totalSkipped, ramFreed, hadFailure);
            StatusBanner.Text = _isArabic
                ? $"[{analysis.TitleAr}] {analysis.DetailAr}"
                : $"[{analysis.TitleEn}] {analysis.DetailEn}";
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

    // ==================== TAB 2: SYSTEM & NETWORK TOOLS ====================

    private void FilterTools_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string filter)
            return;

        _activeToolFilter = filter;
        ApplyToolsFilter();
    }

    private void ApplyToolsFilter()
    {
        var activeStyle = (Style)FindResource("TabPillButtonActive");
        var normalStyle = (Style)FindResource("TabPillButton");

        FilterAllBtn.Style = _activeToolFilter == "All" ? activeStyle : normalStyle;
        FilterSystemBtn.Style = _activeToolFilter == "SystemRepair" ? activeStyle : normalStyle;
        FilterNetworkBtn.Style = _activeToolFilter == "NetworkRepair" ? activeStyle : normalStyle;
        FilterQuickBtn.Style = _activeToolFilter == "QuickTools" ? activeStyle : normalStyle;

        _visibleTools.Clear();
        foreach (var tool in _allTools)
        {
            if (_activeToolFilter == "All" || tool.Group.ToString() == _activeToolFilter)
                _visibleTools.Add(tool);
        }
    }

    private async void RunToolBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not SystemToolCommand tool)
            return;

        await ExecuteToolAsync(tool);
    }

    private async void RunAllToolsBtn_Click(object sender, RoutedEventArgs e)
    {
        var orderedTools = _allTools
            .Where(t => t.IncludeInRunAll)
            .OrderBy(t => t.OrderNumber)
            .ToList();

        await RunToolSequenceAsync(
            orderedTools,
            _isArabic ? "التشغيل الشامل لجميع أوامر الصيانة والشبكة بالترتيب (1 → 13)" : "Full Ordered Maintenance & Network Run (1 → 13)");
    }

    private async void QuickNetFixBtn_Click(object sender, RoutedEventArgs e)
    {
        string[] sequenceIds = ["ipconfig-flushdns", "ipconfig-release", "ipconfig-renew"];
        var tools = sequenceIds
            .Select(id => _allTools.FirstOrDefault(t => t.Id == id))
            .Where(t => t != null)
            .Cast<SystemToolCommand>()
            .ToList();

        await RunToolSequenceAsync(
            tools,
            _isArabic ? "إصلاح الشبكة السريع (flushdns → release → renew)" : "Quick Network Fix (flushdns → release → renew)");
    }

    private async Task RunToolSequenceAsync(List<SystemToolCommand> tools, string batchTitle)
    {
        if (_isToolRunning)
        {
            ConsoleStatusText.Text = _isArabic
                ? "يوجد أمر قيد التنفيذ حالياً — انتظر انتهاءه أو أوقفه أولاً."
                : "Another command is currently running — wait or click Stop first.";
            return;
        }

        AppendConsoleLine("====================================================");
        AppendConsoleLine($"[{DateTime.Now:HH:mm:ss}] {batchTitle}");

        SetToolRunning(true);
        _toolCts = new CancellationTokenSource();
        var batchAnalyses = new List<(SystemToolCommand Tool, SmartAnalysisResult Analysis)>();

        try
        {
            int idx = 0;
            foreach (var tool in tools)
            {
                if (_toolCts.IsCancellationRequested) break;
                idx++;

                if (tool.RequiresAdmin && !MemoryCleanerService.IsAdministrator())
                {
                    tool.StatusText = _isArabic ? "يتطلب مسؤول" : "Admin needed";
                    AppendConsoleLine($"[SKIP] {tool.DisplayCommand} requires Administrator privileges.");
                    continue;
                }

                tool.IsRunning = true;
                tool.StatusText = _isArabic ? "قيد التنفيذ..." : "Running...";
                ConsoleStatusText.Text = _isArabic
                    ? $"({idx}/{tools.Count}) جاري تنفيذ: {tool.DisplayCommand}"
                    : $"({idx}/{tools.Count}) Running: {tool.DisplayCommand}";

                AppendConsoleLine($"\n[{idx}/{tools.Count}] > {tool.DisplayCommand}");
                var result = await _toolsService.RunToolAsync(tool, AppendConsoleLineThreadSafe, _toolCts.Token);
                var analysis = _analyzerService.AnalyzeToolOutput(tool, result, result.CapturedOutput);
                batchAnalyses.Add((tool, analysis));

                tool.IsRunning = false;
                tool.StatusText = GetShortStatusBadge(analysis.Severity);
                AppendConsoleLine($"[Analysis] {(_isArabic ? analysis.TitleAr : analysis.TitleEn)} (Exit {result.ExitCode})");
                ShowSmartAnalysis(analysis);
            }

            var summary = _analyzerService.AnalyzeBatchSummary(batchAnalyses, _toolCts.IsCancellationRequested);
            ShowSmartAnalysis(summary);
            ConsoleStatusText.Text = _isArabic ? summary.TitleAr : summary.TitleEn;
            AppendConsoleLine("====================================================");
            AppendConsoleLine($"[SUMMARY] {(_isArabic ? summary.TitleAr : summary.TitleEn)}");
        }
        finally
        {
            _toolCts?.Dispose();
            _toolCts = null;
            SetToolRunning(false);
        }
    }

    private async Task ExecuteToolAsync(SystemToolCommand tool)
    {
        if (tool.Mode != SystemToolExecutionMode.ConsoleCommand)
        {
            AppendConsoleLine($"[{DateTime.Now:HH:mm:ss}] > {tool.DisplayCommand}");
            var res = await _toolsService.RunToolAsync(tool, AppendConsoleLineThreadSafe);
            tool.StatusText = res.Success
                ? (_isArabic ? "تم الفتح ✓" : "Launched ✓")
                : (_isArabic ? "فشل" : "Failed");
            ConsoleStatusText.Text = res.Success
                ? (_isArabic ? $"تم تشغيل {tool.DisplayName}" : $"Launched {tool.DisplayName}")
                : (_isArabic ? $"تعذّر التشغيل: {res.Detail}" : $"Launch failed: {res.Detail}");
            return;
        }

        if (_isToolRunning)
        {
            ConsoleStatusText.Text = _isArabic
                ? "يوجد أمر قيد التنفيذ حالياً — انتظر انتهاءه أو اضغط إيقاف."
                : "Another command is already running — wait or press Stop.";
            return;
        }

        if (tool.RequiresAdmin && !MemoryCleanerService.IsAdministrator())
        {
            AppendConsoleLine($"[{DateTime.Now:HH:mm:ss}] [!] {tool.DisplayCommand} requires Administrator privileges.");
            ConsoleStatusText.Text = _isArabic
                ? "هذا الأمر يتطلب تشغيل البرنامج كمسؤول (Administrator)."
                : "This command requires running MA Cleaner as Administrator.";
            tool.StatusText = _isArabic ? "يتطلب مسؤول" : "Admin needed";
            return;
        }

        SetToolRunning(true);
        tool.IsRunning = true;
        tool.StatusText = _isArabic ? "قيد التنفيذ..." : "Running...";
        ConsoleStatusText.Text = tool.IsLongRunning
            ? (_isArabic ? $"جاري التنفيذ (قد يستغرق عدة دقائق): {tool.DisplayCommand}" : $"Running (may take several minutes): {tool.DisplayCommand}")
            : (_isArabic ? $"جاري تنفيذ: {tool.DisplayCommand}" : $"Running: {tool.DisplayCommand}");

        AppendConsoleLine("----------------------------------------------------");
        AppendConsoleLine($"[{DateTime.Now:HH:mm:ss}] > {tool.DisplayCommand}");

        _toolCts = new CancellationTokenSource();
        try
        {
            var result = await _toolsService.RunToolAsync(tool, AppendConsoleLineThreadSafe, _toolCts.Token);
            var analysis = _analyzerService.AnalyzeToolOutput(tool, result, result.CapturedOutput);

            tool.StatusText = GetShortStatusBadge(analysis.Severity);
            ConsoleStatusText.Text = _isArabic ? analysis.TitleAr : analysis.TitleEn;
            AppendConsoleLine($"[Done — Exit Code {result.ExitCode}] {(_isArabic ? analysis.TitleAr : analysis.TitleEn)}");
            ShowSmartAnalysis(analysis);
        }
        finally
        {
            tool.IsRunning = false;
            _toolCts?.Dispose();
            _toolCts = null;
            SetToolRunning(false);
        }
    }

    private string GetShortStatusBadge(AnalysisSeverity severity) => severity switch
    {
        AnalysisSeverity.Healthy => _isArabic ? "سليم ✓" : "Healthy ✓",
        AnalysisSeverity.Repaired => _isArabic ? "تم الإصلاح ✓" : "Repaired ✓",
        AnalysisSeverity.RestartRequired => _isArabic ? "أعد التشغيل 🔄" : "Reboot 🔄",
        AnalysisSeverity.Warning => _isArabic ? "ملاحظة ⚠" : "Warning ⚠",
        AnalysisSeverity.Error => _isArabic ? "خطأ ✕" : "Error ✕",
        _ => ""
    };

    private void ShowSmartAnalysis(SmartAnalysisResult analysis)
    {
        _lastAnalysis = analysis;
        SmartDiagnosisCard.Visibility = Visibility.Visible;

        SmartTitleText.Text = _isArabic ? analysis.TitleAr : analysis.TitleEn;
        SmartDetailText.Text = _isArabic ? analysis.DetailAr : analysis.DetailEn;
        SmartRecText.Text = _isArabic
            ? $"التوصية: {analysis.RecommendationAr}"
            : $"Recommendation: {analysis.RecommendationEn}";

        switch (analysis.Severity)
        {
            case AnalysisSeverity.Healthy:
            case AnalysisSeverity.Repaired:
                SmartBadgeText.Text = analysis.Severity == AnalysisSeverity.Repaired
                    ? (_isArabic ? "تم الإصلاح ✓" : "REPAIRED ✓")
                    : (_isArabic ? "سليم ✓" : "HEALTHY ✓");
                SmartBadgeBorder.Background = (System.Windows.Media.Brush)FindResource("SuccessSoft");
                SmartBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("SuccessGreen");
                SmartDiagnosisCard.BorderBrush = (System.Windows.Media.Brush)FindResource("SuccessGreen");
                break;

            case AnalysisSeverity.RestartRequired:
                SmartBadgeText.Text = _isArabic ? "إعادة تشغيل 🔄" : "REBOOT 🔄";
                SmartBadgeBorder.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 59, 130, 246));
                SmartBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBlue");
                SmartDiagnosisCard.BorderBrush = (System.Windows.Media.Brush)FindResource("AccentBlue");
                break;

            case AnalysisSeverity.Warning:
                SmartBadgeText.Text = _isArabic ? "تحذير ⚠" : "WARNING ⚠";
                SmartBadgeBorder.Background = (System.Windows.Media.Brush)FindResource("GoldSoft");
                SmartBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("WarningAmber");
                SmartDiagnosisCard.BorderBrush = (System.Windows.Media.Brush)FindResource("WarningAmber");
                break;

            case AnalysisSeverity.Error:
                SmartBadgeText.Text = _isArabic ? "خطأ ✕" : "ERROR ✕";
                SmartBadgeBorder.Background = (System.Windows.Media.Brush)FindResource("DangerSoft");
                SmartBadgeText.Foreground = (System.Windows.Media.Brush)FindResource("DangerRed");
                SmartDiagnosisCard.BorderBrush = (System.Windows.Media.Brush)FindResource("DangerRed");
                break;
        }
    }

    private void SetToolRunning(bool running)
    {
        _isToolRunning = running;
        StopToolBtn.IsEnabled = running;
        QuickNetFixBtn.IsEnabled = !running;
        RunAllToolsBtn.IsEnabled = !running;
        ToolProgress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StopToolBtn_Click(object sender, RoutedEventArgs e)
    {
        try { _toolCts?.Cancel(); } catch { /* ignore */ }
    }

    private void CopyConsoleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(ConsoleOutputBox.Text)) return;
        try
        {
            System.Windows.Clipboard.SetText(ConsoleOutputBox.Text);
            ConsoleStatusText.Text = _isArabic ? "تم نسخ المخرجات ✓" : "Output copied ✓";
        }
        catch { /* ignore clipboard lock */ }
    }

    private void ClearConsoleBtn_Click(object sender, RoutedEventArgs e)
    {
        _consoleBuffer.Clear();
        ConsoleOutputBox.Clear();
        ConsoleStatusText.Text = "";
        SmartDiagnosisCard.Visibility = Visibility.Collapsed;
        _lastAnalysis = null;
    }

    private void AppendConsoleLineThreadSafe(string line)
    {
        if (Dispatcher.CheckAccess())
            AppendConsoleLine(line);
        else
            Dispatcher.BeginInvoke(() => AppendConsoleLine(line));
    }

    private void AppendConsoleLine(string line)
    {
        if (_consoleBuffer.Length > 80_000)
            _consoleBuffer.Remove(0, 25_000);

        _consoleBuffer.AppendLine(line);
        ConsoleOutputBox.Text = _consoleBuffer.ToString();
        ConsoleOutputBox.ScrollToEnd();
    }

    // ==================== TAB 3: SAFE REGISTRY MAINTENANCE ====================

    private async void ScanRegBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isRegBusy) return;
        _isRegBusy = true;
        ScanRegBtn.IsEnabled = false;
        CleanRegBtn.IsEnabled = false;
        RegStatusBanner.Text = _isArabic
            ? "جاري فحص الريجستري بأمان (قراءة فقط)..."
            : "Scanning safe registry locations (read-only)...";

        try
        {
            var found = await Task.Run(() => _registryService.ScanSafeRegistry());
            _registryIssues.Clear();
            foreach (var item in found)
            {
                item.ApplyLanguage(_isArabic);
                _registryIssues.Add(item);
            }

            RegEmptyText.Visibility = _registryIssues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CleanRegBtn.IsEnabled = _registryIssues.Count > 0;

            if (_registryIssues.Count == 0)
            {
                RegEmptyText.Text = _isArabic
                    ? "الريجستري نظيف وسليم 100% — لا توجد أي إدخالات يتيمة أو بقايا غير صالحة."
                    : "Registry is 100% clean — no orphaned entries found.";
                RegStatusBanner.Text = _isArabic
                    ? "اكتمل الفحص — الريجستري سليم تماماً ✓"
                    : "Scan complete — Registry is completely clean ✓";
            }
            else
            {
                RegStatusBanner.Text = _isArabic
                    ? $"تم العثور على {_registryIssues.Count} إدخالاً يتيماً آمناً للتنظيف (سيتم أخذ نسخة احتياطية .reg تلقائياً قبل أي حذف)."
                    : $"Found {_registryIssues.Count} safe orphaned entries (an automatic .reg backup will be created before cleaning).";
            }
        }
        finally
        {
            _isRegBusy = false;
            ScanRegBtn.IsEnabled = true;
        }
    }

    private async void CleanRegBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isRegBusy) return;
        var selected = _registryIssues.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            RegStatusBanner.Text = _isArabic ? "اختر عنصراً واحداً على الأقل." : "Select at least one entry to clean.";
            return;
        }

        _isRegBusy = true;
        ScanRegBtn.IsEnabled = false;
        CleanRegBtn.IsEnabled = false;
        RegStatusBanner.Text = _isArabic
            ? "جاري إنشاء نسخة احتياطية .reg ثم التنظيف الآمن..."
            : "Creating .reg backup and safely cleaning selected entries...";

        try
        {
            var res = await Task.Run(() => _registryService.CleanSelectedIssues(selected));
            if (res.Success)
            {
                var remaining = await Task.Run(() => _registryService.ScanSafeRegistry());
                _registryIssues.Clear();
                foreach (var item in remaining)
                {
                    item.ApplyLanguage(_isArabic);
                    _registryIssues.Add(item);
                }

                RegEmptyText.Visibility = _registryIssues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (_registryIssues.Count == 0)
                {
                    RegEmptyText.Text = _isArabic
                        ? "تم تنظيف الريجستري بنجاح وأصبح نظيفاً 100% ✓"
                        : "Registry cleaned successfully — 100% clean ✓";
                }

                CleanRegBtn.IsEnabled = _registryIssues.Count > 0;
                RegStatusBanner.Text = _isArabic
                    ? $"تمت صيانة {res.RemovedCount} إدخالاً بأمان ✓ — حُفظت النسخة الاحتياطية في مجلد النسخ الاحتياطية."
                    : $"Safely cleaned {res.RemovedCount} entries ✓ — Backup saved to RegistryBackups.";
            }
            else
            {
                CleanRegBtn.IsEnabled = _registryIssues.Count > 0;
                RegStatusBanner.Text = _isArabic
                    ? $"تم إيقاف التنظيف لحماية النظام: {res.Detail}"
                    : $"Cleaning aborted for safety: {res.Detail}";
            }
        }
        finally
        {
            _isRegBusy = false;
            ScanRegBtn.IsEnabled = true;
        }
    }

    private void OpenRegBackupBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = RegistryCleanerService.GetBackupDirectory();
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{dir}\"",
                UseShellExecute = true
            });
        }
        catch { /* ignore */ }
    }

    // ==================== WINDOW & LANGUAGE ====================

    private void TrayButton_Click(object sender, RoutedEventArgs e) => Hide();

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
            ? "برنامج سطح مكتب خفيف لتنظيف الرام والكاش وإصلاح النظام والشبكة وصيانة الريجستري بأمان"
            : "Lightweight Windows Memory, Safe Cache Cleaner, System Repair & Safe Registry Toolkit";

        MemHeaderTitle.Text = _isArabic ? "مراقبة الذاكرة (RAM) مباشرة" : "Live Memory Monitor";
        AutoCleanCheck.Content = _isArabic ? "تنظيف تلقائي للرام عند تجاوز 80%" : "Auto-clean RAM > 80%";
        CleanRamNowBtn.Content = _isArabic ? "تفريغ كاش الرام الآن" : "Purge RAM Cache";

        LblInUse.Text = _isArabic ? "المستخدم (In Use)" : "In Use";
        LblCached.Text = _isArabic ? "الكاش (Cached)" : "Cached (Standby)";
        LblAvailable.Text = _isArabic ? "المتاح (Available)" : "Available";
        LblTotal.Text = _isArabic ? "إجمالي الرام" : "Total RAM";

        // 3 Main Tabs
        TabCleanerBtn.Content = _isArabic ? "التنظيف الآمن" : "Safe Cleaner";
        TabToolsBtn.Content = _isArabic ? "أوامر الصيانة والشبكة" : "System & Network Tools";
        TabRegistryBtn.Content = _isArabic ? "صيانة الريجستري الآمنة" : "Safe Registry";

        // Tab 1: Cleaner
        CategoriesTitle.Text = _isArabic ? "عناصر التنظيف الآمنة" : "Safe Cleanup Targets";
        SelectSafeBtn.Content = _isArabic ? "الوضع الآمن" : "Safe Defaults";
        SelectAllBtn.Content = _isArabic ? "تحديد الكل" : "Select All";
        ScanBtn.Content = _isArabic ? "فحص وتحليل" : "Analyze";
        CleanBtn.Content = _isArabic ? "تنظيف الآن" : "Clean Now";

        // Tab 2: Tools
        FilterAllBtn.Content = _isArabic ? "الكل" : "All";
        FilterSystemBtn.Content = _isArabic ? "إصلاح النظام" : "System Repair";
        FilterNetworkBtn.Content = _isArabic ? "الشبكة" : "Network";
        FilterQuickBtn.Content = _isArabic ? "أدوات سريعة" : "Quick Tools";
        QuickNetFixBtn.Content = _isArabic ? "إصلاح الشبكة السريع" : "Quick Network Fix";
        RunAllToolsBtn.Content = _isArabic ? "تشغيل الكل بالترتيب ▶" : "Run All in Order ▶";

        ConsoleTitleText.Text = _isArabic ? "مخرجات الأوامر المباشرة" : "Live Command Output";
        StopToolBtn.Content = _isArabic ? "إيقاف" : "Stop";
        CopyConsoleBtn.Content = _isArabic ? "نسخ" : "Copy";
        ClearConsoleBtn.Content = _isArabic ? "مسح" : "Clear";

        // Tab 3: Registry
        RegTitleText.Text = _isArabic ? "فحص وصيانة آمنة ودقيقة للريجستري" : "Safe Surgical Registry Maintenance";
        RegSafetyNoteText.Text = _isArabic
            ? "يفحص فقط الإدخالات اليتيمة المضمونة 100% (MUI Cache و Compat Store و AppCompat Layers و App Paths) على الأقراص الثابتة خارج C:\\Windows — مع إنشاء نسخة احتياطية .reg تلقائياً قبل أي حذف."
            : "Scans ONLY verified orphaned entries (MUI Cache, Compatibility Store, AppCompat Layers, App Paths) on fixed drives outside C:\\Windows. Auto-creates a .reg backup before any change.";
        OpenRegBackupBtn.Content = _isArabic ? "مجلد النسخ الاحتياطية" : "Backups Folder";
        ScanRegBtn.Content = _isArabic ? "فحص الريجستري" : "Scan Registry";
        CleanRegBtn.Content = _isArabic ? "تنظيف المحدد (+ نسخة احتياطية)" : "Clean Selected (+ Backup)";
        if (_registryIssues.Count == 0)
        {
            RegEmptyText.Text = _isArabic
                ? "اضغط «فحص الريجستري» لإجراء فحص آمن (قراءة فقط) دون أي تعديل."
                : "Click 'Scan Registry' to inspect safe orphaned entries (read-only).";
            RegStatusBanner.Text = _isArabic ? "جاهز للفحص الآمن للريجستري." : "Ready for read-only registry scan.";
        }

        UpdateAdminBadge();
        foreach (var cat in _categories)
            cat.ApplyLanguage(_isArabic);
        foreach (var tool in _allTools)
            tool.ApplyLanguage(_isArabic);
        foreach (var issue in _registryIssues)
            issue.ApplyLanguage(_isArabic);

        if (_lastAnalysis != null)
            ShowSmartAnalysis(_lastAnalysis);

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
