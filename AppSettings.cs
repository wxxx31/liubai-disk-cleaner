using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace DiskCleaner
{
    // Settings are deliberately stored as a small, human-readable file in the user's
    // local application data folder. Nothing here is required for the cleanup to be
    // safe: a missing, damaged or unwritable file simply restores the defaults.
    internal sealed class AppSettings
    {
        private const int FormatVersion = 1;
        private readonly string filePath;

        public bool Persist;
        public int Days = 90;
        public int AgeFilter;
        public bool SearchDrives = true;
        public bool AllDrives = true;
        public HashSet<char> Drives = new HashSet<char>();
        public List<ScanFolder> Folders = new List<ScanFolder>();
        public int SortColumn = 2;
        public bool SortAscending;
        public int SplitterDistance;
        public int PlanDays;
        public DateTime? PlanNextUtc;
        public DateTime? LastCleanupUtc;
        public int LastCleanupCount;
        public long LastCleanupBytes;
        public bool AutoStart;
        public bool TrayOnClose;

        private AppSettings(string path, bool persist)
        {
            filePath = path;
            Persist = persist;
        }

        public string FilePath { get { return filePath; } }

        public static AppSettings Load(string path = null)
        {
            string file = path ?? DefaultPath();
            var settings = new AppSettings(file, !String.IsNullOrEmpty(file));
            if (settings.Persist) settings.Read();
            return settings;
        }

        // Tests must never write over a real user's preferences.
        public static AppSettings ForTests()
        {
            return new AppSettings(null, false);
        }

        public void Save()
        {
            if (!Persist || String.IsNullOrEmpty(filePath)) return;
            try
            {
                var text = new StringBuilder();
                text.AppendLine("# 磁盘清理设置。删除此文件可恢复默认值。");
                text.AppendLine("version=" + FormatVersion.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("days=" + Days.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("ageFilter=" + AgeFilter.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("searchDrives=" + (SearchDrives ? "true" : "false"));
                text.AppendLine("drives=" + DriveList());
                text.AppendLine("sort=" + SortColumn.ToString(CultureInfo.InvariantCulture) + "," +
                    (SortAscending ? "1" : "0"));
                text.AppendLine("split=" + SplitterDistance.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("planDays=" + PlanDays.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("planNext=" + (PlanNextUtc.HasValue ?
                    PlanNextUtc.Value.ToString("o", CultureInfo.InvariantCulture) : ""));
                text.AppendLine("lastCleanup=" + (LastCleanupUtc.HasValue ?
                    LastCleanupUtc.Value.ToString("o", CultureInfo.InvariantCulture) : ""));
                text.AppendLine("lastCleanupCount=" + LastCleanupCount.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("lastCleanupBytes=" + LastCleanupBytes.ToString(CultureInfo.InvariantCulture));
                text.AppendLine("autostart=" + (AutoStart ? "true" : "false"));
                text.AppendLine("trayclose=" + (TrayOnClose ? "true" : "false"));
                foreach (ScanFolder folder in Folders)
                    text.AppendLine("folder=" + (folder.Kind == Scope.WeChat ? "W" : "D") + "|" +
                        Convert.ToBase64String(Encoding.UTF8.GetBytes(folder.Path)));

                string directory = Path.GetDirectoryName(filePath);
                Directory.CreateDirectory(directory);
                string temporary = filePath + ".tmp";
                File.WriteAllText(temporary, text.ToString(), new UTF8Encoding(false));
                if (File.Exists(filePath))
                {
                    try
                    {
                        File.Replace(temporary, filePath, null);
                    }
                    catch (IOException)
                    {
                        File.Copy(temporary, filePath, true);
                        File.Delete(temporary);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        File.Copy(temporary, filePath, true);
                        File.Delete(temporary);
                    }
                }
                else
                {
                    File.Move(temporary, filePath);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }

        private string DriveList()
        {
            if (AllDrives) return "*";
            var letters = new List<char>(Drives);
            letters.Sort();
            var text = new StringBuilder();
            foreach (char letter in letters)
            {
                if (text.Length > 0) text.Append(',');
                text.Append(Char.ToUpperInvariant(letter));
            }
            return text.ToString();
        }

        private void Read()
        {
            try
            {
                if (!File.Exists(filePath)) return;
                foreach (string line in File.ReadAllLines(filePath, Encoding.UTF8))
                {
                    string value = line.Trim();
                    if (value.Length == 0 || value[0] == '#') continue;
                    int separator = value.IndexOf('=');
                    if (separator <= 0) continue;
                    string key = value.Substring(0, separator).Trim();
                    string content = value.Substring(separator + 1).Trim();
                    Apply(key, content);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
        }

        private void Apply(string key, string value)
        {
            int number;
            switch (key.ToLowerInvariant())
            {
                case "days":
                    if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) &&
                        number >= 1 && number <= 3650)
                        Days = number;
                    break;
                case "agefilter":
                    if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) &&
                        number >= 0 && number <= 3)
                        AgeFilter = number;
                    break;
                case "searchdrives":
                    SearchDrives = String.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "drives":
                    AllDrives = value == "*";
                    Drives.Clear();
                    if (!AllDrives)
                        foreach (string letter in value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            char parsed;
                            if (letter.Trim().Length == 1 &&
                                Char.TryParse(letter.Trim().ToUpperInvariant(), out parsed) &&
                                parsed >= 'A' && parsed <= 'Z')
                                Drives.Add(parsed);
                        }
                    break;
                case "sort":
                    string[] sort = value.Split(',');
                    if (sort.Length == 2 && Int32.TryParse(sort[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out number) && number >= 1 && number <= 4)
                    {
                        SortColumn = number;
                        SortAscending = sort[1].Trim() == "1";
                    }
                    break;
                case "split":
                    if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) &&
                        number > 0 && number < 10000)
                        SplitterDistance = number;
                    break;
                case "plandays":
                    if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) &&
                        number >= 0 && number <= 365)
                        PlanDays = number;
                    break;
                case "plannext":
                    PlanNextUtc = ParseDate(value);
                    break;
                case "lastcleanup":
                    LastCleanupUtc = ParseDate(value);
                    break;
                case "lastcleanupcount":
                    if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) &&
                        number >= 0)
                        LastCleanupCount = number;
                    break;
                case "lastcleanupbytes":
                    long bytes;
                    if (Int64.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes) &&
                        bytes >= 0)
                        LastCleanupBytes = bytes;
                    break;
                case "autostart":
                    AutoStart = String.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "trayclose":
                    TrayOnClose = String.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "folder":
                    string[] parts = value.Split('|');
                    if (parts.Length != 2) break;
                    Scope kind = parts[0] == "W" ? Scope.WeChat : Scope.Downloads;
                    string path;
                    try { path = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1])); }
                    catch (FormatException) { break; }
                    catch (ArgumentException) { break; }
                    if (FileScanner.IsDrivePath(path) && path.Length > 3 && Directory.Exists(path) &&
                        !Folders.Exists(folder => String.Equals(folder.Path, path, StringComparison.OrdinalIgnoreCase)))
                        Folders.Add(new ScanFolder(path, kind, true));
                    break;
            }
        }

        private static DateTime? ParseDate(string value)
        {
            DateTime date;
            return DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out date) ? (DateTime?)date : null;
        }

        private static string DefaultPath()
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return String.IsNullOrEmpty(root) ? null : Path.Combine(root, "DiskCleaner", "settings.ini");
        }
    }
}
