using System.Diagnostics;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AcePdf.Deneme;

// Kullanım:
//   AcePdfDeneme.exe "dosya.pdf"                         -> ilk sayfayı gösterir, açık kalır
//   AcePdfDeneme.exe "dosya.pdf" --olc sonuc.json [--ara kelime]
//       -> ilk sayfa süresini ve belleği ölçer, tüm sayfaları çizer, yazıyı ve aramayı sınar, kapanır
internal static unsafe class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0) { MessageBox.Show("Bir PDF yolu verin."); return 1; }
        string yol = args[0];
        string? sonucYolu = ArgDegeri(args, "--olc");
        string? aranan = ArgDegeri(args, "--ara");

        var sonuc = new Dictionary<string, object?> { ["dosya"] = yol };
        var surec = Process.GetCurrentProcess();
        DateTime baslangic = surec.StartTime;
        sonuc["mainBaslayanaKadarMs"] = Ms(baslangic);

        Pdfium.FPDF_InitLibrary();
        using var belge = new Pdfium.Belge(yol);
        int sayfaSayisi = Pdfium.FPDF_GetPageCount(belge.Doc);
        sonuc["sayfaSayisi"] = sayfaSayisi;
        sonuc["belgeAcilanaKadarMs"] = Ms(baslangic);

        var resim = new Image { Stretch = Stretch.None, SnapsToDevicePixels = true };
        RenderOptions.SetBitmapScalingMode(resim, BitmapScalingMode.NearestNeighbor);
        var pencere = new Window
        {
            Title = Path.GetFileName(yol) + " - AcePDF deneme",
            Background = new SolidColorBrush(Color.FromRgb(0x2b, 0x2b, 0x2b)),
            WindowState = WindowState.Maximized,
            UseLayoutRounding = true,
            Content = new Grid { Children = { resim } },
        };

        bool cizildi = false;
        pencere.SizeChanged += (_, _) =>
        {
            if (cizildi || pencere.ActualWidth < 200) return;
            cizildi = true;
            var dpi = VisualTreeHelper.GetDpi(pencere);
            var icerik = (FrameworkElement)pencere.Content;
            int alanW = (int)(icerik.ActualWidth * dpi.DpiScaleX);
            int alanH = (int)(icerik.ActualHeight * dpi.DpiScaleY);
            var sw = Stopwatch.StartNew();
            var bmp = SayfaCiz(belge.Doc, 0, alanW, alanH, dpi.PixelsPerInchX);
            sonuc["ilkSayfaCizimMs"] = sw.Elapsed.TotalMilliseconds;
            sonuc["ilkSayfaPiksel"] = $"{bmp.PixelWidth}x{bmp.PixelHeight}";
            sonuc["dpiOlcek"] = dpi.DpiScaleX;
            resim.Source = bmp;
        };

        pencere.ContentRendered += (_, _) =>
        {
            // Ekrana gerçekten basıldıktan sonra ölç.
            pencere.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
            {
                sonuc["ilkSayfaGorunenekadarMs"] = Ms(baslangic);
                Bellek(sonuc, "ilkSayfadan sonra");
                if (sonucYolu is null) return;

                try
                {
                    var dpi = VisualTreeHelper.GetDpi(pencere);
                    var icerik = (FrameworkElement)pencere.Content;
                    int alanW = (int)(icerik.ActualWidth * dpi.DpiScaleX);
                    int alanH = (int)(icerik.ActualHeight * dpi.DpiScaleY);

                    // Tüm sayfaları sırayla çiz (kaydırarak sonuna kadar gitmeye denk).
                    var sureler = new List<double>();
                    for (int i = 0; i < sayfaSayisi; i++)
                    {
                        var sw = Stopwatch.StartNew();
                        resim.Source = SayfaCiz(belge.Doc, i, alanW, alanH, dpi.PixelsPerInchX);
                        sureler.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    sureler.Sort();
                    sonuc["tumSayfalarToplamMs"] = sureler.Sum();
                    sonuc["sayfaCizimOrtancaMs"] = sureler[sureler.Count / 2];
                    sonuc["sayfaCizimEnYavasMs"] = sureler[^1];
                    Bellek(sonuc, "tumSayfalardan sonra");

                    YaziSinamasi(belge.Doc, sayfaSayisi, aranan, sonuc);
                    Bellek(sonuc, "yazidan sonra");
                }
                catch (Exception ex)
                {
                    sonuc["hata"] = ex.ToString();
                }

                File.WriteAllText(sonucYolu, JsonSerializer.Serialize(sonuc, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                }));
                pencere.Close();
            });
        };

        new Application().Run(pencere);
        return 0;
    }

    /// <summary>Sayfayı verilen alana sığacak en büyük boyda, doğrudan ekran pikseline çizer.</summary>
    private static WriteableBitmap SayfaCiz(IntPtr doc, int index, int alanW, int alanH, double dpi)
    {
        Pdfium.FPDF_GetPageSizeByIndex(doc, index, out double sw, out double sh);
        double olcek = Math.Min(alanW / sw, alanH / sh);
        int w = Math.Max(1, (int)(sw * olcek));
        int h = Math.Max(1, (int)(sh * olcek));

        var bmp = new WriteableBitmap(w, h, dpi, dpi, PixelFormats.Bgra32, null);
        IntPtr sayfa = Pdfium.FPDF_LoadPage(doc, index);
        if (sayfa == IntPtr.Zero) throw new InvalidOperationException($"Sayfa {index + 1} yüklenemedi.");
        bmp.Lock();
        try
        {
            IntPtr hedef = Pdfium.FPDFBitmap_CreateEx(w, h, Pdfium.BitmapBgra, bmp.BackBuffer, bmp.BackBufferStride);
            Pdfium.FPDFBitmap_FillRect(hedef, 0, 0, w, h, 0xFFFFFFFF);
            Pdfium.FPDF_RenderPageBitmap(hedef, sayfa, 0, 0, w, h, 0, Pdfium.RenderAnnot | Pdfium.RenderLcdText);
            Pdfium.FPDFBitmap_Destroy(hedef);
            bmp.AddDirtyRect(new Int32Rect(0, 0, w, h));
        }
        finally
        {
            bmp.Unlock();
            Pdfium.FPDF_ClosePage(sayfa);
        }
        return bmp;
    }

    private static void YaziSinamasi(IntPtr doc, int sayfaSayisi, string? aranan, Dictionary<string, object?> sonuc)
    {
        var sw = Stopwatch.StartNew();
        long toplamHarf = 0;
        int yazisizSayfa = 0;
        string ornek = "";
        var aramalar = new Dictionary<string, object?>();
        // Aynı kelimeyi yazıldığı gibi, küçük ve büyük harfle (Türkçe kurallarıyla) ara.
        var tr = new System.Globalization.CultureInfo("tr-TR");
        string[] biçimler = aranan is null ? [] : new[] { aranan, aranan.ToLower(tr), aranan.ToUpper(tr), aranan.ToLowerInvariant(), aranan.ToUpperInvariant() }.Distinct().ToArray();
        var sayac = biçimler.ToDictionary(b => b, _ => 0);
        object? ilkBulgu = null;

        for (int i = 0; i < sayfaSayisi; i++)
        {
            IntPtr sayfa = Pdfium.FPDF_LoadPage(doc, i);
            IntPtr yazi = Pdfium.FPDFText_LoadPage(sayfa);
            int n = Pdfium.FPDFText_CountChars(yazi);
            toplamHarf += Math.Max(0, n);
            if (n <= 0) yazisizSayfa++;

            if (ornek.Length == 0 && n > 20)
            {
                int al = Math.Min(n, 200);
                var tampon = new char[al + 1];
                fixed (char* p = tampon) Pdfium.FPDFText_GetText(yazi, 0, al, p);
                ornek = new string(tampon).TrimEnd('\0').Replace("\r\n", " ⏎ ");
                sonuc["ornekYaziSayfasi"] = i + 1;
            }

            foreach (string b in biçimler)
            {
                IntPtr ara = Pdfium.FPDFText_FindStart(yazi, b, 0 /* büyük-küçük harf ayırmadan */, 0);
                while (Pdfium.FPDFText_FindNext(ara) != 0)
                {
                    sayac[b]++;
                    if (ilkBulgu is null)
                    {
                        int bas = Pdfium.FPDFText_GetSchResultIndex(ara);
                        int adet = Pdfium.FPDFText_GetSchCount(ara);
                        int kutu = Pdfium.FPDFText_CountRects(yazi, bas, adet);
                        var kutular = new List<string>();
                        for (int k = 0; k < kutu; k++)
                        {
                            Pdfium.FPDFText_GetRect(yazi, k, out double l, out double t, out double r, out double a);
                            kutular.Add($"sol {l:0.#}, üst {t:0.#}, sağ {r:0.#}, alt {a:0.#}");
                        }
                        ilkBulgu = new { aranan = b, sayfa = i + 1, harfSirasi = bas, harfAdedi = adet, kutular };
                    }
                }
                Pdfium.FPDFText_FindClose(ara);
            }

            Pdfium.FPDFText_ClosePage(yazi);
            Pdfium.FPDF_ClosePage(sayfa);
        }

        sonuc["yaziToplamHarf"] = toplamHarf;
        sonuc["yazisizSayfa"] = yazisizSayfa;
        sonuc["ornekYazi"] = ornek;
        sonuc["tumBelgedeYaziVeAramaMs"] = sw.Elapsed.TotalMilliseconds;
        foreach (var (b, adet) in sayac) aramalar[b] = adet;
        sonuc["aramaBulguSayilari"] = aramalar;
        sonuc["ilkBulgu"] = ilkBulgu;
    }

    private static void Bellek(Dictionary<string, object?> sonuc, string etiket)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var p = Process.GetCurrentProcess();
        sonuc[$"bellek ({etiket})"] = new
        {
            calismaKumesiMB = Math.Round(p.WorkingSet64 / 1048576.0, 1),
            ozelBellekMB = Math.Round(p.PrivateMemorySize64 / 1048576.0, 1),
        };
    }

    private static double Ms(DateTime baslangic) => Math.Round((DateTime.Now - baslangic).TotalMilliseconds);

    private static string? ArgDegeri(string[] args, string ad)
    {
        int i = Array.IndexOf(args, ad);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
