using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace MACleaner.Services;

public sealed record MemorySnapshot(
    long TotalBytes,
    long AvailableBytes,
    long InUseBytes,
    long CachedBytes,
    int UsagePercent
);

public sealed record MemoryCleanResult(
    bool Success,
    long CachedBeforeBytes,
    long CachedAfterBytes,
    long InUseBeforeBytes,
    long InUseAfterBytes,
    long FreedBytes,
    string Detail
);

public sealed class MemoryCleanerService
{
    private const int SystemMemoryListInformation = 80;
    private const int MemoryEmptyWorkingSets = 2;
    private const int MemoryFlushModifiedList = 3;
    private const int MemoryPurgeStandbyList = 4;
    private const int MemoryPurgeLowPriorityStandbyList = 5;
    private const int MemoryCombinePageLists = 6;

    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;

    public static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public MemorySnapshot GetSnapshot()
    {
        var memStatus = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref memStatus);

        long total = (long)memStatus.ullTotalPhys;
        long avail = (long)memStatus.ullAvailPhys;
        long inUse = Math.Max(0, total - avail);

        long cached = 0;
        var perfInfo = new PERFORMANCE_INFORMATION { cb = (uint)Marshal.SizeOf<PERFORMANCE_INFORMATION>() };
        if (GetPerformanceInfo(out perfInfo, perfInfo.cb))
        {
            long pageSize = (long)perfInfo.PageSize;
            cached = (long)perfInfo.SystemCache * pageSize;
            if (cached > total) cached = Math.Min(avail, cached);
        }

        int pct = total > 0 ? (int)Math.Round(inUse * 100.0 / total) : (int)memStatus.dwMemoryLoad;
        return new MemorySnapshot(total, avail, inUse, Math.Max(0, cached), Math.Clamp(pct, 0, 100));
    }

    public MemoryCleanResult CleanMemoryCache()
    {
        var before = GetSnapshot();

        bool privProfile = EnablePrivilege("SeProfileSingleProcessPrivilege");
        bool privQuota = EnablePrivilege("SeIncreaseQuotaPrivilege");

        var succeededOps = new List<string>();
        var failedOps = new List<string>();

        // 1. Flush system file cache
        try
        {
            if (SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0))
                succeededOps.Add("SystemFileCache");
        }
        catch { /* ignore */ }

        // 2. Empty working sets (trims unused RAM back to standby)
        TryMemoryListCommand(MemoryEmptyWorkingSets, "WorkingSets", succeededOps, failedOps);

        // 3. Flush modified page list
        TryMemoryListCommand(MemoryFlushModifiedList, "ModifiedList", succeededOps, failedOps);

        // 4. Purge Standby List (Task Manager "Cached" memory)
        TryMemoryListCommand(MemoryPurgeStandbyList, "StandbyList", succeededOps, failedOps);

        // 5. Purge Low-Priority Standby List
        TryMemoryListCommand(MemoryPurgeLowPriorityStandbyList, "LowPriorityStandby", succeededOps, failedOps);

        // 6. Combine identical memory pages (best-effort)
        TryMemoryListCommand(MemoryCombinePageLists, "CombinePages", succeededOps, failedOps);

        // Give Windows a brief moment to update counters
        Thread.Sleep(250);
        var after = GetSnapshot();

        long cachedDelta = Math.Max(0, before.CachedBytes - after.CachedBytes);
        long inUseDelta = Math.Max(0, before.InUseBytes - after.InUseBytes);
        long freed = Math.Max(cachedDelta, inUseDelta);

        bool success = succeededOps.Count > 0;
        string detail = success
            ? string.Join(", ", succeededOps)
            : (!IsAdministrator()
                ? "Requires Administrator privileges"
                : $"Privilege flags: profile={privProfile}, quota={privQuota}; failed: {string.Join(", ", failedOps)}");

        return new MemoryCleanResult(
            Success: success,
            CachedBeforeBytes: before.CachedBytes,
            CachedAfterBytes: after.CachedBytes,
            InUseBeforeBytes: before.InUseBytes,
            InUseAfterBytes: after.InUseBytes,
            FreedBytes: freed,
            Detail: detail
        );
    }

    private static void TryMemoryListCommand(int command, string label, List<string> succeeded, List<string> failed)
    {
        IntPtr ptr = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(ptr, command);
            int status = NtSetSystemInformation(SystemMemoryListInformation, ptr, sizeof(int));
            if (status == 0)
                succeeded.Add(label);
            else
                failed.Add($"{label}(0x{status:X8})");
        }
        catch
        {
            failed.Add(label);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static bool EnablePrivilege(string privilegeName)
    {
        IntPtr tokenHandle = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TokenAdjustPrivileges | TokenQuery, out tokenHandle))
                return false;

            if (!LookupPrivilegeValue(null, privilegeName, out LUID luid))
                return false;

            var tp = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SePrivilegeEnabled
            };

            if (!AdjustTokenPrivileges(tokenHandle, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                return false;

            return Marshal.GetLastWin32Error() == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (tokenHandle != IntPtr.Zero)
                CloseHandle(tokenHandle);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PERFORMANCE_INFORMATION
    {
        public uint cb;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int SystemInformationClass, IntPtr SystemInformation, int SystemInformationLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetSystemFileCacheSize(IntPtr MinimumFileCacheSize, IntPtr MaximumFileCacheSize, uint Flags);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out LUID lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, [MarshalAs(UnmanagedType.Bool)] bool DisableAllPrivileges,
        ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
