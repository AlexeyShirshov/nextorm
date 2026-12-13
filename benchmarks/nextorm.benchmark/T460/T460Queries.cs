using NextORM.Core;

namespace NextORM.Benchmark;

/// <summary>
/// The query shapes shared by the issue #460 full cold-path benchmark and the SQL render share
/// probe: a tiny statement, a CTE + join statement and a long statement.
/// </summary>
internal static class T460Queries
{
    public const int Id = 7;

    private static readonly long[] LongIds = Enumerable.Range(0, 64).Select(static i => (long)i).ToArray();

    public static QueryCommand<T460ShortRow> Short(TestDataRepository repo)
        => repo.SimpleEntity
            .Where(x => x.Id > Id)
            .Select(x => new T460ShortRow { Id = x.Id });

    public static QueryCommand<T460ComplexRow> Complex(TestDataRepository repo)
    {
        var recent = repo.ComplexEntity.Where(c => c.Id > Id).Select(c => new { c.Id, c.RequiredString });
        var older = repo.ComplexEntity.Where(c => c.Id < Id).Select(c => new { c.Id, c.RequiredString });
        return repo.DataContext
            .With("recent", recent)
            .With("older", older)
            .From("recent")
            .Join(repo.SimpleEntity, (r, s) => r["id"].AsInt == s.Id)
            .Select(p => new T460ComplexRow { Id = p.Item1["id"].AsInt, SimpleId = p.Item2.Id });
    }

    public static QueryCommand<T460WideRow> Long(TestDataRepository repo)
        => Long(repo, 200);

    public static QueryCommand<T460WideRow> Long(TestDataRepository repo, int predicates)
    {
        var query = repo.ComplexEntity;
        for (var i = 0; i < predicates; i++)
        {
            var bound = i;
            query = query.Where(c => c.Id > bound);
        }

        return query
            .Where(c => LongIds.Contains(c.Id))
            .OrderBy(c => c.Id)
            .Offset(10)
            .Limit(50)
            .Select(c => new T460WideRow
            {
                Id = c.Id,
                Int = c.Int,
                String = c.String,
                Double = c.Double,
                Datetime = c.Datetime,
                Boolean = c.Boolean,
                RequiredString = c.RequiredString,
            });
    }

    public static QueryCommand<int> Hit(TestDataRepository repo)
        => repo.SimpleEntity.Where(x => x.Id == Id).Select(x => x.Id);
}

public sealed class T460ShortRow
{
    public int Id { get; set; }
}

public sealed class T460ComplexRow
{
    public int Id { get; set; }

    public int SimpleId { get; set; }
}

public sealed class T460WideRow
{
    public long Id { get; set; }

    public int? Int { get; set; }

    public string? String { get; set; }

    public double? Double { get; set; }

    public DateTime? Datetime { get; set; }

    public bool? Boolean { get; set; }

    public string RequiredString { get; set; } = null!;
}
