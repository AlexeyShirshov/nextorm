using System.Collections.Frozen;

namespace NextORM.Postgres;

/// <summary>
/// Resolves the PostgreSQL range and multirange <em>type names</em> for a CLR bound type: the
/// driver-free half of the range mapping the dialect renders SQL with. The matching
/// <c>NpgsqlDbType</c> parameter types are a driver property and stay with the connected
/// provider (<c>PostgresRangeTypes</c> in <c>nextorm.postgres</c>, which carries the same bound
/// types); the type names themselves are engine facts both halves must agree on.
/// </summary>
internal static class PostgresRangeTypeNames
{
    private static readonly FrozenDictionary<Type, string> Types =
        new Dictionary<Type, string>
        {
            [typeof(int)] = "int4range",
            [typeof(long)] = "int8range",
            [typeof(decimal)] = "numrange",
            [typeof(DateTime)] = "tsrange",
            [typeof(DateTimeOffset)] = "tstzrange",
            [typeof(DateOnly)] = "daterange"
        }.ToFrozenDictionary();

    /// <summary>Returns the PostgreSQL range type name for the given bound type.</summary>
    /// <param name="boundType">The CLR bound type of the range.</param>
    /// <returns>The PostgreSQL type name (for example <c>int4range</c>).</returns>
    /// <exception cref="NotSupportedException">The bound type has no PostgreSQL range type.</exception>
    public static string NameFor(Type boundType) =>
        Types.TryGetValue(boundType, out var entry)
            ? entry
            : throw new NotSupportedException($"The CLR type {boundType} has no PostgreSQL range type.");

    private static readonly FrozenDictionary<Type, string> MultirangeTypes =
        new Dictionary<Type, string>
        {
            [typeof(int)] = "int4multirange",
            [typeof(long)] = "int8multirange",
            [typeof(decimal)] = "nummultirange",
            [typeof(DateTime)] = "tsmultirange",
            [typeof(DateTimeOffset)] = "tstzmultirange",
            [typeof(DateOnly)] = "datemultirange"
        }.ToFrozenDictionary();

    /// <summary>Returns the PostgreSQL multirange type name for the given bound type.</summary>
    /// <param name="boundType">The CLR bound type of the multirange.</param>
    /// <returns>The PostgreSQL type name (for example <c>int4multirange</c>).</returns>
    /// <exception cref="NotSupportedException">The bound type has no PostgreSQL multirange type.</exception>
    public static string MultirangeNameFor(Type boundType) =>
        MultirangeTypes.TryGetValue(boundType, out var entry)
            ? entry
            : throw new NotSupportedException($"The CLR type {boundType} has no PostgreSQL multirange type.");
}
