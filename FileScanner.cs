using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiskCleaner
{
    internal enum Scope { General, Downloads, WeChat, Temporary, Browser, Chat, Screen }

    internal sealed class ScanOptions
    {
        public readonly HashSet<char> Drives = new HashSet<char>();
        public readonly List<ScanFolder> ExtraFolders = new List<ScanFolder>();
        public int Days = 90;
        public bool SearchDrives = true;
    }

    internal sealed class ScanFolder
    {
        public readonly string Path;
        public readonly Scope Kind;
        public readonly bool Manual;

        public ScanFolder(string path, Scope kind, bool manual)
        {
            Path = path;
            Kind = kind;
            Manual = manual;
        }
    }

    internal sealed class Candidate
    {
        public string Path;
        public string Category;
        public string Reason;
        public long Bytes;
        public DateTime ModifiedUtc;
        public DateTime CreatedUtc;
        public ScanFolder Source;
        public bool Selected;
        public bool FromRemovableDrive;
        public uint? VolumeSerial;
    }

    internal sealed class ScanReport
    {
        public readonly List<Candidate> Items = new List<Candidate>();
        public int Directories;
        public int Errors;
        public bool Limited;
        public bool Canceled;
        internal int CurrentItemLimit = FileScanner.CandidateLimit;
    }

    internal sealed class FileScanner
    {
        public const int CandidateLimit = 20000;
        private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
        private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
        private const FileAttributes UnsafeAttributes = FileAttributes.ReparsePoint | FileAttributes.System |
            FileAttributes.Offline | FileAttributes.Hidden | RecallOnOpen | RecallOnDataAccess;
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        private static readonly HashSet<string> ProtectedNames = new HashSet<string>(IgnoreCase) {
            "$Recycle.Bin", "System Volume Information", "Windows", "Windows.old", "Program Files",
            "Program Files (x86)", "ProgramData", "WindowsApps", "WpSystem", "WUDownloadCache", "MSOCache",
            "Config.Msi", "Recovery", "Documents and Settings", "PerfLogs", "Windows Kits", "Microsoft SDKs",
            "System32", "WinSxS", "AppData", "node_modules", ".git", ".svn", "steamapps", "Epic Games"
        };
        private static readonly HashSet<string> DownloadNames = new HashSet<string>(IgnoreCase) {
            "Download", "Downloads", "安装包", "软件安装包", "Installers", "迅雷下载", "ThunderDownloads",
            "BaiduNetdiskDownload", "百度网盘下载", "下载"
        };
        private static readonly HashSet<string> InstallerExtensions = new HashSet<string>(IgnoreCase) {
            ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".msu"
        };
        private static readonly HashSet<string> LargeDownloadExtensions = new HashSet<string>(IgnoreCase) {
            ".zip", ".7z", ".rar", ".iso", ".mp4", ".mkv", ".avi", ".mov", ".webm", ".m4v", ".wmv",
            ".flv", ".ts", ".m2ts", ".mts", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".zst", ".apk"
        };
        private static readonly HashSet<string> TempExtensions = new HashSet<string>(IgnoreCase) {
            ".tmp", ".dmp", ".mdmp", ".log", ".etl"
        };
        private static readonly HashSet<string> DownloadContentExtensions = new HashSet<string>(IgnoreCase) {
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".heic", ".heif", ".svg",
            ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v", ".flv",
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md",
            ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz"
        };
        private static readonly HashSet<string> ChatExtensions = new HashSet<string>(IgnoreCase) {
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".heic", ".heif",
            ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v",
            ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg",
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md",
            ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz", ".iso",
            ".apk", ".exe", ".msi", ".ofd", ".wps", ".et", ".dps", ".epub"
        };
        private static readonly HashSet<string> ScreenImageExtensions = new HashSet<string>(IgnoreCase) {
            ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".heic", ".heif"
        };
        private static readonly HashSet<string> ScreenVideoExtensions = new HashSet<string>(IgnoreCase) {
            ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v", ".flv"
        };
        private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private readonly HashSet<string> installedRoots = new HashSet<string>(IgnoreCase);
        private readonly DateTime olderThan;
        private readonly DateTime tempOlderThan;
        private readonly DateTime browserOlderThan;

        public FileScanner(ScanOptions options, IEnumerable<string> installedLocations)
        {
            DateTime now = DateTime.UtcNow;
            olderThan = now.AddDays(-options.Days);
            tempOlderThan = now.AddDays(-7);
            browserOlderThan = now.AddDays(-7);
            foreach (string location in installedLocations)
            {
                if (String.IsNullOrWhiteSpace(location)) continue;
                try
                {
                    string root = Normalize(Environment.ExpandEnvironmentVariables(location.Trim().Trim('"')));
                    if (root.Length > 3 && !Contains(root, Profile) &&
                        Path.GetFileName(root).Length > 0)
                        installedRoots.Add(root);
                }
                catch (ArgumentException) { }
                catch (NotSupportedException) { }
                catch (IOException) { }
            }
        }

        public static IReadOnlyList<char> GetAvailableDrives()
        {
            var available = new List<char>();
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                    if (IsDrivePath(drive.Name) && IsReadyLocalDrive(drive))
                        available.Add(Char.ToUpperInvariant(drive.Name[0]));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            available.Sort();
            return available.AsReadOnly();
        }

        public static bool IsDriveAvailable(char letter)
        {
            char upper = Char.ToUpperInvariant(letter);
            return upper >= 'A' && upper <= 'Z' && IsReadyLocalDrive(new DriveInfo(upper + ":\\"));
        }

        private static bool IsReadyLocalDrive(DriveInfo drive)
        {
            try
            {
                DriveType type = drive.DriveType;
                return (type == DriveType.Fixed || type == DriveType.Removable) && drive.IsReady;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }

        public string CheckFolder(ScanFolder folder)
        {
            string path = Normalize(folder.Path);
            if (!IsDriveAvailable(path[0]))
                throw new IOException("请选择当前可用的本地磁盘文件夹。");
            if (folder.Kind != Scope.General && path.Length == 3) throw new IOException("请选择具体文件夹。");

            for (DirectoryInfo dir = new DirectoryInfo(path); dir.Parent != null; dir = dir.Parent)
            {
                bool allowTempAppData = (folder.Kind == Scope.Temporary || folder.Kind == Scope.Browser) &&
                    IgnoreCase.Equals(dir.Name, "AppData");
                FileAttributes mask = UnsafeAttributes;
                if (allowTempAppData) mask &= ~FileAttributes.Hidden;
                if ((dir.Attributes & (FileAttributes.Directory | mask)) != FileAttributes.Directory ||
                    IsProtectedDirectory(dir.FullName, dir.Name, allowTempAppData))
                    throw new IOException("此路径位于受保护的目录，或包含链接、隐藏目录。");
            }
            return path;
        }

        public ScanReport Scan(ScanOptions options, CancellationToken token, Action<int, int> onProgress)
        {
            var report = new ScanReport();
            var drives = new HashSet<char>(options.Drives.Where(IsDriveAvailable).Select(Char.ToUpperInvariant));
            var visited = new Dictionary<Scope, HashSet<string>>();
            var candidates = new HashSet<string>(IgnoreCase);
            foreach (Scope scope in Enum.GetValues(typeof(Scope))) visited[scope] = new HashSet<string>(IgnoreCase);
            var itemsByDrive = new int[26];
            int itemsPerDrive = CandidateLimit / Math.Max(1, drives.Count);

            foreach (ScanFolder folder in GetSources(options, drives))
            {
                if (token.IsCancellationRequested) break;
                int driveIndex = Char.ToUpperInvariant(folder.Path[0]) - 'A';
                int remaining = itemsPerDrive - itemsByDrive[driveIndex];
                if (remaining <= 0) continue;
                int before = report.Items.Count;
                report.CurrentItemLimit = before + remaining;
                try
                {
                    string fullPath = CheckFolder(folder);
                    var source = new ScanFolder(fullPath, folder.Kind, folder.Manual);
                    Walk(source, visited, candidates, report, token, onProgress);
                }
                catch (IOException) { report.Errors++; }
                catch (UnauthorizedAccessException) { report.Errors++; }
                catch (System.Security.SecurityException) { report.Errors++; }
                catch (ArgumentException) { report.Errors++; }
                catch (NotSupportedException) { report.Errors++; }
                finally { itemsByDrive[driveIndex] += report.Items.Count - before; }
            }

            report.Canceled = token.IsCancellationRequested;
            return report;
        }

        private static IEnumerable<ScanFolder> GetSources(ScanOptions options, ISet<char> drives)
        {
            foreach (ScanFolder folder in options.ExtraFolders)
                if (OnSelectedDrive(folder.Path, drives)) yield return folder;

            foreach (string wechat in WeChatRules.DiscoverRoots(drives))
                yield return new ScanFolder(wechat, Scope.WeChat, false);

            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string defaultDownloads = Path.Combine(Profile, "Downloads");
            string actualDownloads = WindowsFolders.Downloads();
            var downloads = new HashSet<string>(new[] { defaultDownloads, actualDownloads,
                Path.Combine(documents, "Downloads") }, IgnoreCase);
            foreach (string download in downloads)
                if (OnSelectedDrive(download, drives) && Directory.Exists(download))
                    yield return new ScanFolder(download, Scope.Downloads, false);

            foreach (char letter in drives)
                foreach (string name in DownloadNames)
                {
                    string download = Path.Combine(letter + ":\\", name);
                    if (Directory.Exists(download)) yield return new ScanFolder(download, Scope.Downloads, false);
                }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string temp = Path.Combine(localAppData, "Temp");
            if (OnSelectedDrive(temp, drives) && Contains(Profile, temp) && Directory.Exists(temp))
                yield return new ScanFolder(temp, Scope.Temporary, false);
            string crashDumps = Path.Combine(localAppData, "CrashDumps");
            if (OnSelectedDrive(crashDumps, drives) && Contains(Profile, crashDumps) && Directory.Exists(crashDumps))
                yield return new ScanFolder(crashDumps, Scope.Temporary, false);

            foreach (ScanFolder extra in ExtraRules.Discover(drives))
                yield return extra;

            if (!options.SearchDrives) yield break;
            foreach (char drive in drives.OrderBy(letter => letter))
                if (IsDriveAvailable(drive)) yield return new ScanFolder(drive + ":\\", Scope.General, false);
        }

        private void Walk(ScanFolder source, Dictionary<Scope, HashSet<string>> visited,
            HashSet<string> candidates, ScanReport report, CancellationToken token, Action<int, int> onProgress)
        {
            var pending = new Stack<KeyValuePair<string, ScanFolder>>();
            pending.Push(new KeyValuePair<string, ScanFolder>(source.Path, source));
            string driveRoot = Path.GetPathRoot(source.Path);
            bool removable = new DriveInfo(driveRoot).DriveType == DriveType.Removable;
            uint? volumeSerial = removable ? ReadVolumeSerial(driveRoot) : null;

            while (pending.Count > 0 && !token.IsCancellationRequested && report.Items.Count < report.CurrentItemLimit)
            {
                KeyValuePair<string, ScanFolder> next = pending.Pop();
                string directory = next.Key;
                ScanFolder current = next.Value;
                if (!visited[current.Kind].Add(directory)) continue;
                report.Directories++;
                if (report.Directories % 256 == 0 && onProgress != null) onProgress(report.Directories, report.Items.Count);
                try
                {
                    var folder = new DirectoryInfo(directory);
                    IEnumerable<FileSystemInfo> entries = current.Kind == Scope.General ?
                        folder.EnumerateDirectories() : folder.EnumerateFileSystemInfos();
                    foreach (FileSystemInfo entry in entries)
                    {
                        if (token.IsCancellationRequested || report.Items.Count >= report.CurrentItemLimit) break;
                        FileAttributes attributes = entry.Attributes;
                        if (attributes == (FileAttributes)(-1) || (attributes & UnsafeAttributes) != 0) continue;
                        if ((attributes & FileAttributes.Directory) != 0)
                        {
                            if (IsProtectedDirectory(entry.FullName, entry.Name, false)) continue;
                            if (current.Kind == Scope.WeChat && WeChatRules.ShouldSkipDirectory(entry.Name)) continue;
                            if (current.Kind == Scope.Chat && ExtraRules.ShouldSkipChatDirectory(entry.Name)) continue;
                            if (current.Kind == Scope.General && IgnoreCase.Equals(entry.Name, "Users") &&
                                directory.Length == 3)
                            {
                                if (Contains(entry.FullName, Profile) && Directory.Exists(Profile))
                                {
                                    try { pending.Push(new KeyValuePair<string, ScanFolder>(CheckFolder(new ScanFolder(Profile, Scope.General, false)), current)); }
                                    catch (IOException) { report.Errors++; }
                                    catch (UnauthorizedAccessException) { report.Errors++; }
                                }
                                continue;
                            }
                            Scope kind = current.Kind;
                            if (kind != Scope.Temporary && kind != Scope.WeChat && WeChatRules.IsRootName(entry.Name)) kind = Scope.WeChat;
                            else if (kind == Scope.General && DownloadNames.Contains(entry.Name)) kind = Scope.Downloads;
                            ScanFolder nextSource = kind == current.Kind ? current : new ScanFolder(entry.FullName, kind, false);
                            pending.Push(new KeyValuePair<string, ScanFolder>(entry.FullName, nextSource));
                            continue;
                        }

                        if (current.Kind == Scope.General || (attributes & FileAttributes.ReadOnly) != 0) continue;
                        if (candidates.Contains(entry.FullName)) continue;
                        string ext = Path.GetExtension(entry.Name);
                        if (current.Kind == Scope.Temporary && !TempExtensions.Contains(ext)) continue;
                        try
                        {
                            var file = (FileInfo)entry;
                            Candidate item = Classify(file, current);
                            if (item == null || !candidates.Add(item.Path)) continue;
                            item.FromRemovableDrive = removable;
                            item.VolumeSerial = volumeSerial;
                            report.Items.Add(item);
                            if (report.Items.Count >= report.CurrentItemLimit) report.Limited = true;
                        }
                        catch (IOException) { report.Errors++; }
                        catch (UnauthorizedAccessException) { report.Errors++; }
                        catch (System.Security.SecurityException) { report.Errors++; }
                    }
                }
                catch (IOException) { report.Errors++; }
                catch (UnauthorizedAccessException) { report.Errors++; }
                catch (System.Security.SecurityException) { report.Errors++; }
            }
        }

        private Candidate Classify(FileInfo file, ScanFolder root)
        {
            DateTime modified = file.LastWriteTimeUtc;
            DateTime created = file.CreationTimeUtc;
            DateTime cutoff = root.Kind == Scope.Temporary ? tempOlderThan :
                root.Kind == Scope.Browser ? browserOlderThan : olderThan;
            if (modified > cutoff || created > cutoff) return null;
            string category;
            string reason;
            long bytes = file.Length;
            if (bytes <= 0) return null;
            string extension = file.Extension;
            switch (root.Kind)
            {
                case Scope.WeChat:
                    WeChatMatch match = WeChatRules.Classify(root.Path, file.FullName, root.Manual);
                    if (match == null) return null;
                    category = match.Category;
                    reason = match.Reason;
                    break;
                case Scope.Downloads:
                    if (InstallerExtensions.Contains(extension) ||
                        (IgnoreCase.Equals(extension, ".exe") && LooksLikeInstaller(Path.GetFileNameWithoutExtension(file.Name))))
                    {
                        category = "安装包";
                        reason = "下载或安装包目录中的安装文件";
                    }
                    else if (LargeDownloadExtensions.Contains(extension) && bytes >= 100L * 1024 * 1024)
                    {
                        category = "下载大文件";
                        reason = "下载目录中至少 100 MiB 的压缩包、镜像或视频";
                    }
                    else if (DownloadContentExtensions.Contains(extension))
                    {
                        category = "下载内容";
                        reason = "下载目录中的旧图片、视频、文档或压缩包";
                    }
                    else return null;
                    break;
                case Scope.Temporary:
                    if (!TempExtensions.Contains(extension)) return null;
                    category = "临时文件";
                    reason = "Temp 或崩溃转储目录中超过 7 天的临时文件、日志或转储";
                    break;
                case Scope.Browser:
                    category = "浏览器缓存";
                    reason = "浏览器缓存目录中超过 7 天的文件";
                    break;
                case Scope.Chat:
                    if (!ChatExtensions.Contains(extension)) return null;
                    category = "聊天文件";
                    reason = ExtraRules.ChatApplication(root.Path) + " 接收目录中的旧文件";
                    break;
                case Scope.Screen:
                    if (!ScreenImageExtensions.Contains(extension) && !ScreenVideoExtensions.Contains(extension))
                        return null;
                    category = "截图/录屏";
                    reason = "截图或录屏目录中的旧文件";
                    break;
                default: return null;
            }
            return new Candidate { Path = file.FullName, Category = category, Reason = reason, Bytes = bytes,
                ModifiedUtc = modified, CreatedUtc = created, Source = root };
        }

        public void VerifyForRecycle(Candidate item)
        {
            string path = Normalize(item.Path);
            string parent = CheckFolder(new ScanFolder(Path.GetDirectoryName(path), item.Source.Kind, false));
            if (!Contains(item.Source.Path, parent)) throw new IOException("文件已不在扫描范围内。");
            string driveRoot = Path.GetPathRoot(path);
            bool removable = new DriveInfo(driveRoot).DriveType == DriveType.Removable;
            if ((item.FromRemovableDrive || removable) && (!item.FromRemovableDrive || !removable ||
                !item.VolumeSerial.HasValue || item.VolumeSerial != ReadVolumeSerial(driveRoot)))
                throw new IOException("无法确认可移动磁盘与扫描时相同，请重新扫描。");
            var file = new FileInfo(path);
            FileAttributes attributes = file.Attributes;
            if (!file.Exists || (attributes & (UnsafeAttributes | FileAttributes.Directory | FileAttributes.ReadOnly)) != 0)
                throw new IOException("文件已不存在或受到保护。");
            Candidate current = Classify(file, item.Source);
            if (current == null || current.Category != item.Category || current.Bytes != item.Bytes ||
                current.ModifiedUtc != item.ModifiedUtc || current.CreatedUtc != item.CreatedUtc)
                throw new IOException("文件在扫描后有变化，请重新扫描。");
            try { using (file.Open(FileMode.Open, FileAccess.Read, FileShare.None)) { } }
            catch (IOException) { throw new IOException("文件正在使用或无法独占打开。"); }
        }

        private bool IsProtectedDirectory(string fullPath, string name, bool allowTempAppData)
        {
            return (!allowTempAppData && ProtectedNames.Contains(name)) || installedRoots.Contains(fullPath) ||
                name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) ||
                IgnoreCase.Equals(name, "Dropbox") || IgnoreCase.Equals(name, "Google Drive") ||
                IgnoreCase.Equals(name, "iCloudDrive") ||
                name.StartsWith("$", StringComparison.Ordinal) ||
                IsOtherUserProfile(fullPath);
        }

        private static bool IsOtherUserProfile(string path)
        {
            if (path.Length < 4) return false;
            string relative = path.Substring(3);
            return relative.StartsWith("Users\\", StringComparison.OrdinalIgnoreCase) && !Contains(Profile, path);
        }

        private static bool LooksLikeInstaller(string name)
        {
            string lower = name.ToLowerInvariant();
            if (lower.Contains("unins") || lower.Contains("卸载")) return false;
            return lower.Contains("setup") || lower.Contains("installer") || lower == "install" ||
                lower.StartsWith("install_", StringComparison.Ordinal) || lower.StartsWith("install-", StringComparison.Ordinal) ||
                lower.Contains("安装");
        }

        private static string Normalize(string path)
        {
            if (!IsDrivePath(path))
                throw new ArgumentException("路径必须位于本机磁盘上。");
            string full = Path.GetFullPath(path);
            return full.Length > 3 ? full.TrimEnd(Path.DirectorySeparatorChar) : full;
        }

        internal static bool IsDrivePath(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 3 || path[1] != ':' || path[2] != '\\') return false;
            char letter = Char.ToUpperInvariant(path[0]);
            return letter >= 'A' && letter <= 'Z' && path.IndexOf(':', 2) < 0;
        }

        internal static bool OnSelectedDrive(string path, ISet<char> drives)
        {
            return IsDrivePath(path) && drives.Contains(Char.ToUpperInvariant(path[0]));
        }

        private static bool Contains(string folder, string path)
        {
            if (String.IsNullOrEmpty(folder) || String.IsNullOrEmpty(path)) return false;
            return IgnoreCase.Equals(folder, path) || path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static uint? ReadVolumeSerial(string driveRoot)
        {
            uint serial;
            return GetVolumeInformationW(driveRoot, IntPtr.Zero, 0, out serial, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0)
                ? (uint?)serial : null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetVolumeInformationW(string rootPath, IntPtr volumeName, uint volumeNameSize,
            out uint volumeSerial, IntPtr maxComponentLength, IntPtr fileSystemFlags, IntPtr fileSystemName, uint fileSystemNameSize);
    }

    internal static class WindowsFolders
    {
        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

        public static string Downloads()
        {
            Guid id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr native;
            int result = SHGetKnownFolderPath(ref id, 0x00004000, IntPtr.Zero, out native);
            try { return result == 0 ? System.Runtime.InteropServices.Marshal.PtrToStringUni(native) : null; }
            finally { System.Runtime.InteropServices.Marshal.FreeCoTaskMem(native); }
        }
    }
}
