using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace DiskCleaner
{
    internal sealed class InstalledApp
    {
        public InstalledApp(string name, string publisher, DateTime? installedOn, long? estimatedBytes, string location)
        {
            Name = name;
            Publisher = publisher;
            InstalledOn = installedOn;
            EstimatedBytes = estimatedBytes;
            Location = location;
        }

        public string Name { get; private set; }
        public string Publisher { get; private set; }
        // An installation record can be refreshed by servicing or repair.
        public DateTime? InstalledOn { get; private set; }
        public long? EstimatedBytes { get; private set; }
        public string Location { get; private set; }
    }

    internal static class AppInventory
    {
        private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private static readonly string[] RegistryDateFormats = { "yyyyMMdd", "yyyy-MM-dd", "yyyy/MM/dd" };
        private static readonly Regex KnowledgeBaseId = new Regex(@"\bKB[0-9]{5,}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DriverName = new Regex(@"\bdrivers?\b|驱动程序|驅動程式", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly string[] ProtectedNamePrefixes =
        {
            "Microsoft Visual C++", "Microsoft Windows Desktop Runtime", "Microsoft .NET", "Microsoft ASP.NET Core",
            "Microsoft Edge WebView2 Runtime", "Microsoft Update Health Tools", "AMD Chipset Software"
        };

        public static List<InstalledApp> Read(CancellationToken cancellationToken)
        {
            var entries = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);
            VisitEntries(cancellationToken, (entry, subkey) => ReadApp(entry, subkey, entries));
            var apps = new List<InstalledApp>(entries.Values);
            apps.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));
            return apps;
        }

        public static List<string> ReadProtectedLocations(CancellationToken cancellationToken)
        {
            var locations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            VisitEntries(cancellationToken, (entry, subkey) =>
            {
                string location = NormalizeRegisteredLocation(ReadText(entry, "InstallLocation"));
                if (location != null)
                    locations.Add(location);
            });
            return new List<string>(locations);
        }

        private static void VisitEntries(CancellationToken cancellationToken, Action<RegistryKey, string> visit)
        {
            var hives = new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine };
            var views = Environment.Is64BitOperatingSystem
                ? new[] { RegistryView.Registry64, RegistryView.Registry32 }
                : new[] { RegistryView.Registry32 };
            foreach (RegistryHive hive in hives)
            {
                foreach (RegistryView view in views)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    TryReadView(hive, view, cancellationToken, visit);
                }
            }
        }

        private static void TryReadView(RegistryHive hive, RegistryView view, CancellationToken cancellationToken,
            Action<RegistryKey, string> visit)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey uninstall = baseKey.OpenSubKey(UninstallKey, false))
                {
                    if (uninstall == null)
                        return;

                    foreach (string subkey in uninstall.GetSubKeyNames())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        TryVisitEntry(uninstall, subkey, visit);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }

        private static void TryVisitEntry(RegistryKey uninstall, string subkey, Action<RegistryKey, string> visit)
        {
            try
            {
                using (RegistryKey entry = uninstall.OpenSubKey(subkey, false))
                {
                    if (entry != null)
                        visit(entry, subkey);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }

        private static void ReadApp(RegistryKey entry, string subkey, Dictionary<string, InstalledApp> entries)
        {
            string name = ReadText(entry, "DisplayName");
            string publisher = ReadText(entry, "Publisher");
            string location = ReadText(entry, "InstallLocation").Trim('"');
            string releaseType = ReadText(entry, "ReleaseType");
            if (name.Length == 0 || ReadNumber(entry, "SystemComponent") != 0 || ReadNumber(entry, "NoRemove") != 0
                || ReadText(entry, "ParentKeyName").Length != 0 || ReadText(entry, "ParentDisplayName").Length != 0
                || IsProtected(name, publisher, location, releaseType))
            {
                return;
            }

            Guid productCode;
            bool isMsiProduct = ReadNumber(entry, "WindowsInstaller") == 1 && Guid.TryParse(subkey, out productCode);
            if (!isMsiProduct && ReadText(entry, "UninstallString").Length == 0 && ReadText(entry, "QuietUninstallString").Length == 0)
                return;

            string version = ReadText(entry, "DisplayVersion");
            string identity = string.Join("\0", name, publisher, version, location.TrimEnd('\\', '/'));
            DateTime? installedOn = ParseInstallDate(ReadText(entry, "InstallDate"));
            long? estimatedBytes = SizeInBytes(ReadNumber(entry, "EstimatedSize"));
            InstalledApp existing;
            if (entries.TryGetValue(identity, out existing))
            {
                if (!installedOn.HasValue || (existing.InstalledOn.HasValue && existing.InstalledOn > installedOn))
                    installedOn = existing.InstalledOn;
                if (!estimatedBytes.HasValue)
                    estimatedBytes = existing.EstimatedBytes;
            }

            entries[identity] = new InstalledApp(name, publisher, installedOn, estimatedBytes, location);
        }

        private static string NormalizeRegisteredLocation(string value)
        {
            string location = Environment.ExpandEnvironmentVariables(value.Trim('"').Trim()).Replace('/', '\\');
            if (location.Length < 4 || location[1] != ':' || location[2] != '\\' || location.IndexOf(':', 2) >= 0)
                return null;

            char drive = Char.ToUpperInvariant(location[0]);
            if (drive < 'A' || drive > 'Z')
                return null;

            try
            {
                string path = Path.GetFullPath(location);
                return path.Length > 3 ? path.TrimEnd('\\') : null;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
        }

        private static bool IsProtected(string name, string publisher, string location, string releaseType)
        {
            if (DriverName.IsMatch(name) || Contains(releaseType, "update") || Contains(releaseType, "hotfix") || Contains(releaseType, "driver")
                || Contains(releaseType, "service pack") || Contains(releaseType, "security") || Contains(releaseType, "patch"))
            {
                return true;
            }

            foreach (string prefix in ProtectedNamePrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            bool microsoft = publisher.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase);
            if (microsoft && (KnowledgeBaseId.IsMatch(name) || name.StartsWith("Windows Update", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Windows 更新", StringComparison.OrdinalIgnoreCase)))
                return true;

            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
            string normalizedLocation = location.Replace('/', '\\').TrimEnd('\\');
            return windows.Length > 0 && (string.Equals(normalizedLocation, windows, StringComparison.OrdinalIgnoreCase)
                || normalizedLocation.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase));
        }

        private static bool Contains(string value, string fragment)
        {
            return value.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ReadText(RegistryKey entry, string name)
        {
            string value = entry.GetValue(name) as string;
            return value == null ? string.Empty : value.Trim();
        }

        private static long ReadNumber(RegistryKey entry, string name)
        {
            object value = entry.GetValue(name);
            if (value is int)
                return (int)value;
            if (value is long)
                return (long)value;

            long parsed;
            return long.TryParse(value as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) ? parsed : 0;
        }

        private static DateTime? ParseInstallDate(string value)
        {
            DateTime result;
            if (DateTime.TryParseExact(value, RegistryDateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result)
                && result.Year >= 1990 && result <= DateTime.Today)
            {
                return result;
            }
            return null;
        }

        private static long? SizeInBytes(long kilobytes)
        {
            if (kilobytes <= 0 || kilobytes > long.MaxValue / 1024)
                return null;
            return kilobytes * 1024;
        }
    }
}
