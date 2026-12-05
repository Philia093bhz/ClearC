<p align="center">
  <img src="docs/clearc-cover.webp" alt="ClearC cover showing a teal hard drive on a dark navy background" width="900">
</p>

<h1 align="center">ClearC</h1>

<p align="center">A portable Windows C: drive cleaner with cleanup previews, large-file discovery, and system maintenance tools.</p>

<p align="center">
  <a href="README.md">简体中文</a> · <strong>English</strong>
  <br>
  <strong><a href="https://github.com/Philia093bhz/ClearC/releases/latest">Download for Windows</a></strong> · <a href="https://github.com/Philia093bhz/ClearC/actions/workflows/windows.yml">Windows build and tests</a> · <a href="LICENSE">MIT License</a>
</p>

## Quick start

1. Download the portable ZIP from the [release page](https://github.com/Philia093bhz/ClearC/releases/latest), extract it, and run `ClearC.exe`. ClearC targets Windows 10/11 with .NET Framework 4.8 or 4.8.1.
2. Click **Clean now** on the Home tab to scan and permanently remove aged user temporary files and browser caches. The report breaks down what was removed and what was skipped.
3. Click **Scan for deep cleanup** to include more cache categories, then confirm the proposed cleanup once. Open **Advanced cleanup** to preview, export, or choose categories individually.

Switch between English and Simplified Chinese using the top-right button. Regular scans run without administrator privileges. The executable is unsigned.

## Low disk space

ClearC opens **Space rescue** when C: has 5 GiB or less free. **Clean system files** opens elevated Windows Disk Cleanup, which estimates eligible update, Delivery Optimization and old installation files. When it closes, ClearC reports the observed change in free space. **Windows Storage** and **Find largest folders** help locate large applications, user data and individual files.

**Inspect system storage** measures the C: Recycle Bin, previous installations, Windows Update downloads, error reports, the Windows Installer cache, hibernation and paging files. The measured sizes describe disk usage. Windows calculates eligible reclaimable space separately. Partially readable directories show a skip count, and Advanced cleanup previews break out retention and skip reasons.

## Features

| Feature | What it does |
| --- | --- |
| Routine cleanup | Automatically processes aged user temporary files and browser caches. |
| Deep cleanup | Adds app, thumbnail, shader, and developer download caches. Review a single summary after scanning. |
| Advanced cleanup | Preview or export item lists. Old system temporary files, error reports, dumps, and archived system logs require explicit selection here. |
| Space analyzer | Rank C: folders by logical size, visualize their share, drill down, and find the 100 largest accessible files of at least 100 MiB. |
| Duplicates | In a selected C: folder, use SHA-256 to group same-size files of at least 1 MiB that have matching contents. Review or export the list. |
| Windows tools | Check or empty the C: Recycle Bin, open Windows Storage settings, Installed apps, Disk Cleanup, and DISM. |

The duplicate scan reads files and preserves every copy. Folder shares use scanned logical bytes. Compression, hard links and inaccessible files can affect how those totals correspond to actual disk use.

Choose **Clean up system files** in Windows Disk Cleanup for available options such as Windows Update Cleanup, Delivery Optimization, and previous installations. DISM requests elevation and operates on the running copy of Windows when it is installed on C:.

<details>
<summary>Cleanup scope and retention</summary>

| Direct cleanup scope | Minimum retention |
| --- | ---: |
| User temporary files and Chromium and Firefox web caches | 2 days |
| Graphics and shader caches, Explorer thumbnails, Discord, VS Code and other app caches | 2 days |
| Windows temporary files, Windows Error Reporting files, and crash dumps | 7 days |
| npm, pip, NuGet, and Yarn download caches | 7 days |
| Archived CBS servicing logs | 14 days |

Direct cleanup preserves directories and verifies file identity and path against the open Windows file handle before deletion. Files are retained if their creation or modification time is within the retention period. ClearC skips files with multiple hard links, reparse points, offline files, read-only and system files, and files that are locked, inaccessible, or unverifiable.

Browser history, sign-in data, passwords, cookies, the registry, documents, Downloads, Windows Installer, and the driver store are outside the direct cleanup scope. Browser rules cover web, code, and graphics caches in standard profiles. Custom user data outside C: or outside the current user's profile is skipped.

Each category retains up to 25,000 candidates per scan. Scan again after reaching the limit. Disk compression, concurrent writes, and files still held open can affect how much space is freed. ClearC has no telemetry or automatic updates.

</details>

## Build and test

Use .NET SDK 8 or later. From the repository root, run:

```powershell
dotnet build ClearC.csproj -c Release
```

The portable executable is `bin/Release/net48/ClearC.exe`. Run the tests on Windows with LocalAppData on C:.

```powershell
dotnet build tests/ClearC.Tests.csproj -c Release
.\tests\bin\Release\net48\ClearC.Tests.exe
```

The tests use an isolated directory under the current user's LocalAppData and cover automatic cleanup presets, space accounting, duplicate contents, links, locked files, changed files, and cancellation. [GitHub Actions](https://github.com/Philia093bhz/ClearC/actions/workflows/windows.yml) runs the same checks on Windows.

## Design references

Cleanup categories and individual rules draw on [C Cleaner Plus](https://github.com/Kiowx/c_cleaner_plus) and [BleachBit](https://www.bleachbit.org/features). Folder shares and drill-down draw on [WinDirStat](https://windirstat.net/), [SquirrelDisk](https://github.com/adileo/squirreldisk), and [Bytopsy](https://bytopsy.com/). Duplicate discovery draws on [Czkawka/Krokiet](https://github.com/qarmin/czkawka).

Microsoft documentation · [Disk Cleanup](https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr) · [Component store cleanup](https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder) · [.NET Framework versions](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server)

ClearC is released under the [MIT License](LICENSE).
