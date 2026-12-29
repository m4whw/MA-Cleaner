<div align="center">

<img src="assets/logo.png" alt="MA Cleaner logo" width="120">

# MA Cleaner

**A fast, ultra-lightweight native Windows desktop app to purge RAM Standby Cache, clean safe cache files, run ordered Windows system & network repair commands with smart result analysis, and perform safe surgical Registry maintenance — with a bilingual (Arabic / English) dark interface.**

[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-blue)](#system-requirements)
[![Framework](https://img.shields.io/badge/.NET-10%20WPF-d4a63a)](#build-from-source)
[![License](https://img.shields.io/badge/license-MIT-lightgrey)](LICENSE)

[Features](#features) · [Build from Source](#build-from-source) · [العربية ↓](#الدليل-بالعربية)

</div>

## Features

- **Live Memory Monitor & RAM Cache Purge:** Real-time display of **In Use**, **Cached (Standby)**, **Available**, and **Total RAM** with one-click purging of:
  - Standby List & Low-Priority Standby List (`NtSetSystemInformation` — clears Task Manager's *Cached* memory)
  - Idle Process Working Sets
  - Modified Page List & System File Cache
- **Optional Auto-Clean RAM:** Automatically purges RAM cache when memory usage exceeds 80% (with a 5-minute cooldown) and minimizes cleanly to the Windows System Tray.
- **Safe Disk & System Cache Cleaner:**
  - User Temp (`%TEMP%`)
  - Windows Temp (`C:\Windows\Temp`)
  - Windows Prefetch Cache (`C:\Windows\Prefetch`)
  - Windows Update Download Cache (`C:\Windows\SoftwareDistribution\Download`)
  - Explorer Thumbnail & Icon Cache
  - DirectX, NVIDIA, AMD & Intel GPU Shader Cache
  - Windows Error Reports & Crash Dumps
  - Delivery Optimization Cache
  - Browser HTTP/GPU Cache only (Chrome, Edge, Brave, Vivaldi, Firefox — **never touches cookies, passwords, history, or bookmarks**)
  - DNS Resolver Cache (`DnsFlushResolverCache`)
  - Recycle Bin (optional, unchecked by default)
- **System & Network Maintenance Tools (v1.2):**
  - Properly ordered maintenance commands with one-click **Run All in Order (1 → 13)** and **Quick Network Fix**:
    - **System Repair:** `DISM /CheckHealth`, `DISM /ScanHealth`, `DISM /RestoreHealth`, `sfc /scannow`, `DISM /StartComponentCleanup`, `chkdsk C: /scan`
    - **Network Repair:** `ipconfig /flushdns`, `ipconfig /release`, `ipconfig /renew`, `ipconfig /registerdns`, `arp -d *`, `netsh winsock reset`, `netsh int ip reset`
    - **Windows Quick Tools:** `%temp%`, `Win+R → mrt`, `cleanmgr`, `wsreset.exe`, `msconfig`, `perfmon /report`
  - **Live Command Output Console** with real-time streaming, Stop/Cancel, Copy, and Clear controls.
  - **Smart Result Analyzer:** Automatically parses command outputs and exit codes to report Healthy, Repaired, Restart Required, Warning, or Error with clear actionable recommendations.
- **Safe Surgical Registry Maintenance (v1.2):**
  - Read-only scan first for verified orphaned entries only (`MUI Cache`, `Compatibility Assistant Store`, `AppCompat Layers`, and `App Paths` on fixed drives outside `C:\Windows`).
  - Mandatory automatic `.reg` backup before any deletion (stored in `%LocalAppData%\MA-Cleaner\RegistryBackups`).
- **Safe by Design:**
  - Never touches personal documents, settings, or browser login data.
  - Skips symlinks/reparse points and gracefully ignores files currently locked by running processes.
  - Zero telemetry, zero background bloat, 100% open source.
- **Bilingual UI (العربية / English):** Instant RTL/LTR toggle with the MA obsidian-and-gold dark theme.

## System Requirements

- Windows 10 or Windows 11 (64-bit)
- .NET 10 Desktop Runtime (or build self-contained)
- Administrator privileges (requested automatically via UAC for RAM Standby List and system temp folders)

## Build from Source

```powershell
git clone https://github.com/m4whw/MA-Cleaner.git
cd MA-Cleaner
dotnet build -c Release
```

To publish a single-file portable executable:

```powershell
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true --self-contained false -o ./publish
```

---

<a id="الدليل-بالعربية"></a>

<div dir="rtl">

## الدليل بالعربية

**MA Cleaner** برنامج سطح مكتب خفيف وسريع لويندوز لتفريغ كاش الرام (Standby List / Cached Memory) وتنظيف مجلدات `Temp` و `%TEMP%` وملفات الكاش غير الضرورية بأمان تام، بواجهة داكنة تدعم العربية والإنجليزية.

### المميزات

- **مراقبة وتنظيف كاش الرام (RAM):** عرض مباشر للمستخدم والكاش والمتاح وإجمالي الرام، مع تفريغ فوري للـ Standby List و Working Sets و System File Cache (ما يظهر كـ **Cached** في Task Manager).
- **تنظيف تلقائي اختياري + تصغير للشريط (System Tray):** ينظف كاش الرام تلقائياً عند تجاوز الاستهلاك 80%.
- **تنظيف آمن لملفات الكاش غير المهمة:**
  - ملفات المستخدم المؤقتة (`%TEMP%`)
  - ملفات النظام المؤقتة (`C:\Windows\Temp`)
  - كاش `Prefetch` وتحديثات ويندوز (`SoftwareDistribution\Download`)
  - كاش الصور المصغرة والأيقونات وكاش كارت الشاشة (DirectX / NVIDIA / AMD / Intel)
  - تقارير الأخطاء (`WER` و `CrashDumps`) وكاش تحسين تسليم التحديثات
  - كاش المتصفحات فقط (Chrome / Edge / Brave / Firefox) **دون المساس بكلمات المرور أو الكوكيز أو السجل**
  - تنظيف كاش الـ DNS وسلة المحذوفات (اختياري)
- **أوامر الصيانة والشبكة بالترتيب الصحيح (v1.2):**
  - زر **تشغيل الكل بالترتيب (`1 → 13`)** وزر **إصلاح الشبكة السريع** مع نافذة مخرجات مباشرة وزر إيقاف.
  - **صيانة النظام:** `DISM` (`CheckHealth` / `ScanHealth` / `RestoreHealth` / `StartComponentCleanup`)، `sfc /scannow`، و `chkdsk C: /scan`.
  - **إصلاح الشبكة:** `ipconfig` (`flushdns` / `release` / `renew` / `registerdns`)، `arp -d *`، `netsh winsock reset`، و `netsh int ip reset`.
  - **أدوات ويندوز السريعة:** `%temp%`، `Win+R → mrt`، `cleanmgr`، `wsreset.exe`، `msconfig`، و `perfmon /report`.
- **نظام التحليل الذكي للنتائج (Smart Result Analyzer):** يقرأ مخرجات الفحص والتنظيف والإصلاح تلقائياً ويحدد بدقة هل النتيجة سليمة أو تحتاج إعادة تشغيل أو تحتوي على تحذير/خطأ مع توصية واضحة.
- **صيانة الريجستري الآمنة (Safe Registry):** فحص قراءة فقط لأربعة مسارات آمنة وموثّقة خارج `C:\Windows` مع **نسخ احتياطي تلقائي إجباري (`.reg`)** قبل أي حذف.
- **آمن وخفيف:** لا يمس الملفات الشخصية، يتخطى الملفات قيد الاستخدام والروابط الرمزية، بدون أي تتبع أو إعلانات، ومفتوح المصدر بالكامل.

</div>
