using System.Runtime.InteropServices;

namespace Cupcake.App.Services;

public static class Attention
{
    private const uint Exclamation = 0x30;
    private const uint TaskbarUntilFocused = 0x0E;

    public static void Request(nint window)
    {
        MessageBeep(Exclamation);
        var flash = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = window, Flags = TaskbarUntilFocused, Count = uint.MaxValue };
        FlashWindowEx(ref flash);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MessageBeep(uint type);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public nint Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }
}
