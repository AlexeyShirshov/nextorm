using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>A read-only typed query over a local file. Execution starts when its result is enumerated.</summary>
/// <typeparam name="T">The CLR row type.</typeparam>
public sealed class FileQuery<T> where T : class, new()
{
    private readonly FileContext _context;
    private readonly string? _worksheet;
    private readonly Expression<Func<T, bool>>[] _predicates;
    private readonly Func<CancellationToken, Comparison<T>>? _order;
    private readonly int? _take;

    internal FileQuery(FileContext context, string? worksheet) : this(context, worksheet, [], null, null) { }

    private FileQuery(FileContext context, string? worksheet, Expression<Func<T, bool>>[] predicates,
        Func<CancellationToken, Comparison<T>>? order, int? take)
    {
        _context = context;
        _worksheet = worksheet;
        _predicates = predicates;
        _order = order;
        _take = take;
    }

    /// <summary>Adds a predicate evaluated on the typed row. Independent file averages run once per execution.</summary>
    /// <param name="predicate">The filter expression.</param>
    public FileQuery<T> Where(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        FileScalarBinding.Validate(predicate);
        return new(_context, _worksheet, [.. _predicates, predicate], _order, _take);
    }

    /// <summary>Orders matching rows by a typed ascending key, using scratch disk as needed.</summary>
    /// <typeparam name="TKey">The type of the ordering key.</typeparam>
    /// <param name="keySelector">The ordering key expression.</param>
    public FileQuery<T> OrderBy<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        FileScalarBinding.Validate(keySelector);
        return new(_context, _worksheet, _predicates, token =>
        {
            var key = FileScalarBinding.Bind(keySelector, token).Compile();
            return (left, right) => Comparer<TKey>.Default.Compare(key(left), key(right));
        }, _take);
    }

    internal FileQuery<T> OrderBy(Sorting[] sorting)
    {
        var comparisons = new List<Expression<Comparison<T>>>(sorting.Length);
        foreach (var sort in sorting)
        {
            if (sort is not { NullsPosition: NullsPosition.Default, SortExpression: LambdaExpression { Parameters.Count: 1 } key })
                throw SourceDataContext.Unsupported();

            var left = Expression.Parameter(typeof(T));
            var right = Expression.Parameter(typeof(T));
            var comparer = typeof(Comparer<>).MakeGenericType(key.ReturnType);
            var body = Expression.Call(Expression.Property(null, comparer, nameof(Comparer<int>.Default)),
                comparer.GetMethod(nameof(Comparer<int>.Compare), [key.ReturnType, key.ReturnType])!,
                Expression.Invoke(key, sort.Direction == OrderDirection.Desc ? right : left),
                Expression.Invoke(key, sort.Direction == OrderDirection.Desc ? left : right));
            var compare = Expression.Lambda<Comparison<T>>(body, left, right);
            FileScalarBinding.Validate(compare);
            comparisons.Add(compare);
        }

        return new(_context, _worksheet, _predicates, token =>
        {
            var keys = comparisons.Select(key => FileScalarBinding.Bind(key, token).Compile()).ToArray();
            return (left, right) =>
            {
                foreach (var compare in keys)
                {
                    var result = compare(left, right);
                    if (result != 0)
                        return result;
                }
                return 0;
            };
        }, _take);
    }

    /// <summary>Limits the output after filtering and ordering.</summary>
    /// <param name="count">The maximum number of rows returned.</param>
    public FileQuery<T> Take(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(_context, _worksheet, _predicates, _order, Math.Min(_take ?? int.MaxValue, count));
    }

    /// <summary>Streams matching rows. Dispose the enumerator to release operation-owned scratch on early exit.</summary>
    /// <param name="cancellationToken">Cancels reading and sorting.</param>
    public IEnumerable<T> Stream(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_take == 0)
            yield break;
        var predicates = new Func<T, bool>[_predicates.Length];
        for (int i = 0; i < predicates.Length; i++)
            predicates[i] = FileScalarBinding.Bind(_predicates[i], cancellationToken).Compile();
        var order = _order?.Invoke(cancellationToken);
        var scratch = _context.CreateScratch();
        try
        {
            using var source = _context.Read(_worksheet, scratch.FullName, cancellationToken).GetEnumerator();
            if (!source.MoveNext())
                throw new InvalidDataException("The file has no header row.");
            var binding = new FileRowBinding<T>(source.Current);
            if (order is null)
            {
                foreach (var row in MatchingRows())
                    yield return row.Value;
            }
            else
            {
                var rawRows = MatchingRows().Select(static row => row.Cells);
                var sorted = FileRunSort.Sort(rawRows, (left, right) => order(binding.Bind(left), binding.Bind(right)),
                    scratch.FullName, _context.SortBudget, cancellationToken, _context.SortMetrics);
                foreach (var row in _take is { } count ? sorted.Take(count) : sorted)
                    yield return binding.Bind(row);
            }

            IEnumerable<(T Value, string[] Cells)> MatchingRows()
            {
                long emitted = 0;
                while (source.MoveNext())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var row = binding.Bind(source.Current);
                    if (!Matches(row, predicates))
                        continue;
                    emitted++;
                    yield return (row, source.Current);
                    if (order is null && emitted == _take)
                        yield break;
                }
            }
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    /// <summary>Materializes the final result into a list.</summary>
    /// <param name="cancellationToken">Cancels reading and sorting.</param>
    public List<T> ToList(CancellationToken cancellationToken = default) => [.. Stream(cancellationToken)];

    /// <summary>Computes the mean of the selected values without retaining the source rows.</summary>
    /// <param name="selector">The numeric value selector.</param>
    public decimal Average(Expression<Func<T, decimal>> selector) => Average(selector, default);

    /// <summary>Computes the mean of the selected values with cancellation.</summary>
    /// <param name="selector">The numeric value selector.</param>
    /// <param name="cancellationToken">Cancels reading and sorting.</param>
    public decimal Average(Expression<Func<T, decimal>> selector, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        FileScalarBinding.Validate(selector);
        var value = FileScalarBinding.Bind(selector, cancellationToken).Compile();
        decimal total = 0;
        long count = 0;
        foreach (var row in Stream(cancellationToken))
        {
            total += value(row);
            count++;
        }
        return count == 0 ? throw new InvalidOperationException("Cannot average an empty file query.") : total / count;
    }

    /// <summary>File joins are not supported.</summary>
    /// <typeparam name="TOther">The other row type.</typeparam>
    /// <param name="other">The other query.</param>
    /// <param name="condition">The join condition.</param>
    public FileQuery<T> Join<TOther>(FileQuery<TOther> other, Expression<Func<T, TOther, bool>> condition)
        where TOther : class, new() => throw new NotSupportedException("File joins are not supported.");

    /// <summary>File queries are read-only; insertion is not supported.</summary>
    /// <param name="row">The row to insert.</param>
    public void Insert(T row) => throw new NotSupportedException("File queries are read-only.");

    /// <summary>File queries are read-only; updates are not supported.</summary>
    /// <param name="row">The row to update.</param>
    public void Update(T row) => throw new NotSupportedException("File queries are read-only.");

    /// <summary>File queries are read-only; deletion is not supported.</summary>
    public void Delete() => throw new NotSupportedException("File queries are read-only.");

    private static bool Matches(T row, Func<T, bool>[] predicates)
    {
        foreach (var predicate in predicates)
            if (!predicate(row))
                return false;
        return true;
    }
}
