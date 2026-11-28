# AcePDF planı

Ali'nin kendi PDF okuyucusu. Bu dosya, planı hazırlayan oturumdan (2026-11-28, kasa oturumu `20fa9531`) yapım oturumuna devir notudur. Adım 1 (motor denemesi) ve adım 2 (görünüş ve simge seçimi) bitti; adım 3'te (ilk sürüm) kod yazıldı ve denetlendi, Ali'nin elle denemesi bekleniyor. Sonra adım 4 (kurulum) ve 5 (Windows'a tanıtma).

## Ali ne istiyor (kendi sözleriyle, 2026-11-28)

- Çok basit, sade ve şık bir PDF **görüntüleyici**. Düzenleme, vurgulama, not alma şimdilik yok.
- "Garip şeylere bağlı olmayan", düz açıp PDF incelenen bir uygulama.
- Sağda solda çıkan paneller olmasın. Üst ve alt çubuk kalın olmasın, yer kaplamasın.
- PDF içinde **kelime arama (Ctrl+F) ve yazı seçip kopyalama olsun** (Ali, 17:30).
- Varsayılan PDF açıcısı olsun ve PDF dosyalarının simgesi AcePDF'in simgesi olsun.
- Ali kod yazmıyor: açıklamalar sade Türkçe, kararlar ona sorularak.

## Karar verilenler

- **Ad:** AcePDF. Kod: `C:\Repos\acepdf`.
- **Motor:** PDFium (Chrome'un PDF motoru), .NET 9 masaüstü penceresi içinde. Gerekçe: arama ve kopyalama lazım, Windows'un kendi çizicisinde (`Windows.Data.Pdf`) bunlar yok; WebView2 + PDF.js her çift tıklamada tarayıcı motoru başlattığı için yavaş ve bellek yiyor (bu bilgisayarda 2026-11-28'de bellek bir kez yetmedi).
- Sekme yok. **İkinci PDF yeni pencerede açılır** (Ali, 2026-11-28 akşam). İlk sürümde her pencere kendi süreci (basit, biri çökerse öteki etkilenmez); bellek sorun olursa tek sürece çevrilir.
- **Pencere: B taslağı** (Ali, 2026-11-28 akşam): ayrı çubuk yok, düğmeler pencerenin kendi üst satırına (başlık çubuğuna) gömülü, koyu renk. Ali "C de olabilir" dedi (okurken hiçbir şey yok, fare yukarı gidince çubuk çıkar); yedek seçenek.
- **Simge:** "bildiğimiz PDF simgesi" gibi olacak (kırmızı sayfa), dikkatli bakınca görülen küçük, AcePDF'e özel bir ayrıntıyla (Ali, 2026-11-28 akşam). **Seçilen biçim (Ali, 2026-11-28 akşam, iki tur denemeden "B"):** kırmızı sayfa (`#E5252A`), beyaz kalın "PDF", koyu kırmızı kıvrık köşe (`#B81B20`) ve köşenin içinde küçük beyaz büyük A; A'nın sol bacağı köşenin dik kenarına, sağ bacağı hipotenüse, çizgisi alt kenara paralel (fikir Ali'nin). Maça fikri ve Adobe'nin kıvrımlı işareti elendi (ikincisi Adobe'nin markası). Dosyalar `simge/` içinde, `simge/simge_uret.py` ile üretilir (`AcePDF.ico` 16-256 piksel, `.png`, `.svg`). `taslak/` içindeki üç Astra önerisi seçilmedi.
- **GitHub reposu** açılacak (Ali, 2026-11-28 akşam). Commit ve push yine Ali "commit at" deyince.

## Adım 1 sonucu: motor denemesi (2026-11-28, yapım oturumu)

**Karar: PDFium yeterli, yedek yola (WebView2 + PDF.js) gerek yok.** Deneme kodu `deneme/` klasöründe (WPF penceresi, yayınlanmış framework-dependent exe ile ölçüldü).

- **Paket:** `bblanchon.PDFium.Win32` 160.0.8179 (NuGet canlı akışından doğrulandı; yalnız `pdfium.dll`, 7,7 MB). C# tanımlarını kendimiz yazıyoruz (`deneme/Pdfium.cs`), böylece arama ve yazı işlevlerinin hepsi elimizde ve araya başka bir paket girmiyor. `PDFtoImage` yalnız resim çizdiği için elendi.
- **Ölçüt (ölçmeden önce yazıldı):** çift tıklamadan ilk sayfanın görünmesine 1 saniyenin altı iyi, 2 saniyenin üstü kötü; ilk sayfadan sonra bellek 200 MB altı iyi, 500 MB üstü kötü.
- **Ölçüm, 84 sayfalık gerçek slayt** (`Downloads\Documents\MİKROBİYOLOJİYE GİRİŞ.pdf`, 3,9 MB): ilk sayfa süreç başlangıcından 0,4 sn sonra ekranda; sayfa başına çizim ortanca 8 ms; bellek ilk sayfadan sonra 168 MB (özel 126 MB), 84 sayfanın hepsi çizildikten sonra 191 MB.
- **466 sayfalık rehber** (21,7 MB): ilk sayfa 0,6 sn; hepsi çizilince bellek 311 MB'a çıktı. Asıl uygulamada bellekte tutulan sayfa sayısı sınırlanmalı.
- **G: diski** (100 sayfalık taranmış PDF, 34,5 MB): ilk açılışta 3,5 sn (2,7 sn'si Google Drive'ın dosyayı indirmesi), sonraki açılışlarda yerel kopyayla aynı, 0,4 sn. Gecikme motordan değil Drive'dan.
- **Türkçe yol:** `C:\Users\ALİ ÇEVİK\...` altından sorunsuz açılıyor (dosyayı C# açıp PDFium'a parça parça veriyor; büyük dosya belleğe alınmıyor).
- **Arama için önemli bulgu:** PDFium'un kendi araması Türkçe büyük-küçük harfi eşlemiyor ("giriş" 4 sonuç, "GİRİŞ" 0 sonuç; "öğrenci" 142, "ÖĞRENCİ" 1). Bu yüzden Ctrl+F için PDFium'un aramasını kullanma: sayfa yazısını `FPDFText_GetText` ile al, eşleştirmeyi C# tarafında Türkçe kurallarıyla yap (i/İ ve ı/I), bulunan harf sırasından `FPDFText_CountRects`/`GetRect` ile kutuları çıkar. Kutular denemede doğru geldi. 466 sayfanın yazısını çıkarmak yaklaşık 2 sn sürüyor, arka planda yapılmalı.
- **Açık kalan:** pencere çatısı olarak WPF denendi ve ölçütü geçti; WinForms ölçülmedi. Bellek tabanının büyük kısmı (yaklaşık 100 MB) WPF'in kendisi.

## Adım 3 durumu: ilk sürüm (2026-11-28 akşam)

İlk sürüm yazıldı, `src/AcePdf` (uygulama) ve `src/AcePdf.Testler` (11 test), çözüm `AcePDF.sln`. Çalışan program: `src\AcePdf\bin\yayin\AcePDF.exe` (henüz kurulmadı, simge bağlanmadı).

- **Kim yaptı:** yazım GPT Astra (Codex); denetim Opus (çökme ya da bellek bozulması bulmadı, 20 davranış/dayanıklılık bulgusu çıkardı); düzeltmeleri Astra başlattı, kullanım sınırına takılınca Opus tamamladı. Düzeltmelerden sonra ikinci bir bağımsız denetim yapılmadı.
- **Doğrulanan (şef oturumu kendisi çalıştırdı):** derleme 0 hata, 11/11 test; `--kendini-sina` ile rehber (466 sayfa) 0,49 sn'de ilk sayfa ve "ÖĞRENCİ" için 366 sonuç; slayt (84 sayfa) 0,54 sn ve "GİRİŞ" için 4 sonuç (PDFium'un kendi aramasıyla 0'dı); G: diskindeki taranmış PDF 0,51 sn; sınama modu `ayarlar.json` dosyasına dokunmuyor.
- **Elle denenmesi gerekenler (Ali):** tekerlekle kaydırma ve Ctrl+tekerlek yakınlaştırma hissi, fareyle sürükleyerek yazı seçme ve kopyalama, sürükle-bırakla açma, pencereyi kenara yaslama, F11 tam ekrana giriş-çıkışta görüntü sıçraması, görev çubuğu otomatik gizliyse açılıp açılmadığı. Bozuk sayfalı PDF davranışı yalnız kodda doğrulandı.
- **Açık sorun, bellek:** dikey A4 belgede (rehber) genişliğe sığdır kipinde baştan sona hızlı kaydırınca bellek 430-620 MB arasında geziyor (büyümüyor ama yüksek). Çizilmiş sayfa önbelleği en çok 76 MB; kalanı büyük olasılıkla PDFium'un kendi önbelleği ve WPF'nin çizim kopyaları. Slaytlarda 200 MB dolayında. İncelenecek.
- **Şefin Ali'ye sormadan verdiği iki küçük karar:** arama görünen sayfadan başlar (belgenin başından değil); tekerlek çentiği 120 mantıksal piksel.
- **Sınama modu:** `AcePDF.exe --kendini-sina "<pdf>" "<json>" [--ara "<kelime>"] [--ekran-goruntusu "<png>"]`.

## Adım 4-5 durumu: kurulum ve Windows'a tanıtma (2026-11-28 gece)

- **Kuruldu:** `kur.ps1` programı derleyip `%LOCALAPPDATA%\Programs\AcePDF` klasörüne koyar, simgeyi exe'ye ve PDF dosya türüne bağlar, `HKCU` altına ProgId `AcePDF.pdf`, `.pdf\OpenWithProgids`, `Applications\AcePDF.exe`, `Software\AcePDF\Capabilities` ve `RegisteredApplications` kayıtlarını yazar, Başlat menüsüne kısayol ekler. Yeniden kurmak için aynı betik çalıştırılır (AcePDF pencereleri kapalıyken).
- **Doğrulanan:** kayıtlar okundu, kurulu exe sınama modunda slaytı açtı ve "giriş" için 4 sonuç buldu, exe simgesi gömülü.
- **Ali'nin yapacağı tek şey:** bir PDF'e sağ tık > Birlikte aç > Başka bir uygulama seç > AcePDF > Her zaman. (Kurulum anında Windows'taki kayıtlı seçim hâlâ kaldırılmış `SumatraPDF.pdf` idi.)
- **Kaldırma:** `kaldir.ps1` hepsini geri alır (ayar klasörü dahil; `-AyarlariTut` ile ayar kalır). Sözdizimi denetlendi ama **çalıştırılarak denenmedi**.
- Betikler UTF-8 BOM'lu kalmalı; Windows PowerShell 5.1 BOM'suz dosyada Türkçe harfleri bozar.

## Bilgisayarda hazır olanlar (2026-11-28 ölçüldü)

- .NET SDK 9.0.303, WindowsDesktop çalışma zamanı 9.0.7 (framework-dependent yayın yeter, uygulama birkaç MB kalır).
- Node 26.13.1, WebView2 158 (yedek yol için). Rust ve Visual Studio yok.
- Ekran 1536x864 (ölçekli); çubukların ince olması bu yüzden önemli.

## Adımlar

1. **Motor denemesi.** PDFium için güncel ve bakımı süren .NET paketini güncel kaynaklardan doğrula (ezbere paket adı yazma). Gerçek bir 70 sayfalık slayt PDF'inde ilk sayfanın görünme süresini ve belleği ölç. Kötüyse yedek yol WebView2 + PDF.js; o zaman tek ve sabit bir kullanıcı veri klasörü kullan (başıboş Edge profilleri bu bilgisayarda Temp'i 17 GB doldurmuştu).
2. **Görünüş.** Ali'ye iki üç pencere taslağı ve birkaç simge önerisi göster, o seçsin. Hepsinde yanlar boş; fark üst çubukta (ince çubuk ya da fare yukarı gidince beliren çubuk). Simge için Ali henüz fikir söylemedi.
3. **İlk sürüm.** Yalnız: kaydırma, yakınlaştırma (Ctrl+tekerlek, sayfaya/genişliğe sığdır), sayfa numarası ve sayfaya gitme, Ctrl+F arama, yazı seçip kopyalama, tam ekran, pencere boyutunu hatırlama.
4. **Kurulum.** Çalışan program `C:\Repos\acepdf` içinden değil, sabit bir klasörden (`%LOCALAPPDATA%\Programs\AcePDF`) çalışır; kayıt defteri oraya bakar. Böylece yeniden derlerken açık PDF'ler bozulmaz.
5. **Windows'a tanıtma.** `HKCU\Software\Classes` altında ProgId (`shell\open\command` = `"exe" "%1"`), `DefaultIcon` (çok boyutlu `.ico`), `.pdf\OpenWithProgids`, `RegisteredApplications` ve Capabilities. "Her zaman bununla aç" seçimini Ali kendisi bir kez yapar; Windows bunu programa bırakmıyor. Hepsini geri alan bir kaldırma betiği yaz ("hiç kurulmamış gibi").
6. **Sınama.** `G:` diskindeki (Google Drive akışı) bir slayt; Türkçe karakterli ve boşluklu yol (kullanıcı klasörü `C:\Users\ALİ ÇEVİK`); büyük taranmış bir kitap; pencere boyutunu hatırlama; klavye ve tekerlekle yakınlaştırma.

## Kurallar

- Ali "commit at" demeden commit ve push yok ("commit at" push'u da kapsar).
- Kod burada, kararlar ve notlar kasada: `C:\acevikos\projects\acepdf\AcePDF.md`. Önemli karar ve durum değişince o notu güncelle.
- Çok adımlı kod işi başlamadan önce kasadaki `orkestra` skill'ine bak.
- SumatraPDF aynı gün Ali'nin kararıyla kaldırıldı; şu an PDF'leri Edge açıyor.
