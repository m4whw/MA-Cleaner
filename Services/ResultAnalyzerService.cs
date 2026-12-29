using MACleaner.Models;

namespace MACleaner.Services;

public enum AnalysisSeverity
{
    Healthy,
    Repaired,
    RestartRequired,
    Warning,
    Error
}

public sealed record SmartAnalysisResult(
    AnalysisSeverity Severity,
    string TitleAr,
    string TitleEn,
    string DetailAr,
    string DetailEn,
    string RecommendationAr,
    string RecommendationEn
);

public sealed class ResultAnalyzerService
{
    public SmartAnalysisResult AnalyzeToolOutput(SystemToolCommand tool, ToolExecutionResult result, string fullOutput)
    {
        if (result.WasCancelled)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Warning,
                "تم إيقاف الأمر يدوياً",
                "Command Stopped by User",
                $"تم إيقاف تنفيذ ({tool.DisplayCommand}) قبل اكتماله.",
                $"Execution of ({tool.DisplayCommand}) was cancelled before completion.",
                "يمكنك إعادة تشغيل الأمر في أي وقت.",
                "You can re-run the command anytime.");
        }

        string lower = fullOutput.ToLowerInvariant();

        return tool.Id switch
        {
            "sfc-scannow" => AnalyzeSfc(result, lower),
            "dism-checkhealth" or "dism-scanhealth" => AnalyzeDismHealth(tool, result, lower),
            "dism-restorehealth" => AnalyzeDismRestore(result, lower),
            "dism-component-cleanup" => AnalyzeDismCleanup(result, lower),
            "chkdsk-scan" => AnalyzeChkdsk(result, lower),
            "ipconfig-flushdns" => AnalyzeFlushDns(result, lower),
            "ipconfig-release" => AnalyzeRelease(result, lower),
            "ipconfig-renew" => AnalyzeRenew(result, lower),
            "ipconfig-registerdns" => AnalyzeRegisterDns(result, lower),
            "netsh-winsock-reset" => AnalyzeWinsock(result, lower),
            "netsh-int-ip-reset" => AnalyzeTcpIpReset(result, lower),
            "arp-clear" => AnalyzeArp(result, lower),
            _ => AnalyzeGeneric(tool, result, lower)
        };
    }

    public SmartAnalysisResult AnalyzeBatchSummary(List<(SystemToolCommand Tool, SmartAnalysisResult Analysis)> results, bool wasCancelled)
    {
        int errors = results.Count(r => r.Analysis.Severity == AnalysisSeverity.Error);
        int warnings = results.Count(r => r.Analysis.Severity == AnalysisSeverity.Warning);
        int restarts = results.Count(r => r.Analysis.Severity == AnalysisSeverity.RestartRequired);
        int repaired = results.Count(r => r.Analysis.Severity == AnalysisSeverity.Repaired);
        int healthy = results.Count(r => r.Analysis.Severity == AnalysisSeverity.Healthy);

        if (wasCancelled)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Warning,
                $"تم إيقاف التشغيل الشامل بعد {results.Count} أمر",
                $"Full Run Stopped After {results.Count} Commands",
                $"سليم: {healthy} | مُصلَح: {repaired} | تحذيرات: {warnings} | أخطاء: {errors}",
                $"Healthy: {healthy} | Repaired: {repaired} | Warnings: {warnings} | Errors: {errors}",
                "يمكنك إكمال الأوامر المتبقية لاحقاً.",
                "You can run the remaining commands later.");
        }

        if (errors > 0)
        {
            var errNames = string.Join(", ", results.Where(r => r.Analysis.Severity == AnalysisSeverity.Error).Select(r => r.Tool.DisplayCommand));
            return new SmartAnalysisResult(
                AnalysisSeverity.Error,
                $"اكتمل الفحص الشامل مع رصد {errors} خطأ",
                $"Full Run Finished with {errors} Error(s)",
                $"الأوامر التي سجّلت أخطاء: {errNames} | سليم: {healthy}، مُصلَح: {repaired}، تحذيرات: {warnings}.",
                $"Commands with errors: {errNames} | Healthy: {healthy}, Repaired: {repaired}, Warnings: {warnings}.",
                restarts > 0
                    ? "أعد تشغيل الجهاز أولاً ثم أعد تشغيل الأمر الذي سجّل خطأ."
                    : "راجع تفاصيل الخطأ في شاشة المخرجات أعلاه.",
                restarts > 0
                    ? "Restart your PC first, then re-run the failed command."
                    : "Review the error details in the output log above.");
        }

        if (warnings > 0)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Warning,
                $"اكتمل الفحص الشامل مع {warnings} ملاحظة",
                $"Full Run Complete with {warnings} Warning(s)",
                $"سليم: {healthy} | مُصلَح: {repaired} | يتطلب إعادة تشغيل: {restarts} | ملاحظات: {warnings}.",
                $"Healthy: {healthy} | Repaired: {repaired} | Reboot Needed: {restarts} | Warnings: {warnings}.",
                restarts > 0
                    ? "أعد تشغيل الجهاز لإكمال ضبط الشبكة، ثم راجع الملاحظات إن لزم."
                    : "راجع الملاحظة في المخرجات — النظام يعمل بشكل مستقر.",
                restarts > 0
                    ? "Restart your PC to finish network resets, then review the warnings."
                    : "Review the warning note — your system is otherwise healthy.");
        }

        if (restarts > 0)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.RestartRequired,
                "اكتملت جميع الأوامر بنجاح — يُنصح بإعادة التشغيل",
                "All Commands Succeeded — Restart Recommended",
                $"تم تنفيذ {results.Count} أمراً بنجاح بدون أي أخطاء (سليم: {healthy}، مُصلَح: {repaired}، ضبط شبكة: {restarts}).",
                $"All {results.Count} commands succeeded with zero errors (Healthy: {healthy}, Repaired: {repaired}, Network Resets: {restarts}).",
                "أعد تشغيل الجهاز لتطبيق إعادة ضبط Winsock و TCP/IP بالكامل.",
                "Restart your computer to complete the Winsock & TCP/IP resets.");
        }

        return new SmartAnalysisResult(
            AnalysisSeverity.Healthy,
            "جميع الفحوصات والأوامر سليمة 100%",
            "All Checks & Commands Passed 100%",
            $"تم تنفيذ {results.Count} أمراً بنجاح بدون أي أخطاء أو تحذيرات.",
            $"Completed {results.Count} commands cleanly with no errors or warnings.",
            "جهازك في حالة ممتازة.",
            "Your system is in great shape.");
    }

    public SmartAnalysisResult AnalyzeCleanup(long diskFreed, int deletedFiles, int skippedFiles, long ramFreed, bool hadFailure)
    {
        if (hadFailure)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Warning,
                "اكتمل التنظيف مع ملاحظة بسيطة",
                "Cleanup Completed with a Minor Note",
                $"تم تحرير {FormatHelper.FormatBytes(diskFreed)} من القرص و {FormatHelper.FormatBytes(ramFreed)} من الرام.",
                $"Freed {FormatHelper.FormatBytes(diskFreed)} on disk and {FormatHelper.FormatBytes(ramFreed)} RAM.",
                "تأكد من تشغيل البرنامج كمسؤول (Admin) لتنظيف كل العناصر.",
                "Ensure MA Cleaner is running as Administrator for full access.");
        }

        return new SmartAnalysisResult(
            AnalysisSeverity.Healthy,
            "تم التنظيف بنجاح وبأمان تام",
            "Safe Cleanup Succeeded",
            $"تم تحرير {FormatHelper.FormatBytes(diskFreed)} ({deletedFiles:N0} ملف، وتخطي {skippedFiles:N0} ملف قيد الاستخدام) + {FormatHelper.FormatBytes(ramFreed)} من الرام.",
            $"Freed {FormatHelper.FormatBytes(diskFreed)} ({deletedFiles:N0} files, {skippedFiles:N0} in-use skipped) + {FormatHelper.FormatBytes(ramFreed)} RAM.",
            "لم يتم المساس بأي ملفات شخصية أو بيانات تسجيل دخول.",
            "No personal documents or browser logins were touched.");
    }

    private static SmartAnalysisResult AnalyzeSfc(ToolExecutionResult res, string lower)
    {
        if (lower.Contains("did not find any integrity violations"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "ملفات النظام سليمة 100% (SFC)",
                "System Files 100% Healthy (SFC)",
                "لم يعثر فاحص ملفات النظام على أي ملفات تالفة أو مفقودة.",
                "Windows Resource Protection found no integrity violations.",
                "لا حاجة لأي إجراء إضافي.",
                "No further action required.");
        }

        if (lower.Contains("found corrupt files and successfully repaired them"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Repaired,
                "تم اكتشاف وإصلاح ملفات نظام تالفة (SFC)",
                "Corrupt System Files Repaired (SFC)",
                "عثر SFC على ملفات تالفة وتم إصلاحها بنجاح.",
                "SFC found corrupted system files and repaired them successfully.",
                "يُنصح بإعادة تشغيل الجهاز لتفعيل الملفات المُصلَحة.",
                "Restart your PC to apply the repaired system files.");
        }

        if (lower.Contains("unable to fix") || lower.Contains("could not perform") || !res.Success)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Error,
                "تعذّر إصلاح بعض ملفات النظام (SFC)",
                "SFC Could Not Fix Some Files",
                "رصد SFC ملفات تالفة لم يتمكن من إصلاحها بمفرده.",
                "SFC detected corrupted files it could not repair on its own.",
                "شغّل أمر DISM RestoreHealth أولاً ثم أعد تشغيل sfc /scannow.",
                "Run DISM RestoreHealth first, then run sfc /scannow again.");
        }

        return AnalyzeGeneric("sfc /scannow", res);
    }

    private static SmartAnalysisResult AnalyzeDismHealth(SystemToolCommand tool, ToolExecutionResult res, string lower)
    {
        if (lower.Contains("no component store corruption detected"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "صورة النظام سليمة تماماً (DISM)",
                "Windows Image Healthy (DISM)",
                "لم يتم اكتشاف أي تلف في مخزن مكونات ويندوز.",
                "No component store corruption was detected.",
                "لا حاجة لتشغيل RestoreHealth حالياً.",
                "No repair needed right now.");
        }

        if (lower.Contains("component store is repairable"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Warning,
                "تم رصد خلل قابل للإصلاح في مخزن النظام",
                "Repairable Component Store Issue Detected",
                "اكتشف DISM تلفاً بسيطاً في مخزن المكونات وقابلاً للإصلاح.",
                "DISM reported that the component store is repairable.",
                "شغّل أمر DISM RestoreHealth لإصلاحه ثم شغّل sfc /scannow.",
                "Run DISM RestoreHealth to repair it, followed by sfc /scannow.");
        }

        if (!res.Success || lower.Contains("error:"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Error,
                $"خطأ أثناء فحص {tool.DisplayCommand}",
                $"Error During {tool.DisplayCommand}",
                $"انتهى الأمر برمز خطأ ({res.ExitCode}).",
                $"Command exited with error code ({res.ExitCode}).",
                "تأكد من تشغيل البرنامج كمسؤول وراجع سجل DISM.",
                "Ensure Administrator privileges and review the DISM log.");
        }

        return AnalyzeGeneric(tool.DisplayCommand, res);
    }

    private static SmartAnalysisResult AnalyzeDismRestore(ToolExecutionResult res, string lower)
    {
        if (lower.Contains("0x800f0915") || lower.Contains("0x800f081f") ||
            lower.Contains("repair content could not be found") || lower.Contains("source files could not be found"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Warning,
                "لم تتوفر ملفات الإصلاح من Windows Update (0x800f0915)",
                "Repair Source Not Found (0x800f0915)",
                "تعذّر تحميل ملفات الإصلاح من خوادم Windows Update (غالباً بسبب إعادة تشغيل معلّقة للشبكة أو إصدار ويندوز حديث/معاينة).",
                "Could not fetch repair payload from Windows Update (often due to a pending network reboot or Insider build).",
                "أعد تشغيل الجهاز وجرّب مجدداً، أو استخدم: الإعدادات ← النظام ← الاسترداد ← Fix problems using Windows Update.",
                "Restart and retry, or use Settings → System → Recovery → Fix problems using Windows Update.");
        }

        if (res.Success && (lower.Contains("restore operation completed successfully") || lower.Contains("completed successfully")))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Repaired,
                "تم إصلاح صورة النظام بنجاح (DISM)",
                "System Image Repaired Successfully (DISM)",
                "اكتملت عملية فحص وإصلاح مخزن مكونات ويندوز بنجاح.",
                "The DISM restore operation completed successfully.",
                "شغّل الآن sfc /scannow للتأكد من سلامة ملفات النظام.",
                "Run sfc /scannow next to verify all system files.");
        }

        return new SmartAnalysisResult(
            AnalysisSeverity.Error,
            $"تعذّر إكمال DISM RestoreHealth (كود {res.ExitCode})",
            $"DISM RestoreHealth Failed (Code {res.ExitCode})",
            "لم تكتمل عملية إصلاح صورة النظام بنجاح.",
            "The Windows image repair did not complete cleanly.",
            "تأكد من اتصال الإنترنت وأعد تشغيل الجهاز ثم أعد المحاولة.",
            "Check internet connectivity, restart your PC, and try again.");
    }

    private static SmartAnalysisResult AnalyzeDismCleanup(ToolExecutionResult res, string lower)
    {
        if (res.Success && lower.Contains("completed successfully"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "تم تنظيف مكونات WinSxS بنجاح",
                "WinSxS Component Cleanup Succeeded",
                "تمت إزالة بقايا التحديثات القديمة المستبدلة بأمان.",
                "Superseded Windows update components were safely cleaned.",
                "لا حاجة لأي إجراء إضافي.",
                "No further action required.");
        }

        return AnalyzeGeneric("DISM StartComponentCleanup", res);
    }

    private static SmartAnalysisResult AnalyzeChkdsk(ToolExecutionResult res, string lower)
    {
        if (lower.Contains("found no problems"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "القرص C: سليم 100% ولا توجد أخطاء",
                "Drive C: 100% Healthy — No Problems Found",
                "فحص نظام الملفات والقطاعات اكتمل بدون أي أخطاء أو قطاعات تالفة.",
                "File system and sector verification found zero problems.",
                "لا حاجة لأي إجراء إضافي.",
                "No further action required.");
        }

        if (lower.Contains("found problems") || lower.Contains("errors found") || !res.Success)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Error,
                "تم رصد أخطاء في نظام ملفات القرص C:",
                "File System Errors Detected on Drive C:",
                "اكتشف chkdsk أخطاء تحتاج إلى إصلاح.",
                "chkdsk detected file system issues that require repair.",
                "يُنصح بإجراء نسخ احتياطي ثم جدولة فحص وإصلاح عبر chkdsk C: /f عند إعادة التشغيل.",
                "Back up important data and schedule chkdsk C: /f on next reboot.");
        }

        return AnalyzeGeneric("chkdsk C: /scan", res);
    }

    private static SmartAnalysisResult AnalyzeFlushDns(ToolExecutionResult res, string lower)
    {
        if (res.Success || lower.Contains("successfully flushed"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "تم تنظيف كاش الـ DNS بنجاح",
                "DNS Resolver Cache Flushed",
                "تم مسح ذاكرة عناوين المواقع المؤقتة وتحديثها.",
                "Cached DNS lookups have been cleared.",
                "اتصال أسماء النطاقات الآن محدّث.",
                "Domain name lookups are now fresh.");
        }

        return AnalyzeGeneric("ipconfig /flushdns", res);
    }

    private static SmartAnalysisResult AnalyzeRelease(ToolExecutionResult res, string lower)
    {
        if (res.Success)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Warning,
                "تم تحرير عنوان IP الحالي",
                "IPv4 Address Released",
                "تم تحرير عنوان IP من كرت الشبكة المتصل.",
                "Current DHCP IPv4 lease has been released.",
                "شغّل أمر ipconfig /renew الآن لاستعادة الاتصال بالإنترنت.",
                "Run ipconfig /renew now to restore your connection.");
        }

        return AnalyzeGeneric("ipconfig /release", res);
    }

    private static SmartAnalysisResult AnalyzeRenew(ToolExecutionResult res, string lower)
    {
        if (lower.Contains("unable to contact your dhcp server") || lower.Contains("an error occurred while renewing"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Error,
                "تعذّر تجديد عنوان IP من الراوتر",
                "Failed to Renew IP from DHCP Server",
                "لم يتمكن الجهاز من الحصول على عنوان IP جديد من الراوتر.",
                "Windows could not contact the DHCP server to renew the IP.",
                "تأكد من اتصال Wi-Fi أو الكابل وأعد تشغيل الراوتر إذا لزم.",
                "Check your Wi-Fi/Ethernet connection or restart your router.");
        }

        if (res.Success && lower.Contains("ipv4 address"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "تم تجديد عنوان IP واستعادة الاتصال بنجاح",
                "IP Address Renewed Successfully",
                "حصل الجهاز على عنوان IPv4 جديد من الراوتر بنجاح.",
                "A fresh IPv4 address was assigned by your router.",
                "الاتصال بالشبكة جاهز.",
                "Network connection is active.");
        }

        return AnalyzeGeneric("ipconfig /renew", res);
    }

    private static SmartAnalysisResult AnalyzeRegisterDns(ToolExecutionResult res, string lower)
    {
        if (res.Success || lower.Contains("has been initiated"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "تم بدء إعادة تسجيل عناوين DNS بنجاح",
                "DNS Registration Initiated",
                "بدأ ويندوز تحديث سجلات DNS لجميع كروت الشبكة.",
                "DNS resource record registration has been initiated.",
                "لا حاجة لأي إجراء إضافي.",
                "No further action required.");
        }

        return AnalyzeGeneric("ipconfig /registerdns", res);
    }

    private static SmartAnalysisResult AnalyzeWinsock(ToolExecutionResult res, string lower)
    {
        if (res.Success || lower.Contains("reset the winsock catalog"))
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.RestartRequired,
                "تم إعادة ضبط Winsock بنجاح — أعد التشغيل",
                "Winsock Reset Succeeded — Restart Required",
                "تمت استعادة مكتبة Winsock للوضع الافتراضي بنجاح.",
                "The Winsock catalog was successfully reset to defaults.",
                "أعد تشغيل الجهاز لتطبيق التغييرات بالكامل.",
                "Restart your computer to complete the Winsock reset.");
        }

        return AnalyzeGeneric("netsh winsock reset", res);
    }

    private static SmartAnalysisResult AnalyzeTcpIpReset(ToolExecutionResult res, string lower)
    {
        if (lower.Contains("ok!") && lower.Contains("restart the computer"))
        {
            bool hadAccessDenied = lower.Contains("access is denied");
            return new SmartAnalysisResult(
                AnalysisSeverity.RestartRequired,
                "تم إعادة ضبط TCP/IP بنجاح — أعد التشغيل",
                "TCP/IP Stack Reset Succeeded — Restart Required",
                hadAccessDenied
                    ? "تم إعادة ضبط جميع مكونات TCP/IP بنجاح (رسالة Access is denied لمفتاح محمي واحد طبيعية تماماً في ويندوز)."
                    : "تم إعادة ضبط جميع مكونات بروتوكول TCP/IP بنجاح.",
                hadAccessDenied
                    ? "TCP/IP components were reset cleanly (the single 'Access is denied' on a SYSTEM-locked key is normal in Windows)."
                    : "All TCP/IP stack components were reset cleanly.",
                "أعد تشغيل الجهاز لتطبيق التغييرات بالكامل.",
                "Restart your computer to complete this action.");
        }

        return AnalyzeGeneric("netsh int ip reset", res);
    }

    private static SmartAnalysisResult AnalyzeArp(ToolExecutionResult res, string lower)
    {
        if (res.Success)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                "تم مسح كاش ARP بنجاح",
                "ARP Cache Cleared",
                "تم تنظيف جدول عناوين الشبكة المحلية (ARP).",
                "Local ARP table entries have been cleared.",
                "لا حاجة لأي إجراء إضافي.",
                "No further action required.");
        }

        return AnalyzeGeneric("arp -d *", res);
    }

    private static SmartAnalysisResult AnalyzeGeneric(SystemToolCommand tool, ToolExecutionResult res, string _) =>
        AnalyzeGeneric(tool.DisplayCommand, res);

    private static SmartAnalysisResult AnalyzeGeneric(string label, ToolExecutionResult res)
    {
        if (res.Success)
        {
            return new SmartAnalysisResult(
                AnalysisSeverity.Healthy,
                $"اكتمل تنفيذ {label} بنجاح",
                $"{label} Completed Successfully",
                "انتهى الأمر بدون أي أخطاء (Exit Code 0).",
                "The command completed cleanly (Exit Code 0).",
                "لا توجد أخطاء مرصودة.",
                "No issues detected.");
        }

        return new SmartAnalysisResult(
            AnalysisSeverity.Error,
            $"انتهى {label} برمز خطأ ({res.ExitCode})",
            $"{label} Exited with Code ({res.ExitCode})",
            "رصد النظام رمز خروج غير صفري أثناء التنفيذ.",
            "The command returned a non-zero exit code.",
            "راجع المخرجات التفصيلية في شاشة الأوامر.",
            "Review the detailed output in the console above.");
    }
}
