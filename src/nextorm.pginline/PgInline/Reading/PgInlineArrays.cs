using global::PgInline;

namespace NextORM.Postgres;

internal static class PgInlineArrays
{
    internal static readonly PgCodec<PgArray<int>> Int32 = Create(1007, "_int4", PgCodecs.Int32);
    internal static readonly PgCodec<PgArray<long>> Int64 = Create(1016, "_int8", PgCodecs.Int64);
    internal static readonly PgCodec<PgArray<string>> Text = Create(1009, "_text", PgCodecs.Text);
    internal static readonly PgCodec<PgArray<string>> Varchar = Create(1015, "_varchar", PgCodecs.Varchar);

    internal static PgCodec<PgArray<T>> Create<T>(uint oid, string name, PgCodec<T> element) =>
        PgCodecs.Array(new PgTypeInfo(oid, "pg_catalog", name, PgTypeKind.Array,
            element.TypeOid, 0, 0, ',', 0, 0, 0, 0), element);

    internal static PgParameter Bind<T>(PgCodec<PgArray<T>> codec, Array array)
    {
        var dimensions = new PgArrayDimension[array.Rank];
        var standardClrBounds = true;
        for (var i = 0; i < dimensions.Length; i++)
            standardClrBounds &= array.GetLowerBound(i) == 0;
        if (array.Length == 0 && (array.Rank != 1 || !standardClrBounds))
            throw new NotSupportedException("PostgreSQL empty arrays cannot preserve rectangular dimensions or nonstandard bounds.");
        for (var i = 0; i < dimensions.Length; i++)
            dimensions[i] = new(array.GetLength(i), standardClrBounds ? 1 : array.GetLowerBound(i));

        var elements = new PgValue<T>[array.Length];
        var index = 0;
        foreach (var item in array)
            elements[index++] = item is null ? default : new PgValue<T>((T)item);

        return PgParameter.From(codec, new PgArray<T>(array.Length == 0 ? [] : dimensions, elements));
    }

    internal static bool SupportsProjection(Type type) =>
        type.IsArray && type.GetElementType() is { } element
        && (element == typeof(int) || element == typeof(int?) || element == typeof(long)
            || element == typeof(long?) || element == typeof(string));

    internal static object Project<T>(PgArray<T> array, Type? target)
    {
        if (target == typeof(PgArray<T>))
            return array;

        var rank = Math.Max(1, array.Rank);
        var element = target?.GetElementType() ?? typeof(T);
        var nonstandardBounds = array.Dimensions.Any(static d => d.LowerBound != 1);
        var hasNull = array.Values.Any(static value => !value.HasValue);
        if (target is null && (nonstandardBounds || (typeof(T).IsValueType && hasNull)))
            return array;
        if (nonstandardBounds)
            throw new InvalidCastException($"The PgInline array has nonstandard lower bounds that cannot be projected into {target}.");
        if (target is not null && (target.GetArrayRank() != rank
            || (Nullable.GetUnderlyingType(element) ?? element) != typeof(T)))
            throw new InvalidCastException($"The PgInline array shape or element type does not match {target}.");
        if (hasNull && element.IsValueType && Nullable.GetUnderlyingType(element) is null)
            throw new InvalidCastException($"The PgInline array contains NULL elements that cannot be projected into {target}.");

        if (rank == 1)
        {
            var vector = Array.CreateInstance(element, array.Count);
            for (var i = 0; i < array.Count; i++)
                if (array.Values[i].HasValue)
                    vector.SetValue(array.Values[i].Value, i);
            return vector;
        }

        var lengths = array.Dimensions.Select(static d => d.Length).ToArray();
        var matrix = Array.CreateInstance(element, lengths);
        var indices = new int[rank];
        foreach (var item in array.Values)
        {
            if (item.HasValue)
                matrix.SetValue(item.Value, indices);
            for (var i = rank - 1; i >= 0; i--)
            {
                if (++indices[i] < lengths[i])
                    break;
                indices[i] = 0;
            }
        }
        return matrix;
    }
}
