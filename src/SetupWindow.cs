using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class SetupWindow
{
    public enum State { Start, Installed, Confirm, Busy, WaitCamera, Ready, Removed, Error }

    public readonly Window Window;
    readonly Button first, second, lang, close;
    readonly TextBlock heading, text;
    readonly FrameworkElement page, barBox, bar, glow, root;
    readonly TranslateTransform slide, barMove;
    readonly ScaleTransform zoom;
    readonly DispatcherTimer timer = new DispatcherTimer();
    readonly bool startedForRemoval;
    bool removing;
    string step = "", error = "";
    public State Current;

    T Get<T>(string name) where T : class { return (T)Window.FindName(name); }

    public SetupWindow(bool uninstall)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("SetupWindow.xaml")) Window = (Window)XamlReader.Load(s);
        first = Get<Button>("First"); second = Get<Button>("Second"); lang = Get<Button>("Lang");
        close = Get<Button>("Close"); heading = Get<TextBlock>("Heading"); text = Get<TextBlock>("Text");
        page = Get<FrameworkElement>("Page"); barBox = Get<FrameworkElement>("BarBox"); bar = Get<FrameworkElement>("Bar");
        glow = Get<FrameworkElement>("Glow"); root = Get<FrameworkElement>("Root"); zoom = Get<ScaleTransform>("Zoom");
        slide = Get<TranslateTransform>("Slide"); barMove = Get<TranslateTransform>("BarMove");
        Get<Image>("Photo").Source = Picture("camera.png"); Window.Icon = Picture("camera.png");

        startedForRemoval = removing = uninstall;
        first.Click += delegate { OnFirst(); };
        second.Click += delegate { OnSecond(); };
        lang.Click += delegate { L.Ru = !L.Ru; Show(Current); };
        close.Click += delegate { Window.Close(); };
        root.MouseLeftButtonDown += delegate { try { Window.DragMove(); } catch (InvalidOperationException) { } };
        Window.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape) Window.Close(); };
        Window.Loaded += delegate { Appear(1, null); };
        Window.Closing += delegate(object o, CancelEventArgs e)
        {
            if (Current == State.Busy) { e.Cancel = true; return; }
            if (closing) return;
            closing = e.Cancel = true; // сначала плавно исчезаем, потом закрываемся
            Appear(0, delegate { Window.Close(); });
        };
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += delegate { if (Current == State.WaitCamera && CameraWorks()) Show(State.Ready); };
        Show(uninstall ? State.Confirm : Installer.IsInstalled() ? State.Installed : State.Start);
    }

    public void ShowDialog() { Window.ShowDialog(); }

    bool closing;
    void Appear(double to, EventHandler then)
    {
        var t = TimeSpan.FromMilliseconds(to > 0 ? 260 : 160);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(to, t);
        if (then != null) fade.Completed += then;
        root.BeginAnimation(UIElement.OpacityProperty, fade);
        foreach (DependencyProperty p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            zoom.BeginAnimation(p, new DoubleAnimation(to > 0 ? 1 : 0.96, t) { EasingFunction = ease });
    }

    static BitmapImage Picture(string name)
    {
        var b = new BitmapImage();
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = s; b.EndInit();
        }
        b.Freeze(); return b;
    }

    // Объектив светится: синим мигает во время работы, зелёным горит после успеха, красным при ошибке.
    void Lens(string color, bool pulse)
    {
        if (color != null)
        {
            var c = (Color)ColorConverter.ConvertFromString(color); string[] n = { "Glow1", "Glow2", "Glow3" }; byte[] a = { 255, 136, 0 };
            for (int i = 0; i < 3; i++) Get<GradientStop>(n[i]).Color = Color.FromArgb(a[i], c.R, c.G, c.B);
        }
        var d = pulse ? new DoubleAnimation(0.25, 0.95, TimeSpan.FromMilliseconds(750)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() }
                      : new DoubleAnimation(color == null ? 0 : 0.85, TimeSpan.FromMilliseconds(350));
        glow.BeginAnimation(UIElement.OpacityProperty, d);
    }

    static bool CameraWorks() { try { return Camera.FindLoaded().Count > 0; } catch { return false; } }

    static void Set(Button b, string icon, string label)
    {
        b.Visibility = label == null ? Visibility.Collapsed : Visibility.Visible;
        b.Tag = icon; b.Content = label;
    }

    public void Show(State s)
    {
        Current = s;
        Window.Title = L.T("Драйвер камеры VG-STC2000", "VG-STC2000 Camera Driver");
        lang.Content = L.Ru ? "EN" : "RU";
        bool busy = s == State.Busy;
        lang.Visibility = close.Visibility = busy ? Visibility.Hidden : Visibility.Visible;
        barBox.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        first.Background = (Brush)Window.FindResource(s == State.Confirm ? "Bad" : "Ink");
        switch (s)
        {
            case State.Start:
                heading.Text = "VG-STC2000";
                text.Text = L.T("Неофициальный драйвер для Windows.\nДля установки нужен интернет.", "Unofficial driver for Windows.\nInternet is needed to install.");
                Set(first, "\uE896", L.T("Установить", "Install")); Set(second, "", null);
                break;
            case State.Installed:
                bool same = Installer.InstalledVersion() == App.Version;
                heading.Text = same ? L.T("Уже установлен", "Already installed") : L.T("Установлена другая версия", "Another version is installed");
                text.Text = same ? L.T("Версия ", "Version ") + App.Version : L.T("Этот установщик поставит версию ", "This installer contains version ") + App.Version + ".";
                Set(first, "\uE72C", same ? L.T("Переустановить", "Reinstall") : L.T("Заменить", "Replace")); Set(second, "\uE74D", L.T("Удалить", "Remove"));
                break;
            case State.Confirm:
                heading.Text = L.T("Удалить драйвер?", "Remove the driver?");
                text.Text = L.T("Камера перестанет работать в Windows.", "The camera will stop working in Windows.");
                Set(first, "\uE74D", L.T("Удалить", "Remove")); Set(second, "\uE711", L.T("Отмена", "Cancel"));
                break;
            case State.Busy:
                heading.Text = removing ? L.T("Удаление", "Removing") : L.T("Установка", "Installing");
                text.Text = step;
                Set(first, "", null); Set(second, "", null);
                break;
            case State.WaitCamera:
                heading.Text = L.T("Подключите камеру", "Plug in the camera");
                text.Text = L.T("Драйвер установлен. Если камера уже в USB, выньте её и вставьте снова.", "The driver is installed. If the camera is already in USB, unplug it and plug it in again.");
                Set(first, "\uE73E", L.T("Закрыть", "Close")); Set(second, "", null);
                break;
            case State.Ready:
                heading.Text = L.T("Камера работает", "The camera works");
                text.Text = L.T("В программах выбирайте MAX64380.", "Choose MAX64380 in your apps.");
                Set(first, "\uE73E", L.T("Готово", "Done")); Set(second, "\uEB51", L.T("Сказать спасибо", "Say thanks"));
                break;
            case State.Removed:
                heading.Text = L.T("Драйвер удалён", "Driver removed");
                text.Text = "";
                Set(first, "\uE73E", L.T("Закрыть", "Close")); Set(second, "", null);
                break;
            case State.Error:
                heading.Text = L.T("Не получилось", "Something went wrong");
                text.Text = error;
                Set(first, "\uE72C", L.T("Повторить", "Try again")); Set(second, "", null);
                break;
        }
        if (busy || s == State.WaitCamera) Lens("#3D8BFF", true);
        else if (s == State.Ready) Lens("#35C46A", false);
        else if (s == State.Error) Lens("#FF4B3A", false);
        else Lens(null, false);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        timer.IsEnabled = s == State.WaitCamera;
    }

    void OnFirst()
    {
        switch (Current)
        {
            case State.Start: case State.Installed: removing = false; Work(); break;
            case State.Confirm: removing = true; Work(); break;
            case State.Error: Work(); break;
            default: Window.Close(); break;
        }
    }

    void OnSecond()
    {
        if (Current == State.Ready) Thank();
        else if (Current == State.Installed) { removing = true; Show(State.Confirm); }
        else if (Current == State.Confirm && !startedForRemoval) { removing = false; Show(State.Installed); }
        else Window.Close();
    }

    // Установщик запущен с правами администратора. Через проводник браузер откроется с обычными правами.
    static void Thank()
    {
        try { System.Diagnostics.Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + App.ThanksUrl + "\""); }
        catch (Win32Exception) { }
    }

    void Work()
    {
        step = ""; Show(State.Busy); bar.BeginAnimation(FrameworkElement.WidthProperty, null); bar.Width = 0;
        var t = new Thread(delegate()
        {
            string failure = null;
            try
            {
                if (removing) Installer.Uninstall(Report); else Installer.Install(Report);
                if (!removing) for (int i = 0; i < 24 && !CameraWorks(); i++) Thread.Sleep(250);
                else Thread.Sleep(400);
            }
            catch (Exception e) { failure = e.Message; }
            Window.Dispatcher.BeginInvoke((Action)delegate
            {
                barMove.BeginAnimation(TranslateTransform.XProperty, null);
                error = failure;
                Show(failure != null ? State.Error : removing ? State.Removed : CameraWorks() ? State.Ready : State.WaitCamera);
            });
        });
        t.IsBackground = true; t.Start();
    }

    void Report(string name, double part) { Window.Dispatcher.BeginInvoke((Action)delegate { Progress(name, part); }); }

    bool running;
    public void Progress(string name, double part)
    {
        step = name; text.Text = name;
        double w = barBox.Width; // ActualWidth до первой отрисовки равен нулю
        if (part >= 0)
        {
            running = false; barMove.BeginAnimation(TranslateTransform.XProperty, null);
            bar.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(w * part, TimeSpan.FromMilliseconds(150)));
        }
        else if (!running)
        {
            running = true; bar.BeginAnimation(FrameworkElement.WidthProperty, null); bar.Width = w / 3;
            barMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-w / 3, w, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever });
        }
    }

    public void SetError(string s) { error = s; }
}
