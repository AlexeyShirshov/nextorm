namespace NextORM.Core;

/// <summary>
/// Compact stored form of a prepared-command token stream. The token sequence is split into parallel
/// streams — kind bytes, small integer payloads, rare 64-bit payloads and reference payload indices —
/// so a retained key costs roughly one byte plus the payloads per token instead of a full
/// <see cref="RawShapeToken"/> struct. Payload references are deduplicated by identity inside one
/// stream. The stream is immutable once built.
/// </summary>
internal sealed class PackedShapeTokens
{
    private readonly byte[] _kinds;
    private readonly int[] _ints;
    private readonly long[] _longs;
    // Index 0 is the null payload; the remaining entries are the distinct non-null references.
    private readonly int[] _payloadIndices;
    private readonly object?[] _payloads;

    internal PackedShapeTokens(
        byte[] kinds, int[] ints, long[] longs, int[] payloadIndices, object?[] payloads, int fingerprint)
    {
        _kinds = kinds;
        _ints = ints;
        _longs = longs;
        _payloadIndices = payloadIndices;
        _payloads = payloads;
        Fingerprint = fingerprint;
    }

    /// <summary>The bucket fingerprint computed from the same token sequence.</summary>
    internal int Fingerprint { get; }

    /// <summary>The number of tokens in the stream.</summary>
    internal int Count => _kinds.Length;

    /// <summary>The number of tokens carrying a small integer payload.</summary>
    internal int IntCount => _ints.Length;

    /// <summary>The number of tokens carrying a 64-bit payload.</summary>
    internal int LongCount => _longs.Length;

    /// <summary>The number of tokens carrying a reference payload.</summary>
    internal int PayloadTokenCount => _payloadIndices.Length;

    /// <summary>The number of distinct non-null reference payloads.</summary>
    internal int PayloadCount => _payloads.Length - 1;

    /// <summary>Whether this token kind carries a small integer value.</summary>
    internal static bool KindHasInt(RawShapeTokenKind kind)
        => kind is RawShapeTokenKind.Node or RawShapeTokenKind.Count or RawShapeTokenKind.Scalar;

    /// <summary>Whether this token kind carries a 64-bit value.</summary>
    internal static bool KindHasLong(RawShapeTokenKind kind)
        => kind is RawShapeTokenKind.Double or RawShapeTokenKind.Scalar64;

    /// <summary>Whether this token kind carries a reference/value payload.</summary>
    internal static bool KindHasPayload(RawShapeTokenKind kind)
        => kind is RawShapeTokenKind.Node or RawShapeTokenKind.Constant or RawShapeTokenKind.OwnerType
            or RawShapeTokenKind.Symbol or RawShapeTokenKind.Parameter or RawShapeTokenKind.Text
            or RawShapeTokenKind.TextIgnoreCase or RawShapeTokenKind.Type or RawShapeTokenKind.Object
            or RawShapeTokenKind.Reference or RawShapeTokenKind.EqualityReference
            or RawShapeTokenKind.Descriptor;

    /// <summary>
    /// Reads the token at <paramref name="index"/>, advancing the per-stream cursors. The caller passes
    /// the cursors in stream order, so a full walk is linear.
    /// </summary>
    internal RawShapeToken Read(int index, ref int intCursor, ref int longCursor, ref int payloadCursor)
    {
        var kind = (RawShapeTokenKind)_kinds[index];
        var bits = 0L;
        if (KindHasInt(kind))
            bits = _ints[intCursor++];
        else if (KindHasLong(kind))
            bits = _longs[longCursor++];

        var payload = KindHasPayload(kind) ? _payloads[_payloadIndices[payloadCursor++]] : null;
        return new RawShapeToken(kind, payload, bits);
    }

    /// <summary>Compares the live probe without reconstructing each stored token.</summary>
    internal bool MatchesProbe(List<RawShapeToken> tokens)
    {
        if (tokens.Count != Count)
            return false;

        int ints = 0, longs = 0, payloads = 0;
        for (var i = 0; i < _kinds.Length; i++)
        {
            var token = tokens[i];
            var kind = (RawShapeTokenKind)_kinds[i];
            if (kind != token.Kind || kind == RawShapeTokenKind.NeverEqual)
                return false;
            var bits = KindHasInt(kind) ? _ints[ints++] : KindHasLong(kind) ? _longs[longs++] : 0L;
            if (bits != token.Bits)
                return false;
            if (!KindHasPayload(kind))
                continue;

            var payload = _payloads[_payloadIndices[payloads++]];
            // Component descriptors define their own structural comparison, even for
            // the same instance. Keep the stored payload on the left for asymmetric Equals.
            if (kind != RawShapeTokenKind.Descriptor && ReferenceEquals(payload, token.Payload))
                continue;
            if (!new RawShapeToken(kind, payload, bits).Equals(token))
                return false;
        }
        return true;
    }

    /// <summary>Compares two stored streams with the token equality of <see cref="RawShapeToken"/>.</summary>
    internal bool Matches(PackedShapeTokens other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (Count != other.Count)
            return false;

        int leftInt = 0, leftLong = 0, leftPayload = 0;
        int rightInt = 0, rightLong = 0, rightPayload = 0;
        for (var i = 0; i < Count; i++)
        {
            var left = Read(i, ref leftInt, ref leftLong, ref leftPayload);
            var right = other.Read(i, ref rightInt, ref rightLong, ref rightPayload);
            if (!left.Equals(right))
                return false;
        }

        return true;
    }
}
