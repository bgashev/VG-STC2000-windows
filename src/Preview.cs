#if PREVIEW
// Только для разработки: снимки всех экранов и проверка скачивания и исправления прошивки без прав администратора.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

static class Preview
{
    static void Wait(int ms)
    {
        var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
    }

    public static int Run(string[] a)
    {
        string dir = a[0];
        try
        {
            byte[] fw = Firmware.Get(delegate { });
            File.WriteAllText(Path.Combine(dir, "firmware.txt"), "ok " + fw.Length);
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(dir, "firmware.txt"), "ERR " + e); }
        foreach (bool en in new[] { false, true })
        {
            L.Ru = !en;
            var w = new SetupWindow(false); w.Window.ShowInTaskbar = false; w.Window.ShowActivated = false; w.Window.Show();
            const int pw = 460, ph = 540;
            var sheet = new DrawingVisual();
            using (DrawingContext dc = sheet.RenderOpen())
            {
                int n = 0;
                dc.DrawRectangle(Brushes.LightSteelBlue, null, new Rect(0, 0, pw * 3, ph * 3));
                foreach (SetupWindow.State s in Enum.GetValues(typeof(SetupWindow.State)))
                {
                    if (s == SetupWindow.State.Error) w.SetError(L.T("Не удалось скачать прошивку. Проверьте интернет и попробуйте ещё раз.", "Could not download the firmware. Check your internet connection and try again.") + "\n" + new System.Net.WebException("Unable to connect to the remote server").Message);
                    w.Show(s);
                    if (s == SetupWindow.State.Busy) w.Progress(L.T("Скачиваю прошивку камеры", "Downloading the camera firmware"), 0.6);
                    Wait(600);
                    var root = (FrameworkElement)w.Window.FindName("Root");
                    var b = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(root);
                    dc.DrawImage(b, new Rect(n % 3 * pw, n / 3 * ph, b.PixelWidth, b.PixelHeight)); n++;
                }
            }
            w.Show(SetupWindow.State.Ready); w.Window.Close(); Wait(400);
            var all = new RenderTargetBitmap(pw * 3, ph * 3, 96, 96, PixelFormats.Pbgra32); all.Render(sheet);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(all));
            using (Stream o = File.Create(Path.Combine(dir, en ? "en.png" : "ru.png"))) enc.Save(o);
        }
        return 0;
    }
}
#endif
