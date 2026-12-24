using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using MySqlConnector;
using NextORM.Core;
using NextORM.MySql;

namespace NextORM.MariaDb;

/// <summary>
/// Data context for MariaDB. Reuses the <c>MySqlConnector</c> connection and parameter behaviour of
/// <see cref="MySqlDataContext"/> but renders SQL through <c>MariaDbDialect</c>.
/// </summary>
public class MariaDbDataContext : MySqlDataContext
{
    private readonly ISqlDialect _dialect;

    /// <summary>
    /// Creates a MariaDB context that owns a connection built lazily from
    /// <paramref name="connectionString"/>. The context is unversioned: no version-gated form is
    /// emitted.
    /// </summary>
    /// <param name="connectionString">The connection string used to create the <c>MySqlConnection</c>.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataContextBuilder</c>.</param>
    public MariaDbDataContext(string connectionString, DataContextBuilder optionsBuilder)
        : base(connectionString, optionsBuilder)
        => _dialect = MariaDbDialect.Instance;

    /// <summary>
    /// Creates a MariaDB context over a caller-supplied connection, which the context does not
    /// dispose. The context is unversioned: no version-gated form is emitted.
    /// </summary>
    /// <param name="connection">An already-created <c>DbConnection</c> owned by the caller.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataContextBuilder</c>.</param>
    public MariaDbDataContext(DbConnection connection, DataContextBuilder optionsBuilder)
        : base(connection, optionsBuilder)
        => _dialect = MariaDbDialect.Instance;

    /// <summary>
    /// Creates a MariaDB context from the builder alone. The builder must configure routing and name a
    /// default topology; its host supplies the connection, so no connection string is passed here.
    /// </summary>
    /// <param name="optionsBuilder">The options collected from <c>DataContextBuilder</c>.</param>
    /// <exception cref="InvalidOperationException">The builder configures no routing, or no default topology.</exception>
    public MariaDbDataContext(DataContextBuilder optionsBuilder)
        : base(null, null, optionsBuilder, null)
        => _dialect = MariaDbDialect.Instance;

    /// <summary>
    /// Creates a version-aware MariaDB context that owns a connection built lazily from
    /// <paramref name="connectionString"/>. MariaDB 13.0+ exposes <c>UPDATE ... RETURNING</c>.
    /// </summary>
    /// <param name="connectionString">The connection string used to create the <c>MySqlConnection</c>.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataContextBuilder</c>.</param>
    /// <param name="serverVersion">The MariaDB server version, or <see langword="null"/> for unset.</param>
    public MariaDbDataContext(string connectionString, DataContextBuilder optionsBuilder, Version? serverVersion)
        : base(connectionString, null, optionsBuilder, serverVersion)
        => _dialect = serverVersion is null ? MariaDbDialect.Instance : new MariaDbDialect(serverVersion);

    /// <summary>
    /// Creates a version-aware MariaDB context over a caller-supplied connection, which the context
    /// does not dispose. MariaDB 13.0+ exposes <c>UPDATE ... RETURNING</c>.
    /// </summary>
    /// <param name="connection">An already-created <c>DbConnection</c> owned by the caller.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataContextBuilder</c>.</param>
    /// <param name="serverVersion">The MariaDB server version, or <see langword="null"/> for unset.</param>
    public MariaDbDataContext(DbConnection connection, DataContextBuilder optionsBuilder, Version? serverVersion)
        : base(null, connection, optionsBuilder, serverVersion)
        => _dialect = serverVersion is null ? MariaDbDialect.Instance : new MariaDbDialect(serverVersion);

    private static readonly MethodInfo IsDbNullMi = typeof(IDataRecord).GetMethod(nameof(IDataRecord.IsDBNull))!;
    private static readonly MethodInfo GetFieldValueMi = typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetFieldValue), [typeof(int)])!;

    /// <summary>The MariaDB SQL dialect (version-aware when a server version was supplied).</summary>
    public override ISqlDialect Dialect => _dialect;

    /// <summary>
    /// Creates a <c>MySqlParameter</c> for a descriptor. A vector value binds as its packed MariaDB
    /// <c>VECTOR</c> bytes (one little-endian float32 per dimension, probed on MariaDB 12.2.2: the
    /// text form is rejected by the server for distance operands and <c>VECTOR</c> columns alike);
    /// every other value keeps the MySQL binding.
    /// </summary>
    /// <param name="name">The parameter name, without the provider prefix.</param>
    /// <param name="value">The parameter value, or <see langword="null"/>.</param>
    /// <returns>A new MySQL parameter configured from <paramref name="value"/>.</returns>
    public override DbParameter CreateParam(string name, object? value)
    {
        if (value is IVectorValue vector)
            return new MySqlParameter(name, MariaDbVectorBytes.ToLittleEndianBytes(vector))
            {
                MySqlDbType = MySqlDbType.Binary
            };

        return base.CreateParam(name, value);
    }

    /// <summary>
    /// Command-aware variant of <see cref="CreateParam(string, object?)"/>: a vector value is packed
    /// to MariaDB <c>VECTOR</c> bytes before the command mints the parameter, so the query-execution
    /// path (which never reaches the name/value overload on MySQL/MariaDB) binds the same bytes.
    /// </summary>
    /// <param name="command">The executing command the parameter will be added to.</param>
    /// <param name="name">The parameter name, without the provider prefix.</param>
    /// <param name="value">The parameter value, or <see langword="null"/>.</param>
    /// <returns>A new parameter configured from <paramref name="value"/>.</returns>
    protected internal override DbParameter CreateParam(DbCommand command, string name, object? value)
    {
        if (value is IVectorValue vector)
        {
            var parameter = base.CreateParam(command, name, MariaDbVectorBytes.ToLittleEndianBytes(vector));
            parameter.DbType = DbType.Binary;
            return parameter;
        }

        return base.CreateParam(command, name, value);
    }

    /// <summary>
    /// Maps a MariaDB <c>VECTOR</c> column to the shared <see cref="Vector"/> value: the driver
    /// returns the packed float32 bytes, which are unpacked with dimensions and ordered values
    /// preserved. Every other column uses the base MySQL mapping.
    /// </summary>
    /// <param name="column">The projected column being read.</param>
    /// <param name="param">The data-reader expression the accessor is built from.</param>
    /// <returns>An expression that reads the column value.</returns>
    [ContextIndependentColumnMapping]
    public override Expression MapColumnExpression(SelectExpression column, Expression param)
    {
        var realType = Nullable.GetUnderlyingType(column.PropertyType) ?? column.PropertyType;
        if (column.Converter is null && realType == typeof(Vector))
            return MapVectorColumn(column, param);

        return base.MapColumnExpression(column, param);
    }

    private static Expression MapVectorColumn(SelectExpression column, Expression param)
    {
        var index = Expression.Constant(column.Index);
        var getter = Expression.Call(
            Expression.Convert(param, typeof(DbDataReader)),
            GetFieldValueMi.MakeGenericMethod(typeof(byte[])),
            index);
        var fromBytes = typeof(MariaDbVectorBytes).GetMethod(nameof(MariaDbVectorBytes.FromLittleEndianBytes))!;
        Expression value = Expression.Call(fromBytes, getter);

        if (value.Type != column.PropertyType)
            value = Expression.Convert(value, column.PropertyType);

        if (column.Nullable)
            return Expression.Condition(
                Expression.Call(param, IsDbNullMi, index),
                Expression.Constant(null, column.PropertyType),
                value);

        if (column.DefaultOnNull)
            return Expression.Condition(
                Expression.Call(param, IsDbNullMi, index),
                Expression.Default(column.PropertyType),
                value);

        return value;
    }

    /// <summary>
    /// MariaDB inherits the MySQL duration semantics but carries its own message: the refusal names the
    /// server the connection actually reached instead of borrowing the MySQL text.
    /// </summary>
    protected override string? TimeOnlyProjectionRefusal =>
        "TimeOnly projection refused for MariaDB: TIME is a duration; use TimeSpan or an explicit value converter.";
}
