/// <summary>Mirrors the native FS_MATRIX struct ([a b c d e f] transform).</summary>
[StructLayout(LayoutKind.Sequential)]
struct FsMatrix
{
    public float A;
    public float B;
    public float C;
    public float D;
    public float E;
    public float F;

    public static readonly FsMatrix Identity = new()
    {
        A = 1,
        D = 1
    };

    // The map that applies first and then second.
    public static FsMatrix Concat(FsMatrix first, FsMatrix second) =>
        new()
        {
            A = first.A * second.A + first.B * second.C,
            B = first.A * second.B + first.B * second.D,
            C = first.C * second.A + first.D * second.C,
            D = first.C * second.B + first.D * second.D,
            E = first.E * second.A + first.F * second.C + second.E,
            F = first.E * second.B + first.F * second.D + second.F
        };

    public static (double X, double Y) Map(FsMatrix matrix, double x, double y) =>
        (matrix.A * x + matrix.C * y + matrix.E, matrix.B * x + matrix.D * y + matrix.F);

    // The upright box around the rectangle once the matrix maps it.
    public static PdfRectangle MapBox(FsMatrix matrix, double left, double bottom, double right, double top)
    {
        var (x1, y1) = Map(matrix, left, bottom);
        var (x2, y2) = Map(matrix, right, bottom);
        var (x3, y3) = Map(matrix, left, top);
        var (x4, y4) = Map(matrix, right, top);
        return new(
            Math.Min(Math.Min(x1, x2), Math.Min(x3, x4)),
            Math.Min(Math.Min(y1, y2), Math.Min(y3, y4)),
            Math.Max(Math.Max(x1, x2), Math.Max(x3, x4)),
            Math.Max(Math.Max(y1, y2), Math.Max(y3, y4)));
    }
}
