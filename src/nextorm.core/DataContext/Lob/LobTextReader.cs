namespace NextORM.Core;

/// <summary>
/// A read-only <see cref="TextReader"/> over a single LOB column. It owns the provider reader and the
/// <see cref="CommandReaderOwner"/> (the <c>DbDataReader</c> and the per-call <c>DbCommand</c>);
/// reaching end-of-stream (a non-empty read returning <c>0</c>/<c>-1</c>, a line read returning
/// <see langword="null"/>, or a completed <c>ReadToEnd</c>) releases both automatically, and
/// disposing the reader before that releases exactly the same set. After exhaustion further reads
/// keep reporting end-of-stream instead of touching the released inner reader, while a reader
/// disposed before exhaustion keeps rejecting reads. The context and its connection are never
/// closed here.
/// </summary>
internal sealed class LobTextReader : TextReader, IAsyncDisposable
{
    private readonly TextReader _inner;
    private CommandReaderOwner? _owner;
    private bool _disposed;
    private bool _exhausted;

    internal LobTextReader(TextReader inner, CommandReaderOwner owner)
    {
        _inner = inner;
        _owner = owner;
    }

    /// <inheritdoc/>
    public override int Peek()
    {
        if (_exhausted)
            return -1;

        ThrowIfDisposed();
        var read = _inner.Peek();
        if (read == -1)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override int Read()
    {
        if (_exhausted)
            return -1;

        ThrowIfDisposed();
        var read = _inner.Read();
        if (read == -1)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override int Read(char[] buffer, int index, int count)
    {
        if (_exhausted)
            return 0;

        ThrowIfDisposed();
        var read = _inner.Read(buffer, index, count);
        if (read == 0 && count > 0)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override int Read(Span<char> buffer)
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
    public override int ReadBlock(char[] buffer, int index, int count)
    {
        if (_exhausted)
            return 0;

        ThrowIfDisposed();
        var read = _inner.ReadBlock(buffer, index, count);
        if (read == 0 && count > 0)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override int ReadBlock(Span<char> buffer)
    {
        if (_exhausted)
            return 0;

        ThrowIfDisposed();
        var read = _inner.ReadBlock(buffer);
        if (read == 0 && !buffer.IsEmpty)
            ReleaseAtEof();

        return read;
    }

    /// <inheritdoc/>
    public override string? ReadLine()
    {
        if (_exhausted)
            return null;

        ThrowIfDisposed();
        var line = _inner.ReadLine();
        if (line is null)
            ReleaseAtEof();

        return line;
    }

    /// <inheritdoc/>
    public override string ReadToEnd()
    {
        if (_exhausted)
            return string.Empty;

        ThrowIfDisposed();
        var text = _inner.ReadToEnd();
        ReleaseAtEof();
        return text;
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(char[] buffer, int index, int count)
    {
        if (_exhausted)
            return Task.FromResult(0);

        ThrowIfDisposed();
        return ReadAsyncCore(buffer, index, count);
    }

    private async Task<int> ReadAsyncCore(char[] buffer, int index, int count)
    {
        var read = await _inner.ReadAsync(buffer, index, count).ConfigureAwait(false);
        if (read == 0 && count > 0)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return read;
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
    {
        if (_exhausted)
            return ValueTask.FromResult(0);

        ThrowIfDisposed();
        return new ValueTask<int>(ReadAsyncMemoryCore(buffer, cancellationToken));
    }

    private async Task<int> ReadAsyncMemoryCore(Memory<char> buffer, CancellationToken cancellationToken)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0 && !buffer.IsEmpty)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return read;
    }

    /// <inheritdoc/>
    public override Task<int> ReadBlockAsync(char[] buffer, int index, int count)
    {
        if (_exhausted)
            return Task.FromResult(0);

        ThrowIfDisposed();
        return ReadBlockAsyncCore(buffer, index, count);
    }

    private async Task<int> ReadBlockAsyncCore(char[] buffer, int index, int count)
    {
        var read = await _inner.ReadBlockAsync(buffer, index, count).ConfigureAwait(false);
        if (read == 0 && count > 0)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return read;
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadBlockAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
    {
        if (_exhausted)
            return ValueTask.FromResult(0);

        ThrowIfDisposed();
        return new ValueTask<int>(ReadBlockAsyncMemoryCore(buffer, cancellationToken));
    }

    private async Task<int> ReadBlockAsyncMemoryCore(Memory<char> buffer, CancellationToken cancellationToken)
    {
        var read = await _inner.ReadBlockAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (read == 0 && !buffer.IsEmpty)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return read;
    }

    /// <inheritdoc/>
    public override Task<string?> ReadLineAsync()
    {
        if (_exhausted)
            return Task.FromResult<string?>(null);

        ThrowIfDisposed();
        return ReadLineAsyncCore();
    }

    private async Task<string?> ReadLineAsyncCore()
    {
        var line = await _inner.ReadLineAsync().ConfigureAwait(false);
        if (line is null)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return line;
    }

    /// <inheritdoc/>
    public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        if (_exhausted)
            return ValueTask.FromResult<string?>(null);

        ThrowIfDisposed();
        return new ValueTask<string?>(ReadLineAsyncTokenCore(cancellationToken));
    }

    private async Task<string?> ReadLineAsyncTokenCore(CancellationToken cancellationToken)
    {
        var line = await _inner.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (line is null)
            await ReleaseAtEofAsync().ConfigureAwait(false);

        return line;
    }

    /// <inheritdoc/>
    public override Task<string> ReadToEndAsync()
    {
        if (_exhausted)
            return Task.FromResult(string.Empty);

        ThrowIfDisposed();
        return ReadToEndAsyncCore();
    }

    private async Task<string> ReadToEndAsyncCore()
    {
        var text = await _inner.ReadToEndAsync().ConfigureAwait(false);
        await ReleaseAtEofAsync().ConfigureAwait(false);
        return text;
    }

    /// <inheritdoc/>
    public override Task<string> ReadToEndAsync(CancellationToken cancellationToken)
    {
        if (_exhausted)
            return Task.FromResult(string.Empty);

        ThrowIfDisposed();
        return ReadToEndAsyncTokenCore(cancellationToken);
    }

    private async Task<string> ReadToEndAsyncTokenCore(CancellationToken cancellationToken)
    {
        var text = await _inner.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await ReleaseAtEofAsync().ConfigureAwait(false);
        return text;
    }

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

    /// <summary>Asynchronously disposes the provider reader and the per-call command.</summary>
    /// <returns>A value task that completes once both have been released.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            _inner.Dispose();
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
    // end-of-stream, then run the ordinary disposal path, which releases the inner reader and the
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
