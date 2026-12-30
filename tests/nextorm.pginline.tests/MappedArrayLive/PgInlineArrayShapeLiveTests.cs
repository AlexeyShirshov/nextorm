using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineArrayShapeLiveTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(false, "text")]
    [InlineData(true, "text")]
    [InlineData(false, "long")]
    [InlineData(true, "long")]
    [InlineData(false, "nullable-long")]
    [InlineData(true, "nullable-long")]
    [InlineData(false, "int-matrix")]
    [InlineData(true, "int-matrix")]
    [InlineData(false, "long-matrix")]
    [InlineData(true, "long-matrix")]
    [InlineData(false, "empty")]
    [InlineData(true, "empty")]
    [InlineData(false, "sql-null")]
    [InlineData(true, "sql-null")]
    [InlineData(false, "nonstandard-bound")]
    [InlineData(true, "nonstandard-bound")]
    public void RoundTrip(bool direct, string form)
    {
        switch (form)
        {
            case "text": Check(direct, "array['x',null,'NULL','']::text[]", new string?[] { "x", null, "NULL", "" }); break;
            case "long": Check(direct, "array[4294967296,-7,2]::bigint[]", new long[] { 4294967296, -7, 2 }); break;
            case "nullable-long": Check(direct, "array[4294967296,null,-7]::bigint[]", new long?[] { 4294967296, null, -7 }); break;
            case "int-matrix": Check(direct, "array[[3,1,0],[-4,9,2]]::integer[]", new[,] { { 3, 1, 0 }, { -4, 9, 2 } }); break;
            case "long-matrix": Check(direct, "array[[4294967296,-9],[3,0],[8,2]]::bigint[]", new long[,] { { 4294967296, -9 }, { 3, 0 }, { 8, 2 } }); break;
            case "empty": Check(direct, "'{}'::bigint[]", Array.Empty<long>()); break;
            case "sql-null": Check<long[]>(direct, "null::bigint[]", null); break;
            case "nonstandard-bound":
                var bounded = (int[,])Array.CreateInstance(typeof(int), [1, 2], [-2, 0]);
                bounded[-2, 0] = 7;
                bounded[-2, 1] = -9;
                Check(direct, "'[-2:-2][0:1]={{7,-9}}'::integer[]", bounded, rejectProjection: true);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(form));
        }
    }

    private void Check<T>(bool direct, string sqlValue, T? parameter, bool rejectProjection = false)
        where T : class
    {
        using var directory = new TempDatabase();
        using var executor = direct ? new PgInlinePostgresExecutor(directory.Path) : null;
        using var context = direct
            ? new PostgresSqlDataSession(new DataSessionBuilder())
            : (DataSession)new DataSessionBuilder().UsePgInline(directory.Path).CreateDataSession();
        var engine = executor?.Engine ?? ((PgInlineDataSession)context).Engine;
        engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
        var sql = $"create table rp07_array as select 1 as id, {sqlValue} as value";
        engine.Execute(sql);
        output.WriteLine(sql);
        output.WriteLine(engine.Scalar<string>("select coalesce(value::text, '<SQL NULL>') from rp07_array"));

        List<TResult> Run<TResult>(QueryCommand<TResult> query) =>
            direct ? executor!.ToList(context, query) : query.ToList();

        if (parameter is null)
        {
            var insert = context.CreateInsertBuilder<Row<T>>().Values(new Row<T> { Id = 2, Value = null });
            if (direct)
                executor!.ExecuteInsertReturning(insert.Returning(x => x.Id)).Should().Equal(2);
            else
                insert.Insert();
            engine.Scalar<int>("select count(*)::integer from rp07_array where id = 2 and value is null").Should().Be(1);
        }

        var matched = parameter is null
            ? context.From<Row<T>>().Where(x => x.Id == 2 && x.Value == null).Select(x => x.Id)
            : context.From<Row<T>>().Where(x => x.Value == parameter).Select(x => x.Id);
        var id = parameter is null ? 2 : 1;
        Run(matched).Should().Equal(id);
        var read = context.From<Row<T>>().Where(x => x.Id == id).Select(x => x.Value);
        if (rejectProjection)
        {
            FluentActions.Invoking(() => Run(read)).Should().Throw<InvalidCastException>().WithMessage("*bound*");
            return;
        }

        var value = Run(read).Should().ContainSingle().Which;
        if (parameter is null)
        {
            value.Should().BeNull();
            return;
        }

        var expected = (Array)(object)parameter;
        var actual = ((object?)value).Should().BeOfType<T>().Which as Array;
        actual.Should().NotBeNull();
        actual!.Rank.Should().Be(expected.Rank);
        for (var i = 0; i < actual.Rank; i++)
        {
            actual.GetLength(i).Should().Be(expected.GetLength(i));
            actual.GetLowerBound(i).Should().Be(0);
        }
        actual.Cast<object?>().Should().Equal(expected.Cast<object?>());
    }

    [SqlTable("rp07_array")]
    private sealed class Row<T> where T : class
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public T? Value { get; set; }
    }

    private sealed class TempDatabase : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("nextorm-rp07-array-");
        public string Path => _directory.FullName;
        public void Dispose() => _directory.Delete(recursive: true);
    }
}
