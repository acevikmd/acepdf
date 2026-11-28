using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;

namespace AcePdf;

internal sealed class PencereKonumu(Window pencere)
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Nokta { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Dik { public int Sol, Ust, Sag, Alt; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Yer { public int Boyut, Bayrak, Goster; public Nokta Min, Max; public Dik Normal; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorBilgi { public int Boyut; public Dik Ekran, Calisma; public int Bayrak; }

    [DllImport("user32")] private static extern bool GetWindowPlacement(nint h, ref Yer yer);
    [DllImport("user32")] private static extern bool SetWindowPlacement(nint h, ref Yer yer);
    [DllImport("user32")] private static extern nint MonitorFromRect(ref Dik dik, uint secim);
    [DllImport("user32")] private static extern nint MonitorFromWindow(nint h, uint secim);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint h, ref MonitorBilgi bilgi);
    [DllImport("user32")] private static extern bool SetWindowPos(nint h, nint sira, int x, int y, int w, int b, uint flags);

    private record Kayit(int Sol, int Ust, int Sag, int Alt, bool Kapla);
    private static readonly string Yol = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AcePDF", "ayarlar.json");
    private nint H => new WindowInteropHelper(pencere).Handle;
    private Yer once;
    private Dik onceEkran;
    private WindowChrome? cerceve;
    [StructLayout(LayoutKind.Sequential)]
    private struct AppBar { public uint Boyut; public nint H; public uint Mesaj, Kenar; public Dik Alan; public nint Param; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Konum { public nint H, Sira; public int X, Y, En, Boy; public uint Bayrak; }
    [DllImport("shell32")] private static extern nuint SHAppBarMessage(uint mesaj, ref AppBar veri);
    [DllImport("user32")] private static extern nint SendMessage(nint h, uint mesaj, nint w, nint l);
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint h, uint ad, ref int deger, int boyut);
    private delegate bool MonitorGez(nint monitor, nint dc, ref Dik alan, nint veri);
    [DllImport("user32")] private static extern bool EnumDisplayMonitors(nint dc, nint sinir, MonitorGez gez, nint veri);

    [DllImport("user32")] private static extern bool IsZoomed(nint h);

    public void Bagla() => HwndSource.FromHwnd(H)?.AddHook(PencereMesaji);

    private nint PencereMesaji(nint h, int mesaj, nint w, nint l, ref bool islendi)
    {
        // WPF WindowState'i WM_SIZE'da günceller; ekranı kaplama başlarken (çift tıklama, Win+Yukarı)
        // ilk WM_WINDOWPOSCHANGING geldiğinde hâlâ Normal yazar. Bu yüzden IsZoomed sorulur.
        if (mesaj != 0x46 || Tam || !IsZoomed(h)) return 0;
        var k = Marshal.PtrToStructure<Konum>(l);
        if ((k.Bayrak & 3) != 0) return 0;
        var bilgi = new MonitorBilgi { Boyut = Marshal.SizeOf<MonitorBilgi>() };
        var hedef = new Dik { Sol = k.X, Ust = k.Y, Sag = k.X + k.En, Alt = k.Y + k.Boy };
        if (!GetMonitorInfo(MonitorFromRect(ref hedef, 2), ref bilgi)) return 0;
        var bar = new AppBar { Boyut = (uint)Marshal.SizeOf<AppBar>(), Alan = bilgi.Ekran };
        if ((SHAppBarMessage(4, ref bar) & 1) == 0) return 0;
        for (uint kenar = 0; kenar < 4; kenar++)
        {
            bar.Kenar = kenar;
            if (SHAppBarMessage(11, ref bar) == 0) continue; // ABM_GETAUTOHIDEBAREX
            var alan = bilgi.Calisma;
            switch (kenar)
            {
                case 0: alan.Sol = Math.Max(alan.Sol, bilgi.Ekran.Sol + 1); break;
                case 1: alan.Ust = Math.Max(alan.Ust, bilgi.Ekran.Ust + 1); break;
                case 2: alan.Sag = Math.Min(alan.Sag, bilgi.Ekran.Sag - 1); break;
                case 3: alan.Alt = Math.Min(alan.Alt, bilgi.Ekran.Alt - 1); break;
            }
            k.X = alan.Sol; k.Y = alan.Ust; k.En = alan.Sag - alan.Sol; k.Boy = alan.Alt - alan.Ust;
            Marshal.StructureToPtr(k, l, false);
            break;
        }
        return 0;
    }

    private static Dik GorunurKonum(Dik r)
    {
        // WINDOWPLACEMENT çalışma alanı koordinatları kullanır. Her ekranın ofseti farklı olabilir.
        bool gorunur = false;
        bool Gez(nint m, nint dc, ref Dik ekran, nint veri)
        {
            var b = new MonitorBilgi { Boyut = Marshal.SizeOf<MonitorBilgi>() };
            if (!GetMonitorInfo(m, ref b)) return true;
            int dx = b.Calisma.Sol - b.Ekran.Sol, dy = b.Calisma.Ust - b.Ekran.Ust;
            gorunur = Math.Min((long)r.Sag + dx, b.Calisma.Sag) - Math.Max((long)r.Sol + dx, b.Calisma.Sol) >= 100
                && r.Ust + (long)dy >= b.Calisma.Ust && r.Ust + (long)dy + 30 <= b.Calisma.Alt;
            return !gorunur;
        }
        EnumDisplayMonitors(0, 0, Gez, 0);
        if (gorunur) return r;
        var bilgi = new MonitorBilgi { Boyut = Marshal.SizeOf<MonitorBilgi>() };
        if (!GetMonitorInfo(MonitorFromRect(ref r, 2), ref bilgi)) return r;
        int en = (int)Math.Min((long)r.Sag - r.Sol, bilgi.Calisma.Sag - bilgi.Calisma.Sol);
        int boy = (int)Math.Min((long)r.Alt - r.Ust, bilgi.Calisma.Alt - bilgi.Calisma.Ust);
        r.Sol = Math.Clamp(r.Sol, bilgi.Ekran.Sol, bilgi.Ekran.Sol + bilgi.Calisma.Sag - bilgi.Calisma.Sol - en);
        r.Ust = Math.Clamp(r.Ust, bilgi.Ekran.Ust, bilgi.Ekran.Ust + bilgi.Calisma.Alt - bilgi.Calisma.Ust - boy);
        r.Sag = r.Sol + en; r.Alt = r.Ust + boy;
        return r;
    }
    public bool Tam { get; private set; }

    private Yer Oku()
    {
        var yer = new Yer { Boyut = Marshal.SizeOf<Yer>() };
        GetWindowPlacement(H, ref yer);
        return yer;
    }

    [DllImport("user32")] private static extern bool GetWindowRect(nint h, out Dik dik);

    public Thickness Kenarlar()
    {
        if (Tam || pencere.WindowState != WindowState.Maximized) return new Thickness(0);
        var bilgi = new MonitorBilgi { Boyut = Marshal.SizeOf<MonitorBilgi>() };
        if (!GetMonitorInfo(MonitorFromWindow(H, 2), ref bilgi) || !GetWindowRect(H, out var r)) return new Thickness(0);
        var alan = bilgi.Calisma;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(pencere);
        return new Thickness(Math.Max(0, alan.Sol - r.Sol) / dpi.DpiScaleX, Math.Max(0, alan.Ust - r.Ust) / dpi.DpiScaleY,
            Math.Max(0, r.Sag - alan.Sag) / dpi.DpiScaleX, Math.Max(0, r.Alt - alan.Alt) / dpi.DpiScaleY);
    }

    public void Yukle()
    {
        try
        {
            var k = JsonSerializer.Deserialize<Kayit>(File.ReadAllText(Yol));
            if (k != null && k.Sag > k.Sol + 100L && k.Alt > k.Ust + 100L)
            {
                var r = new Dik { Sol = k.Sol, Ust = k.Ust, Sag = k.Sag, Alt = k.Alt };
                var yer = Oku();
                yer.Normal = GorunurKonum(r);
                yer.Goster = k.Kapla ? 3 : 1;
                SetWindowPlacement(H, ref yer);
                return;
            }
        }
        catch (Exception) { }
        pencere.WindowState = WindowState.Maximized;
    }

    public void Kaydet()
    {
        var yer = Tam ? once : Oku();
        var r = yer.Normal;
        bool kapla = yer.Goster == 3 || (yer.Goster == 2 && (yer.Bayrak & 2) != 0);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Yol)!);
            var json = JsonSerializer.Serialize(new Kayit(r.Sol, r.Ust, r.Sag, r.Alt, kapla));
            using var kilit = new Mutex(false, @"Local\AcePDF.PencereAyarlari");
            try { if (!kilit.WaitOne(400)) return; } catch (AbandonedMutexException) { }
            try { File.WriteAllText(Yol, json); } finally { kilit.ReleaseMutex(); }
        }
        catch (Exception) { }
    }

    public void TamEkran()
    {
        var bilgi = new MonitorBilgi { Boyut = Marshal.SizeOf<MonitorBilgi>() };
        if (!GetMonitorInfo(MonitorFromWindow(H, 2), ref bilgi)) return;
        int kapali = 1, acik = 0;
        DwmSetWindowAttribute(H, 3, ref kapali, sizeof(int));
        SendMessage(H, 11, 0, 0); // WM_SETREDRAW
        try
        {
            if (Tam)
            {
                WindowChrome.SetWindowChrome(pencere, cerceve);
                pencere.ResizeMode = ResizeMode.CanResize;
                pencere.WindowStyle = WindowStyle.SingleBorderWindow;
                Tam = false;
                SetWindowPlacement(H, ref once);
                if (once.Goster == 1) DikdortgeneGit(onceEkran);
                return;
            }
            once = Oku();
            GetWindowRect(H, out onceEkran);
            cerceve = WindowChrome.GetWindowChrome(pencere);
            Tam = true;
            pencere.WindowStyle = WindowStyle.None;
            pencere.ResizeMode = ResizeMode.NoResize;
            WindowChrome.SetWindowChrome(pencere, null);
            if (once.Goster == 3)
            {
                var yer = once;
                yer.Goster = 1;
                yer.Normal = bilgi.Ekran;
                int dx = bilgi.Ekran.Sol - bilgi.Calisma.Sol, dy = bilgi.Ekran.Ust - bilgi.Calisma.Ust;
                yer.Normal.Sol += dx; yer.Normal.Sag += dx; yer.Normal.Ust += dy; yer.Normal.Alt += dy;
                SetWindowPlacement(H, ref yer);
            }
            DikdortgeneGit(bilgi.Ekran);
        }
        finally
        {
            SendMessage(H, 11, 1, 0);
            pencere.InvalidateVisual();
            DwmSetWindowAttribute(H, 3, ref acik, sizeof(int));
        }
    }
    private void DikdortgeneGit(Dik r) =>
        SetWindowPos(H, 0, r.Sol, r.Ust, r.Sag - r.Sol, r.Alt - r.Ust, 0x34);
}
