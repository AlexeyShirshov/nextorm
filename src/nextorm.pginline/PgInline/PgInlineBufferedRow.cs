using System.Text.Json;
using PgResult = PgInline.PgResult;

namespace NextORM.Postgres;

/// <summary>
/// Provider-native row accessor used by the compiled Nextorm column mapping on the PgInline path.
/// Both the buffered <see cref="PgInlineBufferedRow"/> and the streaming
/// <see cref="PgInlineStreamRow"/> implement it, so the same compiled mapper runs over a buffered
/// result and over a streamed row without an ADO.NET reader or stand-in.
/// </summary>
internal interface IPgInlineRow
{
    /// <summary>Whether the column at <paramref name="ordinal"/> is SQL NULL in this row.</summary>
    bool IsDBNull(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as an <see cref="short"/>.</summary>
    short GetInt16(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as an <see cref="int"/>.</summary>
    int GetInt32(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="long"/>.</summary>
    long GetInt64(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="string"/>.</summary>
    string GetString(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="decimal"/>.</summary>
    decimal GetDecimal(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="bool"/>.</summary>
    bool GetBoolean(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="double"/>.</summary>
    double GetDouble(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="float"/>.</summary>
    float GetSingle(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="DateTime"/>.</summary>
    DateTime GetDateTime(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="DateTimeOffset"/>.</summary>
    DateTimeOffset GetDateTimeOffset(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="Guid"/>.</summary>
    Guid GetGuid(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="DateOnly"/>.</summary>
    DateOnly GetDateOnly(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="TimeOnly"/>.</summary>
    TimeOnly GetTimeOnly(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a byte array.</summary>
    byte[] GetByteArray(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="JsonElement"/>.</summary>
    JsonElement GetJsonElement(int ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as its PostgreSQL text representation.</summary>
    string GetText(int ordinal);

    T Get<T>(int ordinal, global::PgInline.PgCodec<T> codec);
    uint TypeOid(int ordinal);

    /// <summary>Opens the column at <paramref name="ordinal"/> as a row-local binary stream.</summary>
    Stream OpenStream(int ordinal);

    /// <summary>Opens the column at <paramref name="ordinal"/> as a row-local text reader.</summary>
    TextReader OpenTextReader(int ordinal);
}

/// <summary>
/// One buffered row of a PgInline result, read through the typed accessors the Nextorm column
/// mapping calls. This is deliberately not an ADO.NET reader: the PgInline path materialises from
/// the fully buffered <see cref="PgResult"/> the engine returned, so no
/// <c>DbDataReader</c>/<c>IDataRecord</c> stand-in is involved. A SQL NULL read through a typed
/// accessor fails loudly; the nullable and default-on-null wrappers the column mapping emits test
/// <see cref="IsDBNull(int)"/> first and never call the accessor for a NULL.
/// </summary>
internal sealed class PgInlineBufferedRow(PgResult result, int rowIndex) : IPgInlineRow
{
    private readonly PgResult _result = result ?? throw new ArgumentNullException(nameof(result));
    private readonly int _rowIndex = rowIndex;

    /// <summary>Whether the column at <paramref name="ordinal"/> is SQL NULL in this row.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns><see langword="true"/> when the column value is NULL.</returns>
    public bool IsDBNull(int ordinal) => _result.IsNull(_rowIndex, ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as an <see cref="short"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public short GetInt16(int ordinal) => Get<short>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as an <see cref="int"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public int GetInt32(int ordinal) => Get<int>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="long"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public long GetInt64(int ordinal) => Get<long>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="String"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public string GetString(int ordinal) => Get<string>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="Decimal"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public decimal GetDecimal(int ordinal) => Get<decimal>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="Boolean"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public bool GetBoolean(int ordinal) => Get<bool>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="Double"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public double GetDouble(int ordinal) => Get<double>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="Single"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public float GetSingle(int ordinal) => Get<float>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="DateTime"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public DateTime GetDateTime(int ordinal) => Get<DateTime>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="DateTimeOffset"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public DateTimeOffset GetDateTimeOffset(int ordinal) => Get<DateTimeOffset>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="Guid"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public Guid GetGuid(int ordinal) => Get<Guid>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="DateOnly"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public DateOnly GetDateOnly(int ordinal) => Get<DateOnly>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="TimeOnly"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public TimeOnly GetTimeOnly(int ordinal) => Get<TimeOnly>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a byte array.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public byte[] GetByteArray(int ordinal) => Get<byte[]>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as a <see cref="JsonElement"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public JsonElement GetJsonElement(int ordinal) => Get<JsonElement>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as its PostgreSQL text representation.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The text representation of the value.</returns>
    public string GetText(int ordinal)
    {
        if (IsDBNull(ordinal))
            throw new InvalidOperationException(
                $"Column {ordinal} is SQL NULL and cannot be read as non-nullable 'String' on the PgInline query path.");

        return _result.GetText(_rowIndex, ordinal) ?? string.Empty;
    }

    /// <summary>Opens the column at <paramref name="ordinal"/> as a row-local binary stream over the buffered bytea value.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>A read-only stream over the row's bytes; it stays valid while this row reference is alive.</returns>
    public Stream OpenStream(int ordinal)
    {
        if (IsDBNull(ordinal))
            throw new InvalidOperationException(
                $"Column {ordinal} is SQL NULL and cannot be read as non-nullable 'Stream' on the PgInline query path.");

        return new MemoryStream(_result.Get<byte[]>(_rowIndex, ordinal), writable: false);
    }

    /// <summary>Opens the column at <paramref name="ordinal"/> as a row-local text reader over the buffered text value.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>A reader over the row's text; it stays valid while this row reference is alive.</returns>
    public TextReader OpenTextReader(int ordinal)
    {
        if (IsDBNull(ordinal))
            throw new InvalidOperationException(
                $"Column {ordinal} is SQL NULL and cannot be read as non-nullable 'TextReader' on the PgInline query path.");

        return new StringReader(_result.GetText(_rowIndex, ordinal) ?? string.Empty);
    }

    private T Get<T>(int ordinal)
    {
        if (IsDBNull(ordinal))
            throw new InvalidOperationException(
                $"Column {ordinal} is SQL NULL and cannot be read as non-nullable '{typeof(T).Name}' on the PgInline query path.");

        return _result.Get<T>(_rowIndex, ordinal);
    }

    public T Get<T>(int ordinal, global::PgInline.PgCodec<T> codec) =>
        _result.Get(_rowIndex, ordinal, codec);

    public uint TypeOid(int ordinal) => _result.Fields[ordinal].TypeOid;
}
