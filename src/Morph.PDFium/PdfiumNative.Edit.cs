// Bindings from fpdf_edit.h, fpdf_ppo.h, fpdf_flatten.h and fpdf_transformpage.h:
// document/page creation and mutation, page rotation and boxes, content generation, page
// import/merge and flattening.

static partial class PdfiumNative
{
    public const int FlatNormalDisplay = 0;
    public const int FlatPrint = 1;

    [LibraryImport(library)]
    internal static partial IntPtr FPDF_CreateNewDocument();

    [LibraryImport(library)]
    internal static partial IntPtr FPDFPage_New(IntPtr document, int pageIndex, double width, double height);

    [LibraryImport(library)]
    internal static partial void FPDFPage_Delete(IntPtr document, int pageIndex);

    [LibraryImport(library)]
    internal static partial int FPDFPage_GetRotation(IntPtr page);

    [LibraryImport(library)]
    internal static partial void FPDFPage_SetRotation(IntPtr page, int rotate);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GenerateContent(IntPtr page);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_HasTransparency(IntPtr page);

    [LibraryImport(library)]
    internal static partial int FPDFPage_CountObjects(IntPtr page);

    [LibraryImport(library)]
    internal static partial int FPDFPage_Flatten(IntPtr page, int flag);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDF_ImportPages(IntPtr destDoc, IntPtr srcDoc, ReadOnlySpan<byte> pageRange, int index);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDF_ImportPagesByIndex(IntPtr destDoc, IntPtr srcDoc, ReadOnlySpan<int> pageIndices, uint length, int index);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDF_CopyViewerPreferences(IntPtr destDoc, IntPtr srcDoc);

    // Page boxes from fpdf_transformpage.h. Each getter returns false when the page has no
    // such entry; the setters write the entry and update the loaded page's dimensions.
    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GetMediaBox(IntPtr page, out float left, out float bottom, out float right, out float top);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GetCropBox(IntPtr page, out float left, out float bottom, out float right, out float top);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GetBleedBox(IntPtr page, out float left, out float bottom, out float right, out float top);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GetTrimBox(IntPtr page, out float left, out float bottom, out float right, out float top);

    [LibraryImport(library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GetArtBox(IntPtr page, out float left, out float bottom, out float right, out float top);

    [LibraryImport(library)]
    internal static partial void FPDFPage_SetMediaBox(IntPtr page, float left, float bottom, float right, float top);

    [LibraryImport(library)]
    internal static partial void FPDFPage_SetCropBox(IntPtr page, float left, float bottom, float right, float top);

    [LibraryImport(library)]
    internal static partial void FPDFPage_SetBleedBox(IntPtr page, float left, float bottom, float right, float top);

    [LibraryImport(library)]
    internal static partial void FPDFPage_SetTrimBox(IntPtr page, float left, float bottom, float right, float top);

    [LibraryImport(library)]
    internal static partial void FPDFPage_SetArtBox(IntPtr page, float left, float bottom, float right, float top);
}
