using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LilithMod;

internal interface ICharacterScreenLocator
{
    bool TryGetPlacementArea(out CharacterScreenPlacement placement);

    bool IsScreenPointVisible(float screenX, float screenY);
}

internal readonly record struct CharacterScreenPlacement(
    float CharacterX,
    float Left,
    float Bottom,
    float Right,
    float Top);

internal static class CharacterScreenLocator
{
    public static ICharacterScreenLocator Create()
    {
        return Environment.OSVersion.Platform == PlatformID.Win32NT
            ? new WindowsCharacterScreenLocator()
            : new UnavailableCharacterScreenLocator();
    }

    private sealed class UnavailableCharacterScreenLocator : ICharacterScreenLocator
    {
        public bool TryGetPlacementArea(out CharacterScreenPlacement placement)
        {
            placement = default;
            return false;
        }

        public bool IsScreenPointVisible(float screenX, float screenY)
        {
            return false;
        }
    }
}

internal sealed class WindowsCharacterScreenLocator : ICharacterScreenLocator
{
    private const uint MonitorDefaultToNull = 0;
    private const uint MonitorDefaultToNearest = 2;

    public bool TryGetPlacementArea(out CharacterScreenPlacement placement)
    {
        placement = default;
        try
        {
            if (!CharacterController.TryGetCharacterDesktopPoint(out int desktopX, out int desktopY))
            {
                return false;
            }

            IntPtr monitor = MonitorFromPoint(
                new NativePoint { X = desktopX, Y = desktopY },
                MonitorDefaultToNearest);
            var info = new NativeMonitorInfo { Size = Marshal.SizeOf<NativeMonitorInfo>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            {
                return false;
            }

            NativeRect work = info.Work;
            Vector2 character = LilithWindow.DesktopToUnityScreen(desktopX, desktopY);
            Vector2 min = LilithWindow.DesktopToUnityScreen(work.Left, work.Bottom);
            Vector2 max = LilithWindow.DesktopToUnityScreen(work.Right, work.Top);
            placement = new CharacterScreenPlacement(character.x, min.x, min.y, max.x, max.y);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool IsScreenPointVisible(float screenX, float screenY)
    {
        try
        {
            Vector2 point = LilithWindow.UnityScreenToDesktop(screenX, screenY);
            int desktopX = (int)Math.Round(point.x);
            int desktopY = (int)Math.Round(point.y);
            return MonitorFromPoint(
                new NativePoint { X = desktopX, Y = desktopY },
                MonitorDefaultToNull) != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref NativeMonitorInfo info);
}
