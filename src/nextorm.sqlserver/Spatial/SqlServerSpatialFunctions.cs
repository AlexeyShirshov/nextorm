using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>SQL Server spatial operations for query expressions.</summary>
public static class SqlServerSpatialFunctions
{
    /// <summary>Returns the distance between the operands. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STDistance")]
    public static double? Distance(this SqlServerGeometry? left, SqlServerGeometry? right) => throw QueryOnly();

    /// <summary>Tests whether the operands intersect. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STIntersects")]
    public static bool? Intersects(this SqlServerGeometry? left, SqlServerGeometry? right) => throw QueryOnly();

    /// <summary>Tests whether the left operand contains the right operand. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STContains")]
    public static bool? Contains(this SqlServerGeometry? left, SqlServerGeometry? right) => throw QueryOnly();

    /// <summary>Tests whether the left operand is within the right operand. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STWithin")]
    public static bool? Within(this SqlServerGeometry? left, SqlServerGeometry? right) => throw QueryOnly();

    /// <summary>Returns the distance between the operands. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STDistance")]
    public static double? Distance(this SqlServerGeography? left, SqlServerGeography? right) => throw QueryOnly();

    /// <summary>Tests whether the operands intersect. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STIntersects")]
    public static bool? Intersects(this SqlServerGeography? left, SqlServerGeography? right) => throw QueryOnly();

    /// <summary>Tests whether the left operand contains the right operand. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STContains")]
    public static bool? Contains(this SqlServerGeography? left, SqlServerGeography? right) => throw QueryOnly();

    /// <summary>Tests whether the left operand is within the right operand. This method is only supported in a query expression.</summary>
    [SqlServerSpatialMethod("STWithin")]
    public static bool? Within(this SqlServerGeography? left, SqlServerGeography? right) => throw QueryOnly();

    private static InvalidOperationException QueryOnly() => new("SQL Server spatial methods can only be used in a translated query.");
}
