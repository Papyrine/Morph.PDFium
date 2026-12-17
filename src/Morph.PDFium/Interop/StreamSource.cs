/// <summary>
/// Feeds PDFium a document from a seekable <see cref="Stream"/> through FPDF_FILEACCESS, so
/// only the parts PDFium asks for are read. The FPDF_FILEACCESS lives in native memory, since
/// PDFium keeps its address for the document's lifetime; its param slot holds a GCHandle back
/// to this object. All callbacks run on threads holding <c>PdfiumNative.Sync</c>.
/// </summary>
sealed unsafe class StreamSource :
    IDisposable
{
    Stream stream;
    long origin;
    bool leaveOpen;
    GCHandle self;
    PdfiumNative.FileAccess* access;

    public StreamSource(Stream stream, bool leaveOpen)
    {
        this.stream = stream;
        this.leaveOpen = leaveOpen;
        // The document starts where the stream is now, matching Load(Stream).
        origin = stream.Position;
        var length = Math.Max(0, stream.Length - origin);
        // FPDF_FILEACCESS takes an unsigned long length and positions, which are 32 bit on Windows.
        if (OperatingSystem.IsWindows() && length > uint.MaxValue)
        {
            throw new ArgumentException("A stream over 4 GiB can't be read on demand on Windows.", nameof(stream));
        }

        self = GCHandle.Alloc(this);
        access = (PdfiumNative.FileAccess*) NativeMemory.Alloc((nuint) sizeof(PdfiumNative.FileAccess));
        access->FileLength = (nuint) length;
        access->GetBlock = (IntPtr) (delegate* unmanaged[Cdecl]<IntPtr, nuint, byte*, nuint, int>) &GetBlock;
        access->Param = GCHandle.ToIntPtr(self);
    }

    public PdfiumNative.FileAccess* Access => access;

    /// <summary>The first exception the stream threw while PDFium was reading, if any.</summary>
    public ExceptionDispatchInfo? Error { get; private set; }

    // position and size are `unsigned long`: the low 32 bits are all PDFium sets on Windows,
    // where the upper half of the register is undefined, so they are masked there.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static int GetBlock(IntPtr param, nuint position, byte* buffer, nuint size)
    {
        if (GCHandle.FromIntPtr(param).Target is not StreamSource source)
        {
            return 0;
        }

        if (OperatingSystem.IsWindows())
        {
            position &= uint.MaxValue;
            size &= uint.MaxValue;
        }

        try
        {
            var stream = source.stream;
            stream.Position = source.origin + (long) position;
            stream.ReadExactly(new(buffer, checked((int) size)));
            return 1;
        }
        catch (Exception exception)
        {
            // Exceptions must not cross the native boundary: report failure to PDFium and keep
            // the exception for the caller.
            source.Error ??= ExceptionDispatchInfo.Capture(exception);
            return 0;
        }
    }

    public void Dispose()
    {
        if (access != null)
        {
            NativeMemory.Free(access);
            access = null;
        }

        if (self.IsAllocated)
        {
            self.Free();
        }

        if (!leaveOpen)
        {
            stream.Dispose();
        }
    }
}
