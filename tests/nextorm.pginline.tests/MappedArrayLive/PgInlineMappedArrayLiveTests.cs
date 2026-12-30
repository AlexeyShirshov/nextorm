using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineMappedArrayLiveTests
{
    [Fact]
    public void TypedArrayColumnProjectionReturnsIntArray()
    {
        WithContext(db =>
        {
            db.Engine.Execute("""
                create table matrix_typed (id integer primary key, value integer[]);
                insert into matrix_typed values (1, array[7,-3,0]), (2, array[-3,7,0]);
                """);

            // ARRAY-MAPPED-TYPED only: the mapped integer[] column is read
            // through the typed projection Select(x => x.Value), never
            // through a raw reader/binder path. The seed's second row is a
            // permutation of the first, so the filter by value selects the
            // row whose array is exactly [7,-3,0] and the ordered element
            // assertion distinguishes that order from [-3,7,0] (and from
            // any sorted or otherwise reordered rendering). The runtime
            // type assertion on the boxed element distinguishes a genuine
            // CLR int[] returned by the mapped projection from coincidentally
            // matching raw content or a successful execution whose result
            // type is not an int[]. The historical N16 linked output is the
            // selection basis for this scenario only: it is not presented
            // as an observation of this candidate and not used as a fixture;
            // this execution must itself observe the type, values and order.
            // The whole C640 array group, mapped enum/interval (accepted in
            // earlier steps), binder behaviour and raw reading are not
            // repeated or credited by this fact.
            var parameter = new[] { 7, -3, 0 };
            var actual = db.From<TypedArrayRow>().Where(x => x.Value == parameter).Select(x => x.Value).ToList();

            var single = actual.Should().ContainSingle().Which;
            ((object)single).Should().BeOfType<int[]>().Which.Should().Equal(7, -3, 0);
            single.GetType().Should().Be(typeof(int[]));
            single.Should().Equal(parameter);
        });
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-mapped-array-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            run(db);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("matrix_typed")]
    private sealed class TypedArrayRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public int[] Value { get; set; } = default!;
    }
}
