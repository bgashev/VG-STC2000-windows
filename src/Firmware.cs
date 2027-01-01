// Прошивка принадлежит Samsung, поэтому в программу не входит. Установщик скачивает её
// по постоянному адресу, сверяет SHA-256 и применяет firmware.patch.
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;

static class Firmware
{
    public const string FileName = "raptor_firmware.img";
    public const string Url = "https://raw.githubusercontent.com/ondrej-zary/samsung-tvcam-fwloader/91ade6c555ad84fa95e290104a6faad53b5aa891/" + FileName;
    const int Size = 756580;
    const string OriginalHash = "87577a22b9438c7487b6813be4c13a2e7102423cd0ad095097947d788ee4bdae";
    const string PatchedHash = "3b6b6dbbe96b18e7e8af5c88c97e888e6d3ffb951c4ee963ae9ce3e297eb4906";
    static readonly string Installed = Path.Combine(App.Dir, "firmware.img");

    static bool Is(byte[] b, string hash)
    {
        using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").Equals(hash, StringComparison.OrdinalIgnoreCase);
    }

    public static byte[] Load()
    {
        byte[] b = File.ReadAllBytes(Installed);
        if (!Is(b, PatchedHash)) throw new Exception(L.T("Файл прошивки повреждён, переустановите драйвер", "The firmware file is damaged, reinstall the driver"));
        return b;
    }

    public static void Save(byte[] b) { File.WriteAllBytes(Installed, b); }

    // Уже установленный файл, файл рядом с установщиком или загрузка из интернета.
    public static byte[] Get(Action<double> progress)
    {
        try { return Load(); } catch { }
        string local = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), FileName);
        byte[] b = File.Exists(local) && new FileInfo(local).Length == Size ? File.ReadAllBytes(local) : null;
        if (b == null || !Is(b, OriginalHash)) b = Download(progress);
        if (!Is(b, OriginalHash)) throw new Exception(L.T("Скачанная прошивка не прошла проверку. Попробуйте ещё раз.", "The downloaded firmware failed verification. Please try again."));
        b = Patch(b);
        if (!Is(b, PatchedHash)) throw new Exception(L.T("Не удалось подготовить прошивку.", "Could not prepare the firmware."));
        return b;
    }

    static byte[] Download(Action<double> progress)
    {
        try
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var q = (HttpWebRequest)WebRequest.Create(Url);
            q.UserAgent = "StcCam"; q.Timeout = 20000; q.ReadWriteTimeout = 20000;
            var b = new byte[Size]; int o = 0, n;
            using (WebResponse r = q.GetResponse())
            using (Stream s = r.GetResponseStream())
                while (o < Size && (n = s.Read(b, o, Math.Min(32768, Size - o))) > 0) { o += n; progress((double)o / Size); }
            return b;
        }
        catch (Exception e)
        {
            throw new Exception(L.T("Не удалось скачать прошивку. Проверьте интернет и попробуйте ещё раз.", "Could not download the firmware. Check your internet connection and try again.") + "\n" + e.Message);
        }
    }

    static byte[] Patch(byte[] src)
    {
        using (var p = new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("firmware.patch")))
        using (var o = new MemoryStream())
        {
            while (p.BaseStream.Position < p.BaseStream.Length)
            {
                int from = p.ReadInt32(), len = p.ReadInt32();
                if (from < 0) o.Write(p.ReadBytes(len), 0, len); else o.Write(src, from, len);
            }
            return o.ToArray();
        }
    }
}
