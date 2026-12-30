using System.Text;
using PgRowReader = PgInline.PgRowReader;

namespace NextORM.Postgres;

/// <summary>Sequences a single projected field without invoking the materializing row API.</summary>
internal sealed class PgInlineSequentialField(PgRowReader reader, int traceId, int ordinal = 0)
{
    private const uint ByteaOid = 17;
    private const uint TextOid = 25;
    private const uint VarcharOid = 1043;
    private const uint CharOid = 1042;
    private const string EndOfResult = "The current result has ended; use NextResultAsync to move to the next result.";
    private PgInlineFieldStream? _field;
    private bool _positioned;
    private bool _ended;
    private string?[]? _prefix;

    internal static void Validate(PgRowReader reader, int ordinal = 0, Type? requested = null)
    {
        if (reader.Fields.Count != ordinal + 1 ||
            reader.Fields[ordinal].TypeOid is not (ByteaOid or TextOid or VarcharOid or CharOid))
            throw new NotSupportedException("Sequential PgInline field streaming requires one bytea or text-family field as its last result column.");
        if (requested is not null && (requested == typeof(Stream)) != (reader.Fields[ordinal].TypeOid == ByteaOid))
            throw new NotSupportedException("Select a bytea field for Stream or a text-family field for TextReader.");
    }

    internal bool IsBinary => reader.Fields[ordinal].TypeOid == ByteaOid;
    internal bool IsNull => _positioned
        ? _field is null
        : throw new InvalidOperationException("No current PgInline sequential field.");

    internal async ValueTask<bool> ReadAsync(CancellationToken token)
    {
        if (_ended)
            return false;
        if (_field is not null)
            await _field.DrainAsync(token).ConfigureAwait(false);
        _field = null;
        _positioned = false;
        byte[]? first;
        try
        {
            first = await reader.ReadFieldChunkAsync(0, token).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception) when (exception.Message == EndOfResult)
        {
            // PgInline 0.1.13 signals CommandComplete via this exception, not a field sentinel.
            _ended = true;
            return false;
        }
        if (ordinal != 0)
        {
            _prefix = new string?[reader.FieldCount];
            for (var i = 0; i < ordinal; i++)
            {
                _prefix[i] = await ReadScalarAsync(first, i, token).ConfigureAwait(false);
                first = await reader.ReadFieldChunkAsync(i + 1, token).ConfigureAwait(false);
            }
        }

        PgInlineFieldEvents.RecordTransport(traceId, ordinal, first);
        if (first is not null)
            _field = new PgInlineFieldStream(reader, ordinal, first, IsBinary, traceId);
        _positioned = true;
        return true;
    }

    private async ValueTask<string?> ReadScalarAsync(byte[]? first, int index, CancellationToken token)
    {
        if (first is null)
            return null;
        using var value = new PgInlineFieldStream(reader, index, first, binary: false, traceId: 0);
        using var text = value.AsTextReader();
        return await text.ReadToEndAsync(token).ConfigureAwait(false);
    }

    internal PgInlineBufferedRow CapturePrefix()
    {
        var result = new global::PgInline.PgResult([], [_prefix ?? new string?[reader.FieldCount]])
        {
            Fields = reader.Fields,
        };
        return new PgInlineBufferedRow(result, 0);
    }

    internal Stream GetStream() => IsBinary
        ? GetField()
        : throw new InvalidOperationException("The sequential PgInline field is not bytea.");

    internal TextReader GetTextReader() => !IsBinary
        ? GetField().AsTextReader()
        : throw new InvalidOperationException("The sequential PgInline field is not text.");

    internal void Invalidate() => _field?.Dispose();

    private PgInlineFieldStream GetField() => !IsNull
        ? _field!
        : throw new InvalidOperationException("The PostgreSQL field is NULL.");
}
