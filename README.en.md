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

1. Download the portable ZIP from the [release page](https://github.com/Philia093bhz/ClearC/releases/latest), extract it, and run `ClearC.exe`. ClearC targets Windows 10/11 with .NET Framework 4.8 or 4.8.1. Regular scans run without administrator privileges.
2. Click **Scan C:**. Select a category and click **Preview files** to see paths, sizes, and skip counts or export the list. Aged user temporary files and browser caches are selected by default.
3. Check the categories you want and click **Clean selected**. Confirm to permanently remove candidates that pass verification. ClearC reports logical file sizes and the observed change in C: free space separately. Stopping cleanup leaves files already deleted in that state.

Use the top-right button to switch between Simplified Chinese and English. The v1.0.0 portable ZIP is about 56 KiB. The executable is unsigned.

## Features

| Feature | What it does |
| --- | --- |
| Cleanup | Preview and remove temporary files, browser and app caches, thumbnails, shader caches, crash dumps, archived logs, and developer download caches. |
| Large files | List the 100 largest accessible files on C: that are at least 100 MiB. Open their containing folders or export the list. |
| Windows tools | Check or empty the C: Recycle Bin, open Windows Storage settings, Installed apps, and Disk Cleanup, or use DISM to analyze and clean the component store. |

Choose **Clean up system files** in Windows Disk Cleanup for available options such as Windows Update Cleanup, Delivery Optimization, and previous Windows installations. DISM requests elevation and operates on the running copy of Windows when it is installed on C:.

<details>
<summary>Cleanup scope and retention</summary>

| Direct cleanup scope | Minimum retention |
| --- | ---: |
| User temporary files and Chromium and Firefox web caches | 2 days |
| Graphics and shader caches, Explorer thumbnails, Discord and VS Code caches | 2 days |
| Windows temporary files, Windows Error Reporting files, and crash dumps | 7 days |
| npm, pip, and NuGet download caches | 7 days |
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

The tests use an isolated directory under the current user's LocalAppData and cover scanning, overlapping rules, links, locked files, changed files, and cancellation. [GitHub Actions](https://github.com/Philia093bhz/ClearC/actions/workflows/windows.yml) runs the same checks on Windows.

Microsoft documentation · [Disk Cleanup](https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr) · [Component store cleanup](https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder) · [.NET Framework versions](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server)

ClearC is released under the [MIT License](LICENSE).
