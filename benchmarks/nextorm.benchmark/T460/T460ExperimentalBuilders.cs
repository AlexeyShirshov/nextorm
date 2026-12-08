using System.Buffers;

namespace NextORM.Benchmark;

/// <summary>
/// Issue #460 experiment: a minimal <c>ValueStringBuilder</c> equivalent (caller-provided stack
/// buffer first, <see cref="ArrayPool{T}"/> fallback) used only to compare SQL text builders.
/// It is an original implementation written for the benchmark, not a copy of .NET's internal type.
/// </summary>
internal ref struct ValueStringBuilder
{
    private Span<char> _chars;
    private int _length;
    private char[]? _rented;

    public ValueStringBuilder(Span<char> initialBuffer)
    {
        _chars = initialBuffer;
        _length = 0;
        _rented = null;
    }

    public readonly int Length => _length;

    public readonly ReadOnlySpan<char> AsSpan() => _chars[.._length];

    public void Append(char value)
    {
        GrowIfNeeded(1);
        _chars[_length++] = value;
    }

    public void Append(string? value) => Append(value.AsSpan());

    public void Append(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty) return;
        GrowIfNeeded(value.Length);
        value.CopyTo(_chars[_length..]);
        _length += value.Length;
    }

    public void Append(int value)
    {
        if (!value.TryFormat(_chars[_length..], out var written))
        {
            Grow(_chars.Length);
            value.TryFormat(_chars[_length..], out written);
        }

        _length += written;
    }

    public void Append(long value)
    {
        if (!value.TryFormat(_chars[_length..], out var written))
        {
            Grow(_chars.Length);
            value.TryFormat(_chars[_length..], out written);
        }

        _length += written;
    }

    /// <summary>
    /// Moves the tail right by <paramref name="value"/>'s length and copies the value into place.
    /// <see cref="Span{T}.CopyTo"/> is overlap-safe, so the shift is a single memmove.
    /// </summary>
    public void Insert(int index, ReadOnlySpan<char> value)
    {
        if (value.IsEmpty) return;
        GrowIfNeeded(value.Length);
        _chars.Slice(index, _length - index).CopyTo(_chars[(index + value.Length)..]);
        value.CopyTo(_chars[index..]);
        _length += value.Length;
    }

    private void GrowIfNeeded(int additional)
    {
        if (_length + additional <= _chars.Length) return;
        Grow(additional);
    }

    private void Grow(int additional)
    {
        var required = _length + additional;
        var newLength = Math.Max(required, Math.Max(_chars.Length * 2, 256));
        var array = ArrayPool<char>.Shared.Rent(newLength);
        _chars[.._length].CopyTo(array);

        var toReturn = _rented;
        _chars = array;
        _rented = array;
        if (toReturn is not null) ArrayPool<char>.Shared.Return(toReturn);
    }

    public readonly override string ToString() => new(_chars[.._length]);

    public void Dispose()
    {
        if (_rented is { } array)
        {
            _rented = null;
            ArrayPool<char>.Shared.Return(array);
        }
    }
}

/// <summary>
/// Issue #460 experiment: heap-owned, growable char buffer that is reused across renders (the
/// "buffer owned by the context/plan cache" design). Capacity is retained up to
/// <see cref="MaxRetainedCapacity"/> and returned to <see cref="ArrayPool{T}"/> above it.
/// </summary>
internal sealed class SpanBuffer : IDisposable
{
    private const int MaxRetainedCapacity = 64 * 1024;

    private char[] _chars = [];
    private int _length;

    public int Length => _length;

    public int Capacity => _chars.Length;

    public ReadOnlySpan<char> AsSpan() => _chars.AsSpan(0, _length);

    public void Reset()
    {
        _length = 0;
        if (_chars.Length > MaxRetainedCapacity)
        {
            ArrayPool<char>.Shared.Return(_chars);
            _chars = [];
        }
    }

    public void Append(char value)
    {
        GrowIfNeeded(1);
        _chars[_length++] = value;
    }

    public void Append(string? value) => Append(value.AsSpan());

    public void Append(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty) return;
        GrowIfNeeded(value.Length);
        value.CopyTo(_chars.AsSpan(_length));
        _length += value.Length;
    }

    public void Append(int value)
    {
        if (!value.TryFormat(_chars.AsSpan(_length), out var written))
        {
            Grow(Math.Max(_chars.Length, 16));
            value.TryFormat(_chars.AsSpan(_length), out written);
        }

        _length += written;
    }

    public void Append(long value)
    {
        if (!value.TryFormat(_chars.AsSpan(_length), out var written))
        {
            Grow(Math.Max(_chars.Length, 16));
            value.TryFormat(_chars.AsSpan(_length), out written);
        }

        _length += written;
    }

    public void Insert(int index, ReadOnlySpan<char> value)
    {
        if (value.IsEmpty) return;
        GrowIfNeeded(value.Length);
        _chars.AsSpan(index, _length - index).CopyTo(_chars.AsSpan(index + value.Length));
        value.CopyTo(_chars.AsSpan(index));
        _length += value.Length;
    }

    private void GrowIfNeeded(int additional)
    {
        if (_length + additional <= _chars.Length) return;
        Grow(additional);
    }

    private void Grow(int additional)
    {
        var required = _length + additional;
        var newLength = Math.Max(required, Math.Max(_chars.Length * 2, 256));
        var array = ArrayPool<char>.Shared.Rent(newLength);
        _chars.AsSpan(0, _length).CopyTo(array);
        if (_chars.Length > 0) ArrayPool<char>.Shared.Return(_chars);
        _chars = array;
    }

    public override string ToString() => new(_chars, 0, _length);

    public void Dispose()
    {
        if (_chars.Length == 0) return;
        ArrayPool<char>.Shared.Return(_chars);
        _chars = [];
    }
}
