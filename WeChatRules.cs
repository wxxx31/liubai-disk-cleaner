using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace DiskCleaner
{
    internal sealed class WeChatMatch
    {
        public readonly string Category;
        public readonly string Reason;

        public WeChatMatch(string category, string reason)
        {
            Category = category;
            Reason = reason;
        }
    }

    internal static class WeChatRules
    {
        private static readonly HashSet<string> LegacyRootNames = Names("WeChat Files", "WeChatAppStore Files");
        private static readonly HashSet<string> ModernRootNames = Names("xwechat_files", "XWechat Files");
        private static readonly char[] Separators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
        private static readonly HashSet<string> ProtectedDirectories = Names(
            "db_storage", "db", "database", "databases", "multi", "backup", "backupfiles",
            "msgbackup", "msgbackupfiles", "favorite", "favorites", "favor", "fav",
            "config", "contact", "contacts", "account", "accounts", "login", "session",
            "plugins", "plugin", "xplugin", "applet", "applets", "miniprogram", "all users");
        private static readonly HashSet<string> ImageExtensions = Names(
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heif", ".heic", ".avif");
        private static readonly HashSet<string> VideoExtensions = Names(
            ".mp4", ".mov", ".m4v", ".avi", ".mkv", ".webm", ".wmv", ".mpeg", ".mpg", ".3gp");
        private static readonly HashSet<string> AttachmentExtensions = Names(
            ".pdf", ".doc", ".docx", ".docm", ".rtf", ".xls", ".xlsx", ".xlsm", ".csv", ".ppt", ".pptx",
            ".txt", ".md", ".zip", ".rar", ".7z", ".tar", ".gz", ".iso", ".msi", ".msix", ".appx", ".apk",
            ".ofd", ".wps", ".et", ".dps", ".epub", ".odt", ".ods", ".odp", ".mp3", ".wav", ".m4a", ".flac",
            ".psd", ".ai", ".svg", ".dwg", ".exe");
        private static readonly HashSet<string> EmoticonFolders = Names("customemotion", "emoticon", "emoji", "emotion");

        public static bool IsRootName(string name)
        {
            return LegacyRootNames.Contains(name) || ModernRootNames.Contains(name);
        }

        public static bool ShouldSkipDirectory(string name)
        {
            return ProtectedDirectories.Contains(name);
        }

        public static IReadOnlyList<string> DiscoverRoots(ISet<char> drives)
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (drives.Count == 0) return new List<string>().AsReadOnly();
            AddRootsAt(roots, drives, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddRootsAt(roots, drives, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            foreach (char letter in drives) AddRootsAt(roots, drives, letter + ":\\");
            AddRootsAt(roots, drives, ReadRegistryPath(@"Software\Tencent\WeChat"));
            AddRootsAt(roots, drives, ReadRegistryPath(@"Software\Tencent\Weixin"));
            AddRootsAt(roots, drives, ReadRegistryPath(@"Software\Tencent\Wexin"));
            AddRootsAt(roots, drives, ReadModernConfigPath());
            return new List<string>(roots).AsReadOnly();
        }

        private static void AddRootsAt(HashSet<string> roots, ISet<char> drives, string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            path = path.Trim().Trim('"').Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            if (!FileScanner.OnSelectedDrive(path, drives) || path.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                return;

            try
            {
                string fullPath = Path.GetFullPath(path);
                if (IsRootName(Path.GetFileName(fullPath.TrimEnd(Separators))))
                {
                    if (Directory.Exists(fullPath))
                        roots.Add(fullPath.TrimEnd(Separators));
                    return;
                }

                foreach (string rootName in LegacyRootNames)
                {
                    string candidate = Path.Combine(fullPath, rootName);
                    if (Directory.Exists(candidate))
                        roots.Add(candidate);
                }
                foreach (string rootName in ModernRootNames)
                {
                    string candidate = Path.Combine(fullPath, rootName);
                    if (Directory.Exists(candidate))
                        roots.Add(candidate);
                }
            }
            catch (ArgumentException) { }
            catch (IOException) { }
            catch (NotSupportedException) { }
            catch (SecurityException) { }
        }

        private static string ReadRegistryPath(string keyName)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(keyName, false))
                    return key == null ? null : key.GetValue("FileSavePath") as string;
            }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException) { return null; }
            catch (SecurityException) { return null; }
        }

        private static string ReadModernConfigPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!FileScanner.IsDrivePath(appData) || !FileScanner.IsDriveAvailable(appData[0]))
                return null;

            // This setting is a single local path. Never read account databases or infer a
            // path from the contents of arbitrary configuration files.
            string path = Path.Combine(appData, "Tencent", @"xwechat\config\51a1fffea11325a1e4104c6b3de47af7.ini");
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Directory)) != 0)
                    return null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length > 4096)
                        return null;
                    byte[] bytes = new byte[(int)stream.Length];
                    int count = stream.Read(bytes, 0, bytes.Length);
                    if (count >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                        return Encoding.Unicode.GetString(bytes, 2, count - 2).Trim();
                    try
                    {
                        return new UTF8Encoding(false, true).GetString(bytes, 0, count).Trim('\uFEFF', ' ', '\r', '\n', '\t');
                    }
                    catch (DecoderFallbackException)
                    {
                        return Encoding.GetEncoding(936).GetString(bytes, 0, count).Trim();
                    }
                }
            }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException) { return null; }
            catch (SecurityException) { return null; }
        }

        public static WeChatMatch Classify(string sourceRoot, string path, bool manualRoot)
        {
            string prefix = Path.GetFullPath(sourceRoot).TrimEnd(Separators) + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;

            string[] parts = fullPath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            int file = parts.Length - 1;
            if (file < 2)
                return null;
            int root = Array.FindLastIndex(parts, file - 1, IsRootName);
            int storage = root >= 0 ? root + 2 : -1;

            if (storage < 0 && manualRoot)
            {
                // Also accept an explicitly selected account or attachment folder when its
                // surrounding folders have the expected storage shape.
                int selected = prefix.Split(Separators, StringSplitOptions.RemoveEmptyEntries).Length - 1;
                if (selected > 0)
                {
                    int start = Math.Max(1, selected - 2);
                    int end = Math.Min(file - 1, selected + 2);
                    for (int i = start; i <= end; i++)
                    {
                        if (Same(parts[i], "FileStorage") || Same(parts[i], "msg"))
                        {
                            storage = i;
                            break;
                        }
                    }
                }
            }

            if (storage < 1 || storage + 1 >= file)
                return null;

            for (int i = root < 0 ? 1 : root + 1; i < file; i++)
            {
                if (ShouldSkipDirectory(parts[i]))
                    return null;
            }

            bool legacyRoot = root >= 0 && LegacyRootNames.Contains(parts[root]);
            bool modernRoot = root >= 0 && ModernRootNames.Contains(parts[root]);
            string extension = Path.GetExtension(parts[file]);
            if (!modernRoot && Same(parts[storage], "FileStorage"))
                return ClassifyLegacy(parts, storage + 1, file, extension);
            if (!legacyRoot && Same(parts[storage], "msg"))
                return ClassifyModern(parts, storage + 1, file, extension);
            if (modernRoot && Same(parts[storage], "cache"))
            {
                int category = IsMonth(parts[storage + 1]) ? storage + 2 : storage + 1;
                if (category < file && EmoticonFolders.Contains(parts[category]) && ImageExtensions.Contains(extension))
                    return new WeChatMatch("微信表情", "新版微信表情缓存中的图片");
            }
            return null;
        }

        private static WeChatMatch ClassifyLegacy(string[] parts, int category, int file, string extension)
        {
            if (Same(parts[category], "MsgAttach"))
            {
                int subcategory = category + 2;
                if (subcategory < file && (Same(parts[subcategory], "Image") || Same(parts[subcategory], "Thumb")))
                    return MatchImage(parts[file], extension);
                return null;
            }
            return MatchMediaFolder(parts, category, file, extension);
        }

        private static WeChatMatch ClassifyModern(string[] parts, int category, int file, string extension)
        {
            if (Same(parts[category], "attach"))
            {
                int subcategory = category + 3;
                if (subcategory < file && IsMonth(parts[category + 2]))
                {
                    if (Same(parts[subcategory], "Img") || Same(parts[subcategory], "Image"))
                        return MatchImage(parts[file], extension);
                    if (Same(parts[subcategory], "Video") && VideoExtensions.Contains(extension))
                        return new WeChatMatch("微信视频", "新版微信附件目录中的视频文件");
                    if (Same(parts[subcategory], "File") || Same(parts[subcategory], "Files"))
                        return MatchAttachment(parts[file], extension);
                }
                return null;
            }
            return MatchMediaFolder(parts, category, file, extension);
        }

        private static WeChatMatch MatchMediaFolder(string[] parts, int category, int file, string extension)
        {
            string folder = parts[category];
            if (EmoticonFolders.Contains(folder))
            {
                if (ImageExtensions.Contains(extension) || IsHashedCustomEmoticon(parts, category, file, extension))
                    return new WeChatMatch("微信表情", "微信表情目录中的本地文件");
                return null;
            }
            if (Same(folder, "Image") || Same(folder, "Img"))
                return MatchImage(parts[file], extension);
            if (Same(folder, "Video") && VideoExtensions.Contains(extension))
                return new WeChatMatch("微信视频", "微信视频目录中的本地文件");

            bool inFileFolder = Same(folder, "File")
                && (file == category + 1 || (file == category + 2 && IsMonth(parts[category + 1])));
            if (!inFileFolder)
                return null;
            return MatchAttachment(parts[file], extension);
        }

        private static WeChatMatch MatchAttachment(string fileName, string extension)
        {
            if (ImageExtensions.Contains(extension))
                return new WeChatMatch("微信图片", "微信文件目录中的图片附件");
            if (VideoExtensions.Contains(extension))
                return new WeChatMatch("微信视频", "微信文件目录中的视频附件");
            if (AttachmentExtensions.Contains(extension))
                return new WeChatMatch("微信文件", "微信文件目录中的本地附件");
            return null;
        }

        private static WeChatMatch MatchImage(string fileName, string extension)
        {
            if (ImageExtensions.Contains(extension))
                return new WeChatMatch("微信图片", "微信图片目录中的本地文件");
            if (Same(extension, ".dat"))
            {
                string stem = Path.GetFileNameWithoutExtension(fileName);
                if (stem.EndsWith("_h", StringComparison.OrdinalIgnoreCase)
                    || stem.EndsWith("_t", StringComparison.OrdinalIgnoreCase))
                    stem = stem.Substring(0, stem.Length - 2);
                if (IsHash(stem))
                    return new WeChatMatch("微信图片", "微信图片目录中符合命名规则的 DAT 附件");
            }
            return null;
        }

        private static bool IsHashedCustomEmoticon(string[] parts, int category, int file, string extension)
        {
            return Same(parts[category], "CustomEmotion")
                && extension.Length == 0 && file == category + 2 && IsHash(parts[file])
                && Same(parts[category + 1], parts[file].Substring(0, 2));
        }

        private static bool IsHash(string name)
        {
            if (name.Length != 32)
                return false;
            foreach (char character in name)
            {
                if (!Uri.IsHexDigit(character))
                    return false;
            }
            return true;
        }

        private static bool IsMonth(string name)
        {
            DateTime ignored;
            return DateTime.TryParseExact(name, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out ignored);
        }

        private static HashSet<string> Names(params string[] names)
        {
            return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        }

        private static bool Same(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }
}
