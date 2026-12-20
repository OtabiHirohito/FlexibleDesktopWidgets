using System.Runtime.InteropServices;

namespace DesktopWidgets;

/// <summary>再生に使えるスピーカー（オーディオ出力デバイス）1つ分の情報</summary>
internal sealed record AudioOutputDevice(string Id, string Name);

/// <summary>
/// Core Audio API でスピーカー（再生デバイス）の一覧取得と、
/// 既定の再生デバイスの切り替えを行う。
/// </summary>
internal static class AudioDeviceController
{
    // EDataFlow: eRender = 0（再生）
    private const int DataFlowRender = 0;

    // ERole: eConsole = 0, eMultimedia = 1, eCommunications = 2
    private const int RoleConsole = 0;
    private const int RoleMultimedia = 1;
    private const int RoleCommunications = 2;

    // DEVICE_STATE_ACTIVE
    private const int DeviceStateActive = 0x1;

    // STGM_READ
    private const int StgmRead = 0;

    /// <summary>現在接続されていて使用できるスピーカーの一覧を返す。</summary>
    public static List<AudioOutputDevice> GetOutputDevices()
    {
        var result = new List<AudioOutputDevice>();

        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (enumerator.EnumAudioEndpoints(DataFlowRender, DeviceStateActive, out collection) != 0
                || collection == null)
                return result;

            if (collection.GetCount(out uint count) != 0) return result;

            for (uint i = 0; i < count; i++)
            {
                IMMDevice? device = null;
                try
                {
                    if (collection.Item(i, out device) != 0 || device == null) continue;
                    if (device.GetId(out string id) != 0 || string.IsNullOrEmpty(id)) continue;

                    string name = GetFriendlyName(device) ?? id;
                    result.Add(new AudioOutputDevice(id, name));
                }
                finally
                {
                    Release(device);
                }
            }
        }
        catch
        {
            // デバイスが1つも無い・COM が使えない環境などでは空の一覧を返す
        }
        finally
        {
            Release(collection);
            Release(enumerator);
        }

        return result;
    }

    /// <summary>現在の既定の再生デバイス（メディア用）のIDを返す。</summary>
    public static string? GetDefaultOutputDeviceId()
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (enumerator.GetDefaultAudioEndpoint(DataFlowRender, RoleMultimedia, out device) != 0
                || device == null)
                return null;

            return device.GetId(out string id) == 0 ? id : null;
        }
        catch { return null; }
        finally
        {
            Release(device);
            Release(enumerator);
        }
    }

    /// <summary>指定したスピーカーを既定の再生デバイスにする。</summary>
    public static bool SetDefaultOutputDevice(string deviceId)
    {
        if (string.IsNullOrEmpty(deviceId)) return false;

        IPolicyConfig? policy = null;
        try
        {
            policy = (IPolicyConfig)new PolicyConfigClient();

            // コンソール・メディア・通話のすべてで同じデバイスを使うようにする
            int console = policy.SetDefaultEndpoint(deviceId, RoleConsole);
            int multimedia = policy.SetDefaultEndpoint(deviceId, RoleMultimedia);
            int communications = policy.SetDefaultEndpoint(deviceId, RoleCommunications);
            return console == 0 && multimedia == 0 && communications == 0;
        }
        catch { return false; }
        finally
        {
            Release(policy);
        }
    }

    private static string? GetFriendlyName(IMMDevice device)
    {
        IPropertyStore? store = null;
        try
        {
            if (device.OpenPropertyStore(StgmRead, out store) != 0 || store == null) return null;

            var key = PKeyDeviceFriendlyName;
            if (store.GetValue(ref key, out PROPVARIANT value) != 0) return null;

            try { return value.GetString(); }
            finally { value.Clear(); }
        }
        catch { return null; }
        finally
        {
            Release(store);
        }
    }

    private static void Release(object? comObject)
    {
        if (comObject == null || !Marshal.IsComObject(comObject)) return;
        try { Marshal.ReleaseComObject(comObject); } catch { }
    }

    #region COM 定義

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask,
            out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
        [PreserveSig] int OpenPropertyStore(int stgmAccess, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
        [PreserveSig] int Commit();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPERTYKEY
    {
        public Guid fmtid;
        public int pid;
    }

    // PROPVARIANT は 64bit で 24 バイト（32bit では 16 バイト）。
    // 大きめに取っておけばどちらの環境でも安全に受け取れる。
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointerValue;

        private const ushort VT_LPWSTR = 31;

        public readonly string? GetString() =>
            vt == VT_LPWSTR && pointerValue != IntPtr.Zero
                ? Marshal.PtrToStringUni(pointerValue)
                : null;

        public void Clear() => PropVariantClear(ref this);
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pvar);

    private static readonly PROPERTYKEY PKeyDeviceFriendlyName = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 14,
    };

    // Windows の既定デバイス切り替えに使われる COM インターフェース（非公開 API）
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient { }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            out IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bDefault, out IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bDefault, IntPtr pmftDefaultPeriod,
            IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bFxStore, ref PROPERTYKEY key,
            out PROPVARIANT pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bFxStore, ref PROPERTYKEY key,
            ref PROPVARIANT pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName,
            [MarshalAs(UnmanagedType.Bool)] bool bVisible);
    }

    #endregion
}
