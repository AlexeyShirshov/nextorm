using System.Diagnostics.Tracing;

namespace NextORM.Postgres;

[EventSource(Name = "NextORM-PgInline-FieldStreaming")]
internal sealed class PgInlineFieldEvents : EventSource
{
    internal static readonly PgInlineFieldEvents Log = new();
    private static int _nextId;

    [NonEvent]
    internal static int NextId() => Log.IsEnabled() ? Interlocked.Increment(ref _nextId) : 0;

    [Event(1)]
    public void Start(int id) => WriteEvent(1, id);

    [Event(2)]
    public void Transport(int id, int ordinal, int length) => WriteEvent(2, id, ordinal, length);

    [Event(3)]
    public void Delivered(int id, int ordinal, int length) => WriteEvent(3, id, ordinal, length);

    [Event(4)]
    public void TransportPending(int id, int ordinal) => WriteEvent(4, id, ordinal);

    [Event(5)]
    public void TransportBoundary(int id, int ordinal, int beginsWithUtf8Continuation) =>
        WriteEvent(5, id, ordinal, beginsWithUtf8Continuation);

    [NonEvent]
    internal static void RecordTransport(int id, int ordinal, byte[]? portion)
    {
        if (id == 0)
            return;
        Log.Transport(id, ordinal, portion?.Length ?? -1);
        // Do not log field contents. Classify only the UTF-8 boundary byte.
        if (portion is { Length: > 0 })
            Log.TransportBoundary(id, ordinal, (portion[0] & 0xC0) == 0x80 ? 1 : 0);
    }
}
