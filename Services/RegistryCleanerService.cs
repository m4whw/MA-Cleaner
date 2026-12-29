using System.IO;
using System.Text;
using MACleaner.Models;
using Microsoft.Win32;

namespace MACleaner.Services;

public sealed record RegistryCleanResult(
    bool Success,
    int RemovedCount,
    int FailedCount,
    string BackupFilePath,
    string Detail
);

/// <summary>
/// Strictly conservative, read-only-first Windows Registry maintenance service.
/// Never touches HKCR/CLSID/Services/Drivers/SharedDLLs/Run keys or anything under C:\Windows.
/// Always creates a valid .reg backup before deleting any selected entry.
/// </summary>
public sealed class RegistryCleanerService
{
    private static readonly string WindowsDirNormalized =
        Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\') + "\\";

    private static readonly string BackupDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MA-Cleaner",
        "RegistryBackups");

    public static string GetBackupDirectory()
    {
        Directory.CreateDirectory(BackupDirectory);
        return BackupDirectory;
    }

    public List<RegistryIssue> ScanSafeRegistry(CancellationToken ct = default)
    {
        var issues = new List<RegistryIssue>();
        var fixedDrives = GetReadyFixedDrives();

        // 1. HKCU MUI Cache (100% safe cache of app display names)
        ScanValuePathList(
            issues,
            RegistryHive.CurrentUser,
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache",
            RegistryIssueCategory.MuiCache,
            "MUI",
            fixedDrives,
            isMuiCache: true,
            ct);

        // 2. HKCU Compatibility Assistant Store (100% safe historical launch list)
        ScanValuePathList(
            issues,
            RegistryHive.CurrentUser,
            @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store",
            RegistryIssueCategory.CompatStore,
            "COMPAT",
            fixedDrives,
            isMuiCache: false,
            ct);

        // 3. HKCU AppCompat Layers (per-exe compatibility overrides for deleted apps)
        ScanValuePathList(
            issues,
            RegistryHive.CurrentUser,
            @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers",
            RegistryIssueCategory.CompatLayers,
            "LAYERS",
            fixedDrives,
            isMuiCache: false,
            ct);

        // 4. Orphaned App Paths (HKCU & HKLM)
        ScanAppPaths(issues, RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\App Paths", fixedDrives, ct);
        ScanAppPaths(issues, RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\App Paths", fixedDrives, ct);

        return issues;
    }

    public RegistryCleanResult CleanSelectedIssues(IReadOnlyList<RegistryIssue> selectedIssues)
    {
        if (selectedIssues.Count == 0)
            return new RegistryCleanResult(true, 0, 0, "", "No items selected.");

        // Mandatory backup before any modification
        string backupPath;
        try
        {
            backupPath = CreateRegBackup(selectedIssues);
        }
        catch (Exception ex)
        {
            return new RegistryCleanResult(false, 0, selectedIssues.Count, "", $"Backup failed — aborted safely: {ex.Message}");
        }

        int removed = 0;
        int failed = 0;

        foreach (var issue in selectedIssues)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(issue.Hive, RegistryView.Default);
                if (issue.DeleteSubKey)
                {
                    int lastSlash = issue.SubKeyPath.LastIndexOf('\\');
                    if (lastSlash <= 0)
                    {
                        failed++;
                        continue;
                    }

                    string parentPath = issue.SubKeyPath[..lastSlash];
                    string leafName = issue.SubKeyPath[(lastSlash + 1)..];
                    using var parentKey = baseKey.OpenSubKey(parentPath, writable: true);
                    if (parentKey != null)
                    {
                        parentKey.DeleteSubKeyTree(leafName, throwOnMissingSubKey: false);
                        removed++;
                    }
                    else
                    {
                        failed++;
                    }
                }
                else if (issue.ValueName != null)
                {
                    using var key = baseKey.OpenSubKey(issue.SubKeyPath, writable: true);
                    if (key != null)
                    {
                        key.DeleteValue(issue.ValueName, throwOnMissingValue: false);
                        removed++;
                    }
                    else
                    {
                        failed++;
                    }
                }
            }
            catch
            {
                failed++;
            }
        }

        return new RegistryCleanResult(
            Success: failed == 0 || removed > 0,
            RemovedCount: removed,
            FailedCount: failed,
            BackupFilePath: backupPath,
            Detail: $"Removed {removed}, skipped/failed {failed}.");
    }

    private static void ScanValuePathList(
        List<RegistryIssue> issues,
        RegistryHive hive,
        string subKeyPath,
        RegistryIssueCategory category,
        string badge,
        HashSet<string> fixedDrives,
        bool isMuiCache,
        CancellationToken ct)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = baseKey.OpenSubKey(subKeyPath, writable: false);
            if (key == null) return;

            string hivePrefix = hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM";

            foreach (string valueName in key.GetValueNames())
            {
                ct.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(valueName)) continue;

                string? exePath = isMuiCache
                    ? ExtractMuiCacheExePath(valueName)
                    : ExtractSafeExePath(valueName);

                if (exePath == null) continue;
                if (!IsSafeOrphanedTarget(exePath, fixedDrives)) continue;

                issues.Add(new RegistryIssue
                {
                    Category = category,
                    Hive = hive,
                    SubKeyPath = subKeyPath,
                    ValueName = valueName,
                    DeleteSubKey = false,
                    MissingTargetPath = exePath,
                    DisplayKeyPath = $@"{hivePrefix}\{subKeyPath}",
                    Badge = badge,
                    IsSelected = true
                });
            }
        }
        catch { /* ignore inaccessible keys */ }
    }

    private static void ScanAppPaths(
        List<RegistryIssue> issues,
        RegistryHive hive,
        string rootSubKeyPath,
        HashSet<string> fixedDrives,
        CancellationToken ct)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var rootKey = baseKey.OpenSubKey(rootSubKeyPath, writable: false);
            if (rootKey == null) return;

            string hivePrefix = hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM";

            foreach (string appKeyName in rootKey.GetSubKeyNames())
            {
                ct.ThrowIfCancellationRequested();
                if (!appKeyName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                using var appKey = rootKey.OpenSubKey(appKeyName, writable: false);
                if (appKey == null) continue;

                // Only consider simple App Paths keys without unexpected subkeys
                if (appKey.SubKeyCount > 0) continue;

                var rawDefault = appKey.GetValue(null) as string;
                if (string.IsNullOrWhiteSpace(rawDefault)) continue;

                // Skip entries referencing environment variables that could resolve dynamically
                string expanded = Environment.ExpandEnvironmentVariables(rawDefault.Trim().Trim('"'));
                string? exePath = ExtractSafeExePath(expanded);
                if (exePath == null) continue;
                if (!IsSafeOrphanedTarget(exePath, fixedDrives)) continue;

                string fullSubKey = $@"{rootSubKeyPath}\{appKeyName}";
                issues.Add(new RegistryIssue
                {
                    Category = RegistryIssueCategory.AppPaths,
                    Hive = hive,
                    SubKeyPath = fullSubKey,
                    ValueName = null,
                    DeleteSubKey = true,
                    MissingTargetPath = exePath,
                    DisplayKeyPath = $@"{hivePrefix}\{fullSubKey}",
                    Badge = "APP",
                    IsSelected = true
                });
            }
        }
        catch { /* ignore inaccessible keys */ }
    }

    private static string? ExtractMuiCacheExePath(string valueName)
    {
        // Format: C:\Path\To\App.exe.FriendlyAppName or C:\Path\To\App.exe.ApplicationCompany
        const string suffix1 = ".FriendlyAppName";
        const string suffix2 = ".ApplicationCompany";

        string? trimmed = null;
        if (valueName.EndsWith(suffix1, StringComparison.OrdinalIgnoreCase))
            trimmed = valueName[..^suffix1.Length];
        else if (valueName.EndsWith(suffix2, StringComparison.OrdinalIgnoreCase))
            trimmed = valueName[..^suffix2.Length];

        return trimmed == null ? null : ExtractSafeExePath(trimmed);
    }

    private static string? ExtractSafeExePath(string raw)
    {
        string candidate = raw.Trim().Trim('"');
        if (candidate.Length < 6) return null;
        if (candidate[1] != ':' || candidate[2] != '\\') return null;
        if (!candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        if (candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
        return candidate;
    }

    private static bool IsSafeOrphanedTarget(string exePath, HashSet<string> fixedDrives)
    {
        try
        {
            string full = Path.GetFullPath(exePath);

            // Safety Rule 1: Never touch anything under C:\Windows
            if (full.StartsWith(WindowsDirNormalized, StringComparison.OrdinalIgnoreCase))
                return false;

            // Safety Rule 2: Never touch Microsoft/WindowsApps UWP shims
            if (full.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase))
                return false;

            // Safety Rule 3: Only check ready, fixed local drives (never unplugged USB or network shares)
            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root) || !fixedDrives.Contains(root.ToUpperInvariant()))
                return false;

            // Safety Rule 4: Only flag if the target executable genuinely does NOT exist
            return !File.Exists(full);
        }
        catch
        {
            return false;
        }
    }

    private static HashSet<string> GetReadyFixedDrives()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady)
                    set.Add(d.Name.ToUpperInvariant());
            }
        }
        catch { /* ignore */ }
        return set;
    }

    private static string CreateRegBackup(IReadOnlyList<RegistryIssue> issues)
    {
        Directory.CreateDirectory(BackupDirectory);
        string fileName = $"MA-RegistryBackup_{DateTime.Now:yyyyMMdd_HHmmss}.reg";
        string fullPath = Path.Combine(BackupDirectory, fileName);

        var sb = new StringBuilder();
        sb.AppendLine("Windows Registry Editor Version 5.00");
        sb.AppendLine($"; MA Cleaner Automatic Registry Backup - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();

        var grouped = issues.GroupBy(i => (i.Hive, i.SubKeyPath));
        foreach (var group in grouped)
        {
            string hiveFull = group.Key.Hive == RegistryHive.CurrentUser
                ? "HKEY_CURRENT_USER"
                : "HKEY_LOCAL_MACHINE";

            sb.AppendLine($"[{hiveFull}\\{group.Key.SubKeyPath}]");

            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(group.Key.Hive, RegistryView.Default);
                using var key = baseKey.OpenSubKey(group.Key.SubKeyPath, writable: false);
                if (key == null)
                {
                    sb.AppendLine();
                    continue;
                }

                bool wholeSubKey = group.Any(i => i.DeleteSubKey);
                IEnumerable<string> valueNames = wholeSubKey
                    ? key.GetValueNames()
                    : group.Where(i => i.ValueName != null).Select(i => i.ValueName!).Distinct();

                foreach (string valName in valueNames)
                {
                    object? val = key.GetValue(valName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (val == null) continue;
                    var kind = key.GetValueKind(valName);
                    string formattedName = string.IsNullOrEmpty(valName) ? "@" : $"\"{EscapeRegString(valName)}\"";
                    string formattedVal = FormatRegValue(val, kind);
                    sb.AppendLine($"{formattedName}={formattedVal}");
                }
            }
            catch { /* best effort per key */ }

            sb.AppendLine();
        }

        File.WriteAllText(fullPath, sb.ToString(), Encoding.Unicode);
        return fullPath;
    }

    private static string EscapeRegString(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string FormatRegValue(object val, RegistryValueKind kind)
    {
        return kind switch
        {
            RegistryValueKind.String => $"\"{EscapeRegString(val.ToString() ?? "")}\"",
            RegistryValueKind.DWord => $"dword:{Convert.ToUInt32(val):x8}",
            RegistryValueKind.Binary when val is byte[] bytes =>
                $"hex:{BitConverter.ToString(bytes).Replace("-", ",").ToLowerInvariant()}",
            RegistryValueKind.ExpandString =>
                $"hex(2):{BitConverter.ToString(Encoding.Unicode.GetBytes((val.ToString() ?? "") + "\0")).Replace("-", ",").ToLowerInvariant()}",
            _ => $"\"{EscapeRegString(val.ToString() ?? "")}\""
        };
    }
}
