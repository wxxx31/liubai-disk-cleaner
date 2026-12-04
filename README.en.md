# Liubai · Disk Cleaner

[中文](README.md) | **English**

> Leave a little blank space on your disk. A safe, undoable Windows disk cleaner.

[![Windows](https://img.shields.io/badge/Windows-10%20%2F%2011-4F46E5)](https://github.com/wxxx31/liubai-disk-cleaner)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)](https://dotnet.microsoft.com/download/dotnet-framework)
[![License](https://img.shields.io/badge/License-MIT-22C55E)](LICENSE)

<img src="docs/demo.gif" width="880" alt="Liubai demo: safe pick → review → Recycle Bin → undo">

> The demo uses synthetic data, not real files. Paths are `C:\Demo\...`.

## What it is

Liubai is a small WinForms utility for Windows 10/11 that groups WeChat attachments, downloads, temporary files and browser caches by purpose, so you can see what is taking up space before moving anything to the Recycle Bin.

It is **not** a “one-click permanent delete” tool:

- Cleanup only moves files to the Windows Recycle Bin;
- Every item is checked against its path, size, timestamp and category first;
- The completion dialog lets you try to undo the cleanup immediately;
- Nothing is deleted automatically, and duplicate analysis is read-only.

## Features

- **Purpose-based views**: WeChat images/videos/stickers/files, installers, large downloads, temp files, browser caches, chat files, downloads, screenshots/recordings, large-file Top 20, duplicates, Recycle Bin and cleanup plans.
- **Scan once, filter after**: scans candidates at least 1 day old; shows 90+ days by default. Switching between 30/90 days/all only filters the list, no rescan.
- **File preview**: images, first page of PDF, first page of Word (embedded thumbnail/shell thumbnail, with a safe fallback to Word/WPS export when available).
- **Safe recommendation**: selects only 90+ day old temp files and browser cache; you still review and confirm.
- **Completion and undo**: after moving files to the Recycle Bin, the app shows a completion window and can try to restore this batch; it never overwrites an existing file with the same name.
- **Plan reminders**: remind every N days while Liubai is running; it never deletes on a schedule.
- **Tray and startup**: keep it in the tray when closing, optionally start quietly in the tray.
- **Duplicates**: group by size, then full SHA-256; read-only and never auto-selected.
- **Recycle Bin overview**: occupancy and last cleanup summary, with a shortcut to the Recycle Bin.
- **Drive selection**: scan local fixed drives by default; choose only the drives you need.

## Safety model

Liubai skips:

- symbolic links and directory junctions;
- hidden and system files;
- cloud placeholders (OneDrive and similar);
- other user profiles;
- installed application roots;
- the Recycle Bin itself.

Scanning and previews are local. No uploads, no telemetry, no network dependency. Settings live in `%LOCALAPPDATA%\DiskCleaner\settings.ini`.

Undo is best-effort:

- it only works for files just moved and still in the Recycle Bin;
- it fails if the Recycle Bin was emptied, the file was removed by another program, or the original folder is not writable;
- it never overwrites an existing same-name file;
- failed items are reported so you can handle them manually.

## Download

Go to [Releases](https://github.com/wxxx31/liubai-disk-cleaner/releases/latest) and download `liubai-1.1.exe`.

- Windows 10/11
- Portable, no installer
- No administrator rights required
- Requires .NET Framework 4.8 (already present on most Windows 10 1903+ and Windows 11 machines)
- **The executable is not code-signed**, so Windows may show an “unknown publisher” prompt. You can build it from source if you prefer.

Start minimized to the tray:

```powershell
.\liubai-1.1.exe --tray
```

## Build from source

You need Windows and .NET Framework 4.8. The build uses the system `csc.exe`; Visual Studio is not required.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -OutputPath .\liubai-1.1.exe
```

`Build.ps1` collects all `*.cs` files and calls:

```text
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
```

The compiler flags include `/warnaserror`, UTF-8 code page, `/target:winexe`, `/platform:anycpu` and `/optimize+`.

## Project layout

| File | Responsibility |
| --- | --- |
| `Program.cs` | Entry point, version, `--tray` argument |
| `MainWindow.cs` | Main window, center cards, file grid, cleanup/undo/tray |
| `FileScanner.cs` | Scanning, classification, candidate filtering |
| `ExtraRules.cs` | Browser caches, QQ/DingTalk/WeCom, screenshot folders |
| `WeChatRules.cs` | WeChat attachment classification |
| `MediaPreview.cs` | Image preview |
| `DocumentPreview.cs` | PDF / Word first-page preview |
| `DuplicateAnalyzer.cs` | SHA-256 duplicate analysis |
| `RecycleBin.cs` | Move to Recycle Bin |
| `RecycleBinRestore.cs` | Restore/undo from Recycle Bin |
| `RecycleBinStats.cs` | Recycle Bin occupancy |
| `CleanupDoneWindow.cs` | Completion and undo dialog |
| `StartupRegistration.cs` | Optional per-user startup entry |
| `AppSettings.cs` | Settings persistence |
| `AppInventory.cs` | Installed apps and protected folders |
| `Build.ps1` | Single-file build script |

## Known limitations

- Word preview depends on an installed Word or WPS. Without Office/WPS, with an encrypted document, or while Office is running, it falls back to a thumbnail or filename information.
- Browser cache scanning covers Chrome, Edge and Firefox cache folders; it does not scan cookies, bookmarks or history.
- Chat scanning covers common QQ, DingTalk and WeCom receive folders; layouts vary between versions.
- “Large file Top 20” is based on current scan candidates, not a full-disk index.
- Plan reminders only work while Liubai is running; it does not create a Windows scheduled task.
- Duplicate analysis reads full file contents and can take time with large sets.

## Privacy

Liubai contains no telemetry, ads or upload logic. File paths, thumbnails and hashes stay on the local machine. Paths in the published screenshots and demo are synthetic.

## Contributing

Issues and pull requests are welcome. For changes touching deletion or Recycle Bin behavior, please explain:

- how false deletions are prevented;
- how links, hidden/system files, cloud placeholders and other profiles are handled;
- how undo failure is surfaced and recovered.

## Star

If Liubai saves you some disk space, a star or a share with someone whose WeChat/download folders are out of control is appreciated.

## License

[MIT](LICENSE) © 2026 wxxx31
