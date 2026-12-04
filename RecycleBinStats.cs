using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DiskCleaner
{
    internal sealed class RecycleBinInfo
    {
        public long Bytes;
        public long Items;
        public int Drives;
    }

    internal static class RecycleBinStats
    {
        public static RecycleBinInfo Read(IEnumerable<char> letters)
        {
            var result = new RecycleBinInfo();
            foreach (char letter in letters)
            {
                char upper = Char.ToUpperInvariant(letter);
                if (upper < 'A' || upper > 'Z') continue;
                string root = upper + ":\\";
                try
                {
                    if (!FileScanner.IsDriveAvailable(upper)) continue;
                    var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                    if (SHQueryRecycleBinW(root, ref info) != 0) continue;
                    result.Bytes += info.i64Size;
                    result.Items += info.i64NumItems;
                    result.Drives++;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
                catch (ArgumentException) { }
            }
            return result;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHQueryRecycleBinW(string root, ref SHQUERYRBINFO info);
    }
}
