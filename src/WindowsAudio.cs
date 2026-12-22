using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HeadphoneToggle
{
    // Talks to the Windows Core Audio API.
    public sealed class WindowsAudio : IAudio, IDisposable
    {
        const int Render = 0, StateActive = 1, StateUnplugged = 8, StgmRead = 0, ClsCtxAll = 23;

        static readonly PropertyKey KeyName = new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly PropertyKey KeyBus = new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 24);
        static readonly PropertyKey KeyAdapter = new PropertyKey("026e516e-b814-414b-83cd-856d6fef4822", 2);
        static readonly PropertyKey KeyForm = new PropertyKey("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0);

        readonly IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
        Listener listener;

        public List<OutputDevice> GetOutputs()
        {
            List<OutputDevice> list = new List<OutputDevice>();
            IMMDeviceCollection all;
            Check(enumerator.EnumAudioEndpoints(Render, StateActive | StateUnplugged, out all));
            uint count;
            Check(all.GetCount(out count));
            for (uint i = 0; i < count; i++)
            {
                IMMDevice dev;
                if (all.Item(i, out dev) != 0) continue;
                // A device can vanish between being counted and being read. Skip it, keep the rest.
                try { list.Add(Read(dev)); }
                catch (COMException) { }
                finally { Marshal.ReleaseComObject(dev); }
            }
            Marshal.ReleaseComObject(all);
            return list;
        }

        static OutputDevice Read(IMMDevice dev)
        {
            OutputDevice d = new OutputDevice();
            Check(dev.GetId(out d.Id));
            int state;
            Check(dev.GetState(out state));
            d.Active = state == StateActive;
            IPropertyStore props;
            Check(dev.OpenPropertyStore(StgmRead, out props));
            try
            {
                d.Name = ReadString(props, KeyName);
                d.Adapter = ReadString(props, KeyAdapter);
                d.Bus = ReadString(props, KeyBus);
                uint form;
                if (ReadUInt(props, KeyForm, out form)) d.Form = (FormFactor)form;
            }
            finally { Marshal.ReleaseComObject(props); }
            return d;
        }

        public string GetDefaultId()
        {
            IMMDevice dev;
            // Fails when there is no output device at all.
            if (enumerator.GetDefaultAudioEndpoint(Render, 1, out dev) != 0) return "";
            try
            {
                string id;
                Check(dev.GetId(out id));
                return id;
            }
            finally { Marshal.ReleaseComObject(dev); }
        }

        public void SetDefault(string id)
        {
            // The interface behind the output picker in the Windows sound settings.
            IPolicyConfig policy = (IPolicyConfig)new PolicyConfigClass();
            try
            {
                // 0 = system sounds, 1 = music and video, 2 = calls
                for (int role = 0; role < 3; role++) Check(policy.SetDefaultEndpoint(id, role));
            }
            finally { Marshal.ReleaseComObject(policy); }
        }

        public bool TryGetVolume(string id, out int percent, out bool muted)
        {
            percent = 0;
            muted = false;
            IMMDevice dev = null;
            object o = null;
            try
            {
                if (enumerator.GetDevice(id, out dev) != 0) return false;
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                if (dev.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o) != 0) return false;
                IAudioEndpointVolume vol = (IAudioEndpointVolume)o;
                float level;
                int mute;
                if (vol.GetMasterVolumeLevelScalar(out level) != 0 || vol.GetMute(out mute) != 0) return false;
                percent = (int)Math.Round(level * 100);
                muted = mute != 0;
                return true;
            }
            catch (COMException) { return false; }
            finally
            {
                if (o != null) Marshal.ReleaseComObject(o);
                if (dev != null) Marshal.ReleaseComObject(dev);
            }
        }

        // Both callbacks arrive on a Windows audio thread.
        public void Listen(Action defaultChanged, Action<string> deviceArrived)
        {
            listener = new Listener { DefaultChanged = defaultChanged, DeviceArrived = deviceArrived };
            Check(enumerator.RegisterEndpointNotificationCallback(listener));
        }

        public void Dispose()
        {
            if (listener != null) enumerator.UnregisterEndpointNotificationCallback(listener);
            listener = null;
        }

        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        static string ReadString(IPropertyStore store, PropertyKey key)
        {
            PropVariant v;
            if (store.GetValue(ref key, out v) != 0) return "";
            try { return v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) ?? "" : ""; }
            finally { PropVariantClear(ref v); }
        }

        static bool ReadUInt(IPropertyStore store, PropertyKey key, out uint value)
        {
            value = 0;
            PropVariant v;
            if (store.GetValue(ref key, out v) != 0) return false;
            bool ok = v.Type == 19;
            if (ok) value = unchecked((uint)v.Pointer.ToInt64());
            PropVariantClear(ref v);
            return ok;
        }

        [ComVisible(true)]
        sealed class Listener : IMMNotificationClient
        {
            public Action DefaultChanged;
            public Action<string> DeviceArrived;
            public void OnDeviceStateChanged(string id, int state) { if (state == StateActive) DeviceArrived(id); }
            public void OnDeviceAdded(string id) { }
            public void OnDeviceRemoved(string id) { }
            public void OnDefaultDeviceChanged(int flow, int role, string id)
            {
                if (flow == Render && role == 1) DefaultChanged();
            }
            public void OnPropertyValueChanged(string id, PropertyKey key) { }
        }

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant v);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct PropertyKey
    {
        public Guid Set;
        public uint Id;
        public PropertyKey(string set, uint id) { Set = new Guid(set); Id = id; }
    }

    // 16 bytes in a 32-bit process, 24 in a 64-bit one.
    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant
    {
        public ushort Type;
        ushort r1, r2, r3;
        public IntPtr Pointer;
        IntPtr extra;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorClass { }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigClass { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComVisible(true), ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMNotificationClient
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float db, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute(int mute, ref Guid context);
        [PreserveSig] int GetMute(out int mute);
    }

    // Undocumented, unchanged since Windows 7. Only SetDefaultEndpoint is called; the others hold its place.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility();
    }
}
