using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ClearC
{
    internal sealed class RuleRoot
    {
        internal readonly string Path;
        internal readonly bool Recursive;
        internal readonly string Prefix, Extension;

        internal RuleRoot(string path, bool recursive = true, string prefix = "", string extension = "")
        {
            Path = path;
            Recursive = recursive;
            Prefix = prefix;
            Extension = extension;
        }

        internal bool Matches(string file)
        {
            string name = System.IO.Path.GetFileName(file);
            if (Prefix == Extension && Prefix.Length != 0)
                return string.Equals(name, Prefix, StringComparison.OrdinalIgnoreCase);
            return name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal enum CleanupLevel { Quick, Deep, Review }

    internal sealed class Rule
    {
        internal readonly string Zh, En, ZhDetails, EnDetails;
        internal readonly CleanupLevel Level;
        internal readonly int Days;
        internal readonly RuleRoot[] Roots;

        internal Rule(string zh, string en, string zhDetails, string enDetails, CleanupLevel level,
            int days, IEnumerable<RuleRoot> roots)
        {
            Zh = zh;
            En = en;
            ZhDetails = zhDetails;
            EnDetails = enDetails;
            Level = level;
            Days = days;
            Roots = roots.Where(root => root != null).ToArray();
        }
    }

    internal static class Rules
    {
        internal static Rule[] ForLevel(Rule[] rules, CleanupLevel level)
        {
            return rules.Where(rule => rule.Level <= level).ToArray();
        }

        internal static string Combine(string root, string relative)
        {
            return Native.OnDrive(root) && root.Length > Native.Drive.Length ? Path.Combine(root, relative) : null;
        }

        private static RuleRoot At(string root, string relative, bool recursive = true,
            string prefix = "", string extension = "")
        {
            string path = Combine(root, relative);
            return path == null ? null : new RuleRoot(path, recursive, prefix, extension);
        }

        private static IEnumerable<RuleRoot> Children(string directory, Func<string, bool> include,
            params string[] leaves)
        {
            if (directory == null || !Directory.Exists(directory)) yield break;
            string[] profiles;
            try
            {
                if (!Native.IsRealDirectory(directory)) yield break;
                profiles = Directory.GetDirectories(directory);
            }
            catch (Exception error) when (ScanEngine.IsFileError(error)) { yield break; }
            foreach (string profile in profiles)
            {
                if (!include(Path.GetFileName(profile))) continue;
                foreach (string leaf in leaves) yield return At(profile, leaf);
            }
        }

        private static string ProfileFolder(Guid folder, string profile)
        {
            string path = Native.KnownFolder(folder);
            if (!Native.OnDrive(profile) || profile.Length <= Native.Drive.Length || !Native.OnDrive(path))
                return null;
            return path.StartsWith(profile.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        internal static Rule[] Load()
        {
            string profile = Native.KnownFolder(Native.Profile);
            string local = ProfileFolder(Native.LocalAppData, profile);
            string roaming = ProfileFolder(Native.RoamingAppData, profile);
            string programData = Native.KnownFolder(Native.ProgramData);
            string windows = Native.WindowsDirectory();
            var chromium = new List<RuleRoot>();
            string[] cacheNames = { "Cache", "Code Cache", "GPUCache" };
            foreach (string browser in new[] { @"Google\Chrome", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser",
                @"Vivaldi", "Chromium", @"Google\Chrome Beta", @"Microsoft\Edge Beta" })
            {
                chromium.AddRange(Children(Combine(local, browser + @"\User Data"), name =>
                    name == "Default" || name.StartsWith("Profile ", StringComparison.Ordinal)
                    || name == "Guest Profile", cacheNames));
            }
            foreach (string opera in new[] { "Opera Stable", "Opera GX Stable" })
                foreach (string cache in cacheNames)
                    chromium.Add(At(local, @"Opera Software\" + opera + "\\" + cache));

            return new[]
            {
                new Rule("用户临时文件", "User temporary files", "超过 2 天的当前用户临时文件。",
                    "Current user's temporary files older than 2 days.", CleanupLevel.Quick, 2, new[] { At(local, "Temp") }),
                new Rule("Chromium 系浏览器缓存", "Chromium browser caches",
                    "Chrome、Edge、Brave、Vivaldi、Chromium 和 Opera 的本地缓存。清理前关闭对应浏览器。",
                    "Local caches for Chrome, Edge, Brave, Vivaldi, Chromium and Opera. Close the browsers first.",
                    CleanupLevel.Quick, 2, chromium),
                new Rule("Firefox 缓存", "Firefox cache", "本地配置目录中的网页缓存。",
                    "Web cache in local Firefox profiles.", CleanupLevel.Quick, 2,
                    Children(Combine(local, @"Mozilla\Firefox\Profiles"), _ => true, "cache2")),
                new Rule("图形和着色器缓存", "Graphics and shader caches", "DirectX、NVIDIA、AMD 和 Intel 的缓存。首次启动游戏时可能重新编译。",
                    "DirectX, NVIDIA, AMD and Intel caches. Games may rebuild shaders on the next launch.", CleanupLevel.Deep, 2,
                    new[] { At(local, "D3DSCache"), At(local, @"NVIDIA\DXCache"), At(local, @"NVIDIA\GLCache"),
                        At(local, @"NVIDIA\PerDriverVersion\DXCache"), At(local, @"AMD\DxCache"), At(local, @"AMD\DxcCache"),
                        At(local, @"AMD\GLCache"), At(local, @"AMD\VkCache"), At(local, @"Intel\ShaderCache") }),
                new Rule("资源管理器缩略图", "Explorer thumbnail cache", "Windows 会按需重建缩略图。占用中的数据库会跳过。",
                    "Windows rebuilds thumbnails on demand. In-use databases are skipped.", CleanupLevel.Deep, 2,
                    new[] { At(local, @"Microsoft\Windows\Explorer", false, "thumbcache_", ".db") }),
                new Rule("Windows 临时文件", "Windows temporary files", "超过 7 天的系统临时文件。完成更新或安装后再清理。",
                    "System temporary files older than 7 days. Finish updates and installations first.", CleanupLevel.Review, 7,
                    new[] { At(windows, "Temp") }),
                new Rule("错误报告与转储", "Error reports and dumps", "超过 7 天的错误报告和崩溃转储。需要排查蓝屏或崩溃时请保留。",
                    "Reports and dumps older than 7 days. Keep them while troubleshooting crashes.", CleanupLevel.Review, 7,
                    new[] { At(local, "CrashDumps", false, "", ".dmp"), At(local, @"Microsoft\Windows\WER\ReportArchive"),
                        At(local, @"Microsoft\Windows\WER\ReportQueue"), At(programData, @"Microsoft\Windows\WER\ReportArchive"),
                        At(programData, @"Microsoft\Windows\WER\ReportQueue"), At(windows, "Minidump", false, "", ".dmp"),
                        At(windows, "", false, "MEMORY.DMP", "MEMORY.DMP") }),
                new Rule("旧系统维护日志", "Archived servicing logs", "超过 14 天的归档 CBS 维护日志。",
                    "Archived CBS servicing logs older than 14 days.", CleanupLevel.Review, 14,
                    new[] { At(windows, @"Logs\CBS", false, "CbsPersist_", ".log"), At(windows, @"Logs\CBS", false, "CbsPersist_", ".cab") }),
                new Rule("应用缓存", "App caches", "Discord、VS Code、VSCodium、Slack、GitHub Desktop 和 Obsidian 的网络、代码及图形缓存。",
                    "Web, code and graphics caches for Discord, VS Code, VSCodium, Slack, GitHub Desktop and Obsidian.", CleanupLevel.Deep, 2,
                    AppCaches(roaming, cacheNames)),
                new Rule("开发工具下载缓存", "Developer download caches", "npm、pip、NuGet 和 Yarn 的下载缓存。可能需要重新下载依赖。",
                    "npm, pip, NuGet and Yarn download caches. Dependencies may need to be downloaded again.", CleanupLevel.Deep, 7,
                    new[] { At(local, @"npm-cache\_cacache"), At(roaming, @"npm-cache\_cacache"), At(local, @"pip\Cache"),
                        At(local, @"NuGet\v3-cache"), At(local, @"Yarn\Cache"), At(profile, @".npm\_cacache") })
            };
        }

        private static IEnumerable<RuleRoot> AppCaches(string roaming, IEnumerable<string> cacheNames)
        {
            foreach (string app in new[] { "discord", "discordcanary", "discordptb", "Code", "Code - Insiders", "VSCodium", "Slack", "GitHub Desktop", "Obsidian" })
                foreach (string cache in cacheNames)
                    yield return At(roaming, Path.Combine(app, cache));
        }
    }
}
