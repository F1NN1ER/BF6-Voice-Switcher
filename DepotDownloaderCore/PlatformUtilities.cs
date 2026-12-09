// Minimal PlatformUtilities for in-process use on Windows.
// (The original file's console-launch helper depends on CsWin32; not needed for GUI hosting.)

namespace DepotDownloader
{
    internal static class PlatformUtilities
    {
        public static void SetExecutable(string path, bool value)
        {
            // Windows 不依赖可执行位；Linux/macOS 支持由官方逻辑处理，此处不需要。
        }
    }
}
