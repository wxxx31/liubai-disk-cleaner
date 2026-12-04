using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace DiskCleaner
{
    internal sealed class DuplicateReport
    {
        public readonly HashSet<string> Paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public long ExtraBytes;
        public int Groups;
        public int Errors;
    }

    internal static class DuplicateAnalyzer
    {
        public static DuplicateReport Analyze(IEnumerable<Candidate> files, CancellationToken token,
            Action<int, int> progress)
        {
            var report = new DuplicateReport();
            var groups = files.Where(item => item.Bytes > 0)
                .GroupBy(item => item.Bytes)
                .Where(group => group.Count() > 1)
                .ToList();
            int total = groups.Sum(group => group.Count());
            int done = 0;
            foreach (var group in groups)
            {
                token.ThrowIfCancellationRequested();
                var byHash = new Dictionary<string, List<Candidate>>(StringComparer.OrdinalIgnoreCase);
                foreach (Candidate item in group)
                {
                    token.ThrowIfCancellationRequested();
                    string hash = HashFile(item.Path, token);
                    if (hash == null)
                    {
                        report.Errors++;
                    }
                    else
                    {
                        List<Candidate> list;
                        if (!byHash.TryGetValue(hash, out list))
                        {
                            list = new List<Candidate>();
                            byHash[hash] = list;
                        }
                        list.Add(item);
                    }
                    done++;
                    if (progress != null && (done % 16 == 0 || done == total))
                        progress(done, total);
                }
                foreach (List<Candidate> list in byHash.Values)
                {
                    if (list.Count < 2) continue;
                    report.Groups++;
                    long bytes = list[0].Bytes;
                    report.ExtraBytes += bytes * (list.Count - 1);
                    foreach (Candidate item in list) report.Paths.Add(item.Path);
                }
            }
            return report;
        }

        private static string HashFile(string path, CancellationToken token)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                using (var sha = SHA256.Create())
                {
                    var buffer = new byte[128 * 1024];
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        sha.TransformBlock(buffer, 0, read, buffer, 0);
                    }
                    sha.TransformFinalBlock(buffer, 0, 0);
                    return BitConverter.ToString(sha.Hash).Replace("-", "");
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
            catch (ArgumentException) { return null; }
        }
    }
}
