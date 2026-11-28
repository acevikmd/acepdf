"""AcePDF simgesini üretir: AcePDF.ico (çok boyutlu), AcePDF.png (1024) ve AcePDF.svg.

Ali'nin 2026-11-28 seçimi ("B" denemesi): kırmızı PDF sayfası, koyu kıvrık köşe,
köşenin içinde kenarlara paralel küçük beyaz A (sol bacak dik kenara, sağ bacak
hipotenüse, çizgi alt kenara paralel).

Çalıştırma:  py -3 simge\\simge_uret.py
"""
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFont

BURASI = Path(__file__).parent

# Ölçüler 512x512'lik tuvale göredir.
SAYFA = "#E5252A"
KOSE = "#B81B20"
BEYAZ = "#FFFFFF"
SOL, SAG, UST, ALT, YUVAR = 64, 448, 0, 512, 56
KIVRIM = 144                      # kıvrık köşenin kenar uzunluğu
AX, AY, AH, AW = 322, 46, 80, 14  # A'nın tepe noktası, boyu, çizgi kalınlığı
YAZI_BOYU, YAZI_Y = 150, 388
YAZI_TIPI = r"C:\Windows\Fonts\arialbd.ttf"


def ciz(boyut: int) -> Image.Image:
    kat = max(4, 2048 // boyut) if boyut < 512 else 4
    n = boyut * kat
    o = n / 512.0

    def p(noktalar):
        return [(x * o, y * o) for x, y in noktalar]

    def maske(noktalar):
        m = Image.new("L", (n, n), 0)
        ImageDraw.Draw(m).polygon(p(noktalar), fill=255)
        return m

    # Sayfa: yuvarlak köşeli dikdörtgen, sağ üst köşesi kesik.
    sayfa = Image.new("L", (n, n), 0)
    ImageDraw.Draw(sayfa).rounded_rectangle(
        [SOL * o, UST * o, SAG * o - 1, ALT * o - 1], radius=YUVAR * o, fill=255)
    kx = SAG - KIVRIM
    ImageDraw.Draw(sayfa).polygon(p([(kx, -5), (SAG + 5, -5), (SAG + 5, KIVRIM)]), fill=0)
    ImageDraw.Draw(sayfa).polygon(p([(kx, UST), (SAG, UST), (SAG, KIVRIM)]), fill=0)

    resim = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    resim.paste(Image.new("RGBA", (n, n), SAYFA), (0, 0), sayfa)
    resim.paste(Image.new("RGBA", (n, n), KOSE), (0, 0),
                maske([(kx, UST), (SAG, KIVRIM), (kx, KIVRIM)]))

    # A harfi: dik sol bacak + 45 derecelik sağ bacak + yatay çizgi, sivri tepe.
    y = AW / 2
    k = AW / (2 * 2 ** 0.5)
    taban = AY + AH
    govde = Image.new("L", (n, n), 0)
    c = ImageDraw.Draw(govde)
    c.polygon(p([(AX - y, AY - 100), (AX + y, AY - 100), (AX + y, taban), (AX - y, taban)]), fill=255)
    u = AH + 60
    c.polygon(p([(AX - 60 + k, AY - 60 - k), (AX + u + k, AY + u - k),
                 (AX + u - k, AY + u + k), (AX - 60 - k, AY - 60 + k)]), fill=255)
    # Dış hatların ötesini kırp: çaprazın dış kenarının üstü, tabanın altı.
    ic = maske([(AX - y, AY - y - 2 * k), (AX - y, taban), (AX + 400, taban),
                (AX + 400, AY + 400 - 2 * k)])
    govde = ImageChops.multiply(govde, ic)
    cy = AY + AH * 0.62
    ImageDraw.Draw(govde).polygon(
        p([(AX, cy - y), (AX + (cy - AY), cy - y), (AX + (cy - AY), cy + y), (AX, cy + y)]), fill=255)
    resim.paste(Image.new("RGBA", (n, n), BEYAZ), (0, 0), govde)

    # "PDF" yazısı.
    yazi = ImageFont.truetype(YAZI_TIPI, round(YAZI_BOYU * o))
    ImageDraw.Draw(resim).text((256 * o, YAZI_Y * o), "PDF", font=yazi, fill=BEYAZ, anchor="ms")

    return resim.resize((boyut, boyut), Image.LANCZOS)


SVG = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512">
  <defs><clipPath id="a"><rect width="512" height="{AY + AH}"/></clipPath></defs>
  <path d="M120 0H304L448 144V456a56 56 0 0 1-56 56H120a56 56 0 0 1-56-56V56a56 56 0 0 1 56-56z" fill="{SAYFA}"/>
  <path d="M304 0L448 144H304z" fill="{KOSE}"/>
  <g clip-path="url(#a)" fill="none" stroke="{BEYAZ}" stroke-width="{AW}" stroke-miterlimit="4">
    <path d="M{AX} {AY + AH + 20}V{AY}L{AX + AH + 20} {AY + AH + 20}"/>
    <path d="M{AX} {AY + AH * 0.62}H{AX + AH * 0.62}"/>
  </g>
  <text x="256" y="{YAZI_Y}" text-anchor="middle" font-size="{YAZI_BOYU}" font-weight="700" fill="{BEYAZ}" font-family="Arial, Helvetica, sans-serif">PDF</text>
</svg>
"""

if __name__ == "__main__":
    boyutlar = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    resimler = [ciz(b) for b in boyutlar]
    resimler[-1].save(BURASI / "AcePDF.ico", format="ICO",
                      sizes=[(b, b) for b in boyutlar], append_images=resimler[:-1])
    ciz(1024).save(BURASI / "AcePDF.png")
    (BURASI / "AcePDF.svg").write_text(SVG, encoding="utf-8", newline="\n")
    # Küçük boyların nasıl göründüğünü tek bakışta görmek için önizleme.
    onizleme = Image.new("RGBA", (760, 300), "#F3F3F3")
    x = 20
    for b in (256, 128, 64, 48, 32, 24, 16):
        r = ciz(b)
        onizleme.paste(r, (x, 280 - b), r)
        x += b + 24
    onizleme.save(BURASI / "onizleme.png")
    print("tamam:", ", ".join(str(b) for b in boyutlar))
