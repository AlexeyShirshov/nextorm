using System.Buffers;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using Microsoft.Extensions.ObjectPool;

namespace NextORM.Benchmark;

/// <summary>
/// Issue #460, isolated SQL text-building arm: the same representative append trace is rendered by
/// the current pooled <see cref="StringBuilder"/> baseline and by the candidate builders, with the
/// final <c>string</c> materialization included in every variant (the ADO.NET contract needs it).
/// <list type="bullet">
/// <item><b>PooledStringBuilder_Insert</b> - production baseline: two pooled builders, the select
///   list materialized with <c>ToString()</c> and inserted at offset 0 (SqlBuilder.cs:104-105,
///   :803-805). The pool is the same composition as <c>StringBuilderPool.Shared</c>.</item>
/// <item><b>PooledStringBuilder_NoIntermediateString</b> - control for the cost of that
///   intermediate select string: the select chars are copied into a rented char[] and inserted
///   as a span.</item>
/// <item><b>ValueStringBuilder_StackAlloc</b> - stack buffer first, ArrayPool fallback, span
///   insert; the builder is local to the render.</item>
/// <item><b>SpanBuffer_Reused</b> - heap-owned buffers retained by the caller across renders
///   (capacity capped at 64 KB), span insert.</item>
/// </list>
/// </summary>
[HideColumns(Column.Job, Column.Runtime, Column.RatioSD)]
[MemoryDiagnoser]
[BenchmarkCategory("t460-sql-text")]
[Config(typeof(NextormConfig))]
public class T460SqlTextBuilderBenchmark
{
    // Exactly the production composition (src/nextorm.core/DataContext/Infrastructure/StringBuilderPool.cs):
    // DefaultObjectPoolProvider + StringBuilderPooledObjectPolicy (initial capacity 100, retain <= 4096).
    // Per benchmark instance, so one parameter case cannot inherit buffers from another.
    private readonly ObjectPool<StringBuilder> _pool =
        new DefaultObjectPoolProvider().Create(new StringBuilderPooledObjectPolicy());

    // Local-optimization control: the same pool, but large buffers are retained instead of dropped
    // (the stock policy only keeps <= 4096 chars, so every long statement re-allocates its buffer).
    private readonly ObjectPool<StringBuilder> _largeRetentionPool =
        new DefaultObjectPoolProvider().Create(new StringBuilderPooledObjectPolicy { MaximumRetainedCapacity = 64 * 1024 });

    private readonly SpanBuffer _bodyBuffer = new();
    private readonly SpanBuffer _selectBuffer = new();
    private T460Workload _workload = null!;
    private string _sink = string.Empty;

    [Params("Short", "Complex", "Long")]
    public string Size { get; set; } = "Short";

    [GlobalSetup]
    public void Setup()
    {
        _workload = T460Workloads.Create(Size);

        var pooled = RenderPooledInsert(_workload);
        var noIntermediate = RenderPooledNoIntermediateString(_workload);
        var assembled = RenderPooledAssembled(_workload);
        var largeRetention = RenderPooledInsert(_workload, _largeRetentionPool);
        var valueStringBuilder = RenderValueStringBuilder(_workload);
        var spanBuffer = RenderSpanBuffer(_workload);

        if (!string.Equals(pooled, noIntermediate, StringComparison.Ordinal)
            || !string.Equals(pooled, assembled, StringComparison.Ordinal)
            || !string.Equals(pooled, largeRetention, StringComparison.Ordinal)
            || !string.Equals(pooled, valueStringBuilder, StringComparison.Ordinal)
            || !string.Equals(pooled, spanBuffer, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"T460 {Size}: the builder variants produced different SQL text.");
        }

        _sink = pooled;
        Console.WriteLine(
            $"T460 {Size}: sql={pooled.Length} chars, with={_workload.With?.Length ?? 0} chars, " +
            $"selectOps={_workload.Select.Length}, bodyOps={_workload.Body.Length}, totalOps={_workload.TotalOps}");
    }

    [Benchmark(Baseline = true)]
    public string PooledStringBuilder_Insert() => _sink = RenderPooledInsert(_workload);

    [Benchmark]
    public string PooledStringBuilder_NoIntermediateString() => _sink = RenderPooledNoIntermediateString(_workload);

    [Benchmark]
    public string PooledStringBuilder_Assembled() => _sink = RenderPooledAssembled(_workload);

    [Benchmark]
    public string PooledStringBuilder_LargeRetention() => _sink = RenderPooledInsert(_workload, _largeRetentionPool);

    [Benchmark]
    public string ValueStringBuilder_StackAlloc() => _sink = RenderValueStringBuilder(_workload);

    [Benchmark]
    public string SpanBuffer_Reused() => _sink = RenderSpanBuffer(_workload);

    private string RenderPooledInsert(T460Workload workload) => RenderPooledInsert(workload, _pool);

    private static string RenderPooledInsert(T460Workload workload, ObjectPool<StringBuilder> pool)
    {
        var body = pool.Get();
        var select = pool.Get();
        try
        {
            T460OpAppender.Append(body, workload.Body);
            T460OpAppender.Append(select, workload.Select);

            body.Insert(0, select.ToString());
            if (workload.With is not null) body.Insert(0, workload.With);
            return body.ToString();
        }
        finally
        {
            pool.Return(body);
            pool.Return(select);
        }
    }

    private string RenderPooledNoIntermediateString(T460Workload workload)
    {
        var body = _pool.Get();
        var select = _pool.Get();
        char[]? rented = null;
        try
        {
            T460OpAppender.Append(body, workload.Body);
            T460OpAppender.Append(select, workload.Select);

            var selectLength = select.Length;
            rented = ArrayPool<char>.Shared.Rent(selectLength);
            select.CopyTo(0, rented, 0, selectLength);
            body.Insert(0, rented.AsSpan(0, selectLength));
            if (workload.With is not null) body.Insert(0, workload.With);
            return body.ToString();
        }
        finally
        {
            if (rented is not null) ArrayPool<char>.Shared.Return(rented);
            _pool.Return(body);
            _pool.Return(select);
        }
    }

    /// <summary>
    /// Local-optimization control: the select list becomes the final buffer (WITH inserted in
    /// front of it, body appended chunk by chunk), so neither an intermediate select string nor a
    /// head insertion of the whole body is needed. Still two pooled builders.
    /// </summary>
    private string RenderPooledAssembled(T460Workload workload)
    {
        var body = _pool.Get();
        var final = _pool.Get();
        try
        {
            T460OpAppender.Append(body, workload.Body);
            T460OpAppender.Append(final, workload.Select);

            if (workload.With is not null) final.Insert(0, workload.With);
            foreach (var chunk in body.GetChunks())
                final.Append(chunk.Span);
            return final.ToString();
        }
        finally
        {
            _pool.Return(body);
            _pool.Return(final);
        }
    }

    private static string RenderValueStringBuilder(T460Workload workload)
    {
        var body = new ValueStringBuilder(stackalloc char[256]);
        var select = new ValueStringBuilder(stackalloc char[256]);
        try
        {
            T460OpAppender.Append(ref body, workload.Body);
            T460OpAppender.Append(ref select, workload.Select);

            body.Insert(0, select.AsSpan());
            if (workload.With is not null) body.Insert(0, workload.With);
            return body.ToString();
        }
        finally
        {
            body.Dispose();
            select.Dispose();
        }
    }

    private string RenderSpanBuffer(T460Workload workload)
    {
        _bodyBuffer.Reset();
        _selectBuffer.Reset();

        T460OpAppender.Append(_bodyBuffer, workload.Body);
        T460OpAppender.Append(_selectBuffer, workload.Select);

        _bodyBuffer.Insert(0, _selectBuffer.AsSpan());
        if (workload.With is not null) _bodyBuffer.Insert(0, workload.With);
        return _bodyBuffer.ToString();
    }
}
