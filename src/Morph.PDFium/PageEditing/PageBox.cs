namespace Morph.PDFium;

/// <summary>
/// The boundary boxes a PDF page can define (ISO 32000 §14.11.2). Where one is missing, a
/// reader uses its default: the crop box defaults to the media box, and the bleed, trim and
/// art boxes default to the crop box.
/// </summary>
public enum PageBox
{
    /// <summary>The physical medium the page is printed on (<c>/MediaBox</c>).</summary>
    Media,

    /// <summary>The visible region that is displayed or printed (<c>/CropBox</c>).</summary>
    Crop,

    /// <summary>The region to clip to in production, including bleed (<c>/BleedBox</c>).</summary>
    Bleed,

    /// <summary>The intended size of the finished page after trimming (<c>/TrimBox</c>).</summary>
    Trim,

    /// <summary>The extent of the page's meaningful content (<c>/ArtBox</c>).</summary>
    Art
}
