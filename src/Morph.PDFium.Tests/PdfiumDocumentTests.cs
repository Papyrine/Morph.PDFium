public class PdfiumDocumentTests
{
    [Test]
    public async Task PageCount()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.multi_page_pdf);
        await Assert.That(document.PageCount).IsEqualTo(4);
    }

    [Test]
    public async Task LoadFromStream()
    {
        await using var stream = ProjectFiles.sample_pdf.OpenRead();
        using var document = PdfiumDocument.Load(stream);
        await Assert.That(document.PageCount).IsEqualTo(1);
    }

    [Test]
    public async Task LoadFromStreamReadsFromCurrentPosition()
    {
        var pdf = await File.ReadAllBytesAsync(ProjectFiles.sample_pdf);
        byte[] prefix = [1, 2, 3, 4, 5];
        using var stream = new MemoryStream([.. prefix, .. pdf]);
        stream.Position = prefix.Length;
        using var document = PdfiumDocument.Load(stream);
        await Assert.That(document.PageCount).IsEqualTo(1);
    }

    [Test]
    [Arguments(0)]
    [Arguments(10)]
    public async Task LoadFromStreamWithNothingLeftThrows(int pastEnd)
    {
        var pdf = await File.ReadAllBytesAsync(ProjectFiles.sample_pdf);
        using var stream = new MemoryStream(pdf);
        stream.Position = pdf.Length + pastEnd;
        await Assert.That(() => PdfiumDocument.Load(stream)).Throws<PdfiumException>();
    }

    [Test]
    public async Task LoadFromNonSeekableStream()
    {
        await using var stream = new NonSeekableStream(await File.ReadAllBytesAsync(ProjectFiles.sample_pdf));
        using var document = PdfiumDocument.Load(stream);
        await Assert.That(document.PageCount).IsEqualTo(1);
    }

    class NonSeekableStream(byte[] bytes) :
        MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    [Test]
    public async Task LoadOnDemandRendersTheSameAsFromBytes()
    {
        var pdf = await File.ReadAllBytesAsync(ProjectFiles.multi_page_pdf);
        byte[] prefix = [1, 2, 3, 4, 5];
        using var stream = new MemoryStream([.. prefix, .. pdf]);
        stream.Position = prefix.Length;
        using var fromStream = PdfiumDocument.Load(stream, leaveOpen: true);
        using var fromBytes = PdfiumDocument.Load(pdf);
        await Assert.That(fromStream.PageCount).IsEqualTo(4);
        for (var index = 0; index < 4; index++)
        {
            await Bytes.AreEqual(fromStream.RenderPage(index), fromBytes.RenderPage(index));
        }
    }

    [Test]
    public async Task LoadOnDemandDisposesStreamUnlessLeftOpen()
    {
        var pdf = await File.ReadAllBytesAsync(ProjectFiles.sample_pdf);
        var owned = new MemoryStream(pdf);
        PdfiumDocument.Load(owned, leaveOpen: false).Dispose();
        await Assert.That(owned.CanRead).IsFalse();

        using var kept = new MemoryStream(pdf);
        PdfiumDocument.Load(kept, leaveOpen: true).Dispose();
        await Assert.That(kept.CanRead).IsTrue();
    }

    [Test]
    public async Task LoadOnDemandRejectsNonSeekableStream()
    {
        await using var stream = new NonSeekableStream(await File.ReadAllBytesAsync(ProjectFiles.sample_pdf));
        await Assert.That(() => PdfiumDocument.Load(stream, leaveOpen: true)).Throws<ArgumentException>();
    }

    [Test]
    public async Task LoadOnDemandRethrowsStreamError()
    {
        using var stream = new FailingStream(await File.ReadAllBytesAsync(ProjectFiles.sample_pdf));
        await Assert.That(() => PdfiumDocument.Load(stream, leaveOpen: true)).Throws<IOException>();
    }

    class FailingStream(byte[] bytes) :
        MemoryStream(bytes)
    {
        public override int Read(Span<byte> buffer) =>
            throw new IOException("read failed");

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new IOException("read failed");
    }

    [Test]
    public async Task LoadFromBytes()
    {
        using var document = PdfiumDocument.Load(await File.ReadAllBytesAsync(ProjectFiles.sample_pdf));
        await Assert.That(document.PageCount).IsEqualTo(1);
    }

    [Test]
    public async Task LetterAt96Dpi()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        var (width, height) = ReadPngSize(document.RenderPage(0));
        // US Letter is 612 x 792 points
        await Assert.That(width).IsEqualTo(816);
        await Assert.That(height).IsEqualTo(1056);
    }

    [Test]
    public async Task DpiScalesOutput()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        var (width, height) = ReadPngSize(document.RenderPage(0, dpi: 192));
        await Assert.That(width).IsEqualTo(1632);
        await Assert.That(height).IsEqualTo(2112);
    }

    [Test]
    public async Task RenderIsDeterministic()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        var first = document.RenderPage(0);
        var second = document.RenderPage(0);
        await Bytes.AreEqual(second, first);
    }

    [Test]
    public async Task ConcurrentRenders()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.multi_page_pdf);
        var reference = document.RenderPage(0);
        var renders = await Task.WhenAll(
            Enumerable.Range(0, 8)
                .Select(_ => Task.Run(() => document.RenderPage(0))));
        foreach (var render in renders)
        {
            await Bytes.AreEqual(render, reference);
        }
    }

    [Test]
    public async Task Properties()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        var properties = document.GetProperties();
        await Assert.That(properties).IsNotNull();
        await Assert.That(properties!.ContainsKey("Producer")).IsTrue();
    }

    [Test]
    public async Task LoadNullThrows()
    {
        await Assert.That(() => PdfiumDocument.Load((byte[]) null!)).Throws<ArgumentNullException>();
        await Assert.That(() => PdfiumDocument.Load((Stream) null!)).Throws<ArgumentNullException>();
        await Assert.That(() => PdfiumDocument.Load((string) null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task UndisposedDocumentReleasesItsSourceBytes()
    {
        var bytes = LoadWithoutDisposing();
        // The first collection queues the finalizer, which unpins the bytes; the second can
        // then reclaim them.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        await Assert.That(bytes.IsAlive).IsFalse();
    }

    // Not inlined, so nothing in the caller's frame keeps the document or its bytes alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference LoadWithoutDisposing()
    {
        var bytes = ProjectFiles.sample_pdf.ReadAllBytes();
        var document = PdfiumDocument.Load(bytes);
        // Leave a page and a form session open too: the finalizer has to close those first.
        _ = document.LoadPage(0);
        _ = document.LoadForm();
        return new(bytes);
    }

    [Test]
    public async Task InvalidPdfThrows()
    {
        var exception = await Assert.That(() => PdfiumDocument.Load("not a pdf"u8.ToArray()))
            .Throws<PdfiumException>();
        await Assert.That(exception!.Message).Contains("not a PDF");
    }

    [Test]
    public async Task PageIndexOutOfRangeThrows() =>
        await Assert.That(() =>
            {
                using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
                document.RenderPage(5);
            })
            .Throws<ArgumentOutOfRangeException>();

    // US Letter at 2400 dpi overflows a 32 bit byte count to a negative value; at 3400 dpi it
    // wraps back round to a small positive one.
    [Test]
    [Arguments(2400)]
    [Arguments(3400)]
    [Arguments(1_000_000)]
    public async Task OversizedRenderThrows(double dpi)
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        await Assert.That(() => document.RenderPage(0, dpi)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(double.NegativeInfinity)]
    [Arguments(0)]
    public async Task NonFiniteOrNonPositiveDpiThrows(double dpi)
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        var options = new RenderOptions
        {
            Dpi = dpi
        };
        await Assert.That(() => document.RenderPage(0, dpi)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => document.RenderPage(0, options)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => document.RenderRegion(0, new(0, 0, 100, 100), options)).Throws<ArgumentOutOfRangeException>();
        // RenderPages renders in parallel, but must still surface the error itself rather
        // than an AggregateException.
        await Assert.That(() => document.RenderPages(dpi)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task RenderPagesMatchesRenderPage()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.multi_page_pdf);
        var pages = document.RenderPages();
        await Assert.That(pages.Count).IsEqualTo(document.PageCount);
        for (var index = 0; index < pages.Count; index++)
        {
            await Bytes.AreEqual(pages[index], document.RenderPage(index));
        }
    }

    // Text on a white page is all gray, so it is written as a one channel image. A colored or
    // transparent background needs the full RGBA image.
    [Test]
    public async Task GrayPageEncodesAsGrayscale()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        await Assert.That(ReadColorType(document.RenderPage(0))).IsEqualTo((byte) 0);

        var colored = new RenderOptions
        {
            Background = new(255, 0, 0, 255)
        };
        await Assert.That(ReadColorType(document.RenderPage(0, colored))).IsEqualTo((byte) 6);

        var transparent = new RenderOptions
        {
            Background = new(255, 255, 255, 0)
        };
        await Assert.That(ReadColorType(document.RenderPage(0, transparent))).IsEqualTo((byte) 6);
    }

    // The color type is the tenth byte of the IHDR data, which starts at offset 16.
    static byte ReadColorType(byte[] png) =>
        png[25];

    [Test]
    public async Task NonFiniteClipThrows()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        await Assert.That(() => document.RenderRegion(0, new(double.NaN, 0, 100, 100))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => document.RenderRegion(0, new(0, 0, double.PositiveInfinity, 100))).Throws<ArgumentOutOfRangeException>();
    }

    // Large enough that both dimensions saturate, which wrapped the old 64 bit byte count.
    [Test]
    public async Task SaturatedRenderSizeThrows()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        await Assert.That(() => document.RenderPage(0, 1e300)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task OversizedRegionThrows()
    {
        using var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        var options = new RenderOptions
        {
            Dpi = 3400
        };
        await Assert.That(() => document.RenderRegion(0, new(0, 0, 612, 792), options))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task DisposedThrows()
    {
        var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        document.Dispose();
        await Assert.That(() => document.RenderPage(0)).Throws<ObjectDisposedException>();
    }

    [Test]
    public async Task DisposeDuringUseOnAnotherThread()
    {
        for (var iteration = 0; iteration < 20; iteration++)
        {
            var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
            // Disposed only once the reader is calling in, so the two really overlap rather
            // than the reader starting after Dispose has finished.
            var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reader = Task.Run(() =>
            {
                try
                {
                    while (true)
                    {
                        document.GetPageSize(0);
                        reading.TrySetResult();
                    }
                }
                catch (ObjectDisposedException)
                {
                    // The only acceptable way for a call to lose the race with Dispose.
                }
            });
            await reading.Task;
            document.Dispose();
            await reader;
        }
    }

    [Test]
    public async Task DisposingDocumentClosesOpenPagesAndForms()
    {
        var document = PdfiumDocument.Load(ProjectFiles.sample_pdf);
        var form = document.LoadForm();
        var page = document.LoadPage(0);
        document.Dispose();

        await Assert.That(page.GetText).Throws<ObjectDisposedException>();
        await Assert.That(() => form.SetHighlight(new(255, 255, 0, 100))).Throws<ObjectDisposedException>();
        // Already closed by the document, so these must not reach PDFium again.
        page.Dispose();
        form.Dispose();
    }

    static (int width, int height) ReadPngSize(byte[] png)
    {
        // IHDR data starts at offset 16: 8 byte signature + 4 byte length + 4 byte type
        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        return (width, height);
    }
}
