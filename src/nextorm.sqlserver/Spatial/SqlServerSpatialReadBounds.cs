using System.Buffers.Binary;

namespace NextORM.SqlServer;

/// <summary>Checks the supported linear SQL Server spatial wire structure before NTS allocates.</summary>
internal static class SqlServerSpatialReadBounds
{
    internal const int MaxBytes = 16 * 1024 * 1024;
    private const int MaxObjects = 65_536;
    private const int MaxDepth = 128;
    private const int FigureSize = 5;
    private const int ShapeSize = 9;

    internal static int ValidateLength(long length)
    {
        if (length is < 6 or > MaxBytes)
            throw new FormatException("SQL Server spatial data length is outside the supported range.");
        return (int)length;
    }

    internal static void Validate(ReadOnlySpan<byte> bytes)
    {
        ValidateLength(bytes.Length);
        var version = bytes[4];
        var flags = bytes[5];
        if (ReadInt(bytes) < 0 || version is not (1 or 2) || (flags & ~0x3f) != 0
            || (version == 1 && (flags & 0x20) != 0))
            throw InvalidStructure();

        var rest = bytes[6..];
        var stride = 16 + ((flags & 1) != 0 ? 8 : 0) + ((flags & 2) != 0 ? 8 : 0);
        switch (flags & 0x18)
        {
            case 8 when rest.Length == stride:
            case 16 when rest.Length == 2 * stride:
                return;
            case 0:
                break;
            default:
                throw InvalidStructure();
        }

        var points = TakeCount(ref rest);
        Take(ref rest, points, stride);
        var figureCount = TakeCount(ref rest);
        if (figureCount > MaxObjects)
            throw InvalidStructure();
        var figures = Take(ref rest, figureCount, FigureSize);
        var shapeCount = TakeCount(ref rest);
        if (shapeCount is < 1 or > MaxObjects)
            throw InvalidStructure();
        var shapes = Take(ref rest, shapeCount, ShapeSize);
        if (!rest.IsEmpty || ((points == 0) != (figureCount == 0)))
            throw InvalidStructure();

        var previousPoint = -1;
        for (var i = 0; i < figureCount; i++)
        {
            var figure = figures[(i * FigureSize)..];
            var point = ReadInt(figure[1..]);
            if ((version == 1 ? figure[0] > 2 : figure[0] != 1)
                || (i == 0 && point != 0) || point <= previousPoint || point >= points)
                throw InvalidStructure();
            previousPoint = point;
        }

        var nextFigure = figureCount;
        for (var i = shapeCount - 1; i >= 0; i--)
        {
            var shape = shapes[(i * ShapeSize)..];
            var parent = ReadInt(shape);
            var firstFigure = ReadInt(shape[4..]);
            var kind = shape[8];
            if (kind is < 1 or > 7 || (i == 0 ? parent != -1 : parent < 0 || parent >= i)
                || firstFigure < -1 || firstFigure >= nextFigure || (kind >= 4 && firstFigure != -1))
                throw InvalidStructure();

            if (i != 0)
            {
                var parentKind = shapes[(parent * ShapeSize) + 8];
                if (parentKind != 7 && (parentKind is < 4 or > 6 || kind != parentKind - 3))
                    throw InvalidStructure();
                ValidateDepth(shapes, parent);
            }

            if (firstFigure == -1)
                continue;

            var count = nextFigure - firstFigure;
            if (kind is 1 or 2 && count != 1)
                throw InvalidStructure();
            for (var j = firstFigure; j < nextFigure; j++)
            {
                var start = ReadInt(figures[((j * FigureSize) + 1)..]);
                var end = j + 1 == figureCount ? points : ReadInt(figures[(((j + 1) * FigureSize) + 1)..]);
                var coordinateCount = end - start;
                if (kind == 1 && coordinateCount != 1 || kind == 2 && coordinateCount < 2
                    || kind == 3 && coordinateCount < 4)
                    throw InvalidStructure();
            }
            nextFigure = firstFigure;
        }

        if (nextFigure != 0)
            throw InvalidStructure();
    }

    private static void ValidateDepth(ReadOnlySpan<byte> shapes, int parent)
    {
        var depth = 0;
        while (parent != -1)
        {
            if (++depth > MaxDepth)
                throw InvalidStructure();
            var next = ReadInt(shapes[(parent * ShapeSize)..]);
            if (next < -1 || next >= parent)
                throw InvalidStructure();
            parent = next;
        }
    }

    private static int TakeCount(ref ReadOnlySpan<byte> bytes) => ReadInt(Take(ref bytes, 1, sizeof(int)));

    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> bytes, int count, int width)
    {
        if (count < 0 || count > bytes.Length / width)
            throw InvalidStructure();
        var length = count * width;
        var result = bytes[..length];
        bytes = bytes[length..];
        return result;
    }

    private static int ReadInt(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt32LittleEndian(bytes);

    private static FormatException InvalidStructure() => new("SQL Server spatial data has an invalid or unsupported structure.");
}
