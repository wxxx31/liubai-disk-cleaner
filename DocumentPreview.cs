using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace DiskCleaner
{
    // First-page previews for PDF and Word documents.
    //
    // PDF: Windows.Data.Pdf is part of Windows 10/11. It is invoked through reflection so
    // the build does not need the Windows SDK. If it is unavailable, the shell thumbnail
    // handler is tried and the preview is simply omitted when neither can render.
    //
    // Word: an embedded OOXML thumbnail is used when it is not blank. Otherwise the file is
    // opened read-only in a hidden Word (or WPS) automation instance and only page 1 is
    // exported to a temporary PDF, which is then rendered by the PDF path. Automation is
    // skipped when Word/WPS already has a visible window, and is bounded by a timeout.
    internal static class DocumentPreview
    {
        private const long MaxThumbnailBytes = 8L * 1024 * 1024;
        private const long MaxPdfPixels = 64L * 1024 * 1024;
        private static readonly HashSet<string> PdfExtensions = Names(".pdf");
        private static readonly HashSet<string> OpenXmlWordExtensions = Names(".docx", ".docm", ".dotx", ".dotm");
        private static readonly HashSet<string> WordExtensions = Names(".docx", ".docm", ".dotx", ".dotm", ".doc", ".rtf");
        private static readonly string[] ThumbnailEntries = {
            "docProps/thumbnail.jpeg", "docProps/thumbnail.jpg", "docProps/thumbnail.png"
        };

        public static bool IsDocument(string path)
        {
            return IsPdf(path) || IsWord(path);
        }

        public static bool IsPdf(string path)
        {
            return PdfExtensions.Contains(Path.GetExtension(path ?? ""));
        }

        public static bool IsWord(string path)
        {
            return WordExtensions.Contains(Path.GetExtension(path ?? ""));
        }

        public static Bitmap Load(string path)
        {
            if (IsPdf(path))
            {
                Bitmap rendered = PdfFirstPageRenderer.Render(path);
                Bitmap prepared = Prepare(rendered);
                if (prepared != null) return prepared;
                return Prepare(MediaPreview.LoadShellThumbnail(path));
            }

            if (!IsWord(path)) return null;

            if (OpenXmlWordExtensions.Contains(Path.GetExtension(path ?? "")))
            {
                Bitmap embedded = Prepare(LoadOpenXmlThumbnail(path));
                if (embedded != null) return embedded;
            }

            // A real first page is more useful than a generic shell icon. Word/WPS
            // automation is only attempted when no visible Office window is open.
            Bitmap page = Prepare(WordComPreview.Render(path));
            if (page != null) return page;
            return Prepare(MediaPreview.LoadShellThumbnail(path));
        }

        private static Bitmap Prepare(Bitmap bitmap)
        {
            if (bitmap == null) return null;
            if (IsNearlyBlank(bitmap))
            {
                bitmap.Dispose();
                return null;
            }
            return TrimMargins(bitmap);
        }

        // A document page is mostly white. Trimming the unused margins makes a
        // first-page preview readable in the narrow preview pane without magnifying
        // a full A4 page down to a thumbnail.
        private static Bitmap TrimMargins(Bitmap source)
        {
            int width = source.Width;
            int height = source.Height;
            if (width <= 0 || height <= 0) return source;
            Rectangle bounds = Rectangle.Empty;
            try
            {
                BitmapData data = source.LockBits(new Rectangle(0, 0, width, height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int stride = data.Stride;
                    var pixels = new byte[stride * height];
                    Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                    int minX = width, minY = height, maxX = -1, maxY = -1;
                    for (int y = 0; y < height; y++)
                    {
                        int row = y * stride;
                        for (int x = 0; x < width; x++)
                        {
                            int offset = row + x * 4;
                            byte blue = pixels[offset];
                            byte green = pixels[offset + 1];
                            byte red = pixels[offset + 2];
                            byte alpha = pixels[offset + 3];
                            if (alpha <= 16 || (red >= 246 && green >= 246 && blue >= 246)) continue;
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                    if (maxX < minX || maxY < minY) return source;
                    int padding = Math.Max(8, Math.Min(width, height) / 40);
                    minX = Math.Max(0, minX - padding);
                    minY = Math.Max(0, minY - padding);
                    maxX = Math.Min(width - 1, maxX + padding);
                    maxY = Math.Min(height - 1, maxY + padding);
                    bounds = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
                }
                finally { source.UnlockBits(data); }
            }
            catch (ArgumentException) { return source; }
            catch (ExternalException) { return source; }
            catch (OutOfMemoryException) { return source; }

            if (bounds.Width >= width && bounds.Height >= height) return source;
            try
            {
                object tag = source.Tag;
                Bitmap cropped = source.Clone(bounds, source.PixelFormat);
                cropped.Tag = tag;
                source.Dispose();
                return cropped;
            }
            catch (ArgumentException) { return source; }
            catch (OutOfMemoryException) { return source; }
        }

        private static HashSet<string> Names(params string[] names)
        {
            return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        }

        private static Bitmap LoadOpenXmlThumbnail(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry entry = archive.Entries.FirstOrDefault(item =>
                        ThumbnailEntries.Any(name => String.Equals(item.FullName, name, StringComparison.OrdinalIgnoreCase)));
                    if (entry == null || entry.Length <= 4 || entry.Length > MaxThumbnailBytes) return null;

                    byte[] data = ReadLimited(entry, MaxThumbnailBytes);
                    if (data == null) return null;
                    using (var memory = new MemoryStream(data, false))
                    using (Image image = Image.FromStream(memory, false, false))
                    {
                        if (!image.RawFormat.Equals(ImageFormat.Jpeg) && !image.RawFormat.Equals(ImageFormat.Png))
                            return null;
                        if (image.Width <= 0 || image.Height <= 0 ||
                            (long)image.Width * image.Height > MaxPdfPixels) return null;
                        return MediaPreview.CopyForPreview(image);
                    }
                }
            }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (OutOfMemoryException) { return null; }
        }

        private static byte[] ReadLimited(ZipArchiveEntry entry, long limit)
        {
            using (Stream source = entry.Open())
            using (var memory = new MemoryStream())
            {
                var buffer = new byte[8192];
                long total = 0;
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > limit) return null;
                    memory.Write(buffer, 0, read);
                }
                return memory.ToArray();
            }
        }

        private static bool IsNearlyBlank(Bitmap bitmap)
        {
            if (bitmap == null) return true;
            int stepX = Math.Max(1, bitmap.Width / 96);
            int stepY = Math.Max(1, bitmap.Height / 96);
            int samples = 0;
            int ink = 0;
            for (int y = 0; y < bitmap.Height; y += stepY)
                for (int x = 0; x < bitmap.Width; x += stepX)
                {
                    Color pixel = bitmap.GetPixel(x, y);
                    samples++;
                    if (pixel.A > 16 && (pixel.R < 246 || pixel.G < 246 || pixel.B < 246)) ink++;
                }
            return samples == 0 || (long)ink * 1000 < samples;
        }

        private static class WordComPreview
        {
            private static readonly string[] ProgramIds = { "Word.Application", "KWPS.Application" };
            private static readonly object Gate = new object();
            private static DateTime unavailableUntil = DateTime.MinValue;

            public static Bitmap Render(string path)
            {
                lock (Gate)
                {
                    if (DateTime.UtcNow < unavailableUntil) return null;
                }
                if (VisibleOfficeWindow()) return null;

                var job = new BitmapJob();
                var thread = new Thread(() =>
                {
                    Bitmap result = null;
                    try { result = Export(path); }
                    catch (Exception) { result = null; }
                    finally { job.Complete(result); }
                }) { IsBackground = true };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                if (!job.Wait(12000)) return null;
                return job.Take();
            }

            private static Bitmap Export(string path)
            {
                bool created = false;
                foreach (string programId in ProgramIds)
                {
                    string temporary = Path.Combine(Path.GetTempPath(),
                        "DiskCleaner-word-" + Guid.NewGuid().ToString("N") + ".pdf");
                    dynamic application = null;
                    dynamic document = null;
                    try
                    {
                        Type type = Type.GetTypeFromProgID(programId);
                        if (type == null) continue;
                        application = Activator.CreateInstance(type);
                        created = true;
                        application.Visible = false;
                        try { application.DisplayAlerts = 0; } catch (Exception) { }
                        try { application.AutomationSecurity = 3; } catch (Exception) { }
                        document = application.Documents.Open(path, false, true);
                        document.ExportAsFixedFormat(temporary, 17, false, 0, 3, 1, 1);
                    }
                    catch (Exception) { }
                    finally
                    {
                        if (document != null) { try { document.Close(0); } catch (Exception) { } }
                        if (application != null) { try { application.Quit(0); } catch (Exception) { } }
                        // Do not release the automation RCWs after quitting the Office
                        // process: some WPS versions tear down the STA during release.
                    }

                    if (File.Exists(temporary))
                    {
                        try { return PdfFirstPageRenderer.Render(temporary); }
                        finally
                        {
                            try { File.Delete(temporary); } catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                        }
                    }
                }

                if (!created)
                {
                    lock (Gate) { unavailableUntil = DateTime.UtcNow.AddMinutes(5); }
                }
                return null;
            }

            private static bool VisibleOfficeWindow()
            {
                foreach (string name in new[] { "WINWORD", "wps" })
                {
                    Process[] processes;
                    try { processes = Process.GetProcessesByName(name); }
                    catch (Exception) { continue; }
                    foreach (Process process in processes)
                        try
                        {
                            if (process.MainWindowHandle != IntPtr.Zero) return true;
                        }
                        finally { process.Dispose(); }
                }
                return false;
            }

            private sealed class BitmapJob
            {
                private readonly object gate = new object();
                private Bitmap result;
                private bool done;
                private bool abandoned;

                public void Complete(Bitmap bitmap)
                {
                    lock (gate)
                    {
                        if (abandoned)
                        {
                            if (bitmap != null) bitmap.Dispose();
                            return;
                        }
                        result = bitmap;
                        done = true;
                        Monitor.PulseAll(gate);
                    }
                }

                public bool Wait(int milliseconds)
                {
                    lock (gate)
                    {
                        if (!done) Monitor.Wait(gate, milliseconds);
                        if (done) return true;
                        abandoned = true;
                        return false;
                    }
                }

                public Bitmap Take()
                {
                    lock (gate)
                    {
                        Bitmap bitmap = result;
                        result = null;
                        return bitmap;
                    }
                }
            }
        }

        private static class PdfFirstPageRenderer
        {
            public static Bitmap Render(string path)
            {
                try { return RenderCore(path); }
                catch (Exception) { return null; }
            }

            private static Bitmap RenderCore(string path)
            {
                Type storageFileType = WinRtType("Windows.Storage.StorageFile", "Windows.Storage");
                Type pdfType = WinRtType("Windows.Data.Pdf.PdfDocument", "Windows.Data");
                Type pageType = WinRtType("Windows.Data.Pdf.PdfPage", "Windows.Data");
                Type optionsType = WinRtType("Windows.Data.Pdf.PdfPageRenderOptions", "Windows.Data");
                Type accessModeType = WinRtType("Windows.Storage.FileAccessMode", "Windows.Storage");
                if (storageFileType == null || pdfType == null || pageType == null ||
                    optionsType == null || accessModeType == null) return null;

                MethodInfo getFile = storageFileType.GetMethods().FirstOrDefault(m =>
                    m.Name == "GetFileFromPathAsync" && m.GetParameters().Length == 1);
                MethodInfo loadDocument = pdfType.GetMethods().FirstOrDefault(m =>
                    m.Name == "LoadFromFileAsync" && m.GetParameters().Length == 1 &&
                    m.GetParameters()[0].ParameterType.Name == "IStorageFile");
                MethodInfo getPage = pdfType.GetMethods().FirstOrDefault(m =>
                    m.Name == "GetPage" && m.GetParameters().Length == 1);
                MethodInfo openAsync = storageFileType.GetMethods().FirstOrDefault(m =>
                    m.Name == "OpenAsync" && m.GetParameters().Length == 1);
                if (getFile == null || loadDocument == null || getPage == null || openAsync == null) return null;

                object file = Await(getFile.Invoke(null, new object[] { path }), getFile.ReturnType);
                object document = Await(loadDocument.Invoke(null, new object[] { file }), loadDocument.ReturnType);
                if (document == null) return null;
                object page = null;
                string temporary = Path.Combine(Path.GetTempPath(),
                    "DiskCleaner-pdf-" + Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    object count = pdfType.GetProperty("PageCount").GetValue(document, null);
                    if (count == null || Convert.ToInt32(count) < 1) return null;
                    page = getPage.Invoke(document, new object[] { (uint)0 });
                    if (page == null) return null;

                    using (File.Create(temporary)) { }
                    object target = Await(getFile.Invoke(null, new object[] { temporary }), getFile.ReturnType);
                    object mode = Enum.Parse(accessModeType, "ReadWrite");
                    object stream = Await(openAsync.Invoke(target, new object[] { mode }), openAsync.ReturnType);
                    try
                    {
                        object options = Activator.CreateInstance(optionsType);
                        PropertyInfo width = optionsType.GetProperty("DestinationWidth");
                        if (width != null && width.CanWrite) width.SetValue(options, (uint)1024, null);
                        MethodInfo render = pageType.GetMethods().FirstOrDefault(m =>
                            m.Name == "RenderToStreamAsync" && m.GetParameters().Length == 2 &&
                            m.GetParameters()[1].ParameterType.FullName == optionsType.FullName);
                        if (render == null) return null;
                        Await(render.Invoke(page, new object[] { stream, options }), render.ReturnType);
                    }
                    finally { Close(stream); }

                    byte[] data = File.ReadAllBytes(temporary);
                    if (data.Length == 0) return null;
                    using (var memory = new MemoryStream(data, false))
                    using (Image image = Image.FromStream(memory, false, false))
                    {
                        if (image.Width <= 0 || image.Height <= 0 ||
                            (long)image.Width * image.Height > MaxPdfPixels) return null;
                        return MediaPreview.CopyForPreview(image);
                    }
                }
                finally
                {
                    Close(page);
                    Close(document);
                    try { File.Delete(temporary); } catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }

            private static Type WinRtType(string name, string assembly)
            {
                try
                {
                    return Type.GetType(name + ", " + assembly + ", ContentType=WindowsRuntime", false);
                }
                catch (Exception) { return null; }
            }

            private static object Await(object operation, Type operationType)
            {
                if (operation == null) return null;
                Type extensions = ExtensionsType();
                MethodInfo method;
                if (operationType.IsGenericType &&
                    operationType.GetGenericTypeDefinition().FullName == "Windows.Foundation.IAsyncOperation`1")
                {
                    Type resultType = operationType.GetGenericArguments()[0];
                    method = extensions.GetMethods().First(m => m.Name == "AsTask" && m.IsGenericMethodDefinition &&
                        m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsGenericType &&
                        m.GetParameters()[0].ParameterType.GetGenericTypeDefinition().FullName ==
                        "Windows.Foundation.IAsyncOperation`1");
                    var task = (Task)method.MakeGenericMethod(resultType).Invoke(null, new object[] { operation });
                    task.Wait();
                    return task.GetType().GetProperty("Result").GetValue(task, null);
                }
                if (operationType.FullName == "Windows.Foundation.IAsyncAction")
                {
                    method = extensions.GetMethods().First(m => m.Name == "AsTask" && !m.IsGenericMethod &&
                        m.GetParameters().Length == 1 &&
                        m.GetParameters()[0].ParameterType.FullName == "Windows.Foundation.IAsyncAction");
                    var task = (Task)method.Invoke(null, new object[] { operation });
                    task.Wait();
                    return null;
                }
                throw new InvalidOperationException("Unsupported WinRT operation.");
            }

            private static Type ExtensionsType()
            {
                string path = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "System.Runtime.WindowsRuntime.dll");
                Assembly assembly = Assembly.LoadFrom(path);
                Type type = assembly.GetType("System.WindowsRuntimeSystemExtensions");
                if (type == null) throw new InvalidOperationException("Windows runtime extensions unavailable.");
                return type;
            }

            private static void Close(object instance)
            {
                if (instance == null) return;
                var disposable = instance as IDisposable;
                if (disposable != null) { disposable.Dispose(); return; }
                MethodInfo close = instance.GetType().GetMethod("Close", Type.EmptyTypes);
                if (close != null) close.Invoke(instance, null);
            }
        }
    }
}
