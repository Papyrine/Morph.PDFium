namespace Morph.PDFium;

/// <summary>An image's color space family; each value's number is PDFium's FPDF_COLORSPACE_*.</summary>
public enum PdfColorSpace
{
    /// <summary>Not known: PDFium could not load the image to find out.</summary>
    Unknown = 0,
    DeviceGray = 1,
    DeviceRgb = 2,
    DeviceCmyk = 3,
    CalGray = 4,
    CalRgb = 5,
    Lab = 6,
    IccBased = 7,
    Separation = 8,
    DeviceN = 9,
    Indexed = 10,
    Pattern = 11
}
