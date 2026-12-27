using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace NextORM.Core;

/// <summary>
/// Produces the compiled row mapper for a prepared command: builds the expression tree (via
/// <see cref="RowMaterializerBuilder"/>), compiles it and caches it by SQL text. Extracted from
/// <see cref="DataContext"/> (see docs/specs/design/solid-review.md, F1) because the work is provider-agnostic — the only
/// provider-specific part is how a column is read, and that is supplied as the <c>mapColumn</c>
/// delegate instead of an abstraction (there is no second consumer that would need one).
/// </summary>
internal static class RowMapperFactory
{
    private static readonly MethodInfo IsDBNullMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.IsDBNull))!;
    private static readonly MethodInfo GetValueMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetValue))!;
    private static readonly MethodInfo GetStreamMI = typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetStream))!;
    private static readonly MethodInfo GetTextReaderMI = typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetTextReader))!;
    private static readonly MethodInfo ToInt64MI = typeof(Convert).GetMethod(nameof(Convert.ToInt64), [typeof(object)])!;
    private static readonly MethodInfo Int64ToInt32MI = typeof(Convert).GetMethod(nameof(Convert.ToInt32), [typeof(long)])!;
    private static readonly MethodInfo GetInt64MI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetInt64))!;
    private static readonly MethodInfo FromStorageMI = typeof(DurationStorage).GetMethod(nameof(DurationStorage.FromStorage), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo ConvertFromProviderMI = typeof(IPropertyValueConverter).GetMethod(nameof(IPropertyValueConverter.ConvertFromProvider))!;
    private static readonly MethodInfo DynamicColumnsReadMI = typeof(DynamicColumns).GetMethod(nameof(DynamicColumns.Read))!;
    private static readonly MethodInfo GetFieldValueStringMI = typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetFieldValue))!.MakeGenericMethod(typeof(string));
    private static readonly MethodInfo JsonNodeParseMI = typeof(JsonNode).GetMethod(nameof(JsonNode.Parse), [typeof(string), typeof(JsonNodeOptions?), typeof(JsonDocumentOptions)])!;
    private static readonly ConcurrentDictionary<Type, MethodInfo?> TypedFromProviderMethods = new();

    /// <summary>
    /// <see cref="TimeOnlyProjectionReader.ReadNative(object?, string?)"/>: the single conversion point a
    /// <see cref="TimeOnly"/> column is read through, so the policy and the value domain are enforced in
    /// one place instead of in the compiled expression body.
    /// </summary>
    private static readonly MethodInfo TimeOnlyReadNativeMI = TimeOnlyProjectionReader.ReadNativeMethod;

    /// <summary>
    /// Default column accessor: typed getters only (no <c>GetValue</c>/boxing), with the ordinal baked
    /// in as a constant. Providers whose reader does not widen CLR types (SqlClient throws when a typed
    /// getter does not match the field type) substitute their own.
    /// </summary>
    /// <param name="column">The projected column being read.</param>
    /// <param name="param">The data-reader expression the accessor is built from.</param>
    /// <param name="supportsNativeDuration">
    /// When <see langword="false"/>, a <see cref="TimeSpan"/> column is read as its stored integer and
    /// converted with the column's <see cref="DurationUnit"/> (default <see cref="DurationUnit.Ticks"/>);
    /// when <see langword="true"/> the driver exposes the native duration type directly.
    /// </param>
    /// <param name="dialect">
    /// The active dialect, used to resolve a dialect-dependent converter (a JSON column whose storage is
    /// <see cref="JsonColumnStorage.Auto"/>) before reading. Ignored when the column has no converter.
    /// </param>
    /// <param name="timeOnlyRefusal">
    /// The context's <see cref="TimeOnly"/> policy: <see langword="null"/> when the provider has a verified
    /// native time-of-day reader, otherwise the refusal message. The default is
    /// <see cref="TimeOnlyProjectionReader.GenericRefusal"/>, never "supported", so an internal caller that
    /// cannot reach the context policy fails closed.
    /// </param>
    public static Expression MapColumn(SelectExpression column, Expression param, bool supportsNativeDuration = true, ISqlDialect? dialect = null, string? timeOnlyRefusal = TimeOnlyProjectionReader.GenericRefusal)
    {
        if (column.IsLobStreaming)
            throw new NotSupportedException(
                $"Column '{column.PropertyName}' is a streaming LOB column and cannot be materialized by the buffered row mapper; stream the row with ToAsyncEnumerable, or read a single LOB column with ToStream/ToTextReader instead.");

        var readType = column.ReaderType ?? column.PropertyType;
        var realType = Nullable.GetUnderlyingType(readType) ?? readType;

        var converter = ResolveConverter(column.Converter, dialect);
        if (converter is not null)
            return MapConvertedColumn(column, param, converter, dialect);

        Expression getter;
        if (column.IsWideCountNarrowed && realType == typeof(int))
        {
            // #148-B r3 A3′: a navigation Count()/property Count materialized as an int reads the wide
            // (bigint) scalar with GetInt64 and narrows it with a checked conversion. This is uniform
            // across providers and independent of the driver's GetInt32 widening policy (SQLite's
            // GetInt32 silently converts in range and throws out of range; some drivers may not), so an
            // out-of-range count always surfaces a top-level OverflowException.
            var raw = Expression.Call(param, GetInt64MI, Expression.Constant(column.Index));
            getter = Expression.Call(Int64ToInt32MI, raw);
        }
        else if (realType == typeof(TimeSpan) && !supportsNativeDuration)
        {
            // The provider keeps the duration in an integer column: read the boxed value, widen it to
            // long and reinterpret it in the declared unit.
            var unit = column.DurationUnit ?? DurationUnit.Ticks;
            var raw = Expression.Call(param, GetValueMI, Expression.Constant(column.Index));
            getter = Expression.Call(FromStorageMI, Expression.Call(ToInt64MI, raw), Expression.Constant(unit));
        }
        else if (realType == typeof(TimeOnly) && column.Converter is null)
        {
            // A time-of-day projection is read through one helper that enforces the provider policy and the
            // [00:00:00, 24:00:00) domain: the drivers expose the value as a native TimeOnly or TimeSpan,
            // and no other shape may be reinterpreted into a time. A refused provider throws here, while
            // the mapper is composed — before the nullable/default-on-null wrappers below could turn the
            // refusal into a "supported but null" projection.
            if (timeOnlyRefusal is not null)
                throw new NotSupportedException(timeOnlyRefusal);

            getter = Expression.Call(
                TimeOnlyReadNativeMI,
                Expression.Call(param, GetValueMI, Expression.Constant(column.Index)),
                Expression.Constant(null, typeof(string)));
        }
        else
        {
            getter = GetReaderAccessor(column, param, realType, dialect);
        }

        if (column.Nullable)
        {
            // The getter returns the underlying type (long for long?, string for string).
            // Only nullable value types need a Convert; reference types are already exact.
            Expression value = getter.Type == column.PropertyType
                ? getter
                : ArrayResultConverter.EmitConvert(getter, column.PropertyType);

            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                Expression.Constant(null, column.PropertyType),
                value);
        }

        if (column.DefaultOnNull)
        {
            // A non-nullable value projection from a *OrDefault scalar terminal: SQL NULL means the
            // subquery matched no row, so substitute default(T) instead of letting the getter throw.
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                Expression.Default(column.PropertyType),
                getter);
        }

        return getter;
    }

    private static IPropertyValueConverter? ResolveConverter(IPropertyValueConverter? converter, ISqlDialect? dialect)
        => converter is IJsonColumnConverter json && dialect is not null ? json.Resolve(dialect) : converter;

    private static Expression GetReaderAccessor(SelectExpression column, Expression param, Type readType, ISqlDialect? dialect)
    {
        if (readType == typeof(JsonObject) && dialect?.NativeJsonProviderType != typeof(JsonObject))
        {
            // Only a dialect that materializes its native JSON as System.Text.Json.Nodes.JsonObject
            // (ClickHouse) may read the typed accessor; elsewhere JsonObject is not a driver type, so
            // keep the provider-agnostic rejection the column mapper had before this branch existed
            // instead of emitting a GetFieldValue<JsonObject> a driver cannot satisfy.
            throw new NotSupportedException(
                $"Property '{column.PropertyName}' with index ({column.Index}) has type {readType} which is not supported");
        }

        if (readType == typeof(JsonNode))
        {
            // A bare System.Text.Json.Nodes.JsonNode is not a driver-readable type (Npgsql exposes
            // json/jsonb as JsonDocument/JsonElement): read the JSON text with the generic typed
            // getter and parse it with default options. Only the exact JsonNode type is special-cased;
            // declared JsonObject/JsonArray properties are not supported. Both MethodInfos are resolved
            // once into static fields, so a cached mapper performs no reflection per row.
            var text = Expression.Call(
                Expression.Convert(param, typeof(DbDataReader)),
                GetFieldValueStringMI,
                Expression.Constant(column.Index));
            return Expression.Call(
                JsonNodeParseMI,
                text,
                Expression.Constant(null, typeof(JsonNodeOptions?)),
                Expression.Constant(default(JsonDocumentOptions), typeof(JsonDocumentOptions)));
        }

        var method = column.GetReaderAccessorMethod(readType);
        var ordinal = Expression.Constant(column.Index);
        if (method.IsStatic)
        {
            // A typed accessor that is not expressible as a non-generic IDataRecord getter travels as a
            // non-generic static wrapper (SelectExpression.ReadFieldValue*) whose compile-time body calls
            // DbDataReader.GetFieldValue<T>; a static call keeps the instantiation out of the mapper.
            return Expression.Call(method, Expression.Convert(param, typeof(DbDataReader)), ordinal);
        }

        var accessor = method.DeclaringType == typeof(IDataRecord)
            ? param
            : Expression.Convert(param, method.DeclaringType!);
        return Expression.Call(accessor, method, ordinal);
    }

    private static Expression MapConvertedColumn(SelectExpression column, Expression param, IPropertyValueConverter converter, ISqlDialect? dialect)
    {
        var providerType = converter.ProviderType;
        var getter = GetReaderAccessor(column, param, providerType, dialect);
        var isDbNull = Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index));

        if (converter.ConvertsNulls)
        {
            // The converter owns the null policy: SQL NULL is passed through as the default provider value.
            Expression nullProviderValue = providerType.IsValueType
                ? Expression.Default(providerType)
                : Expression.Constant(null, providerType);
            return ConvertFromProvider(converter, Expression.Condition(isDbNull, nullProviderValue, getter), column.PropertyType);
        }

        var converted = ConvertFromProvider(converter, getter, column.PropertyType);

        if (column.Nullable)
            return Expression.Condition(isDbNull, Expression.Constant(null, column.PropertyType), converted);

        if (column.DefaultOnNull)
            return Expression.Condition(isDbNull, Expression.Default(column.PropertyType), converted);

        return converted;
    }

    private static Expression ConvertFromProvider(IPropertyValueConverter converter, Expression providerValue, Type modelType)
    {
        // Prefer the closed generic typed method so a value-type model is not boxed per row; fall back
        // to the interface bridge for a converter implemented directly against IPropertyValueConverter.
        var typedMethod = TypedFromProviderMethods.GetOrAdd(converter.GetType(), static type => ValueConverterReflection.GetFromProviderMethod(type));
        Expression call;
        if (typedMethod is not null && typedMethod.GetParameters()[0].ParameterType == providerValue.Type)
            call = Expression.Call(Expression.Constant(converter, typedMethod.DeclaringType!), typedMethod, providerValue);
        else
            call = Expression.Call(Expression.Constant(converter), ConvertFromProviderMI, Expression.Convert(providerValue, typeof(object)));

        return call.Type == modelType ? call : Expression.Convert(call, modelType);
    }

    /// <summary>
    /// Returns the compiled mapper for the command, building and caching it on a miss. The SQL text is
    /// already produced at the call site, so the cache key stays cheap (see <see cref="MapperCacheKey"/>).
    /// </summary>
    /// <param name="queryCommand">The prepared command whose projection is mapped.</param>
    /// <param name="sql">The rendered statement text, used as part of the cache key.</param>
    /// <param name="providerType">The concrete context type; its column-mapping policy is part of the cache key.</param>
    /// <param name="logger">The logger used to trace the compiled expression, or <see langword="null"/>.</param>
    /// <param name="mapColumn">The provider's column accessor factory, used for every non-streaming column.</param>
    /// <param name="streaming">
    /// When <see langword="true"/>, a column marked as a streaming LOB projection is read through the
    /// sequential-access <c>GetStream</c>/<c>GetTextReader</c> accessors instead of the buffered path.
    /// The flag is part of the cache key so a streaming mapper and a buffered mapper of the same shape
    /// never share an entry.
    /// </param>
    /// <param name="bypassCache">When true, neither reads from nor publishes to the mapper cache (uncached preparation).</param>
    /// <returns>The compiled row mapper.</returns>
    public static Func<IDataRecord, TResult> GetOrBuild<TResult>(
        QueryCommand queryCommand,
        string? sql,
        Type providerType,
        ILogger? logger,
        Func<SelectExpression, Expression, Expression> mapColumn,
        bool streaming = false,
        bool bypassCache = false)
    {
        var key = BuildKey(queryCommand, typeof(TResult), sql, providerType, streaming);
        var cache = MapperCache.ForColumns(queryCommand.SelectList, mapColumn.Target as DataContext);
        // #559 B-02 round 8: bypassCache is the uncached (U) preparation state — neither
        // reads from nor publishes to the mapper cache; the mapper is built locally.
        if (!bypassCache && cache.TryGet(key, out var cached))
        {
            RowMaterializerCounters.RecordHit(key);
            return (Func<IDataRecord, TResult>)cached;
        }

        RowMaterializerCounters.RecordBuild(key);
        var map = Build<TResult>(queryCommand, logger, mapColumn, streaming);
        if (!bypassCache)
            cache.Add(key, map);
        return map;
    }

    /// <summary>
    /// Returns a compiled mapper that materializes the command's runtime result type and boxes every row
    /// to <see cref="object"/>, so a non-generic <see cref="QueryCommand"/> can materialize rows for
    /// <c>JoinInto</c> stitching. The expression body is <c>RowMaterializerBuilder.Build(Type, ...)</c>
    /// wrapped in a box conversion, and the entry is cached under a key discriminated by
    /// <see cref="MapperCacheKey.Boxed"/> so it never collides with the typed mapper for the same shape.
    /// </summary>
    /// <param name="queryCommand">The prepared command whose projection is mapped.</param>
    /// <param name="resultType">The command's runtime result type.</param>
    /// <param name="sql">The rendered statement text, used as part of the cache key.</param>
    /// <param name="providerType">The concrete context type; its column-mapping policy is part of the cache key.</param>
    /// <param name="logger">The logger used to trace the compiled expression, or <see langword="null"/>.</param>
    /// <param name="mapColumn">The provider's column accessor factory.</param>
    /// <param name="streaming">Whether a streaming LOB projection is mapped.</param>
    /// <param name="bypassCache">When true, neither reads from nor publishes to the mapper cache (uncached preparation).</param>
    /// <returns>The compiled boxed row mapper.</returns>
    public static Func<IDataRecord, object?> GetOrBuildBoxed(
        QueryCommand queryCommand,
        Type resultType,
        string? sql,
        Type providerType,
        ILogger? logger,
        Func<SelectExpression, Expression, Expression> mapColumn,
        bool streaming = false,
        bool bypassCache = false)
    {
        var key = BuildKey(queryCommand, resultType, sql, providerType, streaming, boxed: true);
        var cache = MapperCache.ForColumns(queryCommand.SelectList, mapColumn.Target as DataContext);
        if (!bypassCache && cache.TryGet(key, out var cached))
        {
            RowMaterializerCounters.RecordHit(key);
            return (Func<IDataRecord, object?>)cached;
        }

        RowMaterializerCounters.RecordBuild(key);
        var map = BuildBoxed(queryCommand, resultType, logger, mapColumn, streaming);
        if (!bypassCache)
            cache.Add(key, map);
        return map;
    }

    /// <summary>
    /// Returns the compiled mapper for a mutation that returns rows (an <c>INSERT ... RETURNING</c>/
    /// <c>OUTPUT</c>), building and caching it on a miss. Unlike the query overload there is no
    /// <see cref="QueryCommand{TResult}"/>; the projection is carried by the caller as an explicit
    /// select list, so the same materialization path is reused.
    /// </summary>
    /// <typeparam name="TResult">The materialized row type.</typeparam>
    /// <param name="sql">The rendered statement text, used as part of the cache key.</param>
    /// <param name="providerType">The concrete context type; its column-mapping policy is part of the cache key.</param>
    /// <param name="selectList">The returned columns, in result-set order.</param>
    /// <param name="oneColumn">Whether the projection is a single scalar column.</param>
    /// <param name="mapColumn">The provider's column accessor factory.</param>
    /// <param name="bypassCache">When true, neither reads from nor publishes to the mapper cache (uncached preparation).</param>
    /// <returns>The compiled row mapper.</returns>
    public static Func<IDataRecord, TResult> GetOrBuild<TResult>(
        string sql,
        Type providerType,
        SelectExpression[] selectList,
        bool oneColumn,
        Func<SelectExpression, Expression, Expression> mapColumn,
        bool bypassCache = false)
    {
        var context = mapColumn.Target as DataContext;
        var key = new MapperCacheKey(providerType, typeof(TResult), sql, MapperColumnShape.Create(selectList), oneColumn, Streaming: false,
            Dialect: PlanDialectIdentity.For(context), Mapping: PlanMappingIdentity.For(context));
        var cache = MapperCache.ForColumns(selectList, context);
        if (!bypassCache && cache.TryGet(key, out var cached))
        {
            RowMaterializerCounters.RecordHit(key);
            return (Func<IDataRecord, TResult>)cached;
        }

        RowMaterializerCounters.RecordBuild(key);
        var map = Build<TResult>(selectList, oneColumn, null, mapColumn, streaming: false);
        if (!bypassCache)
            cache.Add(key, map);
        return map;
    }

    /// <summary>
    /// Returns the compiled mapper for a raw command's result set, building and caching it on a miss.
    /// Unlike the SQL-keyed overload this uses a separate key that does not contain the SQL text (raw
    /// commands accept arbitrary text), so the cache cannot grow with the number of distinct statements;
    /// the shape is the reader's ordered column names plus the result type. The select list is produced
    /// lazily by <paramref name="buildSelectList"/> and is only evaluated on a cache miss.
    /// </summary>
    /// <typeparam name="TResult">The materialized row type.</typeparam>
    /// <param name="providerType">The concrete context type; its column-mapping policy is part of the key.</param>
    /// <param name="resultType">The materialized result type (part of the key).</param>
    /// <param name="oneColumn">Whether the result is a single scalar column.</param>
    /// <param name="columns">The reader's ordered column names, or an empty string for a scalar.</param>
    /// <param name="namingConventionType">The naming convention type, when one applies to name matching.</param>
    /// <param name="buildSelectList">Builds the projection; invoked only on a cache miss.</param>
    /// <param name="mapColumn">The provider's column accessor factory.</param>
    /// <param name="recordKind">
    /// The raw-row/composite record shape, or <see cref="RawRowKind.None"/> for an ordinary mapping. Part
    /// of the cache key so a record mapper can never alias an ordinary mapper for the same column key.
    /// </param>
    /// <param name="recordSignature">
    /// The structural record signature (tuple arity/item types), or <see langword="null"/> when the
    /// result type already captures the shape. Part of the cache key.
    /// </param>
    /// <param name="bypassCache">When true, neither reads from nor publishes to the raw mapper cache.</param>
    /// <returns>The compiled row mapper.</returns>
    public static Func<IDataRecord, TResult> GetOrBuildRaw<TResult>(
        Type providerType,
        Type resultType,
        bool oneColumn,
        string columns,
        Type? namingConventionType,
        Func<SelectExpression[]> buildSelectList,
        Func<SelectExpression, Expression, Expression> mapColumn,
        RawRowKind recordKind = RawRowKind.None,
        string? recordSignature = null,
        bool bypassCache = false)
    {
        var key = new RawMapperCacheKey(providerType, resultType, oneColumn, columns, namingConventionType, recordKind, recordSignature);
        var context = mapColumn.Target as DataContext;
        // #558 B3: bypassCache is the internal uncached state — neither read from nor published
        // to the raw mapper cache; the program is still prepared (and counted) before reading.
        if (!bypassCache && MapperCache.TryGetRaw(key, context, out var cached))
        {
            RowMaterializerCounters.RecordHit(key);
            return (Func<IDataRecord, TResult>)cached;
        }

        RowMaterializerCounters.RecordBuild(key);
        var map = Build<TResult>(buildSelectList(), oneColumn, null, mapColumn, streaming: false);
        if (!bypassCache)
            MapperCache.AddRaw(key, map, context);
        return map;
    }

    private static Func<IDataRecord, TResult> Build<TResult>(
        QueryCommand queryCommand,
        ILogger? logger,
        Func<SelectExpression, Expression, Expression> mapColumn,
        bool streaming)
    {
#if DEBUG
        if (!queryCommand.IsPrepared)
            throw new InvalidOperationException("Command not prepared");
#endif
        // A type selection materializes the SOURCE element type (so a widened row keeps its source
        // runtime type and columns) and converts each row with CLR cast semantics. Statically
        // decidable OfType filtering is already folded into the SQL shape, so conversion here is a
        // plain per-element cast: an incompatible Cast element fails instead of being dropped.
        if (queryCommand.TypeSelectionKind != TypeSelectionKind.None
            && queryCommand.TypeSelectionSourceType is { } sourceType
            && sourceType != typeof(TResult))
        {
            var sourceMapper = BuildRowsMapperMI.MakeGenericMethod(sourceType).Invoke(
                null, [queryCommand.SelectList!, queryCommand.OneColumn, logger, mapColumn, streaming]);
            Func<object?, TResult> convert;
            try
            {
                convert = CompileSelectionConvert<TResult>();
            }
            catch (Exception ex)
            {
                // Preserve the reflective Invoke envelope: a build-time failure of the convert
                // factory surfaced as TargetInvocationException with the original cause inside.
                throw new TargetInvocationException(ex);
            }
            // Same per-row body as the former reflective WrapSelection<TSource, TResult> call
            // (convert(sourceMapper(record)), one box of a value-typed source row), composed as
            // an expression instead: the source type is only known at runtime, so a closed
            // WrapSelection<TSource, TResult> instantiation cannot be rooted for NativeAOT.
            var recordParam = Expression.Parameter(typeof(IDataRecord), "record");
            var sourceCall = Expression.Invoke(Expression.Constant(sourceMapper), recordParam);
            var convertCall = Expression.Invoke(
                Expression.Constant(convert), Expression.Convert(sourceCall, typeof(object)));
            return CompileMaterializer(Expression.Lambda<Func<IDataRecord, TResult>>(convertCall, recordParam));
        }

        return Build<TResult>(queryCommand.SelectList!, queryCommand.OneColumn, logger, mapColumn, streaming);
    }

    private static readonly MethodInfo BuildRowsMapperMI = typeof(RowMapperFactory).GetMethod(
        nameof(Build), BindingFlags.NonPublic | BindingFlags.Static, null,
        [typeof(SelectExpression[]), typeof(bool), typeof(ILogger), typeof(Func<SelectExpression, Expression, Expression>), typeof(bool)], null)!;

    private static Func<object?, TTarget> CompileSelectionConvert<TTarget>()
    {
        var param = Expression.Parameter(typeof(object), "value");
        var lambda = Expression.Lambda<Func<object?, TTarget>>(Expression.Convert(param, typeof(TTarget)), param);
        return CompileMaterializer(lambda);
    }

    private static readonly MethodInfo CompileSelectionConvertBoxedMI =
        typeof(RowMapperFactory).GetMethod(nameof(CompileSelectionConvertBoxed), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static Func<object?, object?> CompileSelectionConvertBoxed<TTarget>()
    {
        var convert = CompileSelectionConvert<TTarget>();
        return value => convert(value);
    }

    /// <summary>
    /// Whether the row-materializer expression tree must be interpreted instead of compiled.
    /// Off by default: JIT compiles the tree, and NativeAOT already compiles it through the
    /// interpreter fallback. <c>NEXTORM_EXPRESSION_INTERPRETATION=1</c> forces interpretation so a
    /// benchmark can compare the two regimes with one binary.
    /// </summary>
    private static readonly bool InterpretMaterializerExpressions =
        Environment.GetEnvironmentVariable("NEXTORM_EXPRESSION_INTERPRETATION") is "1" or "true";

    /// <summary>
    /// Compiles a row-materializer lambda, or interprets its tree when dynamic code is unavailable
    /// or interpretation is requested. The JIT path with compilation is unchanged.
    /// </summary>
    private static TDelegate CompileMaterializer<TDelegate>(Expression<TDelegate> lambda)
        where TDelegate : Delegate
        => InterpretMaterializerExpressions
            ? lambda.Compile(preferInterpretation: true)
            : lambda.Compile();

    /// <summary>
    /// Builds the boxed counterpart of <see cref="Build{TResult}(QueryCommand, ILogger?, Func{SelectExpression, Expression, Expression}, bool)"/>:
    /// the same projection materializer for <paramref name="resultType"/>, with each row converted to
    /// <see cref="object"/> (required for value-typed projections) so the delegate can be held by a
    /// non-generic prepared command.
    /// </summary>
    private static Func<IDataRecord, object?> BuildBoxed(
        QueryCommand queryCommand,
        Type resultType,
        ILogger? logger,
        Func<SelectExpression, Expression, Expression> mapColumn,
        bool streaming)
    {
#if DEBUG
        if (!queryCommand.IsPrepared)
            throw new InvalidOperationException("Command not prepared");
#endif
        // Mirror the typed Build: materialize the selection's source type, then convert. The inner
        // call passes the source type as its result type, so it takes the ordinary path below.
        if (queryCommand.TypeSelectionKind != TypeSelectionKind.None
            && queryCommand.TypeSelectionSourceType is { } selectionSource
            && selectionSource != resultType)
        {
            var inner = BuildBoxed(queryCommand, selectionSource, logger, mapColumn, streaming);
            var convert = (Func<object?, object?>)CompileSelectionConvertBoxedMI.MakeGenericMethod(resultType)
                .Invoke(null, null)!;
            return record => convert(inner(record));
        }

        var selectList = queryCommand.SelectList!;
        var param = Expression.Parameter(typeof(IDataRecord));

        // Mirror Build<TResult>: a streaming LOB column uses the sequential accessor; MapColumn rejects
        // it with a clear error on the buffered path.
        Expression Accessor(SelectExpression column)
            => column.IsLobStreaming
                ? (streaming ? MapStreamingColumn(column, param) : MapColumn(column, param))
                : mapColumn(column, param);

        Expression body;
        if (queryCommand.OneColumn)
        {
            body = Accessor(selectList[0]);
            if (body.Type != resultType)
                body = ArrayResultConverter.EmitConvert(body, resultType);
        }
        else
        {
            body = RowMaterializerBuilder.Build(
                resultType,
                param,
                selectList,
                ignoreColumns: false,
                column => Accessor(column),
                (column, startIndex, dynamicColumns) => Expression.Call(
                    Expression.Constant(dynamicColumns),
                    DynamicColumnsReadMI,
                    param,
                    Expression.Constant(startIndex)),
                column => Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                allowImplicitStructMemberInit: true);
        }

        var boxed = body.Type == typeof(object) ? body : Expression.Convert(body, typeof(object));
        var lambda = Expression.Lambda<Func<IDataRecord, object?>>(boxed, param);

        if (logger?.IsEnabled(LogLevel.Debug) ?? false) logger.LogDebug("Get instance of {type} as: {exp}", resultType, lambda);

        return CompileMaterializer(lambda);
    }

    private static Func<IDataRecord, TResult> Build<TResult>(
        SelectExpression[] selectList,
        bool oneColumn,
        ILogger? logger,
        Func<SelectExpression, Expression, Expression> mapColumn,
        bool streaming)
    {
        var resultType = typeof(TResult);
        var param = Expression.Parameter(typeof(IDataRecord));
        Expression<Func<IDataRecord, TResult>> lambda;

        // A compile-time materializer for this shape wins over building and compiling a tree. The
        // one-column scalar path is left alone: its accessor carries provider-specific widening that
        // a generated factory would have to duplicate first.
        if (!oneColumn && mapColumn.Target is not DataContext { UsesContextBoundColumnMapping: true }
            && RowMaterializerRegistry.TryCreate(resultType, selectList, out var provided)
            && provided is Func<IDataRecord, TResult> materializer)
        {
            return materializer;
        }

        // A streaming LOB column is read through the sequential-access accessor; the buffered path
        // (streaming: false) routes it back through MapColumn, which rejects it with a clear error.
        Expression Accessor(SelectExpression column)
            => column.IsLobStreaming
                ? (streaming ? MapStreamingColumn(column, param) : MapColumn(column, param))
                : mapColumn(column, param);

        if (oneColumn)
        {
            // The provider already evaluated the projection in SQL, so the single column is read
            // directly. Re-evaluating the select expression against the reader would apply a
            // computed expression twice (e.g. a CASE whose test reads a different column).
            var body = Accessor(selectList[0]);

            // The column carries the source CLR type, but the scalar terminal may project it as
            // another type (Returning(x => (long)x.IntCol), ReturningKey<long?>()); widen the read.
            // A provider-native decimal array is converted element by element instead of cast.
            if (body.Type != resultType)
                body = ArrayResultConverter.EmitConvert(body, resultType);

            lambda = Expression.Lambda<Func<IDataRecord, TResult>>(body, param);
        }
        else
        {
            var body = RowMaterializerBuilder.Build(
                resultType,
                param,
                selectList,
                ignoreColumns: false,
                column => Accessor(column),
                (column, startIndex, dynamicColumns) => Expression.Call(
                    Expression.Constant(dynamicColumns),
                    DynamicColumnsReadMI,
                    param,
                    Expression.Constant(startIndex)),
                column => Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                allowImplicitStructMemberInit: true);

            lambda = Expression.Lambda<Func<IDataRecord, TResult>>(body, param);
        }

        if (logger?.IsEnabled(LogLevel.Debug) ?? false) logger.LogDebug("Get instance of {type} as: {exp}", resultType, lambda);

        return CompileMaterializer(lambda);
    }

    /// <summary>
    /// Builds the reader accessor for a streaming LOB column: a live <see cref="Stream"/> or
    /// <see cref="TextReader"/> obtained from the sequential-access reader. The value is valid only
    /// until the reader advances to the next row.
    /// </summary>
    /// <param name="column">The streaming column (its <see cref="SelectExpression.PropertyType"/> selects the accessor).</param>
    /// <param name="param">The data-reader expression the accessor is built from.</param>
    /// <returns>An expression that reads the column as a live stream/reader.</returns>
    internal static Expression MapStreamingColumn(SelectExpression column, Expression param)
    {
        var method = column.PropertyType == typeof(TextReader) ? GetTextReaderMI : GetStreamMI;
        Expression call = Expression.Call(Expression.Convert(param, typeof(DbDataReader)), method, Expression.Constant(column.Index));

        if (column.Nullable)
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                Expression.Constant(null, column.PropertyType),
                call);

        return call;
    }

    /// <summary>
    /// Typed forwarding overload of <see cref="BuildKey(QueryCommand, Type, string?, Type, bool, bool)"/>:
    /// keeps the historically generic shape available to callers and tests that bind to it by reflection,
    /// while the real key is built from the runtime <see cref="Type"/>.
    /// </summary>
    private static MapperCacheKey BuildKey<TResult>(QueryCommand<TResult> queryCommand, string? sql, Type providerType, bool streaming)
        => BuildKey(queryCommand, typeof(TResult), sql, providerType, streaming);

    /// <summary>
    /// Builds a cache key from SQL and materialization descriptors without retaining the projection.
    /// </summary>
    private static MapperCacheKey BuildKey(QueryCommand queryCommand, Type resultType, string? sql, Type providerType, bool streaming, bool boxed = false)
    {
        return new MapperCacheKey(providerType, resultType, sql ?? string.Empty, MapperColumnShape.Create(queryCommand.SelectList),
            queryCommand.OneColumn, streaming, boxed, queryCommand.EntityType, queryCommand.PlanDialect, queryCommand.PlanMapping,
            queryCommand.TypeSelectionKey);
    }

    /// <summary>
    /// True when any projected column was produced by a streaming named-column accessor. Used by the
    /// planner to route a row enumeration that projects a live <see cref="Stream"/>/<see cref="TextReader"/>
    /// through the sequential-access path.
    /// </summary>
    internal static bool HasStreamingColumns(SelectExpression[]? selectList)
    {
        if (selectList is null)
            return false;

        for (var i = 0; i < selectList.Length; i++)
            if (selectList[i].IsLobStreaming)
                return true;

        return false;
    }

    /// <summary>
    /// Validates a row projection that selects live LOB accessors before its SQL is generated. A
    /// sequential-access reader reads columns strictly in ascending ordinal order and a
    /// <see cref="Stream"/>/<see cref="TextReader"/> obtained from it is only valid until the next read,
    /// so a row projection can contain at most one such column and it must be the last projected column.
    /// Rejecting the shape here turns a driver-level failure or a silently broken mapper into an
    /// actionable error.
    /// </summary>
    /// <param name="selectList">The projected columns, in result-set order.</param>
    /// <exception cref="NotSupportedException">More than one streaming column, or a streaming column that is not the last projected one.</exception>
    internal static void ValidateStreamingColumns(SelectExpression[]? selectList)
    {
        if (selectList is null)
            return;

        var streamingIndex = -1;
        for (var i = 0; i < selectList.Length; i++)
        {
            if (!selectList[i].IsLobStreaming)
                continue;

            if (streamingIndex >= 0)
                throw new NotSupportedException(
                    "A row projection can contain at most one streaming LOB column (a Stream/TextReader selected with GetStream/GetTextReader/AsStream/AsTextReader); project the other large values as buffered byte[]/string columns.");

            streamingIndex = i;
        }

        if (streamingIndex >= 0 && streamingIndex != selectList.Length - 1)
            throw new NotSupportedException(
                $"The streaming LOB column '{selectList[streamingIndex].PropertyName}' must be the last projected column, because sequential access reads columns in ordinal order; move it to the end of the projection.");
    }

}
