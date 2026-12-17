public class ImageTests
{
    // Two by two RGB pixels: red, green / blue, white.
    static readonly byte[] rgbPixels = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255];

    const string rgbImage = "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8";

    // One page drawing the image dictionary and data as /Im1 with content.
    static byte[] PdfWithImage(string content, string dictionary, byte[] data) =>
        CraftedPdf.Build(new()
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Contents 4 0 R /Resources << /XObject << /Im1 5 0 R >> >> >>",
            [4] = CraftedPdf.Stream(content),
            [5] = CraftedPdf.Stream(Encoding.Latin1.GetString(data), dictionary)
        });

    static PdfImage SingleImage(PdfPage page)
    {
        var images = page.GetImages();
        if (images.Count != 1)
        {
            throw new($"Expected one image, found {images.Count}");
        }

        return images[0];
    }

    [Test]
    public async Task RgbImage()
    {
        using var document = PdfiumDocument.Load(PdfWithImage("q 100 0 0 50 10 20 cm /Im1 Do Q", rgbImage, rgbPixels));
        using var page = document.LoadPage(0);
        var image = SingleImage(page);

        await Assert.That(image.Width).IsEqualTo(2);
        await Assert.That(image.Height).IsEqualTo(2);
        await Assert.That(image.Bounds).IsEqualTo(new PdfRectangle(10, 20, 110, 70));
        // Two pixels across 100 points, and down 50.
        await Assert.That(image.HorizontalDpi).IsEqualTo(1.44).Within(1e-9);
        await Assert.That(image.VerticalDpi).IsEqualTo(2.88).Within(1e-9);
        await Assert.That(image.BitsPerPixel).IsEqualTo(24);
        await Assert.That(image.ColorSpace).IsEqualTo(PdfColorSpace.DeviceRgb);
        await Assert.That(image.Filters).IsEmpty();
        await Bytes.AreEqual(image.GetRawData(), rgbPixels);

        var png = image.ToPng();
        var (colorType, _, pixels) = PngEncoderTests.Decode(png, 2, 2);
        await Assert.That(colorType).IsEqualTo((byte) 6);
        await Bytes.AreEqual(pixels, [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255]);
        // pHYs: 1.44 and 2.88 dpi in pixels per meter.
        await Assert.That(PhysicalDimensions(png)).IsEqualTo((57u, 113u));
    }

    [Test]
    public async Task FlateGrayImage()
    {
        byte[] gray = [0, 128, 255];
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(gray);
        }

        var data = compressed.ToArray();
        var pdf = PdfWithImage(
            "q 30 0 0 10 0 0 cm /Im1 Do Q",
            "/Type /XObject /Subtype /Image /Width 3 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode",
            data);
        using var document = PdfiumDocument.Load(pdf);
        using var page = document.LoadPage(0);
        var image = SingleImage(page);

        await Assert.That(image.ColorSpace).IsEqualTo(PdfColorSpace.DeviceGray);
        await Assert.That(image.BitsPerPixel).IsEqualTo(8);
        await Assert.That(image.Filters).IsEquivalentTo(["FlateDecode"], CollectionOrdering.Matching);
        await Bytes.AreEqual(image.GetRawData(), data);

        var (colorType, _, pixels) = PngEncoderTests.Decode(image.ToPng(), 3, 1);
        await Assert.That(colorType).IsEqualTo((byte) 0);
        await Bytes.AreEqual(pixels, gray);
    }

    [Test]
    public async Task OneBitImage()
    {
        var pdf = PdfWithImage(
            "q 80 0 0 10 0 0 cm /Im1 Do Q",
            "/Type /XObject /Subtype /Image /Width 8 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 1",
            [0b1010_1010]);
        using var document = PdfiumDocument.Load(pdf);
        using var page = document.LoadPage(0);
        var image = SingleImage(page);

        await Assert.That(image.BitsPerPixel).IsEqualTo(1);
        var (colorType, _, pixels) = PngEncoderTests.Decode(image.ToPng(), 8, 1);
        await Assert.That(colorType).IsEqualTo((byte) 0);
        await Bytes.AreEqual(pixels, [255, 0, 255, 0, 255, 0, 255, 0]);
    }

    [Test]
    public async Task IndexedImage()
    {
        var pdf = PdfWithImage(
            "q 20 0 0 10 0 0 cm /Im1 Do Q",
            "/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace [/Indexed /DeviceRGB 1 <FF00000000FF>] /BitsPerComponent 8",
            [1, 0]);
        using var document = PdfiumDocument.Load(pdf);
        using var page = document.LoadPage(0);
        var image = SingleImage(page);

        await Assert.That(image.ColorSpace).IsEqualTo(PdfColorSpace.Indexed);
        var (_, _, pixels) = PngEncoderTests.Decode(image.ToPng(), 2, 1);
        // Blue, then red.
        await Bytes.AreEqual(pixels, [0, 0, 255, 255, 255, 0, 0, 255]);
    }

    [Test]
    public async Task ImagesInFormsAndRotated()
    {
        // Im1 is drawn inside Fm1, which has a matrix of its own and is drawn scaled, then
        // again straight onto the page turned a quarter turn.
        var pdf = CraftedPdf.Build(new()
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Contents 4 0 R /Resources << /XObject << /Im1 5 0 R /Fm1 6 0 R >> >> >>",
            [4] = CraftedPdf.Stream("q 2 0 0 2 100 100 cm /Fm1 Do Q q 0 50 -100 0 300 200 cm /Im1 Do Q"),
            [5] = CraftedPdf.Stream(Encoding.Latin1.GetString(rgbPixels), rgbImage),
            [6] = CraftedPdf.Stream(
                "q 50 0 0 25 0 0 cm /Im1 Do Q",
                "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Matrix [1 0 0 1 10 0] /Resources << /XObject << /Im1 5 0 R >> >>")
        });
        using var document = PdfiumDocument.Load(pdf);
        using var page = document.LoadPage(0);
        var images = page.GetImages();
        await Assert.That(images.Count).IsEqualTo(2);

        // 50 x 25 in the form, moved 10 across by its matrix, then doubled and moved (100, 100).
        var inForm = images[0];
        await Assert.That(inForm.Bounds).IsEqualTo(new PdfRectangle(120, 100, 220, 150));
        await Assert.That(inForm.HorizontalDpi).IsEqualTo(1.44).Within(1e-9);
        await Assert.That(inForm.VerticalDpi).IsEqualTo(2.88).Within(1e-9);

        // Its width runs up the page for 50 points and its height leftwards for 100.
        var rotated = images[1];
        await Assert.That(rotated.Bounds).IsEqualTo(new PdfRectangle(200, 200, 300, 250));
        await Assert.That(rotated.HorizontalDpi).IsEqualTo(2.88).Within(1e-9);
        await Assert.That(rotated.VerticalDpi).IsEqualTo(1.44).Within(1e-9);

        // The same pixels either way: the PNG is the image's own, not as drawn.
        await Bytes.AreEqual(PngEncoderTests.Decode(inForm.ToPng(), 2, 2).pixels, PngEncoderTests.Decode(rotated.ToPng(), 2, 2).pixels);
    }

    [Test]
    public async Task InlineImage()
    {
        var content = "q 20 0 0 10 0 0 cm BI /W 2 /H 1 /CS /RGB /BPC 8 ID " + Encoding.Latin1.GetString([255, 0, 0, 0, 0, 255]) + " EI Q";
        var pdf = CraftedPdf.Build(new()
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Contents 4 0 R >>",
            [4] = CraftedPdf.Stream(content)
        });
        using var document = PdfiumDocument.Load(pdf);
        using var page = document.LoadPage(0);
        var image = SingleImage(page);

        await Assert.That(image.Width).IsEqualTo(2);
        await Assert.That(image.Height).IsEqualTo(1);
        await Bytes.AreEqual(image.GetRawData(), [255, 0, 0, 0, 0, 255]);
        var (_, _, pixels) = PngEncoderTests.Decode(image.ToPng(), 2, 1);
        await Bytes.AreEqual(pixels, [255, 0, 0, 255, 0, 0, 255, 255]);
    }

    [Test]
    public async Task NoImages()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        await Assert.That(page.GetImages()).IsEmpty();
    }

    [Test]
    public async Task JpegPhotos()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.nasa_training_for_space_pdf);
        using var page = document.LoadPage(0);
        var images = page.GetImages();
        await Assert.That(images.Count).IsEqualTo(2);

        foreach (var image in images)
        {
            await Assert.That(image.ColorSpace).IsEqualTo(PdfColorSpace.DeviceCmyk);
            await Assert.That(image.Filters).IsEquivalentTo(["DCTDecode"], CollectionOrdering.Matching);
            // DCTDecode data is a JPEG file: start and end of image markers.
            var jpeg = image.GetRawData();
            await Assert.That(jpeg[..2]).IsEquivalentTo([(byte) 0xFF, (byte) 0xD8], CollectionOrdering.Matching);
            await Assert.That(jpeg[^2..]).IsEquivalentTo([(byte) 0xFF, (byte) 0xD9], CollectionOrdering.Matching);
            // Drawn at about 150 dpi.
            await Assert.That(image.HorizontalDpi).IsEqualTo(150).Within(1);
            await Assert.That(image.VerticalDpi).IsEqualTo(150).Within(1);
        }

        await Assert.That((images[0].Width, images[0].Height)).IsEqualTo((555, 476));
        await Assert.That((images[1].Width, images[1].Height)).IsEqualTo((555, 81));
        await Verify(images.Select((_, index) => new Target("png", new MemoryStream(_.ToPng()), $"image_{index + 1}")));
    }

    [Test]
    public async Task FlattenInvalidatesImages()
    {
        var pdf = CraftedPdf.Build(new()
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Contents 4 0 R /Resources << /XObject << /Im1 5 0 R >> >> /Annots [6 0 R] >>",
            [4] = CraftedPdf.Stream("q 100 0 0 50 10 20 cm /Im1 Do Q"),
            [5] = CraftedPdf.Stream(Encoding.Latin1.GetString(rgbPixels), rgbImage),
            [6] = "<< /Type /Annot /Subtype /Stamp /Rect [200 200 300 300] /F 4 /AP << /N 7 0 R >> >>",
            [7] = CraftedPdf.Stream("1 0 0 rg 0 0 100 100 re f", "/Type /XObject /Subtype /Form /BBox [0 0 100 100]")
        });
        using var document = PdfiumDocument.Load(pdf);
        using var page = document.LoadPage(0);
        var before = SingleImage(page);

        await Assert.That(page.Flatten()).IsTrue();
        await Assert.That(() => before.ToPng()).Throws<InvalidOperationException>();
        await Assert.That(() => before.GetRawData()).Throws<InvalidOperationException>();

        // Listed afresh, the image is still there and readable.
        var after = SingleImage(page);
        await Bytes.AreEqual(after.GetRawData(), rgbPixels);
    }

    [Test]
    public async Task DisposedPageOrDocumentThrows()
    {
        var pdf = PdfWithImage("q 100 0 0 50 10 20 cm /Im1 Do Q", rgbImage, rgbPixels);
        using (var document = PdfiumDocument.Load(pdf))
        {
            var page = document.LoadPage(0);
            var image = SingleImage(page);
            page.Dispose();
            await Assert.That(() => image.ToPng()).Throws<ObjectDisposedException>();
        }

        PdfImage orphan;
        using (var document = PdfiumDocument.Load(pdf))
        {
            orphan = SingleImage(document.LoadPage(0));
        }

        await Assert.That(() => orphan.GetRawData()).Throws<ObjectDisposedException>();
    }

    [Test]
    public async Task InvalidCompressionLevelThrows()
    {
        using var document = PdfiumDocument.Load(PdfWithImage("q 100 0 0 50 10 20 cm /Im1 Do Q", rgbImage, rgbPixels));
        using var page = document.LoadPage(0);
        var image = SingleImage(page);
        await Assert.That(() => image.ToPng((PngCompressionLevel) 10)).Throws<ArgumentOutOfRangeException>();
    }

    // The pHYs chunk's pixels per meter across and down.
    static (uint, uint) PhysicalDimensions(byte[] png)
    {
        var offset = 8;
        while (offset < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            if (Encoding.ASCII.GetString(png, offset + 4, 4) == "pHYs")
            {
                var data = png.AsSpan(offset + 8);
                return (BinaryPrimitives.ReadUInt32BigEndian(data), BinaryPrimitives.ReadUInt32BigEndian(data[4..]));
            }

            offset += 12 + length;
        }

        throw new("No pHYs chunk");
    }
}
