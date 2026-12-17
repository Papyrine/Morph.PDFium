public class PageBoxTests
{
    [Test]
    public async Task SampleHasOnlyMediaBox()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        await Assert.That(page.GetBox(PageBox.Media)).IsEqualTo(new PdfRectangle(0, 0, 612, 792));
        await Assert.That(page.GetBox(PageBox.Crop)).IsNull();
        await Assert.That(page.GetBox(PageBox.Bleed)).IsNull();
        await Assert.That(page.GetBox(PageBox.Trim)).IsNull();
        await Assert.That(page.GetBox(PageBox.Art)).IsNull();
    }

    [Test]
    public async Task OffsetMediaBox()
    {
        using var document = PdfiumDocument.Load(FormRenderTests.PdfWithOffsetAndRotatedPages());
        using var page = document.LoadPage(0);
        await Assert.That(page.GetBox(PageBox.Media)).IsEqualTo(new PdfRectangle(100, 200, 500, 700));
    }

    // PDFium reads boxes from the page's own dictionary only, so boxes inherited from the
    // page tree are not reported, though the page is still sized and clipped by them.
    [Test]
    public async Task InheritedBoxesAreNotReported()
    {
        var pdf = CraftedPdf.Build(new()
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 100] /CropBox [10 10 190 90] >>",
            [3] = "<< /Type /Page /Parent 2 0 R >>"
        });
        using var document = PdfiumDocument.Load(pdf);
        using var page = document.LoadPage(0);
        await Assert.That(page.GetBox(PageBox.Media)).IsNull();
        await Assert.That(page.GetBox(PageBox.Crop)).IsNull();
        await Assert.That(page.Size).IsEqualTo(new PageSize(180, 80));
        await Assert.That(page.GetBoundingBox()).IsEqualTo(new PdfRectangle(10, 10, 190, 90));

        // Setting a box writes it on the page itself, where it overrides the inherited one.
        page.SetBox(PageBox.Crop, new(0, 0, 100, 100));
        await Assert.That(page.GetBox(PageBox.Crop)).IsEqualTo(new PdfRectangle(0, 0, 100, 100));
        await Assert.That(page.Size).IsEqualTo(new PageSize(100, 100));
    }

    [Test]
    [Arguments(PageBox.Media)]
    [Arguments(PageBox.Crop)]
    [Arguments(PageBox.Bleed)]
    [Arguments(PageBox.Trim)]
    [Arguments(PageBox.Art)]
    public async Task SetRoundTripsThroughSave(PageBox box)
    {
        var rectangle = new PdfRectangle(18, 36, 594.5, 756.25);
        byte[] saved;
        using (var document = PdfiumDocument.Load(ProjectFiles.sample_pdf))
        using (var page = document.LoadPage(0))
        {
            page.SetBox(box, rectangle);
            await Assert.That(page.GetBox(box)).IsEqualTo(rectangle);
            saved = document.Save();
        }

        using var reloaded = PdfiumDocument.Load(saved);
        using var reloadedPage = reloaded.LoadPage(0);
        await Assert.That(reloadedPage.GetBox(box)).IsEqualTo(rectangle);
    }

    [Test]
    public async Task SettingCropBoxChangesSizeAndRender()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        page.SetBox(PageBox.Crop, new(0, 396, 306, 792));

        await Assert.That(page.Size).IsEqualTo(new PageSize(306, 396));
        await Assert.That(document.GetPageSize(0)).IsEqualTo(new PageSize(306, 396));
        // 96 dpi: 306 x 396 points is 408 x 528 pixels.
        await Assert.That(ReadPngSize(page.Render())).IsEqualTo((408, 528));
        await Assert.That(ReadPngSize(document.RenderPage(0))).IsEqualTo((408, 528));
    }

    [Test]
    public async Task SettingMediaBoxChangesSize()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        page.SetBox(PageBox.Media, new(0, 0, 400, 500));
        await Assert.That(page.Size).IsEqualTo(new PageSize(400, 500));
    }

    [Test]
    public async Task SettingTrimBoxLeavesSizeAlone()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        page.SetBox(PageBox.Trim, new(36, 36, 576, 756));
        await Assert.That(page.Size).IsEqualTo(new PageSize(612, 792));
    }

    [Test]
    public async Task UnnormalisedBoxIsStoredAsGiven()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        page.SetBox(PageBox.Art, new(500, 600, 100, 200));
        await Assert.That(page.GetBox(PageBox.Art)).IsEqualTo(new PdfRectangle(500, 600, 100, 200));
    }

    [Test]
    public async Task UnknownBoxThrows()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        await Assert.That(() => page.GetBox((PageBox) 5)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => page.SetBox((PageBox) (-1), new(0, 0, 1, 1))).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    public async Task NonFiniteEdgeThrows(double edge)
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        using var page = document.LoadPage(0);
        await Assert.That(() => page.SetBox(PageBox.Crop, new(0, 0, edge, 100))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(page.GetBox(PageBox.Crop)).IsNull();
    }

    static (int width, int height) ReadPngSize(byte[] png)
    {
        // IHDR data starts at offset 16: 8 byte signature + 4 byte length + 4 byte type
        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        return (width, height);
    }
}
