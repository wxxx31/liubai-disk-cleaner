using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DiskCleaner
{
    // Known cache, chat-receive and screen-capture folders. These are deliberately
    // narrow: only cache/media folders are listed, never account databases,
    // configuration, cookies or browser profile data.
    internal static class ExtraRules
    {
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        private static readonly string[] BrowserCacheFolders = {
            Path.Combine("Cache", "Cache_Data"), "Code Cache", "GPUCache"
        };
        private static readonly string[] QQFileFolders = { "FileRecv", "Image", "Video", "File" };
        private static readonly string[] DingTalkFolders = { "Files", "File", "Image", "Video" };
        private static readonly string[] WorkWeChatFolders = { "Cache", "File", "Image", "Video", "FileStorage" };
        private static readonly string[] ScreenFolders = {
            Path.Combine("Pictures", "Screenshots"),
            Path.Combine("Pictures", "Screen Recordings"),
            Path.Combine("Videos", "Captures"),
            Path.Combine("Videos", "Recordings"),
            Path.Combine("Videos", "Screen Recordings")
        };
        private static readonly HashSet<string> ChatSkipNames = new HashSet<string>(IgnoreCase) {
            "config", "db", "database", "databases", "account", "accounts", "login", "session",
            "plugins", "plugin", "crash", "crashes", "logs", "log"
        };

        public static IEnumerable<ScanFolder> Discover(ISet<char> drives)
        {
            var seen = new HashSet<string>(IgnoreCase);
            foreach (string path in BrowserRoots(drives))
                if (seen.Add(path)) yield return new ScanFolder(path, Scope.Browser, false);
            foreach (string path in ChatRoots(drives))
                if (seen.Add(path)) yield return new ScanFolder(path, Scope.Chat, false);
            foreach (string path in ScreenRoots(drives))
                if (seen.Add(path)) yield return new ScanFolder(path, Scope.Screen, false);
        }

        public static bool ShouldSkipChatDirectory(string name)
        {
            return ChatSkipNames.Contains(name);
        }

        public static string ChatApplication(string path)
        {
            string value = path ?? "";
            if (value.IndexOf("Tencent Files", StringComparison.OrdinalIgnoreCase) >= 0) return "QQ";
            if (value.IndexOf("DingTalk", StringComparison.OrdinalIgnoreCase) >= 0) return "钉钉";
            if (value.IndexOf("WXWork", StringComparison.OrdinalIgnoreCase) >= 0) return "企业微信";
            return "聊天应用";
        }

        private static IEnumerable<string> BrowserRoots(ISet<char> drives)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var roots = new List<string>();
            AddBrowserUserData(roots, drives, Path.Combine(local, "Google", "Chrome", "User Data"));
            AddBrowserUserData(roots, drives, Path.Combine(local, "Microsoft", "Edge", "User Data"));
            string profiles = Path.Combine(local, "Mozilla", "Firefox", "Profiles");
            if (Usable(profiles, drives))
                foreach (string profile in SafeDirectories(profiles))
                    AddFolder(roots, drives, Path.Combine(profile, "cache2"));
            return roots;
        }

        private static void AddBrowserUserData(List<string> roots, ISet<char> drives, string userData)
        {
            if (!Usable(userData, drives)) return;
            foreach (string profile in SafeDirectories(userData))
            {
                string name = Path.GetFileName(profile);
                if (!IgnoreCase.Equals(name, "Default") &&
                    !name.StartsWith("Profile", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string cache in BrowserCacheFolders)
                    AddFolder(roots, drives, Path.Combine(profile, cache));
            }
        }

        private static IEnumerable<string> ChatRoots(ISet<char> drives)
        {
            var roots = new List<string>();
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var bases = new List<string> { documents, profile };
            foreach (char letter in drives)
                if (char.IsLetter(letter)) bases.Add(letter + ":\\");

            foreach (string baseFolder in bases)
            {
                AddQQ(roots, drives, Path.Combine(baseFolder, "Tencent Files"));
                AddDingTalk(roots, drives, Path.Combine(baseFolder, "DingTalk"));
                AddWorkWeChat(roots, drives, Path.Combine(baseFolder, "WXWork"));
            }
            return roots;
        }

        private static void AddQQ(List<string> roots, ISet<char> drives, string root)
        {
            if (!Usable(root, drives)) return;
            foreach (string account in SafeDirectories(root))
                foreach (string folder in QQFileFolders)
                    AddFolder(roots, drives, Path.Combine(account, folder));
        }

        private static void AddDingTalk(List<string> roots, ISet<char> drives, string root)
        {
            if (!Usable(root, drives)) return;
            foreach (string folder in DingTalkFolders)
                AddFolder(roots, drives, Path.Combine(root, folder));
        }

        private static void AddWorkWeChat(List<string> roots, ISet<char> drives, string root)
        {
            if (!Usable(root, drives)) return;
            foreach (string company in SafeDirectories(root))
                foreach (string folder in WorkWeChatFolders)
                    AddFolder(roots, drives, Path.Combine(company, folder));
        }

        private static IEnumerable<string> ScreenRoots(ISet<char> drives)
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return ScreenFolders
                .Select(folder => Path.Combine(profile, folder))
                .Where(folder => Usable(folder, drives))
                .ToList();
        }

        private static bool Usable(string path, ISet<char> drives)
        {
            return !String.IsNullOrWhiteSpace(path) &&
                SkipCloud(path) &&
                FileScanner.OnSelectedDrive(path, drives) &&
                Directory.Exists(path);
        }

        private static bool SkipCloud(string path)
        {
            return path.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) < 0 &&
                path.IndexOf("Dropbox", StringComparison.OrdinalIgnoreCase) < 0 &&
                path.IndexOf("Google Drive", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static IEnumerable<string> SafeDirectories(string root)
        {
            try { return Directory.GetDirectories(root); }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
            catch (System.Security.SecurityException) { return new string[0]; }
        }

        private static void AddFolder(List<string> roots, ISet<char> drives, string path)
        {
            if (Usable(path, drives) && !roots.Exists(item => IgnoreCase.Equals(item, path)))
                roots.Add(path);
        }
    }
}
