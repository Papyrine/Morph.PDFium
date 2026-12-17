namespace Morph.PDFium;

/// <summary>
/// An image drawn on a page, as listed by <see cref="PdfPage.GetImages"/>. Its properties are
/// read when the list is made. Its data is read from the open page when asked for, so
/// <see cref="ToPng"/> and <see cref="GetRawData"/> throw <see cref="ObjectDisposedException"/>
/// once the page or its document is disposed, and <see cref="InvalidOperationException"/> once
/// <see cref="PdfPage.Flatten"/> has replaced the page's objects.
/// </summary>
public sealed class PdfImage
{
    // An image drawn with no size (a degenerate matrix) has no resolution on the page; its PNG
    // then records one pixel per point.
    const double defaultDpi = 72;

    PdfPage page;
    IntPtr handle;
    int generation;

    internal PdfImage(PdfPage page, IntPtr handle, int generation, PdfRectangle bounds, int width, int height, double horizontalDpi, double verticalDpi, int bitsPerPixel, PdfColorSpace colorSpace, IReadOnlyList<string> filters)
    {
        this.page = page;
        this.handle = handle;
        this.generation = generation;
        Bounds = bounds;
        Width = width;
        Height = height;
        HorizontalDpi = horizontalDpi;
        VerticalDpi = verticalDpi;
        BitsPerPixel = bitsPerPixel;
        ColorSpace = colorSpace;
        Filters = filters;
    }

    /// <summary>The upright box around the image on the page, in points.</summary>
    public PdfRectangle Bounds { get; }

    /// <summary>The image's width in pixels.</summary>
    public int Width { get; }

    /// <summary>The image's height in pixels.</summary>
    public int Height { get; }

    /// <summary>
    /// The image's resolution as drawn: its pixels across per inch of the page, measured along
    /// the image's own width, so rotation does not change it. 0 when the image is drawn with no width.
    /// </summary>
    public double HorizontalDpi { get; }

    /// <summary>The image's pixels down per inch of the page; see <see cref="HorizontalDpi"/>.</summary>
    public double VerticalDpi { get; }

    /// <summary>
    /// Bits per pixel of the image as PDFium decodes it (1 for a monochrome image, 8 for gray,
    /// 24 for RGB, and so on), or 0 when PDFium could not load the image to tell.
    /// </summary>
    public int BitsPerPixel { get; }

    /// <summary>The family of the image's color space.</summary>
    public PdfColorSpace ColorSpace { get; }

    /// <summary>
    /// The image stream's filters, in the order they decode it, such as <c>FlateDecode</c>, or
    /// <c>DCTDecode</c> for a JPEG. Empty for an unfiltered image.
    /// </summary>
    public IReadOnlyList<string> Filters { get; }

    // Caller must hold PdfiumNative.Sync.
    void ThrowIfUnusable()
    {
        page.ValidHandle();
        if (page.ObjectGeneration != generation)
        {
            throw new InvalidOperationException("Flatten replaced the page's objects after this image was read; call GetImages again.");
        }
    }

    /// <summary>
    /// The image stream's data still encoded by its <see cref="Filters"/>. When the only filter
    /// is <c>DCTDecode</c> it is a JPEG file, and when it is <c>JPXDecode</c> a JPEG 2000 one,
    /// so the image can be saved as it was embedded, with no loss. Such a file keeps the
    /// image's color space: a <see cref="PdfColorSpace.DeviceCmyk"/> JPEG stays CMYK, which
    /// not every viewer shows correctly, whereas <see cref="ToPng"/> converts it to RGB.
    /// </summary>
    public byte[] GetRawData()
    {
        lock (PdfiumNative.Sync)
        {
            ThrowIfUnusable();
            var length = PdfiumNative.FPDFImageObj_GetImageDataRaw(handle, [], 0);
            if (length == 0)
            {
                return [];
            }

            var data = GC.AllocateUninitializedArray<byte>(checked((int) length));
            PdfiumNative.FPDFImageObj_GetImageDataRaw(handle, data, length);
            return data;
        }
    }

    /// <summary>
    /// The image's pixels as a PNG, at its native <see cref="Width"/> and <see cref="Height"/>,
    /// decoded from whatever the PDF stores and converted to RGB (or gray). The image is not
    /// clipped, rotated or scaled as drawn, and its mask, if any, is not applied, so the PNG is
    /// opaque. The PNG's resolution is the image's as drawn (<see cref="HorizontalDpi"/> and
    /// <see cref="VerticalDpi"/>). <paramref name="compressionLevel"/> defaults to
    /// <see cref="RenderOptions.DefaultCompressionLevel"/>.
    /// </summary>
    public byte[] ToPng(PngCompressionLevel? compressionLevel = null)
    {
        var level = compressionLevel ?? RenderOptions.DefaultCompressionLevel;
        RenderOptions.ValidateCompressionLevel(level, nameof(compressionLevel));
        byte[]? rgba = null;
        try
        {
            int width;
            int height;
            lock (PdfiumNative.Sync)
            {
                ThrowIfUnusable();
                var bitmap = PdfiumNative.FPDFImageObj_GetBitmap(handle);
                if (bitmap == IntPtr.Zero)
                {
                    throw new PdfiumException("Failed to decode the image");
                }

                try
                {
                    width = PdfiumNative.FPDFBitmap_GetWidth(bitmap);
                    height = PdfiumNative.FPDFBitmap_GetHeight(bitmap);
                    if (width <= 0 || height <= 0)
                    {
                        throw new PdfiumException("Failed to decode the image");
                    }

                    // Compared as a pixel count, as RenderPixels does: the byte count could wrap.
                    if ((long) width * height > Array.MaxLength / 4)
                    {
                        throw new PdfiumException($"The image, {width}x{height} pixels, is too large to convert");
                    }

                    // Rented, as a rendered page's pixels are; every byte is written below.
                    rgba = ArrayPool<byte>.Shared.Rent(width * height * 4);
                    ToRgba(bitmap, width, height, rgba);
                }
                finally
                {
                    PdfiumNative.FPDFBitmap_Destroy(bitmap);
                }
            }

            // Encoded outside the lock, as rendered pages are.
            return PngEncoder.Encode(rgba.AsSpan(0, width * height * 4), width, height, PngDpi(HorizontalDpi), PngDpi(VerticalDpi), (int) level);
        }
        finally
        {
            if (rgba != null)
            {
                ArrayPool<byte>.Shared.Return(rgba);
            }
        }
    }

    static double PngDpi(double dpi)
    {
        if (dpi > 0)
        {
            return dpi;
        }

        return defaultDpi;
    }

    // Copies the bitmap into rgba as RGBA rows, top row first. PDFium hands an image's pixels
    // back as gray, BGR or BGRx: palette and 1 bit images come as BGRx, and color spaces such
    // as CMYK are converted to BGR.
    static unsafe void ToRgba(IntPtr bitmap, int width, int height, Span<byte> rgba)
    {
        var format = PdfiumNative.FPDFBitmap_GetFormat(bitmap);
        var stride = PdfiumNative.FPDFBitmap_GetStride(bitmap);
        var buffer = (byte*) PdfiumNative.FPDFBitmap_GetBuffer(bitmap);
        var bytesPerPixel = format switch
        {
            PdfiumNative.FormatGray => 1,
            PdfiumNative.FormatBgr => 3,
            PdfiumNative.FormatBgrx or PdfiumNative.FormatBgra or PdfiumNative.FormatBgraPremultiplied => 4,
            _ => throw new PdfiumException($"Unsupported image bitmap format {format}")
        };
        for (var y = 0; y < height; y++)
        {
            var row = new ReadOnlySpan<byte>(buffer + (long) y * stride, width * bytesPerPixel);
            var target = rgba.Slice(y * width * 4, width * 4);
            for (var x = 0; x < width; x++)
            {
                var pixel = target.Slice(x * 4, 4);
                switch (format)
                {
                    case PdfiumNative.FormatGray:
                        var gray = row[x];
                        pixel[0] = gray;
                        pixel[1] = gray;
                        pixel[2] = gray;
                        pixel[3] = 255;
                        break;
                    case PdfiumNative.FormatBgr:
                        pixel[0] = row[x * 3 + 2];
                        pixel[1] = row[x * 3 + 1];
                        pixel[2] = row[x * 3];
                        pixel[3] = 255;
                        break;
                    case PdfiumNative.FormatBgrx:
                        pixel[0] = row[x * 4 + 2];
                        pixel[1] = row[x * 4 + 1];
                        pixel[2] = row[x * 4];
                        pixel[3] = 255;
                        break;
                    case PdfiumNative.FormatBgra:
                        pixel[0] = row[x * 4 + 2];
                        pixel[1] = row[x * 4 + 1];
                        pixel[2] = row[x * 4];
                        pixel[3] = row[x * 4 + 3];
                        break;
                    default:
                        var alpha = row[x * 4 + 3];
                        pixel[0] = Unpremultiply(row[x * 4 + 2], alpha);
                        pixel[1] = Unpremultiply(row[x * 4 + 1], alpha);
                        pixel[2] = Unpremultiply(row[x * 4], alpha);
                        pixel[3] = alpha;
                        break;
                }
            }
        }
    }

    static byte Unpremultiply(byte value, byte alpha)
    {
        if (alpha == 0)
        {
            return 0;
        }

        return (byte) Math.Min(255, (value * 255 + alpha / 2) / alpha);
    }
}
