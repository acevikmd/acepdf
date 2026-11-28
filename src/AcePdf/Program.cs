using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;

namespace AcePdf;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => HataKaydet(e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { HataKaydet(e.Exception); e.SetObserved(); };
        var uygulama = new Application();
        uygulama.DispatcherUnhandledException += (_, e) => { HataKaydet(e.Exception); e.Handled = true; };
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("tr-TR")));
        return uygulama.Run(new Pencere(args));
    }
    internal static void HataKaydet(object hata)
    {
        try
        {
            string klasor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AcePDF");
            Directory.CreateDirectory(klasor);
            string yol = Path.Combine(klasor, "hata.log");
            using var kilit = new Mutex(false, @"Local\AcePDF.HataGunlugu");
            try { if (!kilit.WaitOne(1000)) return; } catch (AbandonedMutexException) { }
            try
            {
                string satir = $"{DateTimeOffset.Now:O} {hata}{Environment.NewLine}";
                if (File.Exists(yol) && new FileInfo(yol).Length + System.Text.Encoding.UTF8.GetByteCount(satir) > 1048576)
                    File.WriteAllText(yol, satir);
                else File.AppendAllText(yol, satir);
            }
            finally { kilit.ReleaseMutex(); }
        }
        catch (Exception) { }
    }
}
