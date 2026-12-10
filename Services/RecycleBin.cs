using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace BF6_Voice_Switcher
{
    /// <summary>
    /// 把文件/目录移入 Windows 回收站（可还原），而不是永久删除。
    /// 使用 shell32 的 SHFileOperation + FOF_ALLOWUNDO 实现。
    /// </summary>
    internal static class RecycleBin
    {
        private const uint FO_DELETE = 0x0003;

        private const ushort FOF_SILENT = 0x0004;
        private const ushort FOF_NOCONFIRMATION = 0x0010;
        private const ushort FOF_ALLOWUNDO = 0x0040;
        private const ushort FOF_NOERRORUI = 0x0400;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string? pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string? pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

        /// <summary>
        /// 将存在的路径移入回收站。返回是否成功；失败时 <paramref name="error"/> 给出原因。
        /// 不存在的路径会被忽略。
        /// </summary>
        public static bool TryMoveToRecycleBin(IEnumerable<string> paths, out string error)
        {
            error = string.Empty;

            var existing = paths
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(p => Directory.Exists(p) || File.Exists(p))
                .ToList();

            if (existing.Count == 0)
            {
                return true; // 没有需要删除的内容，视为成功
            }

            // 每个路径以 \0 分隔，列表以双 \0 结束。
            var from = string.Join("\0", existing) + "\0\0";

            var op = new SHFILEOPSTRUCT
            {
                hwnd = IntPtr.Zero,
                wFunc = FO_DELETE,
                pFrom = from,
                pTo = null,
                fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI),
                fAnyOperationsAborted = false,
                hNameMappings = IntPtr.Zero,
                lpszProgressTitle = null,
            };

            var result = SHFileOperation(ref op);
            if (result != 0)
            {
                error = $"系统错误码 {result}";
                return false;
            }

            if (op.fAnyOperationsAborted)
            {
                error = "操作被取消或中途中断。";
                return false;
            }

            return true;
        }
    }
}
