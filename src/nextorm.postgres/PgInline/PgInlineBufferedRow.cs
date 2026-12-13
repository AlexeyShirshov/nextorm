using System.Text.Json;
using PgResult = PgInline.PgResult;

namespace NextORM.Postgres;

/// <summary>
/// One buffered row of a PgInline result, read through the typed accessors the Nextorm column
/// mapping calls. This is deliberately not an ADO.NET reader: the PgInline path materialises from
/// the fully buffered <see cref="PgResult"/> the engine returned, so no
/// <c>DbDataReader</c>/<c>IDataRecord</c> stand-in is involved. A SQL NULL read through a typed
/// accessor fails loudly; the nullable and default-on-null wrappers the column mapping emits test
/// <see cref="IsDBNull(int)"/> first and never call the accessor for a NULL.
/// </summary>
internal sealed class PgInlineBufferedRow(PgResult result, int rowIndex)
{
    private readonly PgResult _result = result ?? throw new ArgumentNullException(nameof(result));
    private readonly int _rowIndex = rowIndex;

    /// <summary>Whether the column at <paramref name="ordinal"/> is SQL NULL in this row.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns><see langword="true"/> when the column value is NULL.</returns>
    public bool IsDBNull(int ordinal) => _result.IsNull(_rowIndex, ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as an <see cref="Int16"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public short GetInt16(int ordinal) => Get<short>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as an <see cref="Int32"/>.</summary>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The column value.</returns>
    public int GetInt32(int ordinal) => Get<int>(ordinal);

    /// <summary>Reads the column at <paramref name="ordinal"/> as an <see cref="Int64"/>.</summary>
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

    private T Get<T>(int ordinal)
    {
        if (IsDBNull(ordinal))
            throw new InvalidOperationException(
                $"Column {ordinal} is SQL NULL and cannot be read as non-nullable '{typeof(T).Name}' on the PgInline query path.");

        return _result.Get<T>(_rowIndex, ordinal);
    }
}
