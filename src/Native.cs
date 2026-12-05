using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ClearC
{
    internal static class Native
    {
        internal const string Drive = @"C:\";
        private const uint ListDirectory = 1, ReadAttributes = 0x80, DeleteAccess = 0x10000;
        private const uint ShareRead = 1, ShareAll = 7, OpenExisting = 3;
        private const uint OpenReparse = 0x00200000, BackupSemantics = 0x02000000;
        private const uint FileDispositionInfo = 4;
        // Avoid hydrating placeholders during disk analysis or hashing.
        internal const FileAttributes Unavailable = FileAttributes.ReparsePoint | FileAttributes.Offline
            | (FileAttributes)0x00040000 | (FileAttributes)0x00400000;
        private const FileAttributes Protected = Unavailable | FileAttributes.Directory | FileAttributes.ReadOnly
            | FileAttributes.System | FileAttributes.Device;

        [StructLayout(LayoutKind.Sequential)]
        internal struct FileStamp
        {
            internal uint Attributes;
            internal long Created { get { return Join(CreateHigh, CreateLow); } }
            internal long Written { get { return Join(WriteHigh, WriteLow); } }
            internal long Size { get { return Join(SizeHigh, SizeLow); } }
            private uint CreateLow, CreateHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
            private uint Volume, SizeHigh, SizeLow;
            internal uint Links;
            private uint IndexHigh, IndexLow;

            private static long Join(uint high, uint low) { return ((long)high << 32) | low; }

            internal bool SameFile(FileStamp other)
            {
                return Volume == other.Volume && IndexHigh == other.IndexHigh && IndexLow == other.IndexLow
                    && Created == other.Created && Written == other.Written && Size == other.Size;
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        internal struct RecycleInfo
        {
            internal uint Size;
            internal long Bytes, Count;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileStamp stamp);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder target, uint size, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        // FILE_DISPOSITION_INFO contains one Win32 BOOLEAN, which is a single byte.
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle, uint kind, ref byte delete, uint length);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint GetSystemWindowsDirectoryW(StringBuilder target, uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpaceExW(string path, out ulong available, out ulong total, out ulong free);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHQueryRecycleBinW(string root, ref RecycleInfo result);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHEmptyRecycleBinW(IntPtr owner, string root, uint flags);

        internal static readonly Guid LocalAppData = new Guid("F1B32785-6FBA-4FCF-9D55-7B8E7F157091");
        internal static readonly Guid RoamingAppData = new Guid("3EB685DB-65F9-4CF6-A03A-E3EF65729F3D");
        internal static readonly Guid ProgramData = new Guid("62AB5D82-FDC1-4DC3-A9DD-070D1D495D97");
        internal static readonly Guid Profile = new Guid("5E6C858F-0E22-4760-9AFE-EA3317B67173");

        internal static string KnownFolder(Guid folder)
        {
            IntPtr path;
            int result = SHGetKnownFolderPath(ref folder, 0, IntPtr.Zero, out path);
            try { return result == 0 ? Marshal.PtrToStringUni(path) : null; }
            finally { if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
        }

        internal static string WindowsDirectory()
        {
            var result = new StringBuilder(32768);
            uint length = GetSystemWindowsDirectoryW(result, (uint)result.Capacity);
            return length > 0 && length < result.Capacity ? result.ToString() : null;
        }

        internal static string SystemExecutable(string name)
        {
            string windows = WindowsDirectory();
            if (windows == null) throw new IOException("Windows directory is unavailable.");
            string folder = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32";
            return Path.Combine(windows, folder, name);
        }

        internal static bool Space(out ulong total, out ulong free)
        {
            ulong available;
            return GetDiskFreeSpaceExW(Drive, out available, out total, out free);
        }

        internal static bool Recycle(out RecycleInfo info)
        {
            info = new RecycleInfo();
            info.Size = (uint)Marshal.SizeOf(typeof(RecycleInfo));
            return SHQueryRecycleBinW(Drive, ref info) == 0;
        }

        internal static int EmptyRecycle(IntPtr owner)
        {
            return SHEmptyRecycleBinW(owner, Drive, 0x4); // Preserve the Shell confirmation and progress UI.
        }

        internal static bool OnDrive(string path)
        {
            return path != null && path.StartsWith(Drive, StringComparison.OrdinalIgnoreCase)
                && path.IndexOf(':', 2) < 0 && path.IndexOf('/') < 0;
        }

        internal static bool IsRealDirectory(string path)
        {
            var attributes = File.GetAttributes(path);
            return (attributes & (FileAttributes.Directory | Unavailable)) == FileAttributes.Directory;
        }

        private static bool ExactPath(SafeFileHandle handle, string path, StringBuilder buffer)
        {
            buffer.Length = 0;
            uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            return length > 0 && length < buffer.Capacity
                && string.Equals(buffer.ToString(), @"\\?\" + path, StringComparison.Ordinal);
        }

        internal static string CanonicalDirectory(string path, StringBuilder buffer)
        {
            if (!OnDrive(path)) return null;
            for (string dir = path; dir != null; dir = Path.GetDirectoryName(dir))
            {
                if (!IsRealDirectory(dir)) return null;
                if (dir.Length <= Drive.Length) break;
            }
            using (var handle = CreateFileW(@"\\?\" + path, ReadAttributes, ShareAll, IntPtr.Zero,
                OpenExisting, OpenReparse | BackupSemantics, IntPtr.Zero))
            {
                FileStamp info;
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out info)
                    || ((FileAttributes)info.Attributes & (FileAttributes.Directory | Unavailable)) != FileAttributes.Directory)
                    return null;
                buffer.Length = 0;
                uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0 || length >= buffer.Capacity) return null;
                string resolved = buffer.ToString();
                return string.Equals(resolved, @"\\?\" + path, StringComparison.OrdinalIgnoreCase)
                    ? resolved.Substring(4) : null;
            }
        }

        internal static ScanSkip? Inspect(string path, StringBuilder buffer, out FileStamp stamp)
        {
            stamp = new FileStamp();
            if (!OnDrive(path)) return ScanSkip.Unverified;
            using (var handle = CreateFileW(@"\\?\" + path, ReadAttributes, ShareAll, IntPtr.Zero,
                OpenExisting, OpenReparse, IntPtr.Zero))
            {
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out stamp))
                {
                    int error = Marshal.GetLastWin32Error();
                    return error == 5 || error == 32 || error == 33 ? ScanSkip.Access : ScanSkip.Unverified;
                }
                if (((FileAttributes)stamp.Attributes & Unavailable) != 0) return ScanSkip.Unavailable;
                if (((FileAttributes)stamp.Attributes & Protected) != 0 || stamp.Links != 1) return ScanSkip.Protected;
                return ExactPath(handle, path, buffer) ? (ScanSkip?)null : ScanSkip.Unverified;
            }
        }

        internal static FileStream OpenForComparison(string path, long expectedSize, StringBuilder buffer)
        {
            if (!OnDrive(path)) return null;
            // Metadata preflight avoids opening online-only file content on normal paths.
            if ((File.GetAttributes(path) & Unavailable) != 0) return null;
            const uint GenericRead = 0x80000000;
            var handle = CreateFileW(@"\\?\" + path, GenericRead, ShareRead, IntPtr.Zero, OpenExisting, OpenReparse, IntPtr.Zero);
            try
            {
                FileStamp stamp;
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out stamp)
                    || stamp.Size != expectedSize || stamp.Links != 1
                    || ((FileAttributes)stamp.Attributes & (Unavailable | FileAttributes.Directory | FileAttributes.Device)) != 0
                    || !ExactPath(handle, path, buffer)) return null;
                var stream = new FileStream(handle, FileAccess.Read, 128 * 1024);
                handle = null; // The stream now owns the handle.
                return stream;
            }
            finally { if (handle != null) handle.Dispose(); }
        }

        internal enum Removal { Deleted, Blocked, Changed }

        internal static Removal Remove(FileCandidate candidate, StringBuilder buffer)
        {
            string path = candidate.Path;
            if (!OnDrive(path)) return Removal.Changed;
            // Hold the complete directory chain open without write/delete sharing until the file is marked.
            var dirs = new Stack<string>();
            for (string parent = Path.GetDirectoryName(path); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                if (parent.Length > Drive.Length) dirs.Push(parent);
            var pins = new List<SafeFileHandle>(dirs.Count);
            try
            {
                foreach (string dir in dirs)
                {
                    var pin = CreateFileW(@"\\?\" + dir, ListDirectory | ReadAttributes, ShareRead, IntPtr.Zero,
                        OpenExisting, OpenReparse | BackupSemantics, IntPtr.Zero);
                    pins.Add(pin);
                    FileStamp info;
                    if (pin.IsInvalid || !GetFileInformationByHandle(pin, out info)) return Removal.Blocked;
                    if (((FileAttributes)info.Attributes & (FileAttributes.Directory | Unavailable)) != FileAttributes.Directory
                        || !ExactPath(pin, dir, buffer)) return Removal.Changed;
                }

                using (var file = CreateFileW(@"\\?\" + path, ReadAttributes | DeleteAccess, ShareRead,
                    IntPtr.Zero, OpenExisting, OpenReparse, IntPtr.Zero))
                {
                    FileStamp actual;
                    if (file.IsInvalid || !GetFileInformationByHandle(file, out actual)) return Removal.Blocked;
                    if (!candidate.Stamp.SameFile(actual) || actual.Links != 1
                        || ((FileAttributes)actual.Attributes & Protected) != 0
                        || !ExactPath(file, path, buffer)) return Removal.Changed;

                    byte delete = 1;
                    return SetFileInformationByHandle(file, FileDispositionInfo, ref delete, 1)
                        ? Removal.Deleted : Removal.Blocked;
                }
            }
            finally
            {
                for (int i = pins.Count - 1; i >= 0; i--) pins[i].Dispose();
            }
        }
    }
}
