using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AcePdf;

internal enum Sigdirma { Genislik, Sayfa, Sabit }

internal sealed class SayfaAlani : FrameworkElement
{
    private const int Aralik = 8;
    private const long BellekSiniri = 120L * 1024 * 1024;
    private const int Karo = 768;
    private Size[] boyutlar = [];
    private double[] ustler = [];
    private double[] carpanlar = [];
    private double en, boy, sabitOlcek = 1;
    private BelgeOturumu? belge;
    private readonly Dictionary<Parca, BitmapSource> resimler = new();
    private readonly HashSet<int> bozukSayfalar = [];
    private List<Parca> istenen = [];
    private CancellationTokenSource cizim = new();
    private bool ciziyor, ilkBekliyor, cizimPlanli;
    private readonly Dictionary<int, List<Bulgu>> sonuclar = new();
    private Bulgu? etkin;
    private Secim? secim;
    private static readonly Brush Sari = Firca(100, 255, 215, 0), Turuncu = Firca(160, 255, 130, 20), Mavi = Firca(95, 45, 125, 245);
    public Sigdirma Kip { get; private set; } = Sigdirma.Genislik;
    public double Olcek => Orta >= 0 && Orta < carpanlar.Length ? carpanlar[Orta] * 72 / 96 : sabitOlcek;
    public double X { get; private set; }
    public double Y { get; private set; }
    public double EnFazlaX => Math.Max(0, en - ActualWidth);
    public double EnFazlaY => Math.Max(0, boy - ActualHeight);
    public int Orta => SayfaNo(Y + ActualHeight / 2);
    public int Adet => boyutlar.Length;
    public event Action? Degisti, IlkSayfa;
    public event Action<string>? Hata;

    public SayfaAlani()
    {
        ClipToBounds = true;
        Focusable = true;
        FocusVisualStyle = null;
        SizeChanged += (_, _) => Yerles(konumuKoru: true);
    }

    private static SolidColorBrush Firca(byte a, byte r, byte g, byte b)
    {
        var firca = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        firca.Freeze();
        return firca;
    }

    public void Baslat(BelgeOturumu? yeni, Size[] boyut)
    {
        belge = yeni;
        ilkBekliyor = yeni != null;
        X = Y = 0;
        Kip = Sigdirma.Genislik;
        cizim.Cancel();
        cizim = new();
        resimler.Clear();
        bozukSayfalar.Clear();
        sonuclar.Clear();
        etkin = null;
        SecimiSil();
        BoyutlariKur(boyut);
    }

    public void BoyutlariKur(Size[] boyut)
    {
        if (boyut.Length == Adet && Adet > 0)
        {
            boyutlar = boyut;
            Yerles(konumuKoru: true);
            return;
        }
        boyutlar = boyut;
        ustler = new double[Adet];
        carpanlar = new double[Adet];
        Yerles();
    }

    public void Yakinlas(Sigdirma kip, double deger, Point sabit)
    {
        if (Adet == 0) return;
        int i = SayfaNo(Y + sabit.Y);
        var eski = Cerceve(i);
        double rx = (sabit.X - eski.X) / eski.Width, ry = (sabit.Y - eski.Y) / eski.Height;
        Kip = kip;
        sabitOlcek = Math.Clamp(deger, 0.1, 8);
        Yerles();
        var yeni = Cerceve(i);
        Kaydir(X + yeni.X + rx * yeni.Width - sabit.X, Y + yeni.Y + ry * yeni.Height - sabit.Y);
    }

    private void Yerles(bool konumuKoru = false)
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        int ilk = konumuKoru && Y > Aralik ? SayfaNo(Y) : -1;
        double uzaklik = ilk >= 0 && carpanlar[ilk] > 0 ? (Y - ustler[ilk]) / carpanlar[ilk] : 0;
        en = 0;
        boy = Aralik;
        for (int i = 0; i < Adet; i++)
        {
            var b = boyutlar[i];
            double carpan = sabitOlcek * 96 / 72;
            if (Kip != Sigdirma.Sabit) carpan = (ActualWidth - 2 * Aralik) / b.Width;
            if (Kip == Sigdirma.Sayfa) carpan = Math.Min(carpan, (ActualHeight - 2 * Aralik) / b.Height);
            carpanlar[i] = Math.Clamp(carpan, 0.1 * 96 / 72, 8d * 96 / 72);
            en = Math.Max(en, b.Width * carpanlar[i] + 2 * Aralik);
            ustler[i] = boy;
            boy += b.Height * carpanlar[i] + Aralik;
        }
        Kaydir(X, ilk >= 0 ? ustler[ilk] + uzaklik * carpanlar[ilk] : Y);
    }
    private int SayfaNo(double konum)
    {
        if (Adet == 0) return -1;
        int i = Array.BinarySearch(ustler, konum);
        return i >= 0 ? i : Math.Clamp(~i - 1, 0, Adet - 1);
    }

    private Rect Cerceve(int i)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double w = boyutlar[i].Width * carpanlar[i], h = boyutlar[i].Height * carpanlar[i];
        double sol = (Math.Max(en, ActualWidth) - w) / 2 - X;
        return new(Math.Round(sol * dpi.DpiScaleX) / dpi.DpiScaleX, Math.Round((ustler[i] - Y) * dpi.DpiScaleY) / dpi.DpiScaleY,
            Math.Max(1, Math.Round(w * dpi.DpiScaleX)) / dpi.DpiScaleX, Math.Max(1, Math.Round(h * dpi.DpiScaleY)) / dpi.DpiScaleY);
    }

    public void Git(int i) { if (i >= 0 && i < Adet) Kaydir(X, ustler[i] - Aralik); }

    public void Kaydir(double x, double y)
    {
        X = Math.Clamp(x, 0, EnFazlaX);
        Y = Math.Clamp(y, 0, EnFazlaY);
        IstenenleriBul();
        Degisti?.Invoke();
        InvalidateVisual();
        if (!cizimPlanli && !ciziyor && istenen.Count > 0)
        {
            cizimPlanli = true;
            Dispatcher.InvokeAsync(() => { cizimPlanli = false; CizimleriYurut(); },
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    protected override void OnDpiChanged(DpiScale eski, DpiScale yeni)
    {
        base.OnDpiChanged(eski, yeni);
        Kaydir(X, Y);
    }

    private void IstenenleriBul()
    {
        var liste = new List<Parca>();
        long toplam = 0;
        if (Adet > 0 && ActualHeight > 0 && ActualWidth > 0)
        {
            int ilk = SayfaNo(Y), son = SayfaNo(Y + ActualHeight);
            var dpi = VisualTreeHelper.GetDpi(this);
            var ekran = new Rect(0, 0, ActualWidth, ActualHeight);
            var tampon = new Rect(0, -ActualHeight, ActualWidth, 3 * ActualHeight);
            // Önce görünür sayfalar, sonra iki uçtaki birer komşu.
            int gorunenAdet = son - ilk + 1;
            var sayfalar = Enumerable.Range(ilk, gorunenAdet);
            if (gorunenAdet < 10)
                sayfalar = sayfalar.Concat(new[] { ilk - 1, son + 1 }.Where(j => j >= 0 && j < Adet).Take(10 - gorunenAdet));
            var onYukleme = new List<Parca>();
            foreach (int i in sayfalar.Concat(Enumerable.Range(SayfaNo(Y - ActualHeight), SayfaNo(Y + 2 * ActualHeight) - SayfaNo(Y - ActualHeight) + 1)).Distinct())
            {
                if (bozukSayfalar.Contains(i) || belge!.BoyutBozuk(i)) continue;
                if (ilkBekliyor && (i < ilk || i > son)) continue;
                var r = Cerceve(i);
                int w = Math.Max(1, (int)Math.Round(r.Width * dpi.DpiScaleX));
                int h = Math.Max(1, (int)Math.Round(r.Height * dpi.DpiScaleY));
                void Ekle(Int32Rect alan)
                {
                    long maliyet = 4L * alan.Width * alan.Height;
                    var p = new Parca(i, w, h, alan);
                    var yer = new Rect(r.X + alan.X * r.Width / w, r.Y + alan.Y * r.Height / h,
                        alan.Width * r.Width / w, alan.Height * r.Height / h);
                    if (!ekran.IntersectsWith(yer)) { onYukleme.Add(p); return; }
                    if (toplam + maliyet > BellekSiniri) return;
                    liste.Add(p);
                    toplam += maliyet;
                }
                if ((long)w * h <= 8_000_000)
                {
                    if (i >= ilk - 1 && i <= son + 1) Ekle(new(0, 0, w, h));
                }
                else
                {
                    var kesit = Rect.Intersect(r, tampon);
                    if (kesit.IsEmpty || kesit.Width <= 0 || kesit.Height <= 0) continue;
                    // Dikey kitap sayfasında bir ekranlık yatay şerit aynı resmi tekrar çözmez.
                    int karoEn = w <= 2400 ? w : Karo;
                    int karoBoy = w <= 2400 ? Math.Clamp((int)Math.Ceiling(ActualHeight * dpi.DpiScaleY / 128) * 128, Karo, 1600) : Karo;
                    int sol = (int)((kesit.Left - r.Left) * w / r.Width) / karoEn * karoEn;
                    int ust = (int)((kesit.Top - r.Top) * h / r.Height) / karoBoy * karoBoy;
                    for (int py = ust; py < h && py < (kesit.Bottom - r.Top) * h / r.Height; py += karoBoy)
                        for (int px = sol; px < w && px < (kesit.Right - r.Left) * w / r.Width; px += karoEn)
                            Ekle(new(px, py, Math.Min(karoEn, w - px), Math.Min(karoBoy, h - py)));
                }
            }
            foreach (var p in onYukleme)
            {
                if (toplam + Bayt(p) > BellekSiniri) continue;
                liste.Add(p);
                toplam += Bayt(p);
            }
        }
        istenen = liste;
        foreach (var eski in resimler.Keys.Except(liste).ToArray())
        {
            // Ölçek değişince görünür sayfanın eski görüntüsü keskin parçalar gelene kadar kalır.
            if (!liste.Any(p => p.Sayfa == eski.Sayfa && (p.Genislik != eski.Genislik || p.Yukseklik != eski.Yukseklik)
                && !resimler.ContainsKey(p))) resimler.Remove(eski);
        }
    }

    private static long Bayt(Parca p) => 4L * p.Alan.Width * p.Alan.Height;

    private async void CizimleriYurut()
    {
        if (ciziyor) return;
        ciziyor = true;
        try
        {
            while (belge is { } kaynak)
            {
                var parca = istenen.FirstOrDefault(p => !resimler.ContainsKey(p));
                if (parca.Genislik == 0) break;
                try
                {
                    long gerekli = resimler.Keys.Sum(Bayt) + Bayt(parca);
                    foreach (var eski in resimler.Keys.Except(istenen).ToArray())
                    {
                        if (gerekli <= BellekSiniri) break;
                        resimler.Remove(eski);
                        gerekli -= Bayt(eski);
                    }
                    using var piksel = await kaynak.Ciz(parca, cizim.Token);
                    if (belge == kaynak && istenen.Contains(parca))
                    {
                        resimler[parca] = piksel.Resim();
                        if (istenen.Where(p => p.Sayfa == parca.Sayfa).All(resimler.ContainsKey))
                            foreach (var eski in resimler.Keys.Where(p => p.Sayfa == parca.Sayfa && !istenen.Contains(p)).ToArray())
                                resimler.Remove(eski);
                    }
                    InvalidateVisual();
                }
                catch (OperationCanceledException) { }
                catch (BelgeYenilemeHatasi ex) { if (belge == kaynak) Hata?.Invoke(ex.Message); }
                catch (Exception)
                {
                    if (belge == kaynak)
                    {
                        bozukSayfalar.Add(parca.Sayfa);
                        IstenenleriBul();
                        InvalidateVisual();
                    }
                }
            }
        }
        finally { ciziyor = false; }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (Adet == 0) return;
        int ilk = SayfaNo(Y), son = SayfaNo(Y + ActualHeight);
        for (int i = ilk; i <= son; i++)
        {
            var r = Cerceve(i);
            if (bozukSayfalar.Contains(i) || belge!.BoyutBozuk(i))
            {
                dc.DrawRectangle(Brushes.LightGray, null, r);
                var yazi = new FormattedText("Bu sayfa görüntülenemedi", System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.DimGray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(yazi, new Point(r.X + (r.Width - yazi.Width) / 2, r.Y + (r.Height - yazi.Height) / 2));
                continue;
            }
            dc.DrawRectangle(Brushes.White, null, r);
            foreach (var (p, bmp) in resimler.OrderBy(kv => istenen.Contains(kv.Key)))
            {
                if (p.Sayfa != i) continue;
                var a = p.Alan;
                dc.DrawImage(bmp, new Rect(r.X + a.X * r.Width / p.Genislik, r.Y + a.Y * r.Height / p.Yukseklik,
                    a.Width * r.Width / p.Genislik, a.Height * r.Height / p.Yukseklik));
            }
            void Vurgu(Rect[] kutular, Brush renk)
            {
                foreach (var k in kutular)
                    dc.DrawRectangle(renk, null, new Rect(r.X + k.X * r.Width, r.Y + k.Y * r.Height, k.Width * r.Width, k.Height * r.Height));
            }
            if (sonuclar.TryGetValue(i, out var bulunan))
                foreach (var b in bulunan) if (b != etkin) Vurgu(b.Kutular, Sari);
            if (etkin?.Sayfa == i) Vurgu(etkin.Kutular, Turuncu);
            if (secim?.Sayfa == i) Vurgu(secim.Kutular, Mavi);
        }
        if (ilkBekliyor && (bozukSayfalar.Contains(ilk) || belge!.BoyutBozuk(ilk) || resimler.Keys.Any(k => k.Sayfa == ilk) && istenen.Where(k => k.Sayfa == ilk).All(resimler.ContainsKey)))
        {
            ilkBekliyor = false;
            var kaynak = belge;
            Dispatcher.InvokeAsync(() => { if (belge == kaynak) { IlkSayfa?.Invoke(); Kaydir(X, Y); } }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
    }

    public void Bulgular(IEnumerable<Bulgu> bulunan)
    {
        sonuclar.Clear();
        foreach (var g in bulunan.GroupBy(b => b.Sayfa)) sonuclar[g.Key] = g.ToList();
        etkin = null;
        InvalidateVisual();
    }

    public void BulgulariEkle(List<Bulgu> sayfa)
    {
        sonuclar[sayfa[0].Sayfa] = sayfa;
        InvalidateVisual();
    }

    public void Goster(Bulgu b)
    {
        etkin = b;
        if (b.Kutular.Length == 0) Git(b.Sayfa);
        else
        {
            var r = Cerceve(b.Sayfa);
            var k = b.Kutular[0];
            double sol = r.X + k.X * r.Width, ust = r.Y + k.Y * r.Height;
            double sag = sol + k.Width * r.Width, alt = ust + k.Height * r.Height;
            Kaydir(sol < 0 || sag > ActualWidth ? X + sol - 20 : X,
                ust < 0 || alt > ActualHeight ? Y + ust - ActualHeight / 3 : Y);
        }
        InvalidateVisual();
    }

    private int hareket, secimSurumu, ilkHarf = -1, basSayfa = -1;
    private bool fareIsi;
    private Point sonNokta;
    private void SecimiSil()
    {
        secimSurumu++;
        ilkHarf = basSayfa = -1;
        secim = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Cursor = Cursors.Arrow;
        InvalidateVisual();
    }

    private (int i, Point oran) Konum(Point p)
    {
        int i = SayfaNo(Y + p.Y);
        if (i < 0) return (-1, default);
        var r = Cerceve(i);
        return r.Contains(p) ? (i, new((p.X - r.X) / r.Width, (p.Y - r.Y) / r.Height)) : (-1, default);
    }

    protected override async void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        SecimiSil();
        var kaynak = belge;
        sonNokta = e.GetPosition(this);
        var (i, oran) = Konum(sonNokta);
        if (kaynak == null || i < 0) return;
        int surum = secimSurumu;
        bool cift = e.ClickCount == 2;
        CaptureMouse();
        try
        {
            int k = await kaynak.Harf(i, oran, 2 / carpanlar[i]);
            if (surum != secimSurumu || k < 0) return;
            // Çift tıklama kelimeyi seçer; fare o arada bırakılmış olabilir.
            // Sürükleme seçimi ise yalnız fare hâlâ basılı ve yakalanmışsa başlar.
            if (!cift && (!IsMouseCaptured || Mouse.LeftButton != MouseButtonState.Pressed)) return;
            if (cift)
            {
                var s = await kaynak.Sec(i, k, k, true);
                if (surum == secimSurumu) secim = s;
            }
            else
            {
                ilkHarf = k;
                basSayfa = i;
                HareketiIsle();
            }
            InvalidateVisual();
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (belge == kaynak) SecimiSil(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.LeftButton == MouseButtonState.Released && !IsMouseCaptured) ilkHarf = -1;
        sonNokta = e.GetPosition(this);
        HareketiIsle();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        sonNokta = e.GetPosition(this);
        if (IsMouseCaptured) ReleaseMouseCapture();
        HareketiIsle();
    }

    private async void HareketiIsle()
    {
        hareket++;
        if (fareIsi) return;
        fareIsi = true;
        try
        {
            int v;
            do
            {
                v = hareket;
                int s = secimSurumu;
                var kaynak = belge;
                var (i, oran) = Konum(sonNokta);
                bool surukleme = ilkHarf >= 0 && basSayfa >= 0;
                if (surukleme)
                {
                    i = basSayfa;
                    var r = Cerceve(i);
                    oran = new Point(Math.Clamp((sonNokta.X - r.X) / r.Width, 0, 1),
                        Math.Clamp((sonNokta.Y - r.Y) / r.Height, 0, 1));
                }
                if (kaynak == null || i < 0) { Cursor = Cursors.Arrow; continue; }
                int k = await kaynak.Harf(i, oran, (surukleme ? 12 : 2) / carpanlar[i], surukleme);
                if (v != hareket || s != secimSurumu) continue;
                Cursor = k >= 0 ? Cursors.IBeam : Cursors.Arrow;
                if (ilkHarf >= 0 && i == basSayfa && k >= 0)
                {
                    var sonuc = k == ilkHarf ? null : await kaynak.Sec(i, ilkHarf, k);
                    if (s == secimSurumu && v == hareket) { secim = sonuc; InvalidateVisual(); }
                }
            } while (v != hareket);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { Cursor = Cursors.Arrow; }
        finally { fareIsi = false; }
    }

    public async Task TumunuSec()
    {
        SecimiSil();
        int s = secimSurumu;
        if (belge == null || Orta < 0) return;
        var sonuc = await belge.Sec(Orta, 0, 0, tumu: true);
        if (s == secimSurumu) { secim = sonuc; InvalidateVisual(); }
    }

    public void Kopyala()
    {
        if (!string.IsNullOrEmpty(secim?.Yazi)) Clipboard.SetDataObject(secim.Yazi, true);
    }
}
