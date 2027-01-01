using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

static class Installer
{
    const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + App.Name;
    static readonly string Self = Assembly.GetExecutingAssembly().Location;

    public static int Run(string tool, string args)
    {
        var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), args);
        i.UseShellExecute = false; i.CreateNoWindow = true;
        using (Process p = Process.Start(i)) { p.WaitForExit(); return p.ExitCode; }
    }

    static bool ServiceExists()
    {
        foreach (ServiceController s in ServiceController.GetServices())
            using (s) if (s.ServiceName.Equals(App.Name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static bool IsInstalled() { return File.Exists(App.Exe) && ServiceExists(); }

    public static string InstalledVersion()
    {
        try { FileVersionInfo v = FileVersionInfo.GetVersionInfo(App.Exe); return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart; }
        catch (FileNotFoundException) { return ""; }
    }

    static void StopService()
    {
        if (!ServiceExists()) return;
        using (var s = new ServiceController(App.Name))
            if (s.Status != ServiceControllerStatus.Stopped)
            {
                if (s.Status != ServiceControllerStatus.StopPending) s.Stop();
                s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
            }
    }

    static void Sc(string args)
    {
        int c = Run("sc.exe", args);
        if (c != 0) throw new Exception(L.T("Не удалось настроить службу Windows, код ", "Could not set up the Windows service, code ") + c);
    }

    static void CheckSystem()
    {
        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment"))
            if ("ARM64".Equals(k.GetValue("PROCESSOR_ARCHITECTURE") as string, StringComparison.OrdinalIgnoreCase))
                throw new Exception(L.T("Windows на ARM пока не поддерживается.", "Windows on ARM is not supported yet."));
        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            if (k.GetValue("CurrentMajorVersionNumber") == null)
                throw new Exception(L.T("Нужна Windows 10 или 11.", "Windows 10 or 11 is required."));
    }

    // progress: подпись шага и доля 0-1, либо -1, если доля неизвестна
    public static void Install(Action<string, double> progress)
    {
        CheckSystem();
        // Скачиваем до остановки службы: если интернета нет, прежний драйвер продолжит работать.
        progress(L.T("Скачиваю прошивку камеры", "Downloading the camera firmware"), 0);
        byte[] firmware = Firmware.Get(delegate(double p) { progress(L.T("Скачиваю прошивку камеры", "Downloading the camera firmware"), p); });
        progress(L.T("Устанавливаю драйвер", "Installing the driver"), -1);
        StopService();
        Directory.CreateDirectory(App.Dir);
        Firmware.Save(firmware);
        if (!Self.Equals(App.Exe, StringComparison.OrdinalIgnoreCase)) File.Copy(Self, App.Exe, true);

        string common = App.Name + " start= auto DisplayName= \"VG-STC2000 Camera Loader\" binPath= \"\\\"" + App.Exe + "\\\" service\"";
        Sc((ServiceExists() ? "config " : "create ") + common);
        Sc("failure " + App.Name + " reset= 86400 actions= restart/5000/restart/5000/restart/5000");
        Register();
        RemoveOldLog();
        Sc("start " + App.Name);
        Log.Write(L.T("Драйвер установлен, версия ", "Driver installed, version ") + App.Version);
    }

    static void Register()
    {
        using (RegistryKey k = Registry.LocalMachine.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", L.T("Драйвер камеры VG-STC2000 (неофициальный)", "VG-STC2000 Camera Driver (unofficial)"));
            k.SetValue("DisplayVersion", App.Version);
            k.SetValue("Publisher", "StcCam");
            k.SetValue("DisplayIcon", App.Exe);
            k.SetValue("InstallLocation", App.Dir);
            k.SetValue("UninstallString", "\"" + App.Exe + "\" uninstall");
            k.SetValue("QuietUninstallString", "\"" + App.Exe + "\" uninstall /quiet");
            k.SetValue("EstimatedSize", 2048, RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    // Первая версия вела журнал в ProgramData.
    static void RemoveOldLog()
    {
        try
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), App.Name);
            File.Delete(Path.Combine(d, "stccam.log")); Directory.Delete(d);
        }
        catch { }
    }

    public static void Uninstall(Action<string, double> progress)
    {
        progress(L.T("Удаляю драйвер", "Removing the driver"), -1);
        StopService();
        if (ServiceExists()) Sc("delete " + App.Name);
        try { Camera.SetTvOnlyCamera(true); Camera.ForgetAbsentTvOnlyCamera(); } catch { }
        Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false);
        RemoveOldLog();
        if (!Directory.Exists(App.Dir)) return;
        bool running = Self.Equals(App.Exe, StringComparison.OrdinalIgnoreCase);
        foreach (string f in new[] { "firmware.img", "stccam.log", running ? null : "StcCam.exe" })
            for (int i = 0; f != null; i++)
                try { File.Delete(Path.Combine(App.Dir, f)); break; }
                catch (Exception) { if (i == 10) throw; Thread.Sleep(300); }
        if (!running) Directory.Delete(App.Dir);
        else removeSelf = true;
    }

    // Запущенный exe нельзя удалить, поэтому это делает cmd сразу после выхода.
    static bool removeSelf;
    public static void Finish()
    {
        if (!removeSelf) return;
        var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + App.Exe + "\" & rmdir \"" + App.Dir + "\"");
        i.UseShellExecute = false; i.CreateNoWindow = true; i.WorkingDirectory = Environment.SystemDirectory;
        Process.Start(i);
    }
}
