using System.Diagnostics;
using System.IO;
using System.Text;
using MACleaner.Models;

namespace MACleaner.Services;

public sealed record ToolExecutionResult(
    bool Success,
    int ExitCode,
    bool WasCancelled,
    string Detail,
    string CapturedOutput = ""
);

public sealed class SystemToolsService
{
    /// <summary>
    /// Commands ordered in the optimal Windows maintenance &amp; repair sequence:
    /// 1) DISM CheckHealth -&gt; ScanHealth -&gt; RestoreHealth -&gt; SFC -&gt; WinSxS Cleanup -&gt; CHKDSK
    /// 2) Network: FlushDNS -&gt; Release -&gt; Renew -&gt; RegisterDNS -&gt; ARP -&gt; Winsock Reset -&gt; TCP/IP Reset
    /// 3) Interactive Windows Quick Tools &amp; Security
    /// </summary>
    public static List<SystemToolCommand> CreateDefaultTools() =>
    [
        // === 1. SYSTEM REPAIR & INTEGRITY (OPTIMAL ORDER) ===
        new SystemToolCommand
        {
            Id = "dism-checkhealth",
            OrderNumber = 1,
            IncludeInRunAll = true,
            Group = SystemToolGroup.SystemRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "DISM",
            NameEn = "1. DISM Quick Health Check",
            NameAr = "1. فحص سريع لصحة النظام (DISM CheckHealth)",
            DescriptionEn = "Quickly checks whether Windows image corruption has been detected.",
            DescriptionAr = "فحص سريع وفوري لمعرفة ما إذا كان هناك تلف مسجّل في صورة النظام.",
            DisplayCommand = "Dism /online /cleanup-image /checkhealth",
            Executable = "DISM.exe",
            Arguments = "/Online /Cleanup-Image /CheckHealth",
            RequiresAdmin = true
        },
        new SystemToolCommand
        {
            Id = "dism-scanhealth",
            OrderNumber = 2,
            IncludeInRunAll = true,
            Group = SystemToolGroup.SystemRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "DISM",
            NameEn = "2. DISM Deep Image Scan",
            NameAr = "2. فحص عميق لصحة النظام (DISM ScanHealth)",
            DescriptionEn = "Performs a deep scan of the Windows component store for corruption.",
            DescriptionAr = "فحص شامل وعميق لمكونات صورة ويندوز لاكتشاف أي تلف مخفي.",
            DisplayCommand = "Dism /online /cleanup-image /scanhealth",
            Executable = "DISM.exe",
            Arguments = "/Online /Cleanup-Image /ScanHealth",
            RequiresAdmin = true,
            IsLongRunning = true
        },
        new SystemToolCommand
        {
            Id = "dism-restorehealth",
            OrderNumber = 3,
            IncludeInRunAll = true,
            Group = SystemToolGroup.SystemRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "DISM",
            NameEn = "3. DISM Restore System Image",
            NameAr = "3. إصلاح صورة النظام (DISM RestoreHealth)",
            DescriptionEn = "Repairs Windows component store corruption via Windows Update (run before SFC).",
            DescriptionAr = "يصلح تلف صورة ويندوز الأساسية عبر Windows Update (يُنفّذ قبل SFC).",
            DisplayCommand = "Dism /online /cleanup-image /restorehealth",
            Executable = "DISM.exe",
            Arguments = "/Online /Cleanup-Image /RestoreHealth",
            RequiresAdmin = true,
            IsLongRunning = true
        },
        new SystemToolCommand
        {
            Id = "sfc-scannow",
            OrderNumber = 4,
            IncludeInRunAll = true,
            Group = SystemToolGroup.SystemRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "SFC",
            NameEn = "4. System File Checker (SFC)",
            NameAr = "4. فحص وإصلاح ملفات النظام (SFC)",
            DescriptionEn = "Scans all protected Windows system files and repairs corrupted ones.",
            DescriptionAr = "يفحص ملفات ويندوز المحمية ويصلح الملفات التالفة أو المفقودة تلقائياً.",
            DisplayCommand = "sfc /scannow",
            Executable = "sfc.exe",
            Arguments = "/scannow",
            RequiresAdmin = true,
            IsLongRunning = true,
            UsesUnicodeOutput = true
        },
        new SystemToolCommand
        {
            Id = "dism-component-cleanup",
            OrderNumber = 5,
            IncludeInRunAll = true,
            Group = SystemToolGroup.SystemRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "DISM",
            NameEn = "5. DISM WinSxS Component Cleanup",
            NameAr = "5. تنظيف مكونات النظام القديمة (WinSxS)",
            DescriptionEn = "Removes superseded old update components safely after repair.",
            DescriptionAr = "يزيل بقايا التحديثات القديمة المستبدلة في WinSxS بأمان بعد الإصلاح.",
            DisplayCommand = "Dism /online /cleanup-image /startcomponentcleanup",
            Executable = "DISM.exe",
            Arguments = "/Online /Cleanup-Image /StartComponentCleanup",
            RequiresAdmin = true,
            IsLongRunning = true
        },
        new SystemToolCommand
        {
            Id = "chkdsk-scan",
            OrderNumber = 6,
            IncludeInRunAll = true,
            Group = SystemToolGroup.SystemRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "DISK",
            NameEn = "6. Online Disk Health Check (C:)",
            NameAr = "6. فحص سلامة القرص (chkdsk C: /scan)",
            DescriptionEn = "Scans system drive C: for file system errors online without requiring a reboot.",
            DescriptionAr = "يفحص قرص النظام C لاكتشاف أخطاء نظام الملفات مباشرة بدون إعادة تشغيل.",
            DisplayCommand = "chkdsk C: /scan",
            Executable = "chkdsk.exe",
            Arguments = "C: /scan",
            RequiresAdmin = true,
            IsLongRunning = true
        },

        // === 2. NETWORK REPAIR & RESET (OPTIMAL ORDER) ===
        new SystemToolCommand
        {
            Id = "ipconfig-flushdns",
            OrderNumber = 7,
            IncludeInRunAll = true,
            Group = SystemToolGroup.NetworkRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "DNS",
            NameEn = "7. Flush DNS Resolver Cache",
            NameAr = "7. تنظيف كاش الـ DNS",
            DescriptionEn = "Clears cached domain name lookups to resolve website or connection issues.",
            DescriptionAr = "يمسح ذاكرة عناوين المواقع المؤقتة لحل مشاكل الاتصال وتحديث العناوين.",
            DisplayCommand = "ipconfig /flushdns",
            Executable = "ipconfig.exe",
            Arguments = "/flushdns",
            RequiresAdmin = false
        },
        new SystemToolCommand
        {
            Id = "ipconfig-release",
            OrderNumber = 8,
            IncludeInRunAll = true,
            Group = SystemToolGroup.NetworkRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "IP",
            NameEn = "8. Release IP Address",
            NameAr = "8. تحرير عنوان IP الحالي",
            DescriptionEn = "Releases the current DHCP IPv4 address (followed immediately by Renew).",
            DescriptionAr = "يحرر عنوان IP الحالي من الراوتر (يتبعه مباشرة أمر Renew لاستعادة الاتصال).",
            DisplayCommand = "ipconfig /release",
            Executable = "ipconfig.exe",
            Arguments = "/release",
            RequiresAdmin = false
        },
        new SystemToolCommand
        {
            Id = "ipconfig-renew",
            OrderNumber = 9,
            IncludeInRunAll = true,
            Group = SystemToolGroup.NetworkRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "IP",
            NameEn = "9. Renew IP Address",
            NameAr = "9. تجديد عنوان IP",
            DescriptionEn = "Requests a fresh IPv4 address from your router/DHCP server.",
            DescriptionAr = "يطلب عنوان IP جديداً من الراوتر (DHCP) لتحديث اتصال الإنترنت.",
            DisplayCommand = "ipconfig /renew",
            Executable = "ipconfig.exe",
            Arguments = "/renew",
            RequiresAdmin = false
        },
        new SystemToolCommand
        {
            Id = "ipconfig-registerdns",
            OrderNumber = 10,
            IncludeInRunAll = true,
            Group = SystemToolGroup.NetworkRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "DNS",
            NameEn = "10. Re-register DNS Records",
            NameAr = "10. إعادة تسجيل عناوين DNS",
            DescriptionEn = "Refreshes all DHCP leases and re-registers DNS names.",
            DescriptionAr = "يحدّث إعدادات DHCP ويعيد تسجيل أسماء DNS للشبكة.",
            DisplayCommand = "ipconfig /registerdns",
            Executable = "ipconfig.exe",
            Arguments = "/registerdns",
            RequiresAdmin = true
        },
        new SystemToolCommand
        {
            Id = "arp-clear",
            OrderNumber = 11,
            IncludeInRunAll = true,
            Group = SystemToolGroup.NetworkRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "ARP",
            NameEn = "11. Clear ARP Network Cache",
            NameAr = "11. مسح كاش ARP للشبكة المحلية",
            DescriptionEn = "Clears local IP-to-MAC address mappings to fix LAN routing glitches.",
            DescriptionAr = "يمسح جدول ربط عناوين الشبكة المحلية (ARP) لحل مشاكل الاتصال الداخلي.",
            DisplayCommand = "arp -d *",
            Executable = "arp.exe",
            Arguments = "-d *",
            RequiresAdmin = true
        },
        new SystemToolCommand
        {
            Id = "netsh-winsock-reset",
            OrderNumber = 12,
            IncludeInRunAll = true,
            Group = SystemToolGroup.NetworkRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "NET",
            NameEn = "12. Reset Winsock Catalog",
            NameAr = "12. إعادة ضبط Winsock للشبكة",
            DescriptionEn = "Resets the Windows network socket catalog to clean defaults (restart recommended).",
            DescriptionAr = "يعيد ضبط مكتبة اتصال الشبكة Winsock للوضع الافتراضي (يُنفّذ في النهاية قبل إعادة التشغيل).",
            DisplayCommand = "netsh winsock reset",
            Executable = "netsh.exe",
            Arguments = "winsock reset",
            RequiresAdmin = true,
            SuggestsRestart = true
        },
        new SystemToolCommand
        {
            Id = "netsh-int-ip-reset",
            OrderNumber = 13,
            IncludeInRunAll = true,
            Group = SystemToolGroup.NetworkRepair,
            Mode = SystemToolExecutionMode.ConsoleCommand,
            Badge = "TCP/IP",
            NameEn = "13. Reset TCP/IP Stack",
            NameAr = "13. إعادة ضبط بروتوكول TCP/IP",
            DescriptionEn = "Resets core Windows TCP/IP network configuration to default state (restart recommended).",
            DescriptionAr = "يعيد ضبط إعدادات بروتوكول TCP/IP الأساسية (يُنفّذ في النهاية قبل إعادة التشغيل).",
            DisplayCommand = "netsh int ip reset",
            Executable = "netsh.exe",
            Arguments = "int ip reset",
            RequiresAdmin = true,
            SuggestsRestart = true
        },

        // === 3. WINDOWS QUICK TOOLS & SECURITY (INTERACTIVE) ===
        new SystemToolCommand
        {
            Id = "open-temp",
            Group = SystemToolGroup.QuickTools,
            Mode = SystemToolExecutionMode.OpenFolder,
            Badge = "%TEMP%",
            NameEn = "Open User Temp Folder (%TEMP%)",
            NameAr = "فتح مجلد الملفات المؤقتة (%TEMP%)",
            DescriptionEn = "Opens your %TEMP% directory directly in File Explorer for manual inspection.",
            DescriptionAr = "يفتح مجلد %TEMP% مباشرة في مستكشف الملفات للمراجعة أو التنظيف اليدوي.",
            DisplayCommand = "%temp%",
            Executable = "explorer.exe",
            Arguments = "",
            RequiresAdmin = false
        },
        new SystemToolCommand
        {
            Id = "mrt",
            Group = SystemToolGroup.QuickTools,
            Mode = SystemToolExecutionMode.GuiLaunch,
            Badge = "MRT",
            NameEn = "Malicious Software Removal Tool (MRT)",
            NameAr = "أداة إزالة البرامج الضارة من مايكروسوفت (MRT)",
            DescriptionEn = "Launches Windows built-in malware scanner (same as Win+R → mrt).",
            DescriptionAr = "تشغيل أداة مايكروسوفت المدمجة لفحص وإزالة البرمجيات الضارة (مثل Win+R ← mrt).",
            DisplayCommand = "Win+R → mrt",
            Executable = "mrt.exe",
            Arguments = "",
            RequiresAdmin = true
        },
        new SystemToolCommand
        {
            Id = "cleanmgr",
            Group = SystemToolGroup.QuickTools,
            Mode = SystemToolExecutionMode.GuiLaunch,
            Badge = "DISK",
            NameEn = "Windows Disk Cleanup",
            NameAr = "أداة تنظيف القرص (Disk Cleanup)",
            DescriptionEn = "Opens built-in Windows Disk Cleanup utility for system & old Windows files.",
            DescriptionAr = "يفتح أداة تنظيف القرص المدمجة في ويندوز لحذف ملفات التحديثات والنظام القديمة.",
            DisplayCommand = "cleanmgr",
            Executable = "cleanmgr.exe",
            Arguments = "",
            RequiresAdmin = false
        },
        new SystemToolCommand
        {
            Id = "wsreset",
            Group = SystemToolGroup.QuickTools,
            Mode = SystemToolExecutionMode.GuiLaunch,
            Badge = "STORE",
            NameEn = "Reset Microsoft Store Cache",
            NameAr = "إعادة ضبط كاش متجر مايكروسوفت",
            DescriptionEn = "Clears Microsoft Store cache without deleting installed apps or account data.",
            DescriptionAr = "يمسح كاش Microsoft Store لإصلاح مشاكل التحميل دون حذف التطبيقات المثبتة.",
            DisplayCommand = "wsreset.exe",
            Executable = "wsreset.exe",
            Arguments = "",
            RequiresAdmin = false
        },
        new SystemToolCommand
        {
            Id = "msconfig",
            Group = SystemToolGroup.QuickTools,
            Mode = SystemToolExecutionMode.GuiLaunch,
            Badge = "BOOT",
            NameEn = "System Configuration (msconfig)",
            NameAr = "إعدادات النظام وبدء التشغيل (msconfig)",
            DescriptionEn = "Opens Windows System Configuration to manage boot options and services.",
            DescriptionAr = "يفتح نافذة إعدادات النظام للتحكم في خيارات الإقلاع والخدمات.",
            DisplayCommand = "msconfig",
            Executable = "msconfig.exe",
            Arguments = "",
            RequiresAdmin = true
        },
        new SystemToolCommand
        {
            Id = "perfmon-report",
            Group = SystemToolGroup.QuickTools,
            Mode = SystemToolExecutionMode.GuiLaunch,
            Badge = "DIAG",
            NameEn = "System Diagnostics Report",
            NameAr = "تقرير تشخيص أداء النظام",
            DescriptionEn = "Collects a 60-second Windows health & performance diagnostics report.",
            DescriptionAr = "ينشئ تقريراً شاملاً لفحص صحة وأداء النظام خلال 60 ثانية.",
            DisplayCommand = "perfmon /report",
            Executable = "perfmon.exe",
            Arguments = "/report",
            RequiresAdmin = true
        }
    ];

    public async Task<ToolExecutionResult> RunToolAsync(
        SystemToolCommand tool,
        Action<string> onOutputLine,
        CancellationToken ct = default)
    {
        if (tool.Mode == SystemToolExecutionMode.OpenFolder)
        {
            try
            {
                string folder = tool.Id == "open-temp"
                    ? Path.GetTempPath()
                    : Environment.ExpandEnvironmentVariables(tool.Arguments);

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{folder}\"",
                    UseShellExecute = true
                });

                string msg = $"> Opened folder: {folder}";
                onOutputLine(msg);
                return new ToolExecutionResult(true, 0, false, folder, msg);
            }
            catch (Exception ex)
            {
                string msg = $"[ERROR] {ex.Message}";
                onOutputLine(msg);
                return new ToolExecutionResult(false, -1, false, ex.Message, msg);
            }
        }

        if (tool.Mode == SystemToolExecutionMode.GuiLaunch)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = tool.Executable,
                    Arguments = tool.Arguments,
                    UseShellExecute = true
                });

                string msg = $"> Launched: {tool.DisplayCommand}";
                onOutputLine(msg);
                return new ToolExecutionResult(true, 0, false, tool.DisplayCommand, msg);
            }
            catch (Exception ex)
            {
                string msg = $"[ERROR] {ex.Message}";
                onOutputLine(msg);
                return new ToolExecutionResult(false, -1, false, ex.Message, msg);
            }
        }

        // ConsoleCommand
        var psi = new ProcessStartInfo
        {
            FileName = tool.Executable,
            Arguments = tool.Arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        if (tool.UsesUnicodeOutput)
        {
            psi.StandardOutputEncoding = Encoding.Unicode;
            psi.StandardErrorEncoding = Encoding.Unicode;
        }

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var exitTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outEof = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var errEof = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var captured = new StringBuilder();
        object captureLock = new();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                outEof.TrySetResult(true);
                return;
            }
            string clean = SanitizeConsoleLine(e.Data);
            if (!string.IsNullOrWhiteSpace(clean))
            {
                lock (captureLock) { captured.AppendLine(clean); }
                onOutputLine(clean);
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                errEof.TrySetResult(true);
                return;
            }
            string clean = SanitizeConsoleLine(e.Data);
            if (!string.IsNullOrWhiteSpace(clean))
            {
                lock (captureLock) { captured.AppendLine(clean); }
                onOutputLine(clean);
            }
        };

        process.Exited += (_, _) =>
        {
            try { exitTcs.TrySetResult(process.ExitCode); }
            catch { exitTcs.TrySetResult(-1); }
        };

        try
        {
            if (!process.Start())
            {
                string msg = $"[ERROR] Failed to start {tool.Executable}";
                onOutputLine(msg);
                return new ToolExecutionResult(false, -1, false, "Failed to start process", msg);
            }
        }
        catch (Exception ex)
        {
            string msg = $"[ERROR] {ex.Message}";
            onOutputLine(msg);
            return new ToolExecutionResult(false, -1, false, ex.Message, msg);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var reg = ct.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch { /* ignore kill race */ }
            exitTcs.TrySetCanceled(ct);
        });

        try
        {
            int exitCode = await exitTcs.Task.ConfigureAwait(false);
            // Wait until both redirected streams completely flush EOF before returning
            await Task.WhenAll(
                Task.WhenAny(outEof.Task, Task.Delay(1500)),
                Task.WhenAny(errEof.Task, Task.Delay(1500))
            ).ConfigureAwait(false);

            string output;
            lock (captureLock) { output = captured.ToString(); }

            return new ToolExecutionResult(exitCode == 0, exitCode, false, $"Exit code: {exitCode}", output);
        }
        catch (OperationCanceledException)
        {
            string output;
            lock (captureLock) { output = captured.ToString(); }
            return new ToolExecutionResult(false, -1, true, "Cancelled", output);
        }
    }

    private static string SanitizeConsoleLine(string line)
    {
        if (line.IndexOf('\0') >= 0)
            line = line.Replace("\0", string.Empty);
        return line.TrimEnd();
    }
}
