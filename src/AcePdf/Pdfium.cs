using System.IO;
using System.Runtime.InteropServices;

namespace AcePdf;

/// <summary>pdfium.dll içindeki işlevlerin C# tarafındaki tanımları.</summary>
internal static unsafe class Pdfium
{
    private const string Dll = "pdfium";

    [StructLayout(LayoutKind.Sequential)]
    public struct FileAccess
    {
        public uint FileLen;
        public delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, int> GetBlock;
        public IntPtr Param;
    }

    [DllImport(Dll)] public static extern void FPDF_InitLibrary();
    [DllImport(Dll)] public static extern IntPtr FPDF_LoadCustomDocument(FileAccess* access, [MarshalAs(UnmanagedType.LPStr)] string? password);
    [DllImport(Dll)] public static extern uint FPDF_GetLastError();
    [DllImport(Dll)] public static extern void FPDF_CloseDocument(IntPtr doc);
    [DllImport(Dll)] public static extern int FPDF_GetPageCount(IntPtr doc);
    [DllImport(Dll)] public static extern int FPDF_GetPageSizeByIndex(IntPtr doc, int index, out double width, out double height);
    [DllImport(Dll)] public static extern IntPtr FPDF_LoadPage(IntPtr doc, int index);
    [DllImport(Dll)] public static extern void FPDF_ClosePage(IntPtr page);

    [DllImport(Dll)] public static extern IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr firstScan, int stride);
    [DllImport(Dll)] public static extern int FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);
    [DllImport(Dll)] public static extern void FPDFBitmap_Destroy(IntPtr bitmap);
    [DllImport(Dll)] public static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [DllImport(Dll)] public static extern IntPtr FPDFText_LoadPage(IntPtr page);
    [DllImport(Dll)] public static extern void FPDFText_ClosePage(IntPtr textPage);
    [DllImport(Dll)] public static extern int FPDFText_CountChars(IntPtr textPage);
    [DllImport(Dll)] public static extern int FPDFText_GetText(IntPtr textPage, int start, int count, char* result);
    [DllImport(Dll)] public static extern int FPDFText_CountRects(IntPtr textPage, int start, int count);
    [DllImport(Dll)] public static extern int FPDFText_GetRect(IntPtr textPage, int index, out double left, out double top, out double right, out double bottom);

    [DllImport(Dll)] public static extern uint FPDFText_GetUnicode(IntPtr text, int index);
    [DllImport(Dll)] public static extern int FPDFText_GetCharIndexAtPos(IntPtr text, double x, double y, double toleranceX, double toleranceY);
    [DllImport(Dll)] public static extern int FPDFText_GetCharBox(IntPtr text, int index, out double left, out double right, out double bottom, out double top);
    [DllImport(Dll)] public static extern int FPDF_DeviceToPage(IntPtr page, int x, int y, int w, int h, int rotation, int px, int py, out double pdfX, out double pdfY);
    [DllImport(Dll)] public static extern int FPDF_PageToDevice(IntPtr page, int x, int y, int w, int h, int rotation, double pdfX, double pdfY, out int px, out int py);

    public const int BitmapBgra = 4;
    public const int RenderAnnot = 0x01;
    public const int RenderLcdText = 0x02;

    /// <summary>
    /// Dosyayı belleğe almadan, PDFium istedikçe parça parça okutur.
    /// Yol Windows'a C# üzerinden gittiği için Türkçe karakterli klasörler sorun olmaz.
    /// </summary>
    public sealed class Belge : IDisposable
    {
        private readonly FileStream _dosya;
        private GCHandle _tutamak;
        private readonly FileAccess* _erisim;
        public IntPtr Doc { get; private set; }

        public Belge(string yol)
        {
            _dosya = new FileStream(yol, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.RandomAccess);
            if (_dosya.Length > uint.MaxValue) { _dosya.Dispose(); throw new IOException(); }
            _tutamak = GCHandle.Alloc(_dosya);
            _erisim = (FileAccess*)NativeMemory.Alloc((nuint)sizeof(FileAccess));
            _erisim->FileLen = checked((uint)_dosya.Length);
            _erisim->GetBlock = &Oku;
            _erisim->Param = GCHandle.ToIntPtr(_tutamak);
            try { YenidenAc(); }
            catch { Dispose(); throw; }
        }

        public void YenidenAc()
        {
            var yeni = FPDF_LoadCustomDocument(_erisim, null);
            if (yeni == IntPtr.Zero)
            {
                uint hata = FPDF_GetLastError();
                throw new InvalidDataException(hata is 4 or 5 ? "Bu dosya açılamadı: şifreli." : "Bu dosya açılamadı: geçersiz PDF.");
            }
            if (Doc != 0) FPDF_CloseDocument(Doc);
            Doc = yeni;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
        private static int Oku(IntPtr param, uint konum, byte* hedef, uint boyut)
        {
            try
            {
                var dosya = (FileStream)GCHandle.FromIntPtr(param).Target!;
                dosya.Position = konum;
                var alan = new Span<byte>(hedef, checked((int)boyut));
                while (alan.Length > 0)
                {
                    int n = dosya.Read(alan);
                    if (n <= 0) return 0;
                    alan = alan[n..];
                }
                return 1;
            }
            catch
            {
                return 0;
            }
        }

        public void Dispose()
        {
            if (Doc != IntPtr.Zero) FPDF_CloseDocument(Doc);
            NativeMemory.Free(_erisim);
            if (_tutamak.IsAllocated) _tutamak.Free();
            _dosya.Dispose();
        }
    }
}
