namespace Morph.PDFium;

public sealed partial class PdfPage
{
    /// <summary>
    /// The page's clockwise display rotation. Setting it changes how the page renders and
    /// reports its <see cref="Size"/>. Persist the change with <see cref="PdfiumDocument.Save(SaveFlags,int?)"/>.
    /// </summary>
    public PageRotation Rotation
    {
        get
        {
            lock (PdfiumNative.Sync)
            {
                var page = ValidHandle();
                return (PageRotation) PdfiumNative.FPDFPage_GetRotation(page);
            }
        }
        set
        {
            lock (PdfiumNative.Sync)
            {
                var page = ValidHandle();
                PdfiumNative.FPDFPage_SetRotation(page, (int) value);
            }
        }
    }

    /// <summary>
    /// The page's <paramref name="box"/> in points, exactly as the page stores it (so not
    /// necessarily normalised), or null when the page has no such entry, in which case the
    /// box's default applies (see <see cref="PageBox"/>). Only the page's own dictionary is
    /// read: a media or crop box the page inherits from its page-tree parent also gives null,
    /// though it still sizes the page. <see cref="PdfPage.GetBoundingBox"/> gives the visible
    /// area the page actually has, its media box clipped to its crop box, inherited or not.
    /// </summary>
    public PdfRectangle? GetBox(PageBox box)
    {
        ValidateBox(box);
        lock (PdfiumNative.Sync)
        {
            var page = ValidHandle();
            float left, bottom, right, top;
            var found = box switch
            {
                PageBox.Media => PdfiumNative.FPDFPage_GetMediaBox(page, out left, out bottom, out right, out top),
                PageBox.Crop => PdfiumNative.FPDFPage_GetCropBox(page, out left, out bottom, out right, out top),
                PageBox.Bleed => PdfiumNative.FPDFPage_GetBleedBox(page, out left, out bottom, out right, out top),
                PageBox.Trim => PdfiumNative.FPDFPage_GetTrimBox(page, out left, out bottom, out right, out top),
                _ => PdfiumNative.FPDFPage_GetArtBox(page, out left, out bottom, out right, out top)
            };
            if (!found)
            {
                return null;
            }

            return new PdfRectangle(left, bottom, right, top);
        }
    }

    /// <summary>
    /// Sets the page's <paramref name="box"/>, in points. Changing the media or crop box
    /// changes the page's <see cref="Size"/> and what renders. PDF stores boxes as 32-bit
    /// floats, so the values are rounded to those. Persist the change with
    /// <see cref="PdfiumDocument.Save(SaveFlags,int?)"/>.
    /// </summary>
    public void SetBox(PageBox box, PdfRectangle rectangle)
    {
        ValidateBox(box);
        if (!double.IsFinite(rectangle.Left) ||
            !double.IsFinite(rectangle.Bottom) ||
            !double.IsFinite(rectangle.Right) ||
            !double.IsFinite(rectangle.Top))
        {
            throw new ArgumentOutOfRangeException(nameof(rectangle), rectangle, "Every edge of the box must be a finite number.");
        }

        var left = (float) rectangle.Left;
        var bottom = (float) rectangle.Bottom;
        var right = (float) rectangle.Right;
        var top = (float) rectangle.Top;
        lock (PdfiumNative.Sync)
        {
            var page = ValidHandle();
            switch (box)
            {
                case PageBox.Media:
                    PdfiumNative.FPDFPage_SetMediaBox(page, left, bottom, right, top);
                    break;
                case PageBox.Crop:
                    PdfiumNative.FPDFPage_SetCropBox(page, left, bottom, right, top);
                    break;
                case PageBox.Bleed:
                    PdfiumNative.FPDFPage_SetBleedBox(page, left, bottom, right, top);
                    break;
                case PageBox.Trim:
                    PdfiumNative.FPDFPage_SetTrimBox(page, left, bottom, right, top);
                    break;
                default:
                    PdfiumNative.FPDFPage_SetArtBox(page, left, bottom, right, top);
                    break;
            }
        }
    }

    static void ValidateBox(PageBox box)
    {
        if (box is < PageBox.Media or > PageBox.Art)
        {
            throw new ArgumentOutOfRangeException(nameof(box), box, "Unknown page box.");
        }
    }

    /// <summary>The number of page objects (text, paths, images, ...) on the page.</summary>
    public int ObjectCount
    {
        get
        {
            lock (PdfiumNative.Sync)
            {
                var page = ValidHandle();
                return PdfiumNative.FPDFPage_CountObjects(page);
            }
        }
    }

    /// <summary>Whether the page contains any transparent content.</summary>
    public bool HasTransparency()
    {
        lock (PdfiumNative.Sync)
        {
            var page = ValidHandle();
            return PdfiumNative.FPDFPage_HasTransparency(page);
        }
    }

    /// <summary>
    /// Flattens annotations and form fields into the page content stream. Returns false when
    /// there was nothing to flatten. Persist the result with <see cref="PdfiumDocument.Save(SaveFlags,int?)"/>.
    /// Every annotation is removed from the page in the process. Those with an appearance are
    /// drawn into the content first; those without one, link annotations included, are simply
    /// dropped, so the page's links stop working.
    /// </summary>
    public bool Flatten(bool forPrinting = false)
    {
        lock (PdfiumNative.Sync)
        {
            var page = ValidHandle();
            GeneratePendingContent();
            var result = PdfiumNative.FPDFPage_Flatten(page, forPrinting ? PdfiumNative.FlatPrint : PdfiumNative.FlatNormalDisplay);
            if (result == 0)
            {
                throw new PdfiumException($"Failed to flatten page {Index}");
            }

            // 1 == flattened, 2 == nothing to do.
            if (result != 1)
            {
                return false;
            }

            // PDFium rewrites the page's stored content but leaves this open handle holding
            // the page as it was before. Editing through it would regenerate the content
            // from that stale copy and silently drop what was just flattened, so swap it for
            // a freshly loaded one. A page deleted from its document cannot be reloaded.
            if (Index >= 0)
            {
                CloseText();
                PdfiumNative.FPDF_ClosePage(handle);
                ObjectGeneration++;
                handle = PdfiumNative.FPDF_LoadPage(DocumentHandle, Index);
                if (handle == IntPtr.Zero)
                {
                    throw new PdfiumException($"Failed to reload page {Index} after flattening");
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Regenerates the page content stream after edits. <see cref="AddText"/> and
    /// <see cref="AddRectangle"/> arrange this themselves, so calling it is only needed to
    /// force the regeneration early.
    /// </summary>
    public void GenerateContent()
    {
        lock (PdfiumNative.Sync)
        {
            var page = ValidHandle();
            if (!PdfiumNative.FPDFPage_GenerateContent(page))
            {
                throw new PdfiumException($"Failed to generate content for page {Index}");
            }

            contentPending = false;
        }
    }

    // Caller must hold PdfiumNative.Sync. Regenerates the content stream if an edit left it
    // out of date; a no-op otherwise.
    internal void GeneratePendingContent()
    {
        if (!contentPending)
        {
            return;
        }

        if (!PdfiumNative.FPDFPage_GenerateContent(handle))
        {
            throw new PdfiumException($"Failed to regenerate content for page {Index}");
        }

        contentPending = false;
    }
}
