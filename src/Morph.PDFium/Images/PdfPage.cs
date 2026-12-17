namespace Morph.PDFium;

public sealed partial class PdfPage
{
    /// <summary>
    /// The images drawn on the page, in the order its content draws them, including those
    /// inside form XObjects (nested up to 32 deep). An image drawn more than once is listed
    /// each time, with the bounds and resolution of that drawing. Each one's data is read
    /// from this page when asked for; see <see cref="PdfImage"/>.
    /// </summary>
    public IReadOnlyList<PdfImage> GetImages()
    {
        lock (PdfiumNative.Sync)
        {
            var page = ValidHandle();
            var images = new List<PdfImage>();
            var count = PdfiumNative.FPDFPage_CountObjects(page);
            for (var index = 0; index < count; index++)
            {
                AddImages(page, PdfiumNative.FPDFPage_GetObject(page, index), FsMatrix.Identity, 0, images);
            }

            return images;
        }
    }

    // Caller must hold PdfiumNative.Sync. toPage maps the object's coordinates onto the page:
    // identity for the page's own objects, and for a form's, the forms' matrices they sit in.
    void AddImages(IntPtr page, IntPtr pageObject, FsMatrix toPage, int depth, List<PdfImage> images)
    {
        if (pageObject == IntPtr.Zero)
        {
            return;
        }

        switch ((PdfPageObjectType) PdfiumNative.FPDFPageObj_GetType(pageObject))
        {
            case PdfPageObjectType.Image:
                images.Add(ReadImage(page, pageObject, toPage));
                break;
            case PdfPageObjectType.Form when depth < maxFormDepth && PdfiumNative.FPDFPageObj_GetMatrix(pageObject, out var matrix):
                var formToPage = FsMatrix.Concat(matrix, toPage);
                var count = PdfiumNative.FPDFFormObj_CountObjects(pageObject);
                for (var index = 0; index < count; index++)
                {
                    AddImages(page, PdfiumNative.FPDFFormObj_GetObject(pageObject, (uint) index), formToPage, depth + 1, images);
                }

                break;
        }
    }

    PdfImage ReadImage(IntPtr page, IntPtr image, FsMatrix toPage)
    {
        // An image's matrix maps the unit square onto where it is drawn.
        if (!PdfiumNative.FPDFPageObj_GetMatrix(image, out var matrix))
        {
            matrix = FsMatrix.Identity;
        }

        var imageToPage = FsMatrix.Concat(matrix, toPage);
        var bounds = FsMatrix.MapBox(imageToPage, 0, 0, 1, 1);
        // PDFium's own dpi is from the object's box in its form's coordinates, so is wrong
        // for an image in a scaled form, and for a rotated one; the sides are measured here.
        if (!PdfiumNative.FPDFImageObj_GetImageMetadata(image, page, out var metadata))
        {
            metadata = default;
        }

        var across = Math.Sqrt(imageToPage.A * (double) imageToPage.A + imageToPage.B * (double) imageToPage.B);
        var down = Math.Sqrt(imageToPage.C * (double) imageToPage.C + imageToPage.D * (double) imageToPage.D);
        return new(
            this,
            image,
            ObjectGeneration,
            bounds,
            (int) metadata.Width,
            (int) metadata.Height,
            Dpi(metadata.Width, across),
            Dpi(metadata.Height, down),
            (int) metadata.BitsPerPixel,
            (PdfColorSpace) metadata.ColorSpace,
            ReadFilters(image));
    }

    // Pixels per inch along a side drawn length points long.
    static double Dpi(uint pixels, double length)
    {
        if (length <= 0)
        {
            return 0;
        }

        return pixels / length * 72;
    }

    static string[] ReadFilters(IntPtr image)
    {
        var count = PdfiumNative.FPDFImageObj_GetImageFilterCount(image);
        if (count <= 0)
        {
            return [];
        }

        var filters = new List<string>(count);
        for (var index = 0; index < count; index++)
        {
            var filter = Interop.Utf8ByLength(
                (image, index),
                static (state, buffer, length) => PdfiumNative.FPDFImageObj_GetImageFilter(state.image, state.index, buffer, length));
            if (filter != null)
            {
                filters.Add(filter);
            }
        }

        return [.. filters];
    }
}
