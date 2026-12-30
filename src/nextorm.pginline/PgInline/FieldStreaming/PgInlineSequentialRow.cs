using System.Text.Json;

namespace NextORM.Postgres;

/// <summary>Maps the scalar prefix while exposing the last field from the live reader.</summary>
internal sealed class PgInlineSequentialRow(PgInlineSequentialField field, int ordinal) : IPgInlineRow
{
    private PgInlineBufferedRow _prefix = null!;
    internal void Prepare() => _prefix = field.CapturePrefix();
    public bool IsDBNull(int i) => i == ordinal ? field.IsNull : _prefix.IsDBNull(i);
    public short GetInt16(int i) => _prefix.GetInt16(i);
    public int GetInt32(int i) => _prefix.GetInt32(i);
    public long GetInt64(int i) => _prefix.GetInt64(i);
    public string GetString(int i) => _prefix.GetString(i);
    public decimal GetDecimal(int i) => _prefix.GetDecimal(i);
    public bool GetBoolean(int i) => _prefix.GetBoolean(i);
    public double GetDouble(int i) => _prefix.GetDouble(i);
    public float GetSingle(int i) => _prefix.GetSingle(i);
    public DateTime GetDateTime(int i) => _prefix.GetDateTime(i);
    public DateTimeOffset GetDateTimeOffset(int i) => _prefix.GetDateTimeOffset(i);
    public Guid GetGuid(int i) => _prefix.GetGuid(i);
    public DateOnly GetDateOnly(int i) => _prefix.GetDateOnly(i);
    public TimeOnly GetTimeOnly(int i) => _prefix.GetTimeOnly(i);
    public byte[] GetByteArray(int i) => _prefix.GetByteArray(i);
    public JsonElement GetJsonElement(int i) => _prefix.GetJsonElement(i);
    public string GetText(int i) => _prefix.GetText(i);
    public T Get<T>(int i, global::PgInline.PgCodec<T> codec) => _prefix.Get(i, codec);
    public uint TypeOid(int i) => _prefix.TypeOid(i);
    public Stream OpenStream(int i) => i == ordinal ? field.GetStream() : throw WrongOrdinal();
    public TextReader OpenTextReader(int i) => i == ordinal ? field.GetTextReader() : throw WrongOrdinal();

    private static InvalidOperationException WrongOrdinal() => new("Only the last PgInline field is sequential.");
}
