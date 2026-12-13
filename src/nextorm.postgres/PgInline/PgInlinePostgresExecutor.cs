using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>
/// Executes a parameterized Nextorm PostgreSQL query through the published standalone PgInline
/// engine (an embedded PostgreSQL server running in the calling process) and materialises the
/// buffered result with the ordinary Nextorm row materialisation. This is the first native slice
/// of issue #461: the statement text and the parameter values come from the same planner a normal
/// <see cref="PostgresDataContext"/> query uses, but execution and reading use only the PgInline
/// API — no Npgsql and no ADO.NET objects participate in this path, including planning, which
/// renders through a neutral (ADO-free) planner representation — and
/// <c>nextorm.core</c> carries no PgInline dependency.
/// </summary>
/// <remarks>
/// Ownership: the executor opens the PgInline engine for the data directory in its constructor and
/// owns it; disposing the executor disposes the engine. PgInline supports only one engine lifetime
/// per process (a second open after disposal throws until the host restarts), so a host creates one
/// executor per process. The caller keeps ownership of the
/// <see cref="IDataContext"/> passed to <see cref="ToList{TResult}(IDataContext, QueryCommand{TResult})"/>.
/// The slice is synchronous and buffered: streaming, transactions, batches, COPY, procedures and
/// routing are not part of it, and a query that needs one of them (a non-default mapping variant,
/// an open context transaction, entity-access policies) is refused loudly instead of silently
/// running somewhere else. Planning on this path is per call and ADO-free (the statement is
/// rendered neutrally without storing it in the shared plan cache), so no cache semantics are
/// claimed yet.
/// </remarks>
public sealed class PgInlinePostgresExecutor : IDisposable, IAsyncDisposable
{
    private static readonly MethodInfo IsDBNullMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.IsDBNull))!;
    private static readonly MethodInfo GetInt16MI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetInt16))!;
    private static readonly MethodInfo GetInt32MI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetInt32))!;
    private static readonly MethodInfo GetInt64MI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetInt64))!;
    private static readonly MethodInfo GetStringMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetString))!;
    private static readonly MethodInfo GetDecimalMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetDecimal))!;
    private static readonly MethodInfo GetBooleanMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetBoolean))!;
    private static readonly MethodInfo GetDoubleMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetDouble))!;
    private static readonly MethodInfo GetSingleMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetSingle))!;
    private static readonly MethodInfo GetDateTimeMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetDateTime))!;
    private static readonly MethodInfo GetDateTimeOffsetMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetDateTimeOffset))!;
    private static readonly MethodInfo GetGuidMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetGuid))!;
    private static readonly MethodInfo GetDateOnlyMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetDateOnly))!;
    private static readonly MethodInfo GetTimeOnlyMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetTimeOnly))!;
    private static readonly MethodInfo GetByteArrayMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetByteArray))!;
    private static readonly MethodInfo GetJsonElementMI = typeof(PgInlineBufferedRow).GetMethod(nameof(PgInlineBufferedRow.GetJsonElement))!;
    private static readonly MethodInfo ToInt32MI = typeof(Convert).GetMethod(nameof(Convert.ToInt32), [typeof(long)])!;

    private readonly global::PgInline.PgInline _engine;
    private bool _disposed;

    /// <summary>
    /// Opens the embedded PgInline PostgreSQL engine on <paramref name="dataDirectory"/> (created
    /// when missing) in the calling process. The executor owns the opened engine.
    /// </summary>
    /// <param name="dataDirectory">The embedded server's data directory.</param>
    /// <exception cref="ArgumentException"><paramref name="dataDirectory"/> is null, empty or whitespace.</exception>
    public PgInlinePostgresExecutor(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        _engine = global::PgInline.PgInline.Open(dataDirectory);
    }

    /// <summary>
    /// Executes <paramref name="query"/> — planned against the PostgreSQL dialect of
    /// <paramref name="context"/> — through PgInline and materialises every row into
    /// <typeparamref name="TResult"/>. The query's captured parameter values decide the result
    /// exactly as they do on the Npgsql path; only the transport differs.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning; it is never connected on this path.</param>
    /// <param name="query">The prepared-on-call fluent query command (for example the result of a <c>Where(...)</c> builder chain).</param>
    /// <returns>Every result row, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException"><paramref name="context"/> does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">
    /// The query or context needs a facility outside this slice (routing variant, open transaction,
    /// entity-access policies, a pending batch, or a column/parameter type with no PgInline mapping).
    /// </exception>
    public List<TResult> ToList<TResult>(IDataContext context, QueryCommand<TResult> query)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);

        if (context is not DataContext dataContextDialect || dataContextDialect.Dialect is not PostgresDialect)
            throw new ArgumentException(
                "The PgInline query path requires a database context whose dialect is PostgreSQL; the supplied context renders a different dialect or is not a database context.",
                nameof(context));

        if (query.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline query path does not route mapping variants yet; execute the query under the default variant.");

        if (context is ITransactionManager transactionManager && transactionManager.CurrentTransaction is not null)
            throw new NotSupportedException(
                "The PgInline query path does not join an open ADO.NET transaction; commit or roll it back first. " +
                "Native transaction support is outside this slice.");

        if (dataContextDialect.HasEntityAccessPolicy || DataContext.StaticEntityAccessPolicies is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline query path does not evaluate entity-access policies yet and refuses to bypass them silently.");

        // Neutral planning: the planner renders the statement and the parameter descriptors
        // (name + CLR value) without constructing any DbCommand/DbParameter — the ADO-free
        // representation this path requires (issue #461, criterion 461.2).
        var neutral = dataContextDialect.PrepareNeutralQuery(query, CancellationToken.None);

        var plannedParameters = neutral.Parameters;
        var names = new string[plannedParameters.Count];
        var pgParameters = new PgInline.PgParameter[plannedParameters.Count];
        for (var i = 0; i < plannedParameters.Count; i++)
        {
            var parameter = plannedParameters[i];
            names[i] = parameter.Name;
            pgParameters[i] = PgInlineSqlTranslator.ToPgParameter(parameter.Value);
        }

        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var result = _engine.Query(sql, pgParameters);

        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>Executes a parameterless setup statement (DDL / seed data) on the owned engine.</summary>
    /// <param name="sql">The statement text.</param>
    internal void Execute(string sql)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _engine.Execute(sql);
    }

    /// <summary>Reads the first column of the first row of a parameterless statement as <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The scalar result type.</typeparam>
    /// <param name="sql">The statement text.</param>
    /// <returns>The scalar value.</returns>
    internal T Scalar<T>(string sql)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _engine.Scalar<T>(sql, []);
    }

    /// <summary>Disposes the owned PgInline engine.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _engine.Dispose();
    }

    /// <summary>Asynchronously disposes the owned PgInline engine.</summary>
    /// <returns>A task that completes when the engine is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        await _engine.DisposeAsync().ConfigureAwait(false);
    }

    private static Func<PgInlineBufferedRow, TResult> BuildMapper<TResult>(SelectExpression[] selectList, bool oneColumn)
    {
        var param = Expression.Parameter(typeof(PgInlineBufferedRow), "row");
        Expression body;
        if (oneColumn)
        {
            body = MapColumn(selectList[0], param);
            if (body.Type != typeof(TResult))
                body = ArrayResultConverter.EmitConvert(body, typeof(TResult));
        }
        else
        {
            body = RowMaterializerBuilder.Build(
                typeof(TResult),
                param,
                selectList,
                ignoreColumns: false,
                column => MapColumn(column, param),
                mapDynamicColumns: null,
                isNull: column => Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                allowImplicitStructMemberInit: true);
        }

        return Expression.Lambda<Func<PgInlineBufferedRow, TResult>>(body, param).Compile();
    }

    private static Expression MapColumn(SelectExpression column, Expression param)
    {
        if (column.IsLobStreaming)
            throw new NotSupportedException(
                $"Column '{column.PropertyName}' is a streaming LOB column; the buffered PgInline query path does not stream.");

        if (column.Converter is not null)
            throw new NotSupportedException(
                $"Column '{column.PropertyName}' carries a value converter; the PgInline query path does not apply converters yet.");

        var readType = column.ReaderType ?? column.PropertyType;
        var realType = Nullable.GetUnderlyingType(readType) ?? readType;
        var index = Expression.Constant(column.Index);

        Expression getter;
        if (column.IsWideCountNarrowed && realType == typeof(int))
        {
            var raw = Expression.Call(param, GetInt64MI, index);
            getter = Expression.Call(ToInt32MI, raw);
        }
        else if (realType.IsEnum)
        {
            var underlying = Enum.GetUnderlyingType(realType);
            var raw = Expression.Call(param, AccessorFor(underlying, column), index);
            getter = Expression.Convert(raw, realType);
        }
        else
        {
            getter = Expression.Call(param, AccessorFor(realType, column), index);
        }

        if (column.Nullable)
        {
            Expression value = getter.Type == column.PropertyType
                ? getter
                : Expression.Convert(getter, column.PropertyType);

            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Constant(null, column.PropertyType),
                value);
        }

        if (column.DefaultOnNull)
        {
            Expression value = getter.Type == column.PropertyType
                ? getter
                : Expression.Convert(getter, column.PropertyType);

            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Default(column.PropertyType),
                value);
        }

        return getter.Type == column.PropertyType ? getter : Expression.Convert(getter, column.PropertyType);
    }

    private static MethodInfo AccessorFor(Type realType, SelectExpression column)
    {
        if (realType == typeof(short)) return GetInt16MI;
        if (realType == typeof(int)) return GetInt32MI;
        if (realType == typeof(long)) return GetInt64MI;
        if (realType == typeof(string)) return GetStringMI;
        if (realType == typeof(decimal)) return GetDecimalMI;
        if (realType == typeof(bool)) return GetBooleanMI;
        if (realType == typeof(double)) return GetDoubleMI;
        if (realType == typeof(float)) return GetSingleMI;
        if (realType == typeof(DateTime)) return GetDateTimeMI;
        if (realType == typeof(DateTimeOffset)) return GetDateTimeOffsetMI;
        if (realType == typeof(Guid)) return GetGuidMI;
        if (realType == typeof(DateOnly)) return GetDateOnlyMI;
        if (realType == typeof(TimeOnly)) return GetTimeOnlyMI;
        if (realType == typeof(byte[])) return GetByteArrayMI;
        if (realType == typeof(JsonElement)) return GetJsonElementMI;

        throw new NotSupportedException(
            $"Column '{column.PropertyName}' has type '{realType.FullName}', which the buffered PgInline query path does not materialise yet.");
    }
}
