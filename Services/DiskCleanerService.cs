using System.IO;
using System.Runtime.InteropServices;
using MACleaner.Models;

namespace MACleaner.Services;

public sealed record ScanResult(long TotalBytes, int FileCount);
public sealed record DiskCleanResult(long FreedBytes, int DeletedFiles, int SkippedFiles, bool ActionSucceeded = true);

public sealed class DiskCleanerService
{
    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string CommonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    private static readonly string UserTempDir = Path.GetTempPath();

    public static List<CleanCategory> CreateDefaultCategories() =>
    [
        new CleanCategory
        {
            Kind = CleanCategoryKind.MemoryCache,
            NameEn = "Memory Cache (RAM Standby & Working Sets)",
            NameAr = "كاش الرام (Standby List & Working Sets)",
            DescriptionEn = "Purges cached standby memory and trims idle process working sets safely.",
            DescriptionAr = "تفريغ الذاكرة المؤقتة (Cached) في الرام وتقليص استهلاك البرامج الخاملة بأمان.",
            Badge = "RAM",
            RequiresAdmin = true,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.UserTemp,
            NameEn = "User Temp (%TEMP%)",
            NameAr = "ملفات المستخدم المؤقتة (%TEMP%)",
            DescriptionEn = "Temporary files created by apps under your user profile.",
            DescriptionAr = "الملفات المؤقتة التي تنشئها البرامج في مجلد %TEMP%.",
            Badge = "%TEMP%",
            RequiresAdmin = false,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.WindowsTemp,
            NameEn = "Windows Temp (C:\\Windows\\Temp)",
            NameAr = "ملفات النظام المؤقتة (Windows\\Temp)",
            DescriptionEn = "System-wide temporary files safe to remove when not in use.",
            DescriptionAr = "ملفات النظام المؤقتة غير المستخدمة في C:\\Windows\\Temp.",
            Badge = "TEMP",
            RequiresAdmin = true,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.Prefetch,
            NameEn = "Windows Prefetch Cache",
            NameAr = "كاش تسريع الإقلاع (Prefetch)",
            DescriptionEn = "Old app launch cache files; Windows automatically rebuilds fresh ones.",
            DescriptionAr = "ملفات كاش قديمة لتشغيل البرامج؛ يعيد ويندوز بناءها تلقائياً.",
            Badge = "SYS",
            RequiresAdmin = true,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.WindowsUpdateCache,
            NameEn = "Windows Update Download Cache",
            NameAr = "كاش تحديثات ويندوز (SoftwareDistribution)",
            DescriptionEn = "Leftover downloaded update installers (safe to remove).",
            DescriptionAr = "بقايا ملفات التحديثات المحمّلة سابقاً ولا يضر حذفها.",
            Badge = "WIN",
            RequiresAdmin = true,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.ThumbnailCache,
            NameEn = "Thumbnail & Icon Cache",
            NameAr = "كاش الصور المصغرة والأيقونات",
            DescriptionEn = "Explorer thumbnail previews; regenerated automatically on demand.",
            DescriptionAr = "معاينات الصور المصغرة في مستكشف الملفات؛ تُعاد تلقائياً عند الحاجة.",
            Badge = "UI",
            RequiresAdmin = false,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.ShaderCache,
            NameEn = "DirectX & GPU Shader Cache",
            NameAr = "كاش كارت الشاشة و DirectX",
            DescriptionEn = "Compiled shader cache for DirectX, NVIDIA and AMD GPUs.",
            DescriptionAr = "ملفات كاش الشيدر لـ DirectX و NVIDIA و AMD (تُعاد تلقائياً).",
            Badge = "GPU",
            RequiresAdmin = false,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.ErrorReports,
            NameEn = "Error Reports & Crash Dumps",
            NameAr = "تقارير الأخطاء وملفات الأعطال (WER & Dumps)",
            DescriptionEn = "Diagnostic crash dumps and Windows Error Reporting archives.",
            DescriptionAr = "ملفات تشخيص الأعطال وتقارير أخطاء ويندوز غير الضرورية.",
            Badge = "LOG",
            RequiresAdmin = true,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.DeliveryOptimization,
            NameEn = "Delivery Optimization Cache",
            NameAr = "كاش تحسين تسليم التحديثات",
            DescriptionEn = "Cached Windows update distribution files.",
            DescriptionAr = "ملفات الكاش الخاصة بمشاركة وتوزيع تحديثات ويندوز.",
            Badge = "WIN",
            RequiresAdmin = true,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.BrowserCache,
            NameEn = "Browser Cache Only (Safe — Keeps Logins)",
            NameAr = "كاش المتصفحات فقط (آمن — يحفظ تسجيلات الدخول)",
            DescriptionEn = "Clears Chrome, Edge, Brave & Firefox HTTP/GPU cache only. Never touches cookies or passwords.",
            DescriptionAr = "يمسح كاش Chrome و Edge و Brave و Firefox فقط دون المساس بكلمات المرور أو الكوكيز.",
            Badge = "WEB",
            RequiresAdmin = false,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.DnsCache,
            NameEn = "DNS Resolver Cache",
            NameAr = "كاش الـ DNS للشبكة",
            DescriptionEn = "Flushes cached domain lookups to refresh network resolution.",
            DescriptionAr = "تنظيف ذاكرة عناوين DNS لتحديث اتصال الشبكة.",
            Badge = "NET",
            RequiresAdmin = false,
            IsSelected = true
        },
        new CleanCategory
        {
            Kind = CleanCategoryKind.RecycleBin,
            NameEn = "Recycle Bin (Optional)",
            NameAr = "سلة المحذوفات (اختياري)",
            DescriptionEn = "Permanently empties files already in your Recycle Bin.",
            DescriptionAr = "تفريغ الملفات الموجودة حالياً في سلة المحذوفات نهائياً.",
            Badge = "BIN",
            RequiresAdmin = false,
            IsSelected = false
        }
    ];

    public ScanResult ScanCategory(CleanCategoryKind kind, CancellationToken ct = default)
    {
        if (kind == CleanCategoryKind.DnsCache)
            return new ScanResult(0, 0);

        if (kind == CleanCategoryKind.RecycleBin)
            return QueryRecycleBin();

        long totalBytes = 0;
        int totalFiles = 0;

        foreach (var target in GetTargets(kind))
        {
            ct.ThrowIfCancellationRequested();
            var (bytes, count) = ScanTarget(target, ct);
            totalBytes += bytes;
            totalFiles += count;
        }

        return new ScanResult(totalBytes, totalFiles);
    }

    public DiskCleanResult CleanCategory(CleanCategoryKind kind, CancellationToken ct = default)
    {
        if (kind == CleanCategoryKind.DnsCache)
        {
            bool ok = FlushDnsCache();
            return new DiskCleanResult(0, ok ? 1 : 0, ok ? 0 : 1, ok);
        }

        if (kind == CleanCategoryKind.RecycleBin)
        {
            var before = QueryRecycleBin();
            bool ok = EmptyRecycleBin();
            return new DiskCleanResult(ok ? before.TotalBytes : 0, ok ? before.FileCount : 0, 0, ok);
        }

        long freed = 0;
        int deleted = 0;
        int skipped = 0;

        foreach (var target in GetTargets(kind))
        {
            ct.ThrowIfCancellationRequested();
            var (f, d, s) = CleanTarget(target, ct);
            freed += f;
            deleted += d;
            skipped += s;
        }

        return new DiskCleanResult(freed, deleted, skipped, true);
    }

    private sealed record FolderTarget(string Path, string SearchPattern = "*", bool Recursive = true, bool DeleteEmptySubdirs = true);

    private static List<FolderTarget> GetTargets(CleanCategoryKind kind)
    {
        var list = new List<FolderTarget>();

        switch (kind)
        {
            case CleanCategoryKind.UserTemp:
                list.Add(new FolderTarget(UserTempDir));
                break;

            case CleanCategoryKind.WindowsTemp:
                list.Add(new FolderTarget(Path.Combine(WindowsDir, "Temp")));
                break;

            case CleanCategoryKind.Prefetch:
                list.Add(new FolderTarget(Path.Combine(WindowsDir, "Prefetch"), "*.pf", Recursive: false, DeleteEmptySubdirs: false));
                break;

            case CleanCategoryKind.WindowsUpdateCache:
                list.Add(new FolderTarget(Path.Combine(WindowsDir, "SoftwareDistribution", "Download")));
                break;

            case CleanCategoryKind.ThumbnailCache:
                string explorerDir = Path.Combine(LocalAppData, "Microsoft", "Windows", "Explorer");
                list.Add(new FolderTarget(explorerDir, "thumbcache_*.db", Recursive: false, DeleteEmptySubdirs: false));
                list.Add(new FolderTarget(explorerDir, "iconcache_*.db", Recursive: false, DeleteEmptySubdirs: false));
                break;

            case CleanCategoryKind.ShaderCache:
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "D3DSCache")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "NVIDIA", "DXCache")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "NVIDIA", "GLCache")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "NVIDIA Corporation", "NV_Cache")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "AMD", "DxCache")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "AMD", "GLCache")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "Intel", "ShaderCache")));
                break;

            case CleanCategoryKind.ErrorReports:
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "CrashDumps")));
                list.Add(new FolderTarget(Path.Combine(CommonAppData, "Microsoft", "Windows", "WER", "ReportArchive")));
                list.Add(new FolderTarget(Path.Combine(CommonAppData, "Microsoft", "Windows", "WER", "ReportQueue")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "Microsoft", "Windows", "WER", "ReportArchive")));
                list.Add(new FolderTarget(Path.Combine(LocalAppData, "Microsoft", "Windows", "WER", "ReportQueue")));
                break;

            case CleanCategoryKind.DeliveryOptimization:
                list.Add(new FolderTarget(Path.Combine(WindowsDir, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")));
                break;

            case CleanCategoryKind.BrowserCache:
                AddChromiumCaches(list, Path.Combine(LocalAppData, "Google", "Chrome", "User Data"));
                AddChromiumCaches(list, Path.Combine(LocalAppData, "Microsoft", "Edge", "User Data"));
                AddChromiumCaches(list, Path.Combine(LocalAppData, "BraveSoftware", "Brave-Browser", "User Data"));
                AddChromiumCaches(list, Path.Combine(LocalAppData, "Vivaldi", "User Data"));
                AddFirefoxCaches(list, Path.Combine(LocalAppData, "Mozilla", "Firefox", "Profiles"));
                break;
        }

        return list;
    }

    private static void AddChromiumCaches(List<FolderTarget> list, string userDataRoot)
    {
        if (!Directory.Exists(userDataRoot)) return;
        try
        {
            foreach (var profileDir in Directory.EnumerateDirectories(userDataRoot))
            {
                string name = Path.GetFileName(profileDir);
                if (!name.Equals("Default", StringComparison.OrdinalIgnoreCase) &&
                    !name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                    continue;

                list.Add(new FolderTarget(Path.Combine(profileDir, "Cache", "Cache_Data")));
                list.Add(new FolderTarget(Path.Combine(profileDir, "Code Cache")));
                list.Add(new FolderTarget(Path.Combine(profileDir, "GPUCache")));
                list.Add(new FolderTarget(Path.Combine(profileDir, "Service Worker", "CacheStorage")));
            }
        }
        catch { /* ignore inaccessible browser paths */ }
    }

    private static void AddFirefoxCaches(List<FolderTarget> list, string profilesRoot)
    {
        if (!Directory.Exists(profilesRoot)) return;
        try
        {
            foreach (var profileDir in Directory.EnumerateDirectories(profilesRoot))
            {
                list.Add(new FolderTarget(Path.Combine(profileDir, "cache2")));
                list.Add(new FolderTarget(Path.Combine(profileDir, "thumbnails")));
            }
        }
        catch { /* ignore */ }
    }

    private static (long bytes, int count) ScanTarget(FolderTarget target, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(target.Path) || !Directory.Exists(target.Path))
            return (0, 0);

        long bytes = 0;
        int count = 0;
        ScanDirectorySafe(target.Path, target.SearchPattern, target.Recursive, ref bytes, ref count, ct);
        return (bytes, count);
    }

    private static void ScanDirectorySafe(string dir, string pattern, bool recursive, ref long bytes, ref int count, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var di = new DirectoryInfo(dir);
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                return;

            foreach (var file in di.EnumerateFiles(pattern, SearchOption.TopDirectoryOnly))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    bytes += file.Length;
                    count++;
                }
                catch { /* skip locked/inaccessible */ }
            }

            if (recursive)
            {
                foreach (var sub in di.EnumerateDirectories("*", SearchOption.TopDirectoryOnly))
                {
                    ct.ThrowIfCancellationRequested();
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    ScanDirectorySafe(sub.FullName, pattern, true, ref bytes, ref count, ct);
                }
            }
        }
        catch { /* ignore inaccessible folders */ }
    }

    private static (long freed, int deleted, int skipped) CleanTarget(FolderTarget target, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(target.Path) || !Directory.Exists(target.Path))
            return (0, 0, 0);

        long freed = 0;
        int deleted = 0;
        int skipped = 0;
        CleanDirectorySafe(target.Path, target.SearchPattern, target.Recursive, target.DeleteEmptySubdirs, isRoot: true, ref freed, ref deleted, ref skipped, ct);
        return (freed, deleted, skipped);
    }

    private static void CleanDirectorySafe(string dir, string pattern, bool recursive, bool deleteEmptySubdirs, bool isRoot,
        ref long freed, ref int deleted, ref int skipped, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var di = new DirectoryInfo(dir);
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                return;

            foreach (var file in di.EnumerateFiles(pattern, SearchOption.TopDirectoryOnly))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    long len = file.Length;
                    if ((file.Attributes & FileAttributes.ReadOnly) != 0)
                        file.Attributes &= ~FileAttributes.ReadOnly;

                    file.Delete();
                    freed += len;
                    deleted++;
                }
                catch
                {
                    skipped++;
                }
            }

            if (recursive)
            {
                foreach (var sub in di.EnumerateDirectories("*", SearchOption.TopDirectoryOnly))
                {
                    ct.ThrowIfCancellationRequested();
                    if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    CleanDirectorySafe(sub.FullName, pattern, true, deleteEmptySubdirs, isRoot: false, ref freed, ref deleted, ref skipped, ct);
                }
            }

            if (!isRoot && deleteEmptySubdirs)
            {
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir, false);
                }
                catch { /* ignore */ }
            }
        }
        catch { /* ignore */ }
    }

    private static bool FlushDnsCache()
    {
        try
        {
            return DnsFlushResolverCache();
        }
        catch
        {
            return false;
        }
    }

    private static ScanResult QueryRecycleBin()
    {
        try
        {
            var info = new SHQUERYRBINFO { cbSize = (uint)Marshal.SizeOf<SHQUERYRBINFO>() };
            if (SHQueryRecycleBin(null, ref info) == 0)
                return new ScanResult(info.i64Size, (int)Math.Min(int.MaxValue, info.i64NumItems));
        }
        catch { /* ignore */ }
        return new ScanResult(0, 0);
    }

    private static bool EmptyRecycleBin()
    {
        try
        {
            const uint SHERB_NOCONFIRMATION = 0x00000001;
            const uint SHERB_NOPROGRESSUI = 0x00000002;
            const uint SHERB_NOSOUND = 0x00000004;
            int hr = SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
            return hr == 0 || hr == unchecked((int)0x8000FFFF); // S_OK or already empty
        }
        catch
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SHQUERYRBINFO
    {
        public uint cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DnsFlushResolverCache();

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);
}
