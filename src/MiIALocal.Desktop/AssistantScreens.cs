using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace MiIALocal.Desktop;

// Cursor, ventanas y áreas de trabajo comparten las coordenadas de escritorio de Win32.
internal static class AssistantScreens
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Pixel(int x, int y)
    {
        public int X = x, Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Box
    {
        internal int Left, Top, Right, Bottom;
        internal readonly int Width => Right - Left;
        internal readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal int Size;
        internal Box Screen, Work;
        internal uint Flags;
    }

    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Pixel position);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Pixel point, uint flags);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Box rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    private static bool WorkArea(nint monitor, out Box area)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var ok = GetMonitorInfo(monitor, ref info);
        area = info.Work;
        return ok;
    }

    private static int Fit(int pos, int low, int high) => Math.Clamp(pos, low, Math.Max(low, high));
    private static void Move(nint handle, int x, int y) =>
        SetWindowPos(handle, 0, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); // conservar tamaño, orden y foco

    internal static bool Bounds(Window window, out Box box) => GetWindowRect(new WindowInteropHelper(window).Handle, out box);

    internal static void Drag(Window pet, Pixel cursor, Point anchor, bool released)
    {
        var handle = new WindowInteropHelper(pet).Handle;
        if (!WorkArea(MonitorFromPoint(cursor, 2), out var area)) return;
        // Un cambio de monitor puede modificar el tamaño en píxeles al aplicar el nuevo DPI.
        for (int i = 0; i < 2 && GetWindowRect(handle, out var box); i++)
        {
            var x = cursor.X - (int)Math.Round(anchor.X * box.Width);
            var y = cursor.Y - (int)Math.Round(anchor.Y * box.Height);
            if (released)
            {
                x = Fit(x, area.Left, area.Right - box.Width);
                y = Fit(y, area.Top, area.Bottom - box.Height);
            }
            if (box.Left == x && box.Top == y) break;
            Move(handle, x, y);
        }
    }

    internal static void Constrain(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0 || !GetWindowRect(handle, out var box) || !WorkArea(MonitorFromWindow(handle, 2), out var area)) return;
        var x = Fit(box.Left, area.Left, area.Right - box.Width);
        var y = Fit(box.Top, area.Top, area.Bottom - box.Height);
        if (x != box.Left || y != box.Top) Move(handle, x, y);
    }

    internal static void Arrange(Window pet, AssistantChat chat, bool constrain)
    {
        if (chat.Detached)
        {
            if (constrain) { Constrain(pet); Constrain(chat); }
            return;
        }
        var handle = new WindowInteropHelper(pet).Handle;
        if (handle == 0 || !GetWindowRect(handle, out var box) || !WorkArea(MonitorFromWindow(handle, 2), out var area)) return;
        if (constrain)
        {
            var x = Fit(box.Left, area.Left, area.Right - box.Width);
            var y = Fit(box.Top, area.Top, area.Bottom - box.Height);
            if (x != box.Left || y != box.Top) Move(handle, x, y);
            if (!GetWindowRect(handle, out box)) return;
        }
        var panel = new WindowInteropHelper(chat).Handle;
        if (panel == 0) return;
        for (int i = 0; i < 2 && GetWindowRect(panel, out var size); i++)
        {
            var gap = Math.Max(4, size.Height / 56);
            var x = box.Right - size.Width;
            var y = box.Top - gap - size.Height;
            if (y < area.Top)
            {
                y = box.Bottom + gap;
                if (y + size.Height > area.Bottom)
                {
                    x = box.Left - gap - size.Width >= area.Left ? box.Left - gap - size.Width : box.Right + gap;
                    y = box.Top;
                }
            }
            x = Fit(x, area.Left, area.Right - size.Width);
            y = Fit(y, area.Top, area.Bottom - size.Height);
            if (x == size.Left && y == size.Top) break;
            Move(panel, x, y);
        }
    }
}
