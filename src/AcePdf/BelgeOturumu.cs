using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static AcePdf.Pdfium;

namespace AcePdf;

internal sealed class BelgeYenilemeHatasi(Exception neden) : IOException("Bu belge yeniden açılamadı.", neden);

internal record Bulgu(int Sayfa, Rect[] Kutular);
internal record Secim(int Sayfa, int Bas, int Son, string Yazi, Rect[] Kutular);
internal readonly record struct Parca(int Sayfa, int Genislik, int Yukseklik, Int32Rect Alan);

// Arka planda doldurulmuş yerel piksel tamponu. Resim() arayüz iş parçacığında çağrılır;
// tampon Dispose ile hemen bırakılır (çöp toplayıcıyı beklemez).
internal sealed unsafe class Pikseller(int genislik, int yukseklik) : IDisposable
{
    public readonly int Genislik = genislik, Yukseklik = yukseklik, Adim = checked(genislik * 4);
    public void* Veri { get; private set; } = System.Runtime.InteropServices.NativeMemory.Alloc((nuint)checked(genislik * 4 * yukseklik));

    public BitmapSource Resim()
    {
        var bmp = BitmapSource.Create(Genislik, Yukseklik, 96, 96, PixelFormats.Bgra32, null,
            (nint)Veri, Adim * Yukseklik, Adim);
        bmp.Freeze();
        return bmp;
    }

    public void Dispose()
    {
        var v = Veri;
        Veri = null;
        if (v != null) System.Runtime.InteropServices.NativeMemory.Free(v);
        GC.SuppressFinalize(this);
    }

    ~Pikseller() { if (Veri != null) System.Runtime.InteropServices.NativeMemory.Free(Veri); }
}

internal sealed class BelgeOturumu
{
    // Belge değişirken eski pencere işleri ve yeni açılış da aynı kilitten geçer.
    private static readonly object Kilit = new();
    private static bool baslatildi;
    private Belge? belge;
    private readonly CancellationTokenSource omur = new();
    private readonly Dictionary<int, SayfaMetni> metinler = new();
    private readonly HashSet<int> yerelSayfalar = new();

    // PDFium kapatılmış sayfaların çözümlenmiş PDF nesnelerini belge üzerinde tutar.
    // Aynı açık akıştan yeni belge tutamacı almak bu belleği de sınırlar.
    private void SayfayiHazirla(int i)
    {
        if (yerelSayfalar.Count >= 80 && !yerelSayfalar.Contains(i))
        {
            FareSayfasiniBirak();
            try { belge!.YenidenAc(); }
            catch (InvalidDataException)
            {
                try { belge!.YenidenAc(); }
                catch (InvalidDataException ex) { throw new BelgeYenilemeHatasi(ex); }
            }
            yerelSayfalar.Clear();
        }
        yerelSayfalar.Add(i);
    }

    private int fareSayfasi = -1;
    private IntPtr fareSayfa, fareYazi;
    private const int Birim = 1_000_000;
    private record SayfaMetni(string Katli, int[]? Harfler);
    private bool[] bozukBoyut = [];
    public bool BoyutBozuk(int i) => Volatile.Read(ref bozukBoyut[i]);
    public int Adet { get; private set; }

    private Task<T> Calis<T>(Func<T> islem, CancellationToken iptal = default) => Task.Run(() =>
    {
        lock (Kilit)
        {
            omur.Token.ThrowIfCancellationRequested();
            iptal.ThrowIfCancellationRequested();
            return islem();
        }
    });

    private int okunan;
    public double BoyutOkumaMs { get; private set; }
    public bool BoyutlarTam => okunan == Adet;

    public Task<Size[]> Ac(string yol) => Calis(() =>
    {
        if (!baslatildi) { FPDF_InitLibrary(); baslatildi = true; }
        belge = new Belge(yol);
        Adet = FPDF_GetPageCount(belge.Doc);
        if (Adet < 1) throw new InvalidDataException("Bu dosya açılamadı: sayfa bulunamadı.");
        bozukBoyut = new bool[Adet];
        var sure = System.Diagnostics.Stopwatch.StartNew();
        var sonuc = new Size[Adet];
        for (; okunan < Adet; okunan++)
        {
            if (okunan > 0 && sure.ElapsedMilliseconds >= 30) break;
            sonuc[okunan] = Boyut(okunan, okunan == 0 ? new Size(595.28, 841.89) : sonuc[okunan - 1]);
        }
        BoyutOkumaMs = sure.Elapsed.TotalMilliseconds;
        Array.Fill(sonuc, sonuc[okunan - 1], okunan, Adet - okunan);
        return sonuc;
    });

    public Task<Size[]> Boyutlar(Size[] once) => Calis(() =>
    {
        var sonuc = (Size[])once.Clone();
        var sure = System.Diagnostics.Stopwatch.StartNew();
        for (int i = okunan; i < Adet; i++)
        {
            omur.Token.ThrowIfCancellationRequested();
            sonuc[i] = Boyut(i, i == 0 ? new Size(595.28, 841.89) : sonuc[i - 1]);
        }
        BoyutOkumaMs += sure.Elapsed.TotalMilliseconds;
        okunan = Adet;
        return sonuc;
    });

    private Size Boyut(int i, Size yedek)
    {
        if (FPDF_GetPageSizeByIndex(belge!.Doc, i, out double w, out double h) == 0 ||
            !double.IsFinite(w + h) || w <= 0 || h <= 0 || Math.Max(w, h) > 1_000_000)
        {
            Volatile.Write(ref bozukBoyut[i], true);
            return yedek;
        }
        return new Size(w, h);
    }

    public Task Kapat()
    {
        omur.Cancel();
        return Task.Run(() => { lock (Kilit) { FareSayfasiniBirak(); belge?.Dispose(); belge = null; metinler.Clear(); } });
    }

    private T Sayfada<T>(int i, Func<IntPtr, T> islem)
    {
        SayfayiHazirla(i);
        var p = FPDF_LoadPage(belge!.Doc, i);
        if (p == 0) throw new InvalidDataException("Bu sayfa okunamadı.");
        try { return islem(p); }
        finally { FPDF_ClosePage(p); }
    }

    private T Yazida<T>(int i, Func<IntPtr, IntPtr, T> islem) => Sayfada(i, p =>
    {
        var t = FPDFText_LoadPage(p);
        if (t == 0) throw new InvalidDataException("Bu sayfanın yazısı okunamadı.");
        try { return islem(p, t); }
        finally { FPDFText_ClosePage(t); }
    });

    // Arka planda yalnız piksel tamponu doldurulur. BitmapSource bir DispatcherObject olduğundan
    // iş havuzu iş parçacığında oluşturulursa orada gizli bir Dispatcher (ve pencere) açtırır;
    // bu yüzden resim arayüz iş parçacığında Resim() ile kurulur.
    public unsafe Task<Pikseller> Ciz(Parca parca, CancellationToken iptal) =>
        Calis(() => Sayfada(parca.Sayfa, p =>
        {
            var a = parca.Alan;
            var tampon = new Pikseller(a.Width, a.Height);
            try
            {
                var hedef = FPDFBitmap_CreateEx(a.Width, a.Height, BitmapBgra, (nint)tampon.Veri, tampon.Adim);
                if (hedef == 0) throw new OutOfMemoryException();
                try
                {
                    if (FPDFBitmap_FillRect(hedef, 0, 0, a.Width, a.Height, 0xffffffff) == 0)
                        throw new InvalidDataException();
                    FPDF_RenderPageBitmap(hedef, p, -a.X, -a.Y, parca.Genislik, parca.Yukseklik, 0, RenderAnnot | RenderLcdText);
                }
                finally { FPDFBitmap_Destroy(hedef); }
                return tampon;
            }
            catch { tampon.Dispose(); throw; }
        }), iptal);

    private SayfaMetni Metin(int i, IntPtr t)
    {
        int n = Math.Max(0, FPDFText_CountChars(t));
        var yazi = new StringBuilder(n);
        List<int>? harfler = null;
        // Her PDFium harfini temsil et. GetText kimi glifleri atlayabilir.
        for (int k = 0; k < n; k++)
        {
            uint kod = FPDFText_GetUnicode(t, k);
            if (kod is > 0xffff and <= 0x10ffff)
            {
                harfler ??= Enumerable.Range(0, k).ToList();
                harfler.Add(k);
                yazi.Append(char.ConvertFromUtf32((int)kod));
            }
            else yazi.Append(kod <= 0xffff ? (char)kod : '\ufffd');
            harfler?.Add(k);
        }
        return metinler[i] = new(AramaEslestirici.Katla(yazi.ToString()), harfler?.ToArray());
    }

    public Task<List<Bulgu>> Ara(int i, string katliSorgu, CancellationToken iptal) => Calis(() =>
    {
        List<Bulgu> Bul(SayfaMetni m, IntPtr p, IntPtr t)
        {
            var sonuc = new List<Bulgu>();
            foreach (int k in AramaEslestirici.KatlanmisMetindeBul(m.Katli, katliSorgu))
            {
                iptal.ThrowIfCancellationRequested();
                int bas = m.Harfler?[k] ?? k;
                int son = m.Harfler?[k + katliSorgu.Length - 1] ?? k + katliSorgu.Length - 1;
                sonuc.Add(new(i, Kutular(p, t, bas, son)));
            }
            return sonuc;
        }
        if (metinler.TryGetValue(i, out var metin) && !metin.Katli.Contains(katliSorgu, StringComparison.Ordinal))
            return [];
        return Yazida(i, (p, t) => Bul(metin ?? Metin(i, t), p, t));
    }, iptal);

    private static Rect[] Kutular(IntPtr p, IntPtr t, int bas, int son)
    {
        var sonuc = new List<Rect>();
        int n = FPDFText_CountRects(t, bas, son - bas + 1);
        for (int j = 0; j < n; j++)
        {
            if (FPDFText_GetRect(t, j, out double l, out double u, out double r, out double a) == 0) continue;
            if (FPDF_PageToDevice(p, 0, 0, Birim, Birim, 0, l, u, out int x, out int y) == 0 ||
                FPDF_PageToDevice(p, 0, 0, Birim, Birim, 0, r, a, out int x2, out int y2) == 0) continue;
            sonuc.Add(new Rect(new Point((double)x / Birim, (double)y / Birim), new Point((double)x2 / Birim, (double)y2 / Birim)));
        }
        return sonuc.ToArray();
    }

    private void FareSayfasiniBirak()
    {
        if (fareYazi != 0) FPDFText_ClosePage(fareYazi);
        if (fareSayfa != 0) FPDF_ClosePage(fareSayfa);
        fareSayfa = fareYazi = 0;
        fareSayfasi = -1;
    }

    private T FareYazisinda<T>(int i, Func<IntPtr, IntPtr, T> islem)
    {
        SayfayiHazirla(i);
        if (fareSayfasi != i)
        {
            FareSayfasiniBirak();
            fareSayfa = FPDF_LoadPage(belge!.Doc, i);
            if (fareSayfa != 0) fareYazi = FPDFText_LoadPage(fareSayfa);
            if (fareYazi == 0) { FareSayfasiniBirak(); throw new InvalidDataException("Bu sayfanın yazısı okunamadı."); }
            fareSayfasi = i;
        }
        return islem(fareSayfa, fareYazi);
    }

    public Task<int> Harf(int i, Point oran, double tolerans, bool enYakin = false) => Calis(() => FareYazisinda(i, (p, t) =>
    {
        if (FPDF_DeviceToPage(p, 0, 0, Birim, Birim, 0, (int)(oran.X * Birim), (int)(oran.Y * Birim), out double x, out double y) == 0) return -1;
        int k = FPDFText_GetCharIndexAtPos(t, x, y, tolerans, tolerans);
        if (k >= 0 || !enYakin) return k;
        double uzaklik = double.PositiveInfinity;
        int n = FPDFText_CountChars(t);
        for (int j = 0; j < n; j++)
        {
            if (FPDFText_GetCharBox(t, j, out var l, out var r, out var b, out var u) == 0 || r <= l || u <= b) continue;
            double dx = x - Math.Clamp(x, l, r), dy = y - Math.Clamp(y, b, u);
            double d = dx * dx + dy * dy;
            if (d < uzaklik) { uzaklik = d; k = j; }
        }
        return k;
    }));

    public Task<Secim?> Sec(int i, int ilk, int son, bool kelime = false, bool tumu = false) =>
        Calis(() => FareYazisinda<Secim?>(i, (p, t) =>
        {
            int n = FPDFText_CountChars(t);
            if (n <= 0) return null;
            int bas = tumu ? 0 : Math.Clamp(Math.Min(ilk, son), 0, n - 1);
            int bit = tumu ? n - 1 : Math.Clamp(Math.Max(ilk, son), 0, n - 1);
            if (kelime)
            {
                bool Sozcuk(int k) => char.IsLetterOrDigit((char)FPDFText_GetUnicode(t, k)) || FPDFText_GetUnicode(t, k) == '_';
                if (Sozcuk(bas))
                {
                    while (bas > 0 && Sozcuk(bas - 1)) bas--;
                    while (bit + 1 < n && Sozcuk(bit + 1)) bit++;
                }
            }
            return new(i, bas, bit, SeciliYazi(t, bas, bit - bas + 1), Kutular(p, t, bas, bit));
        }));

    private static unsafe string SeciliYazi(IntPtr t, int bas, int n)
    {
        var tampon = new char[checked(2 * n + 1)];
        fixed (char* hedef = tampon)
        {
            int yazilan = FPDFText_GetText(t, bas, n, hedef);
            return new string(tampon, 0, Math.Max(0, yazilan - 1));
        }
    }
}
