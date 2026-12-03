using System.Buffers.Binary;
using NetTopologySuite.Geometries;

namespace NextORM.SqlServer;

/// <summary>A SQL Server <c>geometry</c> value, serialized independently of its source geometry.</summary>
public sealed class SqlServerGeometry
{
    /// <summary>Creates a spatial value from a NetTopologySuite geometry and its SRID.</summary>
    public SqlServerGeometry(Geometry value) : this(SqlServerSpatialCodec.Write(value, isGeography: false))
    {
    }

    internal SqlServerGeometry(byte[] bytes) => Bytes = bytes;

    internal byte[] Bytes { get; }

    /// <summary>Gets the spatial reference identifier.</summary>
    public int Srid => BinaryPrimitives.ReadInt32LittleEndian(Bytes);

    /// <summary>Returns a new NetTopologySuite geometry representing this value.</summary>
    public Geometry ToGeometry() => SqlServerSpatialCodec.Read(Bytes, isGeography: false);
}
