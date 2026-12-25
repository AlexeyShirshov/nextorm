using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// #506: a captured delegate invoked on a row value in a projection
/// (<c>parity(x.Id)</c>) must be refused at preparation with a
/// <see cref="NotSupportedException"/> naming the captured-delegate invocation,
/// instead of binding an unbound parameter (for example <c>$parityid</c>) that
/// fails in the driver at execution.
/// </summary>
public sealed class CapturedDelegateInvocationSqliteTests : IDisposable
{
    private readonly string _file;
    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public CapturedDelegateInvocationSqliteTests()
    {
        _file = Path.Combine(Path.GetTempPath(), $"nextorm-delegate-invocation-{Guid.NewGuid():N}.db");
        using (var setup = new SqliteConnection($"Data Source={_file};Pooling=False"))
        {
            setup.Open();
            using var command = setup.CreateCommand();
            command.CommandText = """
                CREATE TABLE delegate_rows (Id INTEGER PRIMARY KEY, Grp INTEGER NOT NULL);
                INSERT INTO delegate_rows VALUES (1, 1), (2, 1), (3, 2), (4, 2);
                """;
            command.ExecuteNonQuery();
        }

        _connection = new SqliteConnection($"Data Source={_file};Pooling=False");
        _connection.Open();
        _context = new SqliteDataContext(_connection, new DataContextBuilder());
    }

    [Fact]
    public void Select_CapturedDelegateInvocation_RefusesAtPreparation()
    {
        Func<int, int> parity = id => id % 2;

        var act = () => _context.From<DelegateRow>()
            .Select(x => new { P = parity(x.Id) })
            .ToList();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*Captured delegate invocation is not supported in a SQL projection*");
    }

    [Fact]
    public void SelectGroup_CapturedDelegateInvocation_RefusesAtPreparation()
    {
        Func<int, int> parity = id => id % 2;

        var act = () => _context.From<DelegateRow>()
            .SelectGroup(x => new { P = parity(x.Id), Rows = SqlFunctions.Sql.count(x.Id) })
            .ToList();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*Captured delegate invocation is not supported in a SQL projection*");
    }

    [SqlTable("delegate_rows")]
    private sealed class DelegateRow
    {
        public int Id { get; set; }
        public int Grp { get; set; }
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        File.Delete(_file);
    }
}
