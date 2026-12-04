using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiskCleaner
{
    internal sealed class RestoreReport
    {
        public int Attempted;
        public readonly List<string> Restored = new List<string>();
        public readonly List<string> Missing = new List<string>();
        public readonly List<string> Failed = new List<string>();
        public string Error;

        public int Unrecovered { get { return Missing.Count + Failed.Count; } }
    }

    // Undo uses the same Windows Recycle Bin entry that the cleanup created.
    // It never permanently deletes anything; a missing or ambiguous entry is
    // reported and left untouched.
    internal static class RecycleBinRestore
    {
        private const int RecycleBinFolder = 10;

        public static RestoreReport Restore(IEnumerable<string> paths, DateTime sinceUtc, DateTime untilUtc)
        {
            var report = new RestoreReport();
            List<string> wanted = paths.Where(path => !String.IsNullOrEmpty(path))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            report.Attempted = wanted.Count;
            if (wanted.Count == 0) return report;
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                throw new InvalidOperationException("撤销需要在 Windows 单线程单元中运行。");

            var wantedSet = new HashSet<string>(wanted, StringComparer.OrdinalIgnoreCase);
            var matches = new Dictionary<string, Match>(StringComparer.OrdinalIgnoreCase);
            object shell = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) throw new InvalidOperationException("Windows Shell 不可用。");
                shell = Activator.CreateInstance(shellType);
                dynamic shellApplication = shell;
                dynamic folder = shellApplication.Namespace(RecycleBinFolder);
                if (folder == null) throw new InvalidOperationException("无法读取回收站。");
                dynamic items = folder.Items();
                int count = items == null ? 0 : (int)items.Count;
                for (int index = 0; index < count; index++)
                {
                    dynamic item = items.Item(index);
                    if (item == null) continue;
                    string original;
                    DateTime deletedUtc;
                    if (!TryOriginalPath(item, out original) || !wantedSet.Contains(original)) continue;
                    if (!TryDeletedUtc(item, out deletedUtc)) continue;
                    if (deletedUtc < sinceUtc || deletedUtc > untilUtc) continue;
                    Match current;
                    if (!matches.TryGetValue(original, out current) || current.DeletedUtc < deletedUtc)
                        matches[original] = new Match(item, deletedUtc);
                }
            }
            catch (Exception error)
            {
                report.Error = error.Message;
            }

            foreach (string path in wanted)
            {
                Match match;
                if (!matches.TryGetValue(path, out match))
                {
                    report.Missing.Add(path);
                    continue;
                }
                if (File.Exists(path))
                {
                    report.Failed.Add(path + "  —  目标位置已有同名文件");
                    continue;
                }
                try
                {
                    dynamic item = match.Item;
                    dynamic verbs = item.Verbs();
                    dynamic restore = null;
                    if (verbs != null)
                    {
                        int verbCount = (int)verbs.Count;
                        for (int index = 0; index < verbCount; index++)
                        {
                            dynamic verb = verbs.Item(index);
                            string name = verb == null ? "" : Convert.ToString(verb.Name);
                            if (IsRestoreVerb(name)) { restore = verb; break; }
                        }
                    }
                    if (restore == null)
                    {
                        report.Failed.Add(path + "  —  回收站未提供还原命令");
                        continue;
                    }
                    restore.DoIt();
                    if (WaitForFile(path, 2200)) report.Restored.Add(path);
                    else report.Failed.Add(path + "  —  Windows 未还原文件");
                }
                catch (Exception error)
                {
                    report.Failed.Add(path + "  —  " + error.Message);
                }
            }

            if (shell != null && Marshal.IsComObject(shell))
            {
                try { Marshal.ReleaseComObject(shell); }
                catch (ArgumentException) { }
            }
            return report;
        }

        private static bool TryOriginalPath(dynamic item, out string path)
        {
            path = null;
            try
            {
                string name = Convert.ToString(item.Name);
                string from = Convert.ToString(item.ExtendedProperty("System.Recycle.DeletedFrom"));
                if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(from)) return false;
                path = Path.Combine(from, name);
                return path.Length > 3 && path[1] == ':' && path[2] == '\\';
            }
            catch (Exception) { return false; }
        }

        private static bool TryDeletedUtc(dynamic item, out DateTime deletedUtc)
        {
            deletedUtc = DateTime.MinValue;
            try
            {
                object raw = item.ExtendedProperty("System.Recycle.DateDeleted");
                if (raw is DateTime)
                {
                    // The shell property is the recycle-bin FILETIME, exposed as UTC.
                    deletedUtc = DateTime.SpecifyKind((DateTime)raw, DateTimeKind.Utc);
                    return true;
                }
                string text = Convert.ToString(raw);
                DateTime parsed;
                // Shell may display this as M/d/yyyy even when the process culture
                // is zh-CN; it is a UTC timestamp, not local wall-clock time.
                if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed) ||
                    DateTime.TryParse(text, CultureInfo.CurrentCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
                {
                    deletedUtc = parsed;
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static bool IsRestoreVerb(string name)
        {
            if (String.IsNullOrEmpty(name)) return false;
            return name.IndexOf("还原", StringComparison.Ordinal) >= 0 ||
                name.IndexOf("恢复", StringComparison.Ordinal) >= 0 ||
                name.IndexOf("复原", StringComparison.Ordinal) >= 0 ||
                name.IndexOf("Restore", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Undelete", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool WaitForFile(string path, int milliseconds)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < until)
            {
                if (File.Exists(path)) return true;
                Thread.Sleep(80);
            }
            return File.Exists(path);
        }

        private sealed class Match
        {
            public readonly object Item;
            public readonly DateTime DeletedUtc;

            public Match(object item, DateTime deletedUtc)
            {
                Item = item;
                DeletedUtc = deletedUtc;
            }
        }
    }
}
