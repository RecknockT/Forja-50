using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MiIALocal.Core;

internal static class GromiGame
{
    internal static uint CpuLimit(int game) => game == 0 ? 0u : 180u;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    private static int Foreground()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        return (int)id;
    }

    internal static int Game()
    {
        var matches = Process.GetProcessesByName("cod");
        try
        {
            if (matches.Length > 0) return matches[0].Id;
        }
        finally { foreach (var p in matches) p.Dispose(); }
        // Windows identifies exclusive full-screen Direct3D games.
        return SHQueryUserNotificationState(out var state) == 0 && state == 3 ? Foreground() : 0;
    }
}
