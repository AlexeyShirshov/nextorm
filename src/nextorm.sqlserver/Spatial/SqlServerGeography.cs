using System.Buffers.Binary;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace NextORM.SqlServer;

/// <summary>A SQL Server <c>geography</c> value, serialized independently of its source geometry.</summary>
public sealed class SqlServerGeography
{
    private readonly byte[] _bytes;
    private readonly bool _isNative;

    /// <summary>Creates a spatial value from a NetTopologySuite geometry and its SRID.</summary>
    public SqlServerGeography(Geometry value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentOutOfRangeException.ThrowIfNegative(value.SRID);
        Srid = value.SRID;
        _bytes = new WKBWriter().Write(value);
    }

    internal SqlServerGeography(byte[] bytes)
    {
        _bytes = bytes;
        _isNative = true;
        Srid = BinaryPrimitives.ReadInt32LittleEndian(bytes);
    }

    /// <summary>Gets the spatial reference identifier.</summary>
    public int Srid { get; }

    /// <summary>Returns a new NetTopologySuite geometry representing this value.</summary>
    public Geometry ToGeometry()
    {
        if (_isNative)
            return SqlServerSpatialCodec.ReadGeography(_bytes);

        var geometry = new WKBReader().Read(_bytes);
        geometry.SRID = Srid;
        return geometry;
    }

    internal byte[] ToParameterBytes()
    {
        var wkb = _isNative ? new WKBWriter().Write(ToGeometry()) : _bytes;
        var result = new byte[sizeof(int) + wkb.Length];
        BinaryPrimitives.WriteInt32BigEndian(result, Srid);
        wkb.CopyTo(result, sizeof(int));
        return result;
    }
}
