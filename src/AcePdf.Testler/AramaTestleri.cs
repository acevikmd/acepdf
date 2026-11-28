using Xunit;

namespace AcePdf.Testler;

public class AramaTestleri
{
    [Theory]
    [InlineData("GİRİŞ", "giriş")]
    [InlineData("Giriş", "giriş")]
    [InlineData("GIRIŞ", "giriş")]
    [InlineData("giriş", "giriş")]
    [InlineData("info", " INFO ")]
    [InlineData("ığdır", "IĞDIR")]
    public void EsdegerYazim(string metin, string sorgu) =>
        Assert.Equal(new[] { 0 }, AramaEslestirici.Bul(metin, sorgu));

    [Theory]
    [InlineData("kâr", "kar")]
    [InlineData("bilgi", "")]
    [InlineData("bilgi", "  ")]
    public void Eslesmez(string metin, string sorgu) =>
        Assert.Empty(AramaEslestirici.Bul(metin, sorgu));

    [Fact]
    public void KonumlarBinismez() =>
        Assert.Equal(new[] { 1, 3, 7 }, AramaEslestirici.Bul("baaaaC aa", "aa"));

    [Fact]
    public void UzunlukKorunur() => Assert.Equal(8, AramaEslestirici.Katla("İSTANBUL").Length);
}
