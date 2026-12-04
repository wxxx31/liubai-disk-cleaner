using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiskCleaner
{
    internal static class RecycleBin
    {
        private static readonly Guid RecycleFolderId = new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
        private static readonly Guid TransferHandlerId = new Guid("D5E346A1-F753-4932-B403-4574800E2498");
        private const uint FileSystemPath = 0x80058000;
        private const int RecycledWithoutChildren = 0x00270008;
        private const FileAttributes CloudPlaceholder = (FileAttributes)0x00040000 | (FileAttributes)0x00400000;

        public static void Send(string path, IntPtr owner)
        {
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                throw new InvalidOperationException("清理需要在 Windows 单线程单元中运行。");

            path = ValidateFilePath(path);
            IShellItem source = null;
            IShellItem parent = null;
            IShellItem destination = null;
            IShellItem recycled = null;
            ITransferSource transfer = null;
            try
            {
                Guid shellItemId = typeof(IShellItem).GUID;
                Guid folderId = RecycleFolderId;
                Check(SHGetKnownFolderItem(ref folderId, 0, IntPtr.Zero, ref shellItemId, out destination));
                Check(SHCreateItemFromParsingName(path, IntPtr.Zero, ref shellItemId, out source));
                EnsureShellPath(source, path);
                Check(source.GetParent(out parent));

                Guid handlerId = TransferHandlerId;
                Guid transferId = typeof(ITransferSource).GUID;
                Check(parent.BindToHandler(IntPtr.Zero, ref handlerId, ref transferId, out transfer));

                // Request only a transfer into the Recycle Bin. Its separate RemoveItem method
                // is outside this interface declaration so callers cannot use it as a fallback.
                ValidateFilePath(path);
                RequireRemovableRecycleBin(path);
                int result = transfer.RecycleItem(source, destination, 0, out recycled);
                if (result != RecycledWithoutChildren)
                    Check(result);
                if (recycled == null)
                    throw new IOException("Windows 未返回回收站中的目标文件。");
            }
            finally
            {
                Release(recycled);
                Release(transfer);
                Release(parent);
                Release(source);
                Release(destination);
            }
        }

        private static string ValidateFilePath(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 4 || path[1] != ':' || path[2] != '\\' ||
                path.IndexOf(':', 2) >= 0 || path.IndexOf('/') >= 0)
                throw new IOException("请选择本地磁盘上的文件。");

            string fullPath = Path.GetFullPath(path);
            if (!String.Equals(path, fullPath, StringComparison.OrdinalIgnoreCase))
                throw new IOException("文件路径已变更，请重新扫描。");

            string root = Path.GetPathRoot(fullPath);
            if (!FileScanner.IsDriveAvailable(root[0]))
                throw new IOException("该本地磁盘当前不可用。");

            string entry = fullPath;
            while (!String.Equals(entry, root, StringComparison.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(entry);
                if (name.Length == 0 || name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal) ||
                    name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("该路径不适合移入回收站。");

                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | CloudPlaceholder)) != 0)
                    throw new IOException("已跳过链接、挂载点或云占位文件。");
                if (entry == fullPath && (attributes & (FileAttributes.Directory | FileAttributes.System | FileAttributes.Device)) != 0)
                    throw new IOException("只能回收普通文件。");

                entry = Path.GetDirectoryName(entry);
            }
            return fullPath;
        }

        private static void RequireRemovableRecycleBin(string path)
        {
            string root = Path.GetPathRoot(path);
            if (new DriveInfo(root).DriveType != DriveType.Removable) return;
            // The SDK packs SHQUERYRBINFO differently in 32-bit and 64-bit processes.
            var info = new byte[IntPtr.Size == 8 ? 24 : 20];
            BitConverter.GetBytes(info.Length).CopyTo(info, 0);
            if (SHQueryRecycleBinW(root, info) != 0)
                throw new IOException("Windows 未确认此可移动磁盘的回收站，已保留原文件。");
        }

        private static void EnsureShellPath(IShellItem item, string path)
        {
            IntPtr raw = IntPtr.Zero;
            try
            {
                Check(item.GetDisplayName(FileSystemPath, out raw));
                if (!String.Equals(Marshal.PtrToStringUni(raw), path, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Windows 解析出的文件路径与所选路径不同。");
            }
            finally
            {
                Marshal.FreeCoTaskMem(raw);
            }
        }

        private static void Check(int result)
        {
            switch (unchecked((uint)result))
            {
                case 0:
                    return;
                case 0x80070005:
                case 0x80270002:
                case 0x80270021:
                case 0x80270022:
                    throw new IOException("Windows 拒绝访问该文件或回收站。");
                case 0x80270027:
                case 0x80070020:
                    throw new IOException("文件正在使用，请关闭相关程序后重试。");
                case 0x80270036:
                case 0x8027003A:
                    throw new IOException("此文件无法移入回收站。");
                case 0x80270037:
                    throw new IOException("文件超过回收站容量限制。");
                default:
                    throw new IOException("Windows 无法完成回收操作（0x" + result.ToString("X8") + "）。");
            }
        }

        private static void Release(object instance)
        {
            if (instance != null)
                Marshal.ReleaseComObject(instance);
        }

        [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindingContext, ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetKnownFolderItem(ref Guid folderId, uint flags, IntPtr token, ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHQueryRecycleBinW(string root, [In, Out] byte[] info);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig]
            int BindToHandler(IntPtr bindingContext, ref Guid handlerId, ref Guid interfaceId,
                [MarshalAs(UnmanagedType.Interface)] out ITransferSource handler);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
        }

        [ComImport, Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITransferSource
        {
            // Slots before RecycleItem must match the Shell COM interface order.
            [PreserveSig] int Advise(IntPtr sink, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetProperties(IntPtr properties);
            [PreserveSig] int OpenItem(IShellItem item, uint flags, ref Guid interfaceId, out IntPtr resource);
            [PreserveSig] int MoveItem(IShellItem source, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name,
                uint flags, out IShellItem moved);
            [PreserveSig] int RecycleItem(IShellItem source, IShellItem destination, uint flags, out IShellItem recycled);
        }
    }
}
