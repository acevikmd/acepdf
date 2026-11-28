using System.Diagnostics;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AcePdf;

public partial class Pencere : Window
{
    private readonly PencereKonumu konum;
    private readonly string? sonucYolu, pngYolu, sinaSorgu;
    private readonly DateTime baslangic = Process.GetCurrentProcess().StartTime;
    private BelgeOturumu? belge;
    private CancellationTokenSource arama = new();
    private List<Bulgu> bulunan = [];
    private int sira = -1;
    private bool araniyor;
    private bool cubukAyari, kapanis, sinaBitti;
    private long? ilkMs;
    private Size[] ilkOlculer = [];
    private double ilkBellek;

    public Pencere(string[] args)
    {
        bool sina = args.Length >= 3 && args[0] == "--kendini-sina";
        string? yol = sina ? args[1] : args.FirstOrDefault();
        var ilkOturum = yol == null ? null : new BelgeOturumu();
        var ilkBoyut = ilkOturum?.Ac(yol!);
        InitializeComponent();
        konum = new(this);
        string? Deger(string ad)
        {
            int i = Array.IndexOf(args, ad);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        if (sina)
        {
            sonucYolu = args[2];
            pngYolu = Deger("--ekran-goruntusu");
            sinaSorgu = Deger("--ara");
        }
        SourceInitialized += (_, _) =>
        {
            konum.Bagla();
            System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle)?.AddHook(TekerlekMesaji);
            if (sina) WindowState = WindowState.Maximized;
            else konum.Yukle();
        };
        SizeChanged += (_, _) => CerceveyiGuncelle();
        LocationChanged += (_, _) => CerceveyiGuncelle();
        StateChanged += (_, _) =>
        {
            CerceveyiGuncelle();
            bool buyuk = WindowState == WindowState.Maximized;
            BuyutDugme.Content = buyuk ? "\uE923" : "\uE922";
            BuyutDugme.ToolTip = buyuk ? "Önceki boyuta dön" : "Ekranı kapla";
        };
        Closing += (_, _) =>
        {
            kapanis = true;
            if (!sina) konum.Kaydet();
            arama.Cancel();
            if (belge != null) _ = belge.Kapat();
        };
        Alan.Degisti += GostergeleriYenile;
        Alan.IlkSayfa += IlkGoruntu;
        Alan.Hata += HataGoster;
        Dikey.ValueChanged += (_, _) => { if (!cubukAyari) Alan.Kaydir(Alan.X, Dikey.Value); };
        Yatay.ValueChanged += (_, _) => { if (!cubukAyari) Alan.Kaydir(Yatay.Value, Alan.Y); };
        PreviewKeyDown += Tus;
        PreviewMouseWheel += Tekerlek;
        DragOver += (_, e) =>
        {
            e.Effects = BirakilanYol(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += async (_, e) =>
        {
            if (BirakilanYol(e) is string yol) await Ac(yol);
        };
        Loaded += async (_, _) => { Alan.Focus(); if (yol != null) await Ac(yol, ilkOturum, ilkBoyut); };
        GostergeleriYenile();
    }

    private static string? BirakilanYol(DragEventArgs e)
    {
        try { return (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(); }
        catch (Exception ex) { Program.HataKaydet(ex); return null; }
    }

    private void CerceveyiGuncelle()
    {
        var kenar = konum.Kenarlar();
        DisKenar.Margin = kenar;
        var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(this);
        if (chrome != null)
        {
            chrome.ResizeBorderThickness = konum.Tam || WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(5);
            // WindowChrome başlık bölgesini pencerenin üst kenarından, boyutlandırma kenarından
            // sonra sayar: [ResizeTop, ResizeTop + CaptionHeight). Ekranı kaplamışken pencere
            // ekranın üstünden kenar.Top kadar taşar; satır o kadar aşağıda başlar.
            chrome.CaptionHeight = konum.Tam ? 0 : Math.Max(0, Ust.Height + kenar.Top - chrome.ResizeBorderThickness.Top);
        }
    }

    private async Task Ac(string yol, BelgeOturumu? hazir = null, Task<Size[]>? ilkBoyut = null)
    {
        AramayiKapat();
        var eski = belge;
        var kaynak = hazir ?? new BelgeOturumu();
        belge = kaynak;
        if (eski != null) _ = eski.Kapat();
        Alan.Baslat(null, []);
        ilkMs = null;
        DosyaAdi.Text = Path.GetFileName(yol);
        Title = DosyaAdi.Text + " — AcePDF";
        Mesaj.Visibility = Visibility.Collapsed;
        try
        {
            var ilk = await (ilkBoyut ?? kaynak.Ac(yol));
            if (belge != kaynak || kapanis) return;
            ilkOlculer = ilk;
            Alan.Baslat(kaynak, ilk);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (belge == kaynak) HataGoster(ex switch
            {
                FileNotFoundException or DirectoryNotFoundException => "Bu dosya bulunamadı.",
                InvalidDataException => ex.Message,
                _ => "Bu dosya açılamadı."
            });
        }
    }

    private void HataGoster(string ileti)
    {
        if (kapanis) return;
        var eski = belge;
        belge = null;
        if (eski != null) _ = eski.Kapat();
        AramayiKapat();
        Alan.Baslat(null, []);
        Mesaj.Text = ileti;
        Mesaj.Visibility = Visibility.Visible;
        if (sonucYolu != null) _ = SinaBitir(ileti, 0, null);
    }

    private async void IlkGoruntu()
    {
        var kaynak = belge;
        if (kaynak == null || kapanis) return;
        ilkMs = (long)Math.Round((DateTime.Now - baslangic).TotalMilliseconds);
        ilkBellek = Math.Round(Process.GetCurrentProcess().WorkingSet64 / 1048576d, 1);
        try
        {
            // Sınama ilk görünür kareyi kaydeder. Arama ve boyut taraması daha sonra başlar.
            if (pngYolu != null) EkranKaydet();
            if (!kaynak.BoyutlarTam)
            {
                var boyut = await kaynak.Boyutlar(ilkOlculer);
                if (belge != kaynak || kapanis) return;
                Alan.BoyutlariKur(boyut);
            }
            if (sonucYolu == null) return;
            int? adet = sinaSorgu == null ? null : await TumBelgedeAra(kaynak, sinaSorgu, 0, CancellationToken.None);
            await SinaBitir("", kaynak.Adet, adet);
        }
        catch (OperationCanceledException) { }
        catch (BelgeYenilemeHatasi ex) { if (belge == kaynak) HataGoster(ex.Message); }
        catch (Exception ex)
        {
            Program.HataKaydet(ex);
            if (sonucYolu != null) await SinaBitir("Sınama tamamlanamadı.", kaynak.Adet, null);
        }
    }

    private void EkranKaydet()
    {
        var dpi = VisualTreeHelper.GetDpi(Kok);
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(Kok.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(Kok.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(Kok);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var dosya = File.Create(pngYolu!);
        png.Save(dosya);
    }

    private async Task SinaBitir(string hata, int sayfaSayisi, int? aramaSonucSayisi)
    {
        if (sinaBitti) return;
        sinaBitti = true;
        try
        {
            if (hata.Length > 0 && pngYolu != null)
            {
                try { Kok.UpdateLayout(); EkranKaydet(); } catch (IOException) { }
            }
            var json = JsonSerializer.Serialize(new
            {
                sayfaSayisi,
                boyutOkumaMs = belge?.BoyutOkumaMs,
                ilkSayfaGorunenekadarMs = ilkMs,
                calismaKumesiMB = ilkMs.HasValue ? ilkBellek : Math.Round(Process.GetCurrentProcess().WorkingSet64 / 1048576d, 1),
                aramaSonucSayisi,
                hata
            },
                new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            await File.WriteAllTextAsync(sonucYolu!, json);
        }
        catch (Exception) { Application.Current.Shutdown(1); return; }
        Close();
    }

    private void GostergeleriYenile()
    {
        bool var = Alan.Adet > 0;
        SayfaDugme.Visibility = var && SayfaKutu.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        Yuzde.Visibility = var ? Visibility.Visible : Visibility.Collapsed;
        SayfaDugme.Content = $"{Alan.Orta + 1} / {Alan.Adet}";
        Yuzde.Content = $"%{Math.Round(Alan.Olcek * 100)}";
        cubukAyari = true;
        try
        {
            void Ayarla(System.Windows.Controls.Primitives.ScrollBar cubuk, double max, double alan, double deger)
            {
                cubuk.Visibility = !konum.Tam && var && max > 0.5 ? Visibility.Visible :
                    cubuk == Dikey && var && !konum.Tam ? Visibility.Hidden : Visibility.Collapsed;
                cubuk.Maximum = max;
                cubuk.ViewportSize = alan;
                cubuk.LargeChange = alan;
                cubuk.Value = deger;
            }
            Ayarla(Dikey, Alan.EnFazlaY, Alan.ActualHeight, Alan.Y);
            Ayarla(Yatay, Alan.EnFazlaX, Alan.ActualWidth, Alan.X);
        }
        finally { cubukAyari = false; }
    }

    private void SayfaDuzenle(object sender, RoutedEventArgs e)
    {
        SayfaKutu.Text = (Alan.Orta + 1).ToString();
        SayfaDugme.Visibility = Visibility.Collapsed;
        SayfaKutu.Visibility = Visibility.Visible;
        SayfaKutu.Focus();
        SayfaKutu.SelectAll();
    }

    private void SayfaVazgec(object sender, KeyboardFocusChangedEventArgs e)
    {
        SayfaKutu.Visibility = Visibility.Collapsed;
        GostergeleriYenile();
    }

    private void MenuAc(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = Yuzde, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Ekle(string isim, Sigdirma kip, double deger)
        {
            var satir = new MenuItem
            {
                Header = isim,
                IsChecked = Alan.Kip == kip &&
                (kip != Sigdirma.Sabit || Math.Abs(Alan.Olcek - deger) < 0.001)
            };
            satir.Click += (_, _) => Alan.Yakinlas(kip, deger, OrtaNokta);
            menu.Items.Add(satir);
        }
        Ekle("Genişliğe sığdır", Sigdirma.Genislik, 1);
        Ekle("Sayfaya sığdır", Sigdirma.Sayfa, 1);
        foreach (int oran in new[] { 50, 75, 100, 125, 150, 200 }) Ekle("%" + oran, Sigdirma.Sabit, oran / 100d);
        menu.IsOpen = true;
    }

    private Point OrtaNokta => new(Alan.ActualWidth / 2, Alan.ActualHeight / 2);
    private void Tekerlek(object sender, MouseWheelEventArgs e)
    {
        TekerlekIsle(e.Delta, e.GetPosition(Alan));
        e.Handled = true;
    }

    // Çentik başına 120 mantıksal piksel (Delta zaten çentik başına 120).
    private void TekerlekIsle(int delta, Point nokta)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            Alan.Yakinlas(Sigdirma.Sabit, Alan.Olcek * Math.Pow(1.1, delta / 120d), nokta);
        else
            Alan.Kaydir(Alan.X, Alan.Y - delta);
    }

    // Üst satırın sürüklenen (başlık) bölgesinde WPF'nin altında öğe yoktur ve MouseWheel olayı
    // hiç oluşmaz. O durumda tekerlek mesajı burada yakalanıp sayfaya uygulanır.
    private nint TekerlekMesaji(nint h, int mesaj, nint w, nint l, ref bool islendi)
    {
        if (mesaj != 0x020A || Mouse.DirectlyOver != null || Alan.Adet == 0) return 0;
        int delta = (short)((w.ToInt64() >> 16) & 0xffff);
        var ekran = new Point((short)(l.ToInt64() & 0xffff), (short)((l.ToInt64() >> 16) & 0xffff));
        Point nokta;
        try
        {
            var pencerede = PointFromScreen(ekran);
            if (pencerede.X < 0 || pencerede.Y < 0 || pencerede.X > ActualWidth || pencerede.Y > ActualHeight) return 0;
            nokta = Alan.PointFromScreen(ekran);
        }
        catch (InvalidOperationException) { return 0; }
        TekerlekIsle(delta, nokta);
        islendi = true;
        return 0;
    }

    private void AraAc(object sender, RoutedEventArgs e) => AramayiAc();
    private void AramayiAc()
    {
        if (belge == null) return;
        Ust.Visibility = Visibility.Visible;
        AraAlan.Visibility = Visibility.Visible;
        AraKutu.Focus();
        AraKutu.SelectAll();
    }

    private void AramayiKapat()
    {
        arama.Cancel();
        AraAlan.Visibility = Visibility.Collapsed;
        AraKutu.Clear();
        bulunan = [];
        sira = -1;
        Alan.Bulgular(bulunan);
        Sayac.Text = "0";
        if (konum.Tam) Ust.Visibility = Visibility.Collapsed;
        Alan.Focus();
    }

    private static async Task<int> TumBelgedeAra(BelgeOturumu kaynak, string sorgu, int bas,
        CancellationToken iptal, Action<List<Bulgu>>? bildir = null)
    {
        int toplam = 0;
        string katli = AramaEslestirici.Katla(sorgu.Trim());
        if (katli.Length == 0) return 0;
        for (int n = 0; n < kaynak.Adet; n++)
        {
            int i = (bas + n) % kaynak.Adet;
            iptal.ThrowIfCancellationRequested();
            List<Bulgu> sayfa;
            try { sayfa = await kaynak.Ara(i, katli, iptal); }
            catch (InvalidDataException) { continue; }
            iptal.ThrowIfCancellationRequested();
            toplam += sayfa.Count;
            if (sayfa.Count > 0) bildir?.Invoke(sayfa);
        }
        return toplam;
    }

    private async void SorguDegisti(object sender, TextChangedEventArgs e)
    {
        arama.Cancel();
        arama = new();
        var iptal = arama.Token;
        var kaynak = belge;
        string sorgu = AraKutu.Text.Trim();
        bulunan = [];
        sira = -1;
        Sayac.Text = "0";
        Alan.Bulgular(bulunan);
        araniyor = sorgu.Length > 0 && kaynak != null;
        if (!araniyor || kaynak == null) return;
        Sayac.Text = "…";
        int bas = Math.Max(0, Alan.Orta);
        try
        {
            await Task.Delay(180, iptal);
            await TumBelgedeAra(kaynak, sorgu, bas, iptal, sayfa =>
            {
                int yer = bulunan.FindIndex(b => b.Sayfa > sayfa[0].Sayfa);
                if (yer < 0) yer = bulunan.Count;
                bulunan.InsertRange(yer, sayfa);
                Alan.BulgulariEkle(sayfa);
                if (sira < 0) { sira = yer; Alan.Goster(bulunan[sira]); }
                else if (yer <= sira) sira += sayfa.Count;
                SayaciYenile();
            });
            if (iptal.IsCancellationRequested) return;
            araniyor = false;
            SayaciYenile();
        }
        catch (OperationCanceledException) { }
        catch (BelgeYenilemeHatasi ex) { if (!iptal.IsCancellationRequested) HataGoster(ex.Message); }
        catch (Exception) { if (!iptal.IsCancellationRequested) Sayac.Text = "Arama tamamlanamadı"; }
    }

    private void SayaciYenile() => Sayac.Text = bulunan.Count == 0 ? (araniyor ? "…" : "0")
        : $"{sira + 1} / {bulunan.Count}{(araniyor ? " …" : "")}";

    private void Sonraki(int adim)
    {
        if (bulunan.Count == 0) return;
        sira = (sira + adim + bulunan.Count) % bulunan.Count;
        SayaciYenile();
        Alan.Goster(bulunan[sira]);
    }

    private void TamEkran()
    {
        if (!konum.Tam) AramayiKapat();
        konum.TamEkran();
        CerceveyiGuncelle();
        Ust.Visibility = konum.Tam ? Visibility.Collapsed : Visibility.Visible;
        GostergeleriYenile();
        Alan.Focus();
    }

    private void Kucult(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Buyut(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Kapat(object sender, RoutedEventArgs e) => Close();

    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern short VkKeyScan(char harf);

    private static bool ArtiTusu(Key tus, bool shift)
    {
        if (tus is Key.Add or Key.OemPlus) return true;
        short arti = VkKeyScan('+');
        return arti != -1 && KeyInterop.VirtualKeyFromKey(tus) == (arti & 255) && ((arti & 256) == 0 || shift);
    }

    private async void Tus(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        e.Handled = true;
        try
        {
            if (ctrl && e.Key == Key.O)
            {
                var diyalog = new OpenFileDialog { Title = "PDF aç", Filter = "PDF dosyaları (*.pdf)|*.pdf", CheckFileExists = true };
                if (diyalog.ShowDialog(this) == true) await Ac(diyalog.FileName);
            }
            else if (ctrl && e.Key == Key.F) AramayiAc();
            else if (e.Key == Key.F11) TamEkran();
            else if (e.Key == Key.Escape)
            {
                if (AraAlan.IsVisible) AramayiKapat();
                else if (SayfaKutu.IsVisible) Alan.Focus();
                else if (konum.Tam) TamEkran();
            }
            else if (SayfaKutu.IsKeyboardFocused && e.Key == Key.Enter)
            {
                if (int.TryParse(SayfaKutu.Text, out int n) && n > 0) Alan.Git(n - 1);
                Alan.Focus();
            }
            else if (AraAlan.IsVisible && (e.Key == Key.F3 || (e.Key == Key.Enter && AraKutu.IsKeyboardFocused))) Sonraki(shift ? -1 : 1);
            else if (Keyboard.FocusedElement is TextBox) e.Handled = false;
            else if (ctrl && e.Key == Key.C) Alan.Kopyala();
            else if (ctrl && e.Key == Key.A) await Alan.TumunuSec();
            else if (ctrl && e.Key is Key.D0 or Key.NumPad0) Alan.Yakinlas(Sigdirma.Genislik, 1, OrtaNokta);
            else if (ctrl && ArtiTusu(e.Key, shift)) Alan.Yakinlas(Sigdirma.Sabit, Alan.Olcek * 1.1, OrtaNokta);
            else if (ctrl && e.Key is Key.Subtract or Key.OemMinus) Alan.Yakinlas(Sigdirma.Sabit, Alan.Olcek / 1.1, OrtaNokta);
            else switch (e.Key)
                {
                    case Key.Up: Alan.Kaydir(Alan.X, Alan.Y - 48); break;
                    case Key.Down: Alan.Kaydir(Alan.X, Alan.Y + 48); break;
                    case Key.Left: Alan.Kaydir(Alan.X - 48, Alan.Y); break;
                    case Key.Right: Alan.Kaydir(Alan.X + 48, Alan.Y); break;
                    case Key.Home: Alan.Kaydir(0, 0); break;
                    case Key.End: Alan.Kaydir(Alan.X, Alan.EnFazlaY); break;
                    case Key.PageUp: case Key.Space when shift: Alan.Kaydir(Alan.X, Alan.Y - Alan.ActualHeight); break;
                    case Key.PageDown: case Key.Space: Alan.Kaydir(Alan.X, Alan.Y + Alan.ActualHeight); break;
                    default: e.Handled = false; break;
                }
        }
        catch (OperationCanceledException) { }
        catch (System.Runtime.InteropServices.ExternalException) { }
        catch (InvalidDataException) { }
        catch (BelgeYenilemeHatasi ex) { HataGoster(ex.Message); }
    }
}
