<div align="center">

<img src="assets/logo.png" alt="MA Cleaner logo" width="120">

# MA Cleaner

**A fast, ultra-lightweight native Windows desktop app to purge RAM Standby Cache, `%TEMP%`, `C:\Windows\Temp`, and safe non-essential cache files — with a bilingual (Arabic / English) dark interface.**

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
- **آمن وخفيف:** لا يمس الملفات الشخصية، يتخطى الملفات قيد الاستخدام والروابط الرمزية، بدون أي تتبع أو إعلانات، ومفتوح المصدر بالكامل.

</div>
