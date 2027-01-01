// Драйвер-загрузчик Samsung VG-STC2000 для Windows.
// В камере есть только загрузчик (04e8:2059). Служба привязывает его к штатному
// winusb.sys, заливает прошивку в RAM, и камера появляется заново как обычная UVC.
// Протокол загрузки: Ondrej Zary, samsung-tvcam-fwloader (GPL-3.0).
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

static class L
{
    public static bool Ru = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    public static string T(string ru, string en) { return Ru ? ru : en; }
}

static class App
{
    public const string Name = "StcCam", Version = "1.4.0", ThanksUrl = "https://boosty.to/one.bv";
    // Папка доступна на запись только администраторам: служба работает с системными правами.
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name);
    public static readonly string Exe = Path.Combine(Dir, "StcCam.exe");
    public static readonly string LogFile = Path.Combine(Dir, "stccam.log");
}

static class Log
{
    static readonly object Gate = new object();
    public static void Write(string s)
    {
        lock (Gate)
        {
            try
            {
                if (!Directory.Exists(App.Dir)) return;
                if (File.Exists(App.LogFile) && new FileInfo(App.LogFile).Length > 1000000) File.Delete(App.LogFile);
                File.AppendAllText(App.LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + s + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
    }
}

static class Native
{
    public static readonly IntPtr Invalid = new IntPtr(-1);

    [StructLayout(LayoutKind.Sequential)]
    public struct DevInfo { public int Size; public Guid Class; public uint Inst; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct InstallParams
    {
        public int Size; public uint Flags, FlagsEx; public IntPtr Hwnd, Handler, Context, Queue, ClassReserved; public uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DriverPath;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DrvInfo
    {
        public int Size; public uint Type; public IntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Mfg;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
        public uint DateLow, DateHigh; public ulong Version;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Setup { public byte Type, Request; public ushort Value, Index, Length; }

    const string S = "setupapi.dll";
    [DllImport(S, SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr SetupDiGetClassDevsW(IntPtr cls, string enumerator, IntPtr hwnd, uint flags);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint i, ref DevInfo d);
    [DllImport(S, SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref DevInfo d, StringBuilder id, int len, IntPtr need);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr set, ref DevInfo d, uint prop, IntPtr type, byte[] buf, int len, out int need);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr set, ref DevInfo d, uint prop, byte[] buf, int len);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, ref DevInfo d, ref InstallParams p);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, ref DevInfo d, ref InstallParams p);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref DevInfo d, uint type);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiDestroyDriverInfoList(IntPtr set, ref DevInfo d, uint type);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiEnumDriverInfoW(IntPtr set, ref DevInfo d, uint type, uint i, ref DrvInfo r);
    [DllImport(S, SetLastError = true)] public static extern bool SetupDiGetDriverInfoDetailW(IntPtr set, ref DevInfo d, ref DrvInfo r, IntPtr detail, int len, out int need);
    [DllImport("newdev.dll", SetLastError = true)] public static extern bool DiInstallDevice(IntPtr hwnd, IntPtr set, ref DevInfo d, ref DrvInfo r, uint flags, out bool reboot);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern SafeFileHandle CreateFileW(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_Initialize(SafeFileHandle h, out IntPtr usb);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_Free(IntPtr usb);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_ControlTransfer(IntPtr usb, Setup s, byte[] buf, uint len, out uint done, IntPtr ov);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_SetPipePolicy(IntPtr usb, byte pipe, uint policy, uint len, ref uint value);

    [DllImport("cfgmgr32.dll")] public static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint inst, uint flags);
    [DllImport("cfgmgr32.dll")] public static extern uint CM_Disable_DevNode(uint inst, uint flags);
    [DllImport("cfgmgr32.dll")] public static extern uint CM_Enable_DevNode(uint inst, uint flags);

    public delegate uint NotifyCallback(IntPtr h, IntPtr ctx, uint action, IntPtr data, uint size);
    [DllImport("cfgmgr32.dll")] public static extern uint CM_Register_Notification(byte[] filter, IntPtr ctx, NotifyCallback cb, out IntPtr h);
    [DllImport("cfgmgr32.dll")] public static extern uint CM_Unregister_Notification(IntPtr h);
}

static class Camera
{
    const string BootId = @"USB\VID_04E8&PID_2059\";
    const string LoadedId = @"USB\VID_04E8&PID_205A";
    const string UsbDeviceInterface = "{a5dcbf10-6530-11d2-901f-00c04fb951ed}";
    const int Chunk = 4088;

    // Проверено на живой камере: принимает только 0x41, на 0x40 и 0x43 отвечает отказом.
    static readonly byte[] RequestTypes = { 0x41, 0x40, 0x43 };

    delegate bool DeviceAction(IntPtr set, ref Native.DevInfo d, string id);


    static void ForEachUsb(DeviceAction act, bool absentToo = false)
    {
        IntPtr set = Native.SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, absentToo ? 0x4u : 0x6u); // ALLCLASSES, PRESENT
        if (set == Native.Invalid) throw new Win32Exception();
        try
        {
            var d = new Native.DevInfo(); d.Size = Marshal.SizeOf(d);
            for (uint i = 0; Native.SetupDiEnumDeviceInfo(set, i, ref d); i++)
            {
                var sb = new StringBuilder(400);
                if (Native.SetupDiGetDeviceInstanceIdW(set, ref d, sb, sb.Capacity, IntPtr.Zero) && act(set, ref d, sb.ToString())) return;
            }
        }
        finally { Native.SetupDiDestroyDeviceInfoList(set); }
    }

    static List<string> Find(string prefix)
    {
        var r = new List<string>();
        ForEachUsb(delegate(IntPtr set, ref Native.DevInfo d, string id)
        {
            if (id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) r.Add(id);
            return false;
        });
        return r;
    }
    public static List<string> FindBootloaders() { return Find(BootId); }
    public static List<string> FindLoaded() { return Find(LoadedId); }

    // Вторая "камера" отдаёт только H.264 для телевизора. Windows видеопотока в ней не видит,
    // и программы выдают ошибку при переключении на неё. Отключаем только её.
    const string TvOnlyId = @"USB\VID_04E8&PID_205A&MI_00\";
    public static void SetTvOnlyCamera(bool enabled)
    {
        ForEachUsb(delegate(IntPtr set, ref Native.DevInfo d, string id)
        {
            if (!id.StartsWith(TvOnlyId, StringComparison.OrdinalIgnoreCase)) return false;
            uint status, problem;
            if (Native.CM_Get_DevNode_Status(out status, out problem, d.Inst, 0) != 0) return false;
            bool disabled = (status & 0x400) != 0 && problem == 22; // DN_HAS_PROBLEM, CM_PROB_DISABLED
            if (disabled != enabled) return false;
            uint e = enabled ? Native.CM_Enable_DevNode(d.Inst, 0) : Native.CM_Disable_DevNode(d.Inst, 0x4 | 0x8); // UI_NOT_OK | PERSIST
            Log.Write((enabled ? L.T("Включаю", "Enabling") : L.T("Отключаю", "Disabling")) + L.T(" лишнюю H.264-камеру: ", " the extra H.264 camera: ") + (e == 0 ? L.T("успешно", "ok") : L.T("код ", "code ") + e));
            return false;
        });
    }

    // При удалении: если камера сейчас не в USB, Windows помнит её отключённой. Стираем эту запись.
    public static void ForgetAbsentTvOnlyCamera()
    {
        var ids = new List<string>();
        ForEachUsb(delegate(IntPtr set, ref Native.DevInfo d, string id)
        {
            uint status, problem;
            if (id.StartsWith(TvOnlyId, StringComparison.OrdinalIgnoreCase) &&
                Native.CM_Get_DevNode_Status(out status, out problem, d.Inst, 0) != 0) ids.Add(id);
            return false;
        }, true);
        foreach (string id in ids) Installer.Run("pnputil.exe", "/remove-device \"" + id + "\"");
    }

    static void BindWinUsb(string target)
    {
        ForEachUsb(delegate(IntPtr set, ref Native.DevInfo d, string id)
        {
            if (!id.Equals(target, StringComparison.OrdinalIgnoreCase)) return false;
            var buf = new byte[256]; int need;
            if (Native.SetupDiGetDeviceRegistryPropertyW(set, ref d, 4, IntPtr.Zero, buf, buf.Length, out need) && // SPDRP_SERVICE
                Encoding.Unicode.GetString(buf, 0, need).TrimEnd('\0').Equals("WINUSB", StringComparison.OrdinalIgnoreCase)) return true;

            Log.Write(L.T("Привязываю загрузчик камеры к штатному winusb.sys", "Binding the camera bootloader to the inbox winusb.sys"));
            byte[] cls = Encoding.Unicode.GetBytes("{88BAE032-5A81-49f0-BC3D-A4FF138216D6}\0"); // класс USBDevice
            Check(Native.SetupDiSetDeviceRegistryPropertyW(set, ref d, 8, cls, cls.Length), "SPDRP_CLASSGUID");

            var p = new Native.InstallParams(); p.Size = Marshal.SizeOf(p);
            Check(Native.SetupDiGetDeviceInstallParamsW(set, ref d, ref p), "GetDeviceInstallParams");
            p.Flags |= 0x00010000;   // DI_ENUMSINGLEINF
            p.FlagsEx |= 0x00000800; // DI_FLAGSEX_ALLOWEXCLUDEDDRVS
            p.DriverPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"INF\winusb.inf");
            Check(Native.SetupDiSetDeviceInstallParamsW(set, ref d, ref p), "SetDeviceInstallParams");
            Check(Native.SetupDiBuildDriverInfoList(set, ref d, 1), "BuildDriverInfoList"); // SPDIT_CLASSDRIVER
            try
            {
                var r = new Native.DrvInfo(); r.Size = Marshal.SizeOf(r);
                for (uint i = 0; Native.SetupDiEnumDriverInfoW(set, ref d, 1, i, ref r); i++)
                {
                    string section = Section(set, ref d, ref r);
                    if (!section.Equals("WINUSB", StringComparison.OrdinalIgnoreCase) &&
                        !section.StartsWith("WINUSB.NT", StringComparison.OrdinalIgnoreCase)) continue;
                    bool reboot;
                    Check(Native.DiInstallDevice(IntPtr.Zero, set, ref d, ref r, 0, out reboot), "DiInstallDevice");
                    Log.Write(L.T("winusb.sys привязан", "winusb.sys bound") + (reboot ? L.T(" (Windows просит перезагрузку)", " (Windows asks for a restart)") : ""));
                    return true;
                }
                throw new Exception(L.T("В winusb.inf не найдена секция WINUSB", "WINUSB section not found in winusb.inf"));
            }
            finally { Native.SetupDiDestroyDriverInfoList(set, ref d, 1); }
        });
    }

    static string Section(IntPtr set, ref Native.DevInfo d, ref Native.DrvInfo r)
    {
        const int size = 8192;
        IntPtr m = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.WriteInt32(m, 1584); // sizeof(SP_DRVINFO_DETAIL_DATA_W), x64
            int need;
            Check(Native.SetupDiGetDriverInfoDetailW(set, ref d, ref r, m, size, out need), "GetDriverInfoDetail");
            return Marshal.PtrToStringUni(new IntPtr(m.ToInt64() + 32));
        }
        finally { Marshal.FreeHGlobal(m); }
    }

    static void Check(bool ok, string what)
    {
        if (!ok) { int e = Marshal.GetLastWin32Error(); throw new Exception(what + ": 0x" + e.ToString("X") + " " + new Win32Exception(e).Message); }
    }

    static void Upload(string id, byte[] fw, byte type)
    {
        string path = @"\\?\" + id.Replace('\\', '#') + "#" + UsbDeviceInterface;
        SafeFileHandle h = null;
        for (int t = 0; t < 20; t++) // после привязки устройство стартует не мгновенно
        {
            h = Native.CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000080, IntPtr.Zero);
            if (!h.IsInvalid) break;
            if (t == 19) Check(false, L.T("Открытие камеры", "Opening the camera"));
            Thread.Sleep(250);
        }
        using (h)
        {
            IntPtr usb;
            Check(Native.WinUsb_Initialize(h, out usb), "WinUsb_Initialize");
            try
            {
                uint ms = 5000, done;
                Native.WinUsb_SetPipePolicy(usb, 0, 3, 4, ref ms); // PIPE_TRANSFER_TIMEOUT
                var s = new Native.Setup(); s.Type = type; s.Request = 0xDD;
                Check(Native.WinUsb_ControlTransfer(usb, s, null, 0, out done, IntPtr.Zero), L.T("Команда начала загрузки", "Upload start command"));
                int count = (fw.Length + Chunk - 1) / Chunk;
                s.Request = 0xDE; s.Length = Chunk;
                for (int i = 0; i < count; i++)
                {
                    var buf = new byte[Chunk];
                    Buffer.BlockCopy(fw, i * Chunk, buf, 0, Math.Min(Chunk, fw.Length - i * Chunk));
                    s.Value = (ushort)(i >> 16); s.Index = (ushort)i;
                    bool ok = Native.WinUsb_ControlTransfer(usb, s, buf, Chunk, out done, IntPtr.Zero);
                    if (i == count - 1 && !ok) { Log.Write(L.T("Последний блок без подтверждения: камера могла уже перезапуститься", "Last block not acknowledged: the camera may have restarted already")); break; }
                    Check(ok && done == Chunk, L.T("Блок ", "Block ") + i + "/" + count);
                }
                Log.Write(L.T("Передано блоков: ", "Blocks sent: ") + count);
            }
            finally { Native.WinUsb_Free(usb); }
        }
    }

    // true, если камера ушла из режима загрузчика.
    public static bool Start(string id)
    {
        byte[] fw = Firmware.Load();
        BindWinUsb(id);
        foreach (byte type in RequestTypes)
        {
            try
            {
                Log.Write(L.T("Загружаю прошивку, тип запроса 0x", "Uploading firmware, request type 0x") + type.ToString("X2"));
                Upload(id, fw, type);
            }
            catch (Exception e) { Log.Write(L.T("Не вышло: ", "Failed: ") + e.Message); }
            for (int t = 0; t < 40; t++)
            {
                if (!FindBootloaders().Contains(id))
                {
                    for (int k = 0; k < 40 && FindLoaded().Count == 0; k++) Thread.Sleep(250);
                    Log.Write(FindLoaded().Count > 0 ? L.T("ГОТОВО: камера работает как обычная веб-камера (04e8:205a)", "DONE: the camera works as a regular webcam (04e8:205a)") : L.T("Камера отключилась, но как 04e8:205a не появилась", "The camera disconnected but 04e8:205a did not appear"));
                    return true;
                }
                Thread.Sleep(250);
            }
            Log.Write(L.T("Камера осталась в режиме загрузчика", "The camera stayed in bootloader mode"));
        }
        return false;
    }
}

class LoaderService : ServiceBase
{
    readonly AutoResetEvent wake = new AutoResetEvent(false);
    volatile bool stop;
    Thread worker;
    IntPtr notify;
    Native.NotifyCallback callback; // поле, чтобы делегат не собрал GC

    public LoaderService() { ServiceName = App.Name; }

    protected override void OnStart(string[] args)
    {
        callback = delegate { wake.Set(); return 0; };
        var f = new byte[416]; // CM_NOTIFY_FILTER: все экземпляры устройств
        f[0] = 0xA0; f[1] = 0x01; f[4] = 2; f[8] = 2;
        uint e = Native.CM_Register_Notification(f, IntPtr.Zero, callback, out notify);
        if (e != 0) Log.Write(L.T("Нет уведомлений о подключении, проверяю раз в минуту. Код ", "No plug-in notifications, polling once a minute. Code ") + e);
        worker = new Thread(Loop); worker.IsBackground = true; worker.Start();
        Log.Write(L.T("Служба запущена", "Service started"));
    }

    protected override void OnStop()
    {
        stop = true; wake.Set();
        if (notify != IntPtr.Zero) Native.CM_Unregister_Notification(notify);
        worker.Join(10000);
    }

    void Loop()
    {
        var failures = new Dictionary<string, int>();
        while (!stop)
        {
            try
            {
                List<string> found = Camera.FindBootloaders();
                foreach (string k in new List<string>(failures.Keys)) if (!found.Contains(k)) failures.Remove(k);
                foreach (string id in found)
                {
                    int n; failures.TryGetValue(id, out n);
                    if (n >= 3) continue; // ждём, пока камеру переткнут
                    bool ok = false;
                    try { ok = Camera.Start(id); } catch (Exception e) { Log.Write(L.T("Ошибка: ", "Error: ") + e.Message); }
                    if (!ok) failures[id] = n + 1;
                }
                Camera.SetTvOnlyCamera(false);
            }
            catch (Exception e) { Log.Write(L.T("Ошибка: ", "Error: ") + e.Message); }
            wake.WaitOne(60000);
            if (!stop) Thread.Sleep(300);
        }
    }
}

