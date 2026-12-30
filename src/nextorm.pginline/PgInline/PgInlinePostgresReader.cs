using System.Text.Json;
using NextORM.Core;
using PgRowReader = PgInline.PgRowReader;

namespace NextORM.Postgres;

/// <summary>
/// One streamed row of a PgInline <see cref="PgRowReader"/>, exposed to the same compiled Nextorm
/// column mapping the buffered path uses. No ADO.NET reader or stand-in is involved.
/// </summary>
internal sealed class PgInlineStreamRow(PgRowReader reader) : IPgInlineRow
{
    private readonly PgRowReader _reader = reader ?? throw new ArgumentNullException(nameof(reader));

    public T Get<T>(int ordinal, global::PgInline.PgCodec<T> codec) => _reader.Get(ordinal, codec);
    public uint TypeOid(int ordinal) => _reader.Fields[ordinal].TypeOid;

    /// <inheritdoc/>
    public bool IsDBNull(int ordinal) => _reader.IsNull(ordinal);

    /// <inheritdoc/>
    public short GetInt16(int ordinal) => Get<short>(ordinal);

    /// <inheritdoc/>
    public int GetInt32(int ordinal) => Get<int>(ordinal);

    /// <inheritdoc/>
    public long GetInt64(int ordinal) => Get<long>(ordinal);

    /// <inheritdoc/>
    public string GetString(int ordinal) => Get<string>(ordinal);

    /// <inheritdoc/>
    public decimal GetDecimal(int ordinal) => Get<decimal>(ordinal);

    /// <inheritdoc/>
    public bool GetBoolean(int ordinal) => Get<bool>(ordinal);

    /// <inheritdoc/>
    public double GetDouble(int ordinal) => Get<double>(ordinal);

    /// <inheritdoc/>
    public float GetSingle(int ordinal) => Get<float>(ordinal);

    /// <inheritdoc/>
    public DateTime GetDateTime(int ordinal) => Get<DateTime>(ordinal);

    /// <inheritdoc/>
    public DateTimeOffset GetDateTimeOffset(int ordinal) => Get<DateTimeOffset>(ordinal);

    /// <inheritdoc/>
    public Guid GetGuid(int ordinal) => Get<Guid>(ordinal);

    /// <inheritdoc/>
    public DateOnly GetDateOnly(int ordinal) => Get<DateOnly>(ordinal);

    /// <inheritdoc/>
    public TimeOnly GetTimeOnly(int ordinal) => Get<TimeOnly>(ordinal);

    /// <inheritdoc/>
    public byte[] GetByteArray(int ordinal) => Get<byte[]>(ordinal);

    /// <inheritdoc/>
    public JsonElement GetJsonElement(int ordinal) => Get<JsonElement>(ordinal);

    /// <inheritdoc/>
    public string GetText(int ordinal)
    {
        if (IsDBNull(ordinal))
            throw new InvalidOperationException(
                $"Column {ordinal} is SQL NULL and cannot be read as non-nullable 'String' on the PgInline streaming query path.");

        return _reader.GetText(ordinal) ?? string.Empty;
    }

    /// <inheritdoc/>
    public Stream OpenStream(int ordinal) => throw new InvalidOperationException("Open the field before materializing the PgInline row.");

    /// <inheritdoc/>
    public TextReader OpenTextReader(int ordinal) => throw new InvalidOperationException("Open the field before materializing the PgInline row.");

    private T Get<T>(int ordinal)
    {
        if (IsDBNull(ordinal))
            throw new InvalidOperationException(
                $"Column {ordinal} is SQL NULL and cannot be read as non-nullable '{typeof(T).Name}' on the PgInline streaming query path.");

        return _reader.Get<T>(ordinal);
    }
}

/// <summary>
/// A forward-only streamed reader over a Nextorm PostgreSQL query executed through the owned
/// PgInline engine. The statement comes from the same neutral Nextorm planner and the rows are
/// materialised by the same compiled column mapping as the buffered path, but rows are read from
/// the engine's live <c>PgRowReader</c> one at a time instead of buffering the whole result set.
/// Dispose (or dispose asynchronously) the reader before issuing another command on the same
/// executor or transaction.
/// </summary>
/// <typeparam name="TResult">The materialised row type.</typeparam>
internal sealed class PgInlinePostgresReader<TResult> : IDisposable, IAsyncDisposable
{
    private readonly PgRowReader _reader;
    private readonly Func<IPgInlineRow, TResult> _mapper;
    private readonly PgInlineStreamRow _row;
    private readonly PgInlineSequentialField? _field;
    private readonly PgInlineSequentialRow? _sequentialRow;
    private TResult _current = default!;
    private bool _hasCurrent;
    private bool _disposed;

    internal PgInlinePostgresReader(PgRowReader reader, Func<IPgInlineRow, TResult> mapper, SelectExpression? sequentialField, int traceId)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
        _row = new PgInlineStreamRow(reader);
        if (sequentialField is not null)
        {
            var ordinal = sequentialField.Index;
            PgInlineSequentialField.Validate(reader, ordinal, sequentialField.PropertyType);
            _field = new PgInlineSequentialField(reader, traceId, ordinal);
            _sequentialRow = new PgInlineSequentialRow(_field, ordinal);
        }
    }

    /// <summary>The number of columns in the result set.</summary>
    public int FieldCount => _reader.FieldCount;

    /// <summary>The column names of the result set, in result order.</summary>
    public IReadOnlyList<string> Columns
    {
        get
        {
            var fields = _reader.Fields;
            var columns = new string[fields.Count];
            for (var i = 0; i < columns.Length; i++)
                columns[i] = fields[i].Name;

            return columns;
        }
    }

    /// <summary>The command tag reported by the engine for the statement.</summary>
    public string CommandTag => _reader.CommandTag;

    /// <summary>The affected-row count reported by the engine, or <see langword="null"/> for a query.</summary>
    public long? AffectedRows => _reader.AffectedRows;

    /// <summary>
    /// The materialised row of the latest successful <see cref="Read"/> or
    /// <see cref="ReadAsync(CancellationToken)"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">No row has been read yet, or the last read ended the result set.</exception>
    /// <exception cref="ObjectDisposedException">The reader has been disposed.</exception>
    public TResult Current
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_hasCurrent)
                throw new InvalidOperationException("No current PgInline streaming row is available; call Read() or ReadAsync(...) and check that it returned true.");

            return _current;
        }
    }

    /// <summary>
    /// Advances to the next row and materialises it into <typeparamref name="TResult"/>.
    /// </summary>
    /// <returns><see langword="true"/> when a row was read; <see langword="false"/> when the result set is exhausted.</returns>
    /// <exception cref="ObjectDisposedException">The reader has been disposed.</exception>
    public bool Read()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_field is not null)
            return ReadAsync().GetAwaiter().GetResult();
        if (!_reader.Read())
        {
            _hasCurrent = false;
            _current = default!;
            return false;
        }

        _current = _mapper(_row);
        _hasCurrent = true;
        return true;
    }

    /// <summary>
    /// Asynchronously advances to the next row and materialises it into <typeparamref name="TResult"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the row advance.</param>
    /// <returns>A task producing <see langword="true"/> when a row was read; <see langword="false"/> when the result set is exhausted.</returns>
    /// <exception cref="ObjectDisposedException">The reader has been disposed.</exception>
    public async Task<bool> ReadAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_field is not null)
        {
            _hasCurrent = await _field.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (_hasCurrent)
            {
                _sequentialRow!.Prepare();
                _current = _mapper(_sequentialRow);
            }
            else
            {
                _current = default!;
            }
            return _hasCurrent;
        }
        if (!await _reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            _hasCurrent = false;
            _current = default!;
            return false;
        }

        _current = _mapper(_row);
        _hasCurrent = true;
        return true;
    }

    /// <summary>Releases the streaming reader. The owning executor or transaction stays usable.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _hasCurrent = false;
        _current = default!;
        _field?.Invalidate();
        _reader.Dispose();
    }

    /// <summary>Asynchronously releases the streaming reader. The owning executor or transaction stays usable.</summary>
    /// <returns>A task that completes when the reader has been released.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        _hasCurrent = false;
        _current = default!;
        _field?.Invalidate();
        await _reader.DisposeAsync().ConfigureAwait(false);
    }
}
