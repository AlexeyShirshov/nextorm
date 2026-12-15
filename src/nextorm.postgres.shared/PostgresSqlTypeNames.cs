namespace NextORM.Postgres;

// SQL names are independent of driver type IDs.
internal static class PostgresSqlTypeNames
{
    internal static string RangeNameFor(Type boundType) => boundType switch
    {
        var type when type == typeof(int) => "int4range",
        var type when type == typeof(long) => "int8range",
        var type when type == typeof(decimal) => "numrange",
        var type when type == typeof(DateTime) => "tsrange",
        var type when type == typeof(DateTimeOffset) => "tstzrange",
        var type when type == typeof(DateOnly) => "daterange",
        _ => throw new NotSupportedException($"The CLR type {boundType} has no PostgreSQL range type.")
    };

    internal static string MultirangeNameFor(Type boundType) => boundType switch
    {
        var type when type == typeof(int) => "int4multirange",
        var type when type == typeof(long) => "int8multirange",
        var type when type == typeof(decimal) => "nummultirange",
        var type when type == typeof(DateTime) => "tsmultirange",
        var type when type == typeof(DateTimeOffset) => "tstzmultirange",
        var type when type == typeof(DateOnly) => "datemultirange",
        _ => throw new NotSupportedException($"The CLR type {boundType} has no PostgreSQL multirange type.")
    };
}
