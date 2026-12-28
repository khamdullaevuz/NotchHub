using System.Runtime.InteropServices;

namespace NotchHub;

/// Volume, sound outputs, load and battery. Everything slow runs one step at a time on a worker.
static class Machine
{
    public sealed record Output(string Id, string Name);
    public static float? Volume { get; private set; }
    public static bool Muted { get; private set; }
    public static List<Output> Outputs { get; private set; } = [];
    public static string Current { get; private set; } = "";
    public static double Cpu { get; private set; }
    public static double Memory { get; private set; }
    public static double Disk { get; private set; }
    public static int? Battery { get; private set; }
    public static bool Charging { get; private set; }
    public static bool Awake { get; private set; }
    public static event Action? Changed;

    private static Task chain = Task.CompletedTask;
    private static bool busy;
    private static (ulong Idle, ulong All)? ticks;

    private static void Queue(Action a) => chain = chain.ContinueWith(_ => { try { a(); } catch (Exception e) { Log.Write(e); } }, TaskScheduler.Default);

    public static void Refresh()
    {
        if (busy) return;
        busy = true;
        Queue(() =>
        {
            try
            {
                float? volume = null; var muted = false; var outputs = new List<Output>(); var current = "";
                try { (volume, muted, outputs, current) = ReadAudio(); } catch (COMException) { }   // no sound device
                double? cpu = ReadCpu();
                var m = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() }; GlobalMemoryStatusEx(ref m);
                var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
                var disk = 1 - (double)d.AvailableFreeSpace / d.TotalSize;
                GetSystemPowerStatus(out var p);
                Ui.Post(() =>
                {
                    Volume = volume; Muted = muted; Outputs = outputs; Current = current;
                    if (cpu is { } c) Cpu = c;
                    Memory = m.Load / 100.0; Disk = disk;
                    Battery = (p.Flag & 128) != 0 || p.Percent > 100 ? null : p.Percent; Charging = p.Ac == 1;
                    Changed?.Invoke();
                });
            }
            finally { Ui.Post(() => busy = false); }
        });
    }

    private static double? ReadCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        var now = (Idle: idle, All: kernel + user);   // kernel time already includes idle time
        var old = ticks; ticks = now;
        return old is { } o && now.All > o.All ? Math.Clamp(1 - (double)(now.Idle - o.Idle) / (now.All - o.All), 0, 1) : null;
    }

    // MARK: Sound

    private static IAudioEndpointVolume Endpoint(IMMDevice d) { var id = typeof(IAudioEndpointVolume).GUID; d.Activate(ref id, 23, 0, out var o); return (IAudioEndpointVolume)o; }
    private static IMMDevice Default() { ((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out var d); return d; }

    private static (float?, bool, List<Output>, string) ReadAudio()
    {
        ((IMMDeviceEnumerator)new MMDeviceEnumerator()).EnumAudioEndpoints(0, 1, out var all);
        all.GetCount(out var n);
        var list = new List<Output>();
        for (uint i = 0; i < n; i++)
        {
            all.Item(i, out var d); d.GetId(out var id); d.OpenPropertyStore(0, out var s);
            var key = new PROPERTYKEY { Id = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 };   // friendly name
            s.GetValue(ref key, out var v);
            var name = v.Type == 31 ? Marshal.PtrToStringUni(v.Pointer) : null;
            PropVariantClear(ref v);
            list.Add(new(id, name ?? "?"));
        }
        if (n == 0) return (null, false, list, "");
        var device = Default(); device.GetId(out var current);
        var e = Endpoint(device); e.GetMasterVolumeLevelScalar(out var volume); e.GetMute(out var muted);
        return (volume, muted, list, current);
    }

    public static void SetVolume(float v)
    {
        Volume = v = Math.Clamp(v, 0, 1);
        var unmute = Muted && v > 0; if (unmute) Muted = false;
        Changed?.Invoke();
        Queue(() => { var none = Guid.Empty; var e = Endpoint(Default()); e.SetMasterVolumeLevelScalar(v, ref none); if (unmute) e.SetMute(false, ref none); });
    }
    public static void ToggleMute()
    {
        var on = Muted = !Muted; Changed?.Invoke();
        Queue(() => { var none = Guid.Empty; Endpoint(Default()).SetMute(on, ref none); });
    }
    public static void Select(Output o)
    {
        Current = o.Id; Changed?.Invoke();
        // Windows has no public call for this; its own settings page and every sound switcher use this interface.
        Queue(() => { var p = (IPolicyConfig)new PolicyConfig(); for (var role = 0; role < 3; role++) p.SetDefaultEndpoint(o.Id, role); });
        Refresh();
    }

    /// Lasts until switched off or the app quits. Must always be called on the same thread.
    public static void ToggleAwake()
    {
        Awake = !Awake;
        SetThreadExecutionState(Awake ? 0x80000003 : 0x80000000);   // continuous + system + display
        Changed?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential)] private struct MEMORYSTATUSEX { public uint Length, Load; public ulong A, B, C, D, E, F, G; }
    [StructLayout(LayoutKind.Sequential)] private struct POWER { public byte Ac, Flag, Percent, Saver; public int Left, Full; }
    [DllImport("kernel32")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32")] private static extern bool GetSystemPowerStatus(out POWER p);
    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
    [DllImport("ole32")] private static extern int PropVariantClear(ref PROPVARIANT v);

    [StructLayout(LayoutKind.Sequential)] private struct PROPERTYKEY { public Guid Id; public uint Pid; }
    [StructLayout(LayoutKind.Sequential)] private struct PROPVARIANT { public ushort Type, A, B, C; public IntPtr Pointer, More; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator;
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] private class PolicyConfig;

    // Only the order of the methods matters below; unused ones keep the places of the others.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, uint states, out IMMDeviceCollection list);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection { void GetCount(out uint n); void Item(uint i, out IMMDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid id, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        void OpenPropertyStore(int access, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore { void GetCount(out uint n); void GetAt(uint i, out PROPERTYKEY k); void GetValue(ref PROPERTYKEY k, out PROPVARIANT v); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void _0(); void _1(); void _2(); void _3();
        void SetMasterVolumeLevelScalar(float v, ref Guid context);
        void _5();
        void GetMasterVolumeLevelScalar(out float v);
        void _7(); void _8(); void _9(); void _10();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool on, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool on);
    }
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void _0(); void _1(); void _2(); void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
