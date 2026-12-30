using System.Collections;
using System.Data.Common;
using PgRowReader = PgInline.PgRowReader;

namespace NextORM.Postgres;

internal sealed class PgInlineSequentialDbDataReader(
    PgRowReader reader, PgInlineDbConnection? closeOnDispose, int traceId) : DbDataReader
{
    private readonly PgInlineSequentialField _field = new(reader, traceId);
    private bool _pendingRow;
    private bool _closed;
    private bool? _hasRows;

    public override bool HasRows
    {
        get
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (!_hasRows.HasValue)
                _hasRows = _pendingRow = _field.ReadAsync(default).GetAwaiter().GetResult();
            return _hasRows.Value;
        }
    }

    public override int Depth => 0;
    public override bool IsClosed => _closed;
    public override int FieldCount => 1;
    public override int RecordsAffected => reader.AffectedRows is long rows ? checked((int)rows) : -1;
    public override object this[int ordinal] => GetValue(ordinal);
    public override object this[string name] => GetValue(GetOrdinal(name));
    public override string GetName(int ordinal) => reader.Fields[CheckOrdinal(ordinal)].Name;
    public override string GetDataTypeName(int ordinal) => GetFieldType(ordinal) == typeof(byte[]) ? "bytea" : "text";
    public override Type GetFieldType(int ordinal) => CheckOrdinal(ordinal) == 0 && _field.IsBinary ? typeof(byte[]) : typeof(string);
    public override int GetOrdinal(string name) => reader.GetOrdinal(name);
    public override bool IsDBNull(int ordinal) => CheckOrdinal(ordinal) == 0 && _field.IsNull;
    public override Stream GetStream(int ordinal) => CheckOrdinal(ordinal) == 0 ? _field.GetStream() : throw new IndexOutOfRangeException();
    public override TextReader GetTextReader(int ordinal) => CheckOrdinal(ordinal) == 0 ? _field.GetTextReader() : throw new IndexOutOfRangeException();

    public override bool Read() => ReadAsync(default).GetAwaiter().GetResult();

    public override async Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (_pendingRow)
        {
            _pendingRow = false;
            return true;
        }
        var found = await _field.ReadAsync(cancellationToken).ConfigureAwait(false);
        _hasRows ??= found;
        return found;
    }

    public override bool NextResult() => NextResultAsync(default).GetAwaiter().GetResult();

    public override async Task<bool> NextResultAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        _field.Invalidate();
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            throw new NotSupportedException("Sequential PgInline field streaming accepts only one result set.");
        return false;
    }

    public override void Close()
    {
        if (_closed)
            return;
        _closed = true;
        _field.Invalidate();
        try { reader.Dispose(); }
        finally { closeOnDispose?.Close(); }
    }

    public override async ValueTask DisposeAsync()
    {
        if (_closed)
            return;
        _closed = true;
        _field.Invalidate();
        try { await reader.DisposeAsync().ConfigureAwait(false); }
        finally { closeOnDispose?.Close(); }
    }

    public override IEnumerator GetEnumerator() => new DbEnumerator(this);
    private static int CheckOrdinal(int ordinal) => ordinal == 0 ? ordinal : throw new IndexOutOfRangeException();
    private static NotSupportedException BufferedGetter() =>
        new("Use GetStream or GetTextReader for a sequential PgInline field; use an ordinary command for buffered getters.");
    public override object GetValue(int ordinal) => IsDBNull(ordinal) ? DBNull.Value : throw BufferedGetter();
    public override int GetValues(object[] values) => throw BufferedGetter();
    public override bool GetBoolean(int ordinal) => throw BufferedGetter();
    public override byte GetByte(int ordinal) => throw BufferedGetter();
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => throw BufferedGetter();
    public override char GetChar(int ordinal) => throw BufferedGetter();
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => throw BufferedGetter();
    public override DateTime GetDateTime(int ordinal) => throw BufferedGetter();
    public override decimal GetDecimal(int ordinal) => throw BufferedGetter();
    public override double GetDouble(int ordinal) => throw BufferedGetter();
    public override float GetFloat(int ordinal) => throw BufferedGetter();
    public override Guid GetGuid(int ordinal) => throw BufferedGetter();
    public override short GetInt16(int ordinal) => throw BufferedGetter();
    public override int GetInt32(int ordinal) => throw BufferedGetter();
    public override long GetInt64(int ordinal) => throw BufferedGetter();
    public override string GetString(int ordinal) => throw BufferedGetter();
}
