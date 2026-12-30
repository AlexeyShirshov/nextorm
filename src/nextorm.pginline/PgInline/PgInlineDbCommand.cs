using System.Data;
using System.Data.Common;

namespace NextORM.Postgres;

/// <summary>
/// ADO.NET command over the PgInline engine behind a <see cref="PgInlineDbConnection"/>. The
/// statement text is the PostgreSQL text the Nextorm planner rendered for the Npgsql path
/// (<c>@name</c> placeholders); execution translates it to the positional form the engine binds,
/// converts the bound CLR values, and dispatches through the enlisted native transaction when the
/// command carries one, otherwise through the engine session itself. Results are fully buffered
/// by the engine, so the reader is a cursor over the buffered rows.
/// </summary>
internal sealed class PgInlineDbCommand : DbCommand
{
    private readonly PgInlineDbParameterCollection _parameters = [];
    private string _commandText = string.Empty;
    private int _commandTimeout;
    private CommandType _commandType = CommandType.Text;
    private UpdateRowSource _updatedRowSource = UpdateRowSource.Both;
    private DbConnection? _connection;
    private DbTransaction? _transaction;
    private bool _disposed;

    internal PgInlineDbCommand(PgInlineDbConnection connection)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
    }

    /// <inheritdoc/>
#pragma warning disable CS8765 // The framework annotates these setters as accepting null while the getters return non-null; assignments coalesce null to empty.
    public override string CommandText
    {
        get => _commandText;
        set => _commandText = value ?? string.Empty;
    }
#pragma warning restore CS8765

    /// <inheritdoc/>
    public override int CommandTimeout
    {
        get => _commandTimeout;
        set => _commandTimeout = value;
    }

    /// <inheritdoc/>
    public override CommandType CommandType
    {
        get => _commandType;
        set => _commandType = value;
    }

    /// <inheritdoc/>
    public override UpdateRowSource UpdatedRowSource
    {
        get => _updatedRowSource;
        set => _updatedRowSource = value;
    }

    /// <inheritdoc/>
    public override bool DesignTimeVisible { get; set; }

    /// <inheritdoc/>
    protected override DbConnection? DbConnection
    {
        get => _connection;
        set => _connection = value;
    }

    /// <inheritdoc/>
    protected override DbTransaction? DbTransaction
    {
        get => _transaction;
        set
        {
            if (value is not null)
            {
                if (value is not PgInlineDbTransaction transaction)
                    throw new ArgumentException(
                        $"Only a PgInline transaction can be enlisted on a PgInline command; got '{value.GetType().FullName}'.",
                        nameof(value));

                if (!ReferenceEquals(transaction.OwnerConnection, _connection))
                    throw new ArgumentException(
                        "The transaction belongs to a different PgInline connection than this command.",
                        nameof(value));
            }

            _transaction = value;
        }
    }

    /// <inheritdoc/>
    protected override DbParameterCollection DbParameterCollection => _parameters;

    /// <inheritdoc/>
    protected override DbParameter CreateDbParameter() => new PgInlineDbParameter(string.Empty, null);

    /// <inheritdoc/>
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        if (behavior.HasFlag(CommandBehavior.SequentialAccess))
            return OpenSequentialReaderAsync(behavior, default).GetAwaiter().GetResult();
        var result = ExecuteQuery();
        var connection = _connection as PgInlineDbConnection;
        return new PgInlineDbDataReader(result, connection, closeConnectionOnDispose: behavior.HasFlag(CommandBehavior.CloseConnection));
    }

    protected override Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
        => behavior.HasFlag(CommandBehavior.SequentialAccess)
            ? OpenSequentialReaderAsync(behavior, cancellationToken)
            : base.ExecuteDbDataReaderAsync(behavior, cancellationToken);

    private async Task<DbDataReader> OpenSequentialReaderAsync(CommandBehavior behavior, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var (connection, sql, values) = BindQuery();
        var options = new global::PgInline.PgCommandOptions(token, null);
        var traceId = PgInlineFieldEvents.NextId();
        if (traceId != 0)
            PgInlineFieldEvents.Log.Start(traceId);
        global::PgInline.PgRowReader reader;
        if (_transaction is PgInlineDbTransaction transaction)
        {
            transaction.ThrowIfCompleted("execute a command in");
            reader = await transaction.Inner.OpenReaderAsync(sql, options, values).ConfigureAwait(false);
        }
        else
        {
            reader = await connection.Engine.OpenReaderAsync(sql, options, values).ConfigureAwait(false);
        }

        try
        {
            PgInlineSequentialField.Validate(reader);
            return new PgInlineSequentialDbDataReader(reader,
                behavior.HasFlag(CommandBehavior.CloseConnection) ? connection : null, traceId);
        }
        catch
        {
            await reader.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc/>
    public override int ExecuteNonQuery()
    {
        var result = ExecuteQuery();
        return (int)(result.AffectedRows ?? result.Rows.Count);
    }

    /// <inheritdoc/>
    public override object? ExecuteScalar()
    {
        var result = ExecuteQuery();
        if (result.Fields.Count == 0 || result.Rows.Count == 0)
            return null;

        var reader = new PgInlineDbDataReader(result, _connection as PgInlineDbConnection, closeConnectionOnDispose: false);
        return reader.Read() ? reader.GetValue(0) : null;
    }

    /// <inheritdoc/>
    public override void Prepare()
    {
        // Binding is translated per execution against the live parameter collection; there is no
        // server-side prepare step to perform up front.
    }

    /// <inheritdoc/>
    public override void Cancel()
    {
        // Execution is buffered and synchronous inside the engine; there is nothing to cancel.
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _disposed = true;

        base.Dispose(disposing);
    }

    private global::PgInline.PgResult ExecuteQuery()
    {
        var (connection, sql, values) = BindQuery();
        if (_transaction is PgInlineDbTransaction transaction)
        {
            transaction.ThrowIfCompleted("execute a command in");
            return transaction.Inner.Query(sql, values);
        }

        return connection.Engine.Query(sql, values);
    }

    private (PgInlineDbConnection Connection, string Sql, global::PgInline.PgParameter[] Values) BindQuery()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PgInlineDbCommand));

        if (_connection is not PgInlineDbConnection connection)
            throw new InvalidOperationException("The PgInline command is not attached to a PgInline connection.");

        connection.ThrowIfDisposed();

        var names = new string[_parameters.Count];
        var values = new global::PgInline.PgParameter[_parameters.Count];
        for (var i = 0; i < _parameters.Count; i++)
        {
            var parameter = (DbParameter)_parameters[i]!;
            names[i] = parameter.ParameterName ?? string.Empty;
            values[i] = connection.Executor.BindParameter(parameter.Value);
        }

        return (connection, PgInlineSqlTranslator.Translate(_commandText, names), values);
    }
}
