using ClearC;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class RemovalTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string link, string original, IntPtr reserved);

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }

    private static string OldFile(string directory, string name)
    {
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, "fixture");
        DateTime stamp = DateTime.UtcNow.AddDays(-10);
        File.SetCreationTimeUtc(path, stamp);
        File.SetLastWriteTimeUtc(path, stamp);
        return path;
    }

    private static void Run(string root)
    {
        string cache = Directory.CreateDirectory(Path.Combine(root, "Cache")).FullName;
        string outside = Directory.CreateDirectory(Path.Combine(root, "Outside")).FullName;
        string good = OldFile(cache, "clean.tmp");
        string changed = OldFile(cache, "changed.tmp");
        string locked = OldFile(cache, "locked.tmp");
        string untouched = OldFile(outside, "keep.tmp");
        string hardLink = Path.Combine(cache, "linked.tmp");
        if (!CreateHardLinkW(hardLink, untouched, IntPtr.Zero))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Cannot create test hard link.");
        string junction = Path.Combine(cache, "Junction");
        var settings = new ProcessStartInfo(Native.SystemExecutable("cmd.exe"), "/d /c mklink /j \"" + junction + "\" \"" + outside + "\"")
        {
            UseShellExecute = false, CreateNoWindow = true
        };
        using (var process = Process.Start(settings))
        {
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("Cannot create test junction.");
        }
        try
        {
            string fresh = Path.Combine(cache, "fresh.tmp");
            File.WriteAllText(fresh, "fresh");
            string readOnly = OldFile(cache, "readonly.tmp");
            File.SetAttributes(readOnly, FileAttributes.ReadOnly);
            try
            {
                var spec = new RuleRoot(cache, true, "", ".tmp");
                var rule = new Rule("test", "test", "", "", CleanupLevel.Quick, 2, new[] { spec, spec });
                var groups = ScanEngine.Scan(new[] { rule, rule }, CancellationToken.None, _ => { });
                Check(groups[0].Files.Count == 3 && groups[1].Files.Count == 0,
                    "scan excludes recent files, hard links, junctions and read-only files, and deduplicates overlapping rules");
                Check(groups[0].Recent > 0 && groups[0].Skips[ScanSkip.Protected] == 2
                    && groups[0].Skips[ScanSkip.Unavailable] > 0,
                    "scan explains retention, protected files, and a skipped junction");
                Check(File.Exists(good) && File.Exists(changed), "scan does not remove items");
                File.AppendAllText(changed, "updated after scan");
                string newFile = OldFile(cache, "after-scan.tmp");

                using (var cancellation = new CancellationTokenSource())
                {
                    cancellation.Cancel();
                    CleanupResult cancelled = ScanEngine.Clean(groups, cancellation.Token, _ => { });
                    Check(cancelled.Cancelled && cancelled.Deleted == 0 && File.Exists(good),
                        "a cancelled cleanup keeps the pending items");
                }

                using (var exclusive = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var result = ScanEngine.Clean(groups, CancellationToken.None, _ => { });
                    Check(result.Deleted == 1 && result.Blocked == 1 && result.Changed == 1,
                        "cleanup reports a deleted file, a locked file, and a changed file");
                }
                Check(!File.Exists(good) && File.Exists(changed) && File.Exists(locked) && File.Exists(fresh)
                    && File.Exists(readOnly) && File.Exists(untouched) && File.Exists(hardLink) && File.Exists(newFile),
                    "only the unchanged approved file is removed");
            }
            finally { File.SetAttributes(readOnly, FileAttributes.Normal); }
        }
        finally { Directory.Delete(junction); }
    }

    private static void RunAnalysis(string root)
    {
        var installedRules = Rules.Load();
        var quick = Rules.ForLevel(installedRules, CleanupLevel.Quick);
        var deep = Rules.ForLevel(installedRules, CleanupLevel.Deep);
        Check(quick.Length > 0 && quick.All(rule => rule.Level == CleanupLevel.Quick)
            && deep.Length > quick.Length && deep.All(rule => rule.Level != CleanupLevel.Review)
            && installedRules.Any(rule => rule.Level == CleanupLevel.Review),
            "automatic presets exclude manual-review categories");

        string analysis = Directory.CreateDirectory(Path.Combine(root, "Analysis")).FullName;
        string a = Directory.CreateDirectory(Path.Combine(analysis, "A")).FullName;
        string b = Directory.CreateDirectory(Path.Combine(analysis, "B")).FullName;
        var contents = new byte[1024 * 1024];
        File.WriteAllBytes(Path.Combine(a, "first.bin"), contents);
        File.WriteAllBytes(Path.Combine(b, "copy.bin"), contents);
        contents[contents.Length - 1] = 1;
        File.WriteAllBytes(Path.Combine(analysis, "different.bin"), contents);
        File.WriteAllText(Path.Combine(a, "tiny.txt"), "tiny");

        var space = ScanEngine.FindLarge(analysis, CancellationToken.None);
        Check(space.TotalBytes == contents.Length * 3L + 4 && space.RootBytes == contents.Length
            && space.Folders.Count == 2 && space.Folders[0].Path == a && space.Files.Count == 0,
            "space analysis accounts for nested and direct files");
        Check(SpaceRescue.IsLow(2UL * 1024 * 1024 * 1024) && !SpaceRescue.IsLow(6UL * 1024 * 1024 * 1024),
            "low-space view triggers at the expected free-space threshold");
        var audit = SpaceRescue.Measure(RescueTarget.Installer, analysis, true, CancellationToken.None);
        var rootFile = SpaceRescue.Measure(RescueTarget.Paging, Path.Combine(analysis, "different.bin"), false, CancellationToken.None);
        var missing = SpaceRescue.Measure(RescueTarget.PreviousWindows, Path.Combine(root, "missing"), true, CancellationToken.None);
        var outside = SpaceRescue.Measure(RescueTarget.PreviousWindows, @"D:\Windows.old", true, CancellationToken.None);
        Check(audit.State == RescueState.Measured && audit.Bytes == space.TotalBytes
            && rootFile.State == RescueState.Measured && rootFile.Bytes == contents.Length
            && missing.State == RescueState.Missing && outside.State == RescueState.Unknown,
            "rescue distinguishes measured files, directories, missing targets and paths outside C:");
        var duplicates = ScanEngine.FindDuplicates(analysis, CancellationToken.None, (_, __) => { });
        Check(duplicates.Groups.Count == 1 && duplicates.Groups[0].Paths.Count == 2
            && duplicates.Groups[0].ExtraBytes == contents.Length
            && !duplicates.Groups[0].Paths.Any(file => file.EndsWith("different.bin", StringComparison.Ordinal)),
            "duplicate scan compares contents and excludes same-size files with different bytes");
        Check(File.Exists(Path.Combine(a, "first.bin")) && File.Exists(Path.Combine(b, "copy.bin")),
            "duplicate scan preserves both copies");
    }

    private static int Main()
    {
        string local = Native.KnownFolder(Native.LocalAppData);
        if (!Native.OnDrive(local))
        {
            Console.Error.WriteLine("This fixture requires LocalAppData on C:.");
            return 1;
        }
        string root = Path.Combine(local, "ClearC-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Check(Marshal.SizeOf(typeof(Native.RecycleInfo)) == 20, "Recycle Bin ABI layout");
            Check(Marshal.SizeOf(typeof(Native.FileStamp)) == 52, "file identity ABI layout");
            string canonical = Native.CanonicalDirectory(root, new StringBuilder(32768));
            Check(canonical != null, "fixture resolves to a real directory on C:");
            Check(Native.CanonicalDirectory(Native.Drive, new StringBuilder(32768)) == Native.Drive,
                "C: root resolves for full-drive analysis");
            Run(canonical);
            RunAnalysis(canonical);
            return 0;
        }
        finally { Directory.Delete(root, true); }
    }
}
