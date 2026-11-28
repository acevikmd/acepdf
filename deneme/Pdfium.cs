using System.IO;
using System.Runtime.InteropServices;

namespace AcePdf.Deneme;

/// <summary>pdfium.dll içindeki işlevlerin C# tarafındaki tanımları (yalnız denemede gerekenler).</summary>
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
    [DllImport(Dll)] public static extern void FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);
    [DllImport(Dll)] public static extern void FPDFBitmap_Destroy(IntPtr bitmap);
    [DllImport(Dll)] public static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [DllImport(Dll)] public static extern IntPtr FPDFText_LoadPage(IntPtr page);
    [DllImport(Dll)] public static extern void FPDFText_ClosePage(IntPtr textPage);
    [DllImport(Dll)] public static extern int FPDFText_CountChars(IntPtr textPage);
    [DllImport(Dll)] public static extern int FPDFText_GetText(IntPtr textPage, int start, int count, char* result);
    [DllImport(Dll)] public static extern IntPtr FPDFText_FindStart(IntPtr textPage, [MarshalAs(UnmanagedType.LPWStr)] string findWhat, uint flags, int startIndex);
    [DllImport(Dll)] public static extern int FPDFText_FindNext(IntPtr search);
    [DllImport(Dll)] public static extern int FPDFText_GetSchResultIndex(IntPtr search);
    [DllImport(Dll)] public static extern int FPDFText_GetSchCount(IntPtr search);
    [DllImport(Dll)] public static extern void FPDFText_FindClose(IntPtr search);
    [DllImport(Dll)] public static extern int FPDFText_CountRects(IntPtr textPage, int start, int count);
    [DllImport(Dll)] public static extern int FPDFText_GetRect(IntPtr textPage, int index, out double left, out double top, out double right, out double bottom);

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
        public IntPtr Doc { get; }

        public Belge(string yol)
        {
            _dosya = new FileStream(yol, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.RandomAccess);
            _tutamak = GCHandle.Alloc(_dosya);
            _erisim = (FileAccess*)NativeMemory.Alloc((nuint)sizeof(FileAccess));
            _erisim->FileLen = checked((uint)_dosya.Length);
            _erisim->GetBlock = &Oku;
            _erisim->Param = GCHandle.ToIntPtr(_tutamak);
            Doc = FPDF_LoadCustomDocument(_erisim, null);
            if (Doc == IntPtr.Zero)
            {
                uint hata = FPDF_GetLastError();
                Dispose();
                throw new InvalidOperationException($"PDF açılamadı (PDFium hata kodu {hata}).");
            }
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
