namespace NextORM.Core;

/// <summary>
/// A read-only <see cref="Stream"/> over a single LOB column. It owns the provider stream and the
/// <see cref="CommandReaderOwner"/> (the <c>DbDataReader</c> and the per-call <c>DbCommand</c>);
/// reaching end-of-stream (a read with a non-empty buffer returning <c>0</c>, or <see cref="ReadByte"/>
/// returning <c>-1</c>) releases both automatically, and disposing the stream before that releases
/// exactly the same set. After exhaustion further reads keep returning end-of-stream instead of
/// touching the released inner stream, while a stream disposed before exhaustion keeps rejecting
/// reads. The context and its connection are never closed here.
/// </summary>
internal sealed class LobStream : Stream
{
    private readonly Stream _inner;
    private CommandReaderOwner? _owner;
    private bool _disposed;
    private bool _exhausted;

    internal LobStream(Stream inner, CommandReaderOwner owner)
    {
        _inner = inner;
        _owner = owner;
    }

    /// <inheritdoc/>
    public override bool CanRead => !_disposed && _inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => !_disposed && _inner.CanSeek;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length
    {
        get
        {
            ThrowIfDisposed();
            return _inner.Length;
        }
    }

    /// <inheritdoc/>
    public override long Position
    {
        get
        {
            ThrowIfDisposed();
            return _inner.Position;
        }
        set
        {
            ThrowIfDisposed();
            _inner.Position = value;
        }
    }

    /// <inheritdoc/>
    public override void Flush()
    {
        ThrowIfDisposed();
        _inner.Flush();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_exhausted)
            return 0;

        ThrowIfDisposed();
        var read = _inner.Read(buffer, offset, count);
        if (read == 0 && count > 0)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        if (_exhausted)
            return 0;

        ThrowIfDisposed();
        var read = _inner.Read(buffer);
        if (read == 0 && !buffer.IsEmpty)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override int ReadByte()
    {
        if (_exhausted)
            return -1;

        ThrowIfDisposed();
        var read = _inner.ReadByte();
        if (read == -1)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (_exhausted)
            return Task.FromResult(0);

        ThrowIfDisposed();
        return ReadAsyncCore(buffer, offset, count, cancellationToken);
    }

    private async Task<int> ReadAsyncCore(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var read = await _inner.ReadAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false);
        if (read == 0 && count > 0)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return read;
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_exhausted)
            return ValueTask.FromResult(0);

        ThrowIfDisposed();
        return new ValueTask<int>(ReadAsyncMemoryCore(buffer, cancellationToken));
    }

    private async Task<int> ReadAsyncMemoryCore(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0 && !buffer.IsEmpty)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return read;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfDisposed();
        return _inner.Seek(offset, origin);
    }

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            try
            {
                _inner.Dispose();
            }
            finally
            {
                ReleaseOwner();
            }
            GC.SuppressFinalize(this);
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            await _inner.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            var owner = _owner;
            _owner = null;
            if (owner is not null)
                await owner.DisposeAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    private void ThrowIfDisposed()
        => ObjectDisposedException.ThrowIf(_disposed, this);

    // Exhaustion is terminal but not a caller Dispose: mark it first so later reads keep reporting
    // end-of-stream, then run the ordinary disposal path, which releases the inner stream and the
    // owner exactly once (a later Dispose/DisposeAsync from the caller is a no-op).
    private void ReleaseAtEof()
    {
        _exhausted = true;
        Dispose();
    }

    private async ValueTask ReleaseAtEofAsync()
    {
        _exhausted = true;
        await DisposeAsync().ConfigureAwait(false);
    }

    private void ReleaseOwner()
    {
        var owner = _owner;
        _owner = null;
        owner?.Dispose();
    }
}
