using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace ClearC
{
    internal enum RescueTarget { RecycleBin, PreviousWindows, UpdateDownloads, ErrorReports, Installer, Hibernation, Paging, Swap }
    internal enum RescueState { Measured, Partial, Missing, Unknown }

    internal sealed class RescueItem
    {
        internal readonly RescueTarget Target;
        internal readonly string Path;
        internal readonly long Bytes;
        internal readonly int Skips;
        internal readonly RescueState State;

        internal RescueItem(RescueTarget target, string path, RescueState state, long bytes = 0, int skips = 0)
        {
            Target = target;
            Path = path;
            State = state;
            Bytes = bytes;
            Skips = skips;
        }
    }

    internal static class SpaceRescue
    {
        internal static bool IsLow(ulong free) { return free <= 5UL * 1024 * 1024 * 1024; }

        internal static RescueItem[] Inspect(CancellationToken token, Action<RescueTarget> progress)
        {
            var items = new List<RescueItem>();
            token.ThrowIfCancellationRequested();
            progress(RescueTarget.RecycleBin);
            Native.RecycleInfo recycle;
            items.Add(Native.Recycle(out recycle)
                ? new RescueItem(RescueTarget.RecycleBin, null, RescueState.Measured, recycle.Bytes)
                : new RescueItem(RescueTarget.RecycleBin, null, RescueState.Unknown));

            foreach (var entry in new[] {
                new KeyValuePair<RescueTarget, string>(RescueTarget.Hibernation, "hiberfil.sys"),
                new KeyValuePair<RescueTarget, string>(RescueTarget.Paging, "pagefile.sys"),
                new KeyValuePair<RescueTarget, string>(RescueTarget.Swap, "swapfile.sys") })
            {
                token.ThrowIfCancellationRequested();
                progress(entry.Key);
                items.Add(Measure(entry.Key, Path.Combine(Native.Drive, entry.Value), false, token));
            }

            string windows = Native.WindowsDirectory();
            string programData = Native.KnownFolder(Native.ProgramData);
            foreach (var entry in new[] {
                new KeyValuePair<RescueTarget, string>(RescueTarget.PreviousWindows, @"C:\Windows.old"),
                new KeyValuePair<RescueTarget, string>(RescueTarget.UpdateDownloads, Rules.Combine(windows, @"SoftwareDistribution\Download")),
                new KeyValuePair<RescueTarget, string>(RescueTarget.ErrorReports, Rules.Combine(programData, @"Microsoft\Windows\WER")),
                new KeyValuePair<RescueTarget, string>(RescueTarget.Installer, Rules.Combine(windows, "Installer")) })
            {
                token.ThrowIfCancellationRequested();
                progress(entry.Key);
                if (entry.Value != null) items.Add(Measure(entry.Key, entry.Value, true, token));
            }
            return items.ToArray();
        }

        internal static RescueItem Measure(RescueTarget target, string path, bool directory, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Native.OnDrive(path)) return new RescueItem(target, path, RescueState.Unknown);
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & Native.Unavailable) != 0 || ((attributes & FileAttributes.Directory) != 0) != directory)
                    return new RescueItem(target, path, RescueState.Unknown);

                if (!directory) return new RescueItem(target, path, RescueState.Measured, new FileInfo(path).Length);
                LargeResult estimate = ScanEngine.FindLarge(path, token);
                return new RescueItem(target, path, estimate.Skipped == 0 ? RescueState.Measured : RescueState.Partial,
                    estimate.TotalBytes, estimate.Skipped);
            }
            catch (Exception error) when (error is FileNotFoundException || error is DirectoryNotFoundException)
            {
                return new RescueItem(target, path, RescueState.Missing);
            }
            catch (Exception error) when (ScanEngine.IsFileError(error))
            {
                return new RescueItem(target, path, RescueState.Unknown);
            }
        }
    }
}
