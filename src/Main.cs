using System;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;

[assembly: AssemblyTitle("VG-STC2000 Camera Driver (unofficial)")]
[assembly: AssemblyProduct("StcCam")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyVersion(App.Version + ".0")]

static class Program
{
    [STAThread]
    static int Main(string[] a)
    {
        string mode = a.Length > 0 ? a[0].ToLowerInvariant() : "";
        if (mode == "service") { ServiceBase.Run(new LoaderService()); return 0; }
#if PREVIEW
        return Preview.Run(a);
#else
        bool first;
        using (new Mutex(true, @"Global\StcCamSetup", out first))
        {
            if (!first) return 1;
            int code = 0;
            if (Array.Exists(a, delegate(string x) { return x.Equals("/quiet", StringComparison.OrdinalIgnoreCase); }))
            {
                try
                {
                    if (mode == "uninstall") Installer.Uninstall(delegate { }); else Installer.Install(delegate { });
                }
                catch (Exception e) { Log.Write(L.T("Ошибка: ", "Error: ") + e.Message); code = 1; }
            }
            else new SetupWindow(mode == "uninstall").ShowDialog();
            Installer.Finish();
            return code;
        }
#endif
    }
}
