// Simplified progress reporter for in-process usage by BF6 Voice Switcher.
// Emits machine-readable progress lines that the WPF UI parses; no console required.

using System;
using System.Threading;

namespace DepotDownloader;

internal static class Ansi
{
    public enum ProgressState
    {
        Hidden = 0,
        Default = 1,
        Error = 2,
        Indeterminate = 3,
        Warning = 4,
    }

    private static long lastProgressTicks;

    public static void Init()
    {
    }

    public static void Progress(ulong downloaded, ulong total)
    {
        Progress(downloaded, total, downloaded);
    }

    public static void Progress(ulong downloaded, ulong total, ulong compressedBytes)
    {
        var now = Environment.TickCount64;
        if (now - Interlocked.Read(ref lastProgressTicks) < 200)
        {
            return;
        }

        Interlocked.Exchange(ref lastProgressTicks, now);
        Console.Write($"[PROGRESS] {downloaded} {total} {compressedBytes}\n");
    }

    public static void Progress(ProgressState state, byte progress = 0)
    {
        // 状态条在 GUI 中由界面自己绘制，这里无需输出。
    }
}
