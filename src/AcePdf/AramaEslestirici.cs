namespace AcePdf;

public static class AramaEslestirici
{
    public static string Katla(string metin) => string.Create(metin.Length, metin, (hedef, kaynak) =>
    {
        for (int i = 0; i < kaynak.Length; i++)
            hedef[i] = kaynak[i] is 'I' or 'İ' or 'ı' or 'i' ? 'i' : char.ToLowerInvariant(kaynak[i]);
    });

    public static IEnumerable<int> Bul(string metin, string sorgu) =>
        KatlanmisMetindeBul(Katla(metin), Katla(sorgu.Trim()));

    internal static IEnumerable<int> KatlanmisMetindeBul(string metin, string sorgu)
    {
        if (sorgu.Length == 0) yield break;
        int bas = 0;
        while ((bas = metin.IndexOf(sorgu, bas, StringComparison.Ordinal)) >= 0)
        {
            yield return bas;
            bas += sorgu.Length;
        }
    }
}
