using System.Runtime.InteropServices;

namespace DesktopWidgets;

/// <summary>既定のオーディオデバイスの音量・ミュートを Core Audio API で操作する</summary>
internal static class VolumeController
{
    // EDataFlow: eRender = 0（再生）, eCapture = 1（録音）
    private const int DataFlowRender = 0;
    private const int DataFlowCapture = 1;

    // ERole: eMultimedia = 1（メディア用の既定デバイス）
    private const int RoleMultimedia = 1;

    /// <summary>現在の音量（0.0 - 1.0）とミュート状態を取得する</summary>
    public static bool TryGet(out float scalar, out bool muted)
    {
        scalar = 0;
        muted = false;

        IAudioEndpointVolume? volume = null;
        try
        {
            volume = CreateVolume(DataFlowRender);
            if (volume == null) return false;
            if (volume.GetMasterVolumeLevelScalar(out scalar) != 0) return false;
            if (volume.GetMute(out muted) != 0) return false;
            return true;
        }
        catch { return false; }
        finally { Release(volume); }
    }

    /// <summary>既定のマイク（録音デバイス）のミュート状態を取得する</summary>
    public static bool TryGetMicrophoneMute(out bool muted) =>
        TryGetMute(DataFlowCapture, out muted);

    /// <summary>現在の音量を delta（-1.0 - 1.0）だけ変更する。ミュート中なら解除する。</summary>
    public static bool Adjust(float delta)
    {
        IAudioEndpointVolume? volume = null;
        try
        {
            volume = CreateVolume(DataFlowRender);
            if (volume == null) return false;
            if (volume.GetMasterVolumeLevelScalar(out float current) != 0) return false;

            var context = Guid.Empty;
            float next = Math.Clamp(current + delta, 0f, 1f);
            if (volume.SetMasterVolumeLevelScalar(next, ref context) != 0) return false;

            if (volume.GetMute(out bool muted) == 0 && muted)
                volume.SetMute(false, ref context);

            return true;
        }
        catch { return false; }
        finally { Release(volume); }
    }

    /// <summary>再生デバイスのミュートを切り替える</summary>
    public static bool ToggleMute() => ToggleMute(DataFlowRender);

    /// <summary>既定のマイクのミュートを切り替える</summary>
    public static bool ToggleMicrophoneMute() => ToggleMute(DataFlowCapture);

    private static bool TryGetMute(int dataFlow, out bool muted)
    {
        muted = false;

        IAudioEndpointVolume? volume = null;
        try
        {
            volume = CreateVolume(dataFlow);
            return volume != null && volume.GetMute(out muted) == 0;
        }
        catch { return false; }
        finally { Release(volume); }
    }

    private static bool ToggleMute(int dataFlow)
    {
        IAudioEndpointVolume? volume = null;
        try
        {
            volume = CreateVolume(dataFlow);
            if (volume == null) return false;
            if (volume.GetMute(out bool muted) != 0) return false;

            var context = Guid.Empty;
            return volume.SetMute(!muted, ref context) == 0;
        }
        catch { return false; }
        finally { Release(volume); }
    }

    private static IAudioEndpointVolume? CreateVolume(int dataFlow)
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();

            if (enumerator.GetDefaultAudioEndpoint(dataFlow, RoleMultimedia, out device) != 0)
                return null;

            Guid iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object obj) != 0)
                return null;

            return obj as IAudioEndpointVolume;
        }
        finally
        {
            if (device != null) Release(device);
            if (enumerator != null) Release(enumerator);
        }
    }

    private static void Release(object? comObject)
    {
        if (comObject == null || !Marshal.IsComObject(comObject)) return;
        try { Marshal.ReleaseComObject(comObject); } catch { }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
        [PreserveSig] int OpenPropertyStore(int stgmAccess, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint channelCount);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
