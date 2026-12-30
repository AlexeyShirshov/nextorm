using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlClient.Server;
using Microsoft.Data.SqlTypes;
using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>
/// Data context for Microsoft SQL Server. Wraps the <c>Microsoft.Data.SqlClient</c> driver for
/// connections and parameters and renders SQL through <c>SqlServerDialect</c>.
/// </summary>
public class SqlServerDataSession : DataSession, IBulkInsertExecutor, IBulkInsertNativeOptions, IBulkInsertPortableScope
{
    // One immutable (server version, engine edition, vector-search grammar) declaration per concrete
    // context type, so two instances of the same type can never render different SQL and silently reuse
    // each other's cached plans (the plan-cache key is the context type). Version and edition default to
    // null ("unset"); the vector-search grammar defaults to TopN.
    private static readonly ConcurrentDictionary<Type, CapabilityDeclaration> CapabilitiesByContextType = new();

    private readonly ISqlDialect _dialect;

    private static readonly MethodInfo ReadSpatialGeometryMethod =
        ((Func<SqlDataReader, int, SqlServerGeometry?>)SqlServerSpatialCodec.ReadGeometry).Method;
    private static readonly MethodInfo ReadSpatialGeographyMethod =
        ((Func<SqlDataReader, int, SqlServerGeography?>)SqlServerSpatialCodec.ReadGeography).Method;

    private static readonly MethodInfo GetValueMethod = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetValue))!;
    private static readonly MethodInfo IsDBNullMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.IsDBNull))!;
    private static readonly MethodInfo GetFieldTypeMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetFieldType))!;
    private static readonly MethodInfo ChangeTypeMethod = typeof(Convert).GetMethod(nameof(Convert.ChangeType), [typeof(object), typeof(Type)])!;
    private static readonly Type[] NumericFieldTypes =
    [
        typeof(byte), typeof(short), typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal),
    ];
    private static readonly MethodInfo GetByteMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetByte))!;
    private static readonly MethodInfo GetInt16MI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetInt16))!;
    private static readonly MethodInfo GetInt32MI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetInt32))!;
    private static readonly MethodInfo GetInt64MI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetInt64))!;
    private static readonly MethodInfo GetFloatMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetFloat))!;
    private static readonly MethodInfo GetDoubleMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetDouble))!;
    private static readonly MethodInfo GetDecimalMI = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetDecimal))!;

    /// <summary>
    /// Creates a SQL Server context that owns a connection built lazily from
    /// <paramref name="connectionString"/>. The context is unversioned: every version-dependent
    /// capability keeps its historical value.
    /// </summary>
    /// <param name="connectionString">The connection string used to create the <c>SqlConnection</c>.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    public SqlServerDataSession(string connectionString, DataSessionBuilder optionsBuilder)
        : this(connectionString, null, optionsBuilder, null, null, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context over a caller-supplied connection, which the context does not
    /// dispose. The context is unversioned: every version-dependent capability keeps its historical
    /// value.
    /// </summary>
    /// <param name="connection">An already-created <c>DbConnection</c> owned by the caller.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    public SqlServerDataSession(DbConnection connection, DataSessionBuilder optionsBuilder)
        : this(null, connection, optionsBuilder, null, null, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context from the builder alone. The builder must configure routing and name a
    /// default topology; its host supplies the connection, so no connection string is passed here.
    /// </summary>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    /// <exception cref="InvalidOperationException">The builder configures no routing, or no default topology.</exception>
    public SqlServerDataSession(DataSessionBuilder optionsBuilder)
        : this(null, null, optionsBuilder, null, null, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context bound to an explicitly declared server version that owns a
    /// connection built lazily from <paramref name="connectionString"/>. The declared version decides
    /// the version-gated capabilities (for example native <c>json</c> storage, which needs major 17);
    /// the server itself is never queried for it.
    /// </summary>
    /// <param name="serverVersion">The SQL Server version this context declares.</param>
    /// <param name="connectionString">The connection string used to create the <c>SqlConnection</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serverVersion"/> is <see langword="null"/>; use the unversioned constructor instead.</exception>
    /// <exception cref="InvalidOperationException">A different server version was already registered for this context type.</exception>
    public SqlServerDataSession(Version serverVersion, string connectionString)
        : this(connectionString, null, new DataSessionBuilder(), ValidateServerVersion(serverVersion), null, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context bound to an explicitly declared server version and approximate
    /// vector-search grammar. The server itself is never queried for its version or grammar; the grammar
    /// is not inferred from the major version.
    /// </summary>
    /// <param name="serverVersion">The SQL Server version this context declares.</param>
    /// <param name="connectionString">The connection string used to create the <c>SqlConnection</c>.</param>
    /// <param name="vectorSearchSyntax">The explicit <c>VECTOR_SEARCH</c> grammar to emit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serverVersion"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vectorSearchSyntax"/> is undefined.</exception>
    /// <exception cref="InvalidOperationException">A different version, engine edition or vector-search grammar was already registered for this context type.</exception>
    public SqlServerDataSession(
        Version serverVersion,
        string connectionString,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
        : this(connectionString, null, new DataSessionBuilder(), ValidateServerVersion(serverVersion), null, vectorSearchSyntax)
    {
    }

    /// <summary>
    /// Creates a SQL Server context bound to an explicitly declared server version over a
    /// caller-supplied connection, which the context does not dispose.
    /// </summary>
    /// <param name="serverVersion">The SQL Server version this context declares.</param>
    /// <param name="connection">An already-created <c>DbConnection</c> owned by the caller.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serverVersion"/> is <see langword="null"/>; use the unversioned constructor instead.</exception>
    /// <exception cref="InvalidOperationException">A different server version was already registered for this context type.</exception>
    public SqlServerDataSession(Version serverVersion, DbConnection connection)
        : this(null, connection, new DataSessionBuilder(), ValidateServerVersion(serverVersion), null, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context over a caller-supplied connection with an explicit server version and
    /// approximate vector-search grammar. The context does not dispose the connection.
    /// </summary>
    /// <param name="serverVersion">The SQL Server version this context declares.</param>
    /// <param name="connection">An already-created <c>DbConnection</c> owned by the caller.</param>
    /// <param name="vectorSearchSyntax">The explicit <c>VECTOR_SEARCH</c> grammar to emit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serverVersion"/> or <paramref name="connection"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="vectorSearchSyntax"/> is undefined.</exception>
    /// <exception cref="InvalidOperationException">A different capability declaration was already registered for this context type.</exception>
    public SqlServerDataSession(
        Version serverVersion,
        DbConnection connection,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
        : this(null, connection, new DataSessionBuilder(), ValidateServerVersion(serverVersion), null, vectorSearchSyntax)
    {
    }

    /// <summary>
    /// Creates a SQL Server context that declares its engine edition and owns a connection built lazily
    /// from <paramref name="connectionString"/>. The declaration is the only input to the edition-derived
    /// capabilities — for example an Azure SQL Database or Managed Instance deployment, which reports
    /// <c>ProductMajorVersion</c> 12 while its engine has the native <c>json</c> type. No server property is
    /// read, so the emitted SQL is fixed by the declaration.
    /// </summary>
    /// <param name="engineEdition">The engine edition this context declares.</param>
    /// <param name="connectionString">The connection string used to create the <c>SqlConnection</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="engineEdition"/> is not a defined <see cref="SqlServerEngineEdition"/> value.</exception>
    /// <exception cref="InvalidOperationException">A different capability declaration was already registered for this context type.</exception>
    public SqlServerDataSession(SqlServerEngineEdition engineEdition, string connectionString)
        : this(connectionString, null, new DataSessionBuilder(), null, ValidateEngineEdition(engineEdition), SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context that declares its engine edition over a caller-supplied connection,
    /// which the context does not dispose. The declaration is the only input to the edition-derived
    /// capabilities; nothing is probed.
    /// </summary>
    /// <param name="engineEdition">The engine edition this context declares.</param>
    /// <param name="connection">An already-created <c>DbConnection</c> owned by the caller.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="engineEdition"/> is not a defined <see cref="SqlServerEngineEdition"/> value.</exception>
    /// <exception cref="InvalidOperationException">A different capability declaration was already registered for this context type.</exception>
    public SqlServerDataSession(SqlServerEngineEdition engineEdition, DbConnection connection)
        : this(null, connection, new DataSessionBuilder(), null, ValidateEngineEdition(engineEdition), SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context bound to an explicitly declared server version and engine edition that
    /// owns a connection built lazily from <paramref name="connectionString"/>. Both values are caller
    /// declarations; the version gate and the edition allowlist are evaluated over them alone.
    /// </summary>
    /// <param name="serverVersion">The SQL Server version this context declares.</param>
    /// <param name="engineEdition">The engine edition this context declares.</param>
    /// <param name="connectionString">The connection string used to create the <c>SqlConnection</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serverVersion"/> is <see langword="null"/>; use the edition-only constructor instead.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="engineEdition"/> is not a defined <see cref="SqlServerEngineEdition"/> value.</exception>
    /// <exception cref="InvalidOperationException">A different capability declaration was already registered for this context type.</exception>
    public SqlServerDataSession(Version serverVersion, SqlServerEngineEdition engineEdition, string connectionString)
        : this(connectionString, null, new DataSessionBuilder(), ValidateServerVersion(serverVersion), ValidateEngineEdition(engineEdition), SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a SQL Server context bound to an explicitly declared server version and engine edition over a
    /// caller-supplied connection, which the context does not dispose.
    /// </summary>
    /// <param name="serverVersion">The SQL Server version this context declares.</param>
    /// <param name="engineEdition">The engine edition this context declares.</param>
    /// <param name="connection">An already-created <c>DbConnection</c> owned by the caller.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serverVersion"/> is <see langword="null"/>; use the edition-only constructor instead.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="engineEdition"/> is not a defined <see cref="SqlServerEngineEdition"/> value.</exception>
    /// <exception cref="InvalidOperationException">A different capability declaration was already registered for this context type.</exception>
    public SqlServerDataSession(Version serverVersion, SqlServerEngineEdition engineEdition, DbConnection connection)
        : this(null, connection, new DataSessionBuilder(), ValidateServerVersion(serverVersion), ValidateEngineEdition(engineEdition), SqlServerVectorSearchSyntax.TopN)
    {
    }

    internal SqlServerDataSession(
        Version serverVersion,
        string connectionString,
        DataSessionBuilder optionsBuilder,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
        : this(connectionString, null, optionsBuilder, ValidateServerVersion(serverVersion), null, vectorSearchSyntax)
    {
    }

    internal SqlServerDataSession(
        Version serverVersion,
        DbConnection connection,
        DataSessionBuilder optionsBuilder,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
        : this(null, connection, optionsBuilder, ValidateServerVersion(serverVersion), null, vectorSearchSyntax)
    {
    }

    internal SqlServerDataSession(
        string? connectionString,
        DbConnection? connection,
        DataSessionBuilder optionsBuilder,
        Version? serverVersion,
        SqlServerEngineEdition? engineEdition,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
        : base(connectionString, connection, optionsBuilder, serverVersion)
    {
        ValidateVectorSearchSyntax(vectorSearchSyntax);
        RegisterCapabilityDeclaration(GetType(), ServerVersion, engineEdition, vectorSearchSyntax);
        _dialect = ServerVersion is null && engineEdition is null && vectorSearchSyntax == SqlServerVectorSearchSyntax.TopN
            ? SqlServerDialect.Instance
            : new SqlServerDialect(ServerVersion, engineEdition, vectorSearchSyntax);
    }

    private static Version ValidateServerVersion(Version serverVersion)
    {
        ArgumentNullException.ThrowIfNull(serverVersion);
        return serverVersion;
    }

    private static SqlServerEngineEdition ValidateEngineEdition(SqlServerEngineEdition engineEdition)
    {
        if (!Enum.IsDefined(engineEdition))
        {
            throw new ArgumentOutOfRangeException(
                nameof(engineEdition), engineEdition, "Undefined SqlServerEngineEdition value.");
        }

        return engineEdition;
    }

    private static void ValidateVectorSearchSyntax(SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        if (!Enum.IsDefined(vectorSearchSyntax))
        {
            throw new ArgumentOutOfRangeException(
                nameof(vectorSearchSyntax), vectorSearchSyntax, "Undefined SqlServerVectorSearchSyntax value.");
        }
    }

    // A context type owns one immutable capability declaration: the plan cache is keyed by the context
    // type, so two declarations would silently share cached SQL. A second, conflicting declaration is a
    // configuration error that names the remedy: derive a distinct context subclass. A conflict between two
    // version-only declarations using the same grammar keeps the historical message verbatim; a declaration
    // involving another grammar or an engine edition reports both declarations component-wise. Validation
    // runs before the registry is touched.
    private static void RegisterCapabilityDeclaration(
        Type contextType,
        Version? serverVersion,
        SqlServerEngineEdition? engineEdition,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        var candidate = new CapabilityDeclaration(serverVersion, engineEdition, vectorSearchSyntax);
        var registered = CapabilitiesByContextType.GetOrAdd(contextType, candidate);

        if (registered.Equals(candidate))
            return;

        throw new InvalidOperationException(DescribeDeclarationConflict(contextType, registered, candidate));
    }

    private static string DescribeDeclarationConflict(
        Type contextType,
        CapabilityDeclaration existing,
        CapabilityDeclaration requested)
    {
        if (existing.VectorSearchSyntax == requested.VectorSearchSyntax
            && existing.Edition is null
            && requested.Edition is null)
        {
            return $"The SQL Server context type '{contextType.Name}' is already bound to server version {DescribeServerVersion(existing.Version)}, " +
                $"so it cannot also be used with {DescribeServerVersion(requested.Version)}. A context type has one immutable server version because the " +
                "plan cache is keyed by the context type; derive a distinct DataSession subclass for each version.";
        }

        if (existing.VectorSearchSyntax == requested.VectorSearchSyntax)
        {
            return $"SQL Server capability declaration conflict for context type '{contextType.FullName}': " +
                $"existing declaration [version: {DescribeServerVersion(existing.Version)}, engine edition: {DescribeEngineEdition(existing.Edition)}]; " +
                $"requested declaration [version: {DescribeServerVersion(requested.Version)}, engine edition: {DescribeEngineEdition(requested.Edition)}]. " +
                "Use matching declarations or derive a distinct DataSession subclass.";
        }

        return $"SQL Server capability declaration conflict for context type '{contextType.FullName}': " +
            $"existing declaration [version: {DescribeServerVersion(existing.Version)}, engine edition: {DescribeEngineEdition(existing.Edition)}, vector-search syntax: {existing.VectorSearchSyntax}]; " +
            $"requested declaration [version: {DescribeServerVersion(requested.Version)}, engine edition: {DescribeEngineEdition(requested.Edition)}, vector-search syntax: {requested.VectorSearchSyntax}]. " +
            "Use matching declarations or derive a distinct DataSession subclass.";
    }

    private static string DescribeServerVersion(Version? serverVersion)
        => serverVersion is null ? "unset (null)" : serverVersion.ToString();

    private static string DescribeEngineEdition(SqlServerEngineEdition? engineEdition)
        => engineEdition is { } edition ? $"{edition} ({(int)edition})" : "unset (null)";

    /// <summary>An immutable capability declaration: the caller's server version, engine edition and vector-search grammar.</summary>
    private readonly record struct CapabilityDeclaration(
        Version? Version,
        SqlServerEngineEdition? Edition,
        SqlServerVectorSearchSyntax VectorSearchSyntax);

    /// <summary>Creates a new <c>SqlConnection</c> for <paramref name="connectionString"/>.</summary>
    /// <param name="connectionString">The SQL Server connection string.</param>
    /// <returns>A new, unopened SQL Server connection.</returns>
    protected override DbConnection CreateDbConnection(string? connectionString)
        => new SqlConnection(connectionString);

    /// <inheritdoc/>
    public override ISqlDialect Dialect => _dialect;

    internal override bool SupportsOrderedVariantBatch => true;

    /// <summary>
    /// SQL Server <c>time</c> is a true time of day and SqlClient surfaces it as
    /// <see cref="TimeSpan"/> with 100 ns precision, so the projection is supported.
    /// </summary>
    protected override string? TimeOnlyProjectionRefusal => null;

    /// <summary>
    /// Creates a <c>SqlParameter</c>, mapping a <see langword="null"/> value to <c>DBNull.Value</c>
    /// because SqlClient otherwise omits the parameter entirely.
    /// </summary>
    /// <param name="name">The parameter name, without the provider prefix.</param>
    /// <param name="value">The parameter value, or <see langword="null"/>.</param>
    /// <returns>A new SQL Server parameter.</returns>
    public override DbParameter CreateParam(string name, object? value)
    {
        // A null value would leave SqlParameter unset, and SqlClient then sends no value at all
        // ("expects the parameter ... which was not supplied"), so nulls must be passed as DBNull.
        if (value is SqlServerGeometry geometry)
            return new SqlParameter(name, SqlDbType.Udt) { UdtTypeName = "geometry", Value = SqlServerDialect.Instance.NormalizeSpatialParameterValue(geometry) };
        if (value is SqlServerGeography geography)
            return new SqlParameter(name, SqlDbType.VarBinary, -1) { Value = SqlServerDialect.Instance.NormalizeSpatialParameterValue(geography) };

        if (value is IVectorValue vector)
        {
            var text = vector.ToString()
                ?? throw new NotSupportedException($"The SQL Server vector parameter '{name}' has no text representation.");
            var coordinates = Vector.Parse(text).ToArray();
            return new SqlParameter(name, SqlDbTypeExtensions.Vector)
            {
                Value = new SqlVector<float>(coordinates.AsMemory())
            };
        }

        return new SqlParameter(name, value ?? DBNull.Value);
    }

    /// <summary>
    /// Creates a <c>SqlParameter</c> from the descriptor. If
    /// <see cref="ProcedureParameter.TypeName"/> is set, the parameter's
    /// <see cref="SqlParameter.SqlDbType"/> is set to <see cref="SqlDbType.Structured"/>, which SqlClient
    /// requires for a table type name. Structured parameters are input-only, so this method rejects any
    /// other <see cref="ParameterDirection"/>. The structured type takes precedence over
    /// <see cref="ProcedureParameter.DbType"/>. For the legacy path, the value must be a
    /// <c>DataTable</c> or <c>IEnumerable&lt;SqlDataRecord&gt;</c>.
    /// <para>
    /// When <see cref="ProcedureParameter.Value"/> is a <see cref="TableParameterValue"/> (built with
    /// <see cref="ProcedureParameter.Table{T}(string, string, IEnumerable{T})"/>) the rows are streamed
    /// as <c>SqlDataRecord</c>s and <see cref="ProcedureParameter.TypeName"/> is <b>required</b>.
    /// </para>
    /// <para>
    /// The CLR type of each bound column picks a fixed T-SQL type: <c>bool</c>→<c>bit</c>,
    /// <c>char</c>→<c>nchar(1)</c>, <c>sbyte</c>/<c>short</c>→<c>smallint</c>,
    /// <c>byte</c>→<c>tinyint</c>, <c>ushort</c>/<c>int</c>→<c>int</c>, <c>uint</c>/<c>long</c>→<c>bigint</c>,
    /// <c>ulong</c>→<c>decimal(20,0)</c>, <c>float</c>→<c>real</c>, <c>double</c>→<c>float</c>,
    /// <c>decimal</c>→<c>decimal(38,18)</c> (or the property's declared precision/scale), <c>string</c>→<c>nvarchar(max)</c>,
    /// <c>Guid</c>→<c>uniqueidentifier</c>, <c>DateTime</c>→<c>datetime2</c>,
    /// <c>DateTimeOffset</c>→<c>datetimeoffset</c>, <c>DateOnly</c>→<c>date</c>, <c>TimeOnly</c>→<c>time</c>,
    /// <c>TimeSpan</c>→<c>bigint</c> (the mapped duration unit, or ticks) and <c>byte[]</c>→<c>varbinary(max)</c>.
    /// A <c>decimal</c> column uses the precision/scale declared with
    /// <see cref="DecimalPrecisionAttribute"/> or the fluent mapping, defaulting to <c>decimal(38,18)</c>;
    /// for a different precision/scale on any other type declare the user-defined table type explicitly
    /// and pass a legacy <c>DataTable</c> with <see cref="ProcedureParameter.TypeName"/>.
    /// </para>
    /// </summary>
    /// <param name="parameter">The parameter descriptor.</param>
    /// <returns>A new SQL Server parameter configured from <paramref name="parameter"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="parameter"/> is a table-valued parameter without a type name, or a structured parameter whose <see cref="ParameterDirection"/> is not <see cref="ParameterDirection.Input"/>.</exception>
    protected internal override DbParameter CreateProcedureParameter(ProcedureParameter parameter)
    {
        if (parameter.Value is TableParameterValue tableValue)
            return CreateTableValuedParameter(parameter, tableValue);

        // A table-valued parameter is input-only: reject an output/return direction before any
        // parameter is allocated so the per-call command can be disposed by the leak-safe path.
        if (parameter.TypeName is not null && parameter.Direction != ParameterDirection.Input)
            throw new ArgumentException(
                $"A structured (table-valued) parameter is input-only, but '{parameter.Name}' has Direction = {parameter.Direction}. "
                + "Declare it with ParameterDirection.Input and return the procedure's values through result sets or Output parameters.",
                nameof(parameter));

        // The base throws on TypeName (no provider-neutral structured type); strip it, then apply the
        // SQL Server-specific structured handling after the common Direction/DbType/Size processing.
        var dbParameter = base.CreateProcedureParameter(parameter with { TypeName = null });
        var sqlParameter = (SqlParameter)dbParameter;

        if (parameter.TypeName is not null)
        {
            sqlParameter.TypeName = parameter.TypeName;
            // SqlClient requires Structured for a table-valued parameter; TypeName alone is rejected.
            // Structured replaces any DbType the descriptor requested (they describe the same type slot).
            sqlParameter.SqlDbType = SqlDbType.Structured;
        }

        return sqlParameter;
    }

    private SqlParameter CreateTableValuedParameter(ProcedureParameter parameter, TableParameterValue value)
    {
        if (parameter.Direction != ParameterDirection.Input)
            throw new ArgumentException(
                $"A table-valued parameter is input-only, but '{parameter.Name}' has Direction = {parameter.Direction}.",
                nameof(parameter));

        if (parameter.TypeName is null)
            throw new ArgumentException(
                $"SQL Server table-valued parameter '{parameter.Name}' requires the user-defined table type name. "
                + "Use ProcedureParameter.Table(name, typeName, rows).",
                nameof(parameter));

        var sqlParameter = new SqlParameter(parameter.Name, DBNull.Value)
        {
            TypeName = parameter.TypeName,
            SqlDbType = SqlDbType.Structured,
        };

        // An empty sequence cannot be streamed as records: SqlClient rejects DBNull for a structured
        // parameter ("Table-valued parameters cannot be DBNull"), so an empty table-valued parameter is
        // sent as an unset (null) value. A non-empty sequence is streamed lazily (one reused
        // SqlDataRecord), so a large set is never buffered in memory.
        sqlParameter.Value = BuildRecords(value);
        return sqlParameter;
    }

    private IEnumerable<SqlDataRecord>? BuildRecords(TableParameterValue value)
    {
        var columns = value.GetColumns(this);
        var metadata = new SqlMetaData[columns.Count];
        for (var i = 0; i < columns.Count; i++)
            metadata[i] = BuildMetaData(columns[i]);

        // An empty set is bound as an unset (null) value: SqlClient rejects DBNull for a structured
        // parameter and also rejects an empty record sequence ("Enumerable doesn't contain any records").
        if (value.Count == 0)
            return null;

        // A known non-empty collection can always be re-enumerated from the source.
        if (value.Count is not null)
            return EnumerateRecords(value.Rows, null, null, columns, metadata);

        // An unknown/lazy source is peeked once at bind time with a dedicated enumerator: no first row
        // means the set is empty (bind null); otherwise the already-started enumerator is handed to the
        // first enumeration (so a one-shot source still works) while later enumerations restart from the
        // source (so a re-enumerable source works repeatedly).
        var enumerator = value.Rows.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            enumerator.Dispose();
            return null;
        }

        return new PeekedRecordSequence(value.Rows, enumerator, enumerator.Current, columns, metadata);
    }

    // The returned sequence is re-enumerable when the source is: every GetEnumerator that does not own
    // the peeked enumerator starts a fresh enumeration of the source and allocates its own
    // SqlDataRecord, so executing the same descriptor twice yields the full set each time.
    private static IEnumerable<SqlDataRecord> EnumerateRecords(
        IEnumerable<object> rows,
        IEnumerator<object>? started,
        object? first,
        IReadOnlyList<TableParameterColumn> columns,
        SqlMetaData[] metadata)
    {
        var record = new SqlDataRecord(metadata);

        if (started is not null)
        {
            try
            {
                yield return Project(record, first!, columns);

                while (started.MoveNext())
                    yield return Project(record, started.Current, columns);
            }
            finally
            {
                started.Dispose();
            }

            yield break;
        }

        foreach (var row in rows)
            yield return Project(record, row, columns);
    }

    private static SqlDataRecord Project(SqlDataRecord record, object row, IReadOnlyList<TableParameterColumn> columns)
    {
        for (var i = 0; i < columns.Count; i++)
            record.SetValue(i, ToSqlValue(columns[i].GetValue(row), columns[i].ClrType) ?? DBNull.Value);

        return record;
    }

    /// <summary>
    /// Wraps a source whose emptiness was checked by peeking one row. The first enumeration consumes the
    /// already-started enumerator (including the peeked row) and disposes it in its finally; later
    /// enumerations restart from the source. If the parameter is never enumerated (the command is never
    /// executed), the peeked enumerator is left to the GC: an ordinary LINQ/iterator enumerator holds no
    /// unmanaged resource, so pass a materialized collection when the source owns one.
    /// </summary>
    private sealed class PeekedRecordSequence : IEnumerable<SqlDataRecord>
    {
        private readonly IEnumerable<object> _rows;
        private readonly IReadOnlyList<TableParameterColumn> _columns;
        private readonly SqlMetaData[] _metadata;
        private IEnumerator<object>? _peeked;
        private object? _first;

        internal PeekedRecordSequence(
            IEnumerable<object> rows,
            IEnumerator<object> peeked,
            object first,
            IReadOnlyList<TableParameterColumn> columns,
            SqlMetaData[] metadata)
        {
            _rows = rows;
            _peeked = peeked;
            _first = first;
            _columns = columns;
            _metadata = metadata;
        }

        public IEnumerator<SqlDataRecord> GetEnumerator()
        {
            var peeked = _peeked;
            var first = _first;
            _peeked = null;
            _first = null;

            return peeked is null
                ? EnumerateRecords(_rows, null, null, _columns, _metadata).GetEnumerator()
                : EnumerateRecords(_rows, peeked, first, _columns, _metadata).GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // The metadata type is chosen from the column's CLR type, so a value that needs a wider/coerced
    // provider representation is converted to the matching CLR type before SetValue.
    private static object? ToSqlValue(object? value, Type clrType)
    {
        if (value is null)
            return null;

        var type = Nullable.GetUnderlyingType(clrType) ?? clrType;

        if (type.IsEnum)
            return Convert.ChangeType(value, Enum.GetUnderlyingType(type), CultureInfo.InvariantCulture);
        if (type == typeof(char))
            return value.ToString();
        if (type == typeof(sbyte))
            return (short)(sbyte)value;
        if (type == typeof(ushort))
            return (int)(ushort)value;
        if (type == typeof(uint))
            return (long)(uint)value;
        if (type == typeof(ulong))
            return (decimal)(ulong)value;

        return value;
    }

    // The fixed-width scalar mappings: the CLR type decides the SQL type without any extra
    // length/precision/scale. Types that need those are handled by BuildSizedMetaData.
    private static readonly Dictionary<Type, SqlDbType> ScalarSqlDbTypes = new()
    {
        [typeof(bool)] = SqlDbType.Bit,
        [typeof(sbyte)] = SqlDbType.SmallInt,
        [typeof(byte)] = SqlDbType.TinyInt,
        [typeof(short)] = SqlDbType.SmallInt,
        [typeof(ushort)] = SqlDbType.Int,
        [typeof(int)] = SqlDbType.Int,
        [typeof(uint)] = SqlDbType.BigInt,
        [typeof(long)] = SqlDbType.BigInt,
        [typeof(float)] = SqlDbType.Real,
        [typeof(double)] = SqlDbType.Float,
        [typeof(Guid)] = SqlDbType.UniqueIdentifier,
        [typeof(DateTime)] = SqlDbType.DateTime2,
        [typeof(DateTimeOffset)] = SqlDbType.DateTimeOffset,
        [typeof(DateOnly)] = SqlDbType.Date,
        [typeof(TimeOnly)] = SqlDbType.Time,
    };

    private static SqlMetaData BuildMetaData(TableParameterColumn column)
    {
        var type = Nullable.GetUnderlyingType(column.ClrType) ?? column.ClrType;

        // SQL Server has no native duration type: a TimeSpan column is written as a bigint in ticks
        // (the same rule as the bulk-copy path).
        if (type == typeof(TimeSpan))
            type = typeof(long);

        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);

        if (ScalarSqlDbTypes.TryGetValue(type, out var dbType))
            return new SqlMetaData(column.Name, dbType);

        return BuildSizedMetaData(column, type);
    }

    // The mappings that carry a max length / precision / scale, kept explicit because SqlMetaData has
    // no single constructor for them.
    private static SqlMetaData BuildSizedMetaData(TableParameterColumn column, Type type)
    {
        if (type == typeof(char))
            return new SqlMetaData(column.Name, SqlDbType.NChar, 1);
        if (type == typeof(string))
            return new SqlMetaData(column.Name, SqlDbType.NVarChar, -1);
        if (type == typeof(byte[]))
            return new SqlMetaData(column.Name, SqlDbType.VarBinary, -1);
        if (type == typeof(ulong))
            return new SqlMetaData(column.Name, SqlDbType.Decimal, precision: 20, scale: 0);

        // A decimal column uses the declared precision/scale when the property maps one; otherwise
        // SQL Server's historical TVP default (38, 18) is kept.
        if (type == typeof(decimal))
        {
            if (column.DecimalPrecision is { } precision)
                return new SqlMetaData(column.Name, SqlDbType.Decimal, precision: (byte)precision, scale: (byte)(column.DecimalScale ?? 0));

            return new SqlMetaData(column.Name, SqlDbType.Decimal, precision: 38, scale: 18);
        }

        throw new NotSupportedException(
            $"SQL Server table-valued parameters do not support the CLR type {type.Name} (column '{column.Name}').");
    }

    /// <summary>
    /// Maps projected numeric columns by reading the raw value and converting it to the projected CLR
    /// type, because SqlClient typed getters throw when the field type does not match. A
    /// <see cref="TimeSpan"/> projection is dispatched per row between a native <c>time</c> field and an
    /// integer-backed duration.
    /// </summary>
    /// <param name="column">The projected column being read.</param>
    /// <param name="param">The data-reader expression the accessor is built from.</param>
    /// <returns>An expression that reads and converts the column value.</returns>
    [ContextIndependentColumnMapping]
    public override Expression MapColumnExpression(SelectExpression column, Expression param)
    {
        // A converted column owns its reader type; the numeric widening below must not bypass the
        // converter.
        if (column.Converter is not null)
            return base.MapColumnExpression(column, param);

        var type = Nullable.GetUnderlyingType(column.PropertyType) ?? column.PropertyType;

        if (type == typeof(SqlServerGeometry) || type == typeof(SqlServerGeography))
        {
            var method = type == typeof(SqlServerGeometry) ? ReadSpatialGeometryMethod : ReadSpatialGeographyMethod;
            return Expression.Call(method, Expression.Convert(param, typeof(SqlDataReader)), Expression.Constant(column.Index));
        }

        if (type == typeof(Vector))
            return MapVectorColumn(column, param);

        if (type == typeof(TimeSpan))
        {
            // SqlClient returns a native TimeSpan for time/timefromparts, while a mapped duration property
            // stays bigint and reaches the same mapper. The storage type is only known once the reader is
            // open, so dispatch on the runtime field type: a native value is already a TimeSpan and must
            // not be scaled by DurationUnit, an integer keeps the legacy read through the base mapping.
            var timeIndex = Expression.Constant(column.Index);
            var fieldType = Expression.Variable(typeof(Type), "fieldType");
            var assign = Expression.Assign(fieldType, Expression.Call(param, GetFieldTypeMI, timeIndex));

            Expression native = Expression.Convert(
                Expression.Call(param, GetValueMethod, timeIndex),
                typeof(TimeSpan));

            if (native.Type != column.PropertyType)
                native = Expression.Convert(native, column.PropertyType);

            var timeValue = Expression.Block(
                [fieldType],
                assign,
                Expression.Condition(
                    Expression.ReferenceEqual(fieldType, Expression.Constant(typeof(TimeSpan), typeof(Type))),
                    native,
                    base.MapColumnExpression(column, param)));

            if (column.Nullable)
            {
                // The native unbox must not see DBNull, so the null policy short-circuits before it.
                return Expression.Condition(
                    Expression.Call(param, IsDBNullMI, timeIndex),
                    Expression.Constant(null, column.PropertyType),
                    timeValue);
            }

            if (column.DefaultOnNull)
            {
                // A non-nullable *OrDefault scalar: SQL NULL means no row, so return default(T).
                return Expression.Condition(
                    Expression.Call(param, IsDBNullMI, timeIndex),
                    Expression.Default(column.PropertyType),
                    timeValue);
            }

            return timeValue;
        }

        if (!IsNumeric(type))
            return base.MapColumnExpression(column, param);

        // SqlClient typed getters are strict: reading an int column through GetInt64 throws, and a
        // computed numeric expression can be wider than the projected CLR type. The storage type is only
        // known once the reader is open, so dispatch on the runtime field type and read with the typed
        // getter that matches it, converting with the matching typed Convert overload (no per-row box).
        var index = Expression.Constant(column.Index);
        var value = BuildNumericValue(param, index, type, column.PropertyType);

        if (column.Nullable)
        {
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Constant(null, column.PropertyType),
                value);
        }

        if (column.DefaultOnNull)
        {
            // A non-nullable *OrDefault scalar: SQL NULL means no row, so return default(T) rather than
            // letting ChangeType(DBNull) throw.
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Default(column.PropertyType),
                value);
        }

        return value;
    }

    private static Expression MapVectorColumn(SelectExpression column, Expression param)
    {
        var index = Expression.Constant(column.Index);
        var rawValue = Expression.Call(param, GetValueMethod, index);
        var readVector = Expression.Call(
            typeof(SqlServerVectorMapper).GetMethod(
                nameof(SqlServerVectorMapper.Read),
                BindingFlags.NonPublic | BindingFlags.Static)!,
            rawValue);

        if (column.Nullable)
        {
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Constant(null, column.PropertyType),
                readVector);
        }

        if (column.DefaultOnNull)
        {
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Default(column.PropertyType),
                readVector);
        }

        return readVector;
    }

    /// <summary>
    /// Builds the numeric read for the buffered mapper. The mapper is compiled before the reader is
    /// open, so the column's storage type is unknown; the accessor reads <see cref="IDataRecord.GetFieldType"/>
    /// once per row and selects the typed getter for that storage type, converting with the matching
    /// typed <c>Convert.To&lt;Target&gt;(storage)</c> overload (shared with the CSV typed hook via
    /// <see cref="GetNumericGetter"/> and <see cref="GetTypedConversion"/>). This keeps the per-row path
    /// free of the <c>GetValue</c>/<c>Convert.ChangeType</c> box. A storage type outside the closed
    /// numeric set falls back to the legacy boxing path so an exotic computed projection still reads.
    /// </summary>
    /// <param name="record">The data-reader expression the accessor is built from.</param>
    /// <param name="index">The constant column ordinal.</param>
    /// <param name="target">The projection's non-nullable CLR numeric type.</param>
    /// <param name="propertyType">The projection's declared type (the nullable wrapper when present).</param>
    /// <returns>An expression that reads the column without boxing a supported numeric storage type.</returns>
    private static Expression BuildNumericValue(Expression record, Expression index, Type target, Type propertyType)
    {
        var fieldType = Expression.Variable(typeof(Type), "fieldType");
        var assign = Expression.Assign(fieldType, Expression.Call(record, GetFieldTypeMI, index));

        Expression result = BuildBoxingFallback(record, index, target, propertyType);

        for (var i = NumericFieldTypes.Length - 1; i >= 0; i--)
        {
            var storage = NumericFieldTypes[i];
            var storageGetter = GetNumericGetter(storage)!;
            Expression read;
            if (storage == target)
            {
                read = Expression.Call(record, storageGetter, index);
            }
            else
            {
                // Every closed numeric source/destination pair has a typed Convert overload (7x7).
                var conversion = GetTypedConversion(target, storage)!;
                read = Expression.Call(conversion, Expression.Call(record, storageGetter, index));
            }

            if (read.Type != propertyType)
                read = Expression.Convert(read, propertyType);

            result = Expression.Condition(
                Expression.ReferenceEqual(fieldType, Expression.Constant(storage, typeof(Type))),
                read,
                result);
        }

        return Expression.Block([fieldType], assign, result);
    }

    /// <summary>
    /// The legacy object-based numeric read (<c>Convert.ChangeType(GetValue(index), target)</c>), kept as
    /// the fallback arm of the runtime field-type dispatch so a storage type outside the closed numeric
    /// set still materializes exactly as before.
    /// </summary>
    /// <param name="record">The data-reader expression the accessor is built from.</param>
    /// <param name="index">The constant column ordinal.</param>
    /// <param name="target">The projection's non-nullable CLR numeric type.</param>
    /// <param name="propertyType">The projection's declared type (the nullable wrapper when present).</param>
    /// <returns>An expression that reads the boxed value and converts it with <see cref="Convert.ChangeType(object, Type)"/>.</returns>
    private static Expression BuildBoxingFallback(Expression record, Expression index, Type target, Type propertyType)
        => Expression.Convert(
            Expression.Call(ChangeTypeMethod, Expression.Call(record, GetValueMethod, index), Expression.Constant(target)),
            propertyType);

    /// <summary>
    /// CSV-terminal variant of <see cref="MapColumnExpression"/>: for an unconverted numeric column it
    /// reads the value with the typed getter of the reader's actual storage type (<paramref name="storageType"/>)
    /// and converts it with the matching static <c>Convert.To&lt;Target&gt;(storage)</c> overload. It shares
    /// the getter/conversion lookup with the buffered mapper (<see cref="MapColumnExpression"/>), which
    /// resolves the same pairing from the runtime <see cref="IDataRecord.GetFieldType"/>.
    /// </summary>
    /// <param name="column">The projected column being read.</param>
    /// <param name="record">The data-reader expression the accessor is built from.</param>
    /// <param name="storageType">The reader's CLR field type for the column's ordinal.</param>
    /// <returns>An expression that reads and converts the column value without boxing.</returns>
    protected override Expression MapTypedColumnExpression(SelectExpression column, Expression record, Type storageType)
    {
        // A converted column owns its reader type; the numeric widening below must not bypass the converter.
        if (column.Converter is not null)
            return base.MapTypedColumnExpression(column, record, storageType);

        var target = Nullable.GetUnderlyingType(column.PropertyType) ?? column.PropertyType;

        if (!IsNumeric(target))
            return base.MapTypedColumnExpression(column, record, storageType);

        var storage = Nullable.GetUnderlyingType(storageType) ?? storageType;
        var index = Expression.Constant(column.Index);

        var storageGetter = GetNumericGetter(storage);
        if (storageGetter is null || !IsNumeric(storage))
            throw new NotSupportedException(
                $"The CSV terminal cannot read the column '{column.PropertyName}' without boxing: SQL Server reported the storage type '{storageType.Name}' for a numeric projection of '{target.Name}', and there is no typed getter for it. Project a column whose storage type is one of byte, short, int, long, float, double or decimal, or materialise the query and format the value yourself.");

        Expression value;
        if (storage == target)
        {
            value = Expression.Call(record, storageGetter, index);
        }
        else
        {
            var conversion = GetTypedConversion(target, storage);
            if (conversion is null)
                throw new NotSupportedException(
                    $"The CSV terminal cannot read the column '{column.PropertyName}' without boxing: there is no typed Convert.To{target.Name}({storage.Name}) overload to convert the storage type '{storageType.Name}' to the projected type '{target.Name}'. Project a supported numeric type, or materialise the query and format the value yourself.");

            value = Expression.Call(conversion, Expression.Call(record, storageGetter, index));
        }

        if (value.Type != column.PropertyType)
            value = Expression.Convert(value, column.PropertyType);

        if (column.Nullable)
        {
            return Expression.Condition(
                Expression.Call(record, IsDBNullMI, index),
                Expression.Constant(null, column.PropertyType),
                value);
        }

        if (column.DefaultOnNull)
        {
            // A non-nullable *OrDefault scalar: SQL NULL means no row, so return default(T).
            return Expression.Condition(
                Expression.Call(record, IsDBNullMI, index),
                Expression.Default(column.PropertyType),
                value);
        }

        return value;
    }

    /// <summary>
    /// The typed CSV hook reads an unconverted numeric column with the storage-typed getter of the
    /// reader's actual field type, so a numeric column that <see cref="MapColumnExpression"/> would
    /// widen through <c>GetValue</c> must not be rejected before the reader reports its storage type.
    /// A converted column keeps its converter and a non-numeric column is not handled by the typed
    /// hook, so both keep the default rejection.
    /// </summary>
    protected override bool SupportsTypedColumnMapping(SelectExpression column)
    {
        if (column.Converter is not null)
            return false;

        var type = Nullable.GetUnderlyingType(column.PropertyType) ?? column.PropertyType;
        return IsNumeric(type);
    }

    private static MethodInfo? GetNumericGetter(Type type) => type switch
    {
        _ when type == typeof(byte) => GetByteMI,
        _ when type == typeof(short) => GetInt16MI,
        _ when type == typeof(int) => GetInt32MI,
        _ when type == typeof(long) => GetInt64MI,
        _ when type == typeof(float) => GetFloatMI,
        _ when type == typeof(double) => GetDoubleMI,
        _ when type == typeof(decimal) => GetDecimalMI,
        _ => null,
    };

    private static MethodInfo? GetTypedConversion(Type target, Type storage)
    {
        var name = target == typeof(byte) ? nameof(Convert.ToByte)
            : target == typeof(short) ? nameof(Convert.ToInt16)
            : target == typeof(int) ? nameof(Convert.ToInt32)
            : target == typeof(long) ? nameof(Convert.ToInt64)
            : target == typeof(float) ? nameof(Convert.ToSingle)
            : target == typeof(double) ? nameof(Convert.ToDouble)
            : target == typeof(decimal) ? nameof(Convert.ToDecimal)
            : null;

        return name is null ? null : typeof(Convert).GetMethod(name, [storage]);
    }

    private static bool IsNumeric(Type type) => type == typeof(byte) || type == typeof(short)
        || type == typeof(int) || type == typeof(long) || type == typeof(float)
        || type == typeof(double) || type == typeof(decimal);

    /// <summary>
    /// <c>SqlBulkCopy</c> writes explicit identity values through <c>SqlBulkCopyOptions.KeepIdentity</c> (no
    /// manual <c>SET IDENTITY_INSERT</c> is needed on this path, unlike the portable insert), and has no form
    /// that skips a conflicting row: an <c>IgnoreDuplicates</c> request therefore falls back to the portable
    /// path in Auto and is refused by name in Native. The selection itself is made once in the builder.
    /// </summary>
    bool IBulkInsertNativeOptions.SupportsNativeKeepIdentity => true;

    /// <inheritdoc cref="IBulkInsertNativeOptions.SupportsNativeIgnoreDuplicates"/>
    bool IBulkInsertNativeOptions.SupportsNativeIgnoreDuplicates => false;

    /// <summary>
    /// Runs the provider-scoped contract on the portable path, so an explicit
    /// <see cref="BulkInsertMode.Portable"/> honours the same <c>KeepNulls=false</c> equivalence as the
    /// native flag: the option is accepted only where writing the supplied value is indistinguishable from
    /// letting the destination DEFAULT apply, and refused by name otherwise. The scope owns no server state.
    /// </summary>
    /// <param name="command">The bulk-insert command.</param>
    /// <returns>The scope to dispose after the write.</returns>
    IDisposable IBulkInsertPortableScope.BeginPortableBulkInsertScope(BulkInsertCommand command)
    {
        EnsureKeepNullsIsDefaultEquivalent(command);
        return NoBulkInsertScope.Instance;
    }

    /// <summary>
    /// The portable INSERT ... VALUES statement always sends the supplied value, so <c>KeepNulls=false</c>
    /// is honoured only for a default-equivalent shape: every written column must be nullable and must not
    /// declare a SQL default. Both halves are checked before any row is read.
    /// </summary>
    /// <param name="command">The bulk-insert command.</param>
    /// <exception cref="NotSupportedException">The written shape is not default-equivalent.</exception>
    private void EnsureKeepNullsIsDefaultEquivalent(BulkInsertCommand command)
    {
        if (command.Options.KeepNulls is not false)
            return;

        var nullability = new NullabilityInfoContext();
        var nonNullable = new List<string>(command.Columns.Count);
        foreach (var column in command.Columns)
        {
            if (nullability.Create(column.PropertyInfo).WriteState != NullabilityState.Nullable)
                nonNullable.Add(column.ColumnName);
        }

        if (nonNullable.Count > 0)
        {
            throw new NotSupportedException(
                "BulkInsertOptions.KeepNulls=false cannot be honoured by the SQL Server bulk paths: the write always sends the supplied value, and only an omitted column "
                + "lets the destination DEFAULT apply. The request is accepted only for a default-equivalent shape, where every written column is nullable; "
                + $"the non-nullable input column(s) {string.Join(", ", nonNullable.Select(name => $"'{name}'"))} break that shape. "
                + "Use KeepNulls=true, or write the DEFAULT explicitly.");
        }

        // A nullable input alone is not enough: a non-NULL SQL default would be silently skipped, so the
        // option would be accepted and inert. Only the catalog answers that half of the equivalence.
        var destination = BulkInsertDestination.From(command.Options);
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in command.Columns)
            written.Add(SqlMutationBuilder.ResolveColumnName(column, NamingConvention));

        var defaulted = ReadColumnsWithSqlDefault(
                SqlMutationBuilder.ResolveTableName(command.TableName, command.IsTableNameAuto, command.EntityType, NamingConvention),
                destination.Schema ?? destination.Database)
            .Where(written.Contains)
            .ToList();

        if (defaulted.Count == 0)
            return;

        throw new NotSupportedException(
            "BulkInsertOptions.KeepNulls=false cannot be honoured by the SQL Server bulk paths: the write always sends the supplied value, and only an omitted column "
            + $"lets the destination DEFAULT apply. The written column(s) {string.Join(", ", defaulted.Select(name => $"'{name}'"))} declare a SQL default, "
            + "so a NULL input would be written as NULL instead of the default. Use KeepNulls=true, or write the DEFAULT explicitly.");
    }

    /// <summary>
    /// Reads the nullable columns of <paramref name="table"/> that declare a SQL default constraint. This is
    /// the half of the <c>KeepNulls=false</c> equivalence that exists only in the schema, so it is read from
    /// the catalog. Internal and virtual so the SQL-generation tests, which own no server, can supply the
    /// schema facts instead of opening a connection.
    /// </summary>
    /// <param name="table">The physical table name.</param>
    /// <param name="schema">The destination schema, or <see langword="null"/> for the caller's default schema.</param>
    /// <returns>The column names that declare a SQL default.</returns>
    internal virtual IReadOnlyList<string> ReadColumnsWithSqlDefault(string table, string? schema)
    {
        EnsureConnectionOpen();

        var escapedTable = EscapeSqlLiteral(table);
        var schemaPredicate = schema is null
            ? "s.name = schema_name()"
            : $"s.name = '{EscapeSqlLiteral(schema)}'";

        var defaulted = new List<string>();
        using var select = CreateCommand(
            "select c.name from sys.columns c "
            + "join sys.tables t on t.object_id = c.object_id "
            + "join sys.schemas s on s.schema_id = t.schema_id "
            + $"where t.name = '{escapedTable}' and {schemaPredicate} "
            + "and c.is_nullable = 1 and c.default_object_id <> 0");

        using var reader = select.ExecuteReader();
        while (reader.Read())
        {
            if (!reader.IsDBNull(0))
                defaulted.Add(reader.GetString(0));
        }

        return defaulted;
    }

    // Identifiers come from the mapped metadata and the destination options, never from user SQL text; the
    // quote is escaped so a name can never terminate the literal.
    private static string EscapeSqlLiteral(string value) => value.Replace("'", "''", StringComparison.Ordinal);

    /// <summary>The scope returned when the portable path needs no provider state.</summary>
    private sealed class NoBulkInsertScope : IDisposable
    {
        internal static readonly NoBulkInsertScope Instance = new();

        private NoBulkInsertScope()
        {
        }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Writes the rows of a bulk-insert command through <c>SqlBulkCopy</c>. The base hook signature cannot carry the
    /// whole-invocation <see cref="TimeSpan"/> budget or the SQL Server option group, so the provider
    /// re-implements the internal bulk executor and keeps the protected hooks as a compatibility fallback.
    /// </summary>
    /// <param name="command">The bulk-insert command.</param>
    /// <returns>The number of rows written.</returns>
    int IBulkInsertExecutor.BulkInsert(BulkInsertCommand command)
    {
        DemandBulkInsertAccess(command);
        var rows = command.SyncRows
            ?? throw new InvalidOperationException("BulkInsert is synchronous but the source is async; use BulkInsertAsync instead.");

        // The internal-transaction request is validated against the context's current transaction before
        // any row is read (an external transaction plus UseInternalTransaction is refused by name).
        var useInternalTransaction = ValidateAndResolveInternalTransaction(command);

        using var deadline = BulkInsertDeadline.Start(command.Timeout, CancellationToken.None);
        return WriteRows(
            SqlMutationBuilder.RenderBulkTarget(Dialect, QuoteIdentifiers, command, NamingConvention),
            ResolveColumnNames(command.Columns),
            command.Columns,
            rows,
            deadline,
            command.TimeoutSeconds,
            command.Batch?.MaxBatchSize,
            command.Progress,
            command.NotifyEvery,
            command.BulkCopy,
            useInternalTransaction,
            command.KeepIdentity);
    }

    /// <summary>Asynchronously writes the rows of a bulk-insert command through <c>SqlBulkCopy</c>.</summary>
    /// <param name="command">The bulk-insert command.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of rows written.</returns>
    async Task<int> IBulkInsertExecutor.BulkInsertAsync(BulkInsertCommand command, CancellationToken cancellationToken)
    {
        DemandBulkInsertAccess(command);
        var rows = command.AsyncRows ?? new SyncToAsyncEnumerable<object?[]>(command.SyncRows!);
        var useInternalTransaction = ValidateAndResolveInternalTransaction(command);

        using var deadline = BulkInsertDeadline.Start(command.Timeout, cancellationToken);
        return await WriteRowsAsync(
            SqlMutationBuilder.RenderBulkTarget(Dialect, QuoteIdentifiers, command, NamingConvention),
            ResolveColumnNames(command.Columns),
            command.Columns,
            rows,
            deadline,
            command.TimeoutSeconds,
            command.Batch?.MaxBatchSize,
            command.Progress,
            command.NotifyEvery,
            command.BulkCopy,
            useInternalTransaction,
            command.KeepIdentity).ConfigureAwait(false);
    }

    /// <summary>
    /// Compatibility entry point for the base hook: writes <paramref name="rows"/> through
    /// <c>SqlBulkCopy</c> with the budget expressed in whole seconds. The executor path above carries the
    /// full <see cref="TimeSpan"/> budget and the SQL Server option group; this hook never requests an
    /// internal transaction.
    /// </summary>
    /// <param name="tableName">The rendered target table reference (schema-qualified, quoted when configured).</param>
    /// <param name="columnNames">The convention-resolved (unquoted) written column names, in row order.</param>
    /// <param name="columns">The mapped columns, in row order.</param>
    /// <param name="rows">The rows to write; each array matches <paramref name="columnNames"/> by ordinal.</param>
    /// <param name="commandTimeoutSeconds">The <c>Timeout</c> budget in whole seconds, or <see langword="null"/> for the 30s default.</param>
    /// <param name="maxBatchSize">The <c>SqlBulkCopy.BatchSize</c> in rows, or <see langword="null"/> for the driver default (0).</param>
    /// <param name="progress">Called with the cumulative written-row count on each native progress tick, or <see langword="null"/>.</param>
    /// <param name="notifyEvery">The progress reporting interval in rows.</param>
    /// <param name="bulkCopy">The bulk-copy flags requested by the caller.</param>
    /// <returns>The number of rows written.</returns>
    protected override int BulkInsertRows(string tableName, IReadOnlyList<string> columnNames, IReadOnlyList<IPropertyMetadata> columns, IEnumerable<object?[]> rows, int? commandTimeoutSeconds, int? maxBatchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy)
    {
        using var deadline = BulkInsertDeadline.Start(commandTimeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null, CancellationToken.None);
        return WriteRows(tableName, columnNames, columns, rows, deadline, commandTimeoutSeconds, maxBatchSize, progress, notifyEvery, bulkCopy, useInternalTransaction: false, keepIdentity: columns.Any(property => property.IsIdentity));
    }

    /// <summary>Asynchronously writes <paramref name="rows"/> through <c>SqlBulkCopy</c>.</summary>
    /// <param name="tableName">The rendered target table reference (schema-qualified, quoted when configured).</param>
    /// <param name="columnNames">The convention-resolved (unquoted) written column names, in row order.</param>
    /// <param name="columns">The mapped columns, in row order.</param>
    /// <param name="rows">The rows to write; each array matches <paramref name="columnNames"/> by ordinal.</param>
    /// <param name="commandTimeoutSeconds">The <c>Timeout</c> budget in whole seconds, or <see langword="null"/> for the 30s default.</param>
    /// <param name="maxBatchSize">The <c>SqlBulkCopy.BatchSize</c> in rows, or <see langword="null"/> for the driver default (0).</param>
    /// <param name="progress">Called with the cumulative written-row count on each native progress tick, or <see langword="null"/>.</param>
    /// <param name="notifyEvery">The progress reporting interval in rows.</param>
    /// <param name="bulkCopy">The bulk-copy flags requested by the caller.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of rows written.</returns>
    protected override async Task<int> BulkInsertRowsAsync(string tableName, IReadOnlyList<string> columnNames, IReadOnlyList<IPropertyMetadata> columns, IAsyncEnumerable<object?[]> rows, int? commandTimeoutSeconds, int? maxBatchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy, CancellationToken cancellationToken)
    {
        using var deadline = BulkInsertDeadline.Start(commandTimeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null, cancellationToken);
        return await WriteRowsAsync(tableName, columnNames, columns, rows, deadline, commandTimeoutSeconds, maxBatchSize, progress, notifyEvery, bulkCopy, useInternalTransaction: false, keepIdentity: columns.Any(property => property.IsIdentity)).ConfigureAwait(false);
    }

    private int WriteRows(string tableName, IReadOnlyList<string> columnNames, IReadOnlyList<IPropertyMetadata> columns, IEnumerable<object?[]> rows, BulkInsertDeadline deadline, int? commandTimeoutSeconds, int? maxBatchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy, bool useInternalTransaction, bool keepIdentity)
    {
        EnsureConnectionOpen();
        var table = BuildTable(columnNames, columns);
        var count = 0;

        foreach (var row in rows)
        {
            deadline.ThrowIfCancelled();
            table.Rows.Add(row);
            count++;
        }

        using (table)
        {
            using var bulk = CreateBulkCopy(
                tableName,
                columnNames,
                ResolveBulkCopyTimeout(deadline.Remaining, commandTimeoutSeconds),
                ResolveBatchSize(maxBatchSize),
                progress,
                notifyEvery,
                bulkCopy,
                useInternalTransaction,
                keepIdentity);

            try
            {
                bulk.WriteToServer(table);
            }
            catch (Microsoft.Data.OperationAbortedException ex) when (ex.InnerException is OperationCanceledException cancelled)
            {
                throw deadline.Translate(cancelled);
            }
            catch (SqlException) when (deadline.IsExpired)
            {
                throw deadline.TimedOut();
            }
        }

        deadline.ThrowIfCancelled();
        return count;
    }

    private async Task<int> WriteRowsAsync(string tableName, IReadOnlyList<string> columnNames, IReadOnlyList<IPropertyMetadata> columns, IAsyncEnumerable<object?[]> rows, BulkInsertDeadline deadline, int? commandTimeoutSeconds, int? maxBatchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy, bool useInternalTransaction, bool keepIdentity)
    {
        var table = BuildTable(columnNames, columns);
        var count = 0;

        using (table)
        {
            try
            {
                await EnsureConnectionOpenAsync(deadline.Token).ConfigureAwait(false);

                await foreach (var row in rows.WithCancellation(deadline.Token).ConfigureAwait(false))
                {
                    deadline.ThrowIfCancelled();
                    table.Rows.Add(row);
                    count++;
                }

                using var bulk = CreateBulkCopy(
                    tableName,
                    columnNames,
                    ResolveBulkCopyTimeout(deadline.Remaining, commandTimeoutSeconds),
                    ResolveBatchSize(maxBatchSize),
                    progress,
                    notifyEvery,
                    bulkCopy,
                    useInternalTransaction,
                    keepIdentity);

                await bulk.WriteToServerAsync(table, deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException cancellation)
            {
                throw deadline.Translate(cancellation);
            }
            catch (Microsoft.Data.OperationAbortedException ex) when (ex.InnerException is OperationCanceledException cancelled)
            {
                throw deadline.Translate(cancelled);
            }
            catch (SqlException) when (deadline.IsExpired)
            {
                throw deadline.TimedOut();
            }
        }

        deadline.ThrowIfCancelled();
        return count;
    }

    /// <summary>
    /// Resolves the SQL Server option group of the command and refuses an external transaction combined
    /// with <c>UseInternalTransaction=true</c> before any row is read.
    /// </summary>
    /// <param name="command">The bulk-insert command.</param>
    /// <returns>Whether the driver should run its own internal transaction.</returns>
    private bool ValidateAndResolveInternalTransaction(BulkInsertCommand command)
    {
        var requested = command.SqlServer?.UseInternalTransaction == true;
        ValidateInternalTransaction(requested, ((ITransactionManager)this).CurrentTransaction);
        return requested;
    }

    /// <summary>
    /// Refuses <c>UseInternalTransaction=true</c> when the context already runs an external transaction:
    /// the driver would open its own transaction inside the caller's, which is neither supported nor
    /// meaningful. Naming both keeps the conflict diagnosable.
    /// </summary>
    /// <param name="useInternalTransaction">Whether the internal transaction was requested.</param>
    /// <param name="externalTransaction">The context's current transaction, or <see langword="null"/>.</param>
    /// <exception cref="NotSupportedException">Both an external transaction and the internal transaction are present.</exception>
    internal static void ValidateInternalTransaction(bool useInternalTransaction, DbTransaction? externalTransaction)
    {
        if (!useInternalTransaction || externalTransaction is null)
            return;

        throw new NotSupportedException(
            $"SqlServerBulkInsertOptions.UseInternalTransaction=true cannot be combined with an external transaction ({externalTransaction.GetType().Name}): "
            + "SqlBulkCopy would open its own transaction inside the caller's transaction. Commit or roll back the external transaction first, or drop UseInternalTransaction.");
    }

    /// <summary>
    /// The driver timeout of the copy: the <em>remaining</em> whole-invocation budget in seconds, never the
    /// whole request re-applied per batch. Without a nextorm budget the configured seconds (or the 30s
    /// driver default) apply. Always at least one second, because <c>BulkCopyTimeout = 0</c> means infinite.
    /// </summary>
    /// <param name="remaining">The time left in the budget, or <see langword="null"/> when no budget was requested.</param>
    /// <param name="configuredSeconds">The configured budget in whole seconds, or <see langword="null"/>.</param>
    /// <returns>The <c>SqlBulkCopy.BulkCopyTimeout</c> in seconds.</returns>
    internal static int ResolveBulkCopyTimeout(TimeSpan? remaining, int? configuredSeconds)
    {
        if (remaining is not { } left)
            return configuredSeconds ?? 30;

        return left.TotalSeconds >= int.MaxValue
            ? int.MaxValue
            : Math.Max(1, (int)Math.Ceiling(left.TotalSeconds));
    }

    /// <summary>
    /// The driver batch size: an unset <c>MaxBatchSize</c> stays the driver default <c>0</c> (one batch),
    /// never <c>1</c>.
    /// </summary>
    /// <param name="maxBatchSize">The requested rows per batch, or <see langword="null"/>.</param>
    /// <returns>The <c>SqlBulkCopy.BatchSize</c> value.</returns>
    internal static int ResolveBatchSize(int? maxBatchSize) => maxBatchSize ?? 0;

    private string[] ResolveColumnNames(IReadOnlyList<IPropertyMetadata> columns)
    {
        var names = new string[columns.Count];
        for (var i = 0; i < names.Length; i++)
            names[i] = SqlMutationBuilder.ResolveColumnName(columns[i], NamingConvention);

        return names;
    }

    private SqlBulkCopy CreateBulkCopy(string tableName, IReadOnlyList<string> columnNames, int bulkCopyTimeoutSeconds, int batchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy, bool useInternalTransaction, bool keepIdentity)
    {
        var connection = (SqlConnection)GetConnection();
        var transaction = (this as ITransactionManager)?.CurrentTransaction as SqlTransaction;

        return CreateBulkCopy(connection, transaction, tableName, columnNames, bulkCopyTimeoutSeconds, batchSize, progress, notifyEvery, bulkCopy, useInternalTransaction, keepIdentity);
    }

    /// <summary>
    /// Builds the configured <c>SqlBulkCopy</c>. The connection is used as given (no open is attempted
    /// here), so the batch size, timeout and option flags are observable in unit tests without a server.
    /// </summary>
    /// <param name="connection">The connection the copy runs on.</param>
    /// <param name="transaction">The external transaction, or <see langword="null"/>.</param>
    /// <param name="tableName">The rendered target table reference.</param>
    /// <param name="columnNames">The written column names, in row order.</param>
    /// <param name="bulkCopyTimeoutSeconds">The driver timeout in seconds.</param>
    /// <param name="batchSize">The driver batch size (<c>0</c> for one batch).</param>
    /// <param name="progress">Called with the cumulative written-row count on each native tick, or <see langword="null"/>.</param>
    /// <param name="notifyEvery">The progress reporting interval in rows.</param>
    /// <param name="bulkCopy">The bulk-copy flags requested by the caller.</param>
    /// <param name="useInternalTransaction">Whether the driver runs its own internal transaction.</param>
    /// <param name="keepIdentity">Whether explicit identity values are written (<c>SqlBulkCopyOptions.KeepIdentity</c>).</param>
    /// <returns>The configured <c>SqlBulkCopy</c>.</returns>
    internal static SqlBulkCopy CreateBulkCopy(SqlConnection connection, SqlTransaction? transaction, string tableName, IReadOnlyList<string> columnNames, int bulkCopyTimeoutSeconds, int batchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy, bool useInternalTransaction, bool keepIdentity = false)
    {
        var bulk = new SqlBulkCopy(connection, MapBulkCopyOptions(bulkCopy.CheckConstraints, bulkCopy.TableLock, bulkCopy.KeepNulls, bulkCopy.FireTriggers, useInternalTransaction, keepIdentity), transaction)
        {
            DestinationTableName = tableName,
            BulkCopyTimeout = bulkCopyTimeoutSeconds,
            BatchSize = batchSize,
        };

        for (var i = 0; i < columnNames.Count; i++)
            bulk.ColumnMappings.Add(columnNames[i], columnNames[i]);

        if (progress is not null)
        {
            bulk.NotifyAfter = notifyEvery;
            bulk.SqlRowsCopied += (_, e) => progress((int)e.RowsCopied);
        }

        return bulk;
    }

    internal static SqlBulkCopyOptions MapBulkCopyOptions(bool checkConstraints, bool tableLock, bool keepNulls, bool fireTriggers, bool useInternalTransaction = false, bool keepIdentity = false)
    {
        var options = SqlBulkCopyOptions.Default;
        if (checkConstraints)
            options |= SqlBulkCopyOptions.CheckConstraints;
        if (tableLock)
            options |= SqlBulkCopyOptions.TableLock;
        if (keepNulls)
            options |= SqlBulkCopyOptions.KeepNulls;
        if (fireTriggers)
            options |= SqlBulkCopyOptions.FireTriggers;
        if (useInternalTransaction)
            options |= SqlBulkCopyOptions.UseInternalTransaction;
        if (keepIdentity)
            options |= SqlBulkCopyOptions.KeepIdentity;

        return options;
    }

    private DataTable BuildTable(IReadOnlyList<string> columnNames, IReadOnlyList<IPropertyMetadata> columns)
    {
        var table = new DataTable();
        for (var i = 0; i < columnNames.Count; i++)
        {
            var type = Nullable.GetUnderlyingType(columns[i].PropertyInfo.PropertyType) ?? columns[i].PropertyInfo.PropertyType;
            // SQL Server has no native duration type, so a TimeSpan column is written as a bigint in
            // the declared unit; the value array (and therefore the DataTable column) holds the long.
            if (type == typeof(TimeSpan) && !Dialect.SupportsNativeDuration)
                type = typeof(long);

            table.Columns.Add(columnNames[i], type);
        }

        return table;
    }
}
