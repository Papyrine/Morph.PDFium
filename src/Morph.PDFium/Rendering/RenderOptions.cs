namespace Morph.PDFium;

/// <summary>
/// Options for the advanced render overloads. The defaults match the simple
/// <see cref="PdfiumDocument.RenderPage(int,double)"/>: 96 DPI, white background, annotations
/// drawn and anti-aliasing on.
/// </summary>
public sealed record RenderOptions
{
    /// <summary>Output resolution in dots per inch. Must be positive.</summary>
    public double Dpi { get; init; } = 96;

    /// <summary>
    /// The most pixels either side of the image may have, or null (the default) for no limit.
    /// A page, or region, that would be larger than this at <see cref="Dpi"/> renders instead
    /// at the lower resolution that makes its longer side exactly this many pixels, keeping its
    /// proportions; one that fits renders at <see cref="Dpi"/>. The PNG's resolution, and
    /// <see cref="PageImage.Dpi"/>, give the resolution actually used. Must be positive.
    /// </summary>
    /// <remarks>
    /// A page's pixels grow with the square of its size, so an oversized page (a poster, or
    /// slides authored at many times the usual size) can need hundreds of megabytes at a dpi
    /// that suits an ordinary page, and can pass what an image format allows on a side: 16383
    /// for WebP, 65535 for JPEG. This bounds such a page without lowering the resolution of
    /// the ordinary pages around it.
    /// </remarks>
    public int? MaxPixelDimension { get; init; }

    /// <summary>Whether to render annotations (excluding interactive widgets and popups).</summary>
    public bool RenderAnnotations { get; init; } = true;

    /// <summary>Render in grayscale.</summary>
    public bool Grayscale { get; init; }

    /// <summary>Optimize for printing rather than screen display.</summary>
    public bool ForPrinting { get; init; }

    /// <summary>Disable text anti-aliasing.</summary>
    public bool DisableTextSmoothing { get; init; }

    /// <summary>Disable image anti-aliasing.</summary>
    public bool DisableImageSmoothing { get; init; }

    /// <summary>Disable path anti-aliasing.</summary>
    public bool DisablePathSmoothing { get; init; }

    /// <summary>The background color filled before rendering. Defaults to opaque white.</summary>
    public PdfColor Background { get; init; } = new(255, 255, 255, 255);

    /// <summary>
    /// The zlib level the PNG is deflated at. Lower levels encode faster for a somewhat larger
    /// file: on text pages <see cref="PngCompressionLevel.Level4"/> is about a fifth faster than
    /// <see cref="PngCompressionLevel.Optimal"/> for files a few percent larger. Defaults to
    /// <see cref="DefaultCompressionLevel"/> as it was when these options were created.
    /// </summary>
    public PngCompressionLevel CompressionLevel { get; init; } = DefaultCompressionLevel;

    /// <summary>
    /// The compression level for every render that is not given its own: those made with
    /// default <see cref="RenderOptions"/>, and the overloads that take only a dpi. Starts as
    /// <see cref="PngCompressionLevel.Optimal"/>.
    /// </summary>
    public static PngCompressionLevel DefaultCompressionLevel
    {
        get;
        set
        {
            ValidateCompressionLevel(value, nameof(value));
            field = value;
        }
    } = PngCompressionLevel.Optimal;

    // Shared by every render entry point. paramName is the caller's parameter: the options, or
    // a bare dpi.
    internal static void ValidateDpi(double dpi, string paramName)
    {
        if (!double.IsFinite(dpi) || dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(paramName, dpi, "dpi must be positive and finite");
        }
    }

    // The enum does not stop a caller casting an arbitrary number to it.
    internal static void ValidateCompressionLevel(PngCompressionLevel level, string paramName)
    {
        if ((int) level is < 0 or > 9)
        {
            throw new ArgumentOutOfRangeException(paramName, level, "compression level must be between NoCompression (0) and SmallestSize (9)");
        }
    }

    internal void Validate(string paramName)
    {
        ValidateDpi(Dpi, paramName);
        ValidateCompressionLevel(CompressionLevel, paramName);
        if (MaxPixelDimension is <= 0)
        {
            throw new ArgumentOutOfRangeException(paramName, MaxPixelDimension, "MaxPixelDimension must be positive");
        }
    }

    internal int ToFlags()
    {
        var flags = 0;
        if (RenderAnnotations)
        {
            flags |= PdfiumNative.RenderAnnotations;
        }

        if (Grayscale)
        {
            flags |= PdfiumNative.RenderGrayscale;
        }

        if (ForPrinting)
        {
            flags |= PdfiumNative.RenderForPrinting;
        }

        if (DisableTextSmoothing)
        {
            flags |= PdfiumNative.RenderNoSmoothText;
        }

        if (DisableImageSmoothing)
        {
            flags |= PdfiumNative.RenderNoSmoothImage;
        }

        if (DisablePathSmoothing)
        {
            flags |= PdfiumNative.RenderNoSmoothPath;
        }

        return flags;
    }

    // FPDFBitmap_FillRect writes BGRA bytes, but the page render uses ReverseByteOrder so the
    // buffer is read back as RGBA. Swap R and B in the fill word so both agree in memory.
    internal uint ToFillColor() =>
        ((uint) Background.A << 24) | ((uint) Background.B << 16) | ((uint) Background.G << 8) | Background.R;
}
