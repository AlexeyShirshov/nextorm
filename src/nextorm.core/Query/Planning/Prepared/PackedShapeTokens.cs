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

    // Position of an expression instruction in the parallel streams. Captured while
    // emitting the root, so a compiler can jump to it without scanning earlier clauses.
    internal record struct Cursor(int Index, int Ints, int Longs, int Payloads, int Slot)
    {
        internal RawShapeToken Next(PackedShapeTokens program)
        {
            var ints = Ints;
            var longs = Longs;
            var payloads = Payloads;
            var token = program.Read(Index++, ref ints, ref longs, ref payloads);
            Ints = ints;
            Longs = longs;
            Payloads = payloads;
            return token;
        }
    }

    // A nested command contributes the hash computed by its own preparation. Equality
    // still descends into the child stream, including on a fingerprint collision.
    public override int GetHashCode() => Fingerprint;
    public override bool Equals(object? obj) => obj is PackedShapeTokens other && Matches(other);

    // Detach only payloads that can carry mutable state. The command's slots and live
    // receivers aren't part of this stream, and need no expression walk on publication.
    internal PackedShapeTokens ForCache(QueryCommand.SqlKeyExpressionRewriter rewriter)
    {
        object?[]? copy = null;
        for (var i = 1; i < _payloads.Length; i++)
        {
            var original = _payloads[i];
            var detached = original switch
            {
                PackedShapeTokens child => child.ForCache(rewriter),
                ISqlPlanComponentDescriptor descriptor => descriptor.ToSqlPlanKey(rewriter),
                Array array => array.Clone(),
                _ => original
            };
            if (!ReferenceEquals(original, detached))
                (copy ??= (object?[])_payloads.Clone())[i] = detached;
        }
        return copy is null ? this : new PackedShapeTokens(_kinds, _ints, _longs, _payloadIndices, copy, Fingerprint);
    }

    /// <summary>The number of tokens in the stream.</summary>
    internal int Count => _kinds.Length;

    // Include nested programs in size diagnostics. A child reference is itself a token;
    // counting only the outer frame would hide the cost of CTEs and set operations.
    internal (int Tokens, int Ints, int Longs, int Payloads) Measure()
    {
        var tokens = Count;
        var ints = IntCount;
        var longs = LongCount;
        var payloads = PayloadCount;
        foreach (var payload in _payloads)
        {
            if (payload is not PackedShapeTokens child)
                continue;
            var nested = child.Measure();
            tokens += nested.Tokens;
            ints += nested.Ints;
            longs += nested.Longs;
            payloads += nested.Payloads;
        }
        return (tokens, ints, longs, payloads);
    }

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
        => kind is RawShapeTokenKind.Node or RawShapeTokenKind.Count or RawShapeTokenKind.Scalar
            or RawShapeTokenKind.AppliedChildConsumed or RawShapeTokenKind.NavigationParameter;

    /// <summary>Whether this token kind carries a 64-bit value.</summary>
    internal static bool KindHasLong(RawShapeTokenKind kind)
        => kind is RawShapeTokenKind.Double or RawShapeTokenKind.Scalar64;

    /// <summary>Whether this token kind carries a reference/value payload.</summary>
    internal static bool KindHasPayload(RawShapeTokenKind kind)
        => kind is RawShapeTokenKind.Node or RawShapeTokenKind.Constant or RawShapeTokenKind.OwnerType
            or RawShapeTokenKind.Symbol or RawShapeTokenKind.Parameter or RawShapeTokenKind.Text
            or RawShapeTokenKind.TextIgnoreCase or RawShapeTokenKind.Type or RawShapeTokenKind.Object
            or RawShapeTokenKind.Reference or RawShapeTokenKind.EqualityReference
            or RawShapeTokenKind.Descriptor or RawShapeTokenKind.AppliedChildConsumed or RawShapeTokenKind.NavigationParameter;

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

    // Sharing storage requires more than structural equality: never substitute
    // an equal but distinct mutable operand or comparison-only cache descriptor.
    internal bool CanAdopt(ReadOnlySpan<byte> kinds, ReadOnlySpan<int> ints, ReadOnlySpan<long> longs,
        ReadOnlySpan<int> indices, ReadOnlySpan<object?> payloads)
    {
        if (!kinds.SequenceEqual(_kinds) || !ints.SequenceEqual(_ints) || !longs.SequenceEqual(_longs)
            || !indices.SequenceEqual(_payloadIndices) || payloads.Length != _payloads.Length)
            return false;
        var index = 0;
        foreach (var code in kinds)
        {
            var kind = (RawShapeTokenKind)code;
            if (kind is RawShapeTokenKind.NeverEqual or RawShapeTokenKind.Descriptor)
                return false;
            if (!KindHasPayload(kind))
                continue;
            var id = indices[index++];
            var value = payloads[id];
            if (value is PackedShapeTokens child)
            {
                if (_payloads[id] is not PackedShapeTokens stored
                    || !stored.CanAdopt(child._kinds, child._ints, child._longs, child._payloadIndices, child._payloads))
                    return false;
                continue;
            }
            if (ReferenceEquals(value, _payloads[id]))
                continue;
            if (kind != RawShapeTokenKind.Constant || !QueryCommand.IsImmutableSqlConstant(value)
                || !RawShapeToken.StructuralValueEquals(value, _payloads[id]))
                return false;
        }
        return true;
    }

    /// <summary>Tests whether this stored stream can share storage with a complete candidate stream.</summary>
    internal bool CanAdopt(PackedShapeTokens candidate)
        => candidate is not null
            && CanAdopt(candidate._kinds, candidate._ints, candidate._longs, candidate._payloadIndices, candidate._payloads);

    /// <summary>Compares instruction and numeric streams before resolving reference operands.</summary>
    internal bool Matches(PackedShapeTokens other)
    {
        if (!_kinds.AsSpan().SequenceEqual(other._kinds)
            || !_ints.AsSpan().SequenceEqual(other._ints)
            || !_longs.AsSpan().SequenceEqual(other._longs))
            return false;

        var index = 0;
        for (var i = 0; i < _kinds.Length; i++)
        {
            var kind = (RawShapeTokenKind)_kinds[i];
            if (kind == RawShapeTokenKind.NeverEqual)
                return false;
            if (!KindHasPayload(kind))
                continue;

            var left = _payloads[_payloadIndices[index]];
            var right = other._payloads[other._payloadIndices[index++]];
            // Never skip a descriptor's equality contract or a NaN inside a shared child.
            if (left is PackedShapeTokens child && right is PackedShapeTokens candidate)
            {
                if (!child.Matches(candidate))
                    return false;
                continue;
            }
            if (kind != RawShapeTokenKind.Descriptor && ReferenceEquals(left, right))
                continue;
            if (!new RawShapeToken(kind, left).Equals(new RawShapeToken(kind, right)))
                return false;
        }

        return true;
    }
}
