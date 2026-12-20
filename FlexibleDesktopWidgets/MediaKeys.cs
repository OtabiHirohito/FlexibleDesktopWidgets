using System.Runtime.InteropServices;

namespace DesktopWidgets;

/// <summary>Windows のメディアキー（音量・再生など）を送る</summary>
internal static class MediaKeys
{
    public const ushort VolumeMute = 0xAD;
    public const ushort VolumeDown = 0xAE;
    public const ushort VolumeUp = 0xAF;
    public const ushort NextTrack = 0xB0;
    public const ushort PreviousTrack = 0xB1;
    public const ushort Stop = 0xB2;
    public const ushort PlayPause = 0xB3;

    private const uint InputKeyboard = 1;
    private const uint KeyEventKeyUp = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT Mouse;
        [FieldOffset(0)] public KEYBDINPUT Keyboard;
        [FieldOffset(0)] public HARDWAREINPUT Hardware;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint Msg;
        public ushort ParamL;
        public ushort ParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint inputCount, [In] INPUT[] inputs, int inputSize);

    /// <summary>指定した仮想キーを押して離す</summary>
    public static void Send(ushort virtualKey)
    {
        var inputs = new INPUT[2];

        inputs[0].Type = InputKeyboard;
        inputs[0].Data.Keyboard.VirtualKey = virtualKey;

        inputs[1].Type = InputKeyboard;
        inputs[1].Data.Keyboard.VirtualKey = virtualKey;
        inputs[1].Data.Keyboard.Flags = KeyEventKeyUp;

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }
}
