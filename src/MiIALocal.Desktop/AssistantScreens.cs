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

    internal static Pixel Adjacent(Box area, Box anchor, Box other, bool chatLeads, out Pixel adjustment)
    {
        adjustment = default;
        var gap = Math.Max(4, (chatLeads ? anchor.Height : other.Height) / 56);
        var left = anchor.Left - gap - other.Width;
        var right = anchor.Right + gap;
        var y = Fit(anchor.Bottom - other.Height, area.Top, area.Bottom - other.Height);
        // El chat abre hacia el interior del monitor. Al arrastrarlo, el avatar
        // conserva su lado hasta que deje de caber en el área de trabajo.
        var preferRight = chatLeads
            ? other.Left + other.Right >= anchor.Left + anchor.Right
            : area.Right - anchor.Right >= anchor.Left - area.Left;
        if (preferRight && right + other.Width <= area.Right) return new(right, y);
        if (left >= area.Left) return new(left, y);
        if (right + other.Width <= area.Right) return new(right, y);

        var x = Fit(anchor.Right - other.Width, area.Left, area.Right - other.Width);
        var above = anchor.Top - gap - other.Height;
        var below = anchor.Bottom + gap;
        if (chatLeads && below + other.Height <= area.Bottom) return new(x, below);
        if (above >= area.Top) return new(x, above);
        if (below + other.Height <= area.Bottom) return new(x, below);

        // En áreas pequeñas elegimos el borde que deja más espacio libre.
        var horizontal = Math.Max(anchor.Left - area.Left, area.Right - anchor.Right);
        var vertical = Math.Max(anchor.Top - area.Top, area.Bottom - anchor.Bottom);
        var fitsAcross = area.Width >= anchor.Width + gap + other.Width;
        var fitsDown = area.Height >= anchor.Height + gap + other.Height;
        if (!fitsDown || (fitsAcross && horizontal - other.Width >= vertical - other.Height))
        {
            var useLeft = anchor.Left - area.Left == horizontal;
            if (fitsAcross) adjustment.X = (useLeft ? 1 : -1) * (other.Width + gap - horizontal);
            return new(useLeft ? area.Left : Math.Max(area.Left, area.Right - other.Width), y);
        }
        var useTop = anchor.Top - area.Top == vertical;
        adjustment.Y = (useTop ? 1 : -1) * (other.Height + gap - vertical);
        return new(x, useTop ? area.Top : area.Bottom - other.Height);
    }

    internal static void Arrange(Window anchor, Window other, bool constrain)
    {
        var handle = new WindowInteropHelper(anchor).Handle;
        if (handle == 0 || !GetWindowRect(handle, out var box) || !WorkArea(MonitorFromWindow(handle, 2), out var area)) return;
        if (constrain)
        {
            var x = Fit(box.Left, area.Left, area.Right - box.Width);
            var y = Fit(box.Top, area.Top, area.Bottom - box.Height);
            if (x != box.Left || y != box.Top) Move(handle, x, y);
            if (!GetWindowRect(handle, out box)) return;
        }
        var follower = new WindowInteropHelper(other).Handle;
        if (follower == 0) return;
        for (int i = 0; i < 2 && GetWindowRect(follower, out var size); i++)
        {
            var target = Adjacent(area, box, size, anchor is AssistantChat, out var adjust);
            if (constrain && (adjust.X != 0 || adjust.Y != 0))
            {
                Move(handle, box.Left + adjust.X, box.Top + adjust.Y);
                if (!GetWindowRect(handle, out box)) return;
            }
            if (target.X == size.Left && target.Y == size.Top) break;
            Move(follower, target.X, target.Y);
        }
    }
}
