using Microsoft.Data.SqlClient;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace NextORM.SqlServer;

internal static class SqlServerSpatialCodec
{
    internal static byte[] Write(Geometry value, bool isGeography)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.SRID < 0)
            throw new ArgumentOutOfRangeException(nameof(value), "A spatial value must specify a nonnegative SQL Server SRID.");

        return new SqlServerBytesWriter { IsGeography = isGeography }.Write(value);
    }

    internal static Geometry Read(byte[] bytes, bool isGeography)
    {
        SqlServerSpatialReadBounds.Validate(bytes);
        return new SqlServerBytesReader { IsGeography = isGeography }.Read(bytes);
    }

    // Native geography stores latitude first. Reading the figure hierarchy as geometry preserves
    // the first ring as the shell without planar reclassification by its winding direction.
    internal static Geometry ReadGeography(byte[] bytes)
    {
        var geometry = Read(bytes, isGeography: false);
        geometry.Apply(SwapCoordinates.Instance);
        return geometry;
    }

    private sealed class SwapCoordinates : ICoordinateSequenceFilter
    {
        internal static readonly SwapCoordinates Instance = new();
        public bool Done => false;
        public bool GeometryChanged => true;

        public void Filter(CoordinateSequence sequence, int index)
        {
            var x = sequence.GetX(index);
            sequence.SetX(index, sequence.GetY(index));
            sequence.SetY(index, x);
        }
    }

    internal static SqlServerGeometry? ReadGeometry(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : new SqlServerGeometry(ReadBounded(reader, ordinal));

    internal static SqlServerGeography? ReadGeography(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : new SqlServerGeography(ReadBounded(reader, ordinal));

    private static byte[] ReadBounded(SqlDataReader reader, int ordinal)
    {
        var length = reader.GetBytes(ordinal, 0, null, 0, 0);
        var bytes = new byte[SqlServerSpatialReadBounds.ValidateLength(length)];
        if (reader.GetBytes(ordinal, 0, bytes, 0, bytes.Length) != bytes.Length)
            throw new FormatException("SQL Server spatial data ended before its declared length.");

        SqlServerSpatialReadBounds.Validate(bytes);
        return bytes;
    }
}
