using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading;

namespace ClearC
{
    internal sealed class FileCandidate
    {
        internal readonly string Path;
        internal readonly Native.FileStamp Stamp;
        internal FileCandidate(string path, Native.FileStamp stamp) { Path = path; Stamp = stamp; }
    }

    internal sealed class ScanGroup
    {
        internal readonly Rule Rule;
        internal readonly List<FileCandidate> Files = new List<FileCandidate>();
        internal long Bytes;
        internal int Skipped;
        internal bool Limited;
        internal ScanGroup(Rule rule) { Rule = rule; }
    }

    internal sealed class CleanupResult
    {
        internal long Bytes;
        internal int Deleted, Blocked, Changed;
        internal bool Cancelled;
        internal readonly List<KeyValuePair<string, Native.Removal>> Issues = new List<KeyValuePair<string, Native.Removal>>();
    }

    internal sealed class LargeFile
    {
        internal readonly string Path;
        internal readonly long Size;
        internal LargeFile(string path, long size) { Path = path; Size = size; }
    }

    internal sealed class LargeResult
    {
        internal readonly List<LargeFile> Files = new List<LargeFile>();
        internal int Skipped;
    }

    internal static class ScanEngine
    {
        internal const int FileLimit = 25000, LargeLimit = 100;
        internal const long LargeMinimum = 100L * 1024 * 1024;
        private const int DepthLimit = 96;

        internal static bool IsFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException
                || error is ArgumentException || error is NotSupportedException;
        }

        // Enumeration failures apply to the current directory only. Continue with its siblings.
        private static bool Walk(string directory, bool recursive, int depth, Func<string, bool> visit,
            Action skip, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (depth > DepthLimit || !Native.IsRealDirectory(directory))
                {
                    skip();
                    return true;
                }

                foreach (string path in Directory.EnumerateFileSystemEntries(directory))
                {
                    token.ThrowIfCancellationRequested();
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(path); }
                    catch (Exception error) when (IsFileError(error)) { skip(); continue; }

                    if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    {
                        skip();
                        continue;
                    }
                    if ((attributes & FileAttributes.Directory) == 0)
                    {
                        if (!visit(path)) return false;
                    }
                    else if (recursive && !Walk(path, true, depth + 1, visit, skip, token))
                    {
                        return false;
                    }
                }
            }
            catch (Exception error) when (IsFileError(error)) { skip(); }
            return true;
        }

        internal static ScanGroup[] Scan(Rule[] rules, CancellationToken token, Action<Rule> progress)
        {
            var result = new List<ScanGroup>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pathBuffer = new StringBuilder(32768);
            var now = DateTime.UtcNow;
            foreach (Rule rule in rules)
            {
                token.ThrowIfCancellationRequested();
                progress(rule);
                var group = new ScanGroup(rule);
                result.Add(group);
                var cutoff = now.AddDays(-rule.Days);
                long cutoffStamp = cutoff.ToFileTimeUtc();

                foreach (RuleRoot root in rule.Roots)
                {
                    token.ThrowIfCancellationRequested();
                    string canonical;
                    try { canonical = Native.CanonicalDirectory(root.Path, pathBuffer); }
                    catch (DirectoryNotFoundException) { continue; }
                    catch (FileNotFoundException) { continue; }
                    catch (Exception error) when (IsFileError(error)) { group.Skipped++; continue; }
                    if (canonical == null) { group.Skipped++; continue; }

                    if (!Walk(canonical, root.Recursive, 0, path =>
                    {
                        if (!root.Matches(path) || seen.Contains(path)) return true;
                        try
                        {
                            var quick = new FileInfo(path);
                            if (quick.LastWriteTimeUtc > cutoff || quick.CreationTimeUtc > cutoff) return true;
                            Native.FileStamp stamp;
                            if (!Native.Inspect(path, pathBuffer, out stamp)) { group.Skipped++; return true; }
                            if (stamp.Written > cutoffStamp || stamp.Created > cutoffStamp) return true;
                            if (group.Files.Count == FileLimit)
                            {
                                group.Limited = true;
                                return false;
                            }
                            seen.Add(path);
                            group.Files.Add(new FileCandidate(path, stamp));
                            group.Bytes += stamp.Size;
                        }
                        catch (Exception error) when (IsFileError(error)) { group.Skipped++; }
                        return true;
                    }, () => group.Skipped++, token)) break;
                }
            }
            return result.ToArray();
        }

        internal static CleanupResult Clean(ScanGroup[] selection, CancellationToken token, Action<int> progress)
        {
            var result = new CleanupResult();
            var buffer = new StringBuilder(32768);
            int processed = 0;
            foreach (FileCandidate candidate in selection.SelectMany(group => group.Files))
            {
                if (token.IsCancellationRequested)
                {
                    result.Cancelled = true;
                    break;
                }

                Native.Removal removal;
                try { removal = Native.Remove(candidate, buffer); }
                catch (Exception error) when (IsFileError(error)) { removal = Native.Removal.Blocked; }
                if (removal == Native.Removal.Deleted)
                {
                    result.Deleted++;
                    result.Bytes += candidate.Stamp.Size;
                }
                else
                {
                    if (removal == Native.Removal.Changed) result.Changed++;
                    else result.Blocked++;
                    if (result.Issues.Count < 1000)
                        result.Issues.Add(new KeyValuePair<string, Native.Removal>(candidate.Path, removal));
                }

                if (++processed % 128 == 0) progress(processed);
            }
            return result;
        }

        internal static LargeResult FindLarge(CancellationToken token)
        {
            var result = new LargeResult();
            var largest = new SortedSet<LargeFile>(Comparer<LargeFile>.Create((a, b) =>
            {
                int size = a.Size.CompareTo(b.Size);
                return size != 0 ? size : StringComparer.Ordinal.Compare(a.Path, b.Path);
            }));
            Walk(Native.Drive, true, 0, path =>
            {
                try
                {
                    long size = new FileInfo(path).Length;
                    if (size >= LargeMinimum && (largest.Count < LargeLimit || size >= largest.Min.Size))
                    {
                        largest.Add(new LargeFile(path, size));
                        if (largest.Count > LargeLimit) largest.Remove(largest.Min);
                    }
                }
                catch (Exception error) when (IsFileError(error)) { result.Skipped++; }
                return true;
            }, () => result.Skipped++, token);
            result.Files.AddRange(largest.Reverse());
            return result;
        }
    }
}
