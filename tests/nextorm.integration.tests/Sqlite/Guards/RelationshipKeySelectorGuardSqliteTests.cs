using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Relationship/shard key-selector diagnostics executed against a real SQLite provider: every
/// rejected selector shape (field access, nested path, computed member, indexer, method call,
/// array index, computation, unary, initializers, conditional, constant, the entity itself,
/// tuple/nested/object constructions and duplicates) is refused while the model is built, with
/// the shape named in the message. The valid composite form builds and reads live rows.
/// </summary>
public sealed class RelationshipKeySelectorGuardSqliteTests : IDisposable
{
    private static readonly Func<int, int> _double = value => value * 2;

    private readonly string _file;
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public RelationshipKeySelectorGuardSqliteTests()
    {
        // The fluent mapping is applied only when the type is first mapped in the process-wide
        // cache; without evicting this type's entry, another test's valid registration would
        // silently swallow the invalid selectors below instead of running the builder callback.
        // Evict only this type: a full Clear() would race parallel test classes sharing the cache.
        DataContextCache.Metadata.Remove(typeof(SelectorRow));
        _file = Path.Combine(Path.GetTempPath(), $"nextorm-selector-guard-{Guid.NewGuid():N}.db");
        using (var setup = new SqliteConnection($"Data Source={_file};Pooling=False"))
        {
            setup.Open();
            using var command = setup.CreateCommand();
            command.CommandText = """
                CREATE TABLE selector_rows (Id INTEGER PRIMARY KEY, Region INTEGER NOT NULL, Name TEXT NOT NULL);
                INSERT INTO selector_rows VALUES (1, 7, 'a'), (2, 7, 'b'), (3, 9, 'c');
                """;
            command.ExecuteNonQuery();
        }

        _connection = new SqliteConnection($"Data Source={_file};Pooling=False");
        _connection.Open();
        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void ValidCompositeSelector_BuildsAndReadsRows()
    {
        var rows = _context.From<SelectorRow>(b => b.HasShardKey(x => new { x.Region, x.Id }))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        rows.Should().Equal(1, 2, 3);
    }

    [Fact]
    public void RejectedSelectorShapes_NameTheShapeInTheMessage()
    {
        var field = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x.PublicField));
        var nested = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x.Child.ParentId));
        var computedValue = () => _context.From<SelectorRow>(b => b.HasShardKey(x => string.Concat(x.Name, "!").Length));
        var indexer = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x.Tags[0]));
        var methodCall = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x.Compute()));
        var arrayIndex = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x.Scores[0]));
        var binary = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x.Id + 1));
        var unary = () => _context.From<SelectorRow>(b => b.HasShardKey(x => -x.Id));
        var arrayInit = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new[] { x.Id }));
        var listInit = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new List<int> { x.Id }));
        var conditional = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x.Id > 0 ? x.Id : x.Region));
        var constant = () => _context.From<SelectorRow>(b => b.HasShardKey(x => 5));
        var entityItself = () => _context.From<SelectorRow>(b => b.HasShardKey(x => x));
        var nestedAnonymous = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new { A = new { x.Id } }));
        var objectComponent = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new { A = new SelectorChild() }));
        var objectTop = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new SelectorChild()));
        var memberInitTop = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new SelectorChild { ParentId = x.Id }));
        var duplicate = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new { x.Region, Other = x.Region }));
        var badComponent = () => _context.From<SelectorRow>(b => b.HasShardKey(x => new { x.Region, Bad = x.Id + 1 }));
        var delegateInvocation = () => _context.From<SelectorRow>(b => b.HasShardKey(x => _double(x.Id)));

        FluentActions.Invoking(field).Should().Throw<NotSupportedException>().WithMessage("*a field access*");
        FluentActions.Invoking(nested).Should().Throw<NotSupportedException>().WithMessage("*a nested member path*");
        FluentActions.Invoking(computedValue).Should().Throw<NotSupportedException>().WithMessage("*a member access on a computed value*");
        FluentActions.Invoking(indexer).Should().Throw<NotSupportedException>().WithMessage("*an index access*");
        FluentActions.Invoking(methodCall).Should().Throw<NotSupportedException>().WithMessage("*a method call*");
        FluentActions.Invoking(arrayIndex).Should().Throw<NotSupportedException>().WithMessage("*an index access*");
        FluentActions.Invoking(binary).Should().Throw<NotSupportedException>().WithMessage("*a computation*");
        FluentActions.Invoking(unary).Should().Throw<NotSupportedException>().WithMessage("*a computation*");
        FluentActions.Invoking(arrayInit).Should().Throw<NotSupportedException>().WithMessage("*an array initializer*");
        FluentActions.Invoking(listInit).Should().Throw<NotSupportedException>().WithMessage("*a collection initializer*");
        FluentActions.Invoking(conditional).Should().Throw<NotSupportedException>().WithMessage("*a conditional expression*");
        FluentActions.Invoking(constant).Should().Throw<NotSupportedException>().WithMessage("*a constant*");
        FluentActions.Invoking(entityItself).Should().Throw<NotSupportedException>().WithMessage("*the entity itself*");
        FluentActions.Invoking(nestedAnonymous).Should().Throw<NotSupportedException>().WithMessage("*a nested anonymous object*");
        FluentActions.Invoking(objectComponent).Should().Throw<NotSupportedException>().WithMessage("*an object construction ('new SelectorChild')*");
        FluentActions.Invoking(objectTop).Should().Throw<NotSupportedException>().WithMessage("*an object construction ('new SelectorChild')*");
        FluentActions.Invoking(memberInitTop).Should().Throw<NotSupportedException>().WithMessage("*an object initializer*");
        FluentActions.Invoking(duplicate).Should().Throw<NotSupportedException>().WithMessage("*repeats the property 'Region'*");
        FluentActions.Invoking(badComponent).Should().Throw<NotSupportedException>().WithMessage("*component 2 of 2*a computation*");
        FluentActions.Invoking(delegateInvocation).Should().Throw<NotSupportedException>().WithMessage("*an unsupported expression*");
    }

    [SqlTable("selector_rows")]
    private sealed class SelectorRow
    {
        public int Id { get; set; }
        public int Region { get; set; }
        public string Name { get; set; } = "";
        public int[] Scores { get; set; } = [];
        public List<int> Tags { get; set; } = [];
        public SelectorChild Child { get; set; } = new();
        public int PublicField = 7;

        public int Compute() => Id * 2;
    }

    private sealed class SelectorChild
    {
        public int ParentId { get; set; }
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        File.Delete(_file);
    }
}
