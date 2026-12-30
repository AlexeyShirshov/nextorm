// trigger-ci-build
using System.Text;
using PgRowReader = PgInline.PgRowReader;

namespace NextORM.Postgres;

/// <summary>Streams one PostgreSQL field. The owning row reader retains the session reservation.</summary>
internal sealed class PgInlineFieldStream(PgRowReader reader, int ordinal, byte[] first, bool binary, int traceId) : Stream
{
    private byte[] _chunk = first;
    private int _position;
    private int _hexHigh = -1;
    private int _escapeDigits;
    private int _escapeValue;
    private BinaryMode _mode;
    private bool _disposed;

    private enum BinaryMode { Start, PrefixSlash, Hex, Escape }

    public override bool CanRead => !_disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    internal TextReader AsTextReader() => new StreamReader(this, new UTF8Encoding(false, true),
        detectEncodingFromByteOrderMarks: false);

    public override int Read(byte[] buffer, int offset, int count)
        => ReadAsync(buffer.AsMemory(offset, count)).GetAwaiter().GetResult();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (buffer.IsEmpty)
            return 0;

        var written = 0;
        while (true)
        {
            if (_chunk.Length == 0)
            {
                if (_hexHigh >= 0 || _escapeDigits != 0 || _mode == BinaryMode.PrefixSlash)
                    throw new InvalidDataException("Incomplete PgInline bytea representation.");
                return Delivered(written);
            }

            if (_position == _chunk.Length)
            {
                // Return available client bytes before asking PgInline for another transport portion.
                if (written != 0)
                    return Delivered(written);
                _chunk = await TakeAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidDataException("Unexpected NULL in a PgInline field continuation.");
                _position = 0;
                continue;
            }

            if (!binary)
            {
                var count = Math.Min(buffer.Length, _chunk.Length - _position);
                _chunk.AsMemory(_position, count).CopyTo(buffer);
                _position += count;
                return Delivered(count);
            }

            var decoded = DecodeByte(_chunk[_position++]);
            if (decoded >= 0)
            {
                buffer.Span[written++] = (byte)decoded;
                if (written == buffer.Length)
                    return Delivered(written);
            }
        }
    }

    private int Delivered(int count)
    {
        if (traceId != 0 && count != 0)
            PgInlineFieldEvents.Log.Delivered(traceId, ordinal, count);
        return count;
    }

    private async Task<byte[]?> TakeAsync(CancellationToken token)
    {
        var pending = reader.ReadFieldChunkAsync(ordinal, token);
        if (traceId != 0 && !pending.IsCompleted)
            PgInlineFieldEvents.Log.TransportPending(traceId, ordinal);
        var portion = await pending.ConfigureAwait(false);
        PgInlineFieldEvents.RecordTransport(traceId, ordinal, portion);
        return portion;
    }

    // Consume the hex prefix/nibbles or the bytea escape sequence incrementally.
    private int DecodeByte(byte value)
    {
        if (_mode == BinaryMode.Start)
        {
            if (value == '\\')
            {
                _mode = BinaryMode.PrefixSlash;
                return -1;
            }
            _mode = BinaryMode.Escape;
        }
        else if (_mode == BinaryMode.PrefixSlash)
        {
            if (value == 'x')
            {
                _mode = BinaryMode.Hex;
                return -1;
            }
            _mode = BinaryMode.Escape;
            _escapeDigits = 1;
        }

        if (_mode == BinaryMode.Hex)
        {
            var nibble = Hex(value);
            if (_hexHigh < 0)
            {
                _hexHigh = nibble;
                return -1;
            }
            var decoded = (_hexHigh << 4) | nibble;
            _hexHigh = -1;
            return decoded;
        }

        if (_escapeDigits == 0)
        {
            if (value != '\\')
                return value;
            _escapeDigits = 1;
            return -1;
        }
        if (_escapeDigits == 1 && value == '\\')
        {
            _escapeDigits = 0;
            return value;
        }
        if (value is < (byte)'0' or > (byte)'7' || _escapeDigits == 1 && value > '3')
            throw new InvalidDataException("Invalid PgInline bytea escape.");
        _escapeValue = (_escapeValue << 3) | (value - '0');
        if (++_escapeDigits != 4)
            return -1;
        var result = _escapeValue;
        _escapeValue = _escapeDigits = 0;
        return result;
    }

    private static int Hex(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        _ => throw new InvalidDataException("Invalid PgInline bytea hex digit."),
    };

    internal async ValueTask DrainAsync(CancellationToken token)
    {
        while (_chunk.Length != 0)
            _chunk = await TakeAsync(token).ConfigureAwait(false)
                ?? throw new InvalidDataException("Unexpected NULL in a PgInline field continuation.");
        _position = 0;
        _disposed = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _disposed = true;
        base.Dispose(disposing);
    }
}
