using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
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
        internal readonly Dictionary<ScanSkip, int> Skips = new Dictionary<ScanSkip, int>();
        internal int Skipped { get { return Skips.Values.Sum(); } }
        internal int Recent;
        internal bool Limited;
        internal void Skip(ScanSkip reason)
        {
            int count;
            Skips.TryGetValue(reason, out count);
            Skips[reason] = count + 1;
        }
        internal ScanGroup(Rule rule) { Rule = rule; }
    }

    internal sealed class CleanupCategoryResult
    {
        internal readonly Rule Rule;
        internal readonly int ScanSkips;
        internal readonly bool Limited;
        internal int Deleted, Skipped;
        internal long Bytes;
        internal CleanupCategoryResult(ScanGroup scan)
        {
            Rule = scan.Rule;
            ScanSkips = scan.Skipped;
            Limited = scan.Limited;
        }
    }

    internal sealed class CleanupResult
    {
        internal long Bytes;
        internal int Deleted, Blocked, Changed;
        internal bool Cancelled;
        internal readonly List<CleanupCategoryResult> Categories = new List<CleanupCategoryResult>();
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
        internal readonly List<LargeFile> Folders = new List<LargeFile>();
        internal string Root;
        internal long TotalBytes, RootBytes;
        internal int Skipped;
    }

    internal sealed class DuplicateGroup
    {
        internal readonly long Size;
        internal readonly List<string> Paths;
        internal DuplicateGroup(long size, List<string> paths) { Size = size; Paths = paths; }
        internal long ExtraBytes { get { return Size * (Paths.Count - 1); } }
    }

    internal sealed class DuplicateResult
    {
        internal readonly List<DuplicateGroup> Groups = new List<DuplicateGroup>();
        internal string Root;
        internal int Skipped;
        internal bool Limited;
    }

    internal enum ScanSkip { Access, Unavailable, Protected, Unverified }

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
            Action<ScanSkip> skip, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (depth > DepthLimit || !Native.IsRealDirectory(directory))
                {
                    skip(ScanSkip.Unavailable);
                    return true;
                }

                foreach (string path in Directory.EnumerateFileSystemEntries(directory))
                {
                    token.ThrowIfCancellationRequested();
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(path); }
                    catch (Exception error) when (IsFileError(error)) { skip(ScanError(error)); continue; }

                    if ((attributes & Native.Unavailable) != 0)
                    {
                        skip(ScanSkip.Unavailable);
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
            catch (Exception error) when (IsFileError(error)) { skip(ScanError(error)); }
            return true;
        }

        private static ScanSkip ScanError(Exception error)
        {
            return error is UnauthorizedAccessException || error is SecurityException
                ? ScanSkip.Access : ScanSkip.Unverified;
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
                    catch (Exception error) when (IsFileError(error)) { group.Skip(ScanError(error)); continue; }
                    if (canonical == null) { group.Skip(ScanSkip.Unverified); continue; }

                    if (!Walk(canonical, root.Recursive, 0, path =>
                    {
                        if (!root.Matches(path) || seen.Contains(path)) return true;
                        try
                        {
                            var quick = new FileInfo(path);
                            if (quick.LastWriteTimeUtc > cutoff || quick.CreationTimeUtc > cutoff) { group.Recent++; return true; }
                            Native.FileStamp stamp;
                            ScanSkip? reason = Native.Inspect(path, pathBuffer, out stamp);
                            if (reason.HasValue) { group.Skip(reason.Value); return true; }
                            if (stamp.Written > cutoffStamp || stamp.Created > cutoffStamp) { group.Recent++; return true; }
                            if (group.Files.Count == FileLimit)
                            {
                                group.Limited = true;
                                return false;
                            }
                            seen.Add(path);
                            group.Files.Add(new FileCandidate(path, stamp));
                            group.Bytes += stamp.Size;
                        }
                        catch (Exception error) when (IsFileError(error)) { group.Skip(ScanError(error)); }
                        return true;
                    }, group.Skip, token)) break;
                }
            }
            return result.ToArray();
        }

        internal static CleanupResult Clean(ScanGroup[] selection, CancellationToken token, Action<int> progress)
        {
            var result = new CleanupResult();
            var buffer = new StringBuilder(32768);
            int processed = 0;
            foreach (ScanGroup group in selection)
            {
                var category = new CleanupCategoryResult(group);
                result.Categories.Add(category);
                foreach (FileCandidate candidate in group.Files)
                {
                    if (token.IsCancellationRequested)
                    {
                        result.Cancelled = true;
                        return result;
                    }

                    Native.Removal removal;
                    try { removal = Native.Remove(candidate, buffer); }
                    catch (Exception error) when (IsFileError(error)) { removal = Native.Removal.Blocked; }
                    if (removal == Native.Removal.Deleted)
                    {
                        result.Deleted++;
                        result.Bytes += candidate.Stamp.Size;
                        category.Deleted++;
                        category.Bytes += candidate.Stamp.Size;
                    }
                    else
                    {
                        category.Skipped++;
                        if (removal == Native.Removal.Changed) result.Changed++;
                        else result.Blocked++;
                        if (result.Issues.Count < 1000)
                            result.Issues.Add(new KeyValuePair<string, Native.Removal>(candidate.Path, removal));
                    }
                    if (++processed % 128 == 0) progress(processed);
                }
            }
            return result;
        }

        private static string AnalysisRoot(string path, StringBuilder buffer)
        {
            if (!Native.OnDrive(path)) throw new IOException("Select a directory on C:.");
            string normalized = Path.GetFullPath(path);
            if (normalized.Length > Native.Drive.Length) normalized = normalized.TrimEnd('\\');
            string resolved = Native.CanonicalDirectory(normalized, buffer);
            if (resolved == null) throw new IOException("The selected folder could not be verified.");
            return resolved;
        }

        internal static LargeResult FindLarge(string path, CancellationToken token)
        {
            var result = new LargeResult { Root = AnalysisRoot(path, new StringBuilder(32768)) };
            var buckets = new Dictionary<string, long>(StringComparer.Ordinal);
            string prefix = result.Root.TrimEnd('\\') + "\\";
            var largest = new SortedSet<LargeFile>(Comparer<LargeFile>.Create((a, b) =>
            {
                int size = a.Size.CompareTo(b.Size);
                return size != 0 ? size : StringComparer.Ordinal.Compare(a.Path, b.Path);
            }));
            Walk(result.Root, true, 0, file =>
            {
                try
                {
                    long size = new FileInfo(file).Length;
                    result.TotalBytes += size;
                    int split = file.IndexOf('\\', prefix.Length);
                    if (split < 0) result.RootBytes += size;
                    else
                    {
                        string folder = file.Substring(0, split);
                        long subtotal;
                        buckets.TryGetValue(folder, out subtotal);
                        buckets[folder] = subtotal + size;
                    }
                    if (size >= LargeMinimum && (largest.Count < LargeLimit || size >= largest.Min.Size))
                    {
                        largest.Add(new LargeFile(file, size));
                        if (largest.Count > LargeLimit) largest.Remove(largest.Min);
                    }
                }
                catch (Exception error) when (IsFileError(error)) { result.Skipped++; }
                return true;
            }, _ => result.Skipped++, token);
            result.Files.AddRange(largest.Reverse());
            result.Folders.AddRange(buckets.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal)
                .Take(LargeLimit).Select(entry => new LargeFile(entry.Key, entry.Value)));
            return result;
        }

        internal const int DuplicateLimit = 100000;
        internal const long DuplicateMinimum = 1024L * 1024;

        internal static DuplicateResult FindDuplicates(string path, CancellationToken token, Action<int, int> progress)
        {
            var buffer = new StringBuilder(32768);
            var result = new DuplicateResult { Root = AnalysisRoot(path, buffer) };
            var bySize = new Dictionary<long, List<string>>();
            int visited = 0;
            Walk(result.Root, true, 0, file =>
            {
                try
                {
                    long size = new FileInfo(file).Length;
                    if (size < DuplicateMinimum) return true;
                    if (visited == DuplicateLimit)
                    {
                        result.Limited = true;
                        return false;
                    }
                    visited++;
                    List<string> candidates;
                    if (!bySize.TryGetValue(size, out candidates))
                        bySize[size] = candidates = new List<string>();
                    candidates.Add(file);
                }
                catch (Exception error) when (IsFileError(error)) { result.Skipped++; }
                return true;
            }, _ => result.Skipped++, token);

            int total = bySize.Values.Where(files => files.Count > 1).Sum(files => files.Count), done = 0;
            var bytes = new byte[128 * 1024];
            foreach (var bucket in bySize.Where(pair => pair.Value.Count > 1))
            {
                var matches = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (string file in bucket.Value)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using (var stream = Native.OpenForComparison(file, bucket.Key, buffer))
                        {
                            if (stream == null) { result.Skipped++; continue; }
                            using (var sha = SHA256.Create())
                            {
                                int read;
                                while ((read = stream.Read(bytes, 0, bytes.Length)) > 0)
                                {
                                    token.ThrowIfCancellationRequested();
                                    sha.TransformBlock(bytes, 0, read, bytes, 0);
                                }
                                sha.TransformFinalBlock(bytes, 0, 0);
                                string key = Convert.ToBase64String(sha.Hash);
                                List<string> copies;
                                if (!matches.TryGetValue(key, out copies)) matches[key] = copies = new List<string>();
                                copies.Add(file);
                            }
                        }
                    }
                    catch (Exception error) when (IsFileError(error)) { result.Skipped++; }
                    finally { if (++done % 20 == 0 || done == total) progress(done, total); }
                }
                result.Groups.AddRange(matches.Values.Where(copies => copies.Count > 1)
                    .Select(copies => new DuplicateGroup(bucket.Key, copies)));
            }
            result.Groups.Sort((left, right) => right.ExtraBytes.CompareTo(left.ExtraBytes));
            return result;
        }
    }
}
