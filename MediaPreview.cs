using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace DiskCleaner
{
    internal static class MediaPreview
    {
        private const int PreviewSize = 1024;
        private const long MaxImageBytes = 64L * 1024 * 1024;
        private const int MaxLegacyImageBytes = 32 * 1024 * 1024;
        private const long MaxImagePixels = 64L * 1024 * 1024;
        private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
        private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
        private const FileAttributes PlaceholderFlags = FileAttributes.ReparsePoint | FileAttributes.Offline |
            RecallOnOpen | RecallOnDataAccess;
        private const uint ThumbnailOnly = 0x00000008;
        private static readonly HashSet<string> DirectImages = Extensions(".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff");
        private static readonly HashSet<string> ShellImages = Extensions(".webp", ".heic", ".heif", ".avif");
        private static readonly HashSet<string> Videos = Extensions(".mp4", ".mov", ".m4v", ".avi", ".mkv", ".webm", ".wmv", ".mpeg", ".mpg", ".3gp");
        private static readonly byte[][] LegacyImageSignatures = {
            new byte[] { 0xff, 0xd8, 0xff },
            new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a },
            new byte[] { 0x47, 0x49, 0x46, 0x38, 0x37, 0x61 },
            new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }
        };

        public static bool IsMedia(string path, bool allowWeChatDat = false)
        {
            string extension = Path.GetExtension(path);
            return DirectImages.Contains(extension) || ShellImages.Contains(extension) || Videos.Contains(extension) ||
                (allowWeChatDat && IsDat(extension)) || DocumentPreview.IsDocument(path);
        }

        public static bool IsVideo(string path)
        {
            return Videos.Contains(Path.GetExtension(path));
        }

        // The caller runs this on a background STA thread and owns the resulting bitmap.
        public static Bitmap Load(string path, bool allowWeChatDat = false)
        {
            try
            {
                if (!IsMedia(path, allowWeChatDat) || !IsLocalFile(path)) return null;
                if (DocumentPreview.IsDocument(path)) return DocumentPreview.Load(path);
                string extension = Path.GetExtension(path);
                if (IsDat(extension)) return LoadLegacyImage(path);
                if (DirectImages.Contains(extension))
                {
                    Bitmap image = LoadRaster(path);
                    if (image != null) return image;
                }
                return LoadShellThumbnail(path);
            }
            catch (ArgumentException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (ExternalException) { return null; }
            catch (OutOfMemoryException) { return null; }
        }

        private static HashSet<string> Extensions(params string[] extensions)
        {
            return new HashSet<string>(extensions, StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsDat(string extension)
        {
            return String.Equals(extension, ".dat", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsLocalFile(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length <= 3 || !Char.IsLetter(path[0]) ||
                path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 || path.IndexOf('/') >= 0 ||
                !String.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase)) return false;

            string root = Path.GetPathRoot(path);
            if (!FileScanner.IsDriveAvailable(path[0])) return false;
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & (PlaceholderFlags | FileAttributes.System | FileAttributes.Directory | FileAttributes.Device)) != 0)
                return false;

            for (string parent = Path.GetDirectoryName(path); !String.Equals(parent, root, StringComparison.OrdinalIgnoreCase);
                parent = Path.GetDirectoryName(parent))
                if ((File.GetAttributes(parent) & PlaceholderFlags) != 0) return false;
            return true;
        }

        private static Bitmap LoadRaster(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length == 0 || stream.Length > MaxImageBytes) return null;
                return DecodeRaster(stream);
            }
        }

        private static Bitmap LoadLegacyImage(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = stream.Length;
                if (length < 8 || length > MaxLegacyImageBytes) return null;

                var header = new byte[8];
                if (!ReadAll(stream, header)) return null;
                int key = LegacyImageKey(header);
                if (key < 0) return null;

                // The recognized legacy formats differ from the source by a single byte
                // repeated throughout the file. Leave the original untouched.
                stream.Position = 0;
                var data = new byte[(int)length];
                if (!ReadAll(stream, data)) return null;
                for (int i = 0; i < data.Length; i++) data[i] ^= (byte)key;
                using (var decoded = new MemoryStream(data, false)) return DecodeRaster(decoded);
            }
        }

        private static int LegacyImageKey(byte[] header)
        {
            foreach (byte[] signature in LegacyImageSignatures)
            {
                int key = header[0] ^ signature[0];
                int index = 1;
                while (index < signature.Length && (header[index] ^ key) == signature[index]) index++;
                if (index == signature.Length) return key;
            }
            return -1;
        }

        private static bool ReadAll(Stream stream, byte[] buffer)
        {
            int read = 0;
            while (read < buffer.Length)
            {
                int count = stream.Read(buffer, read, buffer.Length - read);
                if (count == 0) return false;
                read += count;
            }
            return true;
        }

        private static Bitmap DecodeRaster(Stream stream)
        {
            using (Image image = Image.FromStream(stream, false, false))
            {
                if (image.Width <= 0 || image.Height <= 0 || (long)image.Width * image.Height > MaxImagePixels)
                    return null;
                ApplyOrientation(image);
                return CopyForPreview(image);
            }
        }

        internal static Bitmap CopyForPreview(Image image)
        {
            double scale = Math.Min(1, (double)PreviewSize / Math.Max(image.Width, image.Height));
            int width = Math.Max(1, (int)Math.Round(image.Width * scale));
            int height = Math.Max(1, (int)Math.Round(image.Height * scale));
            var copy = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            try
            {
                using (Graphics canvas = Graphics.FromImage(copy))
                {
                    canvas.CompositingMode = CompositingMode.SourceCopy;
                    canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    canvas.DrawImage(image, new Rectangle(0, 0, width, height), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
                }
                copy.Tag = new Size(image.Width, image.Height);
                return copy;
            }
            catch
            {
                copy.Dispose();
                throw;
            }
        }

        private static void ApplyOrientation(Image image)
        {
            const int OrientationId = 0x112;
            if (Array.IndexOf(image.PropertyIdList, OrientationId) < 0) return;
            PropertyItem item = image.GetPropertyItem(OrientationId);
            if (item.Type != 3 || item.Value.Length < 2) return;
            var transforms = new[] { RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX,
                RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate180FlipX, RotateFlipType.Rotate90FlipX,
                RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone };
            int orientation = BitConverter.ToUInt16(item.Value, 0);
            if (orientation > 1 && orientation <= transforms.Length) image.RotateFlip(transforms[orientation - 1]);
        }

        internal static Bitmap LoadShellThumbnail(string path)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory shell = null;
            IntPtr handle = IntPtr.Zero;
            try
            {
                int result = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out shell);
                if (result < 0 || shell == null) return null;
                result = shell.GetImage(new NativeSize(PreviewSize, PreviewSize), ThumbnailOnly, out handle);
                if (result < 0 || handle == IntPtr.Zero) return null;
                using (Bitmap shellImage = Image.FromHbitmap(handle)) return CopyForPreview(shellImage);
            }
            finally
            {
                if (handle != IntPtr.Zero) DeleteObject(handle);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeSize
        {
            public readonly int Width;
            public readonly int Height;

            public NativeSize(int width, int height)
            {
                Width = width;
                Height = height;
            }
        }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(NativeSize requestedSize, uint flags, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindingContext, ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr objectHandle);
    }
}
